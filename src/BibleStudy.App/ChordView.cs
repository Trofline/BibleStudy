using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BibleStudy.Core.Import;

namespace BibleStudy.App;

/// <summary>
/// All books on a circle (in Bible order, the arc as long as the book has references), a band between two books for the references that run
/// between them. Hovering a book lights up its bands, a click on a book or a band asks for the verses behind it.
/// </summary>
sealed class ChordView : Control
{
    /// <summary>A book was chosen, or two (a second click, or a click on their band); nothing: the choice was taken back.</summary>
    public event Action<string?, string?>? Picked;
    public event Action<string>? Hint;

    IReadOnlyList<(string Id, string Name)> _books = [];
    IReadOnlyDictionary<(string A, string B), int> _pairs = new Dictionary<(string, string), int>();
    readonly Dictionary<string, (double Start, double End)> _arcs = [];
    readonly BookFocus _focus = new();

    public ChordView() => ClipToBounds = true;

    public void SetData(IReadOnlyList<(string Id, string Name)> books, IReadOnlyDictionary<(string A, string B), int> pairs)
    {
        _books = books; _pairs = pairs;
        InvalidateVisual();
    }

    /// <summary>Lights up what the list of verses shows.</summary>
    public void Choose(string? first, string? second) { _focus.Choose(first, second); InvalidateVisual(); }

    static string Abbreviation(string id) => BookData.ShortName(id, MainWindow.BookNameLanguage) ?? id;

    IBrush Res(string key, IBrush fallback) => this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : fallback;

    double Radius => Math.Max(16, Math.Min(Bounds.Width, Bounds.Height) / 2 - (Math.Min(Bounds.Width, Bounds.Height) < 420 ? 40 : 56));   // a phone: a little less room for the names, more for the circle
    Point Center => new(Bounds.Width / 2, Bounds.Height / 2);
    Point OnCircle(double angle, double r) => new(Center.X + Math.Cos(angle) * r, Center.Y + Math.Sin(angle) * r);

    void Layout()
    {
        _arcs.Clear();
        var total = new Dictionary<string, double>();
        foreach (var ((a, b), w) in _pairs) { total[a] = total.GetValueOrDefault(a) + w; total[b] = total.GetValueOrDefault(b) + w; }
        var used = _books.Where(b => total.ContainsKey(b.Id)).ToList();
        if (used.Count == 0) return;
        // a mix of "every book equal" and "by number of references": the small books stay visible and the big ones still look big
        var weights = used.Select(b => 0.35 / used.Count + 0.65 * total[b.Id] / total.Values.Sum()).ToList();
        var sum = weights.Sum();
        const double gap = 0.012;
        var span = Math.PI * 2 - gap * used.Count;
        var angle = -Math.PI / 2;
        for (var i = 0; i < used.Count; i++)
        {
            var len = span * weights[i] / sum;
            _arcs[used[i].Id] = (angle, angle + len);
            angle += len + gap;
        }
    }

