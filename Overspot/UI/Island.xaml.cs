using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CursorPosition = System.Windows.Forms.Cursor;
using PointPx = System.Drawing.Point;

namespace Overspot;

public partial class Island : Window
{
    private readonly Settings settings;
    private readonly DispatcherTimer progress = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly DispatcherTimer notice = new() { Interval = TimeSpan.FromSeconds(2.4) };
    private readonly DispatcherTimer marker = new() { Interval = TimeSpan.FromMilliseconds(850) };
    // A track title usually arrives just before its cover. Avoid a flash of
    // the manual color in between, especially if it is white.
    private readonly DispatcherTimer artGrace = new() { Interval = TimeSpan.FromMilliseconds(320) };
    private Snapshot model = new(State.Connecting, Track.Empty);
    private ScreenPosition? position;
    private PointPx? downAt;
    private PointPx origin;
    private bool dragging;
    private double targetHeight = 255;
    private static readonly DependencyProperty CardHeightProperty = DependencyProperty.Register(
        "CardHeight", typeof(double), typeof(Island), new PropertyMetadata(255d, (d, _) => ((Island)d).ApplyLayout()));

    internal bool IsExpanded { get; private set; }
    internal event Action<Command, double>? TransportRequested;
    internal event Action? ContextRequested;
    internal bool Presented => IsVisible && WindowState != WindowState.Minimized;
    private bool Motion => settings.Animations && SystemParameters.ClientAreaAnimation;

    internal Island(Settings settings)
    {
        this.settings = settings;
        mixer = new VolumeMonitor(DisplayMixer, Notify);
        InitializeComponent();
        InitLibrary();
        InitControls();
        InitScrub();
        InitMotion();
        HighlightLanguage();
        artGrace.Tick += (_, _) =>
        {
            artGrace.Stop();
            if (model.Track.Art != null) return;
            artwork = null;
            ShowAppearance();
        };
        Closed += (_, _) => artGrace.Stop();
        notice.Tick += (_, _) => { notice.Stop(); Notice.Visibility = Visibility.Collapsed; };
        marker.Tick += (_, _) => { marker.Stop(); Cover.BorderBrush = (Brush)FindResource("coverRim"); };
        progress.Tick += (_, _) => UpdateProgress();
        IsVisibleChanged += (_, _) => VisibilityChanged();
        StateChanged += (_, _) =>
        {
            VisibilityChanged();
            if (Presented) Dispatcher.InvokeAsync(() => Reposition(), DispatcherPriority.Loaded);
        };
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(() => Reposition(), DispatcherPriority.Loaded);
        LostMouseCapture += (_, _) => FinishDrag();
        ApplySettings();
    }

    private void PickLanguage(object sender, RoutedEventArgs e) => SetLanguage(CodeFor((Button)sender));

    private string CodeFor(Button flag) => flag == RUFlag ? "ru" : flag == ESFlag ? "es" : flag == FRFlag ? "fr" : flag == ITFlag ? "it" : "en";

    private void HighlightLanguage()
    {
        foreach (var flag in new[] { USFlag, RUFlag, ESFlag, FRFlag, ITFlag })
        {
            bool selected = CodeFor(flag) == settings.Locale;
            flag.BorderBrush = selected ? Brushes.White : Brushes.Transparent;
            flag.Background = selected ? Solid("#54FFFFFF") : Brushes.Transparent;
        }
    }

    private void SetLanguage(string language)
    {
        if (language == settings.Locale) return;
        settings.Language = language;
        settings.English = language != "ru";
        CloseLists();
        App.Translate(language);
        HighlightLanguage();
        notice.Stop();
        Notice.Visibility = Visibility.Collapsed;
        for (int i = 0; i < Swatches.Children.Count; i++)
            ((Button)Swatches.Children[i]).ToolTip = Lang.Get(Settings.Colors[i].Name);
        ShowMute(muted);
        RefreshSwitch();
        PaintLibrary();
        Render(model);
        if (!settings.Save()) Notify(Lang.Get("SettingsError"));
    }

    private void VisibilityChanged()
    {
        if (!Presented) ResetMinimize();
        SyncBars();
        ScheduleProgress();
        mixer.Show(Presented && IsExpanded);
        RefreshLibrary();
    }

    internal void Attach(nint hwnd)
    {
        position = new(settings, hwnd);
        Reposition();
    }

    internal void Reposition(bool remember = false)
    {
        if (position == null || WindowState == WindowState.Minimized) return;
        var zoom = position.Update(settings.Scale, Shell.Height, remember);
        if (Math.Abs(Zoom.ScaleX - zoom) > .00001) Zoom.ScaleX = Zoom.ScaleY = zoom;
    }

