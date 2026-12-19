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
            settings.RunAtLogin = WindowsShell.LoginEnabled();
            island = new Island(settings);
            MainWindow = island;
            var hwnd = new WindowInteropHelper(island).EnsureHandle();
            source = HwndSource.FromHwnd(hwnd);
            source?.AddHook(Messages);
            // WS_EX_TOOLWINDOW and WS_EX_NOACTIVATE keep focus in the user's app.
            SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x80 | 0x08000000);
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
                if (island.IsVisible) island.Notify(message);
                else tray?.Alert(message);
            });
            tray = new Tray(settings, island, keys, Toggle, island.Close, cmd => media.Execute(cmd));
            island.TransportRequested += media.Execute;
            media.SeekRejected += island.CancelRejectedSeek;
            island.HideRequested += Toggle;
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
            if (!registered) tray.Alert("Горячая клавиша недоступна. Выберите другую в меню значка Overspot.");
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
            MessageBox.Show("Не удалось запустить Overspot. Журнал в %LOCALAPPDATA%\\Overspot.", "Overspot",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void Toggle() { visible = !visible; ApplyVisibility(); }
    private void ApplyVisibility()
    {
        if (exiting) return;
        if (visible && !locked)
        {
            island.Reposition();
            island.Show();
            island.Reposition();
        }
        else island.Hide();
    }

    private nint Messages(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (exiting) return 0;
        if (msg == 0x0312 && keys?.Matches(wParam) == true)
        {
            handled = true;
            Dispatcher.InvokeAsync(Toggle);
        }
        else if (Wake != 0 && msg == Wake)
            Dispatcher.InvokeAsync(() => { visible = true; ApplyVisibility(); });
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
