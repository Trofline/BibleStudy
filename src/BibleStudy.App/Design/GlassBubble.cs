using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// The bubble of a glass bar group at the top: a small capsule of lighter glass sits under the button the pointer is over and glides
/// (a spring, as the selection of an iOS tab bar) to the next button when the pointer moves along the group, instead of each button lighting
/// up on its own. It comes in where the pointer enters, dims a little while a button is pressed and fades out when the pointer leaves the group.
/// It lies behind the buttons (their own hover ground is not needed under it) and takes no input.
/// </summary>
sealed class GlassBubble : Grid
{
    const double Stiffness = 420, Damping = 0.78;

    readonly Border _bubble = new() { IsHitTestVisible = false, Opacity = 0 };
    readonly Canvas _layer = new() { IsHitTestVisible = false, ClipToBounds = false };
    Control? _over;
    bool _running, _pressed;
    TimeSpan? _last;
    double _x, _y, _w, _h, _vx, _vy, _vw, _vh, _o;
    double _tx, _ty, _tw, _th, _to;

    public static Func<bool> Enabled { get; set; } = () => true;

    public GlassBubble(Control content)
    {
        _layer.Children.Add(_bubble);
        Children.Add(_layer);
        Children.Add(content);
        AddHandler(PointerMovedEvent, (_, e) => Track(e), RoutingStrategies.Tunnel, true);
        AddHandler(PointerExitedEvent, (_, _) => { _over = null; _to = 0; Start(); }, RoutingStrategies.Direct, true);
        AddHandler(PointerPressedEvent, (_, e) => { _pressed = true; Retint(); if (e.Pointer.Type == PointerType.Touch && Enabled()) { _touch = true; TrackAt(e.GetPosition(this)); } }, RoutingStrategies.Tunnel, true);
        AddHandler(PointerReleasedEvent, (_, e) => { _pressed = false; Retint(); if (_touch) EndTouch(); }, RoutingStrategies.Tunnel, true);
        AddHandler(PointerCaptureLostEvent, (_, _) => { if (_touch) EndTouch(); }, RoutingStrategies.Direct, true);
        ActualThemeVariantChanged += (_, _) => Retint();
        Retint();
    }

    public Control Content => (Control)Children[1];

    /// <summary>Gives the content back (when the glass goes away).</summary>
    public Control Release()
    {
        var c = Content;
        Children.Remove(c);
        return c;
    }