    internal void ApplySettings()
    {
        ShowAppearance();
        Zoom.ScaleX = Zoom.ScaleY = settings.Scale;
        if (!Motion)
        {
            Cover.BeginAnimation(OpacityProperty, null);
            BeginAnimation(CardHeightProperty, null);
            BeginAnimation(RevealProperty, null);
            SetValue(RevealProperty, IsExpanded ? 1d : 0d);
        }
        Render(model);
        ApplyLayout();
    }

    private static readonly DependencyProperty RevealProperty = DependencyProperty.Register(
        "Reveal", typeof(double), typeof(Island), new PropertyMetadata(0d, (d, _) => ((Island)d).ApplyLayout()));

    internal void Expand(bool expanded, bool animate = true)
    {
        IsExpanded = expanded;
        if (ListsPopup.IsOpen) CloseLists();
        SyncBars();
        mixer.Show(expanded && Presented);
        double to = expanded ? 1 : 0;
        double from = (double)GetValue(RevealProperty);
        SetValue(RevealProperty, to);
        if (animate && Motion && IsVisible && Math.Abs(from - to) > .001)
        {
            var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(expanded ? 280 : 220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
            BeginAnimation(RevealProperty, animation);
        }
        else BeginAnimation(RevealProperty, null);
        ScheduleProgress();
    }

    private void ApplyLayout()
    {
        double p = (double)GetValue(RevealProperty);
        Shell.Height = 64 + ((double)GetValue(CardHeightProperty) - 64) * p;
        Cover.Width = Cover.Height = 46 + 66 * p;
        Cover.Margin = new Thickness(9 + 11 * p, 9 + 51 * p, 0, 0);
        Cover.CornerRadius = new CornerRadius(22 - 4 * p);
        Compact.Opacity = Math.Max(0, 1 - 4 * p);
        Expanded.Opacity = Math.Max(0, (p - .48) / .52);
        Compact.Visibility = Compact.Opacity > 0 ? Visibility.Visible : Visibility.Collapsed;
        Expanded.Visibility = Expanded.Opacity > 0 ? Visibility.Visible : Visibility.Collapsed;
        Compact.IsHitTestVisible = p < .15;
        Expanded.IsHitTestVisible = p > .9;
        Reposition();
    }

    internal void Render(Snapshot next)
    {
        bool changed = next.Track.Title != model.Track.Title || next.Track.Artist != model.Track.Artist;
        bool artChanged = !ReferenceEquals(next.Track.Art, model.Track.Art);
        if (changed) ClearScrub();
        playbackClock.Update(next.Time, next.Playing, runningTime.Elapsed, DateTimeOffset.UtcNow,
            reset: changed, seeking: confirmation.IsEnabled && next.Time != previewSource);
        model = next;
        var view = Presentation.Create(next.State, next.Track.Title, next.Track.Artist, settings.ShowArtist);
        TitleSmall.Text = TitleFull.Text = view.Title;
        TitleFull.ToolTip = TitleSmall.ToolTip = TitleFull.Text;
        ArtistFull.Text = next.Track.Artist;
        ArtistFull.ToolTip = next.Track.Artist.Length == 0 ? null : next.Track.Artist;
        ArtistFull.Visibility = next.Track.Artist.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ArtistSmall.Text = view.Subtitle;
        ArtistSmall.ToolTip = view.Status;
        StatusText.Text = view.Status;
        SecondLine.Visibility = view.ShowSubtitle ? Visibility.Visible : Visibility.Collapsed;
        PlayingIcon.Visibility = next.Playing ? Visibility.Visible : Visibility.Collapsed;
        PauseIcon.Visibility = next.State == State.Paused ? Visibility.Visible : Visibility.Collapsed;
        Cover.ToolTip = view.Status;
        if (artChanged || (artGrace.IsEnabled && !next.Track.HasText))
        {
            artGrace.Stop();
            var previous = artwork;
            SetCover(next.Track.Art);
            if (settings.AutoColor && previous.HasValue && next.Track.HasText && next.Track.Art == null)
            {
                artwork = previous;
                artGrace.Start();
            }
            ShowAppearance();
        }
        SyncBars();
        if (changed && next.Track.HasText && IsVisible)
        {
            marker.Stop();
            Cover.BorderBrush = (Brush)FindResource("mint");
            marker.Start();
        }
        if (changed && next.Track.HasText && IsVisible && Motion)
        {
            Cover.BeginAnimation(OpacityProperty, new DoubleAnimation(.25, 1, TimeSpan.FromMilliseconds(280))
                { FillBehavior = FillBehavior.Stop });
        }
        var shape = (Geometry)FindResource(next.Playing ? "pause" : "play");
        GlyphSmall.Data = GlyphLarge.Data = shape;
        PlaySmall.ToolTip = PlayLarge.ToolTip = next.Playing ? Lang.Get("Pause") : Lang.Get("Play");
        PrevSmall.IsEnabled = PrevLarge.IsEnabled = next.Allows(Command.Previous);
        PlaySmall.IsEnabled = PlayLarge.IsEnabled = next.Allows(Command.PlayPause);
        NextSmall.IsEnabled = NextLarge.IsEnabled = next.Allows(Command.Next);
        bool hasControls = (next.State is State.Playing or State.Paused && next.Track.HasText) || PrevSmall.IsEnabled || PlaySmall.IsEnabled || NextSmall.IsEnabled;
        CompactControls.Visibility = Transport.Visibility = hasControls ? Visibility.Visible : Visibility.Collapsed;
        LaunchSmall.Visibility = hasControls ? Visibility.Collapsed : Visibility.Visible;

        RefreshLibrary();
        bool showTime = next.Time is { Valid: true };
        TimelinePanel.Visibility = showTime ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetTop(Transport, showTime ? 225 : 184);

        UpdateRows();
        ScheduleProgress();
    }

    private void SetCover(BitmapSource? image)
    {
        artwork = null;
        Tint.Color = Color.FromArgb(50, 82, 153, 128);
        MissingArt.Visibility = image == null ? Visibility.Visible : Visibility.Collapsed;
        if (image == null)
        {
            Cover.Background = new SolidColorBrush(Color.FromRgb(38, 54, 56));
            return;
        }
        Cover.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        try
        {
            SampleArtwork(image);
        }
        catch (Exception ex) { Log.Error("tint", ex); }
    }

    internal void Notify(string message)
    {
        NoticeText.Text = message;
        Notice.Visibility = Visibility.Visible;
        notice.Stop();
        notice.Start();
    }

    private void PointerDown(object sender, MouseButtonEventArgs e)
    {
        if (PlaylistPanel.IsMouseOver || position == null || VolumeSlider.IsMouseOver || Transparency.IsMouseOver || ProgressArea.IsMouseOver || (muted && VolumeRow.IsMouseOver)) return;
        origin = position.Actual;
        downAt = CursorPosition.Position;
        dragging = false;
        CaptureMouse();
        e.Handled = true;
    }
    private void PointerMove(object sender, MouseEventArgs e)
    {
        if (downAt is not { } start || e.LeftButton != MouseButtonState.Pressed) return;
        var cursor = CursorPosition.Position;
        int dx = cursor.X - start.X, dy = cursor.Y - start.Y;
        if (!dragging && Math.Abs(dx) + Math.Abs(dy) < 5) return;
        dragging = true;
        settings.X = origin.X + dx;
        settings.Y = origin.Y + dy;
        Reposition(true);
    }
    private void FinishDrag()
    {
        if (dragging) settings.Save();
        downAt = null;
        dragging = false;
    }
    private void PointerUp(object sender, MouseButtonEventArgs e)
    {
        if (downAt == null) return;
        bool click = !dragging;
        FinishDrag();
        ReleaseMouseCapture();
        if (Presentation.OpenOnClick(IsExpanded, click)) Expand(true);
        e.Handled = true;
    }
    private void MenuRequested(object sender, MouseButtonEventArgs e) => ContextRequested?.Invoke();
    private void Previous(object sender, RoutedEventArgs e) => TransportRequested?.Invoke(Command.Previous, 0);
    private void PlayPause(object sender, RoutedEventArgs e) => TransportRequested?.Invoke(Command.PlayPause, 0);
    private void Next(object sender, RoutedEventArgs e) => TransportRequested?.Invoke(Command.Next, 0);
    private void HideIsland(object sender, RoutedEventArgs e) 
    { if (!AnimateMinimize()) WindowState = WindowState.Minimized; }
    private void Collapse(object sender, RoutedEventArgs e) => Expand(false);
    private void ExitIsland(object sender, RoutedEventArgs e) => Close();
    private void OpenSpotify(object sender, RoutedEventArgs e)
    {
        if (!WindowsShell.OpenSpotify(settings.SpotifyPath, toggle: true))
            Notify(Lang.Get("OpenError"));
    }
}
