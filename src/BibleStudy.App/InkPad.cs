using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Ink;

namespace BibleStudy.App;

/// <summary>
/// The paper one writes on, with a pen, a finger or the mouse. A pen writes wider where it is pressed, and once a pen has been seen the hand
/// resting on the glass writes nothing. The paper is always light, as paper is, also in the dark look.
/// </summary>
public sealed class InkPaper : Panel
{
    public enum Tool { Pen, Marker, Eraser }

    public static readonly Color PaperColor = Color.Parse("#FFFDF7");
    const float LineStep = 34;

    /// <summary>The strokes that are done: kept as one picture, so a full page costs nothing while the next stroke is drawn.</summary>
    sealed class Done : Control
    {
        readonly Dictionary<InkStroke, Geometry> _shapes = new(ReferenceEqualityComparer.Instance);
        public InkPaper Paper = null!;

        public override void Render(DrawingContext dc)
        {
            var (scale, at) = Paper.Fit();
            var size = Paper.PaperSize;
            using var _ = dc.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(at.X, at.Y));
            dc.DrawRectangle(new SolidColorBrush(PaperColor), null, new Rect(size), 10 / scale, 10 / scale);
            using var clip = dc.PushClip(new RoundedRect(new Rect(size), 10 / scale));
            if (Paper.Ruled)
            {
                var pen = new Pen(new SolidColorBrush(Color.Parse("#C9D6E6")), 1);
                for (var y = LineStep * 1.5; y < size.Height; y += LineStep) dc.DrawLine(pen, new(0, y), new(size.Width, y));
            }
            foreach (var gone in _shapes.Keys.Except(Paper._strokes, ReferenceEqualityComparer.Instance).Cast<InkStroke>().ToList()) _shapes.Remove(gone);
            foreach (var s in Paper._strokes)
            {
                if (!_shapes.TryGetValue(s, out var shape)) _shapes[s] = shape = ShapeOf(s);
                dc.DrawGeometry(new SolidColorBrush(Color.FromUInt32(s.Color)), null, shape);
            }
        }
    }

    /// <summary>The stroke that is being drawn.</summary>
    sealed class Live : Control
    {
        public InkPaper Paper = null!;

        public override void Render(DrawingContext dc)
        {
            if (Paper._points is not { Count: > 0 } points) return;
            var (scale, at) = Paper.Fit();
            using var _ = dc.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(at.X, at.Y));
            using var clip = dc.PushClip(new Rect(Paper.PaperSize));
            var s = Paper.Stroke(points);
            dc.DrawGeometry(new SolidColorBrush(Color.FromUInt32(s.Color)), null, ShapeOf(s));
        }
    }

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

    readonly Done _done; readonly Live _live;
    List<InkStroke> _strokes = [];
    readonly Stack<List<InkStroke>> _undo = new(), _redo = new();
    List<InkPoint>? _points;
    IPointer? _pointer;
    bool _penSeen, _erasing, _ruled;
    List<InkStroke>? _beforeErase;
    Size _paper;

    public Tool Mode { get; set; } = Tool.Pen;
    public Color Ink { get; set; } = Color.Parse("#1B2A41");
    /// <summary>How wide the pen writes; the marker is six times as wide.</summary>
    public double Thickness { get; set; } = 3;
    public bool Ruled { get => _ruled; set { _ruled = value; _done.InvalidateVisual(); Changed?.Invoke(); } }
    public bool IsEmpty => _strokes.Count == 0;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public event Action? Changed;

    public InkPaper(InkDrawing? open)
    {
        Background = Brushes.Transparent; ClipToBounds = true; Cursor = new Cursor(StandardCursorType.Cross);
        _done = new Done { Paper = this };
        _live = new Live { Paper = this, IsHitTestVisible = false };
        // (the picture is kept by a panel around it: a cached control does not notice a change of its own drawing, only one inside it)
        Children.Add(new Panel { IsHitTestVisible = false, CacheMode = new BitmapCache { SnapsToDevicePixels = true }, Children = { _done } }); Children.Add(_live);
        if (open is not null) { _paper = new(open.Width, open.Height); _strokes = [.. open.Strokes]; _ruled = open.Ruled; }
        SizeChanged += (_, e) =>
        {
            // a new page is as large as the room there is at first; turned or made smaller later, the whole of it is shown smaller
            if ((_paper.Width < 1 || (IsEmpty && _undo.Count == 0 && open is null)) && e.NewSize.Width > 40 && e.NewSize.Height > 40) _paper = e.NewSize;
            _done.InvalidateVisual(); _live.InvalidateVisual();
        };
    }

    Size PaperSize => _paper.Width < 1 ? new Size(Math.Max(1, Bounds.Width), Math.Max(1, Bounds.Height)) : _paper;

    (double Scale, Point At) Fit()
    {
        var p = PaperSize;
        var scale = Math.Max(0.01, Math.Min(Bounds.Width / p.Width, Bounds.Height / p.Height));
        return (scale, new Point((Bounds.Width - p.Width * scale) / 2, (Bounds.Height - p.Height * scale) / 2));
    }

    public InkDrawing Drawing() => new((float)PaperSize.Width, (float)PaperSize.Height, Ruled, [.. _strokes]);

    InkStroke Stroke(IReadOnlyList<InkPoint> points)
    {
        var marker = Mode == Tool.Marker;
        return new(marker ? Color.FromArgb(0x70, Ink.R, Ink.G, Ink.B).ToUInt32() : Ink.ToUInt32(), (float)(marker ? Thickness * 6 : Thickness), marker, points);
    }

    // ---- writing --------------------------------------------------------------------------------------------------------

    InkPoint At(PointerPoint p)
    {
        var (scale, at) = Fit();
        var pressure = p.Pointer.Type == PointerType.Pen && p.Properties.Pressure > 0 ? p.Properties.Pressure : 0.5f;
        return new((float)((p.Position.X - at.X) / scale), (float)((p.Position.Y - at.Y) / scale), pressure);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetCurrentPoint(this);
        if (e.Pointer.Type == PointerType.Pen)
        {
            // the hand came down before the pen: what it began to write goes
            if (!_penSeen && _points is not null) { _points = null; _pointer = null; _live.InvalidateVisual(); }
            _penSeen = true;
        }
        else if (_penSeen && e.Pointer.Type == PointerType.Touch) { e.Handled = true; return; }
        if (_pointer is not null || (e.Pointer.Type == PointerType.Mouse && !p.Properties.IsLeftButtonPressed)) return;
        _pointer = e.Pointer; e.Pointer.Capture(this); e.Handled = true;
        e.PreventGestureRecognition();
        _erasing = Mode == Tool.Eraser || p.Properties.IsEraser;
        if (_erasing) { _beforeErase = [.. _strokes]; Erase(At(p)); }
        else { _points = [At(p)]; _live.InvalidateVisual(); }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer != _pointer) return;
        e.Handled = true;
        foreach (var raw in e.GetIntermediatePoints(this))
        {
            var p = At(raw);
            if (_erasing) { Erase(p); continue; }
            if (_points is not { } points) return;
            var last = points[^1];
            // (points closer than that only make a line tremble)
            if ((p.X - last.X) * (p.X - last.X) + (p.Y - last.Y) * (p.Y - last.Y) >= 1.2f) points.Add(p);
        }
        if (!_erasing) _live.InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer != _pointer) return;
        e.Handled = true;
        End();
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (e.Pointer == _pointer) End();
    }

    void End()
    {
        _pointer = null;
        if (_erasing)
        {
            _erasing = false;
            if (_beforeErase is { } before && before.Count != _strokes.Count) Did(before);
            _beforeErase = null;
            return;
        }
        if (_points is not { Count: > 0 } points) return;
        _points = null;
        var old = _strokes;
        _strokes = [.. old, Stroke(points)];
        Did(old);
        _live.InvalidateVisual();
    }

    void Erase(InkPoint p)
    {
        if (_strokes.RemoveAll(s => InkShape.Touches(s, p.X, p.Y, 8)) > 0) _done.InvalidateVisual();
    }

    // ---- back and forth -------------------------------------------------------------------------------------------------

    void Did(List<InkStroke> before) { _undo.Push([.. before]); _redo.Clear(); _done.InvalidateVisual(); Changed?.Invoke(); }

    public void Undo() => Step(_undo, _redo);
    public void Redo() => Step(_redo, _undo);
    public void Clear() { if (IsEmpty) return; var before = _strokes; _strokes = []; Did(before); }

    void Step(Stack<List<InkStroke>> from, Stack<List<InkStroke>> to)
    {
        if (from.Count == 0 || _pointer is not null) return;
        to.Push(_strokes); _strokes = from.Pop();
        _done.InvalidateVisual(); Changed?.Invoke();
    }

    // ---- as a picture ---------------------------------------------------------------------------------------------------

    /// <summary>The written part of the page as a PNG that can be opened and written on again; null for an empty page.</summary>
    public static byte[]? ToPng(InkDrawing drawing)
    {
        if (drawing.Written() is not { } area) return null;
        var scale = Math.Min(2f, 1600f / Math.Max(area.Width, area.Height));
        var info = new SkiaSharp.SKImageInfo(Math.Max(1, (int)(area.Width * scale)), Math.Max(1, (int)(area.Height * scale)));
        using var bitmap = new SkiaSharp.SKBitmap(info);
        using (var canvas = new SkiaSharp.SKCanvas(bitmap))
        {
            canvas.Clear(new SkiaSharp.SKColor(PaperColor.ToUInt32()));
            canvas.Scale(scale); canvas.Translate(-area.X, -area.Y);
            using var paint = new SkiaSharp.SKPaint { IsAntialias = true, Style = SkiaSharp.SKPaintStyle.Stroke, StrokeWidth = 1, Color = SkiaSharp.SKColor.Parse("#C9D6E6") };
            if (drawing.Ruled) for (var y = LineStep * 1.5f; y < drawing.Height; y += LineStep) canvas.DrawLine(0, y, drawing.Width, y, paint);
            paint.Style = SkiaSharp.SKPaintStyle.Fill;
            foreach (var s in drawing.Strokes)
            {
                using var path = new SkiaSharp.SKPath { FillType = SkiaSharp.SKPathFillType.Winding };
                foreach (var p in InkShape.Polygons(s)) path.AddPoly([.. p.Select(q => new SkiaSharp.SKPoint(q.X, q.Y))], true);
                paint.Color = new SkiaSharp.SKColor(s.Color);
                canvas.DrawPath(path, paint);
            }
        }
        using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return drawing.IntoPng(data.ToArray());
    }
}

