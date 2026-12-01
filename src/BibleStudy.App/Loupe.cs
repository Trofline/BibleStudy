using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The magnifier over the finger while words are chosen on a touch screen (as on an iPhone): a glass capsule above the thumb that shows the
/// text under it larger. It springs open out of the finger, follows it with a soft wobble, squeezes a little in the direction it moves and
/// shrinks away when the finger lifts. It lies over the whole window and lets every touch through; all of it is drawn in <see cref="Render"/>.
/// </summary>
public sealed class Loupe : Control
{
    public const double W = 168, H = 62, Zoom = 1.4;
    /// <summary>From the finger (or the mouse pointer) to the middle of the loupe: a thumb covers the text right above the spot it touches, a pointer much less.</summary>
    public double Lift { get; set; } = 88;

    readonly VisualBrush _content = new() { Stretch = Stretch.Fill, TileMode = TileMode.None };
    Visual? _source;
    IBrush? _paper;
    bool _dark, _animate = true, _shown, _running;
    TopLevel? _top;
    TimeSpan? _last;

    // spring state: middle of the loupe, the point of the text shown in its middle, its size and how much it is seen
    Spring _x, _y, _fx, _fy, _scale;
    double _opacity;

    public Loupe()
    {
        IsHitTestVisible = false;
        ClipToBounds = false;
    }

    public bool IsShown => _shown;

    /// <summary>Opens the loupe at the finger (<paramref name="finger"/> in the loupe's own space) over the text point <paramref name="focus"/> of <paramref name="source"/>.</summary>
    public void Show(Visual source, IBrush? paper, bool dark, bool animate, Point finger, Point focus)
    {
        _source = source; _paper = paper; _dark = dark; _animate = animate;
        _content.Visual = source;
        var target = Place(finger);
        if (!_shown || _opacity < 0.05)
        {
            // it grows out of the finger: starts small just above it
            _x = new Spring(target.X); _y = new Spring(finger.Y - H * 0.25);
            _fx = new Spring(focus.X); _fy = new Spring(focus.Y);
            _scale = new Spring(animate ? 0.28 : 1);
            _opacity = animate ? 0 : 1;
        }
        _shown = true;
        Retarget(target, focus);
    }

    /// <summary>The finger moved (or the text under it scrolled): the loupe follows.</summary>
    public void Move(Point finger, Point focus)
    {
        if (!_shown) return;
        Retarget(Place(finger), focus);
    }

    public void Hide()
    {
        if (!_shown) return;
        _shown = false;
        _scale.Target = 0.55;
        Kick();
    }

    void Retarget(Point loupe, Point focus)
    {
        _x.Target = loupe.X; _y.Target = loupe.Y;
        _fx.Target = focus.X; _fy.Target = focus.Y;
        _scale.Target = 1;
        if (!_animate) { _x.Snap(); _y.Snap(); _fx.Snap(); _fy.Snap(); _scale.Snap(); _opacity = 1; }
        Aim();
        Kick();
    }

    /// <summary>Where the middle of the loupe goes for a finger: above it, kept inside the window.</summary>
    Point Place(Point finger)
    {
        var w = Bounds.Width > 0 ? Bounds.Width : 10_000;
        var x = Math.Clamp(finger.X, W / 2 + 8, Math.Max(W / 2 + 8, w - W / 2 - 8));
        var y = Math.Max(H / 2 + 8, finger.Y - Lift);
        return new Point(x, y);
    }

    /// <summary>The piece of the text the loupe shows: around the focus, smaller than the loupe by its zoom.</summary>
    void Aim() => _content.SourceRect = new RelativeRect(_fx.Value - W / Zoom / 2, _fy.Value - H / Zoom / 2, W / Zoom, H / Zoom, RelativeUnit.Absolute);

    void Kick()
    {
        InvalidateVisual();
        if (_running) return;
        _top ??= TopLevel.GetTopLevel(this);
        if (_top is null) return;
        _running = true;
        _last = null;
        _top.RequestAnimationFrame(Frame);
    }

    void Frame(TimeSpan now)
    {
        var dt = _last is { } l ? Math.Clamp((now - l).TotalSeconds, 0.001, 0.05) : 1 / 60.0;
        _last = now;
        if (_animate)
        {
            // a few small steps per frame keep the springs steady at 60 and at 120 Hz
            var steps = (int)Math.Ceiling(dt / 0.004);
            var h = dt / steps;
            for (var i = 0; i < steps; i++)
            {
                _x.Step(h, 620, 0.62); _y.Step(h, 620, 0.62);
                _fx.Step(h, 1500, 0.95); _fy.Step(h, 1100, 0.9);
                _scale.Step(h, _shown ? 480 : 900, _shown ? 0.48 : 1);
            }
            var to = _shown ? 1 : 0;
            _opacity += (to - _opacity) * (1 - Math.Exp(-dt * (_shown ? 22 : 26)));
        }
        else if (!_shown) _opacity = 0;
        Aim();
        InvalidateVisual();
        var settled = _x.Settled && _y.Settled && _fx.Settled && _fy.Settled && _scale.Settled && Math.Abs(_opacity - (_shown ? 1 : 0)) < 0.005;
        if (!_shown && _opacity < 0.01) { _opacity = 0; settled = true; _content.Visual = null; _source = null; }
        if (settled) { _running = false; return; }
        _top?.RequestAnimationFrame(Frame);
    }

