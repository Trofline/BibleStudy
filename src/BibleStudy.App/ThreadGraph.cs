using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using BibleStudy.Core.Models;
using SkiaSharp;

namespace BibleStudy.App;

/// <summary>
/// Threads beside the text (design after trekhleb.dev/bible-cross-references, MIT): every cross reference of the visible verses
/// is one fine bezier thread from its verse to the place it points to on a spine that holds the whole Bible, book by book.
/// Threads take the color of the genre they land in. Hover highlights, a click on a thread jumps there, a click on a book lists its references.
/// </summary>
public sealed class ThreadGraph : Control
{
    public sealed record Anchor(double Y, int Verse, IReadOnlyList<CrossRef> Refs);

    public event Action<CrossRef>? Jump;
    public event Action<string, IReadOnlyList<CrossRef>, Point>? Picked;
    public event Action? BuildRequested;

    int? _selectedVerse;

    /// <summary>The clicked verse: its threads stand out, the others fade, so one verse can be followed through the graph.</summary>
    public int? SelectedVerse
    {
        get => _selectedVerse;
        set { if (_selectedVerse == value) return; _selectedVerse = value; InvalidateVisual(); }
    }

    public const double GraphWidth = 360;
    const double BarWidth = 8, Margin = 6;
    /// <summary>Where the threads end and the book bar begins; a narrow pane (a phone) keeps only a short place for the book names.</summary>
    double Gutter => Math.Max(40, Bounds.Width - (Bounds.Width < 220 ? 40 : 124));
    static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#9a9890"));
    static readonly IBrush Text = new SolidColorBrush(Color.Parse("#ecebe6"));

    readonly record struct Thread(double Y, double TargetY, int Genre, double Weight, CrossRef Ref, int BookIndex, int Verse);
    sealed record Segment(int Book, double Top, double Bottom, int Genre);

    CrossRefGraph? _graph;
    int _chapterNode = -1;
    IReadOnlyList<Anchor> _anchors = [];
    Func<string, string> _name = s => s;
    readonly List<Thread> _threads = [];
    readonly List<Segment> _segments = [];
    double _builtHeight = -1;
    int _hoverThread = -1, _hoverBook = -1;
    bool _dirty = true;
    // the spine and its labels only change with the height, the graph or the names, not while the text scrolls
    CrossRefGraph? _segmentsFor;
    Func<string, string>? _labelsFor;
    double _labelsWidth = -1;
    readonly Dictionary<(int Book, bool Hot), (string Name, FormattedText Text)> _labels = [];
    static readonly IImmutableSolidColorBrush[] SegmentBrushes = [.. Enumerable.Range(0, 20).Select(i => new ImmutableSolidColorBrush(ArcRenderer.GenreColor(i / 2), i % 2 == 0 ? 1 : 0.72))];

    public void SetData(CrossRefGraph? graph, int chapterNode, IReadOnlyList<Anchor> anchors, Func<string, string> bookName)
    {
        // (bookName is a new delegate at every call: equal when it is the same method of the same window)
        if (!ReferenceEquals(graph, _graph) || chapterNode != _chapterNode || !Equals(bookName, _name)) _spine.InvalidateVisual();
        _graph = graph; _chapterNode = chapterNode; _anchors = anchors; _name = bookName; _dirty = true;
        InvalidateVisual();
    }

    // the spine (the books as colored bars, their names, the mark of this chapter) lies over the threads as a layer of its own: it stays as
    // it is while the text scrolls, only the threads are drawn again (laying out its sixty-odd names in every frame was 80 % of the garbage
    // that was left, measured on Elias' PC)
    readonly SpineLayer _spine;

    public ThreadGraph()
    {
        _spine = new SpineLayer(this) { IsHitTestVisible = false };
        VisualChildren.Add(_spine);
    }

    protected override Size MeasureOverride(Size availableSize) { _spine.Measure(availableSize); return new(GraphWidth, 0); }

    protected override Size ArrangeOverride(Size finalSize) { _spine.Arrange(new Rect(finalSize)); return finalSize; }

