using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The handle on a line between two areas: a small pill with an arrow to each side, so it is seen that the line can be dragged. It is only
/// a sign (the line under it takes the mouse) and lights up while the mouse is on the line.
/// </summary>
public static class SplitHandle
{
    /// <param name="line">What is dragged.</param>
    public static Border For(Control line)
    {
        var arrows = new Icon { Data = Geometry.Parse("M9 6l-6 6 6 6 M15 6l6 6-6 6"), IconSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var pill = new Border
        {
            Name = "SplitHandle", Width = 20, Height = 56, CornerRadius = new(10), BorderThickness = new(1), Child = arrows, IsHitTestVisible = false, ZIndex = 5,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new(-8, 0),   // (wider than the line)
        };
        var (over, held) = (false, false);
        void Paint()
        {
            var lit = over || held;
            pill.Bind(Border.BackgroundProperty, line.GetResourceObservable(lit ? "BsAccent" : "BsSurface2"));
            pill.Bind(Border.BorderBrushProperty, line.GetResourceObservable("BsAccent"));
            arrows.Bind(Avalonia.Controls.Documents.TextElement.ForegroundProperty, line.GetResourceObservable(lit ? "BsAccentFg" : "BsAccent"));
        }
        line.PointerEntered += (_, _) => { over = true; Paint(); };
        line.PointerExited += (_, _) => { over = false; Paint(); };
        line.AddHandler(InputElement.PointerPressedEvent, (_, _) => { held = true; Paint(); }, handledEventsToo: true);
        line.AddHandler(InputElement.PointerReleasedEvent, (_, _) => { held = false; Paint(); }, handledEventsToo: true);
        line.PointerCaptureLost += (_, _) => { held = false; Paint(); };
        Paint();
        return pill;
    }
}
