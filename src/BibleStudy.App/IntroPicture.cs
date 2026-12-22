using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The moving pictures of the introduction at the first start, drawn (nothing is loaded): a page on which words get marked and a note comes up,
/// verses of the whole Bible that find each other, a computer and a phone that share what was done. Each runs in a loop; with the animations off
/// the finished picture stands still.
/// </summary>
sealed class IntroPicture(IntroPicture.Kind kind) : Control
{
    public enum Kind { Mark, Links, Devices }

    const double Loop = 7;   // seconds, the last one and a half at rest
    static readonly Color[] Inks = [Color.Parse("#FFD54F"), Color.Parse("#7CC58B"), Color.Parse("#6FA8F2")];
    readonly Stopwatch _clock = new();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!Motion.Enabled()) return;
        _clock.Restart();
        Motion.NextFrame(this, Frame);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { _clock.Stop(); base.OnDetachedFromVisualTree(e); }

    void Frame(TimeSpan _)
    {
        if (!_clock.IsRunning || TopLevel.GetTopLevel(this) is null) return;
        Motion.NextFrame(this, Frame);   // (redraws this picture)
    }

    double Now => _clock.IsRunning ? _clock.Elapsed.TotalSeconds / Motion.SlowMo % Loop : Loop - 1;

    /// <summary>0..1, softly, for the part of the loop that begins at <paramref name="at"/> and lasts <paramref name="length"/> seconds.</summary>
    double Part(double at, double length) { var t = Math.Clamp((Now - at) / length, 0, 1); return 1 - Math.Pow(1 - t, 3); }

    IBrush Look(string key, double opacity = 1) => this.TryFindResource(key, ActualThemeVariant, out var v) && v is ISolidColorBrush b ? new SolidColorBrush(b.Color, opacity) : new SolidColorBrush(Colors.Gray, opacity);

    public override void Render(DrawingContext g)
    {
        // the whole picture is laid out on 440 × 220 and fits into the middle of the place
        var k = Math.Min(Bounds.Width / 440, Bounds.Height / 220);
        if (k <= 0) return;
        using var _ = g.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation((Bounds.Width - 440 * k) / 2, (Bounds.Height - 220 * k) / 2));
        // the loop starts again unseen
        using var __ = g.PushOpacity(_clock.IsRunning ? Math.Min(1, Math.Min(Now / 0.35, (Loop - Now) / 0.35)) : 1);
        switch (kind) { case Kind.Mark: Marking(g); break; case Kind.Links: Links(g); break; default: Devices(g); break; }
    }

    void Page(DrawingContext g, Rect r, double radius) => g.DrawRectangle(Look("BsSurface"), new Pen(Look("BsBorder"), 1), r, radius, radius, BoxShadows.Parse("0 6 18 0 #30000000"));

    void Marking(DrawingContext g)
    {
        Page(g, new Rect(70, 14, 300, 192), 14);
        double[][] lines = [[52, 34, 70, 46], [40, 62, 30, 58, 24], [66, 38, 48, 54], [30, 74, 42, 60], [58, 44, 36]];
        // which words are marked: line, first and last word, ink, when
        (int Line, int From, int To, int Ink, double At)[] marks = [(0, 1, 3, 0, 0.7), (1, 1, 2, 1, 1.9), (3, 1, 2, 2, 3.0)];
        for (var i = 0; i < lines.Length; i++)
        {
            var y = 42 + i * 32; double x = 112;
            g.DrawEllipse(Look("BsAccent", 0.75), null, new Point(94, y), 3.2, 3.2);
            var starts = new List<(double L, double R)>();
            foreach (var w in lines[i]) { starts.Add((x, x + w)); x += w + 9; }
            foreach (var m in marks.Where(m => m.Line == i))
            {
                var (l, r) = (starts[m.From].L - 5, starts[m.To].R + 5);
                var part = Part(m.At, 0.9);
                if (part > 0) g.DrawRectangle(new SolidColorBrush(Inks[m.Ink], 0.55), null, new Rect(l, y - 11, (r - l) * part, 22), 4, 4);
            }
            foreach (var (l, r) in starts) g.DrawRectangle(Look("BsText", 0.42), null, new Rect(l, y - 3.5, r - l, 7), 3.5, 3.5);
        }
        // the note that comes up beside the page
        var up = Part(4.1, 0.7);
        if (up <= 0) return;
        using var o = g.PushOpacity(up); using var m2 = g.PushTransform(Matrix.CreateTranslation(0, 14 * (1 - up)));
        var note = new Rect(296, 108, 112, 72);
        g.DrawRectangle(Look("BsAccent"), null, note, 12, 12, BoxShadows.Parse("0 6 16 0 #40000000"));
        for (var i = 0; i < 3; i++) g.DrawRectangle(new SolidColorBrush(Colors.White, 0.85), null, new Rect(note.X + 14, note.Y + 17 + i * 16, new double[] { 82, 66, 40 }[i] * Part(4.5 + 0.35 * i, 0.6), 6), 3, 3);
    }

    void Links(DrawingContext g)
    {
        // the 66 books in a row, as in the arc diagram of the program: the arcs reach from book to book
        const double left = 34, right = 406, ground = 184;
        static double X(int book) => left + (right - left) * book / 65;
        (int A, int B)[] arcs = [(0, 42), (18, 44), (22, 39), (1, 57), (26, 65), (22, 59), (4, 39), (18, 57), (0, 65), (32, 39), (42, 61)];
        var glow = Look("BsAccent") is ISolidColorBrush b ? b.Color : Colors.SteelBlue;
        for (var i = 0; i < arcs.Length; i++)
        {
            var part = Part(0.4 + 0.33 * i, 1.1);
            if (part <= 0) continue;
            var (a, z) = (X(arcs[i].A), X(arcs[i].B)); var rx = (z - a) / 2; var ry = Math.Min(158, rx * 0.86);
            var path = new StreamGeometry();
            using (var c = path.Open())
            {
                const int steps = 40;
                c.BeginFigure(new Point(a, ground), false);
                for (var s = 1; s <= steps; s++) { var w = Math.PI * part * s / steps; c.LineTo(new Point(a + rx * (1 - Math.Cos(w)), ground - ry * Math.Sin(w))); }
                c.EndFigure(false);
            }
            var ink = i % 3 == 0 ? glow : Inks[i % Inks.Length];
            g.DrawGeometry(null, new Pen(new SolidColorBrush(ink, 0.18), 6, lineCap: PenLineCap.Round), path);
            g.DrawGeometry(null, new Pen(new SolidColorBrush(ink, 0.9), 1.8, lineCap: PenLineCap.Round), path);
            var tip = new Point(a + rx * (1 - Math.Cos(Math.PI * part)), ground - ry * Math.Sin(Math.PI * part));
            if (part < 1) g.DrawEllipse(new SolidColorBrush(ink), null, tip, 3.4, 3.4);
        }
        for (var i = 0; i < 66; i++)
        {
            var hit = arcs.Select((a, n) => (a, n)).Any(p => p.a.A == i && Part(0.4 + 0.33 * p.n, 0.2) > 0 || p.a.B == i && Part(0.4 + 0.33 * p.n, 1.1) >= 1);
            var high = 7 + 9 * ScenePainter.Hash(i, 5);
            g.DrawRectangle(hit ? Look("BsAccent") : Look("BsMuted", 0.45), null, new Rect(X(i) - 1.8, ground + 6, 3.6, high), 1.8, 1.8);
        }
    }

    void Devices(DrawingContext g)
    {
        // a computer and a phone
        Page(g, new Rect(52, 30, 212, 134), 12);
        g.DrawRectangle(Look("BsBorder"), null, new Rect(138, 164, 40, 14)); g.DrawRectangle(Look("BsBorder"), null, new Rect(112, 176, 92, 6), 3, 3);
        Page(g, new Rect(316, 42, 78, 142), 14);
        g.DrawRectangle(Look("BsBorder"), null, new Rect(343, 174, 24, 3), 1.5, 1.5);
        double[] wide = [150, 172, 128, 160, 96];
        for (var i = 0; i < 5; i++)
        {
            var y = 54 + i * 21;
            // a line marked on the computer travels to the phone and is marked there too; then one from the phone comes back
            var (here, there) = i switch { 1 => (Part(0.5, 0.7), Part(2.2, 0.6)), 3 => (Part(4.6, 0.6), Part(3.0, 0.6)), _ => (0d, 0d) };
            var ink = Inks[i == 1 ? 0 : 2];
            if (here > 0) g.DrawRectangle(new SolidColorBrush(ink, 0.6), null, new Rect(68, y - 8, (wide[i] + 8) * here, 16), 4, 4);
            if (there > 0) g.DrawRectangle(new SolidColorBrush(ink, 0.6), null, new Rect(324, y + 8, (wide[i] * 0.33 + 8) * there, 14), 4, 4);
            g.DrawRectangle(Look("BsText", 0.42), null, new Rect(72, y - 3, wide[i], 6), 3, 3);
            g.DrawRectangle(Look("BsText", 0.42), null, new Rect(328, y + 12.5, wide[i] * 0.33, 5), 2.5, 2.5);
        }
        Travel(g, new Point(250, 76), new Point(330, 90), 1.3, Inks[0]);
        Travel(g, new Point(330, 132), new Point(240, 118), 3.7, Inks[2]);
    }

    /// <summary>A light that flies in a low bow from one device to the other.</summary>
    void Travel(DrawingContext g, Point from, Point to, double at, Color ink)
    {
        var t = Math.Clamp((Now - at) / 0.95, 0, 1);
        if (t is <= 0 or >= 1) return;
        for (var i = 0; i < 9; i++)
        {
            var u = Math.Clamp(t - i * 0.03, 0, 1); u = u * u * (3 - 2 * u);
            var p = new Point(from.X + (to.X - from.X) * u, from.Y + (to.Y - from.Y) * u - 34 * Math.Sin(Math.PI * u));
            g.DrawEllipse(new SolidColorBrush(ink, 0.95 - 0.1 * i), null, p, 6 - 0.55 * i, 6 - 0.55 * i);
        }
    }
}
