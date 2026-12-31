using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The text of a verse. Avalonia (12.1) breaks the text into lines again in every arrange of a text block, even when it is arranged with the
/// width it was just measured with, and the next measure then breaks it a third time (the arrange left a finite height as its constraint):
/// every verse of a chapter was laid out two or three times when the chapter was shown, the window resized or the side panel slid. Here the
/// lines of the measure are kept when the width is the same; they are the same lines (a verse is never given less height than it asked for,
/// so no line is cut off), and a block with controls inside its text is arranged as before.
/// </summary>
public class ReaderTextBlock : SelectableTextBlock
{
    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    protected override Size ArrangeOverride(Size finalSize)
    {
        var padding = Padding;
        if (UseLayoutRounding) padding = LayoutHelper.RoundLayoutThickness(padding, LayoutHelper.GetLayoutScale(this));
        var available = finalSize.Deflate(padding);
        if (available.Width == _constraint.Width && available.Height >= DesiredSize.Height - Margin.Top - Margin.Bottom - padding.Top - padding.Bottom - 0.5
            && !HasEmbeddedControls())
            return finalSize;
        return base.ArrangeOverride(finalSize);
    }

    // ---- marked words ----------------------------------------------------------------------------------------

    HashSet<long>? _drawing;   // the marks that are being drawn right now
    double _drawn = 1;

    /// <summary>The marks <paramref name="ids"/> fill with their color from the left to the right, from the first word to the last.</summary>
    public void DrawMarks(HashSet<long> ids)
    {
        var letters = Inlines?.OfType<InkRun>().Where(r => ids.Contains(r.MarkId)).Sum(r => r.Text?.Length ?? 0) ?? 0;
        if (letters == 0 || !Motion.Enabled()) return;
        _drawing = ids; _drawn = 0;
        Motion.Run(this, Math.Clamp(240 + letters * 6, 340, 900), t => { _drawn = t; InvalidateVisual(); }, () => { _drawing = null; InvalidateVisual(); });
    }

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        if (Inlines?.Any(i => i is InkRun) == true) DrawInk(context, origin);
        if (Keywords.Count > 0) DrawKeywords(context, origin);
        base.RenderTextLayout(context, origin);
    }

    void DrawInk(DrawingContext context, Point origin)
    {
        // neighbouring pieces of one mark are one stroke (a footnote letter or the sign of a key word between them does not lift the pen, the end of a line of a poem does)
        var strokes = new List<(InkRun Run, int Start, int End)>();
        var at = 0;
        foreach (var inline in Inlines!)
        {
            if (inline is not Run { Text: { } text }) { at++; continue; }
            if (inline is InkRun ink)
            {
                if (strokes.Count > 0 && strokes[^1] is var last && last.Run.MarkId == ink.MarkId && last.Run.Core == ink.Core && at - last.End <= 8 && !_breaks.Contains(last.End)) strokes[^1] = (last.Run, last.Start, at + text.Length);
                else strokes.Add((ink, at, at + text.Length));
            }
            else if (text.Length > 0 && text[0] == '\n') _breaks.Add(at);
            at += text.Length;
        }
        _breaks.Clear();
        // the text block draws without smoothing (see VerseCell); round corners need it
        using var smooth = context.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Antialias });
        var fresh = _drawing is { } d ? strokes.Where(s => d.Contains(s.Run.MarkId)).Sum(s => s.End - s.Start) * _drawn : 0;   // letters the pen has passed
        var font = new Typeface(FontFamily, FontStyle, FontWeight);
        foreach (var (run, start, end) in strokes)
        {
            var shown = 1.0;
            if (_drawing?.Contains(run.MarkId) == true) { shown = Math.Clamp(fresh / Math.Max(1, end - start), 0, 1); fresh -= end - start; }
            if (shown <= 0) continue;
            var rects = MarkerInk.Lines(TextLayout, start, end - start, font, FontSize);
            var left = rects.Sum(r => r.Width) * shown;
            for (var i = 0; i < rects.Count && left > 0; i++)
            {
                var r = rects[i];
                var part = Math.Min(1, left / Math.Max(1, r.Width)); left -= r.Width;
                var rtl = FlowDirection == Avalonia.Media.FlowDirection.RightToLeft;
                MarkerInk.Draw(context, r.Translate(origin), origin.X, rtl ? 1 : part, run.Ink);
            }
        }
    }

    readonly HashSet<int> _breaks = [];

    // ---- key words -------------------------------------------------------------------------------------------

    /// <summary>The key words of the verse (see MainWindow.Keywords), from left to right.</summary>
    internal IReadOnlyList<KeywordSpot> Keywords = [];

    /// <summary>How large the sign before a key word is, and the room it takes with the gap to the word.</summary>
    internal static (double Size, double Room) SignOf(double fontSize) => (Math.Round(fontSize * 0.68), Math.Round(fontSize * 0.68) + Math.Round(fontSize * 0.16));

    void DrawKeywords(DrawingContext context, Point origin)
    {
        using var smooth = context.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Antialias });
        var font = new Typeface(FontFamily, FontStyle, FontWeight);
        var rtl = FlowDirection == Avalonia.Media.FlowDirection.RightToLeft;
        var (size, _) = SignOf(FontSize);
        foreach (var k in Keywords)
        {
            var lines = MarkerInk.Lines(TextLayout, k.Shape is null ? k.Start : k.Sign, k.End - (k.Shape is null ? k.Start : k.Sign), font, FontSize);
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i].Translate(origin).Inflate(new Thickness(0, 0, 1, 0));
                context.DrawRectangle(k.Ground, null, line, 4, 4);
                context.DrawRectangle(k.Ink, null, new Rect(line.X + 1, line.Bottom - 2, Math.Max(1, line.Width - 2), 2), 1, 1);
                if (i > 0 || k.Shape is not { } shape) continue;
                var x = rtl ? line.Right - size - 2 : line.X + 2;
                KeywordSign.Draw(context, shape, k.Ink, new Rect(x, line.Y + (line.Height - size) / 2 - 0.5, size, size));
            }
        }
    }

    bool HasEmbeddedControls()
    {
        if (Inlines is not { Count: > 0 } inlines) return false;
        foreach (var inline in inlines) if (inline is InlineUIContainer || inline is Span { Inlines.Count: > 0 } s && Contains(s)) return true;
        return false;
        static bool Contains(Span span)
        {
            foreach (var inline in span.Inlines) if (inline is InlineUIContainer || inline is Span { Inlines.Count: > 0 } s && Contains(s)) return true;
            return false;
        }
    }
}
