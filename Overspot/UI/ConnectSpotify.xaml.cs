using System;
using System.Diagnostics;
using System.Net.Sockets;
using System.Threading;
using System.Windows;
using System.Windows.Input;

namespace Overspot;

public partial class ConnectSpotify : Window
{
    private readonly SpotifyLogin login;
    private readonly SpotifyLibrary library;
    private readonly CancellationTokenSource lifetime = new();

    internal ConnectSpotify(SpotifyLogin login, SpotifyLibrary library)
    {
        this.login = login;
        this.library = library;
        MaxHeight = SystemParameters.WorkArea.Height - 24;
        InitializeComponent();
        RedirectText.Text = SpotifyLogin.Redirect;
        Closed += (_, _) => lifetime.Cancel();
    }

    private void Copy(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(SpotifyLogin.Redirect); Hint.Text = Lang.Get("Copied"); }
        catch { Hint.Text = Lang.Get("ClipboardError"); }
    }

    private void MoveDialog(object sender, MouseButtonEventArgs e) => DragMove();

    private void Dashboard(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://developer.spotify.com/dashboard") { UseShellExecute = true }); }
        catch { Hint.Text = Lang.Get("DashboardAddress"); }
    }

    private async void Start(object sender, RoutedEventArgs e)
    {
        SignIn.IsEnabled = Client.IsEnabled = false;
        Hint.Text = Lang.Get("BrowserPrompt");
        try
        {
            await login.Login(Client.Text.Trim(), lifetime.Token);
            try { await library.Profile(lifetime.Token); }
            catch { login.Disconnect(); throw; }
            if (!lifetime.IsCancellationRequested) DialogResult = true;
        }
        catch (SpotifyError ex) { Hint.Text = ex.Message; }
        catch (SocketException) { Hint.Text = Lang.Get("PortBusy"); }
        catch (OperationCanceledException) { Hint.Text = Lang.Get("Expired"); }
        catch { Hint.Text = Lang.Get("LoginFailed"); }
        finally { SignIn.IsEnabled = Client.IsEnabled = true; }
    }
}
