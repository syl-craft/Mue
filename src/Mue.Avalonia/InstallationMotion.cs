using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Styling;

namespace Mue.Avalonia;

internal static class InstallationMotion
{
    internal static Func<bool> Reduced { get; set; } = () => UpdateMotionPreferences.ReduceMotion;
    private static readonly HashSet<Lease> Active = [];
    private sealed class Lease : IDisposable
    {
        private Action? _stop;
        public Lease(Action stop, bool track = true) { _stop = stop; if (track) Active.Add(this); }
        public void Dispose() { Active.Remove(this); Interlocked.Exchange(ref _stop, null)?.Invoke(); }
    }
    public static void FinishAll() { foreach (var lease in Active.ToArray()) lease.Dispose(); }
    private static readonly IDisposable None = new Lease(() => { }, false);
    private static SplineEasing Ease => new(.3, .8, .3, 1);
    private static IDisposable Run(Control element, Animation animation, Action finish)
    {
        if (Reduced()) { finish(); return None; }
        var source = new CancellationTokenSource();
        Lease? lease = null;
        _ = Play();
        async Task Play() { try { await animation.RunAsync(element, cancellationToken: source.Token); } catch (OperationCanceledException) { } finally { lease?.Dispose(); } }
        lease = new Lease(() => { source.Cancel(); source.Dispose(); finish(); }); return lease;
    }
    private static KeyFrame Frame(double cue, params Setter[] setters)
    { var frame = new KeyFrame { Cue = new Cue(cue) }; foreach (var setter in setters) frame.Setters.Add(setter); return frame; }
    public static void Meter(ScaleTransform scale, double value)
    { scale.Transitions = Reduced() ? null : new Transitions { new DoubleTransition { Property = ScaleTransform.ScaleXProperty, Duration = TimeSpan.FromSeconds(.8), Easing = Ease } }; scale.ScaleX = value; }
    public static void Progress(Ellipse arc, double offset)
    {
        arc.Transitions = Reduced() ? null : new Transitions { new DoubleTransition { Property = Shape.StrokeDashOffsetProperty, Duration = TimeSpan.FromSeconds(.8), Easing = Ease } };
        arc.StrokeDashOffset = offset;
    }
    public static IDisposable Spin(Control element, double seconds)
    {
        element.RenderTransformOrigin = RelativePoint.Center; element.RenderTransform = new RotateTransform();
        return Run(element, new Animation
        {
            Duration = TimeSpan.FromSeconds(seconds),
            IterationCount = IterationCount.Infinite,
            Children = { Frame(0, new Setter(RotateTransform.AngleProperty, 0d)), Frame(1, new Setter(RotateTransform.AngleProperty, 360d)) }
        }, () => element.RenderTransform = new RotateTransform());
    }
    public static IDisposable Pulse(Control element)
    {
        element.RenderTransformOrigin = RelativePoint.Center; element.RenderTransform = new ScaleTransform(1, 1);
        return Run(element, new Animation
        {
            Duration = TimeSpan.FromSeconds(1),
            IterationCount = IterationCount.Infinite,
            Easing = new SineEaseInOut(),
            Children = { Frame(0, new Setter(ScaleTransform.ScaleXProperty, 1d), new Setter(ScaleTransform.ScaleYProperty, 1d)), Frame(.5, new Setter(ScaleTransform.ScaleXProperty, 1.35), new Setter(ScaleTransform.ScaleYProperty, 1.35)), Frame(1, new Setter(ScaleTransform.ScaleXProperty, 1d), new Setter(ScaleTransform.ScaleYProperty, 1d)) }
        }, () => element.RenderTransform = new ScaleTransform(1, 1));
    }
    public static IDisposable Pop(Control element)
    {
        element.RenderTransformOrigin = RelativePoint.Center; element.RenderTransform = new ScaleTransform(1, 1);
        return Run(element, new Animation
        {
            Duration = TimeSpan.FromSeconds(.5),
            Easing = new SplineEasing(.2, .9, .3, 1),
            Children = { Frame(0, new Setter(ScaleTransform.ScaleXProperty, .6), new Setter(ScaleTransform.ScaleYProperty, .6), new Setter(Visual.OpacityProperty, .2)), Frame(.6, new Setter(ScaleTransform.ScaleXProperty, 1.12), new Setter(ScaleTransform.ScaleYProperty, 1.12)), Frame(1, new Setter(ScaleTransform.ScaleXProperty, 1d), new Setter(ScaleTransform.ScaleYProperty, 1d), new Setter(Visual.OpacityProperty, 1d)) }
        }, () => { element.RenderTransform = new ScaleTransform(1, 1); element.Opacity = 1; });
    }
    public static void Rise(Control element)
    {
        element.RenderTransform = new TranslateTransform();
        _ = Run(element, new Animation { Duration = TimeSpan.FromSeconds(.35), Easing = Ease, Children = { Frame(0, new Setter(TranslateTransform.YProperty, 6d), new Setter(Visual.OpacityProperty, 0d)), Frame(1, new Setter(TranslateTransform.YProperty, 0d), new Setter(Visual.OpacityProperty, 1d)) } }, () => { element.RenderTransform = new TranslateTransform(); element.Opacity = 1; });
    }
    public static void Restore(Control element) { element.Transitions = null; element.RenderTransform = new MatrixTransform(Matrix.Identity); element.Opacity = 1; }
    public static void Eject(Control element, double x, double y)
    {
        var translate = new TranslateTransform(); var scale = new ScaleTransform(1, 1); var group = new TransformGroup(); group.Children.Add(scale); group.Children.Add(translate);
        element.RenderTransform = group; element.RenderTransformOrigin = RelativePoint.Center;
        if (!Reduced())
        {
            translate.Transitions = new Transitions { new DoubleTransition { Property = TranslateTransform.XProperty, Duration = TimeSpan.FromSeconds(.7), Easing = Ease }, new DoubleTransition { Property = TranslateTransform.YProperty, Duration = TimeSpan.FromSeconds(.7), Easing = Ease } };
            scale.Transitions = new Transitions { new DoubleTransition { Property = ScaleTransform.ScaleXProperty, Duration = TimeSpan.FromSeconds(.7), Easing = Ease }, new DoubleTransition { Property = ScaleTransform.ScaleYProperty, Duration = TimeSpan.FromSeconds(.7), Easing = Ease } };
            element.Transitions = new Transitions { new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromSeconds(.7), Easing = Ease } };
        }
        translate.X = x; translate.Y = y; scale.ScaleX = scale.ScaleY = .3; element.Opacity = 0;
    }
    public static IDisposable Breathe(Control element) => Run(element, new Animation
    {
        Duration = TimeSpan.FromSeconds(1.8),
        IterationCount = IterationCount.Infinite,
        Easing = new SineEaseInOut(),
        Children = { Frame(0, new Setter(Visual.OpacityProperty, .35)), Frame(.5, new Setter(Visual.OpacityProperty, .9)), Frame(1, new Setter(Visual.OpacityProperty, .35)) }
    }, () => element.Opacity = 1);
}