    void Retint()
    {
        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        _bubble.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(dark ? (_pressed ? 60 : 44) : (_pressed ? 150 : 200)), 255, 255, 255), 0),
                new GradientStop(Color.FromArgb((byte)(dark ? (_pressed ? 40 : 26) : (_pressed ? 110 : 150)), 255, 255, 255), 1),
            },
        };
        _bubble.BorderBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(dark ? 90 : 255), 255, 255, 255), 0),
                new GradientStop(Color.FromArgb((byte)(dark ? 16 : 90), 255, 255, 255), 0.6),
                new GradientStop(Color.FromArgb((byte)(dark ? 40 : 160), 255, 255, 255), 1),
            },
        };
        _bubble.BorderThickness = new Thickness(1);
        _bubble.BoxShadow = BoxShadows.Parse(dark ? "0 2 8 0 #40000000" : "0 2 8 0 #183C2A10");
    }

    /// <summary>
    /// A finger (the bottom bar of the phone, as the tab bar of iOS): the bubble comes up under the pressed button and glides along under
    /// the finger while it slides over the bar; it goes when the finger lifts. (The pressed button holds the pointer, so the button under
    /// the finger is found by its place, not by the source of the event.)
    /// </summary>
    bool _touch;

    void TrackAt(Point p)
    {
        var button = Content.GetVisualDescendants().OfType<Control>()
            .Where(c => c is Button or ToggleButton && c.IsEffectivelyEnabled && c.IsEffectivelyVisible && c.Bounds.Width > 0)
            .FirstOrDefault(c => c.TranslatePoint(default, this) is { } at && new Rect(at, c.Bounds.Size).Contains(new Point(p.X, Math.Clamp(p.Y, at.Y + 1, Math.Max(at.Y + 1, at.Y + c.Bounds.Height - 1)))));
        if (button is null || button.TranslatePoint(default, this) is not { } pos) return;
        var fresh = _o < 0.05;
        _over = button;
        _tx = pos.X; _ty = pos.Y; _tw = button.Bounds.Width; _th = button.Bounds.Height; _to = 1;
        if (fresh) { _x = _tx + _tw * 0.06; _y = _ty + _th * 0.06; _w = _tw * 0.88; _h = _th * 0.88; _vx = _vy = _vw = _vh = 0; }
        Start();
    }

    void EndTouch() { _touch = false; _over = null; _to = 0; Start(); }

    void Track(PointerEventArgs e)
    {
        if (_touch && e.Pointer.Type == PointerType.Touch) { TrackAt(e.GetPosition(this)); return; }
        if (!Enabled() || e.Pointer.Type == PointerType.Touch) return;
        var button = ButtonAt(e.Source as Visual);
        if (button is null || button.TranslatePoint(default, this) is not { } at || button.Bounds.Width <= 0) { _over = null; _to = 0; Start(); return; }
        var fresh = _o < 0.05;
        _over = button;
        _tx = at.X; _ty = at.Y; _tw = button.Bounds.Width; _th = button.Bounds.Height; _to = 1;
        // coming in: the bubble appears where the pointer is (a touch smaller, it swells to size); moving along: it glides over
        if (fresh) { _x = _tx + _tw * 0.06; _y = _ty + _th * 0.06; _w = _tw * 0.88; _h = _th * 0.88; _vx = _vy = _vw = _vh = 0; }
        Start();
    }

    Control? ButtonAt(Visual? v)
    {
        for (var x = v; x is not null && x != this; x = x.GetVisualParent())
            if (x is Button or ToggleButton or ComboBox && ((Control)x).IsEffectivelyEnabled && ((Control)x).IsVisible) return (Control)x;
        return null;
    }

    void Start()
    {
        if (_running) return;
        if (TopLevel.GetTopLevel(this) is null) return;
        _running = true; _last = null;
        Motion.NextFrame(this, Frame);
    }

    static bool Spring(ref double x, ref double v, double target, double dt, double k, double damping)
    {
        var a = -k * (x - target) - 2 * damping * Math.Sqrt(k) * v;
        v += a * dt; x += v * dt;
        return Math.Abs(x - target) > 0.05 || Math.Abs(v) > 0.5;
    }

    void Frame(TimeSpan now)
    {
        var dt = _last is { } l ? Math.Clamp((now - l).TotalSeconds, 0.001, 0.05) : 1 / 60.0;
        _last = now;
        // the button may have moved (the bar was laid out again): follow it
        if (_over is not null && _over.TranslatePoint(default, this) is { } at) { _tx = at.X; _ty = at.Y; _tw = _over.Bounds.Width; _th = _over.Bounds.Height; }
        var k = Stiffness / Math.Max(1, Motion.SlowMo * Motion.SlowMo);
        var moving = false;
        var steps = (int)Math.Ceiling(dt / 0.004);
        for (var i = 0; i < steps; i++)
        {
            var h = dt / steps;
            moving = Spring(ref _x, ref _vx, _tx, h, k, Damping) | Spring(ref _y, ref _vy, _ty, h, k, Damping)
                   | Spring(ref _w, ref _vw, _tw, h, k, Damping) | Spring(ref _h, ref _vh, _th, h, k, Damping);
            var fadeMoving = Math.Abs(_o - _to) > 0.005;
            _o += (_to - _o) * (1 - Math.Exp(-h / (_to > _o ? 0.06 : 0.12)));
            moving |= fadeMoving;
        }
        if (!moving) { _x = _tx; _y = _ty; _w = _tw; _h = _th; _o = _to; _vx = _vy = _vw = _vh = 0; }
        Canvas.SetLeft(_bubble, _x); Canvas.SetTop(_bubble, _y);
        _bubble.Width = Math.Max(0, _w); _bubble.Height = Math.Max(0, _h);
        _bubble.CornerRadius = new CornerRadius(Math.Max(0, _h) / 2);
        _bubble.Opacity = Math.Clamp(_o, 0, 1);
        if (moving && TopLevel.GetTopLevel(this) is not null) Motion.NextFrame(this, Frame);
        else _running = false;
    }
}
