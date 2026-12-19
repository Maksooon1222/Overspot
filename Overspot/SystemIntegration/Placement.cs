using System;
using System.Drawing;

namespace Overspot;

internal static class Placement
{
    // Reserve room for the expanded state so the island never changes its scale mid-animation.
    internal static double Fit(Rectangle work, double dpi, double requested) =>
        Math.Min(requested * dpi, Math.Min(work.Width / 362d, work.Height / Presentation.Height(true, true, true, true)));

    internal static Point Clamp(Rectangle work, int width, int height, int? left, int? top, int inset)
    {
        int x = left ?? work.Left + (work.Width - width) / 2;
        int y = top ?? work.Top + inset;
        return new(Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - width)),
            Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - height)));
    }
}
