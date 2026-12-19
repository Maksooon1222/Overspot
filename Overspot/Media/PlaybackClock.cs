using System;

namespace Overspot;

// A monotonic local clock fills gaps between sparse Spotify timeline events.
// Only the initial alignment of a fresh sample uses wall time.
internal sealed class PlaybackClock
{
    private Timeline? previous;
    private double anchor, speed, correction;
    private TimeSpan stamp;

    internal TimeSpan Read(TimeSpan now)
    {
        if (previous == null) return TimeSpan.Zero;
        double age = Math.Max(0, (now - stamp).TotalSeconds);
        double value = anchor + speed * age + correction * Math.Min(1, age / 2);
        if (value >= previous.Duration.TotalSeconds) return previous.Duration;
        return TimeSpan.FromSeconds(Math.Max(0, value));
    }

    internal void Update(Timeline? time, bool playing, TimeSpan now, DateTimeOffset wall,
        bool reset = false, bool seeking = false)
    {
        if (time is not { Valid: true }) { previous = null; return; }
        double rate = playing ? time.Speed : 0;
        bool sameTrack = !reset && previous != null && previous.Start == time.Start && previous.End == time.End;
        bool samePoint = sameTrack && previous!.Position == time.Position &&
            (previous.Updated == time.Updated || speed == 0 || !playing);
        if (samePoint && rate == speed && !seeking) return;

        double predicted = Read(now).TotalSeconds;
        bool resume = sameTrack && speed == 0 && playing;
        double observed = time.Elapsed(wall, playing && !resume).TotalSeconds;
        double drift = observed - predicted;
        // Hold the locally displayed time if a pause/resume reuses the last sample.
        // On regular updates, correct small discrepancies without a visible jump.
        bool smooth = sameTrack && !seeking && playing && speed > 0 &&
            Math.Abs(drift) <= Math.Min(1.15, rate * 1.5);
        anchor = (samePoint && !seeking) || smooth ? predicted : observed;
        correction = smooth && !samePoint ? drift : 0;
        previous = time;
        stamp = now;
        speed = rate;
    }
}
