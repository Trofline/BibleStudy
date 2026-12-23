using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// "Meine Übersetzung": connects the page (<see cref="TranslateView"/>) and the file of the own verses (<see cref="OwnTranslationStore"/>) with the rest of the
/// program: the words of the original, the Bible to compare, and the own translation in the list of Bibles, the search, the parallel columns and the sync.
/// </summary>
public partial class MainWindow
{
    const string IcoTranslate = "M4 5h9 M8.5 3v2 M11 5c-.8 4-3.4 7-7 8.6 M6 8.6c1.2 2.2 3.2 4 5.6 5 M12 21l4.5-10 4.5 10 M13.6 17.6h5.8";

    readonly OwnTranslationStore _own;

    /// <summary>The languages offered for the own translation; the names are those the languages give themselves.</summary>
    static readonly string[] TranslationLanguages = ["de", "en", "es", "fr", "ru", "it", "pt", "nl", "pl", "cs", "ro", "hu", "uk", "bg", "sr", "hr", "el", "tr", "ar", "fa", "he", "hi", "id", "sw", "tl", "vi", "ko", "ja", "zh"];

    string OwnLanguage => _settings.OwnTranslationLanguage is { Length: > 0 } l ? l : Loc.Code;

    void InitTranslate()
    {
        _own.Head = () => (_settings.OwnTranslationName, _settings.OwnTranslationLanguage);
        // the program ended while the search index still held an older text
        try { if (_own.Stale) ForgetOwnIndex(); } catch (Microsoft.Data.Sqlite.SqliteException ex) { ErrorLog.Write(ex); }
        Closing += (_, _) => WonderPane.OpenedTranslate?.Flush();
        if (GrundtextCheckBtn.Parent is Panel top)
        {
            var start = new Button { Content = L("Selbst übersetzen"), HorizontalAlignment = HorizontalAlignment.Left };
            ToolTip.SetTip(start, L("Diesen Vers aus dem Grundtext in deine eigene Übersetzung bringen"));
            start.Click += async (_, _) => { if (_grundtextRef is { } r) await ShowTranslateAsync(r); else await ShowTranslateAsync(); };
            top.Children.Insert(top.Children.IndexOf(GrundtextCheckBtn), start);
        }
    }

    void ConnectTranslate(TranslateView view)
    {
        view.From = new TranslateView.Source
        {
            Store = _own, Compare = CompareChapterAsync, WordsOf = OwnWordsAsync, Warm = WarmMeaningsAsync,
            Label = Label, Title = (book, chapter) => $"{OwnBookName(book)} {chapter}", Neighbour = NeighbourChapter,
            Definition = async strong =>
            {
                try { return await _strongs.LookupAsync(strong) is { } e ? Shorten(Mean(e.Definition.Length > 0 ? e.Definition : e.KjvUsage).Trim(), 400) : ""; }
                catch (Exception) { return ""; }   // without a connection the word stands without its dictionary entry
            },
            Opened = r => { _settings.OwnTranslationPlace = $"{r.Book} {r.Chapter} {r.Verse}"; },   // (saved when the page is left)
            Study = async strong =>
            {
                try
                {
                    if (await _strongs.LookupAsync(strong) is not { } e) { StatusText.Text = L("Nichts gefunden."); return; }
                    SetPanelOpen(true); SideTabs.SelectedIndex = StrongTab;
                    await ShowStrongDetailAsync(e);
                }
                catch (Exception ex) { StatusText.Text = L("Wörterbuch nicht verfügbar: ") + NetError.Describe(ex); }
            },
        };
        view.CloseRequested += ShowReader;
        view.ReadRequested += async () => { view.Flush(); await ReadOwnTranslationAsync(view.Book, view.Chapter, view.OpenVerse); };
        view.PlaceMenu += anchor => ShowOwnPlaceMenu(view, anchor);
        view.SettingsMenu += anchor => ShowOwnSettingsMenu(view, anchor);
        view.Left += async () => { try { SaveSettings(); await OwnTranslationLeftAsync(); } catch (Exception ex) { ErrorLog.Write(ex); } };
    }

