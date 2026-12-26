using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// The little picture on the card of a view the person added to the start page ("Entdecken"): drawn, so that it is sharp at every size, in
/// colors that read on a light and on a dark card. Everything is placed in a square of 100 by 100 in the middle of the room there is.
/// </summary>
public sealed class ViewPicture(string view) : Control
{
    static readonly Color Gold = Color.Parse("#D9A441"), Blue = Color.Parse("#4C9BD6"), Rose = Color.Parse("#D4628F"), Green = Color.Parse("#3FA37C"), Violet = Color.Parse("#8E78D8"),
        Orange = Color.Parse("#D9743A"), Paper = Color.Parse("#F5EFE0"), Ink = Color.Parse("#4A4237");

    // the coast from the Nile to Cyprus and the Red Sea, taken from the map of the globe (Assets/Globe/region-land.png)
    const string Sea = "F0 M53,56 L49,61 L46,62 L42,61 L33,62 L31,60 L29,62 L27,60 L28,59 L25,59 L20,57 L19,59 L13,58 L13,60 L10,60 L5,64 L0,65 L0,9 L1,12 L3,13 L8,14 L14,13 L15,7 L22,8 L29,10 L32,14 "
        + "L35,15 L44,14 L46,12 L48,13 L50,10 L54,8 L60,10 L64,9 L63,8 L67,7 L69,8 L69,10 L65,12 L66,16 L64,20 L66,20 L65,26 L67,30 L63,31 L63,34 L61,36 L58,46 L55,54 Z "
        + "M38,21 L37,23 L32,25 L33,28 L38,29 L43,27 L44,25 L48,25 L47,22 L53,19 L44,22 Z "
        + "M61,57 L63,56 L62,60 Z "
        + "M50,94 L52,92 L51,89 L54,85 L55,79 L57,77 L55,87 L53,91 L59,91 L65,100 L46,100 L43,95 L44,93 L40,90 L35,83 L32,76 L33,73 L35,78 L40,82 L40,86 L43,89 L46,92 Z";
    const string Nile = "M13,60 L20,68 M27,60 L20,68 L19,78 L24,88 L23,100";

    public override void Render(DrawingContext dc)
    {
        var side = Math.Min(Bounds.Width, Bounds.Height);
        if (side <= 0) return;
        using var place = dc.PushTransform(Matrix.CreateScale(side / 100, side / 100) * Matrix.CreateTranslation((Bounds.Width - side) / 2, (Bounds.Height - side) / 2));
        switch (view)
        {
            case HomeLayout.Graph: DrawGraph(dc); break;
            case HomeLayout.Map: DrawMap(dc); break;
            case HomeLayout.Timeline: DrawTimeline(dc); break;
            case HomeLayout.Family: DrawFamily(dc); break;
            case HomeLayout.Canvas: DrawCanvas(dc); break;
            case HomeLayout.Translate: DrawTranslate(dc); break;
            case HomeLayout.Knowledge: DrawKnowledge(dc); break;
        }
    }

