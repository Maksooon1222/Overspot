using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Overspot;

public partial class Island
{
    private readonly DispatcherTimer barFrames = new(DispatcherPriority.Render)
        { Interval = TimeSpan.FromMilliseconds(16) };
    private PeakMonitor? peakMonitor;

    private void InitMotion()
    {
        barFrames.Tick += (_, _) =>
        {
            if (!Motion) { StopBars(); return; }
            PlayingIcon.Update(peakMonitor?.Frame ?? default);
        };
        Closed += (_, _) => StopBars();
    }

    private void SyncBars()
    {
        if (!Presented || !model.Playing || !Motion || IsExpanded || !settings.ShowArtist)
        {
            StopBars();
            return;
        }
        if (peakMonitor != null) return;
        peakMonitor = new PeakMonitor();
        barFrames.Start();
    }

    private void StopBars()
    {
        barFrames.Stop();
        peakMonitor?.Dispose();
        peakMonitor = null;
        PlayingIcon.Update(default);
    }

    private void SampleArtwork(BitmapSource image)
    {
        var reduced = new TransformedBitmap(image, new ScaleTransform(32d / image.PixelWidth, 32d / image.PixelHeight));
        var pixels = new FormatConvertedBitmap(reduced, PixelFormats.Bgra32, null, 0);
        byte[] data = new byte[32 * 32 * 4];
        pixels.CopyPixels(new Int32Rect(0, 0, 32, 32), data, 128, 0);
        artwork = ArtworkColor.Extract(data);
        int red = 0, green = 0, blue = 0, count = 0;
        for (int i = 0; i < data.Length; i += 4)
        {
            if (data[i + 3] < 128) continue;
            red += data[i + 2];
            green += data[i + 1];
            blue += data[i];
            count++;
        }
        if (count > 0) Tint.Color = Color.FromArgb(59, (byte)(red / count), (byte)(green / count), (byte)(blue / count));
    }

    private void RefreshSwitch()
    {
        SetSwitch(ColorToggle, ColorDot, settings.AutoColor);
        ColorToggle.ToolTip = settings.AutoColor ? Lang.Get("ManualColor") : Lang.Get("AutoTip");
    }

    private void SetSwitch(Button button, TranslateTransform dot, bool on)
    {
        double to = on ? 12 : -12;
        if ((double)dot.GetAnimationBaseValue(TranslateTransform.XProperty) != to)
        {
            double from = dot.X;
            dot.X = to;
            if (Motion && IsVisible)
                dot.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(175))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
            else dot.BeginAnimation(TranslateTransform.XProperty, null);
        }
        button.Background = on ? Solid("#25A879") : Solid("#52565D");
    }

    private void PressButton(object sender, MouseButtonEventArgs e)
    {
        if (Motion && sender is Button { IsEnabled: true, Content: SaveGlyph glyph }) { glyph.Press(); return; }
        if (!Motion || sender is not Button button || !button.IsEnabled ||
            button.Template.FindName("PressFace", button) is not Grid face) return;
        if (face.RenderTransform is not ScaleTransform zoom || zoom.IsFrozen)
        {
            zoom = new ScaleTransform(1, 1);
            face.RenderTransform = zoom;
        }
        var press = new DoubleAnimation(zoom.ScaleX, .88, TimeSpan.FromMilliseconds(78))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        zoom.BeginAnimation(ScaleTransform.ScaleXProperty, press);
        zoom.BeginAnimation(ScaleTransform.ScaleYProperty, press);
    }

    private void ReleaseButton(object sender, MouseEventArgs e)
    {
        if (sender is not Button button || button.Template.FindName("PressFace", button) is not Grid face ||
            face.RenderTransform is not ScaleTransform zoom || zoom.IsFrozen) return;
        DoubleAnimationUsingKeyFrames? bounce = null;
        if (Motion)
        {
            bounce = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            bounce.KeyFrames.Add(new LinearDoubleKeyFrame(zoom.ScaleX, TimeSpan.Zero));
            bounce.KeyFrames.Add(new EasingDoubleKeyFrame(.89, TimeSpan.FromMilliseconds(26), new QuadraticEase()));
            bounce.KeyFrames.Add(new EasingDoubleKeyFrame(1.035, TimeSpan.FromMilliseconds(133),
                new CubicEase { EasingMode = EasingMode.EaseOut }));
            bounce.KeyFrames.Add(new EasingDoubleKeyFrame(1, TimeSpan.FromMilliseconds(235), new SineEase()));
        }
        zoom.BeginAnimation(ScaleTransform.ScaleXProperty, bounce);
        zoom.BeginAnimation(ScaleTransform.ScaleYProperty, bounce);
    }
}