    double YOf(double verse) => Margin + verse / _graph!.Links!.VerseCount * (Bounds.Height - 2 * Margin);

    void Build()
    {
        _dirty = false;
        _threads.Clear(); _hoverThread = -1; _hoverBook = -1;
        var links = _graph?.Links;
        if (links is null || Bounds.Height < 60) { _segments.Clear(); _builtHeight = -1; return; }
        var g = _graph!;
        if (_builtHeight != Bounds.Height || !ReferenceEquals(_segmentsFor, g))
        {
            _builtHeight = Bounds.Height; _segmentsFor = g;   // (the spine is drawn again by itself: its size changed, or SetData asked for it)
            _segments.Clear(); _labels.Clear();
            for (var b = 0; b < g.Books.Count; b++)
            {
                var first = g.BookStart(b); var last = first + g.Books[b].Chapters - 1;
                _segments.Add(new Segment(b, YOf(links.ChapterStart(first)), YOf(links.ChapterStart(last) + links.ChapterVerseCount(last)), Math.Min(9, (int)BookCategories.Of(g.Books[b].Book))));
            }
        }
        foreach (var anchor in _anchors)
            foreach (var r in anchor.Refs)
            {
                var node = g.Index(r.Target.Book, r.Target.Chapter);
                if (node < 0) continue;
                var mid = (links.IndexOf(node, r.Target.Verse) + links.IndexOf(node, Math.Max(r.Target.Verse, r.EndVerse)) + 1) / 2.0;
                _threads.Add(new Thread(anchor.Y, YOf(mid), links.VerseGenre[links.IndexOf(node, r.Target.Verse)], ArcRenderer.VoteWeight(r.Score), r, g.BookIndexOf(node), anchor.Verse));
            }
    }

    Point Bezier(double y, double ty, double s)
    {
        var bend = Gutter * 0.55; double u = 1 - s;
        return new Point(3 * u * s * s * (Gutter - bend) + 3 * u * u * s * bend + s * s * s * (Gutter + 2), u * u * u * y + 3 * u * u * s * y + 3 * u * s * s * ty + s * s * s * ty);
    }

    public override void Render(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        if (_graph?.Links is null)
        {
            var hint = new FormattedText(L("Querverweis-Daten laden ▸"), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 13, Muted);
            hint.MaxTextWidth = Math.Max(40, Bounds.Width - 12);
            dc.DrawText(hint, new Point(Bounds.Width < 220 ? 6 : 24, 24));
            return;
        }
        if (_dirty || Math.Abs(_builtHeight - Bounds.Height) > 0.5) Build();

        var focus = _selectedVerse is int sv && _threads.Any(t => t.Verse == sv) ? _selectedVerse : null;   // nothing fades for a verse without threads
        var hasEmphasis = _hoverThread >= 0 || _hoverBook >= 0 || focus is not null;
        var barLeft = Gutter + 2;
        // every thread is one stroke of its own (where threads cross or meet their colors add up, as before), drawn straight with Skia:
        // a geometry, a pen and two brushes per thread and frame (hundreds of threads, in every frame while the text scrolls) made about
        // 100 MB of garbage a second, and its collections were the short freezes while scrolling (measured on Elias' PC, Psalm 119)
        var lines = new ThreadLine[_threads.Count];
        var n = 0;
        for (var pass = 0; pass < 2; pass++)
            for (var i = 0; i < _threads.Count; i++)
            {
                var t = _threads[i];
                var hot = i == _hoverThread || t.BookIndex == _hoverBook || (focus is int fv && t.Verse == fv);
                if (hot != (pass == 1)) continue; // emphasized threads on top
                var color = ArcRenderer.GenreColor(t.Genre);
                var alpha = hot ? 0.95 : hasEmphasis ? 0.04 + 0.06 * t.Weight : 0.18 + 0.5 * t.Weight;
                lines[n++] = new ThreadLine((float)t.Y, (float)t.TargetY, new Color((byte)Math.Round(color.A * Math.Clamp(alpha, 0, 1)), color.R, color.G, color.B), hot ? 1.6f : 1f);
            }
        if (n > 0) dc.Custom(new ThreadLines(new Rect(Bounds.Size), lines, (float)(Gutter * 0.55), (float)Gutter, (float)barLeft));

    }

