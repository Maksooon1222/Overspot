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
        if (!settings.Save()) Alert("Не удалось сохранить настройки");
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
        var show = Item(island.IsVisible ? "Скрыть" : "Показать", toggle);
        show.ShortcutKeyDisplayString = keys.Current ?? "";
        items.Add(show);
        items.Add(Item(island.IsExpanded ? "Свернуть" : "Развернуть", () =>
        {
            island.Expand(!island.IsExpanded);
            if (!island.IsVisible) toggle();
        }));
        items.Add(Item("Открыть Spotify", () =>
        {
            if (!WindowsShell.OpenSpotify(settings.SpotifyPath)) Alert("Не удалось открыть Spotify");
        }));
        foreach (var (cmd, name) in new[] {
            (Command.Previous, "Предыдущий трек"),
            (Command.PlayPause, Model.Playing ? "Пауза" : "Воспроизвести"),
            (Command.Next, "Следующий трек") })
        {
            if (Model.Allows(cmd)) items.Add(Item(name, () => command(cmd)));
        }
        items.Add(new ToolStripSeparator());
        var start = Sub("При запуске");
        foreach (var (mode, text) in new[] {
            (Mode.Compact, "Компактно"), (Mode.Expanded, "Развёрнуто"), (Mode.Hidden, "В трее") })
            start.DropDownItems.Add(Item(text, () => { settings.Startup = mode; Save(); }, settings.Startup == mode));
        start.DropDownItems.Add(new ToolStripSeparator());
        start.DropDownItems.Add(Item("Запускать вместе с Windows", () =>
        {
            if (WindowsShell.SetLogin(!settings.RunAtLogin)) { settings.RunAtLogin = !settings.RunAtLogin; Save(); }
            else Alert("Windows не разрешила изменить автозапуск");
        }, settings.RunAtLogin));

        var hotkeys = Sub("Показать или скрыть");
        foreach (var key in new[] { "Ctrl+Alt+O", "Ctrl+Alt+S", "Ctrl+Shift+Space", "Alt+Shift+O", "Ctrl+Alt+F9" })
            hotkeys.DropDownItems.Add(Item(key, () =>
            {
                if (!keys.Register(key)) { Alert("Сочетание занято. Выберите другое."); return; }
                settings.Hotkey = key;
                Save();
            }, keys.Current == key));
        var appearance = Sub("Оформление");
        appearance.DropDownItems.Add(Item("Анимации", () => { settings.Animations = !settings.Animations; Save(); }, settings.Animations));
        appearance.DropDownItems.Add(Item("Исполнитель в компактном режиме", () => { settings.ShowArtist = !settings.ShowArtist; Save(); }, settings.ShowArtist));
        var scale = new ToolStripMenuItem("Масштаб");
        foreach (var n in new[] { 75, 90, 100, 110, 125, 150, 175, 200 })
            scale.DropDownItems.Add(Item(n + " %", () => { settings.Scale = n / 100d; Save(); }, settings.Scale == n / 100d));
        appearance.DropDownItems.Add(scale);
        var opacity = new ToolStripMenuItem("Прозрачность фона");
        foreach (var n in new[] { 0, 12, 20, 30, 40, 50, 60, 70, 80, 90 })
            opacity.DropDownItems.Add(Item(n + " %", () => { settings.Opacity = (100 - n) / 100d; Save(); },
                Math.Round((1 - settings.Opacity) * 100) == n));
        appearance.DropDownItems.Add(opacity);
        appearance.DropDownItems.Add(Item("Фон по обложке", () => { settings.AutoColor = !settings.AutoColor; Save(); }, settings.AutoColor));
        var colors = new ToolStripMenuItem("Цвет фона");
        foreach (var (name, hex) in Settings.Colors)
            colors.DropDownItems.Add(Item(name, () => { settings.AutoColor = false; settings.BackgroundColor = hex; Save(); }, !settings.AutoColor && settings.BackgroundColor == hex));
        colors.DropDownItems.Add(Item("Другой цвет…", () =>
        {
            using var picker = new ColorDialog { Color = ColorTranslator.FromHtml(settings.BackgroundColor), FullOpen = true };
            if (picker.ShowDialog() != DialogResult.OK) return;
            Color c = picker.Color;
            settings.AutoColor = false;
            settings.BackgroundColor = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            Save();
        }));
        appearance.DropDownItems.Add(colors);
        appearance.DropDownItems.Add(Item("Сбросить цвет и прозрачность", () =>
        {
            settings.AutoColor = false;
            settings.BackgroundColor = Settings.DefaultColor;
            settings.Opacity = .88;
            Save();
        }));
        appearance.DropDownItems.Add(Item("Вернуть в центр сверху", () => { settings.X = settings.Y = null; Save(); }));
        items.Add(new ToolStripSeparator());
        items.Add(Item("Закрыть Overspot и Spotify", exit));
    }
    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
        image.Dispose();
    }
}
