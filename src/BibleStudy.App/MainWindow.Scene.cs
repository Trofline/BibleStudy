using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>The landscape of the book behind the head of a chapter (<see cref="BookScene"/>); it scrolls away with the head.</summary>
public partial class MainWindow
{
    void ShowReaderScene(BookInfo book, int chapter)
    {
        var on = _settings.BookScenes && _settings.ChapterHeading && !_independent;
        ReaderScene.IsVisible = on;
        ReaderScene.Show(on ? SceneOf(_books, book, chapter, card: false) : null);
        FitReaderScene();
    }

    /// <summary>From the top of the page (under the glass bar, which bends it at its rim) to a little below the chips of the head.</summary>
    void FitReaderScene() => ReaderScene.Height = ReaderPanel.Margin.Top + (_phone ? 262 : 268);

    internal static BookScene.Spec SceneOf(IReadOnlyList<BookInfo> books, BookInfo book, int chapter, bool card) =>
        new(BookCategories.Of(book.Id), BookColorAt(books, book.Id), book.NumberOfChapters <= 1 ? 0.5 : (chapter - 1.0) / (book.NumberOfChapters - 1), book.Order * 31, card);
}
