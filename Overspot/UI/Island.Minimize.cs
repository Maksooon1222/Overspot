using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Overspot;

public partial class Island
{
    private bool minimizing;
    internal bool AnimateMinimize()
    {
        if (minimizing) return true;
        if (!Presented || !Motion || !SystemParameters.MinimizeAnimation) return false;
        minimizing = true;
        CloseLists();
        var scale = new ScaleTransform();
        Shell.RenderTransformOrigin = new Point(.5,1);
        Shell.RenderTransform = scale;
        var duration = new Duration(TimeSpan.FromMilliseconds(165));
        var shrink = new DoubleAnimation(1,.77,duration)
            { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink);
        var fade = new DoubleAnimation(1,0,duration);
        fade.Completed += (_,_) =>
        {
            if (!minimizing) return;
            if (Presented) WindowState = WindowState.Minimized;
            ResetMinimize();
        };
        Shell.BeginAnimation(OpacityProperty, fade);
        return true;
    }

    private void ResetMinimize()
    {
        if (!minimizing) return;
        minimizing = false;
        Shell.BeginAnimation(OpacityProperty, null);
        Shell.RenderTransform = Transform.Identity;
    }
}
