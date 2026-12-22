using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;

namespace BibleStudy.App;

/// <summary>
/// "Deine Bibel als Kunstwerk": a picture that only this reader has. Every chapter of the Bible is a pane of a rose window (or a star of a spiral);
/// the ones that were read shine in the color of their book, marks lie on them as jewels in their own color.
/// </summary>
public static class BibleArt
{
    public sealed record Book(string Id, int Chapters, Color Color, bool OldTestament);

    /// <summary>What the picture is made of; <paramref name="Marks"/> are the colors of the marks of a chapter.</summary>
    public sealed record Data(IReadOnlyList<Book> Books, IReadOnlySet<(string Book, int Chapter)> Read, IReadOnlyDictionary<(string Book, int Chapter), List<Color>> Marks)
    {
        public int Total => Books.Sum(b => b.Chapters);
        public int Done => Books.Sum(b => Enumerable.Range(1, b.Chapters).Count(c => Read.Contains((b.Id, c))));
        public int MarkCount => Marks.Sum(m => m.Value.Count);
        /// <summary>The same Bible, unread and unmarked: the dark window before the lights go on.</summary>
        public Data Dark => this with { Read = new HashSet<(string, int)>(), Marks = new Dictionary<(string, int), List<Color>>() };
    }

    public enum Motif { Window, Stars }

    /// <summary>The picture in full size. <paramref name="title"/> and <paramref name="line"/> stand under it (empty: only the picture).</summary>
    public static RenderTargetBitmap Paint(Data data, Motif motif, PixelSize size, string title, string line)
    {
        var bmp = new RenderTargetBitmap(size, new Vector(96, 96));
        using var dc = bmp.CreateDrawingContext();
        Draw(dc, data, motif, new Size(size.Width, size.Height), title, line);
        return bmp;
    }

    /// <summary>Only the window, on nothing: the small picture on the start page.</summary>
    public static RenderTargetBitmap Icon(Data data, int size)
    {
        var bmp = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
        using var dc = bmp.CreateDrawingContext();
        Window(dc, data, new Point(size / 2.0, size / 2.0), size * 0.49);
        return bmp;
    }

    static ImmutableSolidColorBrush Fill(Color c, double opacity = 1) => new(c, opacity);
    static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    static readonly Color Night = Color.Parse("#080B14"), Gold = Color.Parse("#E9BE6B"), Glass = Color.Parse("#1A2130");

    static IBrush Glow(Color c, double strength) => new RadialGradientBrush
    {
        GradientStops = { new(Color.FromArgb((byte)(255 * strength), c.R, c.G, c.B), 0), new(Color.FromArgb((byte)(255 * strength * 0.45), c.R, c.G, c.B), 0.4), new(Color.FromArgb(0, c.R, c.G, c.B), 1) },
    };

