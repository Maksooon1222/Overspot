using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Overspot;

internal class ScreenPosition(Settings settings, nint hwnd)
{
    internal Point Actual { get; private set; }

    internal double Update(double requested, double height, bool remember = false)
    {
        var monitor = settings.X is int x && settings.Y is int y
            ? Screen.FromPoint(new Point(x, y)) : Screen.PrimaryScreen;
        if (monitor == null) return requested;
        var work = monitor.WorkingArea;
        double dpi = GetDpiForWindow(hwnd) / 96d;
        if (dpi <= 0 || work.Width <= 0 || work.Height <= 0) return requested;
        double scale = Placement.Fit(work, dpi, requested);
        Actual = Placement.Clamp(work, (int)Math.Ceiling(362 * scale), (int)Math.Ceiling(height * scale),
            settings.X, settings.Y, (int)Math.Round(16 * scale));
        // SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE
        SetWindowPos(hwnd, 0, Actual.X, Actual.Y, 0, 0, 0x15);
        if (remember) { settings.X = Actual.X; settings.Y = Actual.Y; }
        return scale / dpi;
    }

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
}
