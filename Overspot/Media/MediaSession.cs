using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Media.Control;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Overspot;

// All mutable state lives on the dispatcher. WinRT events may arrive on arbitrary threads.
internal sealed class MediaSession(Dispatcher dispatcher, Action<Snapshot> render, Action<string> warn) : IDisposable
{
    private readonly DispatcherTimer retry = new() { Interval = TimeSpan.FromSeconds(10) };
    private Manager? manager;
    private Session? session;
    private Track track = Track.Empty;
    private Snapshot last = new(State.Connecting, Track.Empty);
    private int revision;
    private bool requesting, sending, disposed, pendingMetadata, pendingSources, scheduled;
    private int checks;
    private double? nextSeek;
    private bool seeking;
    internal event Action<double>? SeekRejected;

    internal void Start()
    {
        retry.Tick += (_, _) => Queue(true, !track.HasText || ++checks % 6 == 0);
        retry.Start();
        Queue(true, true);
    }
    internal void Reconnect()
    {
        DetachManager();
        Queue(true, true);
    }

    private void SourcesChanged(Manager sender, SessionsChangedEventArgs args) => Post(true, true);
    private void CurrentChanged(Manager sender, CurrentSessionChangedEventArgs args) => Post(true, true);
    private void PropertiesChanged(Session sender, MediaPropertiesChangedEventArgs args) => Post(false, true);
    private void PlaybackChanged(Session sender, PlaybackInfoChangedEventArgs args) => Post(false, false);
    private void TimeChanged(Session sender, TimelinePropertiesChangedEventArgs args) => Post(false, false);

    private void Post(bool sources, bool metadata)
    {
        if (!dispatcher.HasShutdownStarted)
            dispatcher.BeginInvoke(new Action(() => Queue(sources, metadata)));
    }

    private void Queue(bool sources, bool metadata)
    {
        if (disposed) return;
        pendingSources |= sources;
        pendingMetadata |= metadata;
        if (scheduled || requesting) return;
        scheduled = true;
        dispatcher.InvokeAsync(Refresh, DispatcherPriority.Background);
    }

    private async void Refresh()
    {
        scheduled = false;
        if (disposed) return;
        requesting = true;
        bool scan = pendingSources, metadata = pendingMetadata;
        pendingSources = pendingMetadata = false;
        try
        {
            if (manager == null)
            {
                var m = await Manager.RequestAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
                if (disposed) return;
                manager = m ?? throw new InvalidOperationException("GSMTC unavailable");
                manager.SessionsChanged += SourcesChanged;
                manager.CurrentSessionChanged += CurrentChanged;
                scan = true;
            }
            if (scan)
            {
                var candidates = manager.GetSessions().Where(s => Source.IsSpotify(s.SourceAppUserModelId)).ToList();
                var selected = candidates.FirstOrDefault(s => s.GetPlaybackInfo()?.PlaybackStatus == Status.Playing)
                    ?? candidates.FirstOrDefault(s => s.GetPlaybackInfo()?.PlaybackStatus == Status.Paused)
                    ?? candidates.FirstOrDefault();
                if (!ReferenceEquals(selected, session))
                {
                    DetachSession();
                    session = selected;
                    if (session != null)
                    {
                        session.MediaPropertiesChanged += PropertiesChanged;
                        session.PlaybackInfoChanged += PlaybackChanged;
                        session.TimelinePropertiesChanged += TimeChanged;
                        metadata = true;
                    }
                }
            }

            if (session == null)
            {
                Publish(new(IsRunning() ? State.Idle : State.Offline, Track.Empty));
                return;
            }
            ReadStatus(session);
            if (metadata) _ = ReadTrack(session, ++revision);
        }
        catch (Exception e) { Fail(e); }
        finally
        {
            requesting = false;
            if (pendingSources || pendingMetadata) Queue(false, false);
        }
    }

    private static bool IsRunning()
    {
        var list = Process.GetProcessesByName("Spotify");
        foreach (var process in list) process.Dispose();
        return list.Length != 0;
    }

