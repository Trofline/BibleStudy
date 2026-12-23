using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>Small everyday helpers: verse of the day and automatic saving of documents while writing.</summary>
public partial class MainWindow
{
    static readonly (string Book, int Chapter, int Verse)[] DailyVerses =
    [
        ("JHN", 3, 16), ("PSA", 23, 1), ("ROM", 8, 28), ("PHP", 4, 13), ("PRO", 3, 5), ("ISA", 41, 10), ("JER", 29, 11), ("MAT", 11, 28), ("PSA", 46, 1), ("JOS", 1, 9),
        ("ROM", 12, 2), ("GAL", 2, 20), ("2TI", 3, 16), ("HEB", 11, 1), ("PSA", 119, 105), ("MAT", 6, 33), ("1CO", 13, 4), ("EPH", 2, 8), ("JHN", 14, 6), ("ROM", 5, 8),
        ("PSA", 27, 1), ("ISA", 40, 31), ("MAT", 28, 19), ("1JN", 1, 9), ("PRO", 22, 6), ("PSA", 91, 1), ("JAS", 1, 5), ("1PE", 5, 7), ("REV", 3, 20), ("DEU", 31, 6),
        ("MIC", 6, 8), ("LAM", 3, 22), ("JHN", 1, 1), ("GEN", 1, 1), ("PSA", 1, 1), ("ECC", 3, 1), ("ROM", 6, 23), ("COL", 3, 23), ("1TH", 5, 16), ("JHN", 15, 5), ("REV", 21, 4),
    ];

    /// <summary>The verse of a day (today when none is given); the widgets on the home screen take the coming days from here as well.</summary>
    static VerseRef VerseOfTheDay(DateTime? day = null)
    {
        var (b, c, v) = DailyVerses[(day ?? DateTime.Today).DayOfYear % DailyVerses.Length];
        return new VerseRef(b, c, v);
    }

    /// <summary>
    /// From the card on the start page: reads the verse of the day. It keeps its own faint tint (see Paint) and is not left selected: a selected
    /// verse looks like the place where one stopped, and this one was only opened.
    /// </summary>
    async Task GoToDailyVerseAsync(VerseRef r)
    {
        await GoToAsync(r.Book, r.Chapter, r.Verse);
        if (_selected == r.Verse && _curBook == r.Book && _curChapter == r.Chapter) { _selected = null; _selVerses.Clear(); _anchorVerse = null; ClearTextSelection(true); Paint(); ThreadPane.SelectedVerse = null; }
    }

    (string Key, string Text) _dailyText;

    /// <summary>Gives the start page the verse of the day for its card; the words come a moment later when the chapter has to be loaded first.</summary>
    void PrepareDaily()
    {
        var r = VerseOfTheDay();
        if (!HomeLayout.Shows(_settings.HomeHidden, HomeLayout.Daily) || _books.All(b => b.Id != r.Book)) { Home.Daily = null; return; }
        Home.Daily = (Label(r), () => _ = GoToDailyVerseAsync(r));
        if (TranslationBox.SelectedItem is not TranslationInfo t) return;
        var key = $"{t.Id}|{r}";
        Home.DailyText = _dailyText.Key == key ? _dailyText.Text : "";
        if (_dailyText.Key != key) _ = LoadDailyTextAsync(t, r, key);
    }

    async Task LoadDailyTextAsync(TranslationInfo t, VerseRef r, string key)
    {
        string text;
        try { text = PlainVerse(await _provider.GetChapterAsync(t.Id, r.Book, r.Chapter), r.Verse); } catch { return; }   // offline: the card shows the reference alone and asks again next time
        if ((TranslationBox.SelectedItem as TranslationInfo)?.Id != t.Id) return;   // another translation was chosen meanwhile
        _dailyText = (key, text);
        Home.DailyText = text;
    }

    /// <summary>The words of a verse without its footnotes; empty when the chapter does not have it.</summary>
    static string PlainVerse(Chapter? chapter, int verse) =>
        string.Concat(chapter?.Verses.FirstOrDefault(x => x.Number == verse)?.Segments.Where(s => s.NoteId is null).Select(s => s.Text) ?? []).Trim();

    // ---- autosave -----------------------------------------------------------------------------------------------------

    string? _docSnapshot;

    string DocState() => string.Join("\u0001", DocTitleBox.Text, DocBodyBox.Text, DocTagsBox.Text, (DocCategoryBox.SelectedItem as DocCategory)?.Name);

    void InitAutosave()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        timer.Tick += (_, _) =>
        {
            if (!_settings.AutoSaveDocs) return;   // off: saved with "Speichern", and when the document is left or the program closed
            // a title being typed is not saved half-way: renaming moves the links to it, and "Gnade" on the way to "Gnade 2" could be another document
            if (DocTitleBox.IsFocused && _doc is { } d && (DocTitleBox.Text?.Trim() ?? "") != d.Title) return;
            AutoSaveDocument(leaving: false);
        };
        timer.Start();
    }

    /// <summary>
    /// Saves quietly while the document is open and changed; the editor keeps its cursor and selection. While it stays open a document needs a title
    /// (the title may still be coming); when it is left (another document, the list, closing the program) text without a title is kept too, under its first line.
    /// </summary>
    void AutoSaveDocument(bool leaving = true)
    {
        if (_doc is null || !DocEditorPanel.IsVisible) return;
        var state = DocState();
        if (state == _docSnapshot) return;
        var title = DocTitleBox.Text?.Trim() ?? "";
        if (title.Length == 0)
        {
            if (!leaving || string.IsNullOrWhiteSpace(DocBodyBox.Text)) return;
            title = UntitledName(DocBodyBox.Text!);
            DocTitleBox.Text = title;
            state = DocState();
        }
        try
        {
            var tags = (DocTagsBox.Text ?? "").Split(',', ';').Where(t => !IsCategoryTag(t.Trim())).Concat(SelectedCategoryTag()).ToArray();
            var body = DocBodyBox.Text ?? "";
            var template = DocTemplateCheck.IsChecked == true;
            var folderId = DocFolderBox.SelectedItem is Folder fo ? fo.Id : (long?)null;
            if (_doc.Id == 0) { var id = _vault.AddDocument(title, body, _doc.Path, template, tags, folderId); _doc = _vault.GetDocuments().First(d => d.Id == id); }
            else
            {
                _vault.UpdateDocument(_doc.Id, title, body, _doc.Path, template, tags, folderId);
                if (_doc.Title != title) _doc = _doc with { Title = title };
            }
            _docSnapshot = state;
            DocPathText.Text = L("Automatisch gespeichert um {0:HH:mm:ss}", DateTime.Now);
        }
        catch (Exception ex) { DocPathText.Text = L("Automatisches Speichern fehlgeschlagen: ") + NetError.Describe(ex); }
    }

    /// <summary>A title for a document written without one: its first line of text (without the marks of a heading), else "Untitled".</summary>
    internal static string UntitledName(string body)
    {
        var first = body.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim().TrimStart('#', '>', '-', '*', ' ').Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        if (first.Length > 60) first = first[..60].TrimEnd() + " …";
        return first.Length > 0 ? first : L("Ohne Titel");
    }
}
