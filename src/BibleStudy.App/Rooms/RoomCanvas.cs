using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using BibleStudy.Core.Rooms;
using SkiaSharp;

namespace BibleStudy.App;

/// <summary>
/// A place one walks through: dragging looks around, a tap on the floor or the keys walk there, a tap on a thing or its number leads to its station.
/// On a touch screen a small stick walks. From above the whole place lies there like a model without roofs. It draws only while something moves.
/// </summary>
public sealed class RoomCanvas : Control
{
    /// <summary>A station has been reached or is being walked to.</summary>
    public event Action<int>? Arrived;
    public event Action? PlayingChanged;
    /// <summary>The view changed between the eye of the walker and from above.</summary>
    public event Action? AboveChanged;
    /// <summary>Somebody looks around or walks for the first time.</summary>
    public event Action? Touched;

    readonly RoomBrush _brush = new();
    Room? _room; string[] _names = [];
    Vector3 _feet; float _eyeY, _yaw, _pitch;
    int _station; bool _playing; double _rest;
    float _time, _litFor;
    bool _above; float _high;                 // 0 = the eye of the walker, 1 = from above
    float _opened;                            // 1 = the lid of what one looks into is gone
    float _aboveYaw, _abovePitch, _aboveFar;  // the view from above turns around the middle of the place
    Vector3 _aboveAt;

    // the way being walked by itself
    List<Vector3> _way = []; float[] _length = []; float _gone, _whole; double _seconds, _since; (float Yaw, float Pitch)? _look;
    float _dip;                               // a short blink where no way leads (1 = dark)
    Action? _atDark;