    /// <summary>Opens the page: at the given verse, else at the chosen verse of the text, else where one left off.</summary>
    async Task ShowTranslateAsync(VerseRef? at = null)
    {
        var place = at;
        if (place is null && !Home.IsVisible && _selected is int v) place = new VerseRef(_curBook, _curChapter, v);
        if (place is null && _settings.OwnTranslationPlace.Split(' ') is { Length: 3 } p && BookData.UsfmIds.Contains(p[0]) && int.TryParse(p[1], out var c) && int.TryParse(p[2], out var n)) place = new VerseRef(p[0], c, n);
        if (place is null && BookData.UsfmIds.Contains(_curBook)) place = new VerseRef(_curBook, _curChapter, 1);
        var to = place ?? new VerseRef("JHN", 1, 1);
        if (!BookData.UsfmIds.Contains(to.Book)) { StatusText.Text = L("Für dieses Buch gibt es keinen Grundtext."); return; }
        await ShowWonderAsync(Wonder.Translate);
        await WonderPane.Translate.OpenAsync(to.Book, to.Chapter, to.Verse > 0 ? to.Verse : null);
    }

    // ---- what the page shows ------------------------------------------------------------------------------------------------------

    string OwnBookName(string id) => _books.FirstOrDefault(b => b.Id == id)?.CommonName ?? BookData.NameOf(id, Loc.Code);

    int OwnChapters(string book) => Math.Max(_books.FirstOrDefault(b => b.Id == book)?.NumberOfChapters ?? 0, VerseNumbering.Counts("kjv", book).Length);

    (string Book, int Chapter)? NeighbourChapter(string book, int chapter, int step)
    {
        if (chapter + step >= 1 && chapter + step <= OwnChapters(book)) return (book, chapter + step);
        var i = Array.IndexOf(BookData.UsfmIds, book) + step;
        if (i < 0 || i >= BookData.UsfmIds.Length) return null;
        return (BookData.UsfmIds[i], step > 0 ? 1 : OwnChapters(BookData.UsfmIds[i]));
    }

    /// <summary>The Bible the rows are counted by: the chosen one, else the one being read, else a well-known one of the language.</summary>
    TranslationInfo? CompareBible()
    {
        TranslationInfo? Known(string? id) => id is null || OwnTranslationStore.Owns(id) ? null : _all.FirstOrDefault(t => t.Id == id);
        return Known(_settings.OwnTranslationCompare) ?? Known(TranslationId()) ?? Known(FirstBible(OwnLanguage)) ?? Known("eng_kjv") ?? _all.FirstOrDefault(t => !OwnTranslationStore.Owns(t.Id));
    }

    async Task<(Chapter? Chapter, string Name, string? Problem)> CompareChapterAsync(string book, int chapter)
    {
        var t = CompareBible();
        var hidden = _settings.OwnTranslationCompare == "-";
        try
        {
            if (t is not null && await _provider.GetChapterAsync(t.Id, book, chapter) is { Verses.Count: > 0 } ch) return (ch, hidden ? "" : t.Name, null);
        }
        catch (Exception ex)
        {
            // without that Bible the verses are still there to be translated, counted as the original counts them
            if (Bare(book, chapter) is { } rows) return (rows, "", L("Die Vergleichsbibel ließ sich nicht laden: {0}", NetError.Describe(ex)));
            return (null, "", NetError.Describe(ex));
        }
        return (Bare(book, chapter), "", null);

        static Chapter? Bare(string book, int chapter) => VerseNumbering.Counts("kjv", book) is var counts && chapter >= 1 && chapter <= counts.Length
            ? new Chapter("", book, chapter, [.. Enumerable.Range(1, counts[chapter - 1]).Select(n => new Verse(n, []))]) : null;
    }

    /// <summary>A Bible with Strong's numbers in a language: it knows which of its words stands for which word of the original.</summary>
    static string TaggedBible(string language) => language.Split('-')[0] switch { "de" => "deu_l12", "fr" => "fra_ost", "es" => "spa_r09", _ => "eng_kjv" };

