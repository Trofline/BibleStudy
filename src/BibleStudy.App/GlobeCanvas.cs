using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// The globe with a journey on it: the ball turns under the finger or the mouse (and runs on a little), the wheel and two fingers zoom. While a
/// journey plays, a light walks along the way and the globe turns with it.
/// </summary>
public sealed class GlobeCanvas : Control
{
    /// <summary>A stop was tapped (its index).</summary>
    public event Action<int>? StopTapped;
    /// <summary>The traveller has reached a stop, or is on the way to it.</summary>
    public event Action<int>? Arrived;
    public event Action? PlayingChanged;

    GlobeMap? _map;
    Journey? _journey;
    readonly List<Leg> _legs = [];
    double _at;                                  // 0 = at the first stop, 1.5 = halfway to the third
    double _lon = 20, _lat = 20, _scale = 1;     // the eye; scale 1 = the whole ball fits
    double _toLon = 20, _toLat = 20, _toScale = 1;
    bool _flying;                                // the eye is on its way to _to…
    double _flySpeed = 3.2;
    Vector _drift;                               // degrees per second after letting go
    bool _running, _playing; TimeSpan? _last; double _rest;
    int _hover = -1;

    /// <summary>What covers the left or the lower edge (the card): the ball sits in the middle of what is left free.</summary>
    public Thickness Covered { get => _covered; set { if (_covered == value) return; _covered = value; InvalidateVisual(); } }
    Thickness _covered;

    /// <summary>The way to a stop as points on the ball, with the length walked up to each (degrees).</summary>
    sealed record Leg(Vector3D[] Points, double[] Length, bool Sea) { public double Whole => Length[^1]; }

