using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Overspot;

// A single drawing keeps the artist label and its hit area stationary.
public sealed class MusicBars : Control
{
    private MeterFrame frame;

    internal void Update(MeterFrame next)
    {
        if (next == frame) return;
        frame = next;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double width = ActualWidth / 7;
        for (int i = 0; i < 4; i++)
        {
            double height = ActualHeight * frame.Bar(i);
            dc.DrawRoundedRectangle(Foreground, null,
                new Rect(i * 2 * width, (ActualHeight - height) / 2, width, height), width / 2, width / 2);
        }
    }
}
