using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// The line from Adam to Jesus as one long tree, from the top down: a golden thread through every person, their wives and other children beside
/// it, two threads where Matthew and Luke go separate ways. Tapping someone lights the way from Adam over this person to Jesus; a light can run
/// down the whole thread.
/// </summary>
public sealed class LineageCanvas : Control
{
    /// <summary>Someone was tapped: the person of the line, and the wife or child beside it (else null).</summary>
    public event Action<LineagePerson, LineageKin?>? Tapped;

    sealed record Node(LineagePerson Person, Rect Box, int Row);
    sealed record Beside(LineagePerson Of, LineageKin Kin, Rect Box);
    sealed record Thread(Node From, Node To, StreamGeometry Shape, Point A, Point B);

    readonly IReadOnlyList<LineagePerson> _people;
    readonly List<Node> _nodes = [];
    readonly Dictionary<string, Node> _byId = [];
    readonly List<Beside> _beside = [];
    readonly List<(Point From, Point To, string Of)> _twigs = [];
    readonly List<Thread> _threads = [];
    readonly List<(string Text, double Y)> _ages = [];
    HashSet<string>? _lit;            // the persons on the chosen way; null = everyone
    string? _chosen, _hover;
    double _light = double.MaxValue;  // how far down (y) the running light has come
    double _wide;
    Rect _seen;

