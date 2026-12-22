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

    // ---- the strokes of the marker ----------------------------------------------------------------------------------------

    HashSet<long>? _drawing;   // the marks that are being drawn right now
    double _drawn = 1;

    /// <summary>The marks <paramref name="ids"/> are drawn as if with a pen, from the first word to the last.</summary>
    public void DrawMarks(HashSet<long> ids)
    {
        var letters = Inlines?.OfType<InkRun>().Where(r => ids.Contains(r.MarkId)).Sum(r => r.Text?.Length ?? 0) ?? 0;
        if (letters == 0 || !Motion.Enabled()) return;
        _drawing = ids; _drawn = 0;
        Motion.Run(this, Math.Clamp(180 + letters * 5, 260, 720), t => { _drawn = t; InvalidateVisual(); }, () => { _drawing = null; InvalidateVisual(); });
    }

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        if (Inlines?.Any(i => i is InkRun) == true) DrawInk(context, origin);
        base.RenderTextLayout(context, origin);
    }

    void DrawInk(DrawingContext context, Point origin)
    {
        // neighbouring pieces of one mark are one stroke (a footnote letter between them does not lift the pen, the end of a line of a poem does)
        var strokes = new List<(InkRun Run, int Start, int End)>();
        var at = 0;
        foreach (var inline in Inlines!)
        {
            if (inline is not Run { Text: { } text }) { at++; continue; }
            if (inline is InkRun ink)
            {
                if (strokes.Count > 0 && strokes[^1] is var last && last.Run.MarkId == ink.MarkId && last.Run.Core == ink.Core && at - last.End <= 3 && !_breaks.Contains(last.End)) strokes[^1] = (last.Run, last.Start, at + text.Length);
                else strokes.Add((ink, at, at + text.Length));
            }
            else if (text.Length > 0 && text[0] == '\n') _breaks.Add(at);
            at += text.Length;
        }
        _breaks.Clear();
        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        // the text block draws without smoothing (see VerseCell); a stroke has soft edges
        using var smooth = context.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Antialias });
        var fresh = _drawing is { } d ? strokes.Where(s => d.Contains(s.Run.MarkId)).Sum(s => s.End - s.Start) * _drawn : 0;   // letters the pen has passed
        foreach (var (run, start, end) in strokes)
        {
            var shown = 1.0;
            if (_drawing?.Contains(run.MarkId) == true) { shown = Math.Clamp(fresh / Math.Max(1, end - start), 0, 1); fresh -= end - start; }
            if (shown <= 0) continue;
            var rects = MarkerInk.Lines(TextLayout, start, end - start, FontSize);
            var left = rects.Sum(r => r.Width) * shown;
            for (var i = 0; i < rects.Count && left > 0; i++)
            {
                var r = rects[i];
                var part = Math.Min(1, left / Math.Max(1, r.Width)); left -= r.Width;
                var rtl = FlowDirection == Avalonia.Media.FlowDirection.RightToLeft;
                MarkerInk.Draw(context, r.Translate(origin), rtl ? 1 : part, run.Ink, run.Core, dark, (int)(run.MarkId * 31 + i * 7));
            }
        }
    }

    readonly HashSet<int> _breaks = [];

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
