using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// Turning the chapter moves the text sideways, as pages do: after "next" the old page leaves to the left and the new one comes in from the
/// right, after "back" the other way round. The new one is built while nothing is to be seen, so the work of building it does not make the
/// movement stutter. Any other jump (a search hit, a link)
/// lets the chapter rise a little from below, as before. Without animations the text changes at once; "Reduced motion" halves the way.
/// </summary>
public partial class MainWindow
{
    const double PageOutMs = 130, PageInMs = 360;

    /// <summary>The direction of the last step to another chapter (-1 back, 1 on, 0 a jump): the new chapter comes in from that side.</summary>
    int _chapterStep;
    /// <summary>The page is out of sight (it left, or the new one waits aside): the next chapter drawn, or a failed load, brings it in.</summary>
    bool _pageAway;
    DateTime _pageLeftAt;

    double PageWay => _phone ? Math.Max(140, ReaderScroll.Bounds.Width * 0.5) : 130;

    /// <summary>Moves the text and the arrows of the reading paths beside it; <paramref name="ms"/> 0 = at once.</summary>
    void MovePage(double dx, double dy, double opacity, double ms, Easing? ease = null)
    {
        foreach (var c in new Control[] { ReaderPanel, PathMargin })
        {
            c.Transitions = ms <= 0 ? null :
            [
                new DoubleTransition { Property = OpacityProperty, Duration = Motion.D(ms * 0.75), Easing = ease ?? Motion.EaseOut },
                new TransformOperationsTransition { Property = RenderTransformProperty, Duration = Motion.D(ms), Easing = ease ?? Motion.EaseOut },
            ];
            c.Opacity = opacity;
            c.RenderTransform = TransformOperations.Parse(FormattableString.Invariant($"translate({dx:0.##}px, {dy:0.##}px)"));
        }
    }

    /// <summary>After "next" or "back": the page on the screen leaves. Done when it is gone (at once for a jump and without animations).</summary>
    Task SlideChapterOutAsync()
    {
        if (_chapterStep == 0 || !_settings.Animations || _resume is not null || !ReaderHost.IsVisible || ReaderPanel.Children.Count == 0) return Task.CompletedTask;
        if (!_pageAway)
        {
            _pageAway = true; _pageLeftAt = DateTime.UtcNow;
            MovePage(-_chapterStep * Motion.A(PageWay), 0, 0, PageOutMs, new CubicEaseIn());
        }
        var rest = Motion.Ms(PageOutMs) - (DateTime.UtcNow - _pageLeftAt);   // paging on quickly does not start the wait again
        return rest > TimeSpan.Zero ? Task.Delay(rest) : Task.CompletedTask;
    }

    /// <summary>The new chapter waits, unseen, on the side it will come from while it is built.</summary>
    void PlaceChapterAside()
    {
        var step = _chapterStep;
        _chapterStep = 0;
        if (!_settings.Animations) { _pageAway = false; MovePage(0, 0, 1, 0); return; }
        _pageAway = true;
        MovePage(step * Motion.A(PageWay), step == 0 ? Motion.A(12) : 0, 0, 0);
    }

    /// <summary>The chapter is built: it glides to its place (posted, so that it is laid out first).</summary>
    void SlideChapterIn()
    {
        if (!_pageAway) return;
        _pageAway = false;
        Dispatcher.UIThread.Post(() => { if (!_pageAway) MovePage(0, 0, 1, PageInMs); }, DispatcherPriority.Background);
    }

    /// <summary>Whether there is a chapter in that direction (none before the first book and after the last).</summary>
    bool CanStepChapter(int delta)
    {
        if (BookBox.SelectedItem is not BookInfo book || _books.Count == 0) return false;
        var chapter = (int)(ChapterBox.Value ?? 1) + delta;
        return chapter < 1 ? _books[0].Id != book.Id : chapter <= book.NumberOfChapters || _books[^1].Id != book.Id;
    }

    /// <summary>The page follows the finger that swipes it (with a pull against it where there is no further chapter).</summary>
    void PullPage(double dx)
    {
        if (!CanStepChapter(dx < 0 ? 1 : -1)) dx *= 0.25;
        MovePage(Motion.A(dx), 0, 1 - 0.5 * Math.Min(1, Math.Abs(dx) / Math.Max(1, ReaderScroll.Bounds.Width)), 0);
    }
}
