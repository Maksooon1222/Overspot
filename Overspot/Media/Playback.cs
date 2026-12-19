using System;
using System.Threading.Tasks;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Overspot;

internal static class Playback
{
    internal static Capabilities GetControls(GlobalSystemMediaTransportControlsSessionPlaybackInfo info)
    {
        var c = info.Controls;
        return c == null ? default : new(c.IsPreviousEnabled, c.IsNextEnabled, c.IsPlayEnabled,
            c.IsPauseEnabled, c.IsPlayPauseToggleEnabled, c.IsPlaybackPositionEnabled);
    }

    internal static Timeline? GetTimeline(Session session, double? rate)
    {
        try
        {
            var t = session.GetTimelineProperties();
            if (t == null) return null;
            var value = new Timeline(t.StartTime, t.EndTime, t.Position, t.MinSeekTime, t.MaxSeekTime,
                t.LastUpdatedTime, rate);
            return value.Valid ? value : null;
        }
        catch (Exception e) { Log.Error("timeline", e); return null; }
    }

    internal static async Task<bool> Send(Session session, Command command, double fraction)
    {
        // Capabilities can change between painting a button and clicking it.
        var info = session.GetPlaybackInfo();
        if (info == null) return false;
        var action = GetControls(info).Resolve(command, info.PlaybackStatus == Status.Playing);
        var operation = action switch
        {
            ActionKind.Play => session.TryPlayAsync(),
            ActionKind.Pause => session.TryPauseAsync(),
            ActionKind.Toggle => session.TryTogglePlayPauseAsync(),
            ActionKind.Previous => session.TrySkipPreviousAsync(),
            ActionKind.Next => session.TrySkipNextAsync(),
            ActionKind.Seek when GetTimeline(session, info.PlaybackRate)?.Target(fraction) is long ticks
                => session.TryChangePlaybackPositionAsync(ticks),
            _ => null
        };
        return operation != null && await operation.AsTask().WaitAsync(TimeSpan.FromSeconds(4));
    }
}
