using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// The magnet of the Glassy Look, only for the buttons and drop-downs of the bars at the top (the top bar and the reading bar; see
/// <see cref="Allowed"/>): the content of a button the pointer is over is drawn toward the pointer as by a magnet (a few pixels, strongest
/// at the edge) and gets a touch larger, dips a little when pressed, and eases back when the pointer leaves. The pull follows with a little
/// life (it overshoots barely), the swell is critically damped, so coming in only gives a small puff and nothing keeps wobbling. The frames come from
/// the screen (RequestAnimationFrame) instead of a timer of its own, which beat against the refresh rate and stuttered.
/// Only while <see cref="On"/> (the Glassy Look and animations on).
/// The movement sits on the animation layer of RenderTransform, so it lies over the press and hover styles and gives them back when it rests.
/// </summary>
static class GlassMagnet
{
    const double Stiffness = 300, PullDamping = 0.72, SwellDamping = 0.95, EnterSwell = 0.018;

    sealed class State
    {
        public double Lx, Vlx, Tlx, Ly, Vly, Tly, Sw, Vsw, Tsw;
        public bool? Allowed;
        public Feed? Feed; public IDisposable? Binding;
    }

    /// <summary>Hands the transform to the control, once, at the animation layer; disposing it gives the styles back.</summary>
    sealed class Feed : IObservable<ITransform?>
    {
        IObserver<ITransform?>? _o; ITransform? _v;
        public IDisposable Subscribe(IObserver<ITransform?> o) { _o = o; o.OnNext(_v); return new Off(() => _o = null); }
        public void Push(ITransform? t) { _v = t; _o?.OnNext(t); }
    }
    sealed class Off(Action a) : IDisposable { public void Dispose() => a(); }

    static readonly ConditionalWeakTable<Control, State> States = new();
    static readonly HashSet<Control> Active = [];
    static TopLevel? _top;
    static bool _running, _installed;
    static TimeSpan? _last;

    public static bool On { get; set; }