    public LineageCanvas(IReadOnlyList<LineagePerson> people)
    {
        _people = people;
        this.OnPress((_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || At(e.GetPosition(this)) is not { } hit) return;
            Choose(hit.Person, hit.Kin); Tapped?.Invoke(hit.Person, hit.Kin);
        });
        PointerMoved += (_, e) =>
        {
            var id = e.Pointer.Type == PointerType.Mouse && At(e.GetPosition(this)) is { } hit ? hit.Kin?.Id ?? hit.Person.Id : null;
            if (id == _hover) return;
            _hover = id; Cursor = id is null ? Cursor.Default : new Cursor(StandardCursorType.Hand); InvalidateVisual();
        };
        PointerExited += (_, _) => { if (_hover is not null) { _hover = null; InvalidateVisual(); } };
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        EffectiveViewportChanged += (_, e) => { _seen = e.EffectiveViewport; InvalidateVisual(); };   // only what is in sight is drawn
    }

    public string? Chosen => _chosen;

    /// <summary>Lights the way over a person (null: the whole line).</summary>
    public void Choose(LineagePerson? person, LineageKin? kin = null)
    {
        _chosen = kin?.Id ?? person?.Id;
        _lit = person is null ? null : Lineage.Through(_people, person.Id);
        _light = double.MaxValue;
        InvalidateVisual();
    }

    /// <summary>The running light: everything above <paramref name="y"/> shines, the rest waits in the dark.</summary>
    public void LightTo(double y) { _light = y; InvalidateVisual(); }

    /// <summary>Where a person stands (the middle of the name).</summary>
    public Point? PlaceOf(string id) => _byId.TryGetValue(id, out var n) ? n.Box.Center : null;

    /// <summary>The person of the main line whose name the light has reached last.</summary>
    public LineagePerson? ReachedAt(double y) => _nodes.LastOrDefault(n => n.Box.Top <= y)?.Person;

    // ---- where everyone stands ----------------------------------------------------------------------------------------

    protected override Size MeasureOverride(Size available)
    {
        var wide = double.IsFinite(available.Width) ? available.Width : 760;
        if (Math.Abs(wide - _wide) > 0.5 || _nodes.Count == 0) Place(wide);
        return new Size(wide, _nodes[^1].Box.Bottom + 70);
    }

    static FormattedText Words(string text, double size, IBrush brush, FontWeight weight = FontWeight.SemiBold, bool serif = false) => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(serif ? (FontFamily)Application.Current!.FindResource("UiSerif")! : FontFamily.Default, FontStyle.Normal, weight), size, brush);

    void Place(double wide)
    {
        _wide = wide; _nodes.Clear(); _byId.Clear(); _beside.Clear(); _twigs.Clear(); _threads.Clear(); _ages.Clear();
        var narrow = wide < 560; var mid = wide / 2; const double h = 38;
        var lane = Math.Min(wide * 0.25, 190);
        double y = 24; var row = 0;
        // the persons after David and after Zerubbabel stand in two lanes: they are placed together, each lane spread over the same height
        for (var i = 0; i < _people.Count;)
        {
            var p = _people[i];
            if (p.Age.Length > 0) { y += _ages.Count == 0 ? 0 : 30; _ages.Add((p.Age, y)); y += 46; }
            var left = new List<LineagePerson>(); var right = new List<LineagePerson>(); var j = i;
            if (p.Lane is LineageLane.Matthew or LineageLane.Kings)
            {
                while (j < _people.Count && _people[j].Lane is LineageLane.Matthew or LineageLane.Kings) left.Add(_people[j++]);
                while (j < _people.Count && _people[j].Lane == LineageLane.Luke) right.Add(_people[j++]);
                y += 26;   // the names of the two lanes stand here
                var rows = Math.Max(left.Count, right.Count); var step = 56.0; var whole = (rows - 1) * step;
                foreach (var (list, x) in new[] { (left, mid - lane), (right, mid + lane) })
                    for (var k = 0; k < list.Count; k++) Add(list[k], x, y + (list.Count == 1 ? 0 : whole * k / (list.Count - 1)), row + k);
                y += whole + h + 34; row += rows; i = j;
                continue;
            }
            // one after the other, swinging a little like a river
            var swing = p.Kin.Count == 0 ? Math.Sin(row * 0.9) * Math.Min(46, wide * 0.09) : 0;
            Add(p, mid + swing, y, row);
            y += _nodes[^1].Box.Height + (p.Kin.Count > 0 ? 14 : 26);
            if (p.Kin.Count > 0) y = Family(p, mid, y, narrow) + 20;
            row++; i++;
        }
        foreach (var n in _nodes)
            foreach (var f in n.Person.Fathers) Thread_(_byId[f], n);
        // Jesus is the son of Mary: her thread runs to him too
        if (_byId.TryGetValue("jesus", out var son) && _beside.FirstOrDefault(b => b.Kin.Id == "mary") is { } mary)
            Thread_(new Node(mary.Of, mary.Box, son.Row - 1), son);

        void Add(LineagePerson p, double x, double top, int r)
        {
            var w = Math.Max(p.Id is "adam" or "jesus" ? 120 : 84, Words(p.Name, Size(p), Brushes.Black, serif: true).Width + 34);
            var height = p.Id is "adam" or "jesus" ? h + 12 : h;
            var n = new Node(p, new Rect(x - w / 2, top, w, height), r);
            _nodes.Add(n); _byId[p.Id] = n;
        }
        void Thread_(Node a, Node b)
        {
            var from = new Point(a.Box.Center.X, a.Box.Bottom); var to = new Point(b.Box.Center.X, b.Box.Top); var bend = Math.Max(14, (to.Y - from.Y) * 0.5);
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(from, false); c.CubicBezierTo(from + new Vector(0, bend), to - new Vector(0, bend), to); c.EndFigure(false); }
            _threads.Add(new Thread(a, b, g, from, to));
        }
    }

    static double Size(LineagePerson p) => p.Id is "adam" or "jesus" ? 21 : p.Id is "noah" or "abraham" or "david" ? 18 : 15.5;

    /// <summary>The family of a person left and right of the thread, in rows; returns where it ends.</summary>
    double Family(LineagePerson p, double mid, double top, bool narrow)
    {
        const double h = 27, gapX = 6, gapY = 7; var free = 22.0; var room = Math.Min(mid - free - 12, narrow ? 190 : 330);
        double[] y = [top, top]; double[] x = [0, 0]; var bottom = top + h;
        for (var i = 0; i < p.Kin.Count; i++)
        {
            var kin = p.Kin[i]; var side = i % 2;
            var w = Words(kin.Name, 12.5, Brushes.Black).Width + (kin.Kind == KinKind.Wife ? 34 : 20);
            if (x[side] > 0 && x[side] + w > room) { x[side] = 0; y[side] += h + gapY; }
            var left = side == 0 ? mid - free - x[side] - w : mid + free + x[side];
            var box = new Rect(left, y[side], w, h);
            _beside.Add(new Beside(p, kin, box));
            if (x[side] == 0) _twigs.Add((new Point(mid, y[side] - 4), new Point(side == 0 ? box.Right : box.Left, box.Center.Y), p.Id));
            x[side] += w + gapX; bottom = Math.Max(bottom, box.Bottom);
        }
        return bottom;
    }

    (LineagePerson Person, LineageKin? Kin)? At(Point p)
    {
        if (_beside.FirstOrDefault(b => b.Box.Inflate(4).Contains(p)) is { } k) return (k.Of, k.Kin);
        return _nodes.FirstOrDefault(n => n.Box.Inflate(new Thickness(8, 4)).Contains(p)) is { } hit ? (hit.Person, null) : null;
    }

    // ---- the picture --------------------------------------------------------------------------------------------------

    Color Res(string key) => this.TryFindResource(key, ActualThemeVariant, out var v) && v is ISolidColorBrush b ? b.Color : Colors.Gray;

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (_nodes.Count == 0) return;
        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        Color text = Res("BsText"), muted = Res("BsMuted"), ground = Res("BsSurface"), border = Res("BsBorder"), page = Res("BsBackground");
        var gold = Color.Parse(dark ? "#F2C063" : "#C98A1B"); var luke = Color.Parse(dark ? "#7FC4E8" : "#2C7FB0");
        var seen = _seen.Height > 0 ? _seen.Inflate(new Thickness(0, 120)) : new Rect(Bounds.Size);
        bool Seen(double top, double bottom) => bottom >= seen.Top && top <= seen.Bottom;
        bool On(string id, double y) => (_lit is null || _lit.Contains(id)) && y <= _light;
        Color Hue(LineagePerson p) => p.Lane == LineageLane.Luke ? luke : gold;

        foreach (var (from, to, of) in _twigs)
        {
            if (!Seen(from.Y, to.Y)) continue;
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(from, false); c.QuadraticBezierTo(new Point(from.X + (to.X - from.X) * 0.35, to.Y), to); c.EndFigure(false); }
            context.DrawGeometry(null, new ImmutablePen(new ImmutableSolidColorBrush(muted, On(of, from.Y) ? 0.55 : 0.2), 1.2, null, PenLineCap.Round), g);
        }

        // the threads: a wide glow, then the bright line; where the light is running, only as far as it has come
        foreach (var t in _threads)
        {
            if (!Seen(t.A.Y, t.B.Y)) continue;
            var on = _lit is null || (_lit.Contains(t.From.Person.Id) && _lit.Contains(t.To.Person.Id));
            var hue = t.To.Person.Lane == LineageLane.Luke || t.From.Person.Lane == LineageLane.Luke ? luke : gold;
            context.DrawGeometry(null, new ImmutablePen(new ImmutableSolidColorBrush(muted, 0.28), 1.6, null, PenLineCap.Round), t.Shape);
            if (!on || t.A.Y > _light) continue;
            var cut = _light < t.B.Y ? context.PushClip(new Rect(0, t.A.Y - 8, Bounds.Width, _light - t.A.Y + 8)) : default(DrawingContext.PushedState?);
            var strong = _chosen is not null || _light < double.MaxValue;
            context.DrawGeometry(null, new ImmutablePen(new ImmutableSolidColorBrush(hue, strong ? 0.16 : 0.08), 13, null, PenLineCap.Round), t.Shape);
            context.DrawGeometry(null, new ImmutablePen(new ImmutableSolidColorBrush(hue, strong ? 0.30 : 0.16), 6.5, null, PenLineCap.Round), t.Shape);
            context.DrawGeometry(null, new ImmutablePen(new ImmutableSolidColorBrush(hue), 2.4, null, PenLineCap.Round), t.Shape);
            if (cut is { } c) c.Dispose();
        }

        foreach (var (age, y) in _ages)
        {
            if (!Seen(y, y + 30)) continue;
            var t = Words(age.ToUpper(Loc.Culture), 11.5, new ImmutableSolidColorBrush(muted)); t.SetFontWeight(FontWeight.SemiBold);
            var x = (Bounds.Width - t.Width) / 2;
            context.DrawRectangle(new ImmutableSolidColorBrush(page), null, new RoundedRect(new Rect(x - 12, y - 5, t.Width + 24, 24), 12));   // the thread goes on behind it
            context.DrawText(t, new Point(x, y));
            var line = new ImmutablePen(new ImmutableSolidColorBrush(border), 1);
            context.DrawLine(line, new Point(Math.Max(12, x - 90), y + 7), new Point(x - 14, y + 7)); context.DrawLine(line, new Point(x + t.Width + 14, y + 7), new Point(Math.Min(Bounds.Width - 12, x + t.Width + 90), y + 7));
        }
        // whose list the two lanes are
        foreach (var (first, name) in new[] { ("solomon", L("Matthäus 1")), ("nathan", L("Lukas 3")), ("abiud", L("Matthäus 1")), ("rhesa", L("Lukas 3")) })
            if (_byId.TryGetValue(first, out var n) && Seen(n.Box.Top - 30, n.Box.Top))
            {
                var t = Words(name, 11.5, new ImmutableSolidColorBrush(Hue(n.Person)));
                var x = first is "solomon" or "abiud" ? n.Box.Center.X - 14 - t.Width : n.Box.Center.X + 14;   // on the outer side of the thread
                context.DrawText(t, new Point(Math.Clamp(x, 6, Math.Max(6, Bounds.Width - t.Width - 6)), n.Box.Top - 24));
            }

        foreach (var b in _beside)
        {
            if (!Seen(b.Box.Top, b.Box.Bottom)) continue;
            var chosen = b.Kin.Id == _chosen; var on = On(b.Of.Id, b.Box.Top); var wife = b.Kin.Kind == KinKind.Wife;
            var rose = Color.Parse(dark ? "#E79AB4" : "#B4496F"); var hue = wife ? rose : muted;
            using var _ = context.PushOpacity(on || chosen ? 1 : 0.38);
            context.DrawRectangle(new ImmutableSolidColorBrush(chosen ? Mix(ground, hue, 0.30) : b.Kin.Id == _hover ? Mix(ground, hue, 0.16) : ground), new ImmutablePen(new ImmutableSolidColorBrush(hue, chosen ? 1 : 0.45), chosen ? 1.8 : 1), new RoundedRect(b.Box, 13.5));
            var t = Words(b.Kin.Name, 12.5, new ImmutableSolidColorBrush(text));
            var x = b.Box.X + 10;
            if (wife)
            {
                // two rings
                var ring = new ImmutablePen(new ImmutableSolidColorBrush(rose), 1.4); var c = new Point(x + 4, b.Box.Center.Y);
                context.DrawEllipse(null, ring, c, 3.6, 3.6); context.DrawEllipse(null, ring, c + new Vector(5, 0), 3.6, 3.6); x += 16;
            }
            context.DrawText(t, new Point(x, b.Box.Center.Y - t.Height / 2));
        }

        foreach (var n in _nodes)
        {
            if (!Seen(n.Box.Top, n.Box.Bottom)) continue;
            var p = n.Person; var hue = Hue(p); var chosen = p.Id == _chosen; var on = On(p.Id, n.Box.Top); var end = p.Id is "adam" or "jesus";
            var known = p.Lane != LineageLane.Kings && p.Id != "cainan";   // the others stand in one list only: a dashed rim
            var round = new RoundedRect(n.Box, n.Box.Height / 2);
            if (on && (chosen || end || _light < double.MaxValue && _light - n.Box.Top < 260))
            {
                var near = chosen || end ? 1 : 1 - (_light - n.Box.Top) / 260;
                for (var k = 3; k > 0; k--) context.DrawRectangle(new ImmutableSolidColorBrush(hue, 0.10 * near), null, new RoundedRect(n.Box.Inflate(k * 5), n.Box.Height / 2 + k * 5));
            }
            using var _ = context.PushOpacity(on ? 1 : 0.42);
            var fill = chosen || p.Id == "jesus" ? hue : Mix(page, hue, p.Id == _hover ? 0.26 : dark ? 0.13 : 0.10);
            context.DrawRectangle(new ImmutableSolidColorBrush(page), null, round);
            context.DrawRectangle(new ImmutableSolidColorBrush(fill), new ImmutablePen(new ImmutableSolidColorBrush(hue, on ? 0.95 : 0.4), end ? 2 : 1.4, known ? null : new ImmutableDashStyle([3, 2.4], 0)), round);
            var bright = 0.299 * fill.R + 0.587 * fill.G + 0.114 * fill.B > 140;
            var name = Words(p.Name, Size(p), new ImmutableSolidColorBrush(bright ? Color.Parse("#1D1608") : Color.Parse("#FBF6EA")), serif: true);
            context.DrawText(name, new Point(n.Box.Center.X - name.Width / 2, n.Box.Center.Y - name.Height / 2));
        }

        // the head of the running light
        if (_light < _nodes[^1].Box.Top)
            foreach (var t in _threads)
                if (t.A.Y <= _light && t.B.Y > _light && Seen(_light - 20, _light + 20))
                {
                    var at = PointAt(t, _light); var hue = t.To.Person.Lane == LineageLane.Luke || t.From.Person.Lane == LineageLane.Luke ? luke : gold;
                    context.DrawEllipse(new ImmutableSolidColorBrush(hue, 0.18), null, at, 20, 20); context.DrawEllipse(new ImmutableSolidColorBrush(hue, 0.45), null, at, 10, 10); context.DrawEllipse(Brushes.White.ToImmutable(), null, at, 4.5, 4.5);
                }
    }

    /// <summary>The point of a thread at a height: the curve is an S, its height grows steadily with the parameter.</summary>
    static Point PointAt(Thread t, double y)
    {
        double lo = 0, hi = 1; var bend = Math.Max(14, (t.B.Y - t.A.Y) * 0.5);
        double Y(double s) { var r = 1 - s; return r * r * r * t.A.Y + 3 * r * r * s * (t.A.Y + bend) + 3 * r * s * s * (t.B.Y - bend) + s * s * s * t.B.Y; }
        for (var i = 0; i < 24; i++) { var m = (lo + hi) / 2; if (Y(m) < y) lo = m; else hi = m; }
        var k = lo; var q = 1 - k;
        return new Point(t.A.X * (q * q * q + 3 * q * q * k) + t.B.X * (3 * q * k * k + k * k * k), y);
    }

    static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
}
