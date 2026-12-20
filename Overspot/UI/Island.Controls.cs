using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Overspot;

public partial class Island
{
    private readonly VolumeMonitor mixer;
    private readonly DispatcherTimer saveDelay = new() { Interval = TimeSpan.FromMilliseconds(280) };
    private bool syncing, muted, volumeAvailable, editing;
    private bool savePending;
    private (string, bool)? renderedSelection;
    private ArtworkColor? artwork;
    private readonly GradientStop topColor = new(Colors.Transparent, 0);
    private readonly GradientStop bottomColor = new(Colors.Transparent, 1);
    private bool? lightText;

    private void InitControls()
    {
        Glass.Background = new LinearGradientBrush
        {
            StartPoint = new Point(.23, 0), EndPoint = new Point(.77, 1),
            GradientStops = { topColor, bottomColor }
        };
        foreach (var slider in new[] { VolumeSlider, Transparency })
        {
            slider.PreviewMouseLeftButtonDown += StartAdjustment;
            slider.PreviewMouseMove += DragAdjustment;
            slider.PreviewMouseLeftButtonUp += FinishAdjustment;
            slider.IsVisibleChanged += (_, _) =>
            {
                if (!slider.IsVisible && slider.IsMouseCaptured) slider.ReleaseMouseCapture();
            };
        }
        saveDelay.Tick += (_, _) => SaveAppearance();
        Closed += (_, _) => { SaveAppearance(); mixer.Show(false); };
        foreach (var (name, value) in Settings.Colors)
        {
            var swatch = new Button
            {
                Width = 27, Height = 27, Margin = new Thickness(0, 0, 7, 0),
                ToolTip = Lang.Get(name), Tag = value, Background = Solid(value)
            };
            swatch.Click += (_, _) => SelectColor(value, settings.Opacity);
            Swatches.Children.Add(swatch);
        }
    }