/// <summary>The window around the paper: the tools below it, "Fertig" gives the page back (<see cref="ShowDialog{T}"/> of an <see cref="InkDrawing"/>; null: nothing changes).</summary>
public sealed class InkPad : Window
{
    static readonly string[] Inks = ["#1B2A41", "#2457A6", "#C0392B", "#2E7D4F", "#E0A526"];

    public InkPaper Paper { get; }

    public InkPad(string title, InkDrawing? open, bool phone)
    {
        Title = title;
        Width = 980; Height = 700; MinWidth = 480; MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(BackgroundProperty, this.GetResourceObservable("BsBackground"));
        Paper = new InkPaper(open) { Margin = new(phone ? 8 : 16, phone ? 8 : 16, phone ? 8 : 16, 8) };

        var tools = new WrapPanel { ItemSpacing = 6, LineSpacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
        Button Tool(string icon, string tip, Action act)
        {
            var b = new Button { Classes = { "seg" }, Width = 44, Height = 40, Padding = new(0), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Content = new Icon { Data = Geometry.Parse(icon), IconSize = 18 } };
            ToolTip.SetTip(b, tip); Avalonia.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => act();
            tools.Children.Add(b);
            return b;
        }
        Button? pen = null, marker = null, eraser = null;
        pen = Tool("M12 20h9 M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z", L("Stift"), () => Mode(InkPaper.Tool.Pen));
        marker = Tool("M9 11l-6 6v3h9l3-3 M22 12l-4.6 4.6a2 2 0 0 1-2.8 0l-5.2-5.2a2 2 0 0 1 0-2.8L14 4", L("Textmarker"), () => Mode(InkPaper.Tool.Marker));
        eraser = Tool("M20 20H8l-5-5a2 2 0 0 1 0-2.8L12.2 3a2 2 0 0 1 2.8 0l5.5 5.5a2 2 0 0 1 0 2.8L12 20 M7.5 8l8 8", L("Radierer: nimmt ganze Striche weg"), () => Mode(InkPaper.Tool.Eraser));
        void Mode(InkPaper.Tool t)
        {
            Paper.Mode = t;
            pen!.Classes.Set("active", t == InkPaper.Tool.Pen); marker!.Classes.Set("active", t == InkPaper.Tool.Marker); eraser!.Classes.Set("active", t == InkPaper.Tool.Eraser);
        }

        var dots = new List<(Border Ring, Color Color)>();
        foreach (var hex in Inks)
        {
            var color = Color.Parse(hex);
            var ring = new Border { Width = 32, Height = 32, CornerRadius = new(16), BorderThickness = new(2), Padding = new(3), Child = new Border { CornerRadius = new(12), Background = new SolidColorBrush(color) } };
            var b = new Button { Classes = { "ghost" }, Width = 40, Height = 40, Padding = new(0), Content = ring, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
            Avalonia.Automation.AutomationProperties.SetName(b, L("Farbe") + " " + (dots.Count + 1));
            b.Click += (_, _) => { Pick(color); if (Paper.Mode == InkPaper.Tool.Eraser) Mode(InkPaper.Tool.Pen); };
            dots.Add((ring, color));
            tools.Children.Add(b);
        }
        void Pick(Color c)
        {
            Paper.Ink = c;
            foreach (var (ring, color) in dots)
                if (color == c) ring.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsAccent")); else ring.BorderBrush = Brushes.Transparent;
        }

        var sizes = new List<(Button Button, double Size)>();
        foreach (var (size, tip) in new[] { (2d, L("Dünn")), (3.4, L("Mittel")), (6, L("Dick")) })
        {
            var dot = new Border { Width = size * 2.2 + 2, Height = size * 2.2 + 2, CornerRadius = new(10) };
            dot.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsText"));
            var b = new Button { Classes = { "seg" }, Width = 40, Height = 40, Padding = new(0), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Content = dot };
            ToolTip.SetTip(b, tip); Avalonia.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => Size(size);
            sizes.Add((b, size)); tools.Children.Add(b);
        }
        void Size(double s) { Paper.Thickness = s; foreach (var (b, size) in sizes) b.Classes.Set("active", size == s); }

        var undo = Tool("M9 14L4 9l5-5 M4 9h10a6 6 0 0 1 0 12h-3", L("Rückgängig"), () => Paper.Undo());
        var redo = Tool("M15 14l5-5-5-5 M20 9H10a6 6 0 0 0 0 12h3", L("Wiederholen"), () => Paper.Redo());
        var lines = Tool("M4 6h16 M4 12h16 M4 18h16", L("Linien auf dem Papier"), () => Paper.Ruled = !Paper.Ruled);
        var clear = Tool("M3 6h18 M8 6V4h8v2 M6 6l1 15h10l1-15", L("Alles löschen"), () => Paper.Clear());

        var cancel = new Button { Content = L("Abbrechen"), MinHeight = 40, VerticalContentAlignment = VerticalAlignment.Center };
        var ok = new Button { Content = L("Fertig"), Classes = { "primary" }, MinHeight = 40, VerticalContentAlignment = VerticalAlignment.Center };
        var decided = false;
        cancel.Click += (_, _) => { decided = true; Close(null); };
        ok.Click += (_, _) => { decided = true; Close(Paper.Drawing()); };
        // the X of the window and the back key of the phone keep what was written: only "Abbrechen" throws it away
        Closing += (_, e) =>
        {
            if (decided || !Paper.CanUndo || e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown or WindowCloseReason.OwnerWindowClosing) return;
            decided = true; e.Cancel = true;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Close(Paper.Drawing()));
        };
        var ends = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Children = { cancel, ok } };

        void Refresh() { undo.IsEnabled = Paper.CanUndo; redo.IsEnabled = Paper.CanRedo; clear.IsEnabled = !Paper.IsEmpty; lines.Classes.Set("active", Paper.Ruled); }
        Paper.Changed += Refresh;
        Mode(InkPaper.Tool.Pen); Pick(Color.Parse(Inks[0])); Size(3.4); Refresh();

        Control bar;
        if (phone) bar = new StackPanel { Spacing = 10, Margin = new(8, 4, 8, 12), Children = { tools, ends } };
        else
        {
            DockPanel.SetDock(ends, Dock.Right);
            tools.HorizontalAlignment = HorizontalAlignment.Left;
            bar = new DockPanel { Margin = new(16, 4, 16, 14), Children = { ends, tools } };
        }
        DockPanel.SetDock(bar, Dock.Bottom);
        Content = new DockPanel { Children = { bar, Paper } };

        AddHandler(KeyDownEvent, (_, e) =>
        {
            var command = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
            if (command && e.Key == Key.Z) { if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) Paper.Redo(); else Paper.Undo(); }
            else if (command && e.Key == Key.Y) Paper.Redo();
            else if (e.Key == Key.Escape && Paper is { CanUndo: false, CanRedo: false }) Close(null);   // (with something written only the button closes: nothing is lost by a key)
            else return;
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }
}
