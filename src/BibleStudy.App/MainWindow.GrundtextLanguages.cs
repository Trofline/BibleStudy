using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;

namespace BibleStudy.App;

/// <summary>
/// The tab "Original text" shows Hebrew or Greek at the push of a button, on the computer and on the phone: the Old Testament in Hebrew or in
/// the Septuagint (the Greek Old Testament the apostles quoted, with the Greek word it chose for each Hebrew one), the New Testament in Greek
/// or in the Hebrew of Salkinson and Ginsburg. The Hebrew of the Old and the Greek of the New Testament stay the original text, word by word.
/// </summary>
public partial class MainWindow
{
    /// <summary>The Greek Old Testament (Brenton's edition of the Septuagint) and the Hebrew New Testament (Salkinson-Ginsburg, 1885), both public domain.</summary>
    const string SeptuagintId = "grc_bre", HebrewNtId = "heb_scg";

    /// <summary>"heb" or "grc" once the user switched; null = the language the verse was written in.</summary>
    string? _grundtextChoice;
    /// <summary>The Septuagint or the Hebrew NT is on show: back in the original its cards are cleared away.</summary>
    bool _grundtextOtherShown;
    Button? _gtHebrewBtn, _gtGreekBtn;
    Border? _gtSwitch;
    /// <summary>The whole original verse above the words, in the language it was written in.</summary>
    Border? _gtVerseCard;

    static string NaturalGrundtextLanguage(VerseRef r) => BookCategories.IsNewTestament(BookCategories.Of(r.Book)) ? "grc" : "heb";

    string GrundtextLanguageOf(VerseRef r)
    {
        var language = _grundtextChoice ?? NaturalGrundtextLanguage(r);
        ShowGrundtextSwitch(language);
        return language;
    }

