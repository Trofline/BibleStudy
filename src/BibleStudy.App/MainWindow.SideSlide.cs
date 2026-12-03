using Avalonia;
using Avalonia.Controls;

namespace BibleStudy.App;

/// <summary>
/// The side panel unfolds instead of popping up: opening, it slides in from the right edge of the window while the reader makes room;
/// closing, it slides back out to the right and is gone. (Desktop, with animations on; the phone keeps its own sheet.)
/// The slide is a negative right margin: the panel keeps its width and only part of it lies inside the window, so its content does not squeeze.
/// </summary>
public partial class MainWindow
{
    double _sideSlide;     // how much of the panel is still outside the window (DIP)
    double _sideLift;      // how far the panel reaches up under the floating glass reading bar
    int _sideSlideRun;     // a newer slide stops an older one
    bool _sideClosing;

    void ApplySideMargin()
    {
        // (with the Glassy Look the panel floats as a sheet: a gap around it; closed it slides out by its width and that gap)
        var gap = SideGap;
        SidePanel.Margin = new Thickness(0, -_sideLift + gap, gap - _sideSlide, gap);
        SideSplitter.Margin = new Thickness(0, -_sideLift, 0, 0);
    }

    bool SideSlides => _settings.Animations && !IsPhone && TopLevel.GetTopLevel(this) is not null && IsVisible;

    /// <summary>Opens or closes the panel; <paramref name="show"/> and <paramref name="hide"/> do what opening and closing mean apart from the movement.</summary>
    void SlideSide(bool open, Action show, Action hide)
    {
        var run = ++_sideSlideRun;
        if (!SideSlides)
        {
            _sideSlide = 0; _sideClosing = false; ApplySideMargin();
            if (open) show(); else hide();
            return;
        }
        var width = Math.Max(1, SidePanel.Width is > 0 and var w ? w : SidePanel.Bounds.Width) + SideGap;
        double from, to;
        if (open)
        {
            // from wherever it is (closed: all the way out; halfway out from a closing that was cut short)
            from = SidePanel.IsVisible ? _sideSlide : width;
            to = 0;
            _sideSlide = from; ApplySideMargin();
            show();
        }
        else
        {
            from = _sideSlide; to = width;
        }
        _sideClosing = !open;
        var ms = Motion.D(open ? 300 : 240).TotalMilliseconds;
        var start = (TimeSpan?)null;
        void Frame(TimeSpan now)
        {
            if (run != _sideSlideRun) return;
            start ??= now;
            var t = Math.Clamp((now - start.Value).TotalMilliseconds / ms, 0, 1);
            // opening eases out (fast, then settles into place), closing eases in and out
            var e = open ? 1 - Math.Pow(1 - t, 3) : t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
            _sideSlide = from + (to - from) * e;
            ApplySideMargin();
            if (t < 1) { Motion.NextFrame(SidePanel, Frame); return; }
            _sideSlide = 0; _sideClosing = false;
            if (!open) hide();
            ApplySideMargin();
        }
        Motion.NextFrame(SidePanel, Frame);
        // (if the screen sends no frames, the panel still ends where it should)
        Avalonia.Threading.DispatcherTimer.RunOnce(() =>
        {
            if (run != _sideSlideRun || (!_sideClosing && _sideSlide == 0)) return;
            ++_sideSlideRun;
            _sideSlide = 0; _sideClosing = false;
            if (!open) hide();
            ApplySideMargin();
        }, TimeSpan.FromMilliseconds(ms + 400));
    }
}
