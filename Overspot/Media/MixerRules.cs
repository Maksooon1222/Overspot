using System;
using System.Collections.Generic;
using System.Linq;

namespace Overspot;

internal readonly record struct MixerLevel(int Percent, bool Muted);
internal readonly record struct MixerChange(int? Percent = null, bool? Muted = null)
{
    // A mute request takes priority over a queued drag. Check the actual
    // session as well, since Windows can mute it between mixer polls.
    internal bool CanSetLevel(bool sessionMuted) => Percent.HasValue && Muted != true && !sessionMuted;
    internal bool IsWrite => Percent.HasValue || Muted.HasValue;
    public static float Normalize(int value) => Math.Clamp(value, 0, 100) / 100f;
    public static int Display(float value) => (int)Math.Round(Math.Clamp(value, 0f, 1f) * 100);
}

internal static class MixerRules
{
    // GetProcessId returns a nonzero success code for a shared, multi-process session.
    public static bool IsTarget(int result, uint process, int state, HashSet<uint> spotify) =>
        result == 0 && process != 0 && state is 0 or 1 && spotify.Contains(process);

    // Prefer live streams. On pause, do not guess between multiple dormant outputs.
    public static int[] Select(IReadOnlyList<bool> active)
    {
        if (active.Count == 1) return [0];
        return Enumerable.Range(0, active.Count).Where(i => active[i]).ToArray();
    }
}
