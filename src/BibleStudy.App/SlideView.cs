using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Styling;
using Avalonia.Threading;
using BibleStudy.Core.Ink;

namespace BibleStudy.App;

/// <summary>One slide of the presentation: verses (each with its number) or a piece of text, or the QR code for the phones.</summary>
public sealed record Slide(string Key, string Title, IReadOnlyList<(int Verse, string Text)> Parts, bool Verses, BookScene.Spec? Scene = null)
{
    /// <summary>Words that shine out: the ones selected in the text of the program.</summary>
    public IReadOnlyList<(int Verse, int Start, int End)> Lit { get; init; } = [];
    public (string Url, string Caption)? Qr { get; init; }

    static string Raised(int n) => string.Concat(n.ToString().Select(c => "⁰¹²³⁴⁵⁶⁷⁸⁹"[c - '0']));

    /// <summary>The text in pieces, the shining ones marked; put together it is the plain text.</summary>
    public IEnumerable<(string Text, bool Lit)> Pieces()
    {
        for (var i = 0; i < Parts.Count; i++)
        {
            var (verse, text) = Parts[i];
            if (Verses && Parts.Count > 1) yield return ((i > 0 ? "  " : "") + Raised(verse) + " ", false);
            var at = 0;
            foreach (var (_, start, end) in Lit.Where(l => l.Verse == verse).OrderBy(l => l.Start))
            {
                var (a, b) = (Math.Clamp(start, at, text.Length), Math.Clamp(end, at, text.Length));
                if (b <= a) continue;
                if (a > at) yield return (text[at..a], false);
                yield return (text[a..b], true);
                at = b;
            }
            if (at < text.Length) yield return (text[at..], false);
        }
    }

    public string Text => string.Concat(Pieces().Select(p => p.Text));
}

/// <summary>What is drawn over the slides, by the speaker or on the screen itself: both views show the same board. Every slide keeps its strokes until the presentation ends.</summary>
public sealed class ShowBoard
{
    public enum Tool { Arrow, Laser, Pen, Marker, Eraser }

    /// <summary>The slides are drawn on as pages 1080 high; across, a place is counted from the middle (so it also fits a window of another shape).</summary>
    public const double Height = 1080;

    public static readonly Color[] Inks = [Color.Parse("#FF5A4D"), Color.Parse("#FFD23F"), Color.Parse("#4CC38A"), Color.Parse("#4DA3FF"), Color.Parse("#FFFFFF"), Color.Parse("#1B1B1F")];

    readonly Dictionary<string, List<InkStroke>> _pages = [];
    List<InkPoint>? _points;
    string _key = "";
    Tool _tool = Tool.Arrow;
    Color _ink = Inks[0];

    public event Action? Drawn;
    /// <summary>Another tool or color was chosen.</summary>
    public event Action? ToolChanged;

    public Point? Laser { get; private set; }
    public Tool Mode { get => _tool; set { if (_tool == value) return; Finish(); _tool = value; Laser = null; ToolChanged?.Invoke(); Drawn?.Invoke(); } }
    public Color Ink { get => _ink; set { _ink = value; if (_tool is not (Tool.Pen or Tool.Marker)) Mode = Tool.Pen; ToolChanged?.Invoke(); } }
    public bool Draws => _tool is Tool.Pen or Tool.Marker or Tool.Eraser;
    public IReadOnlyList<InkStroke> Strokes => _pages.TryGetValue(_key, out var s) ? s : [];
    public InkStroke? Live => _points is { Count: > 0 } p ? Stroke(p) : null;

    /// <summary>Another slide: its own strokes, if there were any.</summary>
    public void Turn(string key) { if (_key == key) return; Finish(); _key = key; Laser = null; Drawn?.Invoke(); }

    InkStroke Stroke(IReadOnlyList<InkPoint> points) => _tool == Tool.Marker ? new(Color.FromArgb(0x66, _ink.R, _ink.G, _ink.B).ToUInt32(), 46, true, points) : new(_ink.ToUInt32(), 9, false, points);

    static InkPoint At(Point p, float pressure = 0.5f) => new((float)p.X, (float)p.Y, pressure);

    public void Down(Point p, float pressure)
    {
        if (_tool == Tool.Laser) Point(p);
        else if (_tool == Tool.Eraser) Erase(p);
        else if (Draws) { _points = [At(p, pressure)]; Drawn?.Invoke(); }
    }

    public void Move(Point p, float pressure, bool pressed)
    {
        if (_tool == Tool.Laser) { Point(p); return; }
        if (!pressed) return;
        if (_tool == Tool.Eraser) { Erase(p); return; }
        if (_points is not { } points) return;
        var last = points[^1];
        if (Math.Abs(p.X - last.X) + Math.Abs(p.Y - last.Y) < 2) return;
        points.Add(At(p, pressure)); Drawn?.Invoke();
    }

