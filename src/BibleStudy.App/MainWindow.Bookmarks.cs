using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// The "Merkliste": verses to jump back to later. No notes, colors, folders or tags – those belong to the notes and highlights.
/// They are listed under "Alles" (MainWindow.OwnList).
/// </summary>
public partial class MainWindow
{
    const int BookmarksTab = 25;

    /// <summary>Verses of the open chapter that are on the Merkliste (they get a star next to their number).</summary>
    HashSet<int> _chapterBookmarks = [];

    void LoadChapterBookmarks() { _chapterBookmarks = _vault.GetBookmarkedVerses(_curBook, _curChapter); LoadChapterVoice(); }

    /// <summary>
    /// Merken: the chosen verses become ONE entry (9 to 15 chosen → "Joh 1:9–15", not seven entries). Verses that do not follow each other
    /// (3, 7, 8, 9) become one entry per run of neighbouring verses (3 and 7–9). Pressing again with the same choice takes them off again.
    /// </summary>
    void ToggleBookmark()
    {
        var chosen = _selVerses.Count > 0 ? _selVerses.ToHashSet() : _selected is int one ? [one] : [];
        if (chosen.Count == 0) { StatusText.Text = L("Erst einen Vers anklicken."); return; }
        var runs = BookmarkRuns(chosen);
        var on = _vault.ToggleBookmarks(_curBook, _curChapter, [.. runs.Select(r => (r.First, r.Last, PassageText(r.First, r.Last)))]);
        Haptics.Tap();
        var labels = string.Join(", ", runs.Select(r => BookmarkLabel(new VerseRef(_curBook, _curChapter, r.First), r.Last)));
        if (on) SayRemembered(L("{0} gemerkt.", labels)); else StatusText.Text = L("{0} nicht mehr gemerkt.", labels);
        RefreshBookmarks();
        RefreshCells();   // the star next to the verse numbers
    }

    /// <summary>
    /// "Ganzes Kapitel merken": the open chapter goes onto the Merkliste as one entry (to read it later), or off again. The verses remembered in it stay.
    /// </summary>
    void ToggleChapterBookmark()
    {
        if (_vault is null || _curBook == "" || _curChapter <= 0) { StatusText.Text = L("Erst ein Kapitel öffnen."); return; }
        var label = Label(VerseRef.WholeChapter(_curBook, _curChapter));
        var on = _vault.ToggleChapterBookmark(_curBook, _curChapter, Shorten(PassageText(1, 3), 300));
        Haptics.Tap();
        if (on) SayRemembered(L("Ganzes Kapitel {0} gemerkt.", label)); else StatusText.Text = L("Kapitel {0} nicht mehr gemerkt.", label);
        RefreshBookmarks();   // also the chip under the chapter number
    }

    /// <summary>The chosen verses as runs of neighbours in the chapter: a verse the translation leaves out (no box) does not break a run.</summary>
    List<(int First, int Last)> BookmarkRuns(IEnumerable<int> chosen)
    {
        var order = _verseBoxes.Keys.Where(n => n > 0).Order().ToList();
        var runs = new List<(int First, int Last)>();
        var prevIndex = -2;
        foreach (var v in chosen.Where(v => v > 0).Order())
        {
            var i = order.IndexOf(v);
            if (runs.Count > 0 && (i >= 0 ? i == prevIndex + 1 : v == runs[^1].Last + 1)) runs[^1] = (runs[^1].First, v);
            else runs.Add((v, v));
            prevIndex = i >= 0 ? i : prevIndex + 1;
        }
        return runs;
    }

    string PassageText(int first, int last) =>
        string.Join(" ", (_curChapterData?.Verses ?? []).Where(v => v.Number >= first && v.Number <= last).Select(v => v.Text.Trim()).Where(t => t.Length > 0));

    string BookmarkLabel(VerseRef r, int last) => RangeLabel(Label, r, last);

    /// <summary>The Merkliste changed: the chip under the chapter number and the list "Alles" follow.</summary>
    void RefreshBookmarks()
    {
        if (_vault is null) return;
        RefreshChapterBookmarkChip();
        OwnListChanged();
    }

    Button? _chapterBookmarkChip;

    /// <summary>The chip under the chapter number: "Kapitel merken", or lit "Kapitel gemerkt" when the chapter is on the Merkliste; a click toggles it.</summary>
    Button ChapterBookmarkChip()
    {
        var has = _vault.IsChapterBookmarked(_curBook, _curChapter);
        var chip = MetaChip(has ? L("Kapitel gemerkt") : L("Kapitel merken"), IcoBookmark);
        if (has) chip.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsAccent"));
        else chip.Opacity = 0.75;
        var button = new Button { Classes = { "ghost" }, Padding = new(0), Background = Brushes.Transparent, Content = chip, Cursor = new Cursor(StandardCursorType.Hand) };
        ToolTip.SetTip(button, has ? L("Kapitel nicht mehr merken") : L("Das ganze Kapitel merken, um es später zu lesen (unter „Notizen“)"));
        button.Click += (_, _) => ToggleChapterBookmark();
        return button;
    }

    /// <summary>After the chapter was remembered or taken off (here, in the list or by a sync): the chip under the chapter number follows.</summary>
    void RefreshChapterBookmarkChip()
    {
        if (_vault is null || _curBook == "" || _chapterBookmarkChip?.Parent is not Panel chips) return;
        var i = chips.Children.IndexOf(_chapterBookmarkChip);
        _chapterBookmarkChip = ChapterBookmarkChip();
        chips.Children[i] = _chapterBookmarkChip;
    }
}
