using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace Overspot;

public partial class App : Application
{
    private Mutex? instance;
    private Island island = null!;
    private Hotkeys? keys;
    private Tray? tray;
    private MediaSession? media;
    private HwndSource? source;
    private bool locked, visible, ready, exiting;
    private static readonly uint Wake = RegisterWindowMessage("Overspot.Show.66C77DDE");

    internal static void Translate(string language)
    {
        Lang.Code = language;
        foreach (var key in Lang.Keys) Current.Resources["ui." + key] = Lang.Get(key);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        instance = new Mutex(false, @"Local\Overspot.66C77DDE", out var created);
        if (!created)
        {
            if (Wake != 0) PostMessage(0xffff, Wake, 0, 0);
            Shutdown();
            return;
        }
        try
        {
            var settings = Settings.Load();
            Translate(settings.Locale);
            settings.RunAtLogin = WindowsShell.LoginEnabled();
            island = new Island(settings);
            MainWindow = island;
            var hwnd = new WindowInteropHelper(island).EnsureHandle();
            source = HwndSource.FromHwnd(hwnd);
            source?.AddHook(Messages);
            // A regular taskbar window. Suppress activation only for clicks inside the overlay.
            SetWindowLong(hwnd, -20, (GetWindowLong(hwnd, -20) & ~0x08000080) | 0x40000);
            island.Attach(hwnd);
            keys = new Hotkeys(hwnd);
            bool registered = keys.Register(settings.Hotkey);
            visible = settings.Startup != Mode.Hidden;
            island.Expand(settings.Startup == Mode.Expanded, false);
            ApplyVisibility();
            media = new MediaSession(Dispatcher, snapshot =>
            {
                island.Render(snapshot);
                if (tray != null) tray.Model = snapshot;
            }, message =>
            {
                if (island.Presented) island.Notify(message);
                else tray?.Alert(message);
            });
            tray = new Tray(settings, island, keys, Toggle, island.Close, cmd => media.Execute(cmd));
            island.TransportRequested += media.Execute;
            media.SeekRejected += island.CancelRejectedSeek;
            island.ContextRequested += tray.ShowMenu;
            island.Closed += async (_, _) =>
            {
                if (!ready || exiting || Dispatcher.HasShutdownStarted) return;
                exiting = true;
                visible = false;
                media?.Dispose();
                media = null;
                tray?.Dispose();
                tray = null;
                try
                {
                    if (Array.IndexOf(e.Args, "--keep-spotify") < 0)
                        await SpotifyWindows.CloseAsync();
                }
                finally { Shutdown(); }
            };
            if (!registered) tray.Alert(Lang.Get("ShortcutUnavailable"));
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPower;
            SystemEvents.DisplaySettingsChanged += OnDisplay;
            settings.Save();
            media.Start();
            ready = true;
        }
        catch (Exception ex)
        {
            Log.Error("startup", ex);
            MessageBox.Show(Lang.Get("StartupError"), "Overspot",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void Toggle()
    {
        visible = !island.Presented;
        ApplyVisibility(restore: true);
    }
    private void ApplyVisibility(bool restore = false)
    {
        if (exiting) return;
        if (visible && !locked)
        {
            island.Reposition();
            if (!island.IsVisible) island.Show();
            if (restore && island.WindowState == WindowState.Minimized) island.WindowState = WindowState.Normal;
            island.Reposition();
        }
        else island.Hide();
    }

    private nint Messages(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (exiting) return 0;
        if (msg == 0x112 && (wParam.ToInt64() & 0xfff0) == 0xf020 && island.AnimateMinimize())
        { handled = true; return 0; }
        if (msg == 0x0021 && island.Presented) // WM_MOUSEACTIVATE
        {
            handled = true;
            return 3; // MA_NOACTIVATE leaves keyboard input with the foreground game.
        }
        if (msg == 0x0312 && keys?.Matches(wParam) == true)
        {
            handled = true;
            Dispatcher.InvokeAsync(Toggle);
        }
        else if (Wake != 0 && msg == Wake)
            Dispatcher.InvokeAsync(() => { visible = true; ApplyVisibility(restore: true); });
        else if (msg is 0x007e or 0x001a)
            Dispatcher.InvokeAsync(() => island.Reposition());
        return 0;
    }

    private void OnDisplay(object? sender, EventArgs e) => Dispatcher.InvokeAsync(() => island.Reposition());
    private void OnPower(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) Dispatcher.InvokeAsync(() => { media?.Reconnect(); ApplyVisibility(); });
    }
    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e) => Dispatcher.InvokeAsync(() =>
    {
        if (e.Reason == SessionSwitchReason.SessionLock) locked = true;
        else if (e.Reason == SessionSwitchReason.SessionUnlock) { locked = false; media?.Reconnect(); }
        else return;
        ApplyVisibility();
    });
    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPower;
        SystemEvents.DisplaySettingsChanged -= OnDisplay;
        media?.Dispose();
        keys?.Dispose();
        tray?.Dispose();
        tray = null;
        instance?.Dispose();
        base.OnExit(e);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(nint hwnd, int index, int value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);
}
