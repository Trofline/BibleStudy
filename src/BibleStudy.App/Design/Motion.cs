using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The motion of the design system (docs/design-system.md): the same few durations and curves everywhere, so the program moves like one thing.
/// The durations match the MotionFast/MotionBase/MotionSlow resources in Design/Tokens.axaml.
/// </summary>
public static class Motion
{
    public static readonly TimeSpan Instant = TimeSpan.FromMilliseconds(100);
    public static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(160);
    public static readonly TimeSpan Base = TimeSpan.FromMilliseconds(240);
    public static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(380);

    /// <summary>The ease-out curve of iOS (cubic-bezier(0.2, 0.8, 0.2, 1)): fast start, long soft landing.</summary>
    public static Easing EaseOut => new SplineEasing(0.2, 0.8, 0.2, 1);

    /// <summary>A spring that settles with a hint of overshoot (as iOS moves views); see <see cref="SpringEase"/>.</summary>
    public static Easing Spring => new SpringEase();

    /// <summary>
    /// Slow motion (as "Slow Animations" of the iOS simulator): every waiting time of the program's own animations is multiplied by this.
    /// 1 normally; screen recordings of the animations set it higher (environment variable BIBLESTUDY_SLOWMO, e.g. 5).
    /// </summary>
    public static double SlowMo { get; set; } = double.TryParse(Environment.GetEnvironmentVariable("BIBLESTUDY_SLOWMO"), System.Globalization.CultureInfo.InvariantCulture, out var f) && f >= 1 ? f : 1;

    /// <summary>A waiting time of an animation in milliseconds, stretched by <see cref="SlowMo"/>.</summary>
    /// <summary>
    /// Asks for <paramref name="frame"/> on the next frame of the screen and makes sure that frame comes: a window with nothing to redraw
    /// does not draw (on Windows), so a request alone can wait until something else changes. <paramref name="kick"/> is redrawn to wake it
    /// (the control that is about to move: small, and redrawn anyway).
    /// </summary>
    public static void NextFrame(Visual kick, Action<TimeSpan> frame)
    {
        if (TopLevel.GetTopLevel(kick) is not { } top) return;
        top.RequestAnimationFrame(frame);
        kick.InvalidateVisual();
    }

