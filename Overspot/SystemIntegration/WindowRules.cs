namespace Overspot;

internal static class WindowRules
{
    internal static bool PlayerClass(string name) =>
        name is "SpotifyMainWindow" or "Chrome_WidgetWin_0" or "Chrome_WidgetWin_1" or "Chrome_WidgetWin_2";

    internal static bool HiddenPlayer(string? fileName, bool hasMainWindow, bool originalVisible) =>
        !hasMainWindow && !originalVisible && string.Equals(fileName, "Spotify.exe", System.StringComparison.OrdinalIgnoreCase);

    internal static bool Minimize(bool toggle, bool foreground, bool minimized) =>
        toggle && foreground && !minimized;
}