    readonly HashSet<Key> _keys = [];
    Vector2 _stick, _drift; float _push;
    bool _running; TimeSpan? _last; readonly DispatcherTimer _flames = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(80) };

    public RoomCanvas()
    {
        ClipToBounds = true; Focusable = true;
        _flames.Tick += (_, _) =>
        {
            if (_running) return;
            if (!Alive) { _flames.Stop(); return; }
            _time += 0.08f * (float)(1 / Motion.SlowMo); InvalidateVisual();
        };
        _next.Tick += (_, _) => { _next.Stop(); if (!_playing || _running) return; _rest = double.MaxValue; Run(); };
        DetachedFromVisualTree += (_, _) => Rest();
        LostFocus += (_, _) => _keys.Clear();
    }

    readonly DispatcherTimer _next = new();   // wakes a tour that stands still
    bool Lively => _brush.Fast && !AppPlatform.IsMobile;

    /// <summary>Flames move by themselves only where that costs nothing worth mentioning: not on a phone, and not without a graphics card.</summary>
    bool Alive => _room is { Puffs.Count: > 0 } && Lively && Motion.Enabled() && IsEffectivelyVisible && (object?)TopLevel.GetTopLevel(this) is Window { IsActive: true };   // object: on a phone Window is a class of our own, no TopLevel

    public Room? Shown => _room;
    public int Station => _station;
    public int StationCount => _room?.Spots.Count ?? 0;
    public bool Playing => _playing;
    public bool FromAbove => _above;
    /// <summary>How much of the left side lies under the card: the middle of the picture moves over.</summary>
    public double Covered { get => _covered; set { if (_covered == value) return; _covered = value; InvalidateVisual(); } }
    double _covered;
    /// <summary>Drawn without the graphics card.</summary>
    internal bool NoCard { get => _brush.NoCard; set => _brush.NoCard = value; }
    internal Vector3 Feet => _feet;
    internal bool Moving => _running;

    /// <summary>Shows a place from its first station; the view comes down from above.</summary>
    public void Show(Room? room, IEnumerable<string> names)
    {
        Rest(); _room = room; _names = [.. names]; _station = 0; _way = []; _drift = default; _push = 0; _stick = default; _dip = 0; _above = false; _high = 0; _litFor = 0; _opened = 0;
        if (room is not null)
        {
            var s = room.Spots[0]; Stand(s);
            _aboveYaw = room.Above.Yaw; _abovePitch = room.Above.Pitch;
            var way = new RoomEye(default, _aboveYaw, _abovePitch, 1, default).Front; var far = room.Above.At.Y / Math.Max(0.1f, -way.Y);
            _aboveAt = room.Above.At + way * far; _aboveFar = far;
            if (Motion.Enabled() && Motion.Strength > 0.9) { _high = 1; Run(); }
            AboveChanged?.Invoke();
        }
        InvalidateVisual();
    }

    void Stand(Spot s) { _feet = s.At; _eyeY = s.At.Y; (_yaw, _pitch) = (s.Yaw, s.Pitch); }

    /// <summary>Nothing moves any more.</summary>
    public void Rest() { _flames.Stop(); _keys.Clear(); _stick = default; _stickBy = null; Pause(); }

    // ---- going ----------------------------------------------------------------------------------------------------------

    public void GoTo(int station) { Pause(); Lead(station); }

    void Lead(int station)
    {
        if (_room is not { } room) return;
        station = Math.Clamp(station, 0, room.Spots.Count - 1); var spot = room.Spots[station];
        _station = station; _litFor = 2.6f; Arrived?.Invoke(station);
        if (_above) { _above = false; AboveChanged?.Invoke(); }
        // from high up one comes down right there; else on foot, and only where no way leads with a blink
        if (!Motion.Enabled()) { _high = 0; _way = []; Stand(spot); }
        else if (_high > 0.6f) { _way = []; Stand(spot); }
        else if (room.WayTo(_feet, station) is { Count: > 1 } way) Go(way, (spot.Yaw, spot.Pitch));
        else { _way = []; _dip = 0.001f; _atDark = () => Stand(spot); }
        Run();
    }

    void Go(List<Vector3> way, (float, float)? look)
    {
        _way = way; _look = look; _length = new float[way.Count]; _gone = 0; _since = 0; _drift = default; _push = 0;
        for (var i = 1; i < way.Count; i++) _length[i] = _length[i - 1] + (way[i] - way[i - 1]).Length();
        _whole = _length[^1]; _seconds = Math.Clamp(_whole / _room!.Pace, 0.7, 7);
    }

    public void Play()
    {
        if (_room is null || _playing) return;
        _playing = true; PlayingChanged?.Invoke();
        Lead(_station >= StationCount - 1 ? 0 : _station); _rest = 0; Run();
    }

    public void Pause() { _next.Stop(); if (!_playing) return; _playing = false; PlayingChanged?.Invoke(); }

    /// <summary>How long one stays at a station (seconds); set by the page that knows its text.</summary>
    public Func<int, double> StayAt { get; set; } = _ => 6;

    public void SeeFromAbove(bool above)
    {
        if (_room is null || _above == above) return;
        Pause(); _above = above; _way = []; _drift = default; AboveChanged?.Invoke();
        if (!Motion.Enabled()) _high = above ? 1 : 0;
        Run();
    }

    // ---- the frames -----------------------------------------------------------------------------------------------------

    void Run()
    {
        InvalidateVisual(); if (_running) return;
        _flames.Stop(); _running = true; _last = null; Motion.NextFrame(this, Frame);
    }

    void Frame(TimeSpan now)
    {
        if (TopLevel.GetTopLevel(this) is null || !IsEffectivelyVisible) { _running = false; Rest(); return; }
        var dt = (float)(Math.Clamp((now - (_last ?? now)).TotalSeconds, 0, 0.25) / Motion.SlowMo); _last = now;
        var more = Step(dt);
        InvalidateVisual();
        if (more) Motion.NextFrame(this, Frame); else { _running = false; if (Alive) _flames.Start(); }
    }

    static float Turn(float from, float to) => MathF.IEEERemainder(to - from, 360);

    /// <summary>One moment further; false when nothing moves any more.</summary>
    internal bool Step(float dt)
    {
        if (_room is not { } room) return false;
        _time += dt; var more = false;
        if (_litFor > 0) { _litFor -= dt; more = true; }

        var goal = _above ? 1f : 0f;
        if (_high != goal) { more = true; _high = MathF.Abs(goal - _high) < 0.002f ? goal : _high + (goal - _high) * (1 - MathF.Exp(-dt * 2.6f)); }

        var open = room.Opens >= 0 && _station == room.Opens && !_above && _dip == 0 && Vector3.Distance(_feet, room.Spots[room.Opens].At) < 0.7f ? 1f : 0f;
        if (_opened != open) { more = true; _opened = !Motion.Enabled() ? open : _opened + Math.Clamp(open - _opened, -dt * 1.6f, dt * 1.6f); }

        if (_dip > 0)
        {
            more = true; _dip += dt * 3.2f;
            if (_dip >= 1 && _atDark is { } then) { then(); _atDark = null; }
            if (_dip >= 2) _dip = 0;
        }

        // the head runs on a little after letting go
        if (_drift != default)
        {
            more = true; LookBy(_drift * dt); _drift *= MathF.Exp(-dt * 6); if (_drift.Length() < 1.5f) _drift = default;
        }

        var hands = Hands();
        if (hands.Turn != 0) { more = true; LookBy(new(hands.Turn * 95 * dt, 0)); }
        if (_high < 0.5f && (hands.Go != default || MathF.Abs(_push) > 0.05f))
        {
            more = true; _way = [];
            var (s, c) = MathF.SinCos(_yaw * MathF.PI / 180); var v = hands.Go * room.Pace * (_keys.Contains(Key.LeftShift) || _keys.Contains(Key.RightShift) ? 2 : 1); v.Y += _push;
            _push *= MathF.Exp(-dt * 7);
            _feet = room.Walk(_feet, new Vector2(c * v.X + s * v.Y, s * v.X - c * v.Y) * dt);
            Meet(room);
        }

        if (_way.Count > 1)
        {
            more = true; _since += dt; var t = (float)Math.Min(1, _since / _seconds);
            // sets out and arrives softly, evenly in between
            const float r = 0.22f; var k = 1 / (1 - r); var e = t < r ? k * t * t / (2 * r) : t > 1 - r ? 1 - k * (1 - t) * (1 - t) / (2 * r) : k * (t - r / 2);
            var to = e * _whole;
            // in short paces, so that no step of a stair is left out when the frames come slowly
            var p = On(_gone); for (var paces = Math.Max(1, (int)MathF.Ceiling((to - _gone) / 0.15f)); paces > 0; paces--) { _gone += (to - _gone) / paces; p = On(_gone); _feet = new(p.X, room.FloorAt(p.X, p.Z, _feet.Y), p.Z); }
            if (_look is { } look)
            {
                float yaw = look.Yaw, pitch = look.Pitch; var left = _whole - _gone;
                if (_whole > 3 && left > MathF.Max(2.2f, _whole * 0.28f)) { var ahead = On(MathF.Min(_whole, _gone + 3)) - p; if (ahead.X * ahead.X + ahead.Z * ahead.Z > 0.2f) { yaw = MathF.Atan2(ahead.X, -ahead.Z) * 180 / MathF.PI; pitch = 0; } }
                var f = 1 - MathF.Exp(-dt * 3.2f); _yaw += Turn(_yaw, yaw) * f; _pitch += (pitch - _pitch) * f;
                if (t >= 1 && MathF.Abs(Turn(_yaw, yaw)) < 0.15f && MathF.Abs(pitch - _pitch) < 0.15f) { _way = []; _feet = p with { Y = _feet.Y }; }
            }
            else if (t >= 1) _way = [];
        }

        if (MathF.Abs(_feet.Y - _eyeY) > 0.002f) { more = true; _eyeY += (_feet.Y - _eyeY) * (1 - MathF.Exp(-dt * 9)); } else _eyeY = _feet.Y;

        if (_playing)
        {
            if (_way.Count > 0 || _dip > 0 || _high >= 0.05f) more = true;
            else
            {
                _rest += dt; var stay = StayAt(_station);
                if (_rest > stay) { more = true; _rest = 0; if (_station >= StationCount - 1) Pause(); else Lead(_station + 1); }
                // while the words are read nothing is painted again and again on a device that has to work for it
                else if (Lively) more = true;
                else if (!more) { _next.Interval = TimeSpan.FromSeconds(Math.Max(0.1, stay - _rest) * Motion.SlowMo); _next.Start(); }
            }
        }
        return more;
    }

    Vector3 On(float at)
    {
        var i = 1; while (i < _way.Count - 1 && _length[i] < at) i++;
        return Vector3.Lerp(_way[i - 1], _way[i], Math.Clamp((at - _length[i - 1]) / MathF.Max(0.001f, _length[i] - _length[i - 1]), 0, 1));
    }

    /// <summary>Who walks up to a station on their own sees its words too.</summary>
    void Meet(Room room)
    {
        // the nearest: where two stand close together it must not change back and forth
        int best = -1; var near = 1.3f;
        for (var i = 0; i < room.Spots.Count; i++) if ((room.Spots[i].At - _feet).Length() is var far && far < near) { near = far; best = i; }
        if (best >= 0 && best != _station) { _station = best; _litFor = 1.6f; Arrived?.Invoke(best); }
    }

    (Vector2 Go, float Turn) Hands()
    {
        float On(params Key[] keys) => keys.Any(_keys.Contains) ? 1 : 0;
        var go = new Vector2(On(Key.D) - On(Key.A), On(Key.W, Key.Up) - On(Key.S, Key.Down)) + _stick;
        return (go.Length() > 1 ? Vector2.Normalize(go) : go, On(Key.Right) - On(Key.Left));
    }

    void LookBy(Vector2 degrees)
    {
        if (_above) { _aboveYaw += degrees.X; _abovePitch = Math.Clamp(_abovePitch + degrees.Y, -88, -12); }
        else { _yaw += degrees.X; _pitch = Math.Clamp(_pitch + degrees.Y, -75, 75); }
    }

    // ---- mouse, finger, keys --------------------------------------------------------------------------------------------

    readonly Dictionary<IPointer, Point> _fingers = []; IPointer? _stickBy; Point _pressed; bool _moved; ulong _when; int _hover = -1; bool _touch = AppPlatform.IsMobile;

    /// <summary>How near things look. In a wide window never wider than 90 degrees, else the edges are drawn apart and nothing has its true size to the eye.</summary>
    float Focus => Math.Max(0.8f * (float)Math.Min(Bounds.Height, Bounds.Width * 1.3), 0.5f * (float)Bounds.Width);
    const double StickReach = 40;
    Point StickAt => new(StickReach + 26, Bounds.Height - StickReach - 24);

    void Own() { Pause(); _way = []; _drift = default; Touched?.Invoke(); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_room is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus(NavigationMethod.Pointer); var p = e.GetPosition(this); _touch = e.Pointer.Type != PointerType.Mouse || AppPlatform.IsMobile;
        e.Pointer.Capture(this); e.Handled = true;
        if (_touch && !_above && _stickBy is null && Distance(p, StickAt) < StickReach + 18) { Own(); _stickBy = e.Pointer; PushStick(p); return; }
        if (_fingers.Count == 0) { _pressed = p; _moved = false; _when = e.Timestamp; _drift = default; } else _moved = true;
        _fingers[e.Pointer] = p;
    }

    static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    void PushStick(Point p) { var v = new Vector2((float)(p.X - StickAt.X), (float)(StickAt.Y - p.Y)) / (float)StickReach; _stick = v.Length() > 1 ? Vector2.Normalize(v) : v.Length() < 0.12f ? default : v; Run(); }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (e.Pointer == _stickBy) { PushStick(p); return; }
        if (_fingers.TryGetValue(e.Pointer, out var from))
        {
            if (!_moved && Distance(p, _pressed) < (_touch ? 10 : 5)) return;
            if (!_moved) { _moved = true; Own(); from = p; }
            if (_fingers.Count == 2 && _above)
            {
                var other = _fingers.First(f => f.Key != e.Pointer).Value; var before = Distance(from, other); if (before > 8) Near((float)(Distance(p, other) / before));
            }
            else
            {
                // the picture stays under the finger
                var k = 57.3f / Focus * (_above ? 0.8f : 1); var by = new Vector2((float)(from.X - p.X), (float)(p.Y - from.Y)) * k; if (_above) by.Y = -by.Y;
                LookBy(by); var dt = Math.Max(0.004f, (e.Timestamp - _when) / 1000f); _drift = _drift * 0.5f + by / dt * 0.5f; _when = e.Timestamp;
            }
            _fingers[e.Pointer] = p; Run(); return;
        }
        if (e.Pointer.Type != PointerType.Mouse) return;
        var i = PinAt(p, 16); if (i == _hover) return;
        _hover = i; Cursor = i >= 0 ? new Cursor(StandardCursorType.Hand) : Cursor.Default; InvalidateVisual();
    }

    void Near(float factor) { _aboveFar = Math.Clamp(_aboveFar / Math.Clamp(factor, 0.5f, 2), 12, _room!.Above.At.Length() * 2.2f); Run(); }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e); Let(e.Pointer);
        if (!_was) return;
        if (!_moved) { _drift = default; Tap(e.GetPosition(this)); }
        else { if (e.Timestamp - _when > 80 || !Motion.Enabled()) _drift = default; if (_drift.Length() > 220) _drift *= 220 / _drift.Length(); Run(); }
    }

    bool _was;
    void Let(IPointer pointer)
    {
        if (pointer == _stickBy) { _stickBy = null; _stick = default; _was = false; Run(); pointer.Capture(null); return; }
        _was = _fingers.Remove(pointer) && _fingers.Count == 0; pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); if (e.Pointer == _stickBy) { _stickBy = null; _stick = default; Run(); } _fingers.Remove(e.Pointer); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); if (_hover >= 0) { _hover = -1; InvalidateVisual(); } }

    /// <summary>A tap: on a number or a thing one is led to it, on the floor one walks there.</summary>
    internal void Tap(Point p)
    {
        if (_room is not { } room) return;
        Touched?.Invoke();
        if (PinAt(p, _touch ? 26 : 16) is >= 0 and var pin) { GoTo(pin); return; }
        var eye = Eye; var end = eye.At + eye.Ray((float)p.X, (float)p.Y) * 400;
        if (room.Tree.Hit(eye.At, end, out var t, NoRoof, _opened > 0.5f) is not { } face) return;
        var at = Vector3.Lerp(eye.At, end, t);
        if (face.Normal.Y > 0.85f && at.Y < (_above ? 100 : _feet.Y + 1.2f))
        {
            Pause(); var to = room.Free(at with { Y = room.FloorAt(at.X, at.Z, at.Y) });
            if (_above) { _feet = to; _eyeY = to.Y; _yaw = _aboveYaw; _pitch = 0; _above = false; if (!Motion.Enabled()) _high = 0; AboveChanged?.Invoke(); Meet(room); Run(); return; }
            // as far as the way is free
            var end2 = to; if (!room.Clear(_feet, to)) { var by = new Vector2(to.X - _feet.X, to.Z - _feet.Z); end2 = room.Walk(_feet, by); }
            if ((end2 - _feet).Length() < 0.2f) return;
            if (!Motion.Enabled()) { _feet = end2; Meet(room); Run(); return; }
            Go([_feet, end2], null); Run(); return;
        }
        // who stands before the ark and taps on it wants to see what is in it
        if (face.Thing >= 0) GoTo(face.Thing == _station && face.Thing == room.Opens - 1 ? room.Opens : face.Thing);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e); if (_room is null) return;
        Own(); if (_above) Near(MathF.Pow(1.15f, (float)e.Delta.Y)); else _push = Math.Clamp(_push + (float)e.Delta.Y * _room.Pace * 1.6f, -14, 14);
        Run(); e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); if (_room is null || (e.KeyModifiers & ~KeyModifiers.Shift) != 0) return;
        switch (e.Key)
        {
            case Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right: if (_keys.Add(e.Key)) { Own(); Run(); } break;
            case Key.LeftShift or Key.RightShift: _keys.Add(e.Key); return;
            case Key.PageDown: GoTo(_station + 1); break;
            case Key.PageUp: GoTo(_station - 1); break;
            case Key.Space: if (_playing) Pause(); else Play(); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e) { base.OnKeyUp(e); _keys.Remove(e.Key); }

    // ---- the picture ----------------------------------------------------------------------------------------------------

    bool NoRoof => _high > 0.22f;

    RoomEye Eye
    {
        get
        {
            var middle = new SKPoint((float)(Bounds.Width + _covered) / 2, (float)Bounds.Height / 2); var focus = Focus;
            var here = new RoomEye(new(_feet.X, _eyeY + Room.Eye, _feet.Z), _yaw, _pitch, focus, middle);
            if (_high <= 0) return here;
            var over = new RoomEye(default, _aboveYaw, _abovePitch, focus, middle); var far = _aboveFar * Math.Max(1, focus / (float)Bounds.Width / 0.5f);
            over = over with { At = _aboveAt - over.Front * far }; if (_high >= 1) return over;
            var t = _high * _high * (3 - 2 * _high);
            return here with { At = Vector3.Lerp(here.At, over.At, t), Yaw = here.Yaw + Turn(here.Yaw, over.Yaw) * t, Pitch = here.Pitch + (over.Pitch - here.Pitch) * t };
        }
    }

    /// <summary>The numbers of the stations that can be seen from here (nothing stands before them).</summary>
    List<(int Station, Point At, float Far)> Pins(RoomEye eye)
    {
        var pins = new List<(int, Point, float)>(); if (_room is not { } room) return pins;
        for (var i = 0; i < room.Spots.Count; i++)
        {
            var pin = room.Spots[i].Pin; if (eye.See(pin) is not { } s || s.Point.X < 8 || s.Point.Y < 8 || s.Point.X > Bounds.Width - 8 || s.Point.Y > Bounds.Height - 8) continue;
            if (!NoRoof && room.Tree.Hit(eye.At, Vector3.Lerp(eye.At, pin, 0.985f), out _, false, _opened > 0.5f) is not null) continue;
            pins.Add((i, new Point(s.Point.X, s.Point.Y), s.Far));
        }
        return pins;
    }

    int PinAt(Point p, double reach)
    {
        var best = -1; foreach (var (i, at, _) in Pins(Eye)) if (Distance(at, p) is var d && d < reach) { reach = d; best = i; }
        return best;
    }

    static readonly ImmutableSolidColorBrush Gold = new(Color.Parse("#FFD27A")), Dark = new(Color.Parse("#1B1510"), 0.72), Ink = new(Color.Parse("#2A1E0C")), Pale = new(Color.Parse("#FFF6E4")), Night = new(Color.Parse("#0E141C"), 0.74);
    static readonly ImmutablePen Rim = new(new ImmutableSolidColorBrush(Color.Parse("#FFF3D8"), 0.92), 1.4);

    public override void Render(DrawingContext context)
    {
        var all = new Rect(Bounds.Size); context.FillRectangle(Brushes.Transparent, all);
        if (_room is not { } room || all.Width < 10 || all.Height < 10) return;
        var eye = Eye; var moving = _running;
        context.Custom(new RoomGround(all, _brush, new RoomShot(room, eye, _time, _litFor > 0 ? _station : -1, NoRoof, _opened, moving)));

        var font = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
        FormattedText Words(string text, double size, IBrush brush) => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, size, brush);
        var pins = Pins(eye); var taken = pins.Select(p => new Rect(p.At.X - 12, p.At.Y - 12, 24, 24)).ToList();
        foreach (var (i, at, far) in pins.OrderByDescending(p => p.Far))
        {
            var now = i == _station; var r = now ? 13 : 11;
            context.DrawEllipse(now ? Gold : Dark, Rim, at, r, r);
            var n = Words($"{i + 1}", 11.5, now ? Ink : Pale); context.DrawText(n, new Point(at.X - n.Width / 2, at.Y - n.Height / 2));
        }
        // names: the one under the mouse; from above as many as find room
        foreach (var (i, at, _) in pins.OrderByDescending(p => p.Station == _hover).ThenByDescending(p => p.Station == _station).ThenBy(p => p.Far))
        {
            if (i >= _names.Length || (i != _hover && _high < 0.9f)) continue;
            var name = Words(_names[i], 12, Brushes.White); double w = name.Width + 14, h = name.Height + 5;
            Rect[] tries = [new(at.X + 16, at.Y - h / 2, w, h), new(at.X - 16 - w, at.Y - h / 2, w, h), new(at.X - w / 2, at.Y - 16 - h, w, h), new(at.X - w / 2, at.Y + 16, w, h)];
            var box = tries.FirstOrDefault(t => all.Deflate(4).Contains(t) && !taken.Any(o => o.Intersects(t))); if (box == default) { if (i != _hover) continue; box = tries[2]; }
            taken.Add(box); context.DrawRectangle(Night, null, new RoundedRect(box, h / 2)); context.DrawText(name, new Point(box.X + 7, box.Y + 2.5));
        }

        if (_touch && _high < 0.5f)
        {
            var c = StickAt; context.DrawEllipse(new ImmutableSolidColorBrush(Colors.Black, 0.22), new ImmutablePen(new ImmutableSolidColorBrush(Colors.White, 0.55), 1.4), c, StickReach, StickReach);
            var k = new Point(c.X + _stick.X * StickReach * 0.75, c.Y - _stick.Y * StickReach * 0.75); context.DrawEllipse(new ImmutableSolidColorBrush(Colors.White, _stick == default ? 0.62 : 0.88), null, k, 17, 17);
        }
        if (_dip > 0) context.FillRectangle(new ImmutableSolidColorBrush(Colors.Black, Math.Clamp(1 - Math.Abs(1 - _dip), 0, 1)), all);
    }
}