    /// <summary>Which controls move at all (the window says: those of its bars at the top). Asked once per control.</summary>
    public static Func<Control, bool> Allowed { get; set; } = _ => false;

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        foreach (var t in new[] { typeof(Button), typeof(ComboBox) })
        {
            InputElement.PointerEnteredEvent.AddClassHandler(t, (s, _) => Enter((Control)s!), handledEventsToo: true);
            InputElement.PointerExitedEvent.AddClassHandler(t, (s, _) => Leave((Control)s!), handledEventsToo: true);
            InputElement.PointerMovedEvent.AddClassHandler(t, (s, e) => Move((Control)s!, (PointerEventArgs)e), RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
            InputElement.PointerPressedEvent.AddClassHandler(t, (s, _) => Press((Control)s!, true), RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
            InputElement.PointerReleasedEvent.AddClassHandler(t, (s, _) => Press((Control)s!, false), RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
            InputElement.PointerCaptureLostEvent.AddClassHandler(t, (s, _) => Press((Control)s!, false), RoutingStrategies.Direct | RoutingStrategies.Bubble, true);
        }
    }

    static State Of(Control c) => States.GetValue(c, _ => new State());

    static bool Moves(Control c)
    {
        if (!On || !c.IsEffectivelyEnabled || c.Bounds.Width <= 0) return false;
        var s = Of(c);
        return s.Allowed ??= Allowed(c);
    }

    static void Enter(Control c)
    {
        if (!Moves(c)) return;
        Of(c).Tsw = EnterSwell;
        Wake(c);
    }

    static void Leave(Control c)
    {
        if (!States.TryGetValue(c, out var s)) return;
        s.Tlx = s.Tly = s.Tsw = 0;
        if (Active.Contains(c) || s.Lx != 0 || s.Ly != 0 || s.Sw != 0) Wake(c);
    }

    static void Move(Control c, PointerEventArgs e)
    {
        if (!c.IsPointerOver || e.Pointer.Type == PointerType.Touch || !Moves(c)) return;
        // a move that started in a child of a nested button belongs to the innermost button only
        if (e.Source is Visual v && v != c && FindButton(v) is { } inner && inner != c) return;
        var s = Of(c);
        var p = e.GetPosition(c);
        // the magnet: the content is drawn toward the pointer (strongest at the edge, never far; a bit less than the first version)
        var max = Math.Min(5, Math.Max(2, c.Bounds.Width * 0.065));
        s.Tlx = Math.Clamp((p.X - c.Bounds.Width / 2) * 0.16, -max, max);
        s.Tly = Math.Clamp((p.Y - c.Bounds.Height / 2) * 0.2, -max * 0.6, max * 0.6);
        if (s.Tsw == 0) s.Tsw = EnterSwell;
        Wake(c);
    }

    static Control? FindButton(Visual v)
    {
        for (Visual? x = v; x is not null; x = x.GetVisualParent())
            if (x is Button or ComboBox) return (Control)x;
        return null;
    }

    static void Press(Control c, bool down)
    {
        if (down ? !Moves(c) : !States.TryGetValue(c, out _)) return;
        var s = Of(c);
        s.Tsw = down ? -0.04 : c.IsPointerOver ? EnterSwell : 0;
        Wake(c);
    }

    static void Wake(Control c)
    {
        Active.Add(c);
        if (_running) return;
        _top = TopLevel.GetTopLevel(c);
        if (_top is null) { Active.Remove(c); return; }
        _running = true;
        _last = null;
        Motion.NextFrame(c, Frame);
    }

    static bool Spring(ref double x, ref double v, double target, double dt, double damping)
    {
        var k = Stiffness / Math.Max(1, Motion.SlowMo * Motion.SlowMo);
        var a = -k * (x - target) - 2 * damping * Math.Sqrt(k) * v;
        v += a * dt; x += v * dt;
        return Math.Abs(x - target) > 0.002 || Math.Abs(v) > 0.01;
    }

    static void Frame(TimeSpan now)
    {
        var dt = _last is { } l ? Math.Clamp((now - l).TotalSeconds, 0.001, 0.05) : 1 / 60.0;
        _last = now;
        var steps = (int)Math.Ceiling(dt / 0.004);
        foreach (var c in Active.ToList())
        {
            var s = Of(c);
            var moving = false;
            for (var i = 0; i < steps; i++)
            {
                var h = dt / steps;
                moving = Spring(ref s.Lx, ref s.Vlx, s.Tlx, h, PullDamping) | Spring(ref s.Ly, ref s.Vly, s.Tly, h, PullDamping) | Spring(ref s.Sw, ref s.Vsw, s.Tsw, h, SwellDamping);
            }
            if (!moving) { s.Lx = s.Tlx; s.Ly = s.Tly; s.Sw = s.Tsw; s.Vlx = s.Vly = s.Vsw = 0; }
            var rests = !moving && s.Tlx == 0 && s.Tly == 0 && s.Tsw == 0;
            if (rests || !On || TopLevel.GetTopLevel(c) is null)
            {
                s.Binding?.Dispose(); s.Binding = null; s.Feed = null;
                s.Lx = s.Ly = s.Sw = s.Vlx = s.Vly = s.Vsw = s.Tlx = s.Tly = s.Tsw = 0;
                Active.Remove(c);
                continue;
            }
            if (s.Feed is null)
            {
                s.Feed = new Feed();
                c.RenderTransformOrigin = RelativePoint.Center;
                s.Binding = c.Bind(Visual.RenderTransformProperty, s.Feed, BindingPriority.Animation);
            }
            s.Feed.Push(new MatrixTransform(Matrix.CreateScale(1 + Motion.A(s.Sw), 1 + Motion.A(s.Sw)) * Matrix.CreateTranslation(Motion.A(s.Lx), Motion.A(s.Ly))));
            // (at rest on its target, under the pointer: nothing to draw until the pointer moves again)
            if (!moving) Active.Remove(c);
        }
        if (Active.Count > 0 && _top is not null) Motion.NextFrame(Active.First(), Frame);
        else _running = false;
    }
}
