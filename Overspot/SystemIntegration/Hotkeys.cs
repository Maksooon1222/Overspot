using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Overspot;

internal sealed class Hotkeys(nint hwnd) : IDisposable
{
    private int id;
    internal string? Current { get; private set; }
    public bool Matches(nint value) => id != 0 && value == id;
    public bool Register(string value)
    {
        if (value == Current) return true;
        var parts = value.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length < 2 || !Enum.TryParse<Keys>(parts[^1], true, out var key)
            || !Enum.IsDefined(key) || key < Keys.Space || key > Keys.OemClear) return false;
        uint modifiers = 0x4000; // MOD_NOREPEAT
        foreach (var part in parts[..^1])
        {
            uint bit = part.ToLowerInvariant() switch { "alt" => 1, "ctrl" => 2, "shift" => 4, "win" => 8, _ => 0 };
            if (bit == 0) return false;
            modifiers |= bit;
        }
        int next = id == 91 ? 92 : 91;
        if (!RegisterHotKey(hwnd, next, modifiers, (uint)key)) return false;
        if (id != 0) UnregisterHotKey(hwnd, id);
        id = next;
        Current = value;
        return true;
    }
    public void Dispose()
    {
        if (id != 0) UnregisterHotKey(hwnd, id);
        id = 0;
    }
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint window, int id);
}
