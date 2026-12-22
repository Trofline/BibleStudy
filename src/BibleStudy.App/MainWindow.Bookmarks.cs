using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// The "Merkliste": a plain list of verses to jump back to later. No notes, colors, folders or tags – those belong to the notes and highlights.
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
        StatusText.Text = !on ? L("{0} nicht mehr gemerkt.", labels)
            : runs.Count > 1 ? L("{0} gemerkt – die Verse hängen nicht zusammen, darum {1} Einträge unter „Lesezeichen“ rechts.", labels, runs.Count)
            : L("{0} gemerkt – zu finden unter „Lesezeichen“ rechts.", labels);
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
        StatusText.Text = on ? L("Ganzes Kapitel {0} gemerkt – zu finden unter „Lesezeichen“ rechts.", label) : L("Kapitel {0} nicht mehr gemerkt.", label);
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

    void RefreshBookmarks()
    {
        if (_vault is null) return;
        RefreshChapterBookmarkChip();
        var list = _vault.GetBookmarks();
        BookmarkPanel.Children.Clear();
        var intro = new TextBlock { Text = L("Deine gemerkten Verse: einfach eine Liste, um später zurückzuspringen – ohne Notizen. Merken mit dem Knopf „Merken“ oben oder Strg+D; mehrere gewählte Verse werden ein Eintrag (z. B. 9–15), „Ganzes Kapitel merken“ unter der Kapitelnummer merkt das Kapitel zum Lesen. Ein Klick auf den Eintrag springt zur Stelle."), TextWrapping = TextWrapping.Wrap };
        intro.Classes.Add("caption");
        BookmarkPanel.Children.Add(intro);
        if (list.Count == 0)
        {
            var empty = new TextBlock { Text = L("Noch nichts gemerkt. Klicke im Text einen Vers an und dann oben auf „Merken“."), TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0) };
            empty.Classes.Add("caption");
            BookmarkPanel.Children.Add(empty);
            return;
        }
        foreach (var b in list)
        {
            var bm = b;
            var title = new TextBlock { Text = bm.IsChapter ? L("{0} · ganzes Kapitel", Label(bm.Ref)) : BookmarkLabel(bm.Ref, bm.Last), FontWeight = FontWeight.SemiBold };
            var text = new TextBlock { Text = Shorten(bm.Text, 140), TextWrapping = TextWrapping.Wrap, FontSize = 12, MaxHeight = 36, TextTrimming = TextTrimming.CharacterEllipsis };
            text.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
            var remove = new Button { Content = "✕", Classes = { "tool" }, Width = 26, Height = 26, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(remove, L("Lesezeichen entfernen"));
            remove.Click += (_, _) => { _vault.RemoveBookmark(bm.Id); RefreshBookmarks(); if (bm.Ref.Book == _curBook && bm.Ref.Chapter == _curChapter) RefreshCells(); };
            var grid = new Grid { ColumnDefinitions = new("*,Auto") };
            grid.Children.Add(new StackPanel { Spacing = 2, Children = { title, text } });
            Grid.SetColumn(remove, 1); grid.Children.Add(remove);
            var card = new Border { Child = grid, Padding = new(12, 8), CornerRadius = new(10), BorderThickness = new(1), Margin = new(0, 6, 0, 0), Cursor = new Cursor(StandardCursorType.Hand), Classes = { "tile" } };
            card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
            card.OnPress((_, e) =>
            {
                if (!e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) return;
                if (bm.IsChapter) _ = GoToAsync(bm.Ref.Book, bm.Ref.Chapter);   // the chapter from its start (verse 0 would open the chapter's note)
                else _ = GoToRangeAsync(bm.Ref, bm.Last);                          // a range is chosen as a whole, so it stands out
            });
            BookmarkPanel.Children.Add(card);
        }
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
        ToolTip.SetTip(button, has ? L("Kapitel nicht mehr merken") : L("Das ganze Kapitel merken, um es später zu lesen (unter „Lesezeichen“)"));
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
