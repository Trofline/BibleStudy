using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>The colors of the timeline: one for every epoch, one for every kind of stretch.</summary>
static class TimelineLook
{
    public static Color Epoch(string id) => Color.Parse(id switch
    {
        "origins" => "#3E9C9E", "fathers" => "#D29A35", "moses" => "#CB6A4D", "judges" => "#83924A", "kingdom" => "#A768AE", "divided" => "#7672CF",
        "exile" => "#718496", "between" => "#7C8088", "birth" => "#4C9BD3", "jesus" => "#DBA42F", _ => "#4FA56A",
    });

    public static Color Kind(TimelineKind kind) => Color.Parse(kind switch
    {
        TimelineKind.Life => "#4B9CB0", TimelineKind.Judge => "#83924A", TimelineKind.United => "#A768AE", TimelineKind.Judah => "#7672CF", TimelineKind.Israel => "#D07B45",
        TimelineKind.Prophet => "#4FA56A", _ => "#8A8F98",
    });

    public static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static Color Res(Control c, string key) => c.TryFindResource(key, c.ActualThemeVariant, out var v) && v is ISolidColorBrush b ? b.Color : Colors.Gray;

    /// <summary>Text that can be read on a color.</summary>
    public static Color On(Color ground) => 0.299 * ground.R + 0.587 * ground.G + 0.114 * ground.B > 140 ? Color.Parse("#1D1608") : Color.Parse("#FBF6EA");

    public static FormattedText Words(string text, double size, Color color, FontWeight weight = FontWeight.Medium, bool serif = false) => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(serif ? (FontFamily)Application.Current!.FindResource("UiSerif")! : FontFamily.Default, FontStyle.Normal, weight), size, new ImmutableSolidColorBrush(color));
}

/// <summary>
/// The timeline itself: a colored line of time, the events as labels above it, lives, judges, kings and prophets as bars below. It is pulled and zoomed
/// like a map; the closer one comes, the more events get their label. Labels never lie on each other: each takes the first free row over the line.
/// </summary>
public sealed class TimelineCanvas : Control
{
    /// <summary>Something was tapped (null: the empty ground).</summary>
    public event Action<TimelineItem?>? Tapped;
    /// <summary>The visible piece has changed.</summary>
    public event Action? ViewChanged;
    /// <summary>Someone took hold of the line (a playing journey stops).</summary>
    public event Action? Touched;

    sealed class Mark(TimelineItem item, double x)
    {
        public readonly TimelineItem Item = item;
        public readonly double X = x;
        public int Row = -1;              // the row of its label, -1 = only a dot
        public double Up, Seen;           // where the label is now (eased) and how visible
        public bool Left;                 // the label hangs to the left (at the end of the line)
        public double Width;
    }

    const double RowStep = 30, LabelHeight = 25, AxisBand = 30, BarStep = 28, BarHeight = 23, Edge = 28;

    readonly Timeline _line;
    readonly List<Mark> _marks;
    readonly Dictionary<string, Mark> _byId;
    IReadOnlyList<TimelineBar> _bars = [];
    readonly HashSet<TimelineKind> _hidden = [];
    HashSet<string>? _only;               // the entries a person, a place or a search left over
    readonly Dictionary<(string, double, uint, int, bool), FormattedText> _words = [];
    TimelineItem? _chosen, _hover;
    double _zoom, _left;                  // pixels per unit of the axis; the unit at the left edge
    double _axis = -1, _axisTo = -1;      // the height of the line, now and where it glides
    double _down;                         // scrolled down by this much, where the window is too low for all rows
    bool _fit = true;                     // the whole line is in view, and stays so when the window changes
    bool _ticking; TimeSpan? _last;
    int _glide;

    public TimelineCanvas(Timeline line)
    {
        _line = line;
        _marks = [.. line.Items.Where(i => i.IsEvent).Select(i => new Mark(i, line.Axis.X(i.At)))];
        _byId = _marks.ToDictionary(m => m.Item.Id);
        _bars = line.Bars(Shown);
        ClipToBounds = true; Focusable = true; FocusAdorner = null;
        ActualThemeVariantChanged += (_, _) => { _words.Clear(); InvalidateVisual(); };
        SizeChanged += (_, e) => Resized(e.PreviousSize, e.NewSize);
        DetachedFromVisualTree += (_, _) => { _ticking = false; _last = null; };
        InputElement.PointerTouchPadGestureMagnifyEvent.AddClassHandler<TimelineCanvas>((s, e) => { s.ZoomAt(e.GetPosition(s).X, 1 + e.Delta.X); e.Handled = true; });
    }

    /// <summary>Phone: the names of the epochs stand in the picture, there is no room for them in the strip above.</summary>
    public bool Compact { get; set; }
    public bool AtLeast(double zoom) => _zoom >= zoom;
    public TimelineItem? Chosen => _chosen;
    /// <summary>The visible piece in units of the axis.</summary>
    public (double From, double To) Window => (_left, _left + Bounds.Width / Math.Max(0.01, _zoom));
    public double Whole => _line.Axis.Length;
    double FitZoom => Math.Max(0.5, (Bounds.Width - 2 * Edge) / _line.Axis.Length);
    const double MaxZoom = 260;
    double Head => Compact ? 34 : 12;