    private void ReadStatus(Session target)
    {
        var info = target.GetPlaybackInfo() ?? throw new InvalidOperationException("No playback info");
        var state = info.PlaybackStatus switch
        {
            Status.Playing => State.Playing,
            Status.Paused => State.Paused,
            Status.Changing => State.Busy,
            Status.Stopped when track.HasText => State.Stopped,
            _ => State.Idle
        };
        var controls = info.PlaybackStatus == Status.Closed ? default : Playback.GetControls(info);
        var time = state is State.Paused or State.Playing ? Playback.GetTimeline(target, info.PlaybackRate) : null;
        Publish(new(state, track, controls, time));
    }

    private async Task ReadTrack(Session target, int stamp)
    {
        try
        {
            var properties = await Metadata.Read(target);
            if (stamp != revision || disposed) return;
            var text = properties == null ? Track.Empty : Metadata.Describe(properties);
            if (text.Title != track.Title || text.Artist != track.Artist || properties == null)
            {
                track = text;
                ReadStatus(target);
            }
            if (properties == null) return;
            var art = await Task.Run(() => Metadata.Artwork(properties));
            // Never install a late cover after a track or source change.
            if (stamp != revision || disposed) return;
            track = text with { Art = art };
            ReadStatus(target);
        }
        catch (Exception e)
        {
            if (stamp != revision || disposed) return;
            Log.Error("metadata", e);
            track = Track.Empty;
            Publish(last with { Track = track });
        }
    }

    private void Publish(Snapshot value)
    {
        if (value == last || disposed) return;
        last = value;
        render(value);
    }

    internal async void Execute(Command command, double fraction = 0)
    {
        if (session == null || disposed)
        {
            if (command == Command.Seek && !disposed) SeekRejected?.Invoke(fraction);
            return;
        }
        if (sending)
        {
            // Keep the final position of a second drag while the first is in flight.
            if (seeking && command == Command.Seek) nextSeek = fraction;
            else if (command == Command.Seek) SeekRejected?.Invoke(fraction);
            return;
        }
        sending = true;
        seeking = command == Command.Seek;
        var target = session;
        var origin = track;
        bool sent = false;
        try
        {
            sent = await Playback.Send(target, command, fraction);
            if (!sent && target == session && !disposed)
                warn(Lang.Get("CommandRejected"));
        }
        catch (Exception e)
        {
            Log.Error("transport", e);
            if (!disposed) warn(Lang.Get("UnavailableCommand"));
        }
        finally
        {
            if (!sent && seeking && !disposed && nextSeek == null) SeekRejected?.Invoke(fraction);
            sending = seeking = false;
            Queue(command != Command.Seek, command is Command.Next or Command.Previous);
            var pending = nextSeek;
            nextSeek = null;
            if (pending.HasValue && !disposed && target == session && origin.Title == track.Title &&
                origin.Artist == track.Artist && last.Allows(Command.Seek))
                Execute(Command.Seek, pending.Value);
        }
    }

    private void Fail(Exception e)
    {
        Log.Error("GSMTC", e);
        DetachManager();
        Publish(new(State.Unavailable, Track.Empty));
    }

    private static void Remove(Action remove)
    {
        try { remove(); } catch (Exception e) { Log.Error("unsubscribe", e); }
    }

    private void DetachSession()
    {
        revision++;
        track = Track.Empty;
        var s = session;
        session = null;
        if (s == null) return;
        Remove(() => s.MediaPropertiesChanged -= PropertiesChanged);
        Remove(() => s.PlaybackInfoChanged -= PlaybackChanged);
        Remove(() => s.TimelinePropertiesChanged -= TimeChanged);
    }
    private void DetachManager()
    {
        DetachSession();
        var m = manager;
        manager = null;
        if (m == null) return;
        Remove(() => m.SessionsChanged -= SourcesChanged);
        Remove(() => m.CurrentSessionChanged -= CurrentChanged);
    }
    public void Dispose()
    {
        disposed = true;
        retry.Stop();
        DetachManager();
    }
}
