using System;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Overspot;

internal sealed class VolumeMonitor
{
    private readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromMilliseconds(1400) };
    private readonly Action<MixerLevel?> display;
    private readonly Action<string> warn;
    private bool running, visible, refresh;
    private MixerChange pending;
    private bool logged;

    public VolumeMonitor(Action<MixerLevel?> display, Action<string> warn)
    {
        this.display = display;
        this.warn = warn;
        poll.Tick += (_, _) => RequestRead();
    }

    internal void Show(bool value)
    {
        if (visible == value) return;
        visible = value;
        poll.IsEnabled = value;
        if (value) RequestRead();
        else { refresh = false; display(null); }
    }

    private void RequestRead()
    {
        if (!visible) return;
        refresh = true;
        Pump();
    }

    internal void SetLevel(int percent)
    {
        pending = pending with { Percent = percent };
        Pump();
    }

    internal void SetMuted(bool muted)
    {
        pending = muted ? new MixerChange(Muted: true) : pending with { Muted = false };
        Pump();
    }

    private async void Pump()
    {
        if (running) return;
        running = true;
        try
        {
            while (pending.IsWrite || refresh)
            {
                var change = pending;
                pending = default;
                refresh = false;
                MixerLevel? result = null;
                try
                {
                    result = await Task.Run(() => CoreAudio.Exchange(change));
                    logged = false;
                }
                catch (Exception ex)
                {
                    if (!logged) Log.Error("CoreAudio", ex);
                    logged = true;
                }
                if (visible && !pending.IsWrite)
                {
                    if (change.IsWrite && result == null) warn("Микшер Spotify недоступен");
                    display(result);
                }
                // During a drag, only send the most recent position to Windows.
                if (change.IsWrite) await Task.Delay(45);
            }
        }
        finally { running = false; }
    }
}