    // Capture on the entire rail before RepeatButton or Thumb consumes the press.
    // The slider itself owns capture, so polling cannot overwrite a live drag.
    private static void StartAdjustment(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Slider { IsEnabled: true } slider) return;
        e.Handled = true;
        if (slider.CaptureMouse()) Adjust(slider, e);
    }

    private static void DragAdjustment(object sender, MouseEventArgs e)
    {
        if (sender is not Slider { IsMouseCaptured: true } slider) return;
        e.Handled = true;
        if (e.LeftButton == MouseButtonState.Pressed) Adjust(slider, e);
        else slider.ReleaseMouseCapture();
    }

    private static void FinishAdjustment(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Slider { IsMouseCaptured: true } slider) return;
        e.Handled = true;
        try { Adjust(slider, e); }
        finally { slider.ReleaseMouseCapture(); }
    }

    private static void Adjust(Slider slider, MouseEventArgs e)
    {
        var value = SliderRail.Value(e.GetPosition(slider).X, slider.ActualWidth, slider.Minimum, slider.Maximum);
        if (value.HasValue) slider.Value = value.Value;
    }

    private static SolidColorBrush Solid(string hex) =>
        new((Color)ColorConverter.ConvertFromString(hex)!);

    private void SelectColor(string color, double opacity)
    {
        settings.AutoColor = false;
        UpdateAppearance(color, opacity);
    }

    private void ToggleColor(object sender, RoutedEventArgs e)
    {
        settings.AutoColor = !settings.AutoColor;
        UpdateAppearance(settings.BackgroundColor, settings.Opacity);
    }

    private void Transition(GradientStop stop, Color target, bool animate)
    {
        if ((Color)stop.GetAnimationBaseValue(GradientStop.ColorProperty) == target && animate) return;
        Color from = stop.Color;
        stop.Color = target;
        stop.BeginAnimation(GradientStop.ColorProperty, animate && from != target
            ? new ColorAnimation(from, target, TimeSpan.FromMilliseconds(420))
              { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }, FillBehavior = FillBehavior.Stop }
            : null);
    }

    private void UpdateAppearance(string color, double opacity)
    {
        settings.BackgroundColor = color;
        settings.Opacity = opacity;
        ShowAppearance();
        savePending = true;
        saveDelay.Stop();
        saveDelay.Start();
    }

    private void SaveAppearance()
    {
        saveDelay.Stop();
        if (!savePending) return;
        savePending = false;
        if (!settings.Save()) Notify(Lang.Get("ThemeError"));
    }

    private void ShowAppearance()
    {
        syncing = true;
        try
        {
            Color bg = Solid(settings.BackgroundColor).Color;
            Color bottom = bg;
            bool automatic = settings.AutoColor && artwork.HasValue;
            if (automatic && artwork is { } palette)
            {
                bg = Color.FromRgb(palette.Top.R, palette.Top.G, palette.Top.B);
                bottom = Color.FromRgb(palette.Bottom.R, palette.Bottom.G, palette.Bottom.B);
            }
            ColorSample.Fill = artwork is { } preview
                ? new SolidColorBrush(Color.FromRgb(preview.Top.R, preview.Top.G, preview.Top.B))
                : Brushes.Transparent;
            menuDark = (bg.R * .2126 + bg.G * .7152 + bg.B * .0722) < 150;
            bool light = settings.Opacity < .55 || menuDark;
            bool animate = Motion && IsVisible && lightText == light;
            Transition(topColor, bg, animate);
            Transition(bottomColor, bottom, animate);
            if (lightText != light)
            {
                lightText = light;
                var text = light ? Brushes.White : Brushes.Black;
                var secondary = light ? (Brush)FindResource("subtle") : Solid("#252833");
                var accent = light ? (Brush)FindResource("mint") : Solid("#004538");
                TitleSmall.Foreground = TitleFull.Foreground = LevelText.Foreground = AlphaText.Foreground =
                    LanguageLabel.Foreground = AlphaLabel.Foreground = AutoLabel.Foreground = text;
                ArtistFull.Foreground = ArtistSmall.Foreground = Elapsed.Foreground = Duration.Foreground = secondary;
                PlayingIcon.Foreground = PauseMark.Fill = StatusText.Foreground = ProgressFill.Background = accent;
                foreach (var b in new[] { MuteButton, HideButton, CollapseButton, ExitButton, ThemeButton, ResetButton,
                                           PrevLarge, NextLarge, PrevSmall, NextSmall })
                    b.Background = light ? new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)) : new SolidColorBrush(Color.FromArgb(155, 15, 20, 27));
                PaintLibrary();
                Resources["sliderFill"] = accent;
            }
            Glass.Opacity = settings.Opacity;
            // Keep the text, controls and artwork opaque even on nearly clear glass.
            ArtTint.Opacity = !automatic && settings.BackgroundColor == Settings.DefaultColor ? settings.Opacity : 0;
            Highlight.Opacity = settings.Opacity;
            Transparency.Value = Math.Round(100 * (1 - settings.Opacity));
            AlphaText.Text = $"{Transparency.Value:0}%";
            RefreshSwitch();
            var selection = (settings.BackgroundColor, settings.AutoColor);
            if (selection == renderedSelection) return;
            renderedSelection = selection;
            foreach (Button b in Swatches.Children)
            {
                bool selected = !settings.AutoColor && (string)b.Tag == settings.BackgroundColor;
                b.BorderBrush = selected ? Brushes.White : new SolidColorBrush(Color.FromArgb(95, 255, 255, 255));
                b.Content = selected ? new TextBlock { Text = "✓", FontSize = 14, Foreground = Brushes.White } : null;
            }
        }
        finally { syncing = false; }
    }

    private void ThemeClick(object sender, RoutedEventArgs e)
    {
        CloseLists();
        editing = !editing;
        UpdateRows();
    }

    private void ResetTheme(object sender, RoutedEventArgs e) => SelectColor(Settings.DefaultColor, .88);

    private void TransparencyChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!syncing && IsLoaded) UpdateAppearance(settings.BackgroundColor, (100 - e.NewValue) / 100);
    }

    private void DisplayMixer(MixerLevel? value)
    {
        if (value is MixerLevel level)
        {
            ShowMute(level.Muted);
            if (!VolumeSlider.IsMouseCaptureWithin)
            {
                syncing = true;
                try { VolumeSlider.Value = level.Percent; }
                finally { syncing = false; }
                LevelText.Text = $"{level.Percent}%";
            }
        }
        if (volumeAvailable == value.HasValue) return;
        volumeAvailable = value.HasValue;
        UpdateRows();
    }

    private void ShowMute(bool value)
    {
        muted = value;
        Speaker.Data = (Geometry)FindResource(value ? "silent" : "sound");
        MuteButton.ToolTip = value ? Lang.Get("Unmute") : Lang.Get("Mute");
        if (value && VolumeSlider.IsMouseCaptured) VolumeSlider.ReleaseMouseCapture();
        VolumeSlider.IsEnabled = !value;
        VolumeSlider.IsHitTestVisible = !value;
        VolumeSlider.Opacity = LevelText.Opacity = value ? .45 : 1;
    }

    private void ToggleMute(object sender, RoutedEventArgs e)
    {
        if (!volumeAvailable) return;
        ShowMute(!muted);
        mixer.SetMuted(muted);
    }

    private void VolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (syncing || muted || !volumeAvailable || !IsLoaded) return;
        int level = (int)Math.Round(e.NewValue);
        LevelText.Text = $"{level}%";
        mixer.SetLevel(level);
    }

    private void UpdateRows()
    {
        bool controls = Transport.Visibility == Visibility.Visible;
        bool time = TimelinePanel.Visibility == Visibility.Visible;
        double baseHeight = Presentation.Height(controls, time);
        Canvas.SetTop(VolumeRow, baseHeight - 8);
        VolumeRow.Visibility = volumeAvailable ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetTop(ThemePanel, Presentation.Height(controls, time, volumeAvailable) - 7);
        ThemePanel.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        ThemeButton.Foreground = editing ? (Brush)FindResource("mint") : Brushes.White;
        double h = Presentation.Height(controls, time, volumeAvailable, editing);
        if (targetHeight == h) return;
        targetHeight = h;
        double from = (double)GetValue(CardHeightProperty);
        SetValue(CardHeightProperty, h);
        if (Motion && IsVisible && (double)GetValue(RevealProperty) > .95)
        {
            var resize = new DoubleAnimation(from, h, TimeSpan.FromMilliseconds(190))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
            BeginAnimation(CardHeightProperty, resize);
        }
        else BeginAnimation(CardHeightProperty, null);
    }
}
