using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BibleStudy.Core.Canvas;

namespace BibleStudy.App;

/// <summary>Colours and lines of the canvas, the same on the surface, in the small previews and in the exported picture.</summary>
static class CanvasLook
{
    /// <summary>The colours a card can have; the empty name is the plain card.</summary>
    public static readonly (string Name, Color Color)[] Colors =
    [
        ("red", Color.Parse("#D5564A")), ("orange", Color.Parse("#DB8A35")), ("yellow", Color.Parse("#CFAE2F")),
        ("green", Color.Parse("#55A066")), ("blue", Color.Parse("#4A86C8")), ("violet", Color.Parse("#8C69C2")),
    ];

    public static string NameOf(string color) => color switch
    {
        "red" => L("Rot"), "orange" => L("Orange"), "yellow" => L("Gelb"), "green" => L("Grün"), "blue" => L("Blau"), "violet" => L("Violett"), _ => L("Ohne Farbe"),
    };

    public static Color? ColorOf(string color) => Colors.FirstOrDefault(c => c.Name == color) is { Name: not null } hit ? hit.Color : null;

    static Color Res(Control c, string key) => c.TryFindResource(key, c.ActualThemeVariant, out var v) && v is ISolidColorBrush b ? b.Color : Avalonia.Media.Colors.Gray;

    static Color Mix(Color ground, Color over, double part) => Color.FromRgb(
        (byte)(ground.R + (over.R - ground.R) * part), (byte)(ground.G + (over.G - ground.G) * part), (byte)(ground.B + (over.B - ground.B) * part));

    public static IBrush Ground(Control host, CanvasCard card)
    {
        var own = ColorOf(card.Color);
        if (card.IsArea) return new SolidColorBrush(own ?? Res(host, "BsAccent"), 0.09);
        var ground = Res(host, "BsSurface");
        return new SolidColorBrush(own is { } c ? Mix(ground, c, 0.17) : ground);
    }

    public static IBrush Edge(Control host, CanvasCard card)
    {
        var own = ColorOf(card.Color);
        if (card.IsArea) return new SolidColorBrush(own ?? Res(host, "BsAccent"), 0.45);
        return new SolidColorBrush(own is { } c ? Mix(Res(host, "BsSurface"), c, 0.62) : Mix(Res(host, "BsBorder"), Res(host, "BsMuted"), 0.25));
    }

    public static Color Line(Control host, CanvasArrow arrow) => ColorOf(arrow.Color) ?? Res(host, "BsMuted");

    public static Rect Box(CanvasCard c) => new(c.X, c.Y, c.W, c.H);

    /// <summary>The curve between two boxes: it leaves and arrives at the sides that face each other. The points are start, two handles, end.</summary>
    public static (Point A, Point H1, Point H2, Point B) Curve(Rect from, Rect to)
    {
        double gapX = Math.Max(to.X - from.Right, from.X - to.Right), gapY = Math.Max(to.Y - from.Bottom, from.Y - to.Bottom);
        var across = gapX >= gapY;
        Vector way = across ? new(to.Center.X >= from.Center.X ? 1 : -1, 0) : new(0, to.Center.Y >= from.Center.Y ? 1 : -1);
        Point Side(Rect r, Vector w) => new(r.Center.X + w.X * r.Width / 2, r.Center.Y + w.Y * r.Height / 2);
        var a = Side(from, way); var b = Side(to, -way);
        var reach = Math.Clamp((across ? Math.Abs(b.X - a.X) : Math.Abs(b.Y - a.Y)) * 0.5, 24, 160);
        return (a, a + way * reach, b - way * reach, b);
    }

    public static Point At((Point A, Point H1, Point H2, Point B) c, double t)
    {
        var u = 1 - t;
        return new(u * u * u * c.A.X + 3 * u * u * t * c.H1.X + 3 * u * t * t * c.H2.X + t * t * t * c.B.X, u * u * u * c.A.Y + 3 * u * u * t * c.H1.Y + 3 * u * t * t * c.H2.Y + t * t * t * c.B.Y);
    }

