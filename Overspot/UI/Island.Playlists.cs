using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Overspot;

public partial class Island
{
    private sealed class Row(Playlist list, Button button, SaveGlyph icon, Grid cover)
    {
        internal Playlist List = list;
        internal readonly Button Button = button;
        internal readonly SaveGlyph Icon = icon;
        internal readonly Grid Cover = cover;
        internal bool Checked, Saved;
        internal bool ImageRequested;
    }

    private readonly List<Row> playlistRows = new();
    private CancellationTokenSource? scan, fetchingRows;

    // Loading playlists must not disable the independent Liked Songs action.
    private async void FetchRows(string uri)
    {
        using var request = new CancellationTokenSource();
        fetchingRows = request;
        UpdateIndicator();
        try { await LoadRows(uri, request.Token, false); }
        catch (Exception ex)
        {
            if (!request.IsCancellationRequested)
                ListSong.Text = ex is SpotifyError ? ex.Message : Lang.Get("NoResponse");
        }
        finally
        {
            if (fetchingRows == request)
            {
                fetchingRows = null;
                UpdateIndicator();
                ScanVisible();
            }
        }
    }

    private void UpdateIndicator()
    {
        bool active = ListsPopup.IsOpen && (busy || scan != null || fetchingRows != null);
        ListProgress.Visibility = active ? Visibility.Visible : Visibility.Hidden;
        ListProgress.IsIndeterminate = active && Motion;
        ListProgress.Value = active ? 65 : 0;
    }

    private void StopScan()
    {
        var old = scan;
        scan = null;
        old?.Cancel();
        old?.Dispose();
        UpdateIndicator();
    }

    private void ClearRows()
    {
        StopScan();
        playlistRows.Clear();
        ListRows.Children.Clear();
    }

    private async Task LoadRows(string uri, CancellationToken ct, bool refresh)
    {
        var lists = await library.Choices(ct);
        ct.ThrowIfCancellationRequested();
        if (!ListsPopup.IsOpen || current?.Uri != uri) return;
        if (refresh && lists.Select(x => (x.Id,x.Name)).SequenceEqual(playlistRows.Select(r => (r.List.Id,r.List.Name))))
        {
            StopScan();
            for (int i = 0; i < lists.Count; i++)
            {
                var row = playlistRows[i];
                if (lists[i].Snapshot == "" || lists[i].Snapshot != row.List.Snapshot)
                    row.Checked = false;
                row.List = lists[i];
            }
            return;
        }
        var offset = ListsScroll.VerticalOffset;
        ClearRows();
        PlaylistPanel.Height = 126 + 46 * Math.Min(4, lists.Count);
        ListsScroll.Padding = new Thickness(2,0,2,0);
        foreach (var list in lists) AddRow(list, uri);
        if (refresh) ListsScroll.ScrollToVerticalOffset(offset);
    }

    private void AddRow(Playlist list, string uri)
    {
        var cover = new Grid { Width = 32, Height = 32, HorizontalAlignment = HorizontalAlignment.Left };
        cover.Children.Add(new Border { CornerRadius = new CornerRadius(7), Background = Solid("#282EA886"),
            Child = new Path { Data = (Geometry)FindResource("note"), Fill = MenuInk, Stretch = Stretch.Uniform,
                Width = 15, Height = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
        var label = new TextBlock { Text = list.Name, FontSize = 14, Margin = new Thickness(42,0,42,0),
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var icon = new SaveGlyph { Width = 22, Height = 22 };
        icon.Show(false, MenuInk, MenuCheck, false);
        var button = new Button { HorizontalAlignment = HorizontalAlignment.Right, ToolTip = list.Name,
            Style = (Style)FindResource("iconButton"), Content = icon };
        var container = new Border { Height = 42, CornerRadius = new CornerRadius(11),
            Background = Solid("#1CFFFFFF"), BorderBrush = Solid("#28FFFFFF"), BorderThickness = new Thickness(1),
            Margin = new Thickness(0,2,0,2), Padding = new Thickness(14,0,6,0),
            Child = new Grid { Children = { cover, label, button } } };
        label.Foreground = MenuInk;
        label.ToolTip = list.Name;
        var row = new Row(list, button, icon, cover);
        button.Click += (_, _) =>
        {
            if (busy || current?.Uri != uri || !AcceptPress(button)) return;
            StopScan();
            RunLibrary(async ct =>
            {
                bool desired = !row.Saved;
                await library.SetMembership(row.List, uri, ct, desired);
                ct.ThrowIfCancellationRequested();
                MarkMembership(row, desired, true);
            }, mutation: true);
        };
        playlistRows.Add(row);
        ListRows.Children.Add(container);
    }

    private void MarkMembership(Row row, bool saved, bool animate = false)
    {
        row.Checked = true;
        row.Icon.Show(saved, MenuInk, MenuCheck, animate && Motion);
        row.Saved = saved;
    }


    private bool VisibleRow(Row row)
    {
        if (!row.Button.IsVisible || !row.Button.IsArrangeValid) return false;
        double y = row.Button.TranslatePoint(new Point(), ListsScroll).Y;
        return y < ListsScroll.ViewportHeight && y + row.Button.ActualHeight > 0;
    }

    private void ListViewportChanged(object sender, ScrollChangedEventArgs e) => ScanVisible();

    // Serial checks only for visible rows. A versioned Spotify snapshot can be reused
    // across menu openings. A write can reuse a check for at most four seconds.
    private async void ScanVisible()
    {
        if (!ListsPopup.IsOpen || busy || scan != null || current is not { } track ||
            !playlistRows.Any(r => !r.Checked && VisibleRow(r))) return;
        var batch = scan = new();
        var ct = batch.Token;
        UpdateIndicator();
        try
        {
            while (playlistRows.FirstOrDefault(r => !r.Checked && VisibleRow(r)) is { } row)
            {
                if (!row.ImageRequested && row.List.Image != null)
                {
                    row.ImageRequested = true;
                    _ = LoadCover(row, row.List.Image, ct);
                }
                bool present = await library.Contains(row.List, track.Uri, ct);
                ct.ThrowIfCancellationRequested();
                MarkMembership(row, present);
                await Task.Yield();
                ct.ThrowIfCancellationRequested();
            }
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
                ListSong.Text = ex is SpotifyError ? ex.Message : Lang.Get("CheckError");
        }
        finally
        {
            if (batch == scan)
            {
                scan = null;
                batch.Dispose();
                UpdateIndicator();
            }
        }
    }

    private static async Task LoadCover(Row row, string link, CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var response = await SpotifyLogin.Http.GetAsync(link, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType?.StartsWith("image/") != true) return;
            await response.Content.LoadIntoBufferAsync(3145728, timeout.Token);
            using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.DecodePixelWidth = 96;
            image.EndInit();
            image.Freeze();
            ct.ThrowIfCancellationRequested();
            row.Cover.Children.Clear();
            row.Cover.Children.Add(new Image { Source = image, Stretch = Stretch.Uniform });
        }
        catch (Exception) { if (ct.IsCancellationRequested) row.ImageRequested = false; }
    }
}