    public GlobeCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        GestureRecognizers.Add(new PinchGestureRecognizer());
        AddHandler(PinchEvent, (_, e) =>
        {
            if (_pinch < 0) { _pinch = _scale; _grab = null; _drift = default; }
            Hands(); _scale = Clamp(_pinch * e.Scale); InvalidateVisual(); e.Handled = true;
        });
        AddHandler(PinchEndedEvent, (_, _) => { _pinch = -1; InvalidateVisual(); });
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        DetachedFromVisualTree += (_, _) => { _running = false; if (_playing) { _playing = false; PlayingChanged?.Invoke(); } };
    }

    double _pinch = -1;

    internal void SetMap(GlobeMap map) { _map = map; InvalidateVisual(); }

    // ---- the journey --------------------------------------------------------------------------------------------------

    public int StopCount => _journey?.Stops.Count ?? 0;
    public bool Playing => _playing;
    public int Current => (int)Math.Round(_at);

    /// <summary>Shows a journey from its first stop; the globe turns to it.</summary>
    public void Show(Journey journey)
    {
        Pause();
        _journey = journey; _legs.Clear(); _at = 0; _hover = -1;
        for (var i = 0; i < journey.Stops.Count; i++)
        {
            var s = journey.Stops[i];
            var from = i == 0 ? s.Way[^1] : journey.Stops[i - 1].Way[^1];
            _legs.Add(MakeLeg([from, .. s.Way], s.BySea));
        }
        Whole();
    }

    static Leg MakeLeg(List<(double Lon, double Lat)> way, bool sea)
    {
        // a soft curve through the points of the way (Catmull-Rom), about every tenth of a degree
        var points = new List<Vector3D>();
        for (var i = 0; i + 1 < way.Count; i++)
        {
            var a = way[Math.Max(0, i - 1)]; var b = way[i]; var c = way[i + 1]; var d = way[Math.Min(way.Count - 1, i + 2)];
            var n = Math.Clamp((int)(Math.Sqrt(Math.Pow(c.Lon - b.Lon, 2) + Math.Pow(c.Lat - b.Lat, 2)) * 10), 6, 60);
            // long and short stretches side by side would overshoot: the tangents are as long as the shorter neighbour allows
            double Span((double Lon, double Lat) p, (double Lon, double Lat) q) => Math.Max(1e-6, Math.Sqrt(Math.Pow(p.Lon - q.Lon, 2) + Math.Pow(p.Lat - q.Lat, 2)));
            var here = Span(b, c); var kb = Math.Min(1, 2 * here / (Span(a, b) + here)) * 0.5; var kc = Math.Min(1, 2 * here / (Span(c, d) + here)) * 0.5;
            for (var s = 0; s < n; s++)
            {
                var t = (double)s / n; double t2 = t * t, t3 = t2 * t;
                double H(double p0, double p1, double m0, double m1) => (2 * t3 - 3 * t2 + 1) * p0 + (t3 - 2 * t2 + t) * m0 + (-2 * t3 + 3 * t2) * p1 + (t3 - t2) * m1;
                points.Add(GlobeMap.OnGlobe(H(b.Lon, c.Lon, (c.Lon - a.Lon) * kb, (d.Lon - b.Lon) * kc), H(b.Lat, c.Lat, (c.Lat - a.Lat) * kb, (d.Lat - b.Lat) * kc)));
            }
        }
        points.Add(GlobeMap.OnGlobe(way[^1].Lon, way[^1].Lat));
        var length = new double[points.Count];
        for (var i = 1; i < points.Count; i++) length[i] = length[i - 1] + (points[i] - points[i - 1]).Length * 180 / Math.PI;
        return new Leg([.. points], length, sea);
    }

    /// <summary>The whole journey in the picture.</summary>
    public void Whole()
    {
        if (_journey is null) return;
        var (lon, lat, reach) = Around(0, StopCount - 1);
        FlyTo(lon, lat, ScaleFor(reach));
    }

    /// <summary>The whole ball.</summary>
    public void FarAway() { Pause(); FlyTo(_lon, Math.Clamp(_lat, -35, 35), 1); }

    public void Zoom(double factor) { Hands(); FlyTo(_lon, _lat, Clamp((_flying ? _toScale : _scale) * factor), 7); }

    /// <summary>The middle and half the width (degrees) of the ways to the stops <paramref name="from"/>+1 … <paramref name="to"/>.</summary>
    (double Lon, double Lat, double Reach) Around(int from, int to)
    {
        double w = 180, e = -180, s = 90, n = -90;
        void Take(Vector3D p) { var lon = Math.Atan2(p.Y, p.X) * 180 / Math.PI; var lat = Math.Asin(Math.Clamp(p.Z, -1, 1)) * 180 / Math.PI; w = Math.Min(w, lon); e = Math.Max(e, lon); s = Math.Min(s, lat); n = Math.Max(n, lat); }
        Take(_legs[from].Points[^1]);
        for (var i = from + 1; i <= to; i++) foreach (var p in _legs[i].Points) Take(p);
        var room = Room;
        var across = (e - w) / 2 * Math.Cos((s + n) / 2 * Math.PI / 180) / Math.Max(0.4, Math.Min(1.6, room.Width / Math.Max(1, room.Height)));
        return ((w + e) / 2, (s + n) / 2, Math.Max(across, (n - s) / 2));
    }

    Size Room => new(Math.Max(80, Bounds.Width - _covered.Left), Math.Max(80, Bounds.Height - _covered.Bottom));
    double Fit => Math.Max(40, Math.Min(Room.Width, Room.Height) * 0.44);
    double Clamp(double scale) => Math.Clamp(scale, 0.7, 13000 / Fit);

    /// <summary>The scale at which <paramref name="reach"/> degrees around the middle fill about two thirds of the picture.</summary>
    double ScaleFor(double reach)
    {
        var half = Room.Height / 2 * 0.70;
        return Math.Clamp(half / (Math.Sin(Math.Clamp(reach, 0.9, 60) * Math.PI / 180) * Fit), 1, 7000 / Fit);
    }

    void FlyTo(double lon, double lat, double scale, double speed = 3.2)
    {
        _drift = default;
        while (lon - _lon > 180) lon -= 360; while (lon - _lon < -180) lon += 360;
        (_toLon, _toLat, _toScale, _flySpeed) = (lon, Math.Clamp(lat, -85, 85), scale, speed);
        if (!Motion.Enabled() || Bounds.Width < 1) { (_lon, _lat, _scale) = (_toLon, _toLat, _toScale); _flying = false; InvalidateVisual(); return; }
        _flying = true; Run();
    }

    /// <summary>Shows the journey from far away and comes closer (when the page opens).</summary>
    public void ComeIn()
    {
        if (!Motion.Enabled()) return;
        _lon = _toLon - Motion.A(70); _lat = _toLat - Motion.A(12); _scale = 0.9; _flySpeed = 1.7; _flying = true; Run();
    }

    /// <summary>To a stop: the light stands there, the globe turns to it.</summary>
    public void GoTo(int stop)
    {
        if (_journey is null) return;
        Pause();
        stop = Math.Clamp(stop, 0, StopCount - 1);
        _at = stop;
        LookAt(stop);
        Arrived?.Invoke(stop);
        InvalidateVisual();
    }

    void LookAt(int stop)
    {
        // near enough to see the way here and the way on
        var (_, _, reach) = Around(Math.Max(0, stop - 1), Math.Min(StopCount - 1, stop + 1));
        var s = _journey!.Stops[stop];
        FlyTo(s.Longitude, s.Latitude, ScaleFor(reach * 1.25));
    }

    public void Play()
    {
        if (_journey is null || _playing) return;
        if (_at >= StopCount - 1) _at = 0;
        _playing = true; _rest = 0.5; _drift = default; _shownStop = -1;
        PlayingChanged?.Invoke();
        Say(Current);
        Run();
    }

    public void Pause() { if (!_playing) return; _playing = false; PlayingChanged?.Invoke(); InvalidateVisual(); }

    int _shownStop = -1;
    void Say(int stop) { if (_shownStop == stop) return; _shownStop = stop; Arrived?.Invoke(stop); }

    // ---- the frames ---------------------------------------------------------------------------------------------------

    void Run() { if (_running) return; _running = true; _last = null; Motion.NextFrame(this, Frame); }

    void Frame(TimeSpan now)
    {
        if (TopLevel.GetTopLevel(this) is null || !IsEffectivelyVisible) { _running = false; Pause(); return; }
        var dt = Math.Clamp((now - (_last ?? now)).TotalSeconds, 0, 0.1) / Motion.SlowMo; _last = now;
        if (_playing) Walk(dt);
        if (_flying)
        {
            var k = 1 - Math.Exp(-dt * _flySpeed);
            _lon += (_toLon - _lon) * k; _lat += (_toLat - _lat) * k; _scale *= Math.Pow(_toScale / _scale, k);
            var px = _scale * Fit * Math.PI / 180;
            if (!_playing && Math.Abs(_toLon - _lon) * px < 0.3 && Math.Abs(_toLat - _lat) * px < 0.3 && Math.Abs(_toScale / _scale - 1) < 0.001) { (_lon, _lat, _scale) = (_toLon, _toLat, _toScale); _flying = false; }
        }
        else if (_drift != default)
        {
            Turn(_drift * dt);
            _drift *= Math.Exp(-dt * 3.0);
            if (_drift.Length * _scale * Fit * Math.PI / 180 < 6) _drift = default;
        }
        InvalidateVisual();
        if (_playing || _flying || _drift != default) Motion.NextFrame(this, Frame); else _running = false;
    }

    /// <summary>One step of the traveller; he rests at every stop so that its words can be read.</summary>
    void Walk(double dt)
    {
        if (_rest > 0)
        {
            _rest -= dt;
            LookAt(Current); _flySpeed = 2.2;
            if (_rest > 0) return;
            if (Current >= StopCount - 1) { Pause(); Whole(); return; }
        }
        var next = (int)Math.Floor(_at + 1e-9) + 1;
        if (!Motion.Enabled()) { _at = next; Say(next); _rest = 3; return; }
        var seconds = Math.Clamp(1.1 + _legs[next].Whole * 0.28, 1.3, 4.5);
        _at = Math.Min(next, _at + dt / seconds);
        if (_at >= next) { _at = next; Say(next); _rest = Math.Clamp(1.2 + _journey!.Stops[next].Text.Length * 0.035, 2.2, 5); return; }
        // the eye goes with the light, as near as the length of this stretch allows
        var here = Head(); var (_, _, reach) = Around(next - 1, next);
        FlyTo(Math.Atan2(here.Y, here.X) * 180 / Math.PI, Math.Asin(Math.Clamp(here.Z, -1, 1)) * 180 / Math.PI, ScaleFor(reach * 1.1), 2.4);
    }

    /// <summary>Where the light is.</summary>
    Vector3D Head()
    {
        var i = (int)Math.Floor(_at + 1e-9); var part = _at - i;
        if (part <= 1e-9 || i + 1 >= _legs.Count) return _legs[Math.Min(i, _legs.Count - 1)].Points[^1];
        var leg = _legs[i + 1];
        var t = part * part * (3 - 2 * part) * leg.Whole;   // sets out and arrives softly
        var k = Math.Max(1, Array.FindIndex(leg.Length, l => l >= t));
        var f = (t - leg.Length[k - 1]) / Math.Max(1e-9, leg.Length[k] - leg.Length[k - 1]);
        return leg.Points[k - 1] + (leg.Points[k] - leg.Points[k - 1]) * f;
    }

    // ---- mouse and finger ---------------------------------------------------------------------------------------------

    Point? _grab; Point _pressedAt; bool _moved; ulong _moveTime;

    void Hands() { Pause(); _flying = false; _drift = default; }

    void Turn(Vector degrees)
    {
        _lon = (_lon + degrees.X + 540) % 360 - 180;
        _lat = Math.Clamp(_lat + degrees.Y, -85, 85);
    }

    Vector ToDegrees(Vector pixels)
    {
        var k = 180 / Math.PI / (_scale * Fit);
        return new Vector(-pixels.X * k / Math.Max(0.25, Math.Cos(_lat * Math.PI / 180)), pixels.Y * k);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _grab = _pressedAt = e.GetPosition(this); _moved = false; _moveTime = e.Timestamp; _drift = default;
        e.Pointer.Capture(this); e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_grab is { } from && _pinch < 0)
        {
            if (!_moved && Math.Abs(p.X - _pressedAt.X) < 6 && Math.Abs(p.Y - _pressedAt.Y) < 6) return;
            if (!_moved) { _moved = true; Hands(); from = p; }
            var by = ToDegrees(p - from); var dt = Math.Max(0.004, (e.Timestamp - _moveTime) / 1000.0);
            Turn(by); _drift = _drift * 0.6 + by / dt * 0.4;
            _grab = p; _moveTime = e.Timestamp;
            InvalidateVisual();
            return;
        }
        var i = e.Pointer.Type == PointerType.Mouse ? Hit(p) : -1;
        if (i == _hover) return;
        _hover = i; Cursor = i >= 0 ? new Cursor(StandardCursorType.Hand) : Cursor.Default; InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_grab is null) return;
        _grab = null; e.Pointer.Capture(null); InvalidateVisual();
        if (!_moved) { if (_pinch < 0 && Hit(e.GetPosition(this), e.Pointer.Type == PointerType.Mouse ? 14 : 26) is >= 0 and var i) { GoTo(i); StopTapped?.Invoke(i); } return; }
        if (e.Timestamp - _moveTime > 80 || !Motion.Enabled()) _drift = default;   // held still before letting go
        else { var fast = 420 / (_scale * Fit) * 57; if (_drift.Length > fast) _drift *= fast / _drift.Length; Run(); }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); _grab = null; InvalidateVisual(); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); if (_hover >= 0) { _hover = -1; InvalidateVisual(); } }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        // the place under the mouse stays under it
        Hands();
        var p = e.GetPosition(this); var before = Eye; var place = PlaceAt(before, p);
        _scale = Clamp(_scale * Math.Pow(1.18, e.Delta.Y));
        if (place is { } a && PlaceAt(Eye, p) is { } b) { var way = a.Lon - b.Lon; Turn(new Vector(way > 180 ? way - 360 : way < -180 ? way + 360 : way, a.Lat - b.Lat)); }
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = 40.0;
        switch (e.Key)
        {
            case Key.Left: Hands(); Turn(ToDegrees(new Vector(step, 0))); break;
            case Key.Right: Hands(); Turn(ToDegrees(new Vector(-step, 0))); break;
            case Key.Up: Hands(); Turn(ToDegrees(new Vector(0, step))); break;
            case Key.Down: Hands(); Turn(ToDegrees(new Vector(0, -step))); break;
            case Key.Add or Key.OemPlus: Zoom(1.4); break;
            case Key.Subtract or Key.OemMinus: Zoom(1 / 1.4); break;
            case Key.Space: if (_playing) Pause(); else Play(); break;
            default: return;
        }
        InvalidateVisual(); e.Handled = true;
    }

    static (double Lon, double Lat)? PlaceAt(GlobeEye eye, Point p)
    {
        var x = (p.X - eye.Center.X) / eye.Radius; var y = (eye.Center.Y - p.Y) / eye.Radius; var r2 = x * x + y * y;
        if (r2 >= 0.98) return null;
        var w = eye.East * x + eye.Up * y + eye.Front * Math.Sqrt(1 - r2);
        return (Math.Atan2(w.Y, w.X) * 180 / Math.PI, Math.Asin(Math.Clamp(w.Z, -1, 1)) * 180 / Math.PI);
    }

    /// <summary>The stop at a point of the picture: of several visits to one place the one nearest to where the traveller is.</summary>
    int Hit(Point p, double reach = 14)
    {
        if (_journey is null) return -1;
        var view = new View(Eye); var best = -1; var near = reach;
        for (var i = 0; i < StopCount; i++)
        {
            if (view.Of(_legs[i].Points[^1]) is not { } at) continue;
            var d = Math.Sqrt(Math.Pow(at.X - p.X, 2) + Math.Pow(at.Y - p.Y, 2));
            if (d < near - 0.01 || (best >= 0 && d < near + 0.01 && Math.Abs(i - _at) < Math.Abs(best - _at))) { near = d; best = i; }
        }
        return best;
    }

    // ---- the picture --------------------------------------------------------------------------------------------------

    GlobeEye Eye => new(_lon, _lat, _scale * Fit, new Point(_covered.Left + Room.Width / 2, Room.Height / 2));

    /// <summary>From the ball to the picture (null: on the far side).</summary>
    readonly struct View(GlobeEye eye)
    {
        readonly Vector3D _e = eye.East, _u = eye.Up, _f = eye.Front;
        readonly double _r = eye.Radius; readonly Point _c = eye.Center;
        static double Dot(Vector3D a, Vector3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public Point? Of(Vector3D p) => Dot(p, _f) < 0.02 ? null : new Point(_c.X + _r * Dot(p, _e), _c.Y - _r * Dot(p, _u));
        public double Depth(Vector3D p) => Dot(p, _f);
    }

    static readonly ImmutableSolidColorBrush Gold = new(Color.Parse("#FFD27A")), GoldGlow = new(Color.Parse("#FFB84A"), 0.28), GoldAhead = new(Color.Parse("#FFE3AE"), 0.75), Shadow = new(Color.Parse("#1A1206"), 0.55);
    static readonly ImmutableDashStyle Waves = new([2.2, 1.6], 0), Dots = new([0.1, 2.6], 0);

    public override void Render(DrawingContext context)
    {
        var all = new Rect(Bounds.Size);
        context.FillRectangle(Brushes.Transparent, all);
        if (_map is not { } map || all.Width < 10) return;
        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        var eye = Eye; var view = new View(eye);
        if (dark) Stars(context, all, eye);
        context.Custom(new GlobeGround(all, map, eye, dark, _running || _pinch >= 0 || (_grab is not null && _moved)));
        Coasts(context, all, map, view, eye, dark);
        if (_journey is not null) Way(context, all, view, dark);
    }

    /// <summary>A few stars far behind; they move a little when the ball turns.</summary>
    static void Stars(DrawingContext context, Rect all, GlobeEye eye)
    {
        for (var i = 0; i < 130; i++)
        {
            var x = (ScenePainter.Hash(i, 811) + 1 - eye.Lon / 360 * 0.25 % 1) % 1 * all.Width; var y = (ScenePainter.Hash(i, 812) + 1 + eye.Lat / 360 * 0.25) % 1 * all.Height;
            var d = Math.Sqrt(Math.Pow(x - eye.Center.X, 2) + Math.Pow(y - eye.Center.Y, 2)); if (d < eye.Radius * 1.04) continue;
            var big = ScenePainter.Hash(i, 813); var r = 0.45 + big * big * 1.0;
            context.DrawEllipse(new ImmutableSolidColorBrush(Color.Parse(i % 5 == 0 ? "#FFE8C8" : "#DCE8FF"), 0.25 + 0.55 * ScenePainter.Hash(i, 814)), null, new Point(x, y), r, r);
        }
    }

    static void Coasts(DrawingContext context, Rect all, GlobeMap map, View view, GlobeEye eye, bool dark)
    {
        var near = eye.Radius * Math.PI / 180 > 16;   // pixels in a degree: from here the finer coasts of the region
        var seen = all.Inflate(20);
        StreamGeometry Lines(Func<byte, bool> kind)
        {
            var g = new StreamGeometry(); using var c = g.Open();
            foreach (var line in map.Lines)
            {
                if (!kind(line.Kind) || view.Depth(line.Middle) < -line.Reach) continue;
                if (view.Of(line.Middle) is { } m && !seen.Inflate(line.Reach * eye.Radius).Contains(m)) continue;
                var open = false;
                foreach (var p in line.Points)
                    if (view.Of(p) is { } at) { if (open) c.LineTo(at); else { c.BeginFigure(at, false); open = true; } }
                    else if (open) { c.EndFigure(false); open = false; }
                if (open) c.EndFigure(false);
            }
            return g;
        }
        var coast = new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse(dark ? "#CFE3F2" : "#3E5A6B"), dark ? 0.34 : 0.42), near ? 0.9 : 0.7);
        context.DrawGeometry(null, coast, Lines(k => k == 0 || k == (near ? 2 : 1)));
        if (near) context.DrawGeometry(null, new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse(dark ? "#5FA3D0" : "#4C8DB8"), 0.75), 1.1), Lines(k => k == 3));
    }

    void Way(DrawingContext context, Rect all, View view, bool dark)
    {
        var stops = _journey!.Stops;
        StreamGeometry? Trace(Leg leg, double from, double to)
        {
            var g = new StreamGeometry(); var any = false;
            using var c = g.Open(); var open = false;
            for (var i = 0; i < leg.Points.Length; i++)
            {
                if (leg.Length[i] < from - 1e-9 || leg.Length[i] > to + 1e-9) continue;
                if (view.Of(leg.Points[i]) is { } at) { if (open) { c.LineTo(at); any = true; } else { c.BeginFigure(at, false); open = true; } }
                else if (open) { c.EndFigure(false); open = false; }
            }
            if (open) c.EndFigure(false);
            return any ? g : null;
        }
        var done = (int)Math.Floor(_at + 1e-9); var part = _at - done; var walked = part * part * (3 - 2 * part);
        // what lies ahead, as dots
        for (var i = 1; i < _legs.Count; i++)
            if (i > done && Trace(_legs[i], i == done + 1 ? walked * _legs[i].Whole : 0, double.MaxValue) is { } ahead)
            {
                context.DrawGeometry(null, new ImmutablePen(Shadow, 3.6, Dots, PenLineCap.Round), ahead);
                context.DrawGeometry(null, new ImmutablePen(GoldAhead, 2.1, new ImmutableDashStyle([0.1, 2.6 * 3.6 / 2.1], 0), PenLineCap.Round), ahead);
            }
        // what is walked, as light
        for (var pass = 0; pass < 3; pass++)
            for (var i = 1; i < _legs.Count && i <= done + (part > 0 ? 1 : 0); i++)
                if (Trace(_legs[i], 0, i <= done ? double.MaxValue : walked * _legs[i].Whole) is { } g)
                    context.DrawGeometry(null, pass switch
                    {
                        0 => new ImmutablePen(GoldGlow, 10, null, PenLineCap.Round, PenLineJoin.Round),
                        1 => new ImmutablePen(Shadow, 4.4, null, PenLineCap.Round, PenLineJoin.Round),
                        _ => new ImmutablePen(Gold, 2.6, _legs[i].Sea ? Waves : null, PenLineCap.Round, PenLineJoin.Round),
                    }, g);

        // the stops: one dot for a place, with the numbers of all visits; the names where they find room, the one at hand first
        var font = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
        var here = Current;
        var places = stops.Select((s, i) => (Stop: s, Index: i)).GroupBy(x => x.Stop.PlaceId)
            .Select(g => (g.First().Stop, Visits: g.Select(x => x.Index).ToList(), At: view.Of(_legs[g.First().Index].Points[^1]))).Where(p => p.At is not null).ToList();
        var taken = places.Select(p => new Rect(p.At!.Value.X - 6, p.At.Value.Y - 6, 12, 12)).ToList();
        taken.Add(new Rect(all.Width - 58, 0, 58, 224));   // the buttons of the view stand there
        foreach (var (stop, visits, at) in places.OrderByDescending(p => p.Visits.Contains(here)).ThenByDescending(p => _hover >= 0 && p.Visits.Contains(_hover)).ThenBy(p => p.Visits[0]))
        {
            var p = at!.Value; var now = visits.Contains(here); var reached = visits[0] <= _at + 1e-6; var r = now ? 6.5 : 5;
            if (now) context.DrawEllipse(GoldGlow, null, p, 15, 15);
            var sure = stop.Certainty == PlaceCertainty.Sure;
            context.DrawEllipse(reached ? Gold : new ImmutableSolidColorBrush(Color.Parse("#3B2F1A"), 0.9), new ImmutablePen(sure ? Brushes.White.ToImmutable() : new ImmutableSolidColorBrush(Colors.White, 0.95), 1.6, sure ? null : new ImmutableDashStyle([1.4, 1.2], 0)), p, r, r);
            if (!all.Contains(p)) continue;
            var text = string.Join("·", visits.Select(v => v + 1)) + "  " + stop.Name + (sure ? "" : " ≈");
            var name = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, now ? 14 : 12, Brushes.White);
            var w = name.Width + 12; var h = name.Height + 4;
            Rect[] tries = [new(p.X + 10, p.Y - h / 2, w, h), new(p.X - 10 - w, p.Y - h / 2, w, h), new(p.X - w / 2, p.Y - 10 - h, w, h), new(p.X - w / 2, p.Y + 10, w, h),
                new(p.X + 8, p.Y - h - 5, w, h), new(p.X + 8, p.Y + 5, w, h), new(p.X - 8 - w, p.Y - h - 5, w, h), new(p.X - 8 - w, p.Y + 5, w, h)];
            var own = new Rect(p.X - 6, p.Y - 6, 12, 12);
            var box = tries.FirstOrDefault(t => t.X >= 4 && t.Right <= all.Width - 4 && t.Y >= 4 && t.Bottom <= Room.Height - 4 && !taken.Any(o => o != own && o.Intersects(t)));
            if (box == default) { if (!now) continue; box = tries[0].Right > all.Width - 4 ? tries[1] : tries[0]; }
            taken.Add(box);
            context.DrawRectangle(new ImmutableSolidColorBrush(Color.Parse("#0E141C"), now ? 0.82 : reached ? 0.62 : 0.45), null, new RoundedRect(box, h / 2));
            context.DrawText(name, new Point(box.X + 6, box.Y + 2));
        }

        // the traveller
        if (part > 0 && view.Of(Head()) is { } light)
        {
            context.DrawEllipse(new ImmutableSolidColorBrush(Color.Parse("#FFC870"), 0.20), null, light, 18, 18);
            context.DrawEllipse(new ImmutableSolidColorBrush(Color.Parse("#FFD890"), 0.45), null, light, 10, 10);
            context.DrawEllipse(Brushes.White.ToImmutable(), null, light, 4.8, 4.8);
        }
    }
}
