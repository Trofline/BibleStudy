using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core.Canvas;

namespace BibleStudy.App;

/// <summary>
/// The endless surface: cards lie on it as real controls (so their words stay sharp at every size), arrows are drawn under them. All pointing is
/// done here, the cards themselves take no clicks. Every finished step raises <see cref="Changed"/> with the state before and after it.
/// Mouse: pull the ground to move, the wheel to zoom, a double click for a new card. Finger: the same, two fingers zoom, and a card moves once
/// it is chosen (else one could not push a full canvas without moving cards).
/// </summary>
public sealed class CanvasSurface : Panel
{
    public event Action<CanvasBoard, CanvasBoard>? Changed;
    public event Action? SelectionChanged, ViewChanged;
    /// <summary>A double click on a card that is not written on the canvas itself.</summary>
    public event Action<CanvasCard>? Opened;
    /// <summary>What stands on a card.</summary>
    public required Func<CanvasCard, Control> Face { get; init; }
    public bool Phone { get; init; }

    public const double MinZoom = 0.1, MaxZoom = 4;

    CanvasBoard _board = CanvasBoard.Empty;
    readonly Dictionary<string, Border> _cards = [];
    readonly Canvas _world = new() { IsHitTestVisible = true, RenderTransformOrigin = RelativePoint.TopLeft, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
    readonly ArrowLayer _arrows;
    readonly HandleLayer _handles;
    readonly GroundLayer _ground;
    readonly HashSet<string> _chosen = [];

    public CanvasSurface()
    {
        ClipToBounds = true; Focusable = true;
        _arrows = new ArrowLayer(this) { IsHitTestVisible = false, ZIndex = 5 };
        _handles = new HandleLayer(this) { IsHitTestVisible = false, ZIndex = 5 };
        _world.Children.Add(_arrows);
        this.Bind(BackgroundProperty, this.GetResourceObservable("BsBackground"));   // also makes the empty ground take the pointer
        _ground = new GroundLayer(this) { IsHitTestVisible = false };
        Children.Add(_ground); Children.Add(_world); Children.Add(_handles);
        ActualThemeVariantChanged += (_, _) => { RefreshFaces(); _ground.InvalidateVisual(); };
        SizeChanged += (_, _) => { Cull(); _ground.InvalidateVisual(); ViewChanged?.Invoke(); };
        InputElement.PointerTouchPadGestureMagnifyEvent.AddClassHandler<CanvasSurface>((s, e) => { s.ZoomAt(e.GetPosition(s), 1 + e.Delta.X); e.Handled = true; });
    }

    // ---- the state --------------------------------------------------------------------------------------------------------

    public CanvasBoard Board => _board;
    public IReadOnlySet<string> Chosen => _chosen;
    public double Zoom { get; private set; } = 1;
    public Vector Pan { get; private set; }

    /// <summary>Shows a state without counting it as a step of the user.</summary>
    public void Show(CanvasBoard board)
    {
        CancelGesture(); DropEditor();
        Apply(board);
        if (_chosen.RemoveWhere(u => !Exists(u)) > 0) SelectionChanged?.Invoke();
    }

    /// <summary>A finished step: shown, and told to whoever saves it.</summary>
    public void Commit(CanvasBoard board) => Commit(_board, board);

    void Commit(CanvasBoard before, CanvasBoard after)
    {
        Apply(after);
        if (ReferenceEquals(before, after)) return;
        if (_chosen.RemoveWhere(u => !Exists(u)) > 0) SelectionChanged?.Invoke();
        Changed?.Invoke(before, after);
    }

    bool Exists(string uid) => _board.Cards.ContainsKey(uid) || _board.Arrows.ContainsKey(uid);

    void Apply(CanvasBoard board)
    {
        var old = _board; _board = board;
        foreach (var gone in _cards.Keys.Where(k => !board.Cards.ContainsKey(k)).ToList()) { _world.Children.Remove(_cards[gone]); _cards.Remove(gone); }
        foreach (var c in board.Cards.Values)
        {
            var was = old.Cards.GetValueOrDefault(c.Uid);
            if (was == c && _cards.ContainsKey(c.Uid)) continue;
            Place(c, fresh: was is null || was.Text != c.Text || was.Ref != c.Ref || was.Kind != c.Kind || was.Color != c.Color);
        }
        Cull(); Redraw();
    }

    void Place(CanvasCard c, bool fresh)
    {
        if (!_cards.TryGetValue(c.Uid, out var view))
        {
            _cards[c.Uid] = view = new Border { IsHitTestVisible = false, ClipToBounds = true, BorderThickness = new(1.2) };
            _world.Children.Add(view); fresh = true;
        }
        if (fresh) Fill(view, c);
        Canvas.SetLeft(view, c.X); Canvas.SetTop(view, c.Y);
        view.Width = c.W; view.Height = c.H;
        view.ZIndex = c.IsArea ? Math.Min(4, c.Z - 100_000) : 10 + c.Z;
    }

    void Fill(Border view, CanvasCard c)
    {
        view.Background = CanvasLook.Ground(this, c); view.BorderBrush = CanvasLook.Edge(this, c);
        view.CornerRadius = new(c.IsArea ? 18 : 14);
        view.BoxShadow = c.IsArea ? default : BoxShadows.Parse("0 1 3 0 #1A000000, 0 6 16 -8 #26000000");
        view.Child = Face(c);
    }

    /// <summary>What a card shows can change elsewhere (the note on a verse, a document, the look of the program).</summary>
    public void RefreshFaces()
    {
        foreach (var (uid, view) in _cards) if (_board.Cards.TryGetValue(uid, out var c)) Fill(view, c);
        if (_editCard is { } e && _cards.TryGetValue(e, out var editing)) editing.Opacity = 0;
        Redraw();
    }

    /// <summary>How high a card must be to show all of its words at its width.</summary>
    public int NaturalHeight(string uid)
    {
        if (!_cards.TryGetValue(uid, out var view) || view.Child is not { } child || !_board.Cards.TryGetValue(uid, out var c)) return 0;
        child.Measure(new Size(Math.Max(10, c.W - 2.4), double.PositiveInfinity));
        var h = child.DesiredSize.Height + 2.4;
        child.InvalidateMeasure(); view.InvalidateMeasure();
        return (int)Math.Ceiling(h);
    }

    /// <summary>Adds a card with the height its words need, chosen and in view.</summary>
    public CanvasCard Add(CanvasCard card, int? maxHeight = 420, string? joinedTo = null, bool choose = true)
    {
        var before = _board;
        Apply(before.With(card with { Z = before.TopZ + 1 }));
        card = _board.Cards[card.Uid];
        if (maxHeight is int max && NaturalHeight(card.Uid) is > 0 and var h) card = card with { H = Math.Clamp(h, 48, max) };
        var after = before.With(card);
        if (joinedTo is not null) after = after.Join(joinedTo, card.Uid);
        Commit(before, after);
        if (choose) Choose([card.Uid]);
        if (_cards.TryGetValue(card.Uid, out var view)) Motion.Pop(view, 1.05);
        return card;
    }

    public void Choose(IEnumerable<string> uids)
    {
        var next = uids.Where(Exists).ToHashSet();
        if (next.SetEquals(_chosen)) return;
        _chosen.Clear(); _chosen.UnionWith(next);
        Redraw(); SelectionChanged?.Invoke();
    }

    public void DeleteChosen()
    {
        if (_chosen.Count == 0) return;
        DropEditor();
        Commit(_board.Without(_chosen));
    }

    void Redraw() { _arrows.InvalidateVisual(); _handles.InvalidateVisual(); }

    // ---- the view ---------------------------------------------------------------------------------------------------------

    public Point ToWorld(Point p) => new((p.X - Pan.X) / Zoom, (p.Y - Pan.Y) / Zoom);
    public Point ToScreen(Point p) => new(p.X * Zoom + Pan.X, p.Y * Zoom + Pan.Y);
    public Rect ToScreen(Rect r) => new(ToScreen(r.TopLeft), ToScreen(r.BottomRight));

    /// <summary>What the bars of the page cover: a place for a new card and the whole view keep clear of it.</summary>
    public Thickness Covered { get; set; }
    Rect Free => new Rect(Bounds.Size).Deflate(Covered) is { Width: > 40, Height: > 40 } r ? r : new Rect(Bounds.Size);
    public Point MiddleOfView => ToWorld(Free.Center);

    public void SetView(double zoom, Vector pan)
    {
        Zoom = Math.Clamp(zoom, MinZoom, MaxZoom); Pan = pan;
        _world.RenderTransform = new MatrixTransform(new Matrix(Zoom, 0, 0, Zoom, Pan.X, Pan.Y));
        Cull(); _ground.InvalidateVisual(); Redraw(); ViewChanged?.Invoke();
    }

    public void ZoomAt(Point p, double factor)
    {
        var next = Math.Clamp(Zoom * factor, MinZoom, MaxZoom); factor = next / Zoom;
        SetView(next, new Vector(p.X - (p.X - Pan.X) * factor, p.Y - (p.Y - Pan.Y) * factor));
    }

    int _glide;
    void GlideTo(double zoom, Vector pan)
    {
        var (z0, p0, turn) = (Zoom, Pan, ++_glide);
        Motion.Run(this, 320, t => { if (turn == _glide) SetView(z0 + (zoom - z0) * t, p0 + (pan - p0) * t); });
    }

    /// <summary>The next zoom step around the middle (the buttons and Ctrl + and −).</summary>
    public void ZoomStep(double factor)
    {
        var next = Math.Clamp(Zoom * factor, MinZoom, MaxZoom); var c = Free.Center; var w = ToWorld(c);
        GlideTo(next, new Vector(c.X - w.X * next, c.Y - w.Y * next));
    }

    /// <summary>Everything (or these cards) in view.</summary>
    public void Fit(bool glide = true, IEnumerable<string>? of = null)
    {
        if (Bounds.Width < 2) return;
        double zoom = 1; Vector pan;
        if (_board.Bounds(of) is { } b)
        {
            var room = Free.Deflate(Phone ? 16 : 40);
            zoom = Math.Clamp(Math.Min(room.Width / Math.Max(1, b.W), room.Height / Math.Max(1, b.H)), MinZoom, 1.15);
            pan = new Vector(room.Center.X - (b.X + b.W / 2.0) * zoom, room.Center.Y - (b.Y + b.H / 2.0) * zoom);
        }
        else pan = new Vector(Free.Center.X, Free.Center.Y);
        if (glide) GlideTo(zoom, pan); else { _glide++; SetView(zoom, pan); }
    }

    /// <summary>Brings a card into view when it is not; to write on it, near enough to read.</summary>
    public void Reveal(string uid, bool toWrite = false)
    {
        if (!_board.Cards.TryGetValue(uid, out var c)) return;
        var free = Free.Deflate(12); var box = ToScreen(CanvasLook.Box(c));
        var zoom = toWrite ? Math.Max(Zoom, Phone ? 0.9 : 0.7) : Zoom;
        // on the phone the keyboard takes the lower half
        if (toWrite && Phone) { GlideTo(zoom, new Vector(free.Center.X - (c.X + c.W / 2.0) * zoom, free.Top - c.Y * zoom + 8)); return; }
        if (zoom == Zoom && free.Contains(box)) return;
        GlideTo(zoom, new Vector(free.Center.X - (c.X + c.W / 2.0) * zoom, free.Center.Y - (c.Y + c.H / 2.0) * zoom));
    }

    /// <summary>Cards far outside cost nothing.</summary>
    void Cull()
    {
        if (Bounds.Width < 2) return;
        var seen = new Rect(ToWorld(default), ToWorld(new Point(Bounds.Width, Bounds.Height))).Inflate(60 / Zoom);
        foreach (var (uid, view) in _cards) if (_board.Cards.TryGetValue(uid, out var c)) view.IsVisible = seen.Intersects(CanvasLook.Box(c)) || uid == _editCard;
    }

    internal IBrush Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Gray;

    // ---- pointing ---------------------------------------------------------------------------------------------------------

    enum Doing { Nothing, Pan, Move, Resize, Join, Choose, Pinch }
    Doing _doing;
    bool _moved;
    Action? _twice;                  // what a double click does, unless it turns into pulling
    Point _down, _last;
    string? _hit;
    CanvasBoard _before = CanvasBoard.Empty;
    HashSet<string> _moving = [];
    (int X, int Y) _corner;          // the corner that is pulled: -1 or 1
    internal Point? JoinEnd; internal string? JoinFrom, JoinOver;
    internal Rect? Frame;
    internal readonly List<(Point A, Point B)> Guides = [];
    readonly Dictionary<int, Point> _fingers = [];
    (double Zoom, Point World, double Distance) _pinch;

    /// <summary>Set by "Verbinden": the next card tapped is joined to this one.</summary>
    public string? JoinNext { get => _joinNext; set { _joinNext = value; Redraw(); SelectionChanged?.Invoke(); } }
    string? _joinNext;

    double Reach => Phone ? 22 : 11;
    internal double HandleOut => Phone ? 24 : 18;

    internal Rect? OneChosen() => _chosen.Count == 1 && _board.Cards.TryGetValue(_chosen.First(), out var c) ? ToScreen(CanvasLook.Box(c)) : null;

    /// <summary>The four points beside a chosen card from which an arrow is pulled.</summary>
    internal IEnumerable<Point> JoinPoints(Rect r) =>
        [new(r.Center.X, r.Y - HandleOut), new(r.Right + HandleOut, r.Center.Y), new(r.Center.X, r.Bottom + HandleOut), new(r.X - HandleOut, r.Center.Y)];

    static double Far(Point a, Point b) { var v = a - b; return Math.Sqrt(v.X * v.X + v.Y * v.Y); }

    CanvasCard? CardAt(Point world)
    {
        foreach (var c in _board.InOrder.Reverse())
        {
            var box = CanvasLook.Box(c);
            if (!box.Contains(world)) continue;
            // an area is taken by its name or its edge: between its cards one points at the ground
            if (c.IsArea && world.Y > c.Y + 38 && box.Deflate(Math.Max(6, (Phone ? 14 : 7) / Zoom)).Contains(world) && !_chosen.Contains(c.Uid)) continue;
            return c;
        }
        return null;
    }

    CanvasArrow? ArrowAt(Point world)
    {
        var near = (Phone ? 16 : 8) / Zoom;
        foreach (var a in _board.Arrows.Values)
        {
            var c = CurveOf(a);
            for (var t = 0.0; t <= 1; t += 0.04) if (Far(CanvasLook.At(c, t), world) < near) return a;
            if (a.Text.Length > 0 && Far(CanvasLook.At(c, 0.5), world) < 30) return a;
        }
        return null;
    }

    internal (Point A, Point H1, Point H2, Point B) CurveOf(CanvasArrow a) => CanvasLook.Curve(CanvasLook.Box(_board.Cards[a.From]), CanvasLook.Box(_board.Cards[a.To]));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Source is Visual v && _editor is { } box && (v == box || Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(box, v))) return;
        _glide++;
        var p = e.GetPosition(this); var props = e.GetCurrentPoint(this).Properties; var touch = e.Pointer.Type == PointerType.Touch;
        CommitEditor();
        Focus();
        e.Handled = true;
        e.Pointer.Capture(this);
        if (touch)
        {
            e.PreventGestureRecognition();
            _fingers[e.Pointer.Id] = p;
            if (_fingers.Count == 2)
            {
                BackToBefore();
                var (a, b) = (_fingers.Values.First(), _fingers.Values.Last());
                _doing = Doing.Pinch; _pinch = (Zoom, ToWorld(Middle(a, b)), Math.Max(10, Far(a, b)));
                return;
            }
            if (_fingers.Count > 2) return;
        }
        _down = _last = p; _moved = false; _before = _board; _hit = null; _twice = null; Guides.Clear();
        if (props.IsMiddleButtonPressed) { _doing = Doing.Pan; return; }
        if (!props.IsLeftButtonPressed && !props.IsRightButtonPressed) { _doing = Doing.Nothing; return; }

