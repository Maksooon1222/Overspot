using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Threading;

namespace Overspot;

public partial class Island
{
    private readonly SpotifyLogin login = SpotifyCredentials.Load();
    private readonly DispatcherTimer sync = new() { Interval = TimeSpan.FromSeconds(25) };
    private SpotifyLibrary library = null!;
    private (string Title, string Artist)? song;
    private LibraryTrack? current;
    private CancellationTokenSource? work;
    private bool busy, connecting, uncertain;
    private long songRevision, verifiedAt;
    private bool menuActive, writing;
    // If the first click arrives during a background track lookup, use its result.
    private bool? queuedOpen;
    internal bool SpotifyConnected => login.Connected;

    private void InitLibrary()
    {
        library = new(SpotifyLogin.Http, login.Token);
        sync.Tick += (_, _) =>
        {
            if (song == null || work != null || fetchingRows != null || !login.Connected || connecting) return;
            RunLibrary(async ct =>
            {
                var refreshed = await Resolve(ct);
                if (ListsPopup.IsOpen) await LoadRows(refreshed.Uri, ct, true);
            }, silent: true);
        };
        Closed += (_, _) => { sync.Stop(); CancelWork(); CloseLists(); };
    }

    private void CancelWork()
    {
        queuedOpen = null;
        var old = work;
        work = null;
        old?.Cancel();
        old?.Dispose();
        busy = writing = false;
    }

    internal void DisconnectSpotify()
    {
        CancelWork();
        CloseLists();
        current = null;
        try { login.Disconnect(); library.Reset(); Notify(Lang.Get("Disconnected")); }
        catch { Notify(Lang.Get("DisconnectError")); }
        PaintLibrary();
    }

    internal void SetupSpotify()
    {
        if (!Presented || connecting || login.Connected) return;
        if (ConnectAccount() && song != null) RunLibrary(async ct => { await Resolve(ct); }, silent: true);
    }

    private bool ConnectAccount()
    {
        connecting = true;
        PaintLibrary();
        try
        {
            library.Reset();
            if (new ConnectSpotify(login, library) { Owner = this }.ShowDialog() != true) return false;
            Notify(Lang.Get("Connected"));
            return true;
        }
        catch { Notify(Lang.Get("WindowError")); return false; }
        finally { connecting = false; PaintLibrary(); }
    }

    private void RefreshLibrary()
    {
        (string, string)? next = Presented && model.State is State.Playing or State.Paused &&
            model.Track.Title != "" && model.Track.Artist != "" ? (model.Track.Title, model.Track.Artist) : null;
        if (song == next) return;
        songRevision++;
        CancelWork();
        CloseLists();
        current = null;
        uncertain = false;
        song = next;
        PaintLibrary();
        if (song != null && login.Connected && !connecting)
            RunLibrary(async ct =>
            {
                await Resolve(ct);
            }, silent: true);
    }

    private bool menuDark = true;
    private Brush MenuInk => menuDark ? Brushes.White : Brushes.Black;
    private Brush MenuCheck => Solid(menuDark ? "#1ED760" : "#006B38");
    private Brush Ink => lightText != false ? Brushes.White : Brushes.Black;
    private Brush SavedColor => Solid(lightText != false ? "#1ED760" : "#006B38");

    private void PaintLibrary(bool transition = false)
    {
        bool available = song.HasValue;
        sync.IsEnabled = available && login.Connected && !connecting;
        SaveSmall.Visibility = SaveFull.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        CompactInfo.Width = available ? 118 : 146;
        bool liked = current?.Liked == true;
        MarkSmall.Show(liked, Ink, SavedColor, transition && Motion);
        MarkFull.Show(liked, Ink, SavedColor, transition && Motion);
        MarkRow.Show(liked, MenuInk, MenuCheck, transition && Motion);
        SaveSmall.ToolTip = SaveFull.ToolTip = !login.Connected ? Lang.Get("ConnectTip") :
            liked ? Lang.Get("Manage") : Lang.Get("LikeTip");
        if (login.Connected && uncertain)
            SaveSmall.ToolTip = SaveFull.ToolTip = Lang.Get("Retry");
        MarkSmall.Opacity = MarkFull.Opacity = login.Connected && uncertain ? .55 : 1;
        LikedRow.ToolTip = liked ? Lang.Get("Remove") : Lang.Get("Like");

        SaveSmall.IsEnabled = SaveFull.IsEnabled = !busy && !connecting && queuedOpen == null;
        FinishLists.IsEnabled = !writing;
        ListRows.IsEnabled = LikedRow.IsEnabled = !busy;
        TextElement.SetForeground(PlaylistPanel, MenuInk);
        LikedTitle.Foreground = MenuInk;
        MenuGlass.Background = Glass.Background;
        MenuGlass.Opacity = Math.Max(.80, settings.Opacity);
        UpdateIndicator();
    }