    /// <summary>The words of a verse with their meaning and, where a Bible with Strong's numbers has them, how it translates each word.</summary>
    async Task<TranslateView.Words> OwnWordsAsync(VerseRef r, int versesInChapter)
    {
        var (chapterNo, verseNo) = VerseNumbering.ToOriginal(r.Book, r.Chapter, r.Verse, versesInChapter, CompareBible()?.Language ?? "en");
        try
        {
            if (!_interlinear.TryGetValue((r.Book, chapterNo), out var chapter))
                _interlinear[(r.Book, chapterNo)] = chapter = await _hello.GetInterlinearAsync(r.Book, chapterNo);
            if (!chapter.TryGetValue(verseNo, out var words) || words.Count == 0) return new([], "", null, L("{0} · keine Grundtextdaten für diesen Vers.", Label(r)));
            var (renderings, by) = await RenderingsAsync(r, new VerseRef(r.Book, chapterNo, verseNo), words);
            var list = words.Select((w, i) => new TranslateView.Word(w, Heb(w.Text), Mean(w.Gloss), renderings[i])).ToList();
            return new(list, by, (chapterNo, verseNo) == (r.Chapter, r.Verse) ? null : $"{chapterNo}:{verseNo}", null);
        }
        catch (Exception ex) { return new([], "", null, L("Grundtext nicht verfügbar: ") + NetError.Describe(ex)); }
    }

