using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;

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