    bool Shown(TimelineItem i) => !_hidden.Contains(i.Kind == TimelineKind.United ? TimelineKind.Judah : i.Kind) && (_only is null || i.IsEvent || _only.Contains(i.Id));

    public bool IsHidden(TimelineKind kind) => _hidden.Contains(kind);
    public void Hide(TimelineKind kind, bool hide)
    {
        if (hide ? !_hidden.Add(kind) : !_hidden.Remove(kind)) return;
        _bars = _line.Bars(Shown); Settle();
    }

    /// <summary>Shows only these entries (all others step back); null: everything.</summary>
    public void Only(IEnumerable<string>? ids)
    {
        _only = ids?.ToHashSet(); _bars = _line.Bars(Shown);
        Arrange(); Settle();
    }

    public void Choose(TimelineItem? item) { _chosen = item; Arrange(); Wake(); }

    // ---- the view -----------------------------------------------------------------------------------------------------

    void SetView(double zoom, double left, bool settle = false)
    {
        var w = Bounds.Width; if (w < 20) return;
        zoom = Math.Clamp(zoom, FitZoom, MaxZoom);
        var margin = Edge / zoom; var most = _line.Axis.Length + margin - w / zoom;
        left = most <= -margin ? (most - margin) / 2 : Math.Clamp(left, -margin, most);
        _fit = zoom <= FitZoom * 1.001;
        var rezoomed = Math.Abs(zoom - _zoom) > 1e-6;
        _zoom = zoom; _left = left;
        if (rezoomed) Arrange();
        if (settle) Settle();
        Wake(); ViewChanged?.Invoke();
    }

    void Resized(Size before, Size now)
    {
        if (now.Width < 20) return;
        var mid = before.Width > 20 && _zoom > 0 ? _left + before.Width / 2 / _zoom : 0;
        var first = _zoom <= 0;
        if (first || _fit) SetView(Start, -Edge); else SetView(_zoom, _chosen is { } c && Math.Abs(XOf(c) - mid) * _zoom < before.Width / 2 ? XOf(c) - now.Width / 2 / _zoom : mid - now.Width / 2 / _zoom);
        Arrange(); Settle();
        if (first || Math.Abs(before.Height - now.Height) > 1 && !Motion.Enabled()) _axis = _axisTo;
        if (first) foreach (var m in _marks) { m.Seen = m.Row >= 0 ? 1 : 0; m.Up = m.Row * RowStep; }
    }

    /// <summary>A phone begins close by: the whole line would be a row of dots there.</summary>
    double Start => Compact ? Math.Max(FitZoom, 13) : FitZoom;

    double XOf(TimelineItem i) => i.IsEvent ? _line.Axis.X(i.At) : (_line.Axis.X(i.Year) + _line.Axis.X(Math.Min(i.Until, _line.Axis.Last))) / 2;

    public void ZoomAt(double px, double factor)
    {
        _glide++;
        var at = _left + px / _zoom; var zoom = Math.Clamp(_zoom * factor, FitZoom, MaxZoom);
        SetView(zoom, at - px / zoom); SettleSoon();
    }

    /// <summary>Zooms in or out around the middle (or what is chosen), gliding.</summary>
    public void ZoomBy(double factor)
    {
        var at = _chosen is { } c && XOf(c) is var x && x > Window.From && x < Window.To ? x : (Window.From + Window.To) / 2;
        var px = (at - _left) * _zoom; var zoom = Math.Clamp(_zoom * factor, FitZoom, MaxZoom);
        GlideTo(zoom, at - px / zoom);
    }

    public void ShowAll() => GlideTo(FitZoom, -Edge);

    public void ShowEpoch(TimelineEpoch e)
    {
        var a = _line.Axis.X(e.From); var b = _line.Axis.X(e.To);
        var zoom = (Bounds.Width - 2 * Edge) / Math.Max(1, b - a);
        GlideTo(zoom, a - Edge / Math.Min(zoom, MaxZoom));
    }

    /// <summary>Moves so that this unit of the axis is in the middle, at once (the strip is being pulled).</summary>
    public void Center(double x) { _glide++; SetView(_zoom, x - Bounds.Width / 2 / _zoom); SettleSoon(); }

    /// <summary>Has an entry in the middle without a journey (when the timeline opens).</summary>
    public void LookAt(TimelineItem item) => Center(XOf(item));

    /// <summary>Brings an entry into the middle; from far away also closer.</summary>
    public void GoTo(TimelineItem item, double atLeast = 0)
    {
        var zoom = Math.Max(_zoom, atLeast); var x = XOf(item);
        // a life longer than the window: its beginning, not its middle
        if (!item.IsEvent && (_line.Axis.X(item.Until) - _line.Axis.X(item.Year)) * zoom > Bounds.Width * 0.8) x = _line.Axis.X(item.Year) + Bounds.Width * 0.35 / zoom;
        GlideTo(zoom, x - Bounds.Width / 2 / zoom);
    }

