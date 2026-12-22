using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace BibleStudy.App;

/// <summary>
/// Marked words in the reading text: they carry no background of their own, <see cref="ReaderTextBlock"/> draws one plain ground with slightly
/// round corners under each line of a mark (backgrounds of the words themselves have square corners at every word).
/// </summary>
public sealed class InkRun(string text) : Run(text)
{
    public IBrush? Ink { get; init; }
    /// <summary>The most important part of a verse that is marked as a whole: a stronger color.</summary>
    public bool Core { get; init; }
    public long MarkId { get; init; }
}

/// <summary>The ground under marked words: one color, as high as the letters of the font, with slightly round corners.</summary>
static class MarkerInk
{
    const double Corner = 4, Beside = 1.5;

    /// <summary>One ground for each line of the text: the parts of a line joined, as high as a line of the font by itself (the spacing of the layout does not belong to it).</summary>
    public static List<Rect> Lines(TextLayout layout, int start, int length, Typeface font, double fontSize)
    {
        var lines = new List<Rect>();
        foreach (var p in layout.HitTestTextRange(start, length))
        {
            if (p.Width <= 0) continue;
            if (lines.Count > 0 && Math.Abs(lines[^1].Center.Y - p.Center.Y) < p.Height / 2) lines[^1] = lines[^1].Union(p);
            else lines.Add(p);
        }
        if (lines.Count == 0) return lines;
        using var plain = new TextLayout("x", font, fontSize, Brushes.Black);
        var (height, above) = (plain.Height, plain.Baseline);
        return [.. lines.Select(l =>
        {
            double top = 0, right = l.Right, foot = l.Center.Y - height / 2 + above;
            foreach (var line in layout.TextLines)
            {
                if (l.Center.Y < top + line.Height) { foot = top + line.Baseline; right = Math.Min(right, line.Start + line.Width); break; }   // (not under the space at the end of a line)
                top += line.Height;
            }
            return new Rect(l.X, foot - above, Math.Max(1, right - l.X), height);
        })];
    }

    /// <param name="edge">Where the text begins on the left: the block cuts off what lies outside, and with it the round corners.</param>
    /// <param name="part">How much of the line is marked yet (0..1, from the left).</param>
    public static void Draw(DrawingContext context, Rect line, double edge, double part, IBrush? ink)
    {
        var left = Math.Max(edge, line.X - Beside);
        context.DrawRectangle(ink, null, new Rect(left, line.Y, line.X + line.Width * part + Beside - left, line.Height), Corner, Corner);
    }
}
