using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The rubber of the Glassy Look: holds a piece of glass and lets it behave like a soft drop, as the iOS 26 controls do.
/// The glass leans a little toward the pointer, stretches in the direction it moves and squashes across it, swells when the pointer
/// comes in and wobbles back into shape when it leaves (an underdamped spring, so it overshoots a few times and settles).
/// Pressing and dragging is done by the glass itself (LiquidGlassInteractiveSurface: it grows under the finger and follows it).
/// </summary>
sealed class GlassJelly : Decorator
{
    // the springs: stiff enough to follow the hand, loose enough to wobble (damping ratio well under 1)
    const double Stiffness = 320, Damping = 0.32;
    const double Lean = 0.08, MaxLean = 6;           // how far it leans toward the pointer (DIP)
    const double Stretch = 0.00012, MaxStretch = 0.1;  // stretch per DIP/s of pointer speed

    readonly DispatcherTimer _timer;
    DateTime _last;
    Point _lastPointer; DateTime _lastPointerTime;
    // spring state: lean x/y, stretch x/y, swell (each value + velocity + target)
    double _lx, _vlx, _tlx, _ly, _vly, _tly, _sx, _vsx, _tsx, _sy, _vsy, _tsy, _sw, _vsw, _tsw;

    public static bool Enabled { get; set; } = true;

    public GlassJelly()
    {
        RenderTransformOrigin = RelativePoint.Center;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => Step();
        AddHandler(PointerMovedEvent, OnMoved, RoutingStrategies.Tunnel, true);
        AddHandler(PointerEnteredEvent, (_, _) => Kick(0.05), RoutingStrategies.Direct, true);
        AddHandler(PointerExitedEvent, (_, _) => { _tlx = _tly = _tsx = _tsy = _tsw = 0; Start(); }, RoutingStrategies.Direct, true);
    }

    /// <summary>A swell that springs back: the drop puffs up a little and wobbles.</summary>
    void Kick(double amount)
    {
        if (!Enabled) return;
        _vsw += amount * 28;
        Start();
    }

    void OnMoved(object? sender, PointerEventArgs e)
    {
        if (!Enabled || Bounds.Width <= 0) return;
        var p = e.GetPosition(this);
        var now = DateTime.UtcNow;
        var dt = Math.Max(0.008, (now - _lastPointerTime).TotalSeconds);
        var fresh = (now - _lastPointerTime).TotalMilliseconds > 250;
        var vx = fresh ? 0 : (p.X - _lastPointer.X) / dt;
        var vy = fresh ? 0 : (p.Y - _lastPointer.Y) / dt;
        _lastPointer = p; _lastPointerTime = now;
        var c = new Point(Bounds.Width / 2, Bounds.Height / 2);
        _tlx = Math.Clamp((p.X - c.X) * Lean, -MaxLean, MaxLean);
        _tly = Math.Clamp((p.Y - c.Y) * Lean * 1.4, -MaxLean * 0.6, MaxLean * 0.6);
        // stretch along the motion, the spring pulls it back while the pointer rests
        _vsx += Math.Clamp(Math.Abs(vx) * Stretch, 0, MaxStretch) * 18 - Math.Clamp(Math.Abs(vy) * Stretch, 0, MaxStretch) * 6;
        _vsy += Math.Clamp(Math.Abs(vy) * Stretch, 0, MaxStretch) * 18 - Math.Clamp(Math.Abs(vx) * Stretch, 0, MaxStretch) * 6;
        Start();
    }

    void Start()
    {
        if (_timer.IsEnabled) return;
        _last = DateTime.UtcNow;
        _timer.Start();
    }

    static bool Spring(ref double x, ref double v, double target, double dt)
    {
        var k = Stiffness / Math.Max(0.05, Motion.SlowMo * Motion.SlowMo);
        var c = 2 * Damping * Math.Sqrt(k);
        var a = -k * (x - target) - c * v;
        v += a * dt; x += v * dt;
        return Math.Abs(x - target) > 0.0004 || Math.Abs(v) > 0.004;
    }

    void Step()
    {
        var now = DateTime.UtcNow;
        var dt = Math.Clamp((now - _last).TotalSeconds, 0, 0.034);
        _last = now;
        var moving = false;
        // small steps keep the spring stable on a slow frame
        for (var i = 0; i < 4; i++)
        {
            var h = dt / 4;
            moving = Spring(ref _lx, ref _vlx, _tlx, h) | Spring(ref _ly, ref _vly, _tly, h) | Spring(ref _sx, ref _vsx, _tsx, h)
                   | Spring(ref _sy, ref _vsy, _tsy, h) | Spring(ref _sw, ref _vsw, _tsw, h);
        }
        var sx = 1 + Math.Clamp(_sx + _sw, -0.12, 0.12);
        var sy = 1 + Math.Clamp(_sy + _sw, -0.12, 0.12);
        RenderTransform = new MatrixTransform(Matrix.CreateScale(sx, sy) * Matrix.CreateTranslation(_lx, _ly));
        if (!moving && _tlx == 0 && _tly == 0)
        {
            RenderTransform = null;
            _timer.Stop();
        }
        else if (!moving) _timer.Stop();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer.Stop();
        RenderTransform = null;
    }
}