        // the handles of the chosen card first: they lie partly over other cards
        if (props.IsLeftButtonPressed && JoinNext is null && OneChosen() is { } r)
        {
            var card = _board.Cards[_chosen.First()];
            if (!card.IsArea && JoinPoints(r).Any(h => Far(h, p) <= Reach)) { _doing = Doing.Join; JoinFrom = card.Uid; return; }
            foreach (var (x, y, at) in new[] { (1, 1, r.BottomRight), (-1, 1, r.BottomLeft), (1, -1, r.TopRight), (-1, -1, r.TopLeft) })
                if (Far(at, p) <= Reach) { _doing = Doing.Resize; _corner = (x, y); _hit = card.Uid; return; }
        }
        var world = ToWorld(p);
        var hit = CardAt(world);
        if (JoinNext is { } from)
        {
            JoinNext = null; _doing = Doing.Nothing;
            if (hit is not null) Commit(_board.Join(from, hit.Uid));
            return;
        }
        if (e.ClickCount == 2 && props.IsLeftButtonPressed)
        {
            // done on letting go: tapping a card and pulling it at once is no double click
            _twice = () =>
            {
                if (hit is not null) { Choose([hit.Uid]); if (hit.Kind is CanvasKind.Text or CanvasKind.Area) Edit(hit.Uid); else Opened?.Invoke(hit); }
                else if (ArrowAt(world) is { } line) { Choose([line.Uid]); Edit(line.Uid); }
                else NewText(world);
            };
        }
        var more = e.KeyModifiers.HasFlag(KeyModifiers.Shift) || e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (hit is not null)
        {
            _hit = hit.Uid;
            if (touch && !_chosen.Contains(hit.Uid)) { _doing = Doing.Pan; return; }   // chosen on letting go; pulled, the surface moves
            if (more) { Choose(_chosen.Contains(hit.Uid) ? _chosen.Where(u => u != hit.Uid) : _chosen.Append(hit.Uid)); _hit = null; }
            else if (!_chosen.Contains(hit.Uid)) Choose([hit.Uid]);
            _doing = Doing.Move; _moving = _board.Moving(_chosen);
            return;
        }
        if (ArrowAt(world) is { } arrow) { Choose(more ? _chosen.Append(arrow.Uid) : [arrow.Uid]); _doing = Doing.Nothing; return; }
        _doing = more && !touch ? Doing.Choose : Doing.Pan;
    }

    static Point Middle(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (e.Pointer.Type == PointerType.Touch && _fingers.ContainsKey(e.Pointer.Id)) _fingers[e.Pointer.Id] = p;
        if (_doing == Doing.Pinch)
        {
            if (_fingers.Count < 2) return;
            var (a, b) = (_fingers.Values.First(), _fingers.Values.Last()); var m = Middle(a, b);
            var zoom = Math.Clamp(_pinch.Zoom * Far(a, b) / _pinch.Distance, MinZoom, MaxZoom);
            SetView(zoom, new Vector(m.X - _pinch.World.X * zoom, m.Y - _pinch.World.Y * zoom));
            return;
        }
        if (_doing == Doing.Nothing) { ShowCursor(p); return; }
        if (!_moved && Far(p, _down) < (e.Pointer.Type == PointerType.Touch ? 9 : 4)) return;
        _moved = true;
        int dx = (int)Math.Round((p.X - _down.X) / Zoom), dy = (int)Math.Round((p.Y - _down.Y) / Zoom);
        switch (_doing)
        {
            case Doing.Pan: SetView(Zoom, Pan + (p - _last)); break;
            case Doing.Move:
                (dx, dy) = Snap(dx, dy, e.KeyModifiers.HasFlag(KeyModifiers.Alt));
                Apply(_before.Move(_moving, dx, dy)); ViewChanged?.Invoke();
                break;
            case Doing.Resize when _hit is { } uid && _before.Cards.TryGetValue(uid, out var c):
                var least = c.IsArea ? 160 : 90; var low = c.IsArea ? 100 : 44;
                int w = Math.Max(least, c.W + dx * _corner.X), h = Math.Max(low, c.H + dy * _corner.Y);
                if (c.Kind == CanvasKind.Picture) h = Math.Max(1, (int)Math.Round(w * (double)c.H / c.W));   // a picture keeps its shape
                Apply(_before.With(c with { W = w, H = h, X = _corner.X < 0 ? c.Right - w : c.X, Y = _corner.Y < 0 ? c.Bottom - h : c.Y })); ViewChanged?.Invoke();
                break;
            case Doing.Join:
                JoinEnd = p; JoinOver = CardAt(ToWorld(p)) is { IsArea: false } over && over.Uid != JoinFrom ? over.Uid : null; Redraw();
                break;
            case Doing.Choose:
                Frame = new Rect(new Point(Math.Min(p.X, _down.X), Math.Min(p.Y, _down.Y)), new Point(Math.Max(p.X, _down.X), Math.Max(p.Y, _down.Y)));
                Choose(_board.Cards.Values.Where(x => x.IsArea ? Frame.Value.Contains(ToScreen(CanvasLook.Box(x))) : Frame.Value.Intersects(ToScreen(CanvasLook.Box(x)))).Select(x => x.Uid));
                Redraw();
                break;
        }
        _last = p;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var p = e.GetPosition(this); var doing = _doing;
        if (doing == Doing.Pinch) { _fingers.Remove(e.Pointer.Id); if (_fingers.Count == 0) _doing = Doing.Nothing; e.Pointer.Capture(null); return; }
        _doing = Doing.Nothing;   // before the capture goes: losing it would take the step back
        _fingers.Clear(); Guides.Clear();
        e.Pointer.Capture(null);
        if (_twice is { } twice && !_moved) { _twice = null; Frame = null; Redraw(); twice(); return; }
        switch (doing)
        {
            case Doing.Pan when !_moved: Choose(_hit is { } tapped ? [tapped] : []); break;
            case Doing.Move when !_moved && _hit is { } one: Choose([one]); break;
            case Doing.Move when _moved:
                var after = _board;
                if (_chosen.Count == 1 && after.Cards.TryGetValue(_chosen.First(), out var top) && !top.IsArea && after.Cards.Values.Any(x => x.Uid != top.Uid && x.Z >= top.Z)) after = after.With(top with { Z = after.TopZ + 1 });
                Commit(_before, after);
                break;
            case Doing.Resize when _moved: Commit(_before, _board); break;
            case Doing.Join:
                var (from, over) = (JoinFrom!, JoinOver);
                JoinFrom = JoinOver = null; JoinEnd = null;
                if (over is not null) Commit(_board.Join(from, over));
                else if (_moved) NewText(ToWorld(p), from);
                else Commit(_board);   // only pressed
                break;
        }
        Frame = null; Redraw();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (e.Pointer.Type == PointerType.Touch) _fingers.Remove(e.Pointer.Id);
        if (_doing is not Doing.Nothing and not Doing.Pinch) CancelGesture();
        if (_fingers.Count == 0 && _doing == Doing.Pinch) _doing = Doing.Nothing;
    }

    /// <summary>A step broken off (Esc, a second finger, another window): everything lies as before.</summary>
    void CancelGesture() { BackToBefore(); _doing = Doing.Nothing; _fingers.Clear(); }

    void BackToBefore()
    {
        var live = _doing is Doing.Move or Doing.Resize && _moved;
        JoinFrom = JoinOver = null; JoinEnd = null; Frame = null; Guides.Clear();
        if (live) Apply(_before);
        Redraw();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        e.Handled = true; _glide++;
        var zooms = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        // on a Mac two fingers on the trackpad move the surface, as everywhere there; a mouse wheel zooms as in the map and the graph
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) SetView(Zoom, Pan + new Vector((e.Delta.X + e.Delta.Y) * 60, 0));
        else if (OperatingSystem.IsMacOS() && !zooms || Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y)) SetView(Zoom, Pan + e.Delta * 50);
        else ZoomAt(e.GetPosition(this), Math.Pow(1.15, e.Delta.Y));
    }

    static readonly Cursor Hand = new(StandardCursorType.Hand), Cross = new(StandardCursorType.Cross), Size1 = new(StandardCursorType.TopLeftCorner), Size2 = new(StandardCursorType.TopRightCorner);
    void ShowCursor(Point p)
    {
        Cursor? c = null;
        if (JoinNext is not null) c = Cross;
        else if (OneChosen() is { } r)
        {
            if (JoinPoints(r).Any(h => Far(h, p) <= Reach)) c = Cross;
            else if (Far(r.TopLeft, p) <= Reach || Far(r.BottomRight, p) <= Reach) c = Size1;
            else if (Far(r.TopRight, p) <= Reach || Far(r.BottomLeft, p) <= Reach) c = Size2;
        }
        if (c is null) { var w = ToWorld(p); if (CardAt(w) is not null || ArrowAt(w) is not null) c = Hand; }
        if (!ReferenceEquals(Cursor, c)) Cursor = c;
    }

    /// <summary>Near the edge or the middle of another card the moving one takes its line (Alt: free).</summary>
    (int, int) Snap(int dx, int dy, bool free)
    {
        Guides.Clear();
        if (free || _before.Bounds(_moving) is not { } b) return (dx, dy);
        var near = 7 / Zoom; double bestX = near + 1, bestY = near + 1; int sx = 0, sy = 0; (double At, Rect Of)? gx = null, gy = null;
        var box = new Rect(b.X + dx, b.Y + dy, b.W, b.H);
        var seen = new Rect(ToWorld(default), ToWorld(new Point(Bounds.Width, Bounds.Height)));
        foreach (var c in _before.Cards.Values)
        {
            if (_moving.Contains(c.Uid)) continue;
            var o = CanvasLook.Box(c);
            if (!seen.Intersects(o)) continue;
            foreach (var (mine, to) in new[] { (box.X, o.X), (box.Right, o.Right), (box.Center.X, o.Center.X), (box.X, o.Right), (box.Right, o.X) })
                if (Math.Abs(to - mine) < bestX) { bestX = Math.Abs(to - mine); sx = (int)Math.Round(to - mine); gx = (to, o); }
            foreach (var (mine, to) in new[] { (box.Y, o.Y), (box.Bottom, o.Bottom), (box.Center.Y, o.Center.Y), (box.Y, o.Bottom), (box.Bottom, o.Y) })
                if (Math.Abs(to - mine) < bestY) { bestY = Math.Abs(to - mine); sy = (int)Math.Round(to - mine); gy = (to, o); }
        }
        if (bestX > near) { sx = 0; gx = null; }
        if (bestY > near) { sy = 0; gy = null; }
        box = box.Translate(new Vector(sx, sy));
        if (gx is { } x) Guides.Add((new(x.At, Math.Min(box.Y, x.Of.Y)), new(x.At, Math.Max(box.Bottom, x.Of.Bottom))));
        if (gy is { } y) Guides.Add((new(Math.Min(box.X, y.Of.X), y.At), new(Math.Max(box.Right, y.Of.Right), y.At)));
        return (dx + sx, dy + sy);
    }

    // ---- writing ------------------------------------------------------------------------------------------------------------

    TextBox? _editor;
    string? _editCard, _editArrow;
    bool _new;

    public bool Writing => _editor is not null;

    /// <summary>A new card to write on at this place, joined to the card its arrow came from.</summary>
    public void NewText(Point world, string? joinedTo = null)
    {
        var card = new CanvasCard(CanvasBoard.NewUid(), CanvasKind.Text, (int)world.X - 110, (int)world.Y - 28, 220, 56);
        Add(card, null, joinedTo);
        _new = true;
        Edit(card.Uid);
    }

    public void Edit(string uid)
    {
        DropEditor();
        var arrow = _board.Arrows.GetValueOrDefault(uid);
        if (arrow is null && !_board.Cards.ContainsKey(uid)) return;
        var card = arrow is null ? _board.Cards[uid] : null;
        var words = arrow is not null || card!.IsArea;
        _editor = new TextBox
        {
            Text = arrow?.Text ?? card!.Text, AcceptsReturn = !words, TextWrapping = words ? TextWrapping.NoWrap : TextWrapping.Wrap, FontSize = words ? 15 : 14,
            Padding = new(12, 9), CornerRadius = new(14), BorderThickness = new(2), BorderBrush = Brush("BsAccent"), Background = Brush("BsSurface"), ZIndex = 2_000_000, MinHeight = 40,
            PlaceholderText = arrow is not null ? L("Was verbindet die beiden?") : card!.IsArea ? L("Name des Bereichs") : L("Schreib etwas …"),
        };
        if (arrow is not null)
        {
            _editArrow = uid; var at = CanvasLook.At(CurveOf(arrow), 0.5);
            _editor.Width = 220; Canvas.SetLeft(_editor, at.X - 110); Canvas.SetTop(_editor, at.Y - 20);
        }
        else
        {
            _editCard = uid;
            _editor.Width = card!.IsArea ? Math.Min(card.W, 320) : card.W; if (!card.IsArea) _editor.MinHeight = card.H;
            Canvas.SetLeft(_editor, card.X); Canvas.SetTop(_editor, card.Y);
            if (!card.IsArea && _cards.TryGetValue(uid, out var view)) view.Opacity = 0;
        }
        var box = _editor;
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape || (e.Key == Key.Enter && (words || e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta)))) { e.Handled = true; CommitEditor(); Focus(); }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        TreeSafe.OnLeave(box, () => { if (ReferenceEquals(_editor, box) && box.ContextFlyout?.IsOpen != true) CommitEditor(); });
        _world.Children.Add(box);
        if (card is not null) Reveal(uid, toWrite: true);
        Redraw(); SelectionChanged?.Invoke();
        Dispatcher.UIThread.Post(() => { box.Focus(); box.CaretIndex = box.Text?.Length ?? 0; }, DispatcherPriority.Input);
    }

    /// <summary>What was written goes onto the card. A new card on which nothing was written goes away again.</summary>
    public void CommitEditor()
    {
        if (_editor is not { } box) return;
        var text = (box.Text ?? "").Trim('\n', '\r', ' '); var (cardUid, arrowUid, fresh) = (_editCard, _editArrow, _new);
        DropEditor();
        if (arrowUid is not null && _board.Arrows.TryGetValue(arrowUid, out var a)) { if (a.Text != text) Commit(_board.With(a with { Text = text })); }
        else if (cardUid is not null && _board.Cards.TryGetValue(cardUid, out var c))
        {
            if (text.Length == 0 && !c.IsArea && (fresh || c.Text.Length == 0)) { Commit(_board.Without(new HashSet<string> { cardUid })); return; }
            if (c.Text == text) return;
            var before = _board;
            Apply(before.With(c with { Text = text }));
            // the card grows with its words; made larger by hand it stays so
            var h = c.IsArea ? c.H : fresh ? Math.Max(48, NaturalHeight(cardUid)) : Math.Max(c.H, NaturalHeight(cardUid));
            Commit(before, before.With(c with { Text = text, H = h }));
        }
    }

    void DropEditor()
    {
        if (_editor is not { } box) return;
        _editor = null; _new = false;
        if (_editCard is { } uid && _cards.TryGetValue(uid, out var view)) view.Opacity = 1;
        _editCard = _editArrow = null;
        _world.Children.Remove(box);
        Redraw(); SelectionChanged?.Invoke();
    }

    // ---- keys ---------------------------------------------------------------------------------------------------------------

    /// <summary>The keys of the surface while nothing is written; true when it was one of them. Undo, redo and pasting belong to the page.</summary>
    public bool HandleKey(KeyEventArgs e)
    {
        if (Writing) return false;
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        switch (e.Key)
        {
            case Key.Delete or Key.Back when _chosen.Count > 0: DeleteChosen(); return true;
            case Key.Escape when JoinNext is not null: JoinNext = null; return true;
            case Key.Escape when _doing != Doing.Nothing: CancelGesture(); return true;
            case Key.Escape when _chosen.Count > 0: Choose([]); return true;
            case Key.A when ctrl: Choose(_board.Cards.Keys); return true;
            case Key.OemPlus or Key.Add when ctrl: ZoomStep(1.25); return true;
            case Key.OemMinus or Key.Subtract when ctrl: ZoomStep(0.8); return true;
            case Key.D0 or Key.NumPad0 when ctrl: Fit(); return true;
            case Key.Enter or Key.F2 when _chosen.Count == 1:
                var uid = _chosen.First();
                if (_board.Cards.TryGetValue(uid, out var c) && c.Kind is not (CanvasKind.Text or CanvasKind.Area)) Opened?.Invoke(c); else Edit(uid);
                return true;
            case Key.Left or Key.Right or Key.Up or Key.Down:
                var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 50 : 10;
                int dx = e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0, dy = e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0;
                if (_board.Moving(_chosen) is { Count: > 0 } moving) { Commit(_board.Move(moving, dx, dy)); ViewChanged?.Invoke(); }
                else SetView(Zoom, Pan - new Vector(dx, dy) * 4);
                return true;
        }
        return false;
    }

    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (!e.Handled && ReferenceEquals(e.Source, this) && HandleKey(e)) e.Handled = true; }

    // ---- what is drawn --------------------------------------------------------------------------------------------------------

    /// <summary>The fine dots of the ground: they show that it moves and how near one is.</summary>
    sealed class GroundLayer(CanvasSurface s) : Control
    {
        public override void Render(DrawingContext ctx)
        {
            var step = 28.0 * s.Zoom; while (step < 18) step *= 2; while (step > 56) step /= 2;
            var dot = new SolidColorBrush(((ISolidColorBrush)s.Brush("BsMuted")).Color, 0.28); var r = s.Phone ? 0.9 : 1.0;
            for (var x = s.Pan.X % step; x < Bounds.Width + step; x += step)
                for (var y = s.Pan.Y % step; y < Bounds.Height + step; y += step) ctx.DrawEllipse(dot, null, new Point(x, y), r, r);
        }
    }

    /// <summary>The arrows, in the units of the surface (they are moved and zoomed with it).</summary>
    sealed class ArrowLayer(CanvasSurface s) : Control
    {
        public override void Render(DrawingContext ctx) => DrawArrows(ctx, s, s._board, s._chosen, s._editArrow);
    }

    internal static void DrawArrows(DrawingContext ctx, Control host, CanvasBoard board, IReadOnlySet<string>? chosen = null, string? editing = null)
    {
        IBrush Res(string key) => host.TryFindResource(key, host.ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Gray;
        foreach (var a in board.Arrows.Values)
        {
            var c = CanvasLook.Curve(CanvasLook.Box(board.Cards[a.From]), CanvasLook.Box(board.Cards[a.To]));
            var on = chosen?.Contains(a.Uid) == true;
            var color = on ? ((ISolidColorBrush)Res("BsAccent")).Color : CanvasLook.Line(host, a);
            CanvasLook.DrawArrow(ctx, c, color, a.Ends, on ? 3 : 2);
            if (a.Text.Length == 0 || a.Uid == editing) continue;
            var words = new FormattedText(a.Text, Loc.Culture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Medium), 13, Res("BsText")) { MaxTextWidth = 220, TextAlignment = TextAlignment.Center };
            var m = CanvasLook.At(c, 0.5); var box = new Rect(m.X - words.Width / 2 - 8, m.Y - words.Height / 2 - 4, words.Width + 16, words.Height + 8);
            ctx.DrawRectangle(Res("BsBackground"), new Pen(new SolidColorBrush(color, 0.5)), box, 9, 9);
            ctx.DrawText(words, new Point(m.X - words.MaxTextWidth / 2, box.Y + 4));
        }
    }

    /// <summary>What is chosen, its handles, the arrow being pulled: always the same size on the screen.</summary>
    sealed class HandleLayer(CanvasSurface s) : Control
    {
        public override void Render(DrawingContext ctx)
        {
            var accent = s.Brush("BsAccent"); var pen = new Pen(accent, 2);
            foreach (var uid in s._chosen)
                if (s._board.Cards.TryGetValue(uid, out var c) && uid != s._editCard) ctx.DrawRectangle(null, pen, s.ToScreen(CanvasLook.Box(c)).Inflate(3), 16 * s.Zoom, 16 * s.Zoom);
            foreach (var (a, b) in s.Guides) ctx.DrawLine(new Pen(accent, 1, new DashStyle([4, 4], 0)), s.ToScreen(a), s.ToScreen(b));
            if (s.JoinOver is { } over && s._board.Cards.TryGetValue(over, out var to)) ctx.DrawRectangle(null, pen, s.ToScreen(CanvasLook.Box(to)).Inflate(3), 16 * s.Zoom, 16 * s.Zoom);
            if (s.JoinFrom is { } from && s.JoinEnd is { } end && s._board.Cards.TryGetValue(from, out var f))
                CanvasLook.DrawArrow(ctx, CanvasLook.Curve(s.ToScreen(CanvasLook.Box(f)), s.JoinOver is { } o ? s.ToScreen(CanvasLook.Box(s._board.Cards[o])) : new Rect(end, new Size(1, 1))), ((ISolidColorBrush)accent).Color, 1, 2.5);
            if (s.Frame is { } frame) ctx.DrawRectangle(new SolidColorBrush(((ISolidColorBrush)accent).Color, 0.12), new Pen(accent, 1), frame, 4, 4);
            if (s.Writing || s.JoinNext is not null || s._doing is Doing.Move or Doing.Resize or Doing.Join || s.OneChosen() is not { } r) return;
            var ground = s.Brush("BsSurface");
            foreach (var p in new[] { r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight }) ctx.DrawEllipse(ground, pen, p, s.Phone ? 7 : 5, s.Phone ? 7 : 5);
            if (s._board.Cards[s._chosen.First()].IsArea) return;
            foreach (var p in s.JoinPoints(r)) ctx.DrawEllipse(accent, null, p, s.Phone ? 6 : 4.5, s.Phone ? 6 : 4.5);
        }
    }
}