    static void Draw(DrawingContext dc, Data data, Motif motif, Size size, string title, string line)
    {
        double w = size.Width, h = size.Height, unit = Math.Min(w, h);
        var words = title.Length + line.Length > 0;
        dc.FillRectangle(Fill(Night), new Rect(size));
        // room for the words at the foot; a wide picture has them beside the window
        var wide = w > h * 1.25; var tall = h > w * 1.25;
        var center = new Point(wide && words ? w * 0.36 : w / 2, tall ? h * 0.44 : words && !wide ? h * 0.455 : h / 2);
        var radius = unit * (tall ? 0.455 : words && !wide ? 0.405 : 0.46);
        dc.DrawEllipse(Glow(Color.Parse("#2A3A66"), 0.55), null, center, radius * 1.7, radius * 1.7);
        Dust(dc, size);
        if (motif == Motif.Window) Window(dc, data, center, radius); else Stars(dc, data, center, radius);
        if (!words) return;

        var serif = new Typeface((FontFamily)Application.Current!.FindResource("UiSerif")!, FontStyle.Normal, FontWeight.SemiBold);
        FormattedText T(string text, Typeface face, double em, Color c, double opacity, double max) =>
            new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, em, Fill(c, opacity)) { MaxTextWidth = max, TextAlignment = TextAlignment.Center };
        var column = wide ? new Rect(w * 0.68, 0, w * 0.28, h) : new Rect(w * 0.06, 0, w * 0.88, h);
        var big = T(title, serif, unit * 0.052, Color.Parse("#F7EFDD"), 1, column.Width);
        var small = T(line, new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Medium), unit * 0.0225, Gold, 1, column.Width);
        var whole = big.Height + unit * 0.012 + small.Height;
        var y = wide ? (h - whole) / 2 : tall ? center.Y + radius + (h - center.Y - radius) * 0.34 : Math.Min(h - whole - unit * 0.030, center.Y + radius + unit * 0.022);
        dc.DrawText(big, new Point(column.X, y)); dc.DrawText(small, new Point(column.X, y + big.Height + unit * 0.012));
        if (tall || wide)
        {
            var mark = T("BibleStudy", new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Medium), unit * 0.019, Colors.White, 0.4, column.Width);
            dc.DrawText(mark, new Point(column.X, h - unit * 0.065));
        }
    }

    /// <summary>A few faint stars behind everything.</summary>
    static void Dust(DrawingContext dc, Size size)
    {
        var unit = Math.Min(size.Width, size.Height);
        for (var i = 0; i < 260; i++)
        {
            var s = ScenePainter.Hash(i, 903); var r = unit * (0.0005 + 0.0011 * s * s);
            dc.DrawEllipse(Fill(Color.Parse("#CFDCFF"), 0.10 + 0.35 * ScenePainter.Hash(i, 904)), null, new Point(ScenePainter.Hash(i, 901) * size.Width, ScenePainter.Hash(i, 902) * size.Height), r, r);
        }
    }

    // ---- the rose window ----------------------------------------------------------------------------------------------

    static Point Polar(Point c, double angle, double r) => new(c.X + Math.Sin(angle) * r, c.Y - Math.Cos(angle) * r);

    /// <summary>The Old Testament is the outer ring, the New Testament the inner one, around a light; each book is a petal with a pointed arch.</summary>
    static void Window(DrawingContext dc, Data data, Point c, double R)
    {
        var lead = new ImmutablePen(Fill(Color.Parse("#05070C")), R * 0.0042, lineJoin: PenLineJoin.Round);
        dc.DrawEllipse(Fill(Color.Parse("#0C111C")), new ImmutablePen(Fill(Gold, 0.85), R * 0.007), c, R, R);
        Ring(dc, data, data.Books.Where(b => b.OldTestament).ToList(), c, R, 0.535, 0.955, 0.075, lead);
        dc.DrawEllipse(Fill(Color.Parse("#0A0E18")), new ImmutablePen(Fill(Gold, 0.7), R * 0.005), c, R * 0.512, R * 0.512);
        Ring(dc, data, data.Books.Where(b => !b.OldTestament).ToList(), c, R, 0.165, 0.485, 0.05, lead);
        // the light in the middle: it grows with what is read
        var part = data.Total == 0 ? 0 : (double)data.Done / data.Total;
        dc.DrawEllipse(Glow(Color.Parse("#FFD98A"), 0.25 + 0.55 * Math.Sqrt(part)), null, c, R * (0.22 + 0.30 * part), R * (0.22 + 0.30 * part));
        dc.DrawEllipse(Fill(Mix(Glass, Color.Parse("#FFE9B8"), 0.35 + 0.65 * Math.Sqrt(part))), new ImmutablePen(Fill(Gold), R * 0.005), c, R * 0.135, R * 0.135);
        var cross = new StreamGeometry();
        using (var g = cross.Open())
            for (var i = 0; i < 4; i++)
            {
                // four leaves that make a cross
                var a = i * Math.PI / 2; g.BeginFigure(c, true);
                g.QuadraticBezierTo(Polar(c, a - 0.62, R * 0.085), Polar(c, a, R * 0.122)); g.QuadraticBezierTo(Polar(c, a + 0.62, R * 0.085), c); g.EndFigure(true);
            }
        dc.DrawGeometry(Fill(Color.Parse("#B4781E"), 0.9), null, cross);
    }

    static void Ring(DrawingContext dc, Data data, List<Book> books, Point c, double R, double inner, double outer, double arch, ImmutablePen lead)
    {
        if (books.Count == 0) return;
        // a petal is as wide as its book is long, softened, so that the short letters stay visible
        var weight = books.Select(b => 2.2 + Math.Sqrt(b.Chapters)).ToList(); var sum = weight.Sum(); double at = 0;
        for (var i = 0; i < books.Count; i++)
        {
            var b = books[i]; var half = weight[i] / sum * Math.PI; var mid = at + half; at += 2 * half;
            var gap = 0.0035 / ((inner + outer) / 2); var u = half - gap;
            double Top(double s) => outer - arch * Math.Pow(Math.Abs(s), 1.7);   // the arch
            Point P(double s, double v) => Polar(c, mid + s * u, R * (inner + v * (Top(s) - inner)));
            var read = Enumerable.Range(1, b.Chapters).Count(k => data.Read.Contains((b.Id, k))); var part = (double)read / b.Chapters;
            if (part > 0) { var g = R * (0.10 + 0.13 * part) * (0.6 + Math.Min(1, half * 6)); dc.DrawEllipse(Glow(b.Color, 0.20 + 0.30 * part), null, Polar(c, mid, R * (inner + outer) / 2), g, g * 1.25); }

            // the chapters as panes, row by row from the inside, as square as they can be
            double breadth = 2 * u * (inner + outer) / 2, height = outer - inner;
            var cols = Math.Clamp((int)Math.Round(Math.Sqrt(b.Chapters * breadth / height)), 1, b.Chapters); var rows = (int)Math.Ceiling((double)b.Chapters / cols);
            for (var k = 0; k < b.Chapters; k++)
            {
                var row = k / cols; var first = row * cols; var here = Math.Min(cols, b.Chapters - first);
                double s0 = -1 + 2.0 * (k - first) / here, s1 = -1 + 2.0 * (k - first + 1) / here, v0 = (double)row / rows, v1 = (double)(row + 1) / rows;
                var pane = new StreamGeometry();
                using (var g = pane.Open())
                {
                    g.BeginFigure(P(s0, v0), true);
                    for (var q = 1; q <= 4; q++) g.LineTo(P(s0 + (s1 - s0) * q / 4, v0));
                    for (var q = 0; q <= 4; q++) g.LineTo(P(s1 + (s0 - s1) * q / 4, v1));
                    g.EndFigure(true);
                }
                var key = (b.Id, k + 1); var tone = ScenePainter.Hash(k + i * 151, 77);
                if (data.Read.Contains(key))
                {
                    // hand-made glass: no pane has quite the color of the next
                    var glass = tone < 0.5 ? Mix(b.Color, Color.Parse("#10131C"), (0.5 - tone) * 0.55) : Mix(b.Color, Color.Parse("#FFF3D6"), (tone - 0.5) * 0.75);
                    dc.DrawGeometry(Fill(glass), lead, pane);
                }
                else dc.DrawGeometry(Fill(Mix(Glass, b.Color, 0.05 + 0.09 * tone)), lead, pane);
                if (data.Marks.TryGetValue(key, out var marks) && marks.Count > 0)
                {
                    // the jewels: one for each color, at most three
                    var place = P((s0 + s1) / 2, (v0 + v1) / 2); var span = R * Math.Min((s1 - s0) * u * (inner + (v0 + v1) / 2 * height), (v1 - v0) * height);
                    var colors = marks.GroupBy(m => m).OrderByDescending(m => m.Count()).Take(3).ToList();
                    for (var m = 0; m < colors.Count; m++)
                    {
                        var r = Math.Clamp(span * 0.17 * (1 + 0.16 * Math.Log(colors[m].Count())), R * 0.0055, R * 0.017);
                        var p = colors.Count == 1 ? place : Polar(place, m * 2 * Math.PI / colors.Count, r * 1.15);
                        dc.DrawEllipse(Glow(colors[m].Key, 0.8), null, p, r * 2.6, r * 2.6);
                        dc.DrawEllipse(Fill(Mix(colors[m].Key, Colors.White, 0.15)), new ImmutablePen(Fill(Colors.White, 0.85), r * 0.22), p, r, r);
                        dc.DrawEllipse(Fill(Colors.White, 0.8), null, p + new Vector(-r * 0.3, -r * 0.35), r * 0.24, r * 0.24);
                    }
                }
            }
            // the rim of the petal, golden as soon as the book is finished
            var rim = new StreamGeometry();
            using (var g = rim.Open())
            {
                g.BeginFigure(P(-1, 0), false); g.LineTo(P(-1, 1));
                for (var q = 1; q <= 16; q++) g.LineTo(P(-1 + q / 8.0, 1));
                g.LineTo(P(1, 0)); g.EndFigure(false);
            }
            dc.DrawGeometry(null, new ImmutablePen(Fill(part >= 1 ? Color.Parse("#FFD98A") : Gold, part >= 1 ? 1 : part > 0 ? 0.42 : 0.20), R * (part >= 1 ? 0.0058 : 0.0034), lineJoin: PenLineJoin.Round), rim);
            // between two arches a small round pane
            var dot = Polar(c, at, R * (outer - arch * 0.20)); var size = R * arch * 0.17;
            dc.DrawEllipse(Fill(part >= 1 ? b.Color : Glass), new ImmutablePen(Fill(Gold, part >= 1 ? 0.9 : 0.35), R * 0.003), dot, size, size);
        }
    }

    // ---- the sky of stars ---------------------------------------------------------------------------------------------

    /// <summary>All chapters on a spiral, Genesis at the outside, Revelation in the light at the middle; what was read shines, neighbours that were read are joined.</summary>
    static void Stars(DrawingContext dc, Data data, Point c, double R)
    {
        var n = data.Total; if (n == 0) return;
        var part = (double)data.Done / n;
        dc.DrawEllipse(Glow(Color.Parse("#FFE2A6"), 0.35 + 0.5 * Math.Sqrt(part)), null, c, R * 0.34, R * 0.34);
        var i = 0; Point? before = null;
        var stars = new List<(Point At, Color Color, bool Read, double Size, List<Color>? Marks)>();
        foreach (var b in data.Books)
        {
            before = null;
            for (var k = 1; k <= b.Chapters; k++, i++)
            {
                // steps of the same length along a spiral of four turns
                var t = Math.Sqrt(1 - (double)i / n * 0.985); var angle = t * Math.PI * 2 * 4.2;
                var stray = (ScenePainter.Hash(i, 61) - 0.5) * 0.075;
                var at = Polar(c, -angle, R * Math.Max(0.03, t + stray * t));
                var read = data.Read.Contains((b.Id, k));
                if (read && before is { } p) dc.DrawLine(new ImmutablePen(Fill(b.Color, 0.45), R * 0.0022), p, at);
                before = read ? at : null;
                stars.Add((at, b.Color, read, 0.55 + 0.9 * Math.Pow(ScenePainter.Hash(i, 62), 2), data.Marks.GetValueOrDefault((b.Id, k))));
            }
        }
        foreach (var s in stars)
        {
            var r = R * 0.0062 * s.Size;
            if (s.Read)
            {
                dc.DrawEllipse(Glow(s.Color, 0.55), null, s.At, r * 5.2, r * 5.2);
                dc.DrawEllipse(Fill(Mix(s.Color, Colors.White, 0.55)), null, s.At, r * 1.25, r * 1.25);
            }
            else dc.DrawEllipse(Fill(Mix(Color.Parse("#8E9BBD"), s.Color, 0.35), 0.34), null, s.At, r * 0.6, r * 0.6);
            if (s.Marks is not { Count: > 0 } marks) continue;
            // a marked chapter is a star with four rays in the color of the mark
            var hue = marks.GroupBy(m => m).OrderByDescending(m => m.Count()).First().Key; var ray = R * 0.022 * (1 + 0.22 * Math.Log(marks.Count));
            var flare = new StreamGeometry();
            using (var g = flare.Open())
                for (var q = 0; q < 8; q++) { var p = Polar(s.At, q * Math.PI / 4, q % 2 == 0 ? ray : ray * 0.13); if (q == 0) g.BeginFigure(p, true); else g.LineTo(p); if (q == 7) g.EndFigure(true); }
            dc.DrawEllipse(Glow(hue, 0.6), null, s.At, ray * 1.1, ray * 1.1);
            dc.DrawGeometry(Fill(Mix(hue, Colors.White, 0.45)), null, flare);
        }
    }
}