    void RenderSpine(DrawingContext dc)
    {
        if (_graph?.Links is null) return;
        if (_dirty || Math.Abs(_builtHeight - Bounds.Height) > 0.5) Build();
        if (_segments.Count == 0) return;
        var barLeft = Gutter + 2;
        var labelX = barLeft + BarWidth + 5;
        foreach (var s in _segments)
            dc.DrawRectangle(SegmentBrushes[s.Genre * 2 + (s.Book % 2 == 0 ? 0 : 1)], null, new Rect(barLeft, s.Top, BarWidth, Math.Max(0.5, s.Bottom - s.Top)));
        if (!Equals(_labelsFor, _name) || _labelsWidth != Bounds.Width) { _labels.Clear(); _labelsFor = _name; _labelsWidth = Bounds.Width; }
        // the book being read keeps its name even where its piece of the column is short (a phone, where the column ends above the bar)
        var reading = _chapterNode >= 0 ? _graph!.BookIndexOf(_chapterNode) : -1;
        foreach (var s in _segments)
        {
            var hot = s.Book == _hoverBook;
            if (s.Bottom - s.Top < 10 && !hot && s.Book != reading) continue;
            var full = _name(_graph!.Books[s.Book].Book);
            if (!_labels.TryGetValue((s.Book, hot), out var cached) || cached.Name != full)
            {
                var made = new FormattedText(full, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 10, hot ? Text : Muted);
                if (made.Width > Bounds.Width - labelX - 2) made = new FormattedText(full.Length > 4 ? full[..3] + "." : full, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 10, hot ? Text : Muted);
                _labels[(s.Book, hot)] = cached = (full, made);
            }
            var label = cached.Text;
            dc.DrawText(label, new Point(labelX, (s.Top + s.Bottom) / 2 - label.Height / 2));
        }
        if (_chapterNode >= 0)
        {
            var links = _graph!.Links!;
            double top = YOf(links.ChapterStart(_chapterNode)) - 2, bottom = Math.Max(YOf(links.ChapterStart(_chapterNode) + links.ChapterVerseCount(_chapterNode)) + 2, top + 4), mid = (top + bottom) / 2;
            dc.DrawRectangle(Text, null, new Rect(barLeft - 3, top, 2, bottom - top));
            var arrow = new StreamGeometry();
            using (var ctx = arrow.Open()) { ctx.BeginFigure(new Point(barLeft - 3, mid - 4), true); ctx.LineTo(new Point(barLeft - 8, mid)); ctx.LineTo(new Point(barLeft - 3, mid + 4)); ctx.EndFigure(true); }
            dc.DrawGeometry(Text, null, arrow);
        }
    }

    sealed class SpineLayer(ThreadGraph owner) : Control
    {
        public override void Render(DrawingContext dc) => owner.RenderSpine(dc);
    }

    int HitThread(Point p)
    {
        var best = -1; var bestDistance = 4.5;
        for (var i = 0; i < _threads.Count; i++)
        {
            var t = _threads[i];
            var previous = Bezier(t.Y, t.TargetY, 0);
            for (var k = 1; k <= 14; k++)
            {
                var next = Bezier(t.Y, t.TargetY, k / 14.0);
                var d = DistanceToSegment(p, previous, next);
                if (d < bestDistance) { bestDistance = d; best = i; }
                previous = next;
            }
        }
        return best;
    }

    int HitBook(Point p)
    {
        if (p.X < Gutter) return -1;
        foreach (var s in _segments) if (p.Y >= s.Top - 1 && p.Y <= Math.Max(s.Bottom, s.Top + 3) + 1 && _threads.Any(t => t.BookIndex == s.Book)) return s.Book;
        return -1;
    }