    public void Finish()
    {
        if (_points is not { Count: > 0 } points) return;
        var stroke = Stroke(points);
        _points = null;
        if (!_pages.TryGetValue(_key, out var page)) _pages[_key] = page = [];
        page.Add(stroke);
        Drawn?.Invoke();
    }

    public void Point(Point? p) { if (Laser == p) return; Laser = p; Drawn?.Invoke(); }
    void Erase(Point p) { if (_pages.TryGetValue(_key, out var page) && page.RemoveAll(s => InkShape.Touches(s, (float)p.X, (float)p.Y, 16)) > 0) Drawn?.Invoke(); }
    public void Undo() { if (_pages.TryGetValue(_key, out var page) && page.Count > 0) { page.RemoveAt(page.Count - 1); Drawn?.Invoke(); } }
    public void Clear() { _points = null; if (_pages.Remove(_key)) Drawn?.Invoke(); }
}

/// <summary>
/// Draws one slide: the landscape of the book, the plain night or paper, and the words on it, large and calm. Long texts get smaller, so all of
/// it fits. One text fades softly into the next. The screen of the listeners and the small pictures of the speaker's view are the same control,
/// so the speaker sees exactly what the others see (a small one is laid out at 1080 high and shrunk by the view around it).
/// </summary>
public sealed class SlideView : Panel
{
    /// <summary>What lies behind the words.</summary>
    public enum Ground { Scene, Night, Paper }

    readonly FontFamily _font;
    readonly Border _back = new();
    readonly BookScene _scene;
    readonly bool _still;
    readonly Border _dim = new() { Background = new SolidColorBrush(Color.FromArgb(0x38, 6, 8, 14)) };
    readonly Panel _stage = new() { Height = ShowBoard.Height };
    readonly BoardLayer? _ink;
    readonly ShowBoard? _board;
    Control? _page;
    TextBlock? _words;
    Slide? _slide;
    Ground _look = Ground.Scene;
    double _size = 1;

    /// <summary><paramref name="small"/>: a picture in the speaker's view: nothing moves in its landscape, and without a board it changes at once.</summary>
    public SlideView(FontFamily font, ShowBoard? board = null, bool small = false)
    {
        _font = font; _board = board; _still = small && board is null; _scene = new BookScene { Still = small };
        ClipToBounds = true; Background = Brushes.Transparent;
        // the landscape is always the evening one: light letters on it are easy to read
        Children.AddRange([_back, new ThemeVariantScope { RequestedThemeVariant = ThemeVariant.Dark, Child = _scene }, _dim, new Viewbox { Stretch = Stretch.Uniform, Child = _stage }]);
        if (board is not null)
        {
            Children.Add(_ink = new BoardLayer(board));
            void Drawn() => _ink.InvalidateVisual();
            void Tool() => Cursor = board.Mode switch { ShowBoard.Tool.Arrow => null, ShowBoard.Tool.Laser => new Cursor(StandardCursorType.None), _ => new Cursor(StandardCursorType.Cross) };
            AttachedToVisualTree += (_, _) => { board.Drawn += Drawn; board.ToolChanged += Tool; Tool(); };
            DetachedFromVisualTree += (_, _) => { board.Drawn -= Drawn; board.ToolChanged -= Tool; };
        }
        ApplyGround();
        SizeChanged += (_, _) => Fit();
    }

    // ---- the ground and the size ----------------------------------------------------------------------------------------

    public Ground Look { get => _look; set { if (_look == value) return; _look = value; ApplyGround(); Redraw(); } }

    /// <summary>How large the letters are, 1 = normal (0.6 to 1.8).</summary>
    public double LetterSize { get => _size; set { value = Math.Clamp(value, 0.6, 1.8); if (Math.Abs(_size - value) < 0.001) return; _size = value; Redraw(); } }

    bool Paper => _look == Ground.Paper;
    IBrush TextInk => new SolidColorBrush(Color.Parse(Paper ? "#2B2620" : "#F6F1E7"));
    IBrush PlaceInk => new SolidColorBrush(Color.Parse(Paper ? "#8A6A2F" : "#E2C27E"));

    void ApplyGround()
    {
        var spec = _look == Ground.Scene ? _slide?.Scene : null;
        _scene.IsVisible = _dim.IsVisible = spec is not null;
        _scene.Show(spec);
        _back.Background = Paper ? new SolidColorBrush(Color.Parse("#FBF6EA")) : new RadialGradientBrush
        {
            GradientStops = { new GradientStop(Color.Parse("#1A1C22"), 0), new GradientStop(Color.Parse("#0A0B0E"), 1) },
            RadiusX = new RelativeScalar(0.8, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.9, RelativeUnit.Relative),
        };
    }

