using Avalonia;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.VisualTree;
using BibleStudy.Core;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>The landscape of the book behind the head of a chapter (<see cref="BookScene"/>); it scrolls away with the head.</summary>
public partial class MainWindow
{
    void ShowReaderScene(BookInfo book, int chapter)
    {
        var on = _settings.BookScenes && _settings.ChapterHeading && !_independent;
        ReaderScene.IsVisible = on;
        FitReaderScene();
        ReaderScene.Show(on ? SceneOf(_books, book, chapter, card: false) : null);
        var from = _openedFrom; _openedFrom = null;
        if (from is { } card && on)
        {
            if (this.TranslatePoint(card.Position, ReaderScroll) is { } at) ReaderScene.GrowFrom(new Rect(at, card.Size), 22);
        }
        MoveReaderScene();
    }

    /// <summary>From the top of the page (under the glass bar, which bends it at its rim) to a little below the chips of the head.</summary>
    void FitReaderScene()
    {
        ReaderScene.Height = ReaderPanel.Margin.Top + (_phone ? 262 : 268);
        SpreadReaderScene();
        ReaderScene.LifeTop = SceneLife.GlassTop = _glassTop;   // nothing moves under the glass bar: the glass would be made anew for every step
    }

    /// <summary>
    /// Beside the graph of the cross references the landscape runs on behind the threads to the edge of the reader, as one picture; it ended
    /// there with a hard edge. It scrolls with the text, so the view of the text lets it through on that side, and only on that side.
    /// </summary>
    void SpreadReaderScene()
    {
        if (ReaderScroll.GetVisualDescendants().OfType<ScrollContentPresenter>().FirstOrDefault() is not { } view) return;   // not laid out yet
        var beside = ThreadPane.IsVisible && ReaderScene.IsVisible ? Math.Max(0, ReaderHost.Bounds.Width - ReaderScroll.Bounds.Right) : 0;
        ReaderScene.Margin = new Thickness(0, 0, -beside, 0); ReaderScene.Beside = beside;
        ReaderScroll.ClipToBounds = view.ClipToBounds = beside <= 0;
        ReaderScroll.Clip = beside <= 0 ? null : new RectangleGeometry(new Rect(0, 0, ReaderScroll.Bounds.Width + beside, ReaderScroll.Bounds.Height));
    }

    /// <summary>
    /// While the head scrolls away the landscape stays behind it a little and grows faint, as something far away does. Only its place and
    /// its opacity change, the picture is not drawn again. With the animations off it scrolls with the text.
    /// </summary>
    void MoveReaderScene()
    {
        if (!ReaderScene.IsVisible) return;
        var y = Motion.Enabled() ? Math.Max(0, ReaderScroll.Offset.Y) : 0;
        if (y > ReaderScene.Height * 1.5) y = ReaderScene.Height * 1.5;   // long gone: nothing changes any more
        if (_sceneShift.Y == Motion.A(0.38) * y) return;
        _sceneShift.Y = Motion.A(0.38) * y;
        ReaderScene.RenderTransform ??= _sceneShift;
        ReaderScene.Opacity = Math.Clamp(1 - y / ReaderScene.Height, 0, 1);
    }

    /// <summary>Where the card of the book stood on the start page (in this window) when a chapter was opened from it: the landscape of the chapter opens out of it.</summary>
    Rect? _openedFrom;

    readonly TranslateTransform _sceneShift = new();

    internal static BookScene.Spec SceneOf(IReadOnlyList<BookInfo> books, BookInfo book, int chapter, bool card)
    {
        Season? season = BookScene.FollowsSeason() ? Season.Now : null;
        return new(BookCategories.Of(book.Id), BookColorAt(books, book.Id), book.NumberOfChapters <= 1 ? 0.5 : (chapter - 1.0) / (book.NumberOfChapters - 1), book.Order * 31, card, Hour: BookScene.HourNow,
            Season: season, Weather: WeatherOf(book.Id, chapter));
    }

    /// <summary>Rain or snow in the landscape of a chapter; it belongs to what moves there, so without movement there is none.</summary>
    internal static Weather WeatherOf(string book, int chapter) =>
        BookScene.HasWeather() && SceneLife.Enabled() && Motion.Enabled() ? SceneWeather.Of(book, chapter, Season.Now, DateTime.Today) : Weather.None;
}
