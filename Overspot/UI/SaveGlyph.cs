using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Overspot;

// A single short WPF clock draws both legs along their actual lengths.
// Rendering is independent of the playback and scrub timers.
public sealed class SaveGlyph : FrameworkElement
{
    private static readonly DependencyProperty Phase = DependencyProperty.Register("Phase",
        typeof(double), typeof(SaveGlyph), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    private bool? saved;
    private Brush ink = Brushes.White, green = Brushes.MediumSpringGreen;
    private readonly ScaleTransform press = new();

    public SaveGlyph()
    {
        RenderTransformOrigin = new Point(.5, .5);
        RenderTransform = press;
        IsHitTestVisible = false;
    }

    internal void Press()
    {
        var pulse = new DoubleAnimation(1, .88, TimeSpan.FromMilliseconds(76))
            { AutoReverse = true, FillBehavior = FillBehavior.Stop };
        press.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
        press.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
    }

    internal void Show(bool value, Brush normal, Brush accent, bool animate)
    {
        ink = normal;
        green = accent;
        if (saved == value) { InvalidateVisual(); return; }
        double from = (double)GetValue(Phase), to = value ? 1 : 0;
        bool draw = animate && IsVisible && saved.HasValue;
        saved = value;
        SetValue(Phase, to);
        BeginAnimation(Phase, draw ? new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(250))
            { FillBehavior = FillBehavior.Stop } : null);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double t = (double)GetValue(Phase);
        double side = Math.Min(ActualWidth,ActualHeight);
        double k = side / 24 * (1 + .038 * Math.Max(0, 1-Math.Abs(t-.86)/.14));
        dc.PushTransform(new MatrixTransform(k,0,0,k,ActualWidth/2-12*k,ActualHeight/2-12*k));
        if (t < .4)
        {
            dc.PushOpacity(1-t/.4);
            var pen = new Pen(ink,2);
            dc.DrawEllipse(null,pen,new(12,12),10,10);
            dc.DrawLine(pen,new(7,12),new(17,12));
            dc.DrawLine(pen,new(12,7),new(12,17));
            dc.Pop();
        }
        if (t > .18)
        {
            dc.PushOpacity(Math.Min(1,(t-.18)/.3));
            dc.DrawEllipse(green,null,new(12,12),11,11);
            var stroke = new Pen(ink == Brushes.White ? Brushes.Black : Brushes.White,2.25)
                { StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round };
            Point start=new(6.6,12), turn=new(10.4,15.8), end=new(17.7,8.5);
            double distance=Math.Clamp((t-.34)/.57,0,1)*((turn-start).Length+(end-turn).Length);
            void Segment(Point a, Point b)
            {
                if (distance <= 0) return;
                Vector delta=b-a;
                dc.DrawLine(stroke,a,a+delta*Math.Min(1,distance/delta.Length));
                distance-=delta.Length;
            }
            Segment(start,turn);
            Segment(turn,end);
            dc.Pop();
        }
        dc.Pop();
    }
}
