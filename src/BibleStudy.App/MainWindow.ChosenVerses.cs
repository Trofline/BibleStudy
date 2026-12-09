using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Several chosen verses and the actions on them: a right click (or a long press) on one of several chosen verses means all of them,
/// a right click on any other verse means only that verse (it is chosen alone first). Copying, inserting into a document, a new document,
/// the reading list, learning by heart, a to-do and reading aloud all go through here, so they agree on what "the chosen verses" are.
/// </summary>
public partial class MainWindow
{
    /// <summary>The verses a verse menu works on: all chosen verses when the clicked one is among several chosen, else only the clicked one.</summary>
    List<int> MenuVerses(int verse) => _selVerses.Count > 1 && _selVerses.Contains(verse) ? [.. _selVerses.Order()] : [verse];

    /// <summary>The chosen verses in order (the shortcuts and buttons outside the menu): several chosen, or the one clicked, or none.</summary>
    List<int> ChosenVerses() => _selVerses.Count > 0 ? [.. _selVerses.Order()] : _selected is int one ? [one] : [];

    /// <summary>The place of the verses as written: "Genesis 15,2", "Genesis 15,2–4" or, not following each other, "Genesis 15,2–4, 7".</summary>
    string PlaceOf(IEnumerable<int> verses)
    {
        var parts = MarkLogic.Runs(verses).Select(x => x.From == x.To ? Label(new VerseRef(_curBook, _curChapter, x.From)) : Label(new VerseRef(_curBook, _curChapter, x.From)) + "–" + x.To).ToList();
        if (parts.Count == 0) return "";
        return parts.Count == 1 ? parts[0] : parts[0] + ", " + string.Join(", ", parts.Skip(1).Select(p => p[(p.LastIndexOf(' ') + 1)..]));
    }

    /// <summary>
    /// The text of the verses for a quotation. One verse is its text alone (as it always was); several carry their small verse numbers
    /// ("¹⁶ Denn also … ¹⁷ Denn Gott …"), and a gap between verses that do not follow each other is shown as " … ".
    /// </summary>
    string PassageQuote(IReadOnlyList<int> verses)
    {
        if (verses.Count == 1) return VerseTextOf(verses[0]).Trim();
        return string.Join(" … ", MarkLogic.Runs(verses).Select(run =>
            string.Join(" ", Enumerable.Range(run.From, run.To - run.From + 1).Select(n => (n, t: VerseTextOf(n).Trim())).Where(x => x.t.Length > 0).Select(x => Superscript(x.n) + " " + x.t))));
    }

    /// <summary>The chosen verses as a quotation block for a document: "&gt; text&#10;&gt; — place".</summary>
    string PassageQuoteBlock(IReadOnlyList<int> verses) => L("> {0}\n> — {1}\n\n", PassageQuote(verses), PlaceOf(verses));

    /// <summary>The verses onto the reading list: one entry per run of neighbouring verses ("Joh 3,16–18"), as the bookmarks do.</summary>
    void AddVersesToQueue(IReadOnlyList<int> verses) =>
        AddToQueue(BookmarkRuns(verses).Select(run => (new VerseRef(_curBook, _curChapter, run.First), BookmarkLabel(new VerseRef(_curBook, _curChapter, run.First), run.Last))));

    /// <summary>Each verse to learn by heart (the trainer asks verse by verse).</summary>
    void AddVersesToMemory(IReadOnlyList<int> verses)
    {
        foreach (var v in verses) Memory.Add(MemoryKey(new VerseRef(_curBook, _curChapter, v)), DateTime.Now);
        StatusText.Text = L("{0} zum Auswendiglernen hinzugefügt.", PlaceOf(verses));
    }

    /// <summary>One to-do for all the verses ("Joh 3,16–18 studieren"), on the first of them.</summary>
    void AddVersesTodo(IReadOnlyList<int> verses)
    {
        var place = PlaceOf(verses);
        _vault.AddTodo(L("{0} studieren", place), new VerseRef(_curBook, _curChapter, verses[0]));
        RefreshTodos();
        StatusText.Text = L("To-do zu {0} angelegt.", place);
    }
}
