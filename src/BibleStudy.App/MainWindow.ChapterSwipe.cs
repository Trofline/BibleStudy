using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// On a phone a quick swipe sideways over the reading text turns the chapter, as the pages of a book: to the left the next chapter, to the
/// right the one before. Before, only the arrows in the bar did it, and a swipe did nothing. A slow move, one held first (that marks
/// words) or one that is mostly up or down (scrolling) is left alone.
/// </summary>
public partial class MainWindow
{
    IPointer? _swipePointer;
    Point _swipeStart;
    DateTime _swipeAt;

    void InitChapterSwipe()
    {
        if (!AppPlatform.IsMobile) return;
        AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs e) =>
        {
            _swipePointer = null;
            if (!_phone || e.Pointer.Type != PointerType.Touch || !ReaderHost.IsVisible || e.Source is not Visual source) return;
            if (!ReaderScroll.IsVisualAncestorOf(source)) return;
            // a row of its own that scrolls sideways (wide original text, a table) keeps the swipe
            for (var v = source; v is not null && v != ReaderScroll; v = v.GetVisualParent())
                if (v is ScrollViewer { HorizontalScrollBarVisibility: not Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled } sv && sv.Extent.Width > sv.Viewport.Width + 1) return;
            _swipePointer = e.Pointer;
            _swipeStart = e.GetPosition(this);
            _swipeAt = DateTime.UtcNow;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, (object? _, PointerReleasedEventArgs e) =>
        {
            if (e.Pointer != _swipePointer) return;
            _swipePointer = null;
            var d = e.GetPosition(this) - _swipeStart;
            if ((DateTime.UtcNow - _swipeAt).TotalMilliseconds > 600) return;   // held or slow: marking words, not turning
            if (Math.Abs(d.X) < Math.Max(80, Bounds.Width * 0.22) || Math.Abs(d.Y) > Math.Abs(d.X) * 0.5) return;
            if (_sheetLayer is { IsVisible: true } || SidePanel.IsVisible && _phone) return;
            _ = StepChapterAsync(d.X < 0 ? 1 : -1);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
    }
}