    /// <summary>Shows all of these entries as large as they fit.</summary>
    public void ShowSpan(IReadOnlyCollection<TimelineItem> items)
    {
        if (items.Count == 0) return;
        var a = items.Min(i => _line.Axis.X(i.IsEvent ? i.At : i.Year)); var b = items.Max(i => _line.Axis.X(Math.Min(_line.Axis.Last, i.Until)));
        var zoom = Math.Min(60, (Bounds.Width - 2 * Edge - 160) / Math.Max(1, b - a));
        zoom = Math.Max(FitZoom, zoom);
        GlideTo(zoom, (a + b) / 2 - (Bounds.Width - 100) / 2 / zoom);
    }

    void GlideTo(double zoom, double left)
    {
        if (Bounds.Width < 20) { return; }
        zoom = Math.Clamp(zoom, FitZoom, MaxZoom);
        var turn = ++_glide; var (z0, l0) = (_zoom, _left); var w = Bounds.Width;
        // the middle travels evenly on the screen while the scale grows by factors
        var (m0, m1) = (l0 + w / 2 / z0, left + w / 2 / zoom);
        Motion.Run(this, 620, t =>
        {
            if (turn != _glide) return;
            var z = z0 * Math.Pow(zoom / z0, t);
            var part = Math.Abs(1 / zoom - 1 / z0) < 1e-6 ? t : (1 / z - 1 / z0) / (1 / zoom - 1 / z0);
            SetView(z, m0 + (m1 - m0) * part - w / 2 / z);
        }, () => { if (turn == _glide) Settle(); });
    }

    // ---- which label stands where -------------------------------------------------------------------------------------

    /// <summary>How many kinds of events get a label at this scale: 1 = only the great ones.</summary>
    int Level => _zoom < 11 ? 1 : _zoom < 24 ? 2 : _zoom < 52 ? 3 : 4;

    static double SizeOf(TimelineItem i) => i.Weight == 1 ? 14.5 : 12.5;

    int RowsFree => Math.Max(4, (int)((Math.Max(_axisTo, 0) - Head - 6) / RowStep));

    /// <summary>Gives the labels their rows. <paramref name="anew"/>: all from the bottom up; otherwise a label keeps its row where it can, so that nothing jumps about while zooming.</summary>
    void Arrange(bool anew = false)
    {
        if (_zoom <= 0) return;
        var level = Level; var rows = RowsFree;
        var taken = new List<(double A, double B)>[rows];
        for (var i = 0; i < rows; i++) taken[i] = [];
        var end = _line.Axis.Length * _zoom;
        foreach (var m in _marks.OrderBy(m => m.Item.Id == _chosen?.Id ? 0 : 1).ThenBy(m => m.Item.Weight).ThenBy(m => m.X))
        {
            var want = m.Item.Id == _chosen?.Id || (_only is null ? m.Item.Weight <= level : _only.Contains(m.Item.Id));
            // from close by the small ones fill what is left of the lowest rows
            var fills = !want && _only is null && _zoom >= 16;
            if (!want && !fills) { m.Row = -1; continue; }
            if (m.Width <= 0) m.Width = Words(m.Item.Name, SizeOf(m.Item), Colors.Gray, m.Item.Weight == 1 ? FontWeight.SemiBold : FontWeight.Medium, m.Item.Weight == 1).Width + 22;
            var x = m.X * _zoom; m.Left = x + m.Width > end + Edge;
            var (a, b) = m.Left ? (x - m.Width + 9, x + 9) : (x - 9, x + m.Width - 9);
            bool Free(int r) => taken[r].All(t => b + 7 <= t.A || a - 7 >= t.B);
            var high = fills ? Math.Min(3, rows) : rows;
            var row = !anew && m.Row >= 0 && m.Row < high && Free(m.Row) ? m.Row : Enumerable.Range(0, high).Where(Free).DefaultIfEmpty(-1).First();
            if (row >= 0) taken[row].Add((a, b));
            if (row >= 0 && m.Seen < 0.02) m.Up = row * RowStep;
            m.Row = row;
        }
    }

    /// <summary>Chooses the height of the line anew: as much room above and below as what is in view needs.</summary>
    void Settle()
    {
        if (_zoom <= 0 || Bounds.Height < 40) return;
        var (from, to) = Window;
        var low = _bars.Where(b => _line.Axis.X(b.To) >= from && _line.Axis.X(b.From) <= to).Select(b => b.Row + 1).DefaultIfEmpty(0).Max();
        var under = AxisBand + low * BarStep + 10; var least = Head + 4 * RowStep + 10;
        var room = Math.Max(least, Bounds.Height - under);
        _axisTo = room;
        Arrange(anew: true);
        // few labels: the picture moves to the middle instead of hanging at the bottom
        var high = _marks.Where(m => m.Row >= 0 && LabelBox(m) is var b && b.Right > 0 && b.X < Bounds.Width).Select(m => m.Row + 1).DefaultIfEmpty(1).Max();
        var spare = room - (Head + high * RowStep + 26);
        if (spare > 0) _axisTo = room - spare * 0.5;
        if (_axis < 0 || !Motion.Enabled()) _axis = _axisTo;
        _down = Math.Clamp(_down, 0, Over);
        Wake();
    }

