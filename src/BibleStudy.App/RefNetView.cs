using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The references between the testaments as ribbons: Old Testament books on the left, New Testament books on the right, a ribbon for each pair,
/// the thicker the more cross references run between the two. Hovering a book lights up its ribbons, a click on a book or a ribbon asks for the verses behind it.
/// </summary>
sealed class RefNetView : Control
{
    /// <summary>A book was chosen, or two (a second click, or a click on their ribbon); nothing: the choice was taken back.</summary>
    public event Action<string?, string?>? Picked;
    public event Action<string>? Hint;

    IReadOnlyList<(string Id, string Name)> _ot = [], _nt = [];
    IReadOnlyDictionary<(string Nt, string Ot), int> _count = new Dictionary<(string, string), int>();
    readonly BookFocus _focus = new();
    const double Top = 12, LabelWidth = 150;

    public RefNetView() => ClipToBounds = true;

    public void SetData(IReadOnlyList<(string Id, string Name)> ot, IReadOnlyList<(string Id, string Name)> nt, IReadOnlyDictionary<(string Nt, string Ot), int> count)
    {
        _ot = ot; _nt = nt; _count = count;
        InvalidateVisual();
    }

    /// <summary>Lights up what the list of verses shows.</summary>
    public void Choose(string? first, string? second) { _focus.Choose(first, second); InvalidateVisual(); }

    double RowHeight(int n) => (Bounds.Height - Top * 2) / Math.Max(1, n);

    /// <summary>
    /// The size of the book names and how wide their column is. On a phone 39 books stand on a few hundred points: with the font of a
    /// computer the names lay on top of each other ("Genesis Exodus" in one blot) and the two columns of 150 left no room for the ribbons.
    /// The names get as small as a row is high (not under 7), and every second one is left out when even that does not fit.
    /// </summary>
    (double Font, double X0, double X1, int Every) Metrics()
    {
        var row = Math.Min(RowHeight(_ot.Count), RowHeight(_nt.Count));
        var font = Math.Clamp(row * 0.95, 7, 11.5);
        var every = row * 2 < font * 1.05 ? 3 : row < font * 1.05 ? 2 : 1;
        var widest = _ot.Concat(_nt).Select(b => Measure(b.Name, font)).DefaultIfEmpty(0).Max();
        var label = Math.Min(LabelWidth, Math.Min(widest + 12, Math.Max(60, Bounds.Width * 0.3)));
        return (font, label + 10, Bounds.Width - label - 10, every);
    }