    static double DistanceToSegment(Point p, Point a, Point b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, len2 = dx * dx + dy * dy;
        var t = len2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
        double px = a.X + t * dx - p.X, py = a.Y + t * dy - p.Y;
        return Math.Sqrt(px * px + py * py);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_graph?.Links is null) return;
        var p = e.GetPosition(this);
        var book = HitBook(p);
        var thread = book >= 0 ? -1 : HitThread(p);
        if (thread == _hoverThread && book == _hoverBook) return;
        if (book != _hoverBook) _spine.InvalidateVisual();
        _hoverThread = thread; _hoverBook = book;
        Cursor = thread >= 0 || book >= 0 ? new Cursor(StandardCursorType.Hand) : null;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        if (_hoverBook >= 0) _spine.InvalidateVisual();
        _hoverThread = -1; _hoverBook = -1;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (_graph?.Links is null) { BuildRequested?.Invoke(); return; }
        var p = e.GetPosition(this);
        if (HitBook(p) is var b and >= 0)
        {
            Picked?.Invoke(L("{0} · Verweise aus den sichtbaren Versen", _name(_graph.Books[b].Book)), _threads.Where(t => t.BookIndex == b).Select(t => t.Ref).ToList(), p);
            return;
        }
        if (HitThread(p) is var i and >= 0) Jump?.Invoke(_threads[i].Ref);
    }

    readonly record struct ThreadLine(float Y, float TargetY, Color Color, float Width);

    /// <summary>All threads of one frame in one go: each a cubic curve from its verse to the spine, plus its small tick at the spine.</summary>
    sealed class ThreadLines(Rect bounds, ThreadLine[] lines, float bend, float gutter, float barLeft) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point p) => false;
        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature) { RenderPlain(context); return; }
            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;
            using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Butt };
            using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
            using var path = new SKPath();
            // a thread of one pixel at one pixel per point is drawn as a hairline: the same picture (measured: no pixel off by more than 3 of
            // 255), but the graphics card draws it on a much faster path than a stroke of width 1 (hundreds of them in every scroll frame
            // cost the render thread a whole refresh at 280 Hz). With more pixels per point (phones, scaled screens) a hairline would be thinner.
            var m = canvas.TotalMatrix;
            var hairline = Math.Abs(m.ScaleX - 1) < 0.01f && Math.Abs(m.ScaleY - 1) < 0.01f && Math.Abs(m.SkewX) < 0.001f && Math.Abs(m.SkewY) < 0.001f;
            foreach (var l in lines)
            {
                if (l.Color.A == 0) continue;
                var c = new SKColor(l.Color.R, l.Color.G, l.Color.B, l.Color.A);
                path.Rewind();
                path.MoveTo(0, l.Y);
                path.CubicTo(bend, l.Y, gutter - bend, l.TargetY, barLeft, l.TargetY);
                stroke.Color = c; stroke.StrokeWidth = hairline && l.Width <= 1 ? 0 : l.Width;
                canvas.DrawPath(path, stroke);
                fill.Color = c;
                canvas.DrawRect(SKRect.Create(barLeft - 4, l.TargetY - 0.5f, 4, 1), fill);
            }
        }

        /// <summary>Without Skia (never on the platforms this runs on): the curves as short straight pieces.</summary>
        void RenderPlain(ImmediateDrawingContext context)
        {
            const int pieces = 16;
            foreach (var l in lines)
            {
                var pen = new ImmutablePen(new ImmutableSolidColorBrush(l.Color), l.Width);
                var previous = new Point(0, l.Y);
                for (var k = 1; k <= pieces; k++)
                {
                    double s = k / (double)pieces, u = 1 - s;
                    var next = new Point(3 * u * u * s * bend + 3 * u * s * s * (gutter - bend) + s * s * s * barLeft, (u * u * u + 3 * u * u * s) * l.Y + (3 * u * s * s + s * s * s) * l.TargetY);
                    context.DrawLine(pen, previous, next);
                    previous = next;
                }
                context.FillRectangle(new ImmutableSolidColorBrush(l.Color), new Rect(barLeft - 4, l.TargetY - 0.5, 4, 1));
            }
        }
    }
}
