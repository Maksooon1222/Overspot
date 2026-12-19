using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Overspot;

internal static class WindowsShell
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool LoginEnabled()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            return run?.GetValue("Overspot") as string == $"\"{Environment.ProcessPath}\"";
        }
        catch (Exception e) { Log.Error("startup.read", e); return false; }
    }
    public static bool SetLogin(bool enabled)
    {
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) run.SetValue("Overspot", $"\"{Environment.ProcessPath}\"");
            else run.DeleteValue("Overspot", false);
            return true;
        }
        catch (Exception e) { Log.Error("startup.write", e); return false; }
    }
    public static bool OpenSpotify(string? fallback, bool toggle = false)
    {
        try
        {
            if (SpotifyWindows.ShowOrMinimize(toggle)) return true;
        }
        catch (Exception e) { Log.Error("spotify.activate", e); }

        try
        {
            using var protocol = Registry.ClassesRoot.OpenSubKey("spotify");
            if (protocol?.GetValue("URL Protocol") != null && Launch("spotify:")) return true;
        }
        catch (Exception e) { Log.Error("spotify.protocol", e); }
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var installed = Path.Combine(appData, "Spotify", "Spotify.exe");
        if (File.Exists(installed) && Launch(installed)) return true;
        if (!string.IsNullOrEmpty(fallback) && Path.IsPathFullyQualified(fallback)
            && string.Equals(Path.GetFileName(fallback), "Spotify.exe", StringComparison.OrdinalIgnoreCase)
            && File.Exists(fallback) && Launch(fallback)) return true;
        // Packaged URI registrations need not have a classic HKCR entry.
        return Launch("spotify:");
    }
    private static bool Launch(string target)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return true;
        }
        catch (Exception e) { Log.Error("spotify.launch", e); return false; }
    }
}