    // ---- the slide ------------------------------------------------------------------------------------------------------

    public Slide? Current => _slide;

    /// <summary>Shows a slide (null: only the ground). <paramref name="dir"/>: on (+1) or back (−1), for the way it moves in.</summary>
    public void Show(Slide? slide, int dir = 0)
    {
        var old = _slide;
        _slide = slide;
        if (old?.Scene != slide?.Scene) ApplyGround();
        if (slide is null) { _page = null; _words = null; _stage.Children.Clear(); return; }
        if (old is not null && _page is not null && old.Qr is null && slide.Qr is null && old.Title == slide.Title && old.Verses == slide.Verses && old.Parts.SequenceEqual(slide.Parts))
        {
            if (!old.Lit.SequenceEqual(slide.Lit)) FillWords();   // only other words shine: nothing moves
            return;
        }
        Put(MakePage(), dir);
    }

    void Redraw() { if (_slide is not null) Put(MakePage(), 0); }

    void FillWords()
    {
        if (_words is null || _slide is null) return;
        _words.Inlines!.Clear();
        var lit = new SolidColorBrush(Color.Parse(Paper ? "#F2D27A" : "#E2B64A"));
        foreach (var (text, on) in _slide.Pieces())
            _words.Inlines.Add(on ? new Run(text) { Background = lit, Foreground = new SolidColorBrush(Color.Parse("#1F1A12")) } : new Run(text));
    }

