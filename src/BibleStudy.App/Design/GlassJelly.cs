using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// Holds a piece of glass of the Glassy Look. Only the glass of the bars at the top (and the bottom bar of the phone) moves, and only a breath:
/// it leans a pixel or two toward the pointer and gets a touch larger while the pointer is over it, then eases back (a spring that is
/// nearly critically damped, so it settles without wobbling). The cards and pills of the panels (<see cref="Wobbly"/> false) stand still,
/// so nothing sways when a page is scrolled under the pointer.
/// The frames come from the screen (RequestAnimationFrame), not from a timer: a timer of its own beats against the refresh rate and stutters.
/// Pressing and dragging is done by the glass itself (LiquidGlassInteractiveSurface: it grows under the finger and follows it).
/// </summary>
sealed class GlassJelly : Decorator
{
    const double Stiffness = 260, Damping = 0.86;
    const double Lean = 0.03, MaxLean = 1.5;   // how far it leans toward the pointer (DIP)
    const double Swell = 0.012;                 // how much larger it gets while the pointer is over it

    TopLevel? _top;
    bool _running;
    TimeSpan? _last;
    double _lx, _vlx, _tlx, _ly, _vly, _tly, _sw, _vsw, _tsw;

    public static bool Enabled { get; set; } = true;

    /// <summary>Whether this piece of glass follows the pointer at all (only the bars do).</summary>
    public bool Wobbly { get; init; }

    public GlassJelly()
    {
        RenderTransformOrigin = RelativePoint.Center;
        AddHandler(PointerMovedEvent, OnMoved, RoutingStrategies.Tunnel, true);
        AddHandler(PointerEnteredEvent, (_, e) => { if (Wobbly && Enabled && e.Pointer.Type != PointerType.Touch) { _tsw = Swell; Start(); } }, RoutingStrategies.Direct, true);   // (a finger: the bar stays as it is)
        AddHandler(PointerExitedEvent, (_, _) => { _tlx = _tly = _tsw = 0; if (_lx != 0 || _ly != 0 || _sw != 0) Start(); }, RoutingStrategies.Direct, true);
    }

    void OnMoved(object? sender, PointerEventArgs e)
    {
        if (!Wobbly || !Enabled || Bounds.Width <= 0 || e.Pointer.Type == PointerType.Touch) return;
        var p = e.GetPosition(this);
        _tlx = Math.Clamp((p.X - Bounds.Width / 2) * Lean, -MaxLean, MaxLean);
        _tly = Math.Clamp((p.Y - Bounds.Height / 2) * Lean, -MaxLean * 0.5, MaxLean * 0.5);
        _tsw = Swell;
        Start();
    }

    void Start()
    {
        if (_running) return;
        _top ??= TopLevel.GetTopLevel(this);
        if (_top is null) return;
        _running = true;
        _last = null;
        Motion.NextFrame(this, Frame);
    }

    static bool Spring(ref double x, ref double v, double target, double dt)
    {
        var k = Stiffness / Math.Max(1, Motion.SlowMo * Motion.SlowMo);
        var a = -k * (x - target) - 2 * Damping * Math.Sqrt(k) * v;
        v += a * dt; x += v * dt;
        return Math.Abs(x - target) > 0.002 || Math.Abs(v) > 0.01;
    }

    void Frame(TimeSpan now)
    {
        var dt = _last is { } l ? Math.Clamp((now - l).TotalSeconds, 0.001, 0.05) : 1 / 60.0;
        _last = now;
        var moving = false;
        var steps = (int)Math.Ceiling(dt / 0.004);
        for (var i = 0; i < steps; i++)
        {
            var h = dt / steps;
            moving = Spring(ref _lx, ref _vlx, _tlx, h) | Spring(ref _ly, ref _vly, _tly, h) | Spring(ref _sw, ref _vsw, _tsw, h);
        }
        if (!moving) { _lx = _tlx; _ly = _tly; _sw = _tsw; _vlx = _vly = _vsw = 0; }
        var rest = _lx == 0 && _ly == 0 && _sw == 0;
        RenderTransform = rest ? null : new MatrixTransform(Matrix.CreateScale(1 + Motion.A(_sw), 1 + Motion.A(_sw)) * Matrix.CreateTranslation(Motion.A(_lx), Motion.A(_ly)));
        if (moving && _top is not null && TopLevel.GetTopLevel(this) is not null) Motion.NextFrame(this, Frame);
        else _running = false;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _tlx = _tly = _tsw = _lx = _ly = _sw = _vlx = _vly = _vsw = 0;
        _top = null;
        RenderTransform = null;
    }
}
