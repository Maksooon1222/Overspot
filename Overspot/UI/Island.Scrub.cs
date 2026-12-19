using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Overspot;

public partial class Island
{
    private readonly PlaybackClock playbackClock = new();
    private readonly Stopwatch runningTime = Stopwatch.StartNew();
    private bool scrubbing;
    private TimeSpan requestStamp;
    private double requestedFraction;
    private readonly DispatcherTimer confirmation = new() { Interval = TimeSpan.FromMilliseconds(3500) };
    private Timeline? previewSource;

    private bool CanSeek => model.Time is { Seekable: true } && model.Allows(Command.Seek);

    private void InitScrub()
    {
        confirmation.Tick += (_, _) => { ClearScrub(); UpdateProgress(); };
        ProgressArea.LostMouseCapture += (_, _) =>
        {
            if (scrubbing) { ClearScrub(); UpdateProgress(); }
        };
    }

    internal void CancelRejectedSeek(double fraction)
    {
        if (!confirmation.IsEnabled || requestedFraction != fraction) return;
        ClearScrub();
        UpdateProgress();
    }

    private void ClearScrub()
    {
        scrubbing = false;
        confirmation.Stop();
        previewSource = null;
        if (ProgressArea.IsMouseCaptured) ProgressArea.ReleaseMouseCapture();
    }

    private void ScheduleProgress()
    {
        bool visible = IsVisible && IsExpanded && model.Time != null;
        progress.IsEnabled = visible && model.Playing;
        if (!visible || !CanSeek || previewSource != null &&
            (previewSource.Duration != model.Time!.Duration || previewSource.Start != model.Time.Start))
            ClearScrub();
        if (!visible) return;
        SeekSlider.Visibility = CanSeek ? Visibility.Visible : Visibility.Collapsed;
        ReadOnlyProgress.Visibility = CanSeek ? Visibility.Collapsed : Visibility.Visible;
        ProgressArea.Cursor = CanSeek ? Cursors.Hand : Cursors.Arrow;
        ProgressArea.ToolTip = CanSeek ? "Перетащите для перемотки" : null;
        Duration.Text = Timeline.Format(model.Time!.Duration);
        UpdateProgress();
    }

    private void UpdateProgress()
    {
        if (scrubbing || model.Time is not { Valid: true } time) return;
        var now = runningTime.Elapsed;
        var elapsed = playbackClock.Read(now);
        if (confirmation.IsEnabled)
        {
            if (time != previewSource) ClearScrub();
            else
            {
                double position = requestedFraction * time.Duration.TotalSeconds;
                if (model.Playing) position += (now - requestStamp).TotalSeconds * time.Speed;
                elapsed = position >= time.Duration.TotalSeconds ? time.Duration : TimeSpan.FromSeconds(position);
            }
        }
        var label = Timeline.Format(elapsed);
        if (Elapsed.Text != label) Elapsed.Text = label;
        double fraction = Math.Clamp(elapsed.TotalSeconds / time.Duration.TotalSeconds, 0, 1);
        if (CanSeek) SeekSlider.Value = fraction;
        else ProgressFill.Width = 318 * fraction;
    }

    private void PreviewPosition(MouseEventArgs e)
    {
        if (!scrubbing || model.Time == null) return;
        double x = e.GetPosition(ProgressArea).X;
        var fraction = model.Time.ScrubFraction(x, ProgressArea.ActualWidth);
        if (fraction == null) return;
        SeekSlider.Value = fraction.Value;
        Elapsed.Text = Timeline.Format(TimeSpan.FromTicks((long)(fraction.Value * model.Time.Duration.Ticks)));
    }

    // Route the whole rail through one capture, including drags starting off the thumb.
    private void ScrubDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!CanSeek || !ProgressArea.CaptureMouse()) return;
        confirmation.Stop();
        previewSource = model.Time;
        scrubbing = true;
        PreviewPosition(e);
    }

    private void ScrubMove(object sender, MouseEventArgs e)
    {
        if (!scrubbing) return;
        e.Handled = true;
        if (e.LeftButton != MouseButtonState.Pressed) { ClearScrub(); UpdateProgress(); return; }
        PreviewPosition(e);
    }

    private void ScrubUp(object sender, MouseButtonEventArgs e)
    {
        if (!scrubbing) return;
        e.Handled = true;
        PreviewPosition(e);
        double fraction = SeekSlider.Value;
        scrubbing = false;
        ProgressArea.ReleaseMouseCapture();
        if (!CanSeek || model.Time?.Target(fraction) == null)
        {
            ClearScrub();
            UpdateProgress();
            return;
        }
        previewSource = model.Time;
        requestStamp = runningTime.Elapsed;
        requestedFraction = fraction;
        confirmation.Start();
        TransportRequested?.Invoke(Command.Seek, fraction);
    }
}