    void InitGrundtextSwitch()
    {
        Button Segment(string text, string language)
        {
            var b = new Button { Content = text, Classes = { "seg" } };
            if (_phone) { b.Height = 40; b.CornerRadius = new(20); b.Padding = new(16, 0); }
            b.Click += async (_, _) =>
            {
                _grundtextChoice = language;
                if (_grundtextRef is { } r) await ShowGrundtextAsync(r);
                else ShowGrundtextSwitch(language);
            };
            return b;
        }
        _gtHebrewBtn = Segment(L("Hebräisch"), "heb");
        _gtGreekBtn = Segment(L("Griechisch"), "grc");
        ToolTip.SetTip(_gtHebrewBtn, L("Altes Testament: der hebräische Urtext. Neues Testament: die hebräische Übersetzung von Salkinson-Ginsburg."));
        ToolTip.SetTip(_gtGreekBtn, L("Neues Testament: der griechische Urtext. Altes Testament: die Septuaginta, mit dem griechischen Wort für jedes hebräische."));
        // the same switch as "Vers / Ganzes Kapitel" in the notes: the chosen language filled with the accent color, in every accent and theme
        _gtSwitch = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _gtHebrewBtn, _gtGreekBtn } },
        };
        if (GrundtextInfo.Parent is Panel top) top.Children.Insert(0, _gtSwitch);
    }

    void ShowGrundtextSwitch(string language)
    {
        if (_gtSwitch is null || _gtHebrewBtn is null || _gtGreekBtn is null) return;
        _gtSwitch.IsVisible = true;
        _gtHebrewBtn.Classes.Set("active", language == "heb");
        _gtGreekBtn.Classes.Set("active", language == "grc");
    }

    /// <summary>Books of the Septuagint and the Hebrew NT, loaded once each.</summary>
    readonly Dictionary<string, HashSet<string>> _otherGrundtextBooks = [];

    /// <summary>
    /// The book code the edition uses: Brenton's Septuagint has Daniel and Esther only in their longer Greek form (DAG, ESG, with the
    /// additions), so DAN and EST are not found there. Null when the edition does not have the book at all.
    /// </summary>
    async Task<string?> OtherGrundtextBookAsync(string translation, string book)
    {
        if (!_otherGrundtextBooks.TryGetValue(translation, out var books))
        {
            try { _otherGrundtextBooks[translation] = books = [.. (await _hello.GetBooksAsync(translation)).Select(b => b.Id)]; }
            catch (Exception) { return book; }   // without the list: try the book as it is
        }
        if (books.Contains(book)) return book;
        var greek = book switch { "DAN" => "DAG", "EST" => "ESG", _ => null };
        return greek is not null && books.Contains(greek) ? greek : null;
    }

    /// <summary>The whole verse in one piece, above the words: Hebrew from right to left.</summary>
    Border VerseCard(string verse, bool rightToLeft)
    {
        var text = new SelectableTextBlock
        {
            Text = verse, FontFamily = UiSerif, FontSize = 24, TextWrapping = TextWrapping.Wrap, LineHeight = 34,
            FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, TextAlignment = rightToLeft ? TextAlignment.Right : TextAlignment.Left,
        };
        text.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        var card = new Border { Padding = new(14, 10), CornerRadius = new(12), Child = text };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface2"));
        return card;
    }

    /// <summary>The original verse above its words, put together from the words (a maqaf joins two Hebrew words without a space).</summary>
    void ShowGrundtextVerse(IReadOnlyList<InterlinearWord>? words)
    {
        if (_gtVerseCard is { Parent: Panel old }) old.Children.Remove(_gtVerseCard);
        _gtVerseCard = null;
        if (words is not { Count: > 0 } || GrundtextPanel.Parent is not Panel host) return;
        var sb = new System.Text.StringBuilder();
        foreach (var w in words)
        {
            var t = w.Text.Trim();
            if (t.Length == 0) continue;
            if (sb.Length > 0 && sb[^1] != '\u05BE') sb.Append(' ');
            sb.Append(t);
        }
        var hebrew = words[0].IsHebrew;
        _gtVerseCard = VerseCard(hebrew ? Heb(sb.ToString()) : sb.ToString(), rightToLeft: hebrew);
        host.Children.Insert(host.Children.IndexOf(GrundtextPanel), _gtVerseCard);
    }

    /// <summary>The verse in the language it was not written in: the Septuagint for the Old Testament, the Hebrew translation for the New.</summary>
    async Task ShowOtherGrundtextAsync(VerseRef r, string language, int run)
    {
        var septuagint = language == "grc";
        var id = septuagint ? SeptuagintId : HebrewNtId;
        var name = septuagint ? L("Septuaginta") : L("Hebräisches NT");
        GrundtextPanel.FlowDirection = FlowDirection.LeftToRight;
        ShowGrundtextVerse(null);
        GrundtextDetail.Children.Clear();
        _grundtextOtherShown = true;
        GrundtextCheckBtn.IsVisible = false;
        GrundtextSource.Text = septuagint
            ? L("Septuaginta: Ausgabe von Brenton (ebible.org), gemeinfrei") + " · " + SyntaxProvider.Attribution + " · " + StrongsDictionary.Attribution
            : L("Hebräisches Neues Testament: Salkinson-Ginsburg (ebible.org), gemeinfrei") + " · " + L("Wort für Wort: {0}", HebrewForms.Attribution) + " · " + StrongsDictionary.Attribution;
        Chapter? chapter = null;
        string? error = null;
        try
        {
            var book = await OtherGrundtextBookAsync(id, r.Book);
            if (book is not null) chapter = await _provider.GetChapterAsync(id, book, r.Chapter);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { }   // no such chapter there: said below like a missing verse
        catch (Exception ex) { error = NetError.Describe(ex); }
        if (run != _grundtextRun) return;   // the user moved on
        var verse = chapter?.Verses.FirstOrDefault(v => v.Number == r.Verse);
        if (verse is null || verse.Text.Length == 0)
        {
            GrundtextInfo.Text = error is not null
                ? L("{0} · {1} ließ sich nicht laden: {2}", Label(r), name, error)
                : L("{0} · Diesen Vers gibt es hier nicht ({1}: andere Zählung, oder er fehlt dort).", Label(r), name);
        }
        else if (septuagint)
        {
            GrundtextInfo.Text = L("{0} · Griechisch: Septuaginta, das griechische Alte Testament. Die Verszählung kann vom hebräischen Text abweichen.", Label(r));
            GrundtextDetail.Children.Add(VerseCard(verse.Text, rightToLeft: false));
        }
        else await ShowHebrewNtWordsAsync(r, verse.Text, run);
        if (septuagint) await AddSeptuagintWordsAsync(r, run);
    }

    /// <summary>
    /// The Hebrew New Testament word for word, like the Old Testament: each word is looked up among the word forms of the Hebrew Old
    /// Testament (Salkinson wrote biblical Hebrew), so it gets transliteration, meaning, Strong's number and grammar from there. Read from
    /// right to left; a form the Old Testament does not have (a Greek name, a newer word) shows only the word.
    /// </summary>
    async Task ShowHebrewNtWordsAsync(VerseRef r, string text, int run)
    {
        var unknown = L("Diese Wortform kommt im Alten Testament nicht vor, darum gibt es dazu keine Angaben.");
        List<InterlinearWord> words;
        try { words = HebrewForms.ToInterlinear(await Task.Run(() => HebrewForms.AnalyzeVerse(text, r.Verse)), unknown); }
        catch (Exception) { words = []; }   // without the table the verse text alone stays
        if (run != _grundtextRun) return;   // the user moved on
        if (words.Count == 0) { GrundtextDetail.Children.Add(VerseCard(Heb(text), rightToLeft: true)); return; }
        var found = words.Count(w => w.Strongs.Length > 0);
        GrundtextInfo.Text = L("{0} · Hebräisch: das Neue Testament, ins Hebräische übersetzt (Salkinson-Ginsburg, 1885). Kein Urtext, aber es zeigt die hebräischen Begriffe hinter dem Griechischen.", Label(r)) + " " +
                             L("Wort für Wort ({0} von {1} Wörtern): Bedeutung und Grammatik hat jedes Wort dort, wo es im Alten Testament in derselben Form steht. Das ist automatisch zugeordnet und kann im Einzelfall danebenliegen.", found, words.Count);
        GrundtextPanel.FlowDirection = FlowDirection.RightToLeft;
        ShowGrundtextVerse(words);
        foreach (var w in words) GrundtextPanel.Children.Add(WordCell(w.Strongs.Length > 0 ? w : w with { Gloss = "–" }));
    }

    /// <summary>Word for word: which Greek word the Septuagint uses for each Hebrew word of the verse (MACULA Hebrew); a tap opens the dictionary.</summary>
    async Task AddSeptuagintWordsAsync(VerseRef r, int run)
    {
        List<GrammarWord> words;
        try
        {
            var (chapter, verse) = await SyntaxPlaceAsync(r);
            words = [.. (await _syntax.LoadChapterWordsAsync(r.Book, chapter)).Where(w => w.Verse == verse && w.Lxx is { Length: > 1 })];
        }
        catch (Exception) { return; }   // without the data the verse text alone stays
        if (run != _grundtextRun || words.Count == 0) return;
        var entries = new Dictionary<string, StrongsEntry?>();
        foreach (var lxx in words.Select(w => w.Lxx!).Distinct())
        {
            try { entries[lxx] = await _strongs.LookupAsync(lxx); }
            catch (Exception) { entries[lxx] = null; }
        }
        if (run != _grundtextRun) return;
        GrundtextDetail.Children.Add(new TextBlock { Text = L("Wort für Wort: das hebräische Wort und das griechische, das die Septuaginta dafür nimmt. Antippen: Wörterbuch."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0) });
        var wrap = new WrapPanel { FlowDirection = FlowDirection.RightToLeft };   // in the order of the Hebrew text
        var detail = new StackPanel { Spacing = 8 };
        foreach (var w in words)
        {
            var e = entries[w.Lxx!];
            var hebrew = new TextBlock { Text = Heb(w.Text), FontSize = 17, FontFamily = UiSerif, HorizontalAlignment = HorizontalAlignment.Center, FlowDirection = FlowDirection.RightToLeft };
            hebrew.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
            var arrow = new TextBlock { Text = "↓", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.6 };
            var greek = new TextBlock { Text = e?.Lemma ?? w.Lxx!, FontSize = 21, FontFamily = UiSerif, HorizontalAlignment = HorizontalAlignment.Center };
            greek.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
            var translit = new TextBlock { Text = e?.Translit ?? "", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, IsVisible = e is not null };
            translit.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
            var gloss = new TextBlock { Text = w.Gloss, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 110, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var number = new TextBlock { Text = w.Lxx!, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center };
            number.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
            var cell = new PressCard
            {
                Padding = new(10, 6), Margin = new(0, 0, 6, 6), CornerRadius = new(10), Cursor = new Cursor(StandardCursorType.Hand), FlowDirection = FlowDirection.LeftToRight,
                BorderThickness = new(1.5), BorderBrush = Brushes.Transparent,
                Child = new StackPanel { Spacing = 1, Children = { hebrew, arrow, greek, translit, gloss, number } },
            };
            cell.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface2"));
            var strong = w.Lxx!;
            cell.OnPress((_, ev) =>   // a finger: on the lift, so scrolling past does not open a word
            {
                if (ev.Pointer.Type == PointerType.Touch || ev.GetCurrentPoint(cell).Properties.IsLeftButtonPressed) Choose();
            });
            cell.Act = Choose;
            void Choose()
            {
                foreach (var other in wrap.Children.OfType<Border>()) other.BorderBrush = Brushes.Transparent;
                cell.BorderBrush = Res("BsAccent");
                detail.Children.Clear();
                if (e is not null) detail.Children.Add(StudyCard(e));
                var padded = int.TryParse(strong.AsSpan(1), out var n) ? $"{strong[0]}{n:D4}" : strong;
                var occurrences = new Button { Content = L("Alle Vorkommen"), HorizontalAlignment = HorizontalAlignment.Left };
                occurrences.Click += async (_, _) => await ShowConcordanceAsync(padded, $"{strong}  {e?.Lemma}");
                detail.Children.Add(occurrences);
            }
            wrap.Children.Add(cell);
        }
        GrundtextDetail.Children.Add(wrap);
        GrundtextDetail.Children.Add(detail);
    }
}
