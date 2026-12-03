using Avalonia;
using Avalonia.Controls;

namespace BibleStudy.App;

/// <summary>
/// The side panel unfolds instead of popping up: opening, it slides in from the right edge of the window while the reader makes room;
/// closing, it slides back out to the right and is gone. (Desktop, with animations on; the phone keeps its own sheet.)
/// The slide only moves the drawn panel (a render transform): the window is laid out once when the slide starts (opening) or ends (closing),
/// not in every frame. (Sliding by the margin re-laid out the whole reader in each frame and the whole window dropped to about 60 frames a second.)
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
        var m = new Thickness(0, -_sideLift + gap, gap, gap);
        if (SidePanel.Margin != m) SidePanel.Margin = m;
        var s = new Thickness(0, -_sideLift, 0, 0);
        if (SideSplitter.Margin != s) SideSplitter.Margin = s;
        ApplySideShift();
    }

    readonly Avalonia.Media.TranslateTransform _sideShift = new(), _splitShift = new();

    /// <summary>Moves only the drawing of the panel (and its edge) out to the right; no layout.</summary>
    void ApplySideShift()
    {
        if (!ReferenceEquals(SidePanel.RenderTransform, _sideShift)) SidePanel.RenderTransform = _sideShift;
        if (!ReferenceEquals(SideSplitter.RenderTransform, _splitShift)) SideSplitter.RenderTransform = _splitShift;
        var x = Math.Round(_sideSlide * RenderScale()) / RenderScale();
        _sideShift.X = x; _splitShift.X = x;
    }

    double RenderScale() => TopLevel.GetTopLevel(this)?.RenderScaling is > 0 and var r ? r : 1;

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
            ApplySideShift();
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