    private async void RunLibrary(Func<CancellationToken, Task> action, bool silent = false, bool mutation = false)
    {
        if (busy || connecting) return;
        CancelWork();
        var operation = work = new();
        writing = mutation;
        busy = !silent;
        if (ListsPopup.IsOpen && !silent) ListSong.Text = ListSong.ToolTip as string;
        PaintLibrary();
        try { await action(operation.Token); }
        catch (Exception ex)
        {
            if (work != operation) return;
            string text = ex is SpotifyError ? ex.Message : Lang.Get("NoResponse");
            if (!login.Connected) { current = null; library.Reset(); CloseLists(); }
            if (ListsPopup.IsOpen) ListSong.Text = text;
            else if (!silent || queuedOpen != null) Notify(text);
            queuedOpen = null;
        }
        finally
        {
            if (work == operation)
            {
                work = null;
                operation.Dispose();
                busy = writing = false;
                var open = queuedOpen;
                queuedOpen = null;
                PaintLibrary();
                if (open.HasValue) StartSave(open.Value);
                else ScanVisible();
            }
        }
    }

    private async Task<LibraryTrack> Resolve(CancellationToken ct)
    {
        var info = song!.Value;
        LibraryTrack result;
        try { result = await library.Current(info.Title, info.Artist, ct, starting: current == null); }
        catch
        {
            if (!ct.IsCancellationRequested) uncertain = true;
            throw;
        }
        ct.ThrowIfCancellationRequested();
        if (ListsPopup.IsOpen && current?.Uri != result.Uri) CloseLists();
        uncertain = false;
        verifiedAt = Environment.TickCount64;
        current = result;
        PaintLibrary();
        return result;
    }

    private void SaveTrack(object sender, RoutedEventArgs e) => StartSave(current?.Liked == true);
    private void ChooseLists(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        StartSave(true);
    }

    private void StartSave(bool listsOnly)
    {
        if (song == null || busy || connecting) return;
        if (menuActive) { CloseLists(); return; }
        if (work != null)
        {
            queuedOpen ??= listsOnly;
            PaintLibrary();
            return;
        }
        if (!login.Connected)
        {
            long before = songRevision;
            if (!ConnectAccount()) return;
            if (before != songRevision)
            {
                Notify(Lang.Get("Changed"));
                return;
            }
        }
        RunLibrary(async ct =>
        {
            var track = current != null && !uncertain && Environment.TickCount64 - verifiedAt < 15000
                ? current : await Resolve(ct);
            if (!track.Liked && !listsOnly) await SetLiked(track, ct);
            notice.Stop();
            Notice.Visibility = Visibility.Collapsed;
            ListSong.Text = song!.Value.Title + " · " + song.Value.Artist;
            ListSong.ToolTip = ListSong.Text;
            PlaylistPanel.Height = 126;
            ListsScroll.ScrollToTop();
            ListsPopup.PopupAnimation = Motion ? PopupAnimation.Fade : PopupAnimation.None;
            menuActive = true;
            ListsPopup.IsOpen = true;
            PaintLibrary();
            FetchRows(track.Uri);
        });
    }

    private async Task SetLiked(LibraryTrack track, CancellationToken ct)
    {
        await library.SetLiked(track.Uri, !track.Liked, ct);
        ct.ThrowIfCancellationRequested();
        uncertain = false;
        verifiedAt = Environment.TickCount64;
        current = track with { Liked = !track.Liked };
        PaintLibrary(true);
    }

    private void ToggleLiked(object sender, RoutedEventArgs e)
    {
        if (current is not { } track || busy) return;
        if (!AcceptPress(LikedRow)) return;
        RunLibrary(ct => SetLiked(track, ct), mutation: true);
    }

    private object? lastPress;
    private long pressTime;
    private bool AcceptPress(object target)
    {
        long now = Environment.TickCount64;
        if (lastPress == target && now - pressTime < 350) return false;
        lastPress = target;
        pressTime = now;
        return true;
    }

    private void DoneLists(object sender, RoutedEventArgs e) => CloseLists();
    private void CloseLists()
    {
        if (!menuActive) return;
        ListsPopup.IsOpen = false;
        ReleaseMenu();
    }

    private void ListsClosed(object? sender, EventArgs e)
    {
        if (!ListsPopup.IsOpen) ReleaseMenu();
    }

    private void ReleaseMenu()
    {
        if (!menuActive) return;
        lastPress = null;
        menuActive = false;
        fetchingRows?.Cancel();
        fetchingRows = null;
        CancelWork();
        ClearRows();
        PaintLibrary();
    }
}
