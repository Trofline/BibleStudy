using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace BibleStudy.App;

/// <summary>Marked words in the reading text: they carry no background of their own, <see cref="ReaderTextBlock"/> draws the stroke of a marker under them.</summary>
public sealed class InkRun(string text) : Run(text)
{
    public Color Ink { get; init; }
    /// <summary>The most important part of a verse that is marked as a whole: a stronger stroke.</summary>
    public bool Core { get; init; }
    public long MarkId { get; init; }
}

/// <summary>
/// The stroke of a text marker: a band behind the words with a soft rim, ends that are never quite straight and edges that waver by a
/// fraction of a point, as a felt pen leaves them. Always the same for the same mark.
/// </summary>
static class MarkerInk
{
    /// <summary>One band for each line of the text: the parts of a line joined, only as high as the letters on their base line (a line of the layout is higher, its spacing belongs to it).</summary>
    public static List<Rect> Lines(Avalonia.Media.TextFormatting.TextLayout layout, int start, int length, double fontSize)
    {
        var lines = new List<Rect>();
        foreach (var p in layout.HitTestTextRange(start, length))
        {
            if (p.Width <= 0) continue;
            if (lines.Count > 0 && Math.Abs(lines[^1].Center.Y - p.Center.Y) < p.Height / 2) lines[^1] = lines[^1].Union(p);
            else lines.Add(p);
        }
        return [.. lines.Select(l =>
        {
            double top = 0, foot = l.Center.Y + fontSize * 0.3;
            foreach (var line in layout.TextLines)
            {
                if (l.Center.Y < top + line.Height) { foot = top + line.Baseline; break; }
                top += line.Height;
            }
            return new Rect(l.X, foot - fontSize * 0.85, l.Width, fontSize * 1.16);
        })];
    }

    /// <param name="part">How much of the band is drawn yet (0..1, from the left).</param>
    public static void Draw(DrawingContext context, Rect line, double part, Color color, bool core, bool dark, int seed)
    {
        var strength = core ? (dark ? 0.80 : 0.88) : dark ? 0.45 : 0.55;
        var band = new Rect(line.X - 2, line.Y, line.Width * part + 4, line.Height);
        // a faint rim around the band, the band itself, and a little more ink along its foot
        context.DrawGeometry(new ImmutableSolidColorBrush(color, strength * 0.28), null, Shape(band.Inflate(1.3), seed));
        context.DrawGeometry(new ImmutableSolidColorBrush(color, strength * 0.88), null, Shape(band, seed));
        if (!core) context.DrawGeometry(new ImmutableSolidColorBrush(color, strength * 0.20), null, Shape(new Rect(band.X + 1.5, band.Bottom - band.Height * 0.30, Math.Max(1, band.Width - 3), band.Height * 0.26), seed + 3));
    }

    static StreamGeometry Shape(Rect r, int seed)
    {
        double Off(int i, double by) => (ScenePainter.Hash(i, seed) - 0.5) * 2 * by;
        var g = new StreamGeometry();
        using var c = g.Open();
        var round = Math.Min(4, Math.Min(r.Width / 3, r.Height / 3));
        var slant = 1.4 + Off(1, 1.0);
        var steps = Math.Max(1, (int)(r.Width / 70));
        // along the top, around the end, back along the foot
        c.BeginFigure(new Point(r.X + slant + round, r.Y + Off(2, 0.5)), true);
        for (var i = 1; i <= steps; i++)
        {
            var x = r.X + slant + round + (r.Width - slant - 2 * round) * i / steps; var mid = x - (r.Width - slant - 2 * round) / steps / 2;
            c.QuadraticBezierTo(new Point(mid, r.Y + Off(10 + i, 0.9)), new Point(x, r.Y + Off(40 + i, 0.45)));
        }
        c.QuadraticBezierTo(new Point(r.Right + Off(3, 0.6), r.Y), new Point(r.Right - 0.3, r.Y + round));
        c.LineTo(new Point(r.Right - slant, r.Bottom - round));
        c.QuadraticBezierTo(new Point(r.Right - slant - 0.4, r.Bottom), new Point(r.Right - slant - round, r.Bottom + Off(4, 0.4)));
        for (var i = 1; i <= steps; i++)
        {
            var x = r.Right - slant - round - (r.Width - slant - 2 * round) * i / steps; var mid = x + (r.Width - slant - 2 * round) / steps / 2;
            c.QuadraticBezierTo(new Point(mid, r.Bottom + Off(70 + i, 0.9)), new Point(x, r.Bottom + Off(100 + i, 0.45)));
        }
        c.QuadraticBezierTo(new Point(r.X + Off(5, 0.6), r.Bottom), new Point(r.X + 0.3, r.Bottom - round));
        c.LineTo(new Point(r.X + slant, r.Y + round));
        c.QuadraticBezierTo(new Point(r.X + slant + 0.4, r.Y), new Point(r.X + slant + round, r.Y + Off(2, 0.5)));
        c.EndFigure(true);
        return g;
    }
}