    static SolidColorBrush Fill(Color c, double opacity = 1) => new(c, opacity);
    static Pen Line(Color c, double width, double opacity = 1) => new(Fill(c, opacity), width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    /// <summary>A point of light, as in the picture of the line from Adam to Jesus.</summary>
    static void Dot(DrawingContext dc, Color c, double x, double y, double r)
    {
        dc.DrawEllipse(Fill(c, 0.25), null, new Point(x, y), r * 1.9, r * 1.9);
        dc.DrawEllipse(Fill(c), null, new Point(x, y), r, r);
    }

    /// <summary>The cross references as arcs over the row of the books.</summary>
    static void DrawGraph(DrawingContext dc)
    {
        (double From, double To, Color C)[] arcs =
        [
            (6, 94, Rose), (6, 70, Orange), (18, 94, Violet), (18, 58, Gold), (30, 82, Blue), (30, 46, Rose), (46, 94, Green), (46, 70, Gold), (58, 82, Violet), (6, 30, Orange), (70, 94, Blue),
        ];
        foreach (var (from, to, c) in arcs)
        {
            var r = (to - from) / 2;
            var g = new StreamGeometry();
            using (var o = g.Open()) { o.BeginFigure(new(from, 74), false); o.ArcTo(new(to, 74), new(r, r * 1.35), 0, false, SweepDirection.Clockwise); o.EndFigure(false); }
            dc.DrawGeometry(null, Line(c, 5, 0.16), g); dc.DrawGeometry(null, Line(c, 1.8, 0.95), g);
        }
        foreach (var (x, c) in new[] { (6.0, Rose), (18, Orange), (30, Gold), (46, Gold), (58, Green), (70, Blue), (82, Violet), (94, Violet) }) dc.DrawEllipse(Fill(c), null, new Point(x, 74), 3.2, 3.2);
    }

    static void DrawMap(DrawingContext dc)
    {
        using var round = dc.PushClip(new RoundedRect(new Rect(0, 0, 100, 100), 17));
        dc.DrawRectangle(Fill(Color.Parse("#D8C79A")), null, new Rect(0, 0, 100, 100));
        dc.DrawGeometry(Fill(Color.Parse("#6FA9C9")), Line(Color.Parse("#4B88AB"), 0.8), Geometry.Parse(Sea));
        dc.DrawGeometry(null, Line(Color.Parse("#5B9BC0"), 1.6), Geometry.Parse(Nile));
        // a way from Egypt to Jerusalem and on to Damascus and Tarsus
        var way = new Pen(Fill(Color.Parse("#A5432B")), 2.2, new DashStyle([1.6, 1.8], 0), PenLineCap.Round);
        dc.DrawGeometry(null, way, Geometry.Parse("M23,67 C32,84 48,84 62,54 C66,46 72,42 74,36 C76,24 66,14 58,9"));
        foreach (var (x, y) in new[] { (23.0, 67.0), (74, 36), (58, 7) }) dc.DrawEllipse(Fill(Paper), Line(Color.Parse("#A5432B"), 1.8), new Point(x, y), 2.8, 2.8);
        dc.DrawGeometry(Fill(Color.Parse("#C2452D")), Line(Paper, 1.4), Geometry.Parse("M62,54 C56,45 53,42 53,37 A9,9 0 0 1 71,37 C71,42 68,45 62,54 Z"));
        dc.DrawEllipse(Fill(Paper), null, new Point(62, 37), 3.2, 3.2);
    }

    /// <summary>Lives and events along a line, the great moment in the middle.</summary>
    static void DrawTimeline(DrawingContext dc)
    {
        void Bar(double x, double y, double w, Color c) => dc.DrawRectangle(Fill(c), null, new RoundedRect(new Rect(x, y, w, 8), 4));
        Bar(4, 16, 34, Orange); Bar(22, 28, 30, Gold); Bar(8, 40, 22, Rose); Bar(66, 22, 26, Violet); Bar(74, 36, 22, Blue);
        foreach (var (x, y, c) in new[] { (22.0, 48.0, Rose), (40, 36, Gold), (82, 44, Blue) }) dc.DrawLine(Line(c, 1.4, 0.6), new(x, y), new(x, 62));
        dc.DrawLine(Line(Gold, 6, 0.2), new(4, 62), new(96, 62)); dc.DrawLine(Line(Gold, 2.4), new(4, 62), new(96, 62));
        for (var x = 10; x <= 90; x += 8) if (x is < 52 or > 64) dc.DrawLine(Line(Gold, 1.4, 0.7), new(x, 66), new(x, x % 16 == 10 ? 74 : 70));
        dc.DrawLine(Line(Gold, 2.4), new(58, 20), new(58, 84));
        dc.DrawLine(Line(Gold, 2.4), new(51, 33), new(65, 33));
        Dot(dc, Rose, 22, 62, 3.6); Dot(dc, Orange, 40, 62, 3.6); Dot(dc, Gold, 58, 62, 6); Dot(dc, Blue, 82, 62, 3.6);
    }

    static void DrawFamily(DrawingContext dc)
    {
        void Person(double x, double y, double r, Color c)
        {
            dc.DrawEllipse(Fill(c, 0.24), null, new Point(x, y), r + 3, r + 3);
            dc.DrawEllipse(Fill(c), null, new Point(x, y), r, r);
            using var inside = dc.PushGeometryClip(new EllipseGeometry(new Rect(x - r, y - r, r * 2, r * 2)));
            dc.DrawEllipse(Fill(Paper), null, new Point(x, y - r * 0.22), r * 0.36, r * 0.36);
            dc.DrawEllipse(Fill(Paper), null, new Point(x, y + r * 0.95), r * 0.68, r * 0.68);
        }
        dc.DrawGeometry(null, Line(Gold, 2.2), Geometry.Parse("M28,16 H72 M50,16 V50 M50,50 V68 M16,82 V72 Q16,68 20,68 H80 Q84,68 84,72 V82 M50,68 V82"));
        Person(27, 16, 11, Blue); Person(73, 16, 11, Rose);
        Person(50, 48, 15, Gold);
        Person(16, 84, 10, Green); Person(50, 84, 10, Violet); Person(84, 84, 10, Orange);
    }

    /// <summary>Three sheets on a dotted ground: a verse, a note, a picture, with arrows between them.</summary>
    static void DrawCanvas(DrawingContext dc)
    {
        for (var x = 6; x < 100; x += 11) for (var y = 6; y < 100; y += 11) dc.DrawEllipse(Fill(Color.Parse("#8A8F98"), 0.4), null, new Point(x, y), 0.9, 0.9);
        dc.DrawGeometry(null, Line(Blue, 2.2), Geometry.Parse("M44,24 C58,22 70,26 73,37 M68.5,33 L73.4,38 L76,31.5"));
        dc.DrawGeometry(null, Line(Blue, 2.2), Geometry.Parse("M24,42 C22,52 26,58 32,62 M25.5,62 L32.6,62.4 L30.4,55.6"));
        void Sheet(double x, double y, double w, double h, Color top, int lines)
        {
            dc.DrawRectangle(Fill(Colors.Black, 0.18), null, new RoundedRect(new Rect(x + 1, y + 2, w, h), 5));
            dc.DrawRectangle(Fill(Paper), null, new RoundedRect(new Rect(x, y, w, h), 5));
            using var inside = dc.PushClip(new RoundedRect(new Rect(x, y, w, h), 5));
            dc.DrawRectangle(Fill(top), null, new Rect(x, y, w, 6));
            for (var i = 0; i < lines; i++) dc.DrawLine(Line(Ink, 1.8, 0.55), new(x + 6, y + 13 + i * 6), new(x + w - (i == lines - 1 ? 16 : 6), y + 13 + i * 6));
        }
        Sheet(4, 8, 40, 33, Gold, 4);
        Sheet(34, 58, 38, 28, Rose, 3);
        dc.DrawRectangle(Fill(Colors.Black, 0.18), null, new RoundedRect(new Rect(61, 42, 36, 30), 5));
        dc.DrawRectangle(Fill(Paper), null, new RoundedRect(new Rect(60, 40, 36, 30), 5));
        using var picture = dc.PushClip(new RoundedRect(new Rect(63, 43, 30, 24), 3));
        dc.DrawRectangle(Fill(Color.Parse("#9CC7E0")), null, new Rect(63, 43, 30, 24));
        dc.DrawEllipse(Fill(Gold), null, new Point(84, 50), 3.4, 3.4);
        dc.DrawGeometry(Fill(Green), null, Geometry.Parse("M60,70 L72,53 L80,62 L85,57 L96,70 Z"));
    }

    /// <summary>A sheet with a Hebrew letter and, before it, one with a letter of one's own language.</summary>
    static void DrawTranslate(DrawingContext dc)
    {
        void Sheet(double x, double y, Color ground, Color ink, string letter, double turn)
        {
            using var t = dc.PushTransform(Matrix.CreateTranslation(-x - 25, -y - 31) * Matrix.CreateRotation(turn * Math.PI / 180) * Matrix.CreateTranslation(x + 25, y + 31));
            dc.DrawRectangle(Fill(Colors.Black, 0.18), null, new RoundedRect(new Rect(x + 1, y + 2, 50, 62), 7));
            dc.DrawRectangle(Fill(ground), null, new RoundedRect(new Rect(x, y, 50, 62), 7));
            var text = new FormattedText(letter, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface((FontFamily)Application.Current!.FindResource("UiSerif")!, weight: FontWeight.SemiBold), 34, Fill(ink));
            dc.DrawText(text, new(x + 25 - text.Width / 2, y + 23 - text.Height / 2));
            for (var i = 0; i < 2; i++) dc.DrawLine(Line(ink, 2, 0.45), new(x + 10, y + 45 + i * 7), new(x + (i == 0 ? 40 : 30), y + 45 + i * 7));
        }
        Sheet(7, 8, Paper, Ink, "א", -7);
        Sheet(43, 29, Blue, Colors.White, "A", 6);
    }

    /// <summary>Documents (sheets) and the verses they name (points), tied together.</summary>
    static void DrawKnowledge(DrawingContext dc)
    {
        (double X, double Y)[] docs = [(50, 46), (18, 26), (80, 76)];
        (double X, double Y, Color C, int Doc)[] verses = [(76, 18, Rose, 0), (90, 44, Blue, 0), (22, 62, Violet, 0), (44, 88, Green, 0), (46, 10, Orange, 1), (6, 50, Green, 1), (58, 92, Blue, 2), (94, 92, Orange, 2)];
        foreach (var (x, y, c, d) in verses) dc.DrawLine(Line(c, 1.8, 0.7), new(docs[d].X, docs[d].Y), new(x, y));
        dc.DrawLine(Line(Gold, 2.4), new(docs[0].X, docs[0].Y), new(docs[1].X, docs[1].Y));
        dc.DrawLine(Line(Gold, 2.4), new(docs[0].X, docs[0].Y), new(docs[2].X, docs[2].Y));
        foreach (var (x, y, c, _) in verses) Dot(dc, c, x, y, 3.8);
        for (var i = 0; i < docs.Length; i++)
        {
            var (x, y) = docs[i]; var k = i == 0 ? 1.0 : 0.75;
            var sheet = new RoundedRect(new Rect(x - 11 * k, y - 14 * k, 22 * k, 28 * k), 3.5 * k);
            dc.DrawRectangle(Fill(Gold, 0.25), null, sheet.Inflate(3, 3));
            dc.DrawRectangle(Fill(Paper), Line(Gold, 2), sheet);
            for (var l = 0; l < 3; l++) dc.DrawLine(Line(Ink, 1.8 * k, 0.55), new(x - 6 * k, y + (l * 6 - 6) * k), new(x + (l == 2 ? 1 : 6) * k, y + (l * 6 - 6) * k));
        }
    }
}
