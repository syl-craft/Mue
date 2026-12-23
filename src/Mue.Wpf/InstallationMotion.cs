using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Mue.Wpf;

internal static class InstallationMotion
{
    internal static Func<bool> Reduced { get; set; } = () => !SystemParameters.ClientAreaAnimation;
    private static readonly HashSet<Lease> Active = [];
    private sealed class Lease : IDisposable
    {
        private Action? _stop;
        public Lease(Action stop, bool track = true) { _stop = stop; if (track) Active.Add(this); }
        public void Dispose() { Active.Remove(this); Interlocked.Exchange(ref _stop, null)?.Invoke(); }
    }
    public static void FinishAll() { foreach (var lease in Active.ToArray()) lease.Dispose(); }
    private static readonly IDisposable None = new Lease(() => { }, false);
    private static readonly Dictionary<(DependencyObject, DependencyProperty), Lease> Tweens = [];
    private static readonly KeySpline Ease = new(.3, .8, .3, 1);
    private static void Tween(DependencyObject target, DependencyProperty property, double value, double seconds, double? from = null)
    {
        var start = from ?? (double)target.GetValue(property);
        if (Tweens.Remove((target, property), out var previous)) previous.Dispose();
        Begin(target, property, null); target.SetValue(property, value);
        if (Reduced()) return;
        var frames = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(seconds) };
        frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        frames.KeyFrames.Add(new SplineDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(seconds)), Ease));
        var lease = new Lease(() => { Begin(target, property, null); Tweens.Remove((target, property)); });
        Tweens[(target, property)] = lease; frames.Completed += (_, _) => lease.Dispose(); Begin(target, property, frames);
    }
    private static void Begin(DependencyObject target, DependencyProperty property, AnimationTimeline? animation)
    { if (target is UIElement element) element.BeginAnimation(property, animation); else ((Animatable)target).BeginAnimation(property, animation); }
    public static void Meter(ScaleTransform scale, double value) => Tween(scale, ScaleTransform.ScaleXProperty, value, .8);
    public static void Progress(Ellipse arc, double offset) => Tween(arc, Shape.StrokeDashOffsetProperty, offset, .8);
    public static IDisposable Spin(FrameworkElement element, double seconds)
    {
        if (Reduced()) return None;
        var rotate = new RotateTransform(); element.RenderTransform = rotate; element.RenderTransformOrigin = new Point(.5, .5);
        rotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(seconds)) { RepeatBehavior = RepeatBehavior.Forever });
        return new Lease(() => { rotate.BeginAnimation(RotateTransform.AngleProperty, null); rotate.Angle = 0; });
    }
    public static IDisposable Pulse(FrameworkElement element)
    {
        if (Reduced()) return None;
        var scale = new ScaleTransform(1, 1); element.RenderTransform = scale; element.RenderTransformOrigin = new Point(.5, .5);
        var animation = new DoubleAnimation(1, 1.35, TimeSpan.FromSeconds(.5)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation); scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
        return new Lease(() => { scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); scale.BeginAnimation(ScaleTransform.ScaleYProperty, null); scale.ScaleX = scale.ScaleY = 1; });
    }
    public static IDisposable Pop(FrameworkElement element)
    {
        if (Reduced()) return None;
        var scale = new ScaleTransform(1, 1); element.RenderTransform = scale; element.RenderTransformOrigin = new Point(.5, .5);
        foreach (var property in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        {
            var frames = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(.5) };
            frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(.6, KeyTime.FromPercent(0)));
            frames.KeyFrames.Add(new SplineDoubleKeyFrame(1.12, KeyTime.FromPercent(.6), new KeySpline(.2, .9, .3, 1)));
            frames.KeyFrames.Add(new SplineDoubleKeyFrame(1, KeyTime.FromPercent(1), Ease)); scale.BeginAnimation(property, frames);
        }
        Tween(element, UIElement.OpacityProperty, 1, .5, .2);
        return new Lease(() => { scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); scale.BeginAnimation(ScaleTransform.ScaleYProperty, null); if (Tweens.Remove((element, UIElement.OpacityProperty), out var opacity)) opacity.Dispose(); else element.BeginAnimation(UIElement.OpacityProperty, null); });
    }
    public static void Rise(FrameworkElement element)
    {
        var translate = new TranslateTransform(0, 6); element.RenderTransform = translate;
        Tween(translate, TranslateTransform.YProperty, 0, .35); Tween(element, UIElement.OpacityProperty, 1, .35, 0);
    }
    public static void Restore(FrameworkElement element) { element.BeginAnimation(UIElement.OpacityProperty, null); element.RenderTransform = Transform.Identity; element.Opacity = 1; }
    public static void Eject(FrameworkElement element, double x, double y)
    {
        var translate = new TranslateTransform(); var scale = new ScaleTransform(1, 1); var group = new TransformGroup(); group.Children.Add(scale); group.Children.Add(translate);
        element.RenderTransform = group; element.RenderTransformOrigin = new Point(.5, .5);
        Tween(translate, TranslateTransform.XProperty, x, .7); Tween(translate, TranslateTransform.YProperty, y, .7);
        Tween(scale, ScaleTransform.ScaleXProperty, .3, .7); Tween(scale, ScaleTransform.ScaleYProperty, .3, .7); Tween(element, UIElement.OpacityProperty, 0, .7);
    }
    public static IDisposable Breathe(FrameworkElement element)
    {
        if (Reduced()) { element.Opacity = 1; return None; }
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.35, .9, TimeSpan.FromSeconds(.9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        return new Lease(() => { element.BeginAnimation(UIElement.OpacityProperty, null); element.Opacity = 1; });
    }
}
