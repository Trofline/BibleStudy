using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// On a phone a quick swipe sideways over the reading text turns the chapter, as the pages of a book: to the left the next chapter, to the
/// right the one before. Before, only the arrows in the bar did it, and a swipe did nothing. The page follows the finger; let go early, or
/// moved back, it returns to its place. A move that starts slowly, one held first (that marks words) or one that is mostly up or down
/// (scrolling) is left alone.
/// </summary>
public partial class MainWindow
{
    IPointer? _swipePointer;
    Point _swipeStart;
    DateTime _swipeAt;
    bool _pullingPage;

    void InitChapterSwipe()
    {
        if (!AppPlatform.IsMobile) return;
        AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs e) =>
        {
            LetPageGo();   // a second finger ends the swipe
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
        AddHandler(PointerMovedEvent, (object? _, PointerEventArgs e) =>
        {
            if (e.Pointer != _swipePointer || !_settings.Animations) return;
            var d = e.GetPosition(this) - _swipeStart;
            if (!_pullingPage)
            {
                if (Math.Abs(d.X) < 18 || Math.Abs(d.Y) > Math.Abs(d.X) * 0.5 || (DateTime.UtcNow - _swipeAt).TotalMilliseconds > 350) return;
                if (_drag is not null || _pageAway || _sheetLayer is { IsVisible: true } || SidePanel.IsVisible) return;
                _pullingPage = true;
                e.Pointer.Capture(ReaderScroll);   // the text does not scroll up or down under a page being turned
            }
            PullPage(d.X);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        ReaderScroll.AddHandler(PointerCaptureLostEvent, (_, _) => LetPageGo(), handledEventsToo: true);   // the system took the finger away (a call, a gesture of its own)
        AddHandler(PointerReleasedEvent, (object? _, PointerReleasedEventArgs e) =>
        {
            if (e.Pointer != _swipePointer) return;
            _swipePointer = null;
            var d = e.GetPosition(this) - _swipeStart;
            var ms = (DateTime.UtcNow - _swipeAt).TotalMilliseconds;
            var far = Math.Max(80, Bounds.Width * 0.22);
            if (_pullingPage)
            {
                var step = d.X < 0 ? 1 : -1;
                if (Math.Abs(d.X) < (ms < 250 ? 48 : far) || !CanStepChapter(step)) { LetPageGo(); return; }
                _pullingPage = false;
                _ = StepChapterAsync(step);
                return;
            }
            if (ms > 600) return;   // held or slow: marking words, not turning
            if (Math.Abs(d.X) < far || Math.Abs(d.Y) > Math.Abs(d.X) * 0.5) return;
            if (_sheetLayer is { IsVisible: true } || SidePanel.IsVisible && _phone) return;
            _ = StepChapterAsync(d.X < 0 ? 1 : -1);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>The page that followed a finger goes back to its place.</summary>
    void LetPageGo()
    {
        if (!_pullingPage) return;
        _pullingPage = false; _swipePointer = null;
        if (!_pageAway) MovePage(0, 0, 1, 300);
    }
}