    double Over => Math.Max(0, _axisTo + AxisBand + 10 + BarsHigh * BarStep - Bounds.Height);
    int BarsHigh { get { var (from, to) = Window; return _bars.Where(b => _line.Axis.X(b.To) >= from && _line.Axis.X(b.From) <= to).Select(b => b.Row + 1).DefaultIfEmpty(0).Max(); } }

    int _settling;
    void SettleSoon()
    {
        var turn = ++_settling;
        Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (turn == _settling && _doing == Doing.Nothing) Settle(); }, TimeSpan.FromMilliseconds(220));
    }

    void Wake()
    {
        InvalidateVisual();
        if (!Motion.Enabled() || TopLevel.GetTopLevel(this) is null) { foreach (var m in _marks) { m.Seen = m.Row >= 0 ? 1 : 0; m.Up = Math.Max(0, m.Row) * RowStep; } _axis = _axisTo; return; }
        if (_ticking) return;
        _ticking = true; _last = null;
        Motion.NextFrame(this, Tick);
    }

    /// <summary>One frame of what is still moving: labels that come, go or change their row, the line, the swing after a pull. Ends when all is at rest.</summary>
    void Tick(TimeSpan now)
    {
        if (!_ticking) return;
        var dt = Math.Clamp((now - (_last ?? now)).TotalSeconds, 0, 0.05) / Motion.SlowMo; var begin = _last is null; _last = now;
        var k = 1 - Math.Exp(-dt * 13); var moving = begin;
        double Ease(double from, double to, double close) { if (Math.Abs(to - from) < close) return to; moving = true; return from + (to - from) * k; }
        foreach (var m in _marks)
        {
            m.Seen = Ease(m.Seen, m.Row >= 0 ? 1 : 0, 0.02);
            if (m.Row >= 0) m.Up = Ease(m.Up, m.Row * RowStep, 0.4);
        }
        _axis = Ease(_axis, _axisTo, 0.4);
        if (Math.Abs(_speed) > 12 && _doing == Doing.Nothing)
        {
            var before = _left; _left -= _speed * dt / _zoom; _speed *= Math.Exp(-dt * 3.6); moving = true;
            SetView(_zoom, _left);
            if (Math.Abs(_left - before) < 1e-9 && dt > 0 || Math.Abs(_speed) <= 12) { _speed = 0; SettleSoon(); }
        }
        InvalidateVisual();
        if (moving && IsEffectivelyVisible) { Motion.NextFrame(this, Tick); return; }
        if (!IsEffectivelyVisible) { foreach (var m in _marks) { m.Seen = m.Row >= 0 ? 1 : 0; m.Up = Math.Max(0, m.Row) * RowStep; } _axis = _axisTo; _speed = 0; }
        _ticking = false; _last = null;
    }

    // ---- hand and wheel -----------------------------------------------------------------------------------------------

    enum Doing { Nothing, Pull, Pinch }
    Doing _doing; bool _moved; Point _from, _at; double _speed; ulong _when;
    readonly Dictionary<int, Point> _fingers = [];
    (double Zoom, double Unit, double Far) _pinch;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this); var props = e.GetCurrentPoint(this).Properties;
        if (!props.IsLeftButtonPressed && !props.IsMiddleButtonPressed) return;
        Focus(); Touched?.Invoke();
        e.Handled = true; e.Pointer.Capture(this); _glide++; _speed = 0;
        if (e.Pointer.Type == PointerType.Touch)
        {
            e.PreventGestureRecognition(); _fingers[e.Pointer.Id] = p;
            if (_fingers.Count == 2)
            {
                var (a, b) = (_fingers.Values.First(), _fingers.Values.Last());
                _doing = Doing.Pinch; _moved = true; _pinch = (_zoom, _left + (a.X + b.X) / 2 / _zoom, Math.Max(24, Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y)));
                return;
            }
            if (_fingers.Count > 2) return;
        }
        if (e.ClickCount == 2 && Hit(p, e.Pointer.Type) is null) { _doing = Doing.Nothing; var zoom = Math.Min(MaxZoom, _zoom * 2.2); GlideTo(zoom, _left + p.X / _zoom - p.X / zoom); return; }
        _doing = Doing.Pull; _moved = false; _from = _at = p; _when = e.Timestamp;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_fingers.ContainsKey(e.Pointer.Id)) _fingers[e.Pointer.Id] = p;
        if (_doing == Doing.Pinch)
        {
            if (_fingers.Count < 2) return;
            var (a, b) = (_fingers.Values.First(), _fingers.Values.Last()); var zoom = Math.Clamp(_pinch.Zoom * Math.Max(24, Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y)) / _pinch.Far, FitZoom, MaxZoom);
            SetView(zoom, _pinch.Unit - (a.X + b.X) / 2 / zoom);
            return;
        }
        if (_doing == Doing.Pull)
        {
            var slop = e.Pointer.Type == PointerType.Touch ? 9 : 4;
            if (!_moved && Math.Abs(p.X - _from.X) < slop && Math.Abs(p.Y - _from.Y) < slop) return;
            if (!_moved) { _moved = true; _at = p; _when = e.Timestamp; Cursor = Grab; return; }
            var dx = p.X - _at.X; var ms = Math.Max(1.0, e.Timestamp - _when);
            _speed = _speed * 0.6 + dx / ms * 1000 * 0.4;
            _down = Math.Clamp(_down - (p.Y - _at.Y), 0, Over);
            _at = p; _when = e.Timestamp;
            SetView(_zoom, _left - dx / _zoom);
            return;
        }
        var over = e.Pointer.Type == PointerType.Mouse ? Hit(p, PointerType.Mouse) : null;
        if (over?.Id == _hover?.Id) return;
        _hover = over; Cursor = over is null ? Cursor.Default : Hand; InvalidateVisual();
    }

    static readonly Cursor Hand = new(StandardCursorType.Hand), Grab = new(StandardCursorType.SizeWestEast);

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var doing = _doing; _fingers.Remove(e.Pointer.Id);
        if (doing == Doing.Pinch) { if (_fingers.Count == 0) { _doing = Doing.Nothing; Settle(); } e.Pointer.Capture(null); return; }
        _doing = Doing.Nothing; e.Pointer.Capture(null); Cursor = Cursor.Default;
        if (doing != Doing.Pull) return;
        if (!_moved) { Tapped?.Invoke(Hit(_from, e.Pointer.Type)); return; }
        if (e.Timestamp - _when > 90 || !Motion.Enabled()) _speed = 0;   // it was held before it was let go
        _speed = Math.Clamp(_speed, -3800, 3800);
        if (Math.Abs(_speed) > 12) Wake(); else Settle();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _fingers.Remove(e.Pointer.Id);
        if (_fingers.Count == 0) _doing = Doing.Nothing;
    }

    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); if (_hover is not null) { _hover = null; InvalidateVisual(); } }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        e.Handled = true; _speed = 0; Touched?.Invoke();
        var zooms = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        // on a Mac two fingers on the trackpad move the line, as everywhere there; a mouse wheel zooms as in the map and on the canvas
        var push = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? e.Delta.X + e.Delta.Y : Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : OperatingSystem.IsMacOS() && !zooms ? e.Delta.Y : 0;
        if (push != 0) { _glide++; SetView(_zoom, _left - push * 60 / _zoom); SettleSoon(); }
        else ZoomAt(e.GetPosition(this).X, Math.Pow(1.22, e.Delta.Y));
    }

    double Sx(double unit) => (unit - _left) * _zoom;

    Rect LabelBox(Mark m)
    {
        var x = Sx(m.X); var y = _axis - _down - 20 - m.Up - LabelHeight;
        return new Rect(m.Left ? x - m.Width + 9 : x - 9, y, m.Width, LabelHeight);
    }

    /// <summary>Where the label of an event stands in the control (null: it has none now).</summary>
    public Rect? BoxOf(TimelineItem item) => _byId.TryGetValue(item.Id, out var m) && m.Row >= 0 ? LabelBox(m) : null;

    Rect BarBox(TimelineBar b)
    {
        var x = Sx(_line.Axis.X(b.From)); var w = Math.Max(5, Sx(_line.Axis.X(Math.Min(b.To, _line.Axis.Last))) - x - 2);
        return new Rect(x, _axis - _down + AxisBand + b.Row * BarStep, w, BarHeight);
    }

    TimelineItem? Hit(Point p, PointerType by)
    {
        var slack = by == PointerType.Touch ? 5 : 1;
        if (_marks.FirstOrDefault(m => m.Row >= 0 && LabelBox(m).Inflate(slack).Contains(p)) is { } label) return label.Item;
        if (_bars.Where(b => { return (_names.TryGetValue(b.Item.Id, out var named) ? named : BarBox(b)).Inflate(new Thickness(slack + 1, 2)).Contains(p); }).MinBy(b => b.To - b.From) is { } bar) return bar.Item;
        var reach = by == PointerType.Touch ? 18.0 : 9.0;
        if (Math.Abs(p.Y - (_axis - _down)) < reach + 4 && _marks.Where(m => _only is null || _only.Contains(m.Item.Id)).MinBy(m => Math.Abs(Sx(m.X) - p.X)) is { } dot && Math.Abs(Sx(dot.X) - p.X) < reach) return dot.Item;
        return null;
    }

    // ---- the picture --------------------------------------------------------------------------------------------------

    readonly Dictionary<string, Rect> _names = [];   // bars whose name stands beside them: both together

    FormattedText Words(string text, double size, Color color, FontWeight weight = FontWeight.Medium, bool serif = false)
    {
        var key = (text, size, color.ToUInt32(), (int)weight, serif);
        if (_words.Count > 3000) _words.Clear();
        return _words.TryGetValue(key, out var t) ? t : _words[key] = TimelineLook.Words(text, size, color, weight, serif);
    }

    public override void Render(DrawingContext dc)
    {
        var size = Bounds.Size; dc.FillRectangle(Brushes.Transparent, new Rect(size));
        if (_zoom <= 0 || _axis < 0) return;
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        Color text = TimelineLook.Res(this, "BsText"), muted = TimelineLook.Res(this, "BsMuted"), page = TimelineLook.Res(this, "BsBackground"), ground = TimelineLook.Res(this, "BsSurface");
        static ImmutableSolidColorBrush B(Color c, double o = 1) => new(c, o);
        var axis = _axis - _down; var (from, to) = Window;

        // the epochs as faint colored fields
        foreach (var e in _line.Epochs)
        {
            double a = Math.Max(-1, Sx(_line.Axis.X(e.From))), b = Math.Min(size.Width + 1, Sx(_line.Axis.X(e.To)));
            if (b <= a) continue;
            var hue = TimelineLook.Epoch(e.Id);
            var fade = new ImmutableLinearGradientBrush([new ImmutableGradientStop(0, Color.FromArgb((byte)(dark ? 10 : 14), hue.R, hue.G, hue.B)), new ImmutableGradientStop(1, Color.FromArgb((byte)(dark ? 44 : 50), hue.R, hue.G, hue.B))], 1, null, null, GradientSpreadMethod.Pad, new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(0, 1, RelativeUnit.Relative));
            if (axis > 0) dc.FillRectangle(fade, new Rect(a, 0, b - a, axis));
            dc.FillRectangle(B(hue, dark ? 0.045 : 0.06), new Rect(a, Math.Max(0, axis), b - a, Math.Max(0, size.Height - axis)));
            if (a > 0) dc.DrawLine(new ImmutablePen(B(hue, 0.35), 1), new Point(a, 0), new Point(a, size.Height));
        }

        // years: a hair line through the picture and the number under the line
        foreach (var year in _line.Axis.Ticks(from, to, 104 / _zoom))
        {
            var x = Sx(_line.Axis.X(year)); var t = Words(Timeline.YearText(year), 11, muted);
            dc.DrawLine(new ImmutablePen(B(muted, 0.13), 1), new Point(x, Head), new Point(x, size.Height));
            dc.DrawLine(new ImmutablePen(B(muted, 0.6), 1), new Point(x, axis + 3), new Point(x, axis + 8));
            dc.DrawText(t, new Point(year < -3990 ? Math.Max(x - t.Width / 2, Math.Min(x, 4)) : x - t.Width / 2, axis + 9));
        }

        // the stretches below
        _names.Clear();
        var rows = _bars.GroupBy(b => b.Row).ToDictionary(g => g.Key, g => g.OrderBy(b => b.From).ToList());
        foreach (var (row, bars) in rows)
            for (var n = 0; n < bars.Count; n++)
            {
                var bar = bars[n]; var box = BarBox(bar);
                if (box.Right < -220 || box.X > size.Width || box.Bottom < 0 || box.Y > size.Height) continue;
                var hue = TimelineLook.Kind(bar.Item.Kind); var chosen = bar.Item.Id == _chosen?.Id; var hot = bar.Item.Id == _hover?.Id;
                if (chosen) for (var g = 2; g > 0; g--) dc.DrawRectangle(B(hue, 0.13), null, new RoundedRect(box.Inflate(g * 3), 7 + g * 3));
                var fill = chosen ? hue : TimelineLook.Mix(ground, hue, hot ? 0.45 : dark ? 0.30 : 0.24);
                dc.DrawRectangle(B(fill), new ImmutablePen(B(hue, chosen ? 1 : 0.6), 1), new RoundedRect(box, Math.Min(7, box.Width / 2)));
                // the name: inside, staying in view while its bar runs out at the left; a short bar has it beside
                var next = n + 1 < bars.Count ? BarBox(bars[n + 1]).X : double.MaxValue;
                var name = Words(bar.Item.Name, 12, chosen ? TimelineLook.On(hue) : text, chosen ? FontWeight.SemiBold : FontWeight.Medium);
                var left = Math.Max(box.X, 0) + 8;
                if (box.X > 0 && left + name.Width + 6 > box.Right && box.Width > 24)   // a tight bar: closer to its edge, then smaller
                {
                    left = box.X + 4;
                    if (name.Width + 7 > box.Width) name = Words(bar.Item.Name, 10.5, chosen ? TimelineLook.On(hue) : text, FontWeight.Medium);
                    if (name.Width + 7 <= box.Width) left = box.Center.X - name.Width / 2 - 1;
                }
                if (left + name.Width + 3 <= box.Right) dc.DrawText(name, new Point(left, box.Center.Y - name.Height / 2));
                else if (Words(bar.Item.Name, 12, text, chosen ? FontWeight.SemiBold : FontWeight.Medium) is var beside && box.Right + 5 + beside.Width > Sx(_line.Axis.Length) + Edge && (n == 0 || BarBox(bars[n - 1]).Right < box.X - beside.Width - 10))
                {
                    // at the end of the line there is no room behind the bar: the name stands before it
                    dc.DrawText(beside, new Point(box.X - 5 - beside.Width, box.Center.Y - beside.Height / 2));
                    _names[bar.Item.Id] = new Rect(box.X - 5 - beside.Width, box.Y, box.Width + 5 + beside.Width, box.Height);
                }
                else if (box.Right + 5 + beside.Width < next - 4 && box.Width < beside.Width + 14 && box.Right > 0)
                {
                    dc.DrawText(beside, new Point(box.Right + 5, box.Center.Y - beside.Height / 2));
                    _names[bar.Item.Id] = box.WithWidth(box.Width + 5 + beside.Width);
                }
                else if (box.Right - left > name.Width * 0.85) using (dc.PushClip(new Rect(left, box.Y, box.Right - left - 5, box.Height))) dc.DrawText(name, new Point(left, box.Center.Y - name.Height / 2));
            }

        // the stems of the labels, behind everything that has a name
        foreach (var m in _marks)
        {
            if (m.Seen <= 0.01) continue;
            var x = Sx(m.X); if (x < -4 || x > size.Width + 4) continue;
            var hue = TimelineLook.Epoch(_line.EpochAt(m.Item.At).Id); var chosen = m.Item.Id == _chosen?.Id;
            dc.DrawLine(new ImmutablePen(B(hue, (chosen ? 0.95 : 0.42) * m.Seen), chosen ? 2 : 1), new Point(x, axis), new Point(x, axis - 20 - m.Up - 4));
        }

        // the line of time, in the color of each epoch
        foreach (var e in _line.Epochs)
        {
            double a = Math.Max(0, Sx(_line.Axis.X(e.From))), b = Math.Min(size.Width, Sx(_line.Axis.X(e.To)));
            if (b <= a) continue;
            var hue = TimelineLook.Epoch(e.Id); var silent = e.Id == "between";
            dc.DrawLine(new ImmutablePen(B(hue, 0.2), 9), new Point(a, axis), new Point(b, axis));
            dc.DrawLine(new ImmutablePen(B(hue), 3, silent ? new ImmutableDashStyle([1, 1.6], 0) : null), new Point(a, axis), new Point(b, axis));
        }
        foreach (var m in _marks.OrderBy(m => m.Item.Id == _chosen?.Id ? 1 : 0))
        {
            var x = Sx(m.X); if (x < -8 || x > size.Width + 8) continue;
            var hue = TimelineLook.Epoch(_line.EpochAt(m.Item.At).Id); var chosen = m.Item.Id == _chosen?.Id; var on = _only is null || _only.Contains(m.Item.Id);
            var r = chosen ? 7 : m.Item.Weight == 1 ? 5 : m.Item.Weight == 2 ? 4 : 3; if (m.Item.Id == _hover?.Id) r += 1;
            using var _ = dc.PushOpacity(on || chosen ? 1 : 0.3);
            if (chosen) dc.DrawEllipse(B(hue, 0.3), null, new Point(x, axis), 13, 13);
            dc.DrawEllipse(B(TimelineLook.Mix(hue, dark ? Colors.White : Colors.Black, chosen ? 0 : 0.18)), new ImmutablePen(B(page), 1.5), new Point(x, axis), r, r);
        }

        // the labels
        foreach (var m in _marks.OrderBy(m => m.Item.Id == _chosen?.Id ? 2 : m.Item.Id == _hover?.Id ? 1 : 0))
        {
            if (m.Seen <= 0.01) continue;
            var box = LabelBox(m); if (box.Right < 0 || box.X > size.Width || box.Bottom < -4) continue;
            var hue = TimelineLook.Epoch(_line.EpochAt(m.Item.At).Id); var chosen = m.Item.Id == _chosen?.Id; var great = m.Item.Weight == 1;
            using var _ = dc.PushOpacity(m.Seen);
            if (chosen) for (var g = 3; g > 0; g--) dc.DrawRectangle(B(hue, 0.10), null, new RoundedRect(box.Inflate(g * 3), 9 + g * 3));
            var fill = chosen ? hue : TimelineLook.Mix(ground, hue, m.Item.Id == _hover?.Id ? 0.34 : great ? dark ? 0.20 : 0.17 : 0.06);
            dc.DrawRectangle(B(fill), new ImmutablePen(B(hue, chosen ? 1 : great ? 0.8 : 0.45), 1), new RoundedRect(box, 9));
            var t = Words(m.Item.Name, SizeOf(m.Item), chosen ? TimelineLook.On(hue) : text, great ? FontWeight.SemiBold : FontWeight.Medium, great);
            dc.DrawText(t, new Point(box.X + 11, box.Center.Y - t.Height / 2));
        }

        // a dot without a label says its name under the mouse
        if (_hover is { IsEvent: true } h && _byId[h.Id] is { Row: < 0 } dotted)
        {
            var t = Words(h.Name, 12.5, text); var x = Math.Clamp(Sx(dotted.X) - t.Width / 2 - 10, 4, Math.Max(4, size.Width - t.Width - 24)); var box = new Rect(x, axis - 44, t.Width + 20, 26);
            dc.DrawRectangle(B(ground), new ImmutablePen(B(TimelineLook.Epoch(_line.EpochAt(h.At).Id)), 1.2), new RoundedRect(box, 9), new BoxShadows(new BoxShadow { OffsetY = 3, Blur = 12, Color = Color.FromArgb(90, 0, 0, 0) }));
            dc.DrawText(t, new Point(box.X + 10, box.Center.Y - t.Height / 2));
        }

        if (!Compact) return;
        foreach (var e in _line.Epochs)
        {
            double a = Math.Max(0, Sx(_line.Axis.X(e.From))), b = Math.Min(size.Width, Sx(_line.Axis.X(e.To)));
            var hue = TimelineLook.Mix(TimelineLook.Epoch(e.Id), text, 0.35);
            foreach (var name in new[] { e.Name, e.Short })
            {
                var t = Words(name, 13.5, hue, FontWeight.SemiBold, true);
                if (name.Length == 0 || t.Width + 18 > b - a) continue;
                dc.DrawText(t, new Point(a + 10, 9));
                break;
            }
        }
    }
}

