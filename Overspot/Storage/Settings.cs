using System;
using System.IO;
using System.Text.Json;

namespace Overspot;

internal sealed class Settings
{
    public int? X { get; set; }
    public int? Y { get; set; }
    public Mode Startup { get; set; }
    public string Hotkey { get; set; } = "Ctrl+Alt+O";
    public bool Animations { get; set; } = true;
    public bool English { get; set; } = true;
    public string? Language { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string Locale => Language is "en" or "ru" or "fr" or "it" or "es" ? Language : English ? "en" : "ru";
    public bool AutoColor { get; set; }
    public bool ShowArtist { get; set; } = true;
    internal const string DefaultColor = "#11141A";
    internal static readonly (string Name, string Value)[] Colors =
    [
        ("Graphite", DefaultColor), ("Black", "#000000"),
        ("Ocean", "#123A68"), ("Indigo", "#3A2869"),
        ("Emerald", "#0A493C"), ("Teal", "#115669"),
        ("Cherry", "#6A203D"), ("Amber", "#69411C")
    ];
    public string BackgroundColor { get; set; } = DefaultColor;
    public double Opacity { get; set; } = 0.88;
    public double Scale { get; set; } = 1;
    public bool RunAtLogin { get; set; }
    public string? SpotifyPath { get; set; }

    internal static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Overspot");
    private static readonly string FileName = Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter<Mode>() }
    };

    internal void Validate()
    {
        Opacity = double.IsFinite(Opacity) ? Math.Clamp(Opacity, .1, 1) : .88;
        if (BackgroundColor is not { Length: 7 } || BackgroundColor[0] != '#' ||
            !uint.TryParse(BackgroundColor.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture, out _))
            BackgroundColor = DefaultColor;
        BackgroundColor = BackgroundColor.ToUpperInvariant();
        Scale = double.IsFinite(Scale) ? Math.Clamp(Scale, .75, 2) : 1;
        if (!Enum.IsDefined(Startup)) Startup = Mode.Compact;
        if (string.IsNullOrWhiteSpace(Hotkey)) Hotkey = "Ctrl+Alt+O";
    }

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FileName))
            {
                var value = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FileName), Options) ?? new();
                value.Validate();
                return value;
            }
        }
        catch (Exception e) { Log.Error("settings.read", e); }
        return new();
    }

    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(this, Options));
            File.Move(FileName + ".tmp", FileName, true);
            return true;
        }
        catch (Exception e) { Log.Error("settings.write", e); return false; }
    }
}

internal static class Log
{
    private static readonly object Gate = new();
    public static void Error(string area, Exception e)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Settings.Folder);
                var file = Path.Combine(Settings.Folder, "overspot.log");
                if (File.Exists(file) && new FileInfo(file).Length >= 512 * 1024)
                    File.Move(file, file + ".old", true);
                File.AppendAllText(file, $"{DateTimeOffset.Now:O} {area} {e.GetType().Name} 0x{e.HResult:X8} {e.Message}{Environment.NewLine}");
            }
        }
        catch { /* Logging must also work on a read-only profile by failing silently. */ }
    }
}