    public override void Render(DrawingContext context)
    {
        if (_opacity <= 0.005 || _source is null) return;
        var s = Math.Max(0.05, _scale.Value);
        // a jelly squeeze in the direction of the movement: wider when it moves sideways, taller when it moves up or down
        var kx = Math.Clamp(Math.Abs(_x.Velocity) * 0.000035, 0, 0.07);
        var ky = Math.Clamp(Math.Abs(_y.Velocity) * 0.000035, 0, 0.07);
        var sx = s * (1 + kx - ky * 0.6);
        var sy = s * (1 + ky - kx * 0.6);
        var c = new Point(_x.Value, _y.Value);
        var anchor = new Point(c.X, c.Y + H / 2);   // it grows out of its lower edge, towards the finger
        var m = Matrix.CreateTranslation(-anchor.X, -anchor.Y) * Matrix.CreateScale(sx, sy) * Matrix.CreateTranslation(anchor.X, anchor.Y);
        var rect = new Rect(c.X - W / 2, c.Y - H / 2, W, H);
        var round = new RoundedRect(rect, H / 2);

        using var _o = context.PushOpacity(Math.Clamp(_opacity, 0, 1));
        using var _t = context.PushTransform(m);
        context.DrawRectangle(_paper ?? Brushes.White, null, round, Shadows);
        using (context.PushClip(round))
        {
            context.DrawRectangle(_content, null, rect);
            // the glass: light falls in from above and gathers along the lower edge
            context.DrawRectangle(_dark ? SheenDark : SheenLight, null, rect);
        }
        context.DrawRectangle(null, _dark ? RimDark : RimLight, new RoundedRect(rect.Deflate(0.6), H / 2 - 0.6));
        context.DrawRectangle(null, _dark ? EdgeDark : EdgeLight, new RoundedRect(rect.Inflate(0.5), H / 2 + 0.5));
    }

    static readonly BoxShadows Shadows = BoxShadows.Parse("0 10 30 0 #38000000, 0 2 6 0 #26000000");

    static LinearGradientBrush Gradient(params (double Offset, uint Color)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative) };
        foreach (var (o, c) in stops) b.GradientStops.Add(new GradientStop(Color.FromUInt32(c), o));
        return b;
    }

    static LinearGradientBrush Diagonal(params (double Offset, uint Color)[] stops)
    {
        var b = Gradient(stops);
        b.StartPoint = new RelativePoint(0.15, 0, RelativeUnit.Relative);
        b.EndPoint = new RelativePoint(0.85, 1, RelativeUnit.Relative);
        return b;
    }

    static readonly IBrush SheenLight = Gradient((0, 0x52FFFFFF), (0.38, 0x0CFFFFFF), (0.62, 0x00FFFFFF), (1, 0x14FFFFFF));
    static readonly IBrush SheenDark = Gradient((0, 0x30FFFFFF), (0.38, 0x08FFFFFF), (0.62, 0x00FFFFFF), (1, 0x10FFFFFF));
    static readonly IPen RimLight = new Pen(Diagonal((0, 0xF2FFFFFF), (0.45, 0x40FFFFFF), (0.7, 0x22FFFFFF), (1, 0xB0FFFFFF)), 1.2);
    static readonly IPen RimDark = new Pen(Diagonal((0, 0x90FFFFFF), (0.45, 0x22FFFFFF), (0.7, 0x12FFFFFF), (1, 0x60FFFFFF)), 1.2);
    static readonly IPen EdgeLight = new Pen(new SolidColorBrush(Color.FromUInt32(0x22000000)), 0.8);
    static readonly IPen EdgeDark = new Pen(new SolidColorBrush(Color.FromUInt32(0x66000000)), 0.8);

    /// <summary>A damped spring towards a target: little damping wobbles, a damping of 1 comes to rest without swinging over.</summary>
    struct Spring(double value)
    {
        public double Value = value, Velocity, Target = value;

        public void Step(double dt, double stiffness, double damping)
        {
            var c = 2 * Math.Sqrt(stiffness) * damping;
            Velocity += (-stiffness * (Value - Target) - c * Velocity) * dt;
            Value += Velocity * dt;
        }

        public void Snap() { Value = Target; Velocity = 0; }

        public readonly bool Settled => Math.Abs(Value - Target) < 0.05 && Math.Abs(Velocity) < 0.5;
    }
}