/// <summary>
/// The whole line in small, over the timeline: every epoch as a colored field with its name, a frame around what is in view. A tap on an epoch goes
/// there, pulling moves the frame.
/// </summary>
public sealed class TimelineStrip : Control
{
    public event Action<TimelineEpoch>? Picked;
    readonly Timeline _line;
    readonly TimelineCanvas _canvas;
    TimelineEpoch? _hover;
    bool _pressed, _pulled; Point _from; double _grip;

    public TimelineStrip(Timeline line, TimelineCanvas canvas)
    {
        _line = line; _canvas = canvas;
        Height = 34; Cursor = new Cursor(StandardCursorType.Hand);
        canvas.ViewChanged += InvalidateVisual;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    double Scale => Bounds.Width / _line.Axis.Length;
    TimelineEpoch At(Point p) => _line.EpochAt(_line.Axis.T(Math.Clamp(p.X / Scale, 0, _line.Axis.Length - 0.001)));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.PreventGestureRecognition(); e.Pointer.Capture(this); e.Handled = true;
        _pressed = true; _pulled = false; _from = e.GetPosition(this);
        var (a, b) = _canvas.Window; var unit = _from.X / Scale;
        _grip = unit > a && unit < b ? unit - (a + b) / 2 : 0;   // taken inside the frame it does not jump under the finger
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_pressed)
        {
            if (!_pulled && Math.Abs(p.X - _from.X) < 6) return;
            _pulled = true; _canvas.Center(p.X / Scale - _grip); return;
        }
        var over = e.Pointer.Type == PointerType.Mouse ? At(p) : null;
        if (over == _hover) return;
        _hover = over; ToolTip.SetTip(this, over is null ? null : $"{over.Name} · {Timeline.YearText((int)Math.Ceiling(over.From) + (over.Id == "origins" ? 1 : 0))} – {Timeline.YearText((int)over.To)}"); InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var tap = _pressed && !_pulled; _pressed = false; e.Pointer.Capture(null);
        if (tap) Picked?.Invoke(At(_from));
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); _pressed = false; }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); _hover = null; InvalidateVisual(); }

    public override void Render(DrawingContext dc)
    {
        dc.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var h = Bounds.Height; Color text = TimelineLook.Res(this, "BsText"), ground = TimelineLook.Res(this, "BsSurface"), accent = TimelineLook.Res(this, "BsAccent");
        var (from, to) = _canvas.Window; var all = to - from >= _line.Axis.Length; var mid = (from + to) / 2;
        using (dc.PushClip(new RoundedRect(new Rect(Bounds.Size), Math.Min(10, h / 2))))
            foreach (var e in _line.Epochs)
            {
                double a = _line.Axis.X(e.From) * Scale, b = _line.Axis.X(e.To) * Scale; var hue = TimelineLook.Epoch(e.Id);
                var here = !all && mid >= _line.Axis.X(e.From) && mid < _line.Axis.X(e.To);
                dc.FillRectangle(new ImmutableSolidColorBrush(TimelineLook.Mix(ground, hue, e == _hover ? 0.62 : here ? 0.55 : 0.34)), new Rect(a, 0, Math.Max(0, b - a - 1), h));
                if (h < 24) continue;
                foreach (var name in new[] { e.Name, e.Short })
                {
                    var t = TimelineLook.Words(name, 12, text, here ? FontWeight.Bold : FontWeight.SemiBold);
                    if (name.Length == 0 || t.Width + 12 > b - a) continue;
                    dc.DrawText(t, new Point((a + b - t.Width) / 2, (h - t.Height) / 2));
                    break;
                }
            }
        if (all) return;
        var frame = new Rect(Math.Max(1, from * Scale), 1, 0, h - 2).WithWidth(Math.Max(10, Math.Min(Bounds.Width - 1, to * Scale) - Math.Max(1, from * Scale)));
        dc.DrawRectangle(new ImmutableSolidColorBrush(text, 0.08), new ImmutablePen(new ImmutableSolidColorBrush(text), 2), new RoundedRect(frame, Math.Min(8, h / 2)));
    }
}
