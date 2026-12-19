using System;

namespace Overspot;

// The four bars follow different response times of one session meter.
// They describe its dynamics, not frequency bands.
internal readonly record struct MeterFrame(double Instant, double Short, double Medium, double Long)
{
    internal double Bar(int i) => i switch
    {
        0 => .25 + .60 * Medium,
        1 => .46 + .54 * Instant,
        2 => .32 + .65 * Short,
        _ => .21 + .55 * Long
    };
}

internal sealed class PulseEnvelope
{
    private double baseline, shortBar, middleBar, longBar;
    internal MeterFrame Frame { get; private set; }

    internal void Push(double peak, double dt)
    {
        if (!double.IsFinite(peak) || !double.IsFinite(dt) || dt <= 0) return;
        dt = Math.Min(dt, .25);
        double level = Math.Clamp((peak - .002) / .998, 0, 1);
        double amplitude = Math.Sqrt(level);
        baseline += (amplitude - baseline) * (1 - Math.Exp(-dt / .20));
        double instant = Math.Clamp(.60 * amplitude + 1.6 * (amplitude - baseline), 0, 1);
        shortBar += (instant - shortBar) * (1 - Math.Exp(-dt / .033));
        middleBar += (shortBar - middleBar) * (1 - Math.Exp(-dt / .046));
        longBar += (middleBar - longBar) * (1 - Math.Exp(-dt / .055));
        if (level == 0 && longBar < .001) shortBar = middleBar = longBar = 0;
        Frame = new(instant, shortBar, middleBar, longBar);
    }
}