    public static void DrawArrow(DrawingContext ctx, (Point A, Point H1, Point H2, Point B) c, Color color, int ends, double width)
    {
        var brush = new SolidColorBrush(color);
        var head = 5 + width * 3;
        // the line ends where the head begins, so that no blunt end looks out at its tip
        Point Short(Point tip, Point from) { var v = tip - from; var l = Math.Max(0.01, Math.Sqrt(v.X * v.X + v.Y * v.Y)); return tip - v / l * head * 0.8; }
        var a = ends == 2 ? Short(c.A, c.H1) : c.A; var b = ends >= 1 ? Short(c.B, c.H2) : c.B;
        var line = new StreamGeometry();
        using (var g = line.Open()) { g.BeginFigure(a, false); g.CubicBezierTo(c.H1, c.H2, b); g.EndFigure(false); }
        ctx.DrawGeometry(null, new Pen(brush, width, lineCap: PenLineCap.Round), line);
        void Head(Point tip, Point from)
        {
            var v = tip - from; var l = Math.Max(0.01, Math.Sqrt(v.X * v.X + v.Y * v.Y)); v /= l;
            var side = new Vector(-v.Y, v.X); var foot = tip - v * head;
            var shape = new StreamGeometry();
            using (var g = shape.Open()) { g.BeginFigure(tip, true); g.LineTo(foot + side * head * 0.55); g.LineTo(foot - side * head * 0.55); g.EndFigure(true); }
            ctx.DrawGeometry(brush, new Pen(brush, 1, lineJoin: PenLineJoin.Round), shape);
        }
        if (ends >= 1) Head(c.B, c.H2);
        if (ends == 2) Head(c.A, c.H1);
    }

    /// <summary>
    /// Words on a card: "# " makes a heading, "- " a point, **bold** and *italic* work as in the documents. Everything else stands as it was written.
    /// </summary>
    public static Control Words(string text, double size = 14)
    {
        var stack = new StackPanel { Spacing = 3 };
        foreach (var raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            var level = line.StartsWith("### ") ? 3 : line.StartsWith("## ") ? 2 : line.StartsWith("# ") ? 1 : 0;
            var point = level == 0 && (line.StartsWith("- ") || line.StartsWith("* "));
            var block = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = level switch { 1 => size * 1.45, 2 => size * 1.25, 3 => size * 1.1, _ => size },
                FontWeight = level > 0 ? FontWeight.SemiBold : FontWeight.Normal, LineHeight = level > 0 ? double.NaN : size * 1.4,
            };
            foreach (var run in Runs(level > 0 ? line[(level + 1)..] : point ? line[2..] : line)) block.Inlines!.Add(run);
            if (!point) { stack.Children.Add(block); continue; }
            var row = new DockPanel();
            var dot = new TextBlock { Text = "•", FontSize = size, LineHeight = size * 1.4, Width = 14 };
            DockPanel.SetDock(dot, Dock.Left);
            row.Children.Add(dot); row.Children.Add(block);
            stack.Children.Add(row);
        }
        return stack;
    }

    static IEnumerable<Avalonia.Controls.Documents.Run> Runs(string line)
    {
        var at = 0;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(line, @"\*\*(?<b>[^*]+)\*\*|(?<![\w*])[*_](?<i>[^*_\s](?:[^*_]*[^*_\s])?)[*_](?![\w*])"))
        {
            if (m.Index > at) yield return new(line[at..m.Index]);
            yield return m.Groups["b"].Success ? new(m.Groups["b"].Value) { FontWeight = FontWeight.SemiBold } : new(m.Groups["i"].Value) { FontStyle = FontStyle.Italic };
            at = m.Index + m.Length;
        }
        if (at < line.Length || at == 0) yield return new(line[at..]);
    }
}