    async Task<(string[] Renderings, string By)> RenderingsAsync(VerseRef r, VerseRef original, List<InterlinearWord> words)
    {
        var none = Enumerable.Repeat("", words.Count).ToArray();
        // hidden comparison: the person wants to find the own words first, so no other Bible speaks here either
        if (_settings.OwnTranslationCompare == "-") return (none, "");
        var id = TaggedBible(OwnLanguage);
        if (_all.FirstOrDefault(t => t.Id == id) is not { } bible) return (none, "");
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(6));   // a help only: the words do not wait long for it
            // that Bible may count the verse in one way or the other: the place whose words fit better
            string[] best = none;
            foreach (var place in new[] { r, original }.Distinct())
            {
                var verse = (await _provider.GetChapterAsync(id, place.Book, place.Chapter, limit.Token)).Verses.FirstOrDefault(v => v.Number == place.Verse);
                if (verse is null) continue;
                var found = WordRenderings.Match(words, verse);
                if (found.Count(f => f.Length > 0) > best.Count(f => f.Length > 0)) best = found;
            }
            return (best, bible.Name);
        }
        catch (Exception) { return (none, ""); }
    }

    // ---- the menus of the page ------------------------------------------------------------------------------------------------------

    void ShowOwnPlaceMenu(TranslateView view, Control anchor)
    {
        view.Flush();
        var progress = _own.GetProgress();
        Flyout? menu = null;
        var books = BookData.UsfmIds.Select(id => (Id: id, Name: OwnBookName(id), Done: progress.Where(p => p.Key.Book == id).Sum(p => p.Value))).ToList();
        var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = books.Select(b => b.Done > 0 ? $"{b.Name}  ·  {L("Übersetzte Verse: {0}", b.Done)}" : b.Name).ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(BookData.UsfmIds, view.Book)) };
        AutomationProperties.SetName(box, L("Buch"));
        var chapters = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
        void Fill()
        {
            chapters.Children.Clear();
            var book = BookData.UsfmIds[Math.Max(0, box.SelectedIndex)];
            for (var c = 1; c <= OwnChapters(book); c++)
            {
                var number = c;
                var begun = progress.ContainsKey((book, c));
                var b = new Button { Content = c.ToString(), Width = 44, Height = _phone ? 44 : 36, Padding = default, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
                b.Classes.Add(book == view.Book && c == view.Chapter ? "primary" : begun ? "tinted" : "ghost");
                if (begun) { ToolTip.SetTip(b, L("Übersetzte Verse: {0}", progress[(book, c)])); AutomationProperties.SetName(b, $"{c}, " + L("Übersetzte Verse: {0}", progress[(book, c)])); }
                b.Click += async (_, _) => { menu?.Hide(); await view.OpenAsync(book, number); };
                chapters.Children.Add(b);
            }
        }
        box.SelectionChanged += (_, _) => Fill();
        Fill();
        menu = ShowDropMenu(anchor, L("Kapitel wählen"), [new Border { Margin = new(8, 0, 8, 8), Child = box }, new ScrollViewer { MaxHeight = 320, Margin = new(8, 0, 0, 4), Content = chapters }], PlacementMode.BottomEdgeAlignedLeft);
    }

    void ShowOwnSettingsMenu(TranslateView view, Control anchor)
    {
        view.Flush();
        Flyout? menu = null;
        var name = new TextBox { Text = _settings.OwnTranslationName, PlaceholderText = L("Meine Übersetzung"), MaxLength = 60 };
        AutomationProperties.SetName(name, L("Name"));
        var languages = TranslationLanguages.Append(OwnLanguage).Distinct().Select(code => (Code: code, Name: NativeName(code))).ToList();
        var language = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = languages.Select(l => l.Name).ToList(), SelectedIndex = languages.FindIndex(l => l.Code == OwnLanguage) };
        AutomationProperties.SetName(language, L("Sprache"));
        // Bibles in the language one translates into, the one shown now, and the KJV
        var now = CompareBible();
        var bibles = _all.Where(t => !OwnTranslationStore.Owns(t.Id) && (t.Id == now?.Id || t.Id == "eng_kjv" || t.Language.Split('-')[0] == OwnLanguage || t.LanguageName == _own.Info.LanguageName || t.LanguageName == now?.LanguageName)).OrderBy(t => t.Name).ToList();
        var compare = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = bibles.Select(t => t.Name).Prepend(L("Keine (erst selbst übersetzen)")).ToList(),
            SelectedIndex = _settings.OwnTranslationCompare == "-" ? 0 : bibles.FindIndex(t => t.Id == now?.Id) + 1 };
        AutomationProperties.SetName(compare, L("Vergleichsbibel"));
        StackPanel Field(string title, Control c) => new() { Spacing = 4, Margin = new(8, 0, 8, 10), Children = { new TextBlock { Text = title, Classes = { "caption" } }, c } };
        var before = (_settings.OwnTranslationName, _settings.OwnTranslationLanguage, _settings.OwnTranslationCompare);
        menu = ShowDropMenu(anchor, L("Meine Übersetzung"),
        [
            Field(L("Name"), name), Field(L("Sprache"), language), Field(L("Vergleichsbibel"), compare),
            new DropItem("M12 3v12 M7 10l5 5 5-5 M5 21h14", L("Als Datei speichern"), L("Alle Verse als .txt, auch zum Weitergeben oder Einlesen"), () => _ = ExportOwnTranslationAsync()),
        ], PlacementMode.BottomEdgeAlignedRight);
        menu.Closed += async (_, _) =>
        {
            _settings.OwnTranslationName = OwnTranslationStore.Clean(name.Text, 60);
            if (language.SelectedIndex >= 0 && languages[language.SelectedIndex].Code is var code && code != OwnLanguage) _settings.OwnTranslationLanguage = code;
            if (compare.SelectedIndex == 0) _settings.OwnTranslationCompare = "-";
            else if (compare.SelectedIndex > 0 && (bibles[compare.SelectedIndex - 1].Id != now?.Id || before.OwnTranslationCompare == "-")) _settings.OwnTranslationCompare = bibles[compare.SelectedIndex - 1].Id;
            if (before == (_settings.OwnTranslationName, _settings.OwnTranslationLanguage, _settings.OwnTranslationCompare)) return;
            SaveSettings();
            try
            {
                if (!_own.IsEmpty) await ReloadTranslationsAsync(null);
                if (WonderPane.IsVisible) await view.OpenAsync(view.Book, view.Chapter, view.OpenVerse);
            }
            catch (Exception ex) { StatusText.Text = NetError.Describe(ex); }
        };
    }

    static string NativeName(string code)
    {
        try { var c = CultureInfo.GetCultureInfo(code); return c.NativeName.Length > 0 ? char.ToUpper(c.NativeName[0], c) + c.NativeName[1..] : code; }
        catch (CultureNotFoundException) { return code; }
    }

    async Task ExportOwnTranslationAsync()
    {
        var bible = await Task.Run(_own.ToBible);
        if (bible.Verses.Count == 0) { Notify(L("Noch nichts zu speichern"), L("Übersetze zuerst einen Vers.")); return; }
        var file = await StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = L("Übersetzung als TXT speichern"), SuggestedFileName = SafeName(bible.Name, "bibel") + ".txt", DefaultExtension = "txt",
            FileTypeChoices = [new Avalonia.Platform.Storage.FilePickerFileType("Text") { Patterns = ["*.txt"] }],
        });
        await using var target = await file.SaveTargetAsync();
        if (target?.Path is not { } path) return;
        try
        {
            await Task.Run(() => File.WriteAllText(path, BibleTextFile.Write(bible), new System.Text.UTF8Encoding(false)));
            Notify(L("Übersetzung gespeichert"), L("Übersetzte Verse: {0}", bible.Verses.Count) + "\n" + path, good: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Notify(L("Export fehlgeschlagen"), NetError.Describe(ex)); }
    }

    // ---- the own translation as a Bible of the program --------------------------------------------------------------------------------

    async Task ReadOwnTranslationAsync(string book, int chapter, int? verse)
    {
        try
        {
            await ReloadTranslationsAsync(OwnTranslationStore.Id);
            await GoToAsync(book, chapter, verse);
        }
        catch (Exception ex) { StatusText.Text = NetError.Describe(ex); }
    }

    void ForgetOwnIndex()
    {
        _store.ForgetTranslation(OwnTranslationStore.Id); _corpora.Remove(OwnTranslationStore.Id); _strongIndexes.Remove(OwnTranslationStore.Id);
        _own.SetStale(false);
    }

    /// <summary>The page was left, or verses came from another device: marks keep their words, the search reads the new text, the list of Bibles has it.</summary>
    async Task OwnTranslationLeftAsync()
    {
        if (!_own.Stale) return;
        await RealignMarksAsync(OwnTranslationStore.Id);
        ForgetOwnIndex();
        if (_all.Any(t => OwnTranslationStore.Owns(t.Id)) == _own.IsEmpty) { await ReloadTranslationsAsync(null); return; }
        if (OwnTranslationStore.Owns(TranslationId() ?? "") || _extras.Any(e => e.Translation is { } x && OwnTranslationStore.Owns(x.Id))) await RedrawChapterAsync();
    }

    /// <summary>The verses of another device (see OwnTranslationStore.Merge): what is being typed here is saved first and wins only if it is newer.</summary>
    void MergeOwnTranslation(Dictionary<string, string> theirs)
    {
        var view = WonderPane.OpenedTranslate;
        view?.Flush();
        if (_own.Merge(theirs) == 0) return;
        if (WonderPane.IsVisible && WonderPane.Content == view) view?.Refresh();
        else _ = OwnTranslationLeftAsync();
    }

    /// <summary>On top of a chapter read in the own translation: how much of it is there, and the way to go on.</summary>
    Control? OwnTranslationCard(TranslationInfo t, Chapter chapter)
    {
        if (!OwnTranslationStore.Owns(t.Id)) return null;
        var counts = VerseNumbering.Counts("kjv", chapter.BookId);
        var total = chapter.Number <= counts.Length ? counts[chapter.Number - 1] : 0;
        var n = chapter.Verses.Count;
        if (n > 0 && n >= total) return null;   // (also a chapter the original does not count)
        var text = new TextBlock { Text = n == 0 ? L("Dieses Kapitel hast du noch nicht übersetzt.") : L("{0} von {1} Versen übersetzt", n, total), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var go = new Button { Classes = { "tinted" }, Content = n == 0 ? L("Kapitel übersetzen") : L("Weiter übersetzen"), HorizontalAlignment = HorizontalAlignment.Left };
        go.Click += async (_, _) =>
        {
            await ShowWonderAsync(Wonder.Translate);
            await WonderPane.Translate.OpenAsync(chapter.BookId, chapter.Number);
        };
        var card = new Border { CornerRadius = new(14), Padding = new(16, 12), Margin = new(8, 0, 8, 14), Child = new WrapPanel { ItemSpacing = 14, LineSpacing = 8, Children = { text, go } } };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface2"));
        return card;
    }
}
