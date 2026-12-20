using System;
using System.Drawing;
using System.Windows.Forms;

namespace Overspot;

internal sealed class Tray : IDisposable
{
    private readonly Settings settings;
    private readonly Island island;
    private readonly Hotkeys keys;
    private readonly Action toggle;
    private readonly Action exit;
    private readonly Action<Command> command;
    private readonly ContextMenuStrip menu = new();
    private readonly NotifyIcon icon;
    private readonly Icon image;
    internal Snapshot Model { get; set; } = new(State.Connecting, Track.Empty);

    public Tray(Settings settings, Island island, Hotkeys keys, Action toggle, Action exit, Action<Command> command)
    {
        this.settings = settings;
        this.island = island;
        this.keys = keys;
        this.toggle = toggle;
        this.exit = exit;
        this.command = command;
        image = Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? (Icon)SystemIcons.Application.Clone();
        menu.Opening += (_, args) => { Build(); args.Cancel = false; };
        icon = new NotifyIcon { Text = "Overspot", Icon = image, ContextMenuStrip = menu, Visible = true };
        icon.MouseClick += (_, args) => { if (args.Button == MouseButtons.Left) toggle(); };
    }
    public void ShowMenu() => menu.Show(Cursor.Position);
    public void Alert(string text) => icon.ShowBalloonTip(3500, "Overspot", text, ToolTipIcon.Info);

    private void Save()
    {
        island.ApplySettings();
        if (!settings.Save()) Alert(Lang.Get("SettingsError"));
    }
    private static ToolStripMenuItem Item(string name, Action run, bool check = false) =>
        new(name, null, (_, _) => run()) { Checked = check };
    private ToolStripMenuItem Sub(string title)
    {
        var sub = new ToolStripMenuItem(title);
        menu.Items.Add(sub);
        return sub;
    }
    private void Build()
    {
        while (menu.Items.Count > 0)
        {
            var old = menu.Items[0];
            menu.Items.RemoveAt(0);
            old.Dispose();
        }
        var items = menu.Items;
        var show = Item(island.Presented ? Lang.Get("Hide") : Lang.Get("Show"), toggle);
        show.ShortcutKeyDisplayString = keys.Current ?? "";
        items.Add(show);
        items.Add(Item(island.IsExpanded ? Lang.Get("Collapse") : Lang.Get("Expand"), () =>
        {
            island.Expand(!island.IsExpanded);
            if (!island.Presented) toggle();
        }));
        items.Add(Item(Lang.Get("OpenSpotify"), () =>
        {
            if (!WindowsShell.OpenSpotify(settings.SpotifyPath)) Alert(Lang.Get("OpenError"));
        }));
        if (island.SpotifyConnected)
            items.Add(Item(Lang.Get("Disconnect"), island.DisconnectSpotify));
        else items.Add(Item(Lang.Get("Setup"), () =>
        {
            if (!island.Presented) toggle();
            island.SetupSpotify();
        }));
        foreach (var (cmd, name) in new[] {
            (Command.Previous, Lang.Get("Previous")),
            (Command.PlayPause, Model.Playing ? Lang.Get("Pause") : Lang.Get("Play")),
            (Command.Next, Lang.Get("Next")) })
        {
            if (Model.Allows(cmd)) items.Add(Item(name, () => command(cmd)));
        }
        items.Add(new ToolStripSeparator());
        var start = Sub(Lang.Get("Startup"));
        foreach (var (mode, text) in new[] {
            (Mode.Compact, Lang.Get("Compact")), (Mode.Expanded, Lang.Get("Expanded")), (Mode.Hidden, Lang.Get("Tray")) })
            start.DropDownItems.Add(Item(text, () => { settings.Startup = mode; Save(); }, settings.Startup == mode));
        start.DropDownItems.Add(new ToolStripSeparator());
        start.DropDownItems.Add(Item(Lang.Get("Autostart"), () =>
        {
            if (WindowsShell.SetLogin(!settings.RunAtLogin)) { settings.RunAtLogin = !settings.RunAtLogin; Save(); }
            else Alert(Lang.Get("AutostartDenied"));
        }, settings.RunAtLogin));

        var hotkeys = Sub(Lang.Get("Toggle"));
        foreach (var key in new[] { "Ctrl+Alt+O", "Ctrl+Alt+S", "Ctrl+Shift+Space", "Alt+Shift+O", "Ctrl+Alt+F9" })
            hotkeys.DropDownItems.Add(Item(key, () =>
            {
                if (!keys.Register(key)) { Alert(Lang.Get("InUse")); return; }
                settings.Hotkey = key;
                Save();
            }, keys.Current == key));
        var appearance = Sub(Lang.Get("Appearance"));
        appearance.DropDownItems.Add(Item(Lang.Get("Motion"), () => { settings.Animations = !settings.Animations; Save(); }, settings.Animations));
        appearance.DropDownItems.Add(Item(Lang.Get("CompactArtist"), () => { settings.ShowArtist = !settings.ShowArtist; Save(); }, settings.ShowArtist));
        var scale = new ToolStripMenuItem(Lang.Get("Scale"));
        foreach (var n in new[] { 75, 90, 100, 110, 125, 150, 175, 200 })
            scale.DropDownItems.Add(Item(n + " %", () => { settings.Scale = n / 100d; Save(); }, settings.Scale == n / 100d));
        appearance.DropDownItems.Add(scale);
        var opacity = new ToolStripMenuItem(Lang.Get("BackgroundOpacity"));
        foreach (var n in new[] { 0, 12, 20, 30, 40, 50, 60, 70, 80, 90 })
            opacity.DropDownItems.Add(Item(n + " %", () => { settings.Opacity = (100 - n) / 100d; Save(); },
                Math.Round((1 - settings.Opacity) * 100) == n));
        appearance.DropDownItems.Add(opacity);
        appearance.DropDownItems.Add(Item(Lang.Get("Auto"), () => { settings.AutoColor = !settings.AutoColor; Save(); }, settings.AutoColor));
        var colors = new ToolStripMenuItem(Lang.Get("Color"));
        foreach (var (name, hex) in Settings.Colors)
            colors.DropDownItems.Add(Item(Lang.Get(name), () => { settings.AutoColor = false; settings.BackgroundColor = hex; Save(); }, !settings.AutoColor && settings.BackgroundColor == hex));
        colors.DropDownItems.Add(Item(Lang.Get("Custom"), () =>
        {
            using var picker = new ColorDialog { Color = ColorTranslator.FromHtml(settings.BackgroundColor), FullOpen = true };
            if (picker.ShowDialog() != DialogResult.OK) return;
            Color c = picker.Color;
            settings.AutoColor = false;
            settings.BackgroundColor = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            Save();
        }));
        appearance.DropDownItems.Add(colors);
        appearance.DropDownItems.Add(Item(Lang.Get("ResetTheme"), () =>
        {
            settings.AutoColor = false;
            settings.BackgroundColor = Settings.DefaultColor;
            settings.Opacity = .88;
            Save();
        }));
        appearance.DropDownItems.Add(Item(Lang.Get("Recenter"), () => { settings.X = settings.Y = null; Save(); }));
        items.Add(new ToolStripSeparator());
        items.Add(Item(Lang.Get("Quit"), exit));
    }
    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
        image.Dispose();
    }
}
