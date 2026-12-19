using System;

namespace Overspot;

internal enum Mode { Compact, Expanded, Hidden }
internal enum State { Connecting, Offline, Idle, Playing, Paused, Stopped, Busy, Unavailable }
internal enum Command { Previous, PlayPause, Next, Seek }
internal enum ActionKind { None, Previous, Next, Play, Pause, Toggle, Seek }

internal readonly record struct Capabilities(bool Previous, bool Next, bool Play, bool Pause, bool Toggle, bool Seek)
{
    public ActionKind Resolve(Command command, bool playing) => command switch
    {
        Command.Previous when Previous => ActionKind.Previous,
        Command.Next when Next => ActionKind.Next,
        Command.PlayPause when playing && Pause => ActionKind.Pause,
        Command.PlayPause when !playing && Play => ActionKind.Play,
        Command.PlayPause when Toggle => ActionKind.Toggle,
        Command.Seek when Seek => ActionKind.Seek,
        _ => ActionKind.None
    };
}

internal static class Source
{
    // Spotify desktop, explicit desktop AUMID and Microsoft Store package.
    public static bool IsSpotify(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        string name = id[(id.LastIndexOf('\\') + 1)..];
        return name.Equals("Spotify.exe", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Spotify", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Spotify.Spotify", StringComparison.OrdinalIgnoreCase)
            || name.Equals("SpotifyAB.SpotifyMusic", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("SpotifyAB.SpotifyMusic_", StringComparison.OrdinalIgnoreCase);
    }
}

internal sealed record Timeline(TimeSpan Start, TimeSpan End, TimeSpan Position,
    TimeSpan Min, TimeSpan Max, DateTimeOffset Updated, double? Rate)
{
    public bool Valid => Start >= TimeSpan.Zero && End > Start && End < TimeSpan.MaxValue
        && Position >= Start && Position <= End;
    public bool Seekable => Valid && Max > Min && Max > Start && Min < End;
    public TimeSpan Duration => End - Start;

    public double Speed => Rate is > 0 and <= 16 ? Rate.Value : 1;

    public TimeSpan Elapsed(DateTimeOffset now, bool playing)
    {
        var elapsed = Position - Start;
        if (!playing || Updated > now || Updated == default) return elapsed;
        var age = (now - Updated).TotalSeconds;
        if (age > 8) return elapsed;
        if (age * Speed >= (End - Position).TotalSeconds) return Duration;
        return elapsed + TimeSpan.FromSeconds(age * Speed);
    }

    public double? ScrubFraction(double x, double width)
    {
        if (!Seekable || SliderRail.Fraction(x, width) is not double fraction) return null;
        double min = (Math.Max(Start.Ticks, Min.Ticks) - Start.Ticks) / (double)Duration.Ticks;
        double max = (Math.Min(End.Ticks, Max.Ticks) - Start.Ticks) / (double)Duration.Ticks;
        return Math.Clamp(fraction, min, max);
    }

    public long? Target(double fraction)
    {
        if (!Seekable || !double.IsFinite(fraction) || fraction < 0 || fraction > 1) return null;
        long ticks = fraction == 1 ? End.Ticks : Start.Ticks + (long)Math.Round(Duration.Ticks * fraction);
        return ticks >= Min.Ticks && ticks <= Max.Ticks ? ticks : null;
    }

    public static string Format(TimeSpan value) => value.TotalHours >= 1
        ? $"{(int)value.TotalHours}:{value.Minutes:D2}:{value.Seconds:D2}"
        : $"{value.Minutes}:{value.Seconds:D2}";
}

// All four rails use the same 14 DIP thumb template.
internal static class SliderRail
{
    internal static double? Fraction(double x, double width) =>
        double.IsFinite(x) && double.IsFinite(width) && width > 14
            ? Math.Clamp((x - 7) / (width - 14), 0, 1) : null;

    internal static double? Value(double x, double width, double min, double max) =>
        Fraction(x, width) is double f ? Math.Round(min + f * (max - min), MidpointRounding.AwayFromZero) : null;
}