    Control MakePage()
    {
        var slide = _slide!;
        StackPanel page;
        if (slide.Qr is { } qr)
        {
            // the whole of it is scaled to the screen, so that no part of the code is ever cut off
            _words = null;
            page = new StackPanel
            {
                Spacing = 28, Margin = new(60), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = qr.Caption, FontSize = 44, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Foreground = PlaceInk, FontFamily = _font, TextWrapping = TextWrapping.Wrap, MaxWidth = 1400 },
                    new Border { Background = Brushes.White, CornerRadius = new(18), Padding = new(16), HorizontalAlignment = HorizontalAlignment.Center, Child = new QrView { Size = 720, Width = 720, Height = 720, Text = qr.Url } },
                    new TextBlock { Text = qr.Url, FontSize = 34, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Foreground = TextInk },
                },
            };
        }
        else
        {
            // laid out on a page as high as 1080 and as wide as the screen asks for; the whole page shrinks to the screen: short verses stay
            // large, long passages still fit
            var text = _words = new TextBlock { FontFamily = _font, FontSize = 66 * _size, LineHeight = 98 * _size, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = TextInk };
            FillWords();
            var title = new TextBlock { Text = slide.Title, FontFamily = _font, FontSize = 38 * Math.Sqrt(_size), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = PlaceInk, IsVisible = slide.Title.Length > 0, LetterSpacing = 0.6 };
            var line = new Border { Width = 84, Height = 3, CornerRadius = new(2), Background = PlaceInk, Opacity = 0.8, HorizontalAlignment = HorizontalAlignment.Center, IsVisible = title.IsVisible };
            page = new StackPanel { Spacing = 34, Margin = new(60, 50), VerticalAlignment = VerticalAlignment.Center };
            page.Children.AddRange(slide.Verses ? [text, line, title] : [title, line, text]);
            if (!Paper) text.Effect = title.Effect = new DropShadowEffect { BlurRadius = 18, OffsetX = 0, OffsetY = 2, Color = Colors.Black, Opacity = 0.55 };
        }
        return new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = page, Margin = new(30) };
    }

    void Put(Control page, int dir)
    {
        var old = _page;
        _page = page;
        Fit();
        // (whatever still fades from an earlier change goes at once: quick steps must not pile up)
        foreach (var c in _stage.Children.Where(c => c != old).ToList()) _stage.Children.Remove(c);
        _stage.Children.Add(page);
        if (_still || !Motion.Enabled() || old is null) { if (old is not null) _stage.Children.Remove(old); return; }
        var way = Motion.A(46) * dir;
        static Transitions Soft(double ms) =>
        [
            new DoubleTransition { Property = OpacityProperty, Duration = Motion.D(ms), Easing = new CubicEaseInOut() },
            new TransformOperationsTransition { Property = RenderTransformProperty, Duration = Motion.D(ms * 1.3), Easing = new CubicEaseOut() },
        ];
        static ITransform Shift(double x) => TransformOperations.Parse(FormattableString.Invariant($"translateX({x}px)"));
        page.Opacity = 0; page.RenderTransform = Shift(way);
        old.Transitions = Soft(260);
        old.Opacity = 0; old.RenderTransform = Shift(-way);
        // the new words come when the old ones are almost gone: two texts over each other cannot be read
        DispatcherTimer.RunOnce(() => { page.Transitions = Soft(420); page.Opacity = 1; page.RenderTransform = Shift(0); }, Motion.Ms(170));
        DispatcherTimer.RunOnce(() => _stage.Children.Remove(old), Motion.Ms(400));
    }

    /// <summary>The page of the words is as wide as the screen is for its height (a phone held upright gets a narrow one, so its letters stay large).</summary>
    void Fit()
    {
        var wide = ShowBoard.Height * (Bounds is { Width: > 0, Height: > 0 } b ? b.Width / b.Height : 16 / 9.0);
        _stage.Width = wide;
        if (_slide?.Qr is null && _page is Viewbox { Child: StackPanel page }) page.Width = Math.Clamp(wide, 720, 1800);
    }

    // ---- pointing and drawing -------------------------------------------------------------------------------------------

    IPointer? _drawing;

    Point OnBoard(PointerEventArgs e)
    {
        var p = e.GetPosition(this); var scale = ShowBoard.Height / Math.Max(1, Bounds.Height);
        return new((p.X - Bounds.Width / 2) * scale, p.Y * scale);
    }

    static float Pressure(PointerEventArgs e, Visual v) => e.Pointer.Type == PointerType.Pen && e.GetCurrentPoint(v).Properties.Pressure is > 0 and var p ? p : 0.5f;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_board is not { } b || b.Mode == ShowBoard.Tool.Arrow || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || _drawing is not null) return;
        _drawing = e.Pointer; e.Pointer.Capture(this); e.Handled = true;
        e.PreventGestureRecognition();
        b.Down(OnBoard(e), Pressure(e, this));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_board is not { } b || b.Mode == ShowBoard.Tool.Arrow || (_drawing is not null && _drawing != e.Pointer)) return;
        b.Move(OnBoard(e), Pressure(e, this), _drawing is not null);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drawing != e.Pointer) return;
        e.Handled = true; e.Pointer.Capture(null);
        LetGo(e.Pointer);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); if (_drawing == e.Pointer) LetGo(e.Pointer); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); if (_drawing is null) _board?.Point(null); }

    void LetGo(IPointer p)
    {
        _drawing = null;
        _board?.Finish();
        if (p.Type == PointerType.Touch) _board?.Point(null);   // (a finger that is lifted points at nothing)
    }

    /// <summary>The strokes and the red point.</summary>
    sealed class BoardLayer : Control
    {
        readonly ShowBoard _board;
        readonly Dictionary<InkStroke, Geometry> _shapes = new(ReferenceEqualityComparer.Instance);
        public BoardLayer(ShowBoard board) { _board = board; IsHitTestVisible = false; }

        static StreamGeometry ShapeOf(InkStroke s)
        {
            var g = new StreamGeometry();
            using var c = g.Open();
            c.SetFillRule(FillRule.NonZero);
            foreach (var p in InkShape.Polygons(s))
            {
                c.BeginFigure(new Point(p[0].X, p[0].Y), true);
                for (var i = 1; i < p.Length; i++) c.LineTo(new Point(p[i].X, p[i].Y));
                c.EndFigure(true);
            }
            return g;
        }

        public override void Render(DrawingContext dc)
        {
            var scale = Bounds.Height / ShowBoard.Height;
            if (scale <= 0) return;
            using var _ = dc.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(Bounds.Width / 2, 0));
            foreach (var s in _board.Strokes)
            {
                if (!_shapes.TryGetValue(s, out var shape)) { if (_shapes.Count > 400) _shapes.Clear(); _shapes[s] = shape = ShapeOf(s); }
                dc.DrawGeometry(new SolidColorBrush(Color.FromUInt32(s.Color)), null, shape);
            }
            if (_board.Live is { } live) dc.DrawGeometry(new SolidColorBrush(Color.FromUInt32(live.Color)), null, ShapeOf(live));
            if (_board.Laser is { } at)
            {
                var red = Color.Parse("#FF2A1F");
                var glow = new RadialGradientBrush { GradientStops = { new GradientStop(Color.FromArgb(0xB0, red.R, red.G, red.B), 0), new GradientStop(Color.FromArgb(0, red.R, red.G, red.B), 1) } };
                dc.DrawEllipse(glow, null, at, 34, 34);
                dc.DrawEllipse(new SolidColorBrush(red), null, at, 11, 11);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xE0, 255, 235, 230)), null, at, 4.5, 4.5);
            }
        }
    }
}