    static double Measure(string text, double font) =>
        new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, font, Brushes.White).Width;
    double YOt(int i) => Top + (i + 0.5) * RowHeight(_ot.Count);
    double YNt(int j) => Top + (j + 0.5) * RowHeight(_nt.Count);

    IBrush Res(string key, IBrush fallback) => this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : fallback;

    public override void Render(DrawingContext dc)
    {
        dc.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));   // the pointer is only felt where something is drawn: names, bands and the ground have a rim to hit
        var text = Res("BsText", Brushes.White);
        var muted = Res("BsMuted", Brushes.Gray);
        var (font, x0, x1, every) = Metrics();
        if (_count.Count == 0 || x1 <= x0 + 40)
        {
            dc.DrawText(new FormattedText(L("Keine Verweise in dieser Stärke."), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 14, muted), new Point(24, 20));
            return;
        }
        var max = _count.Values.Max();
        var otIndex = _ot.Select((b, i) => (b.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var ntIndex = _nt.Select((b, i) => (b.Id, i)).ToDictionary(x => x.Id, x => x.i);

        // ribbons: the weak ones first, so that strong ribbons lie on top
        foreach (var (pair, n) in _count.OrderBy(p => p.Value))
        {
            if (!otIndex.TryGetValue(pair.Ot, out var i) || !ntIndex.TryGetValue(pair.Nt, out var j)) continue;
            var lit = _focus.Lit(pair.Ot, pair.Nt);
            var color = HomeView.ColorOf(pair.Ot);
            var width = Width(n, max);
            var a = new Point(x0, YOt(i)); var b = new Point(x1, YNt(j));
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(a, false);
                var mid = (x0 + x1) / 2;
                ctx.CubicBezierTo(new Point(mid, a.Y), new Point(mid, b.Y), b);
                ctx.EndFigure(false);
            }
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(color, lit ? (_focus.Anything ? 0.85 : 0.45) : 0.06), width), g);
        }

        void Labels(IReadOnlyList<(string Id, string Name)> list, bool left)
        {
            for (var i = 0; i < list.Count; i++)
            {
                var y = left ? YOt(i) : YNt(i);
                var active = _focus.Active(list[i].Id);
                if (i % every == 0 || active)
                {
                    var f = new FormattedText(list[i].Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, active ? FontWeight.SemiBold : FontWeight.Normal), font, active ? text : muted)
                        { MaxTextWidth = Math.Max(20, x0 - 12), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };   // a long name on a narrow phone ends with dots, not at the edge
                    dc.DrawText(f, new Point(left ? x0 - 10 - f.Width : x1 + 10, y - f.Height / 2));
                }
                dc.DrawEllipse(new SolidColorBrush(HomeView.ColorOf(list[i].Id)), null, new Point(left ? x0 - 3 : x1 + 3, y), active ? 4 : 2.5, active ? 4 : 2.5);
            }
        }
        Labels(_ot, true); Labels(_nt, false);
    }

    string? BookAt(Point p)
    {
        var (_, x0, x1, _) = Metrics();
        if (p.X < x0 + 6) { var h = RowHeight(_ot.Count); var i = (int)((p.Y - Top) / h); return i >= 0 && i < _ot.Count ? _ot[i].Id : null; }
        if (p.X > x1 - 6) { var h = RowHeight(_nt.Count); var j = (int)((p.Y - Top) / h); return j >= 0 && j < _nt.Count ? _nt[j].Id : null; }
        return null;
    }

    static double Width(int references, int max) => 0.6 + 9.0 * Math.Sqrt((double)references / max);

    /// <summary>The ribbon at a point; where many cross, the nearest. While a book is chosen, only its own ribbons.</summary>
    (string Nt, string Ot)? RibbonAt(Point p, double reach)
    {
        var (_, x0, x1, _) = Metrics();
        if (_count.Count == 0 || p.X < x0 || p.X > x1) return null;
        var otIndex = _ot.Select((b, i) => (b.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var ntIndex = _nt.Select((b, i) => (b.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var max = _count.Values.Max(); var mid = (x0 + x1) / 2;
        (string, string)? best = null; var nearest = double.MaxValue;
        foreach (var (pair, n) in _count)
        {
            if (_focus.First is { } own && own != pair.Ot && own != pair.Nt || !otIndex.TryGetValue(pair.Ot, out var i) || !ntIndex.TryGetValue(pair.Nt, out var j)) continue;
            var d = Math.Max(0, BookFocus.Distance(p, new(x0, YOt(i)), new(mid, YOt(i)), new(mid, YNt(j)), new(x1, YNt(j))) - Width(n, max) / 2);
            if (d <= reach && d < nearest) { nearest = d; best = pair; }
        }
        return best;
    }

    string Name(string id) => _ot.Concat(_nt).First(b => b.Id == id).Name;

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        var book = BookAt(p);
        var ribbon = book is null ? RibbonAt(p, 4) : null;
        if (!_focus.Point(book, ribbon)) return;
        Cursor = book is null && ribbon is null ? null : new Cursor(StandardCursorType.Hand);
        if (ribbon is { } r) Hint?.Invoke(L("{0} ↔ {1}: {2} Verweise", Name(r.Nt), Name(r.Ot), _count[r]));
        else if (book is null) Hint?.Invoke("");
        else
        {
            var total = _count.Where(c => c.Key.Ot == book || c.Key.Nt == book).Sum(c => c.Value);
            Hint?.Invoke(L("{0}: {1} Verweise zum anderen Testament", (_ot.Concat(_nt).First(b => b.Id == book)).Name, total));
        }
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e) { _focus.Point(null, null); Hint?.Invoke(""); InvalidateVisual(); }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        var p = e.GetPosition(this);
        (string? First, string? Second) now;
        if (BookAt(p) is { } book) now = _focus.Click(book, (a, b) => _count.ContainsKey((a, b)) || _count.ContainsKey((b, a)));
        else if (RibbonAt(p, e.Pointer.Type == PointerType.Touch ? 12 : 4) is { } ribbon) now = _focus.Click(ribbon);
        else return;
        if (e.Pointer.Type == PointerType.Touch) _focus.Point(null, null);   // a finger does not hover: what was chosen stays lit
        InvalidateVisual();
        Picked?.Invoke(now.First, now.Second);
    }
}
