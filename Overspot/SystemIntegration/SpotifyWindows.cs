using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Overspot;

internal static class SpotifyWindows
{
    private static nint lastShown;
    private readonly record struct Window(nint Handle, int Pid);

    // MainWindowHandle omits tray-hidden windows. Include only unowned, substantial
    // top-level Spotify windows in this desktop session, never browser tabs.
    private static Window Find(bool includeHidden)
    {
        using var self = Process.GetCurrentProcess();
        int session = self.SessionId;
        var ids = new HashSet<int>();
        foreach (var process in Process.GetProcessesByName("Spotify"))
        {
            using (process)
            {
                try { if (process.SessionId == session) ids.Add(process.Id); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }
        if (ids.Count == 0) return default;
        Window selected = default;
        long best = 0;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out int pid);
            if (!ids.Contains(pid) || GetWindow(h, 4) != 0) return true; // GW_OWNER
            bool visible = IsWindowVisible(h);
            if (!visible && !includeHidden) return true;
            var name = new StringBuilder(128);
            GetClassName(h, name, name.Capacity);
            if (!WindowRules.PlayerClass(name.ToString())) return true;
            if (!GetWindowRect(h, out var r)) return true;
            int width = r.Right - r.Left, height = r.Bottom - r.Top;
            if (!IsIconic(h) && (width < 200 || height < 120)) return true;
            long score = (visible ? 1L << 46 : 0) + (IsIconic(h) ? 1L << 40 : 0) + (long)width * height;
            if (score > best) { best = score; selected = new(h, pid); }
            return true;
        }, 0);
        return selected;
    }

    private static bool OwnsWindow(Window window)
    {
        GetWindowThreadProcessId(window.Handle, out int pid);
        return pid == window.Pid && pid != 0;
    }

    internal static bool ShowOrMinimize(bool toggle)
    {
        var window = Find(false);
        var h = window.Handle;
        if (h == 0 || !OwnsWindow(window)) return false;
        GetWindowThreadProcessId(GetForegroundWindow(), out int foreground);
        bool front = foreground == window.Pid || (foreground == Environment.ProcessId && lastShown == h);
        bool iconic = IsIconic(h);
        if (WindowRules.Minimize(toggle, front, iconic))
        {
            lastShown = 0;
            return ShowWindowAsync(h, 6); // SW_MINIMIZE
        }
        lastShown = h;
        if (iconic) ShowWindowAsync(h, 9); // SW_RESTORE
        return SetForegroundWindow(h);
    }

    internal static async Task CloseAsync()
    {
        try
        {
            var window = Find(true);
            if (window.Handle == 0) return;
            using var player = Process.GetProcessById(window.Pid);
            using var self = Process.GetCurrentProcess();
            if (player.SessionId != self.SessionId || !player.ProcessName.Equals("Spotify", StringComparison.OrdinalIgnoreCase))
                return;
            // Keep the original process handle throughout the wait. Do not look up
            // another Spotify instance if the user restarts it while we are exiting.
            _ = player.SafeHandle;
            if (player.HasExited || !OwnsWindow(window)) return;
            if (!PostMessage(window.Handle, 0x0010, 0, 0)) return; // WM_CLOSE
            if (await Task.Run(() => player.WaitForExit(2500))) return;
            // A client configured to close to the tray can keep playing. Only
            // terminate the same verified desktop player if it is now hidden.
            player.Refresh();
            if (player.HasExited) return;
            var path = player.MainModule?.FileName;
            if (WindowRules.HiddenPlayer(Path.GetFileName(path), player.MainWindowHandle != 0,
                    IsWindowVisible(window.Handle)) && !player.HasExited)
                player.Kill(entireProcessTree: false);
        }
        catch (ArgumentException) { /* Already closed. */ }
        catch (InvalidOperationException) { /* Already closed. */ }
        catch (Exception e) { Log.Error("spotify.close", e); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    private delegate bool EnumCallback(nint hwnd, nint arg);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumCallback callback, nint arg);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint flag);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint hwnd, StringBuilder name, int size);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out int pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint h, int cmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessage(nint hwnd, uint msg, nint w, nint l);
}
