using System;

namespace Overspot;

internal readonly record struct Rgb(byte R, byte G, byte B);
internal readonly record struct ArtworkColor(Rgb Top, Rgb Bottom)
{
    // Weighted hue bins keep large colored areas from being washed out by
    // black borders, white lettering or a contrasting secondary color.
    internal static ArtworkColor? Extract(ReadOnlySpan<byte> bgra)
    {
        Span<double> weight = stackalloc double[13];
        Span<double> red = stackalloc double[13];
        Span<double> green = stackalloc double[13];
        Span<double> blue = stackalloc double[13];
        weight.Clear(); red.Clear(); green.Clear(); blue.Clear();
        int best = 12;
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            if (bgra[i + 3] < 128) continue;
            int r = bgra[i + 2], g = bgra[i + 1], b = bgra[i];
            int hi = Math.Max(r, Math.Max(g, b));
            int span = hi - Math.Min(r, Math.Min(g, b));
            int bin = 12;
            double score = .055;
            if (span >= 20 && hi >= 32)
            {
                double hue = hi == r ? (g - b) / (double)span :
                    hi == g ? 2 + (b - r) / (double)span : 4 + (r - g) / (double)span;
                bin = (int)Math.Floor(hue * 2 + 12.5) % 12;
                score = .4 + .6 * span / 255d;
            }
            weight[bin] += score;
            red[bin] += r * score;
            green[bin] += g * score;
            blue[bin] += b * score;
            if (weight[bin] > weight[best]) best = bin;
        }
        if (weight[best] == 0) return null;
        double x = red[best] / weight[best], y = green[best] / weight[best], z = blue[best] / weight[best];
        double high = Math.Max(x, Math.Max(y, z));
        double luma = x * .2126 + y * .7152 + z * .0722;
        double gain = Math.Min(1.35, Math.Min(130 / Math.Max(1, high), 74 / Math.Max(1, luma)));
        byte Shade(double c) => (byte)Math.Round(13 + c * gain);
        byte Shadow(double c) => (byte)Math.Round(10 + c * gain * .28);
        return new(new(Shade(x), Shade(y), Shade(z)), new(Shadow(x), Shadow(y), Shadow(z)));
    }
}
