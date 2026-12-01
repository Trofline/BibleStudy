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
/// The magnet of the Glassy Look, for every button, toggle and drop-down of the program (desktop and phone, menus included):
/// a button the pointer is over is pulled toward it as by a magnet, stretches in the direction the pointer moves and squashes across it,
/// puffs up a little when the pointer comes in, squashes when pressed, and wobbles back into shape when the pointer leaves
/// (underdamped springs: it overshoots a few times and settles). Only while <see cref="On"/> (the Glassy Look and animations on).
/// The movement sits on the animation layer of RenderTransform, so it lies over the press and hover styles and gives them back when it rests.
/// </summary>
static class GlassMagnet
{
    const double Stiffness = 300, Damping = 0.3;

    sealed class State
    {
        public double Lx, Vlx, Tlx, Ly, Vly, Tly, Sx, Vsx, Sy, Vsy, Sw, Vsw, Tsw;
        public Point LastPointer; public DateTime LastTime;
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
    static DispatcherTimer? _timer;
    static DateTime _last;
    static bool _installed;

    public static bool On { get; set; }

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

    /// <summary>How strongly a control moves: small buttons a lot, wide rows and big tiles only a little.</summary>
    static double Weight(Control c) => c.Bounds.Width > 260 || c.Bounds.Height > 90 ? 0.3 : 1;

    static State Of(Control c) => States.GetValue(c, _ => new State());

    static void Enter(Control c)
    {
        if (!On || !c.IsEffectivelyEnabled) return;
        var s = Of(c);
        s.Vsw += 1.3 * Weight(c);   // a little puff
        s.LastTime = default;
        Wake(c);
    }

    static void Leave(Control c)
    {
        if (!States.TryGetValue(c, out var s)) return;
        s.Tlx = s.Tly = s.Tsw = 0;
        Wake(c);
    }

    static void Move(Control c, PointerEventArgs e)
    {
        if (!On || !c.IsEffectivelyEnabled || c.Bounds.Width <= 0 || !c.IsPointerOver) return;
        // a move that started in a child of a nested button belongs to the innermost button only
        if (e.Source is Visual v && v != c && FindButton(v) is { } inner && inner != c) return;
        var s = Of(c);
        var p = e.GetPosition(c);
        var now = DateTime.UtcNow;
        var dt = (now - s.LastTime).TotalSeconds;
        var w = Weight(c);
        if (s.LastTime != default && dt is > 0.004 and < 0.25)
        {
            var vx = (p.X - s.LastPointer.X) / dt; var vy = (p.Y - s.LastPointer.Y) / dt;
            var ax = Math.Min(Math.Abs(vx) * 0.00012, 0.1) * w; var ay = Math.Min(Math.Abs(vy) * 0.00012, 0.1) * w;
            s.Vsx += ax * 16 - ay * 6; s.Vsy += ay * 16 - ax * 6;
        }
        s.LastPointer = p; s.LastTime = now;
        // the magnet: the button is drawn toward the pointer (strongest at its edge, never far)
        var max = Math.Min(7, Math.Max(2.5, c.Bounds.Width * 0.09)) * w;
        s.Tlx = Math.Clamp((p.X - c.Bounds.Width / 2) * 0.22, -max, max);
        s.Tly = Math.Clamp((p.Y - c.Bounds.Height / 2) * 0.3, -max * 0.7, max * 0.7);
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
        if (!On || !States.TryGetValue(c, out var s) && !down) return;
        s ??= Of(c);
        s.Tsw = down ? -0.07 * Weight(c) : 0;
        if (!down) s.Vsw += 1.0 * Weight(c);   // let go: it springs back past its size and settles
        Wake(c);
    }

    static void Wake(Control c)
    {
        if (!On && !Active.Contains(c)) return;
        Active.Add(c);
        if (_timer is null)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
            _timer.Tick += (_, _) => Step();
        }
        if (!_timer.IsEnabled) { _last = DateTime.UtcNow; _timer.Start(); }
    }

    static bool Spring(ref double x, ref double v, double target, double dt)
    {
        var k = Stiffness / Math.Max(1, Motion.SlowMo * Motion.SlowMo);
        var a = -k * (x - target) - 2 * Damping * Math.Sqrt(k) * v;
        v += a * dt; x += v * dt;
        return Math.Abs(x - target) > 0.0005 || Math.Abs(v) > 0.005;
    }

    static void Step()
    {
        var now = DateTime.UtcNow;
        var dt = Math.Clamp((now - _last).TotalSeconds, 0, 0.034);
        _last = now;
        foreach (var c in Active.ToList())
        {
            var s = Of(c);
            var moving = false;
            for (var i = 0; i < 4; i++)
            {
                var h = dt / 4;
                moving = Spring(ref s.Lx, ref s.Vlx, s.Tlx, h) | Spring(ref s.Ly, ref s.Vly, s.Tly, h) | Spring(ref s.Sx, ref s.Vsx, 0, h)
                       | Spring(ref s.Sy, ref s.Vsy, 0, h) | Spring(ref s.Sw, ref s.Vsw, s.Tsw, h);
            }
            var rests = !moving && s.Tlx == 0 && s.Tly == 0 && s.Tsw == 0;
            if (rests || !On || TopLevel.GetTopLevel(c) is null)
            {
                s.Binding?.Dispose(); s.Binding = null; s.Feed = null;
                s.Lx = s.Ly = s.Sx = s.Sy = s.Sw = s.Vlx = s.Vly = s.Vsx = s.Vsy = s.Vsw = 0;
                Active.Remove(c);
                continue;
            }
            if (s.Feed is null)
            {
                s.Feed = new Feed();
                c.RenderTransformOrigin = RelativePoint.Center;
                s.Binding = c.Bind(Visual.RenderTransformProperty, s.Feed, BindingPriority.Animation);
            }
            var sx = 1 + Math.Clamp(s.Sx + s.Sw, -0.14, 0.14);
            var sy = 1 + Math.Clamp(s.Sy + s.Sw, -0.14, 0.14);
            s.Feed.Push(new MatrixTransform(Matrix.CreateScale(sx, sy) * Matrix.CreateTranslation(s.Lx, s.Ly)));
            if (!moving) continue;
        }
        if (Active.Count == 0) _timer?.Stop();
    }
}