    public override void Render(DrawingContext dc)
    {
        dc.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));   // the pointer is only felt where something is drawn: names, bands and the ground have a rim to hit
        var text = Res("BsText", Brushes.White);
        var muted = Res("BsMuted", Brushes.Gray);
        Layout();
        if (_arcs.Count == 0)
        {
            dc.DrawText(new FormattedText(L("Keine Verweise in dieser Stärke."), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 14, muted), new Point(24, 20));
            return;
        }
        var r = Radius;
        foreach (var (pair, w) in _pairs.OrderBy(p => p.Value))
        {
            if (!_arcs.TryGetValue(pair.A, out var a) || !_arcs.TryGetValue(pair.B, out var b)) continue;
            var lit = _focus.Lit(pair.A, pair.B);
            var (from, c1, c2, to) = Band(a, b, r);
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(from, false);
                ctx.CubicBezierTo(c1, c2, to);
                ctx.EndFigure(false);
            }
            var own = _focus.Hover ?? _focus.First;   // the bands of a book take the colors of the books they lead to
            var color = HomeView.ColorOf(own == pair.A ? pair.B : pair.A);
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(color, lit ? (_focus.Anything ? 0.7 : 0.22) : 0.03), Width(w)), g);
        }
        foreach (var book in _books)
        {
            if (!_arcs.TryGetValue(book.Id, out var arc)) continue;
            var active = _focus.Active(book.Id);
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(OnCircle(arc.Start, r), false);
                var steps = Math.Max(2, (int)((arc.End - arc.Start) * 40));
                for (var s = 1; s <= steps; s++) ctx.LineTo(OnCircle(arc.Start + (arc.End - arc.Start) * s / steps, r));
                ctx.EndFigure(false);
            }
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(HomeView.ColorOf(book.Id)), active ? 10 : 6), g);
        }
        // The names: beside the circle, pointing outward (left of it on the left side, right of it on the right side), so that none lies
        // over the ring. A name that would cover one already written is left out (on a phone "Rev Gen Exod Lev Num" stood in one blot);
        // the long books are written first, the one under the finger always.
        var font = r < 150 ? 9.5 : 11;
        var placed = new List<Rect>();
        foreach (var (id, arc) in _arcs.OrderByDescending(a => _focus.Active(a.Key)).ThenByDescending(a => a.Value.End - a.Value.Start))
        {
            var active = _focus.Active(id);
            if (arc.End - arc.Start < 0.035 && !active) continue;
            var f = new FormattedText(Abbreviation(id), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, active ? FontWeight.SemiBold : FontWeight.Normal), font, active ? text : muted);
            var mid = (arc.Start + arc.End) / 2;
            var p = OnCircle(mid, r + 9);
            var cos = Math.Cos(mid); var sin = Math.Sin(mid);
            // left or right of the point by the side of the circle; at the top and the bottom centered and above or below
            var x = Math.Abs(cos) < 0.25 ? p.X - f.Width / 2 : cos > 0 ? p.X : p.X - f.Width;
            var y = Math.Abs(cos) < 0.25 ? (sin < 0 ? p.Y - f.Height : p.Y) : p.Y - f.Height / 2;
            x = Math.Clamp(x, 2, Math.Max(2, Bounds.Width - f.Width - 2));
            y = Math.Clamp(y, 0, Math.Max(0, Bounds.Height - f.Height));
            var box = new Rect(x - 1, y, f.Width + 2, f.Height);
            if (!active && placed.Any(b => b.Intersects(box))) continue;
            placed.Add(box);
            dc.DrawText(f, new Point(x, y));
        }
    }

    string? BookAt(Point p)
    {
        var d = p - Center;
        var dist = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        if (dist < Radius - 14 || dist > Radius + 30) return null;
        var angle = Math.Atan2(d.Y, d.X);
        if (angle < -Math.PI / 2) angle += Math.PI * 2;
        foreach (var (id, arc) in _arcs) if (angle >= arc.Start && angle <= arc.End) return id;
        return null;
    }

    (Point From, Point C1, Point C2, Point To) Band((double Start, double End) a, (double Start, double End) b, double r)
    {
        double x = (a.Start + a.End) / 2, y = (b.Start + b.End) / 2;
        return (OnCircle(x, r - 4), OnCircle(x, r * 0.25), OnCircle(y, r * 0.25), OnCircle(y, r - 4));
    }

    double Width(int references) => 0.6 + 7 * Math.Sqrt((double)references / Math.Max(1, _pairs.Values.DefaultIfEmpty(1).Max()));

    /// <summary>The band at a point; where many cross, the nearest. While a book is chosen, only its own bands (the others are nearly invisible).</summary>
    (string A, string B)? BandAt(Point p, double reach)
    {
        var r = Radius;
        if (((Vector)(p - Center)).Length > r - 10) return null;
        (string, string)? best = null; var nearest = double.MaxValue;
        foreach (var (pair, w) in _pairs)
        {
            if (_focus.First is { } own && own != pair.A && own != pair.B || !_arcs.TryGetValue(pair.A, out var a) || !_arcs.TryGetValue(pair.B, out var b)) continue;
            var (from, c1, c2, to) = Band(a, b, r);
            var d = Math.Max(0, BookFocus.Distance(p, from, c1, c2, to) - Width(w) / 2);
            if (d <= reach && d < nearest) { nearest = d; best = pair; }
        }
        return best;
    }

    string Name(string id) => _books.First(b => b.Id == id).Name;

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        var book = BookAt(p);
        var band = book is null ? BandAt(p, 4) : null;
        if (!_focus.Point(book, band)) return;
        Cursor = book is null && band is null ? null : new Cursor(StandardCursorType.Hand);
        if (band is { } b) Hint?.Invoke(L("{0} ↔ {1}: {2} Verweise", Name(b.A), Name(b.B), _pairs[b]));
        else if (book is null) Hint?.Invoke("");
        else
        {
            var total = _pairs.Where(p => p.Key.A == book || p.Key.B == book).Sum(p => p.Value);
            Hint?.Invoke(L("{0}: {1} Verweise zu anderen Büchern", _books.First(b => b.Id == book).Name, total));
        }
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e) { _focus.Point(null, null); Hint?.Invoke(""); InvalidateVisual(); }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        var p = e.GetPosition(this);
        (string? First, string? Second) now;
        if (BookAt(p) is { } book) now = _focus.Click(book, (a, b) => _pairs.ContainsKey((a, b)) || _pairs.ContainsKey((b, a)));
        else if (BandAt(p, e.Pointer.Type == PointerType.Touch ? 12 : 4) is { } band) now = _focus.Click(band);
        else return;
        if (e.Pointer.Type == PointerType.Touch) _focus.Point(null, null);   // a finger does not hover: what was chosen stays lit
        InvalidateVisual();
        Picked?.Invoke(now.First, now.Second);
    }
}