    public static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms * SlowMo);

    /// <summary>The length of an animation in milliseconds, stretched by <see cref="SlowMo"/>.</summary>
    public static TimeSpan D(double ms) => TimeSpan.FromMilliseconds(ms * SlowMo);

    /// <summary>Whether things move at all (the setting "Animationen"); set by the main window.</summary>
    public static Func<bool> Enabled { get; set; } = () => true;

    /// <summary>
    /// How strong every movement is: 1 normally, 0.5 with the setting "Reduced motion" (set by the main window). Distances, growing, shrinking,
    /// leaning and wobbling are scaled by it; lengths of time are not (a smaller movement in the same time is a calmer one).
    /// </summary>
    public static double Strength { get; set; } = 1;

    /// <summary>The strength of the setting "Reduced motion": every animation travels half as far.</summary>
    public const double Reduced = 0.5;

    /// <summary>A distance (pixels, degrees, a lean) as strong as <see cref="Strength"/> allows.</summary>
    public static double A(double amount) => amount * Strength;

    /// <summary>A scale (1.12 = 12 % larger, 0.95 = 5 % smaller) as strong as <see cref="Strength"/> allows: the change from 1 is scaled.</summary>
    public static double S(double scale) => 1 + (scale - 1) * Strength;

    /// <summary>
    /// Lets a thing slide to a new place and size (a selection pill that follows the chosen item). The first time it jumps there, so it does not
    /// fly in from the corner.
    /// </summary>
    public static void Glide(Control thumb, Rect to, bool animate = true)
    {
        if (!animate || !Enabled() || thumb.Tag is not true)
        {
            thumb.Transitions = null;
            thumb.Tag = true;
        }
        else
            thumb.Transitions =
            [
                new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = D(420), Easing = Spring },
                new DoubleTransition { Property = Layoutable.WidthProperty, Duration = D(420), Easing = Spring },
                new DoubleTransition { Property = Layoutable.HeightProperty, Duration = D(420), Easing = Spring },
                new DoubleTransition { Property = Visual.OpacityProperty, Duration = D(160) },
            ];
        thumb.Width = Math.Max(0, to.Width);
        thumb.Height = Math.Max(0, to.Height);
        thumb.RenderTransform = TransformOperations.Parse(FormattableString.Invariant($"translate({to.X:0.##}px, {to.Y:0.##}px)"));
        thumb.Opacity = to.Width > 0 ? 1 : 0;
    }

    /// <summary>A short "pop": the control grows a little and springs back (a confirmation, a tick, a new count).</summary>
    public static void Pop(Control c, double scale = 1.12)
    {
        if (!Enabled()) return;
        scale = S(scale);
        c.RenderTransformOrigin = RelativePoint.Center;
        c.Transitions = [new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = D(110), Easing = new CubicEaseOut() }];
        c.RenderTransform = TransformOperations.Parse(FormattableString.Invariant($"scale({scale})"));
        DispatcherTimer.RunOnce(() =>
        {
            c.Transitions = [new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = D(420), Easing = Spring }];
            c.RenderTransform = TransformOperations.Parse("scale(1)");
        }, Ms(115));
    }

    /// <summary>
    /// A window or sheet that comes up: it fades in and grows from 96 % to its size on a spring, as an iOS alert does.
    /// </summary>
    public static void Present(Control c, double from = 0.96, double dy = 8)
    {
        if (!Enabled()) return;
        from = S(from); dy = A(dy);
        c.RenderTransformOrigin = RelativePoint.Center;
        c.Transitions =
        [
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = D(160), Easing = new CubicEaseOut() },
            new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = D(460), Easing = Spring },
        ];
        c.Opacity = 0;
        c.RenderTransform = TransformOperations.Parse(FormattableString.Invariant($"translateY({dy}px) scale({from})"));
        Dispatcher.UIThread.Post(() => { c.Opacity = 1; c.RenderTransform = TransformOperations.Parse("translateY(0px) scale(1)"); }, DispatcherPriority.Background);
    }

    /// <summary>
    /// A thing that just appeared rises into place: it fades in while sliding by (dx, dy) on a spring, after <paramref name="delayMs"/>.
    /// Afterwards its own transitions and transform are given back to the styles (hover lift and press keep working).
    /// </summary>
    public static void Enter(Control c, double dx = 0, double dy = 12, int delayMs = 0, double fromScale = 1)
    {
        if (!Enabled()) return;
        dx = A(dx); dy = A(dy); fromScale = S(fromScale);
        c.Transitions =
        [
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = D(220), Easing = new CubicEaseOut() },
            new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = D(520), Easing = Spring },
        ];
        c.Opacity = 0;
        c.RenderTransform = TransformOperations.Parse(FormattableString.Invariant($"translate({dx}px, {dy}px) scale({fromScale})"));
        void Go() { c.Opacity = 1; c.RenderTransform = TransformOperations.Parse("translate(0px, 0px) scale(1)"); }
        if (delayMs <= 0) Dispatcher.UIThread.Post(Go, DispatcherPriority.Background); else DispatcherTimer.RunOnce(Go, Ms(delayMs));
        DispatcherTimer.RunOnce(() =>
        {
            c.ClearValue(Animatable.TransitionsProperty);
            c.ClearValue(Visual.RenderTransformProperty);
            c.ClearValue(Visual.OpacityProperty);
        }, Ms(delayMs + 620));
    }

    /// <summary>Items come in one after the other, top to bottom (at most <paramref name="max"/>, so a long list does not keep anyone waiting).</summary>
    public static void Stagger(IEnumerable<Control> items, int stepMs = 28, double dy = 14, int max = 40, double fromScale = 1)
    {
        var i = 0;
        foreach (var c in items.Take(max)) Enter(c, 0, dy, i++ * stepMs, fromScale);
    }

    /// <summary>Calls <paramref name="step"/> with 0..1 (already eased, a soft landing) in every frame for that many milliseconds; at once with 1 when nothing moves.</summary>
    public static void Run(Visual host, double ms, Action<double> step, Action? done = null)
    {
        if (!Enabled() || TopLevel.GetTopLevel(host) is null) { step(1); done?.Invoke(); return; }
        var ease = EaseOut; TimeSpan? first = null;
        step(0);
        void Frame(TimeSpan now)
        {
            first ??= now;
            var t = Math.Min(1, (now - first.Value).TotalMilliseconds / (ms * SlowMo));
            var on = t < 1 && TopLevel.GetTopLevel(host) is not null;
            step(on ? ease.Ease(t) : 1);
            if (on) NextFrame(host, Frame); else done?.Invoke();
        }
        NextFrame(host, Frame);
    }

    /// <summary>The rounded rectangle on the way from one to another (0 = the first, 1 = the second).</summary>
    public static RectangleGeometry Between(Rect from, Rect to, double fromRadius, double toRadius, double t)
    {
        double M(double a, double b) => a + (b - a) * t;
        var r = Math.Max(0, M(fromRadius, toRadius));
        return new RectangleGeometry(new Rect(M(from.X, to.X), M(from.Y, to.Y), Math.Max(0, M(from.Width, to.Width)), Math.Max(0, M(from.Height, to.Height))), r, r);
    }

    /// <summary>A bar fills from nothing to its width on a soft curve (progress, statistics).</summary>
    public static void Fill(Control bar, double width, int delayMs = 120)
    {
        if (!Enabled() || width <= 0) { bar.Width = width; return; }
        bar.Transitions = [new DoubleTransition { Property = Layoutable.WidthProperty, Duration = D(900), Easing = EaseOut }];
        bar.Width = 0;
        DispatcherTimer.RunOnce(() => bar.Width = width, Ms(delayMs));
    }
}
