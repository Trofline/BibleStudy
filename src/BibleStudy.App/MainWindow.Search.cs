using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;
using BibleStudy.Core.Search;

namespace BibleStudy.App;

/// <summary>Search after the csv-bibel.de syntax: words, phrases, / - ( ), lemma, Strong numbers, passages, original-language words.</summary>
public partial class MainWindow
{
    const int ShownHits = 40_000;   // the list draws only what is in sight, so every hit can be in it

    readonly Dictionary<string, List<CorpusVerse>> _corpora = [];
    readonly Dictionary<string, StrongIndex> _strongIndexes = [];

    /// <summary>The text of a translation changed: everything worked out from the old one goes (the words of Jesus, the word counts and spellings stayed as they were until the next start).</summary>
    void ForgetTexts(string id, bool numbers = true)
    {
        _corpora.Remove(id); _jesusCorpora.Remove(id); _docFreqs.Remove(id); _freqs.Remove(id); _forms.Remove(id);
        if (numbers) _strongIndexes.Remove(id);
    }
    List<SearchResult> _hits = [];
    string? _hitBook;
    List<VerseRef> _queueRefs = [];
    bool _searching;

    static readonly (string Name, Func<string, bool> Match)[] Scopes =
    [
        (L("Ganze Bibel"), _ => true),
        (L("Altes Testament"), id => BookCategories.IsOldTestament(BookCategories.Of(id))),
        (L("Neues Testament"), id => BookCategories.IsNewTestament(BookCategories.Of(id))),
        (L("Gesetz (1.–5. Mose)"), id => BookCategories.Of(id) == BookCategory.Law),
        (L("Geschichtsbücher"), id => BookCategories.Of(id) == BookCategory.History),
        (L("Poesie und Weisheit"), id => BookCategories.Of(id) == BookCategory.Poetry),
        (L("Propheten"), id => BookCategories.Of(id) is BookCategory.MajorProphets or BookCategory.MinorProphets),
        (L("Evangelien"), id => BookCategories.Of(id) == BookCategory.Gospels),
        (L("Briefe"), id => BookCategories.Of(id) is BookCategory.Paul or BookCategory.General),
        (L("Paulusbriefe"), id => BookCategories.Of(id) == BookCategory.Paul),
        (L("Kleine Propheten"), id => BookCategories.Of(id) == BookCategory.MinorProphets),
        (L("Aktuelles Buch"), id => id == _currentBookForSearch),
        (L("Nur Worte Jesu (rot gedruckt)"), _ => true),
    ];
    static bool IsJesusScope(int index) => index == Scopes.Length - 1;
    static string _currentBookForSearch = "";

    static readonly string[] MatchModes = [L("Wortanfang"), L("Ganzes Wort"), L("Wortende"), L("Wortteil")];
    static readonly (string Name, int Range)[] Ranges = [(L("im selben Vers"), 0), (L("innerhalb von 2 Versen"), 2), (L("innerhalb von 5 Versen"), 5), (L("im selben Kapitel"), -1)];

    /// <summary>Kinds of conditions of the search builder: what the user picks, and how the words typed after it become search syntax.</summary>
    static readonly (string Name, Func<string[], string> Make)[] BuilderKinds =
    [
        (L("alle diese Wörter"), w => string.Join(" ", w)),
        (L("eines dieser Wörter"), w => w.Length == 1 ? w[0] : "(" + string.Join(" / ", w) + ")"),
        (L("genau diese Wendung"), w => "\"" + string.Join(" ", w) + "\""),
        (L("ohne diese Wörter"), w => string.Join(" ", w.Select(x => "-" + x))),
        (L("beginnt mit …"), w => string.Join(" ", w.Select(x => x.Trim('*') + "*"))),
        (L("endet auf …"), w => string.Join(" ", w.Select(x => "*" + x.Trim('*')))),
        (L("enthält den Wortteil …"), w => string.Join(" ", w.Select(x => "*" + x.Trim('*') + "*"))),
        (L("Grundform von …"), w => string.Join(" ", w.Select(x => "L=" + x))),
        (L("Grundtextwort zu …"), w => string.Join(" ", w.Select(x => "O=" + x))),
        (L("Strong-Nummer"), w => string.Join(" ", w)),
        (L("Person in der Bibel"), w => "Person:\"" + string.Join(" ", w) + "\""),
        (L("Ort in der Bibel"), w => "Ort:\"" + string.Join(" ", w) + "\""),
        (L("Bezug zu einer Bibelstelle (AT↔NT)"), w => "Bezug:\"" + string.Join(" ", w) + "\""),
        (L("gleiche Bedeutung wie …"), w => "Sinn:\"" + string.Join(" ", w) + "\""),
        (L("genannt oder gemeint …"), w => "Meint:\"" + string.Join(" ", w) + "\""),
        (L("Septuaginta zu …"), w => "LXX:" + string.Join(" ", w)),
        (L("Ereignis …"), w => "Ereignis:\"" + string.Join(" ", w) + "\""),
        (L("hebräische Wurzel von …"), w => "Wurzel:" + string.Join(" ", w)),
    ];
    readonly List<(ComboBox Kind, TextBox Text)> _builderRows = [];

    /// <summary>The examples of the search help, in groups from the simple to the special.</summary>
    static readonly (string Title, (string Query, string Text)[] Items)[] Examples =
    [
        (L("Wörter und Wendungen"),
        [
            (L("Mose Elia"), L("Mehrere Wörter: alle kommen im Vers vor")),
            (L("der Vers mit dem guten Hirten"), L("Halb erinnert, nur beschrieben oder falsch geschrieben: die passendsten Stellen")),
            (L("\"Engel des HERRN\""), L("Wendung: Wörter direkt hintereinander")),
            (L("Gnade / Wahrheit"), L("ODER: eines der Wörter oder beide")),
            (L("Gnade -Wahrheit"), L("Minus schließt ein Wort aus")),
            (L("Gnade NOT Zorn"), L("NOT oder ANDNOT wie -Zorn; AND ist dasselbe wie ein Leerzeichen")),
            (L("(L=hüten / L=weiden) (Schaf / Herde)"), L("Gruppen in Klammern, mit Grundformen")),
        ]),
        (L("Wortformen und Platzhalter"),
        [
            (L("L=gehen"), L("Grundform: findet ging, gegangen, geht …")),
            (L("L=Haus*"), L("Platzhalter *: Hausbewohner, Hausgeborene …")),
            (L("L~*haus*"), L("Tilde ~: Groß-/Kleinschreibung egal")),
            (L("*keit"), L("Wortende: Barmherzigkeit, Gerechtigkeit …")),
            (L("*geist*"), L("Wortteil: Geist, Heiliger Geist, geistlich …")),
            (L("M?nn"),L("? steht für genau einen Buchstaben (Mann, Männ …), * für beliebig viele")),
            (L("\"Engel * Herrn\""), L("Platzhalter in Wendungen: * steht für genau ein beliebiges Wort")),
            (L("~Gnaden"), L("Unscharf: findet auch ähnliche Schreibweisen (ein Buchstabe mehr, weniger oder anders)")),
        ]),
        (L("Bibelstellen"),
        [
            (L("Joh 3,16"), L("Bibelstelle aufschlagen")),
            (L("Joh 15,11; 16,24; 17,13"), L("Mehrere Stellen als Verslisten (bis 150 Verse)")),
            (L("Gnade in:\"Mt 5-7\""), L("Nur in einer Stelle oder einem Buch suchen: in:\"Mt 5-7\", in:Joh, in:\"Röm 1-8; Gal\"")),
        ]),
        (L("Abstand und Reihenfolge"),
        [
            (L("Gnade NAH5 Wahrheit"), L("Abstand: beide höchstens 5 Wörter voneinander entfernt, in beliebiger Reihenfolge (NAH1 bis NAH999)")),
            (L("Herr DANN3 Gott"), L("Reihenfolge: Gott steht nach Herr, höchstens 3 Wörter dahinter")),
            (L("Gnade BEFORE 5 WORDS Wahrheit"), L("Wie in Logos: BEFORE / AFTER (Reihenfolge), NEAR (ca. 8 Wörter) und WITHIN 3 WORDS (beliebige Reihenfolge); groß geschrieben")),
            (L("Gnade WITHIN 2 VERSES Wahrheit"), L("Abstand in Versen: WITHIN 2 VERSES, WITHIN 1 CHAPTER (im selben Kapitel) oder WITHIN 0 VERSES (im selben Vers)")),
            (L("Gnade WITHIN 1 SENTENCE Wahrheit"), L("Im selben Satz, auch über Versgrenzen hinweg (Sätze enden bei . ! ?)")),
            (L("Gnade NOT WITHIN 3 WORDS Wahrheit"), L("Gnade, aber nicht mit Wahrheit in der Nähe (höchstens 3 Wörter entfernt)")),
        ]),
        (L("Personen, Orte und Verweise"),
        [
            (L("Person:Abraham"), L("Person: alle Verse, in denen sie erwähnt wird (auch unter anderen Namen); mit Wörtern kombinierbar: Person:Abraham Verheißung")),
            (L("Ort:Jerusalem"), L("Ort: alle Verse, in denen er erwähnt wird")),
            (L("Meint:Jesus"), L("Wo Jesus genannt oder gemeint ist: auch „er“, „ihn“ und Verben, deren Subjekt er ist, ohne dass sein Name dasteht")),
            (L("Ereignis:Taufe"), L("Die Stellen eines Ereignisses der Zeitleiste, mit Wörtern kombinierbar")),
            (L("Bezug:\"Jer 31\""), L("Altes Testament: welche Neutestament-Verse darauf verweisen. Neues Testament (Bezug:\"Hebr 10\"): auf welche AT-Verse es verweist (Querverweise, nicht nur Zitate)")),
        ]),
        (L("Grundtext"),
        [
            (L("O=Gnade"), L("Grundtext: alle Verse mit dem Hebräisch/Griechisch-Wort hinter „Gnade“")),
            ("G3056", L("Strong-Nummer (mehrere: alle müssen vorkommen)")),
            (L("H8392=Arche"), L("Strong-Nummer, übersetzt mit einem bestimmten Wort")),
            (L("λογος"), L("Griechisches/hebräisches Wort: öffnet das Strong-Wörterbuch")),
            (L("Sinn:vergeben"), L("Bedeutung: alle Wörter des Grundtexts mit derselben Bedeutung (Bedeutungsfelder nach Louw-Nida und SDBH), auch Sinn:G863 oder Sinn:forgive")),
            (L("Gram:\"verb aorist passive\""), L("Grammatik des Grundtexts (Griechisch NT, Hebräisch AT), mit Wörtern kombinierbar: Gram:\"verb aorist\" Gnade; auch Gram:\"noun genitive G26\"")),
            (L("Kongruenz:\"adjective ~ noun G26\""), L("Übereinstimmung: zwei Wörter nah beieinander mit gleichem Fall, gleicher Zahl und gleichem Geschlecht")),
            (L("LXX:G26"), L("Septuaginta: welche hebräischen Wörter das griechische AT mit G26 (agapē) übersetzt; LXX:H2617 zeigt umgekehrt, womit es ein hebräisches Wort übersetzt")),
            (L("Wurzel:H6"), L("Hebräische Wurzel: alle Wörter derselben Wortfamilie nach dem BDB-Lexikon, z. B. zu אבד (verloren gehen) auch Verderben und Untergang")),
        ]),
    ];

    void InitSearch()
    {
        SearchScopeBox.ItemsSource = Scopes.Select(s => s.Name).ToList();
        SearchScopeBox.SelectedIndex = 0;
        if (_settings.SearchExactWords) { _settings.SearchExactWords = false; _settings.SearchMatch = 1; SaveSettings(); }   // the old checkbox became the choice below
        SearchMatchBox.ItemsSource = MatchModes;
        SearchMatchBox.SelectedIndex = Math.Clamp(_settings.SearchMatch, 0, MatchModes.Length - 1);
        SearchMatchBox.SelectionChanged += (_, _) => { _settings.SearchMatch = Math.Max(0, SearchMatchBox.SelectedIndex); SaveSettings(); };
        SearchRangeBox.ItemsSource = Ranges.Select(r => r.Name).ToList();
        SearchRangeBox.SelectedIndex = Math.Clamp(_settings.SearchRange, 0, Ranges.Length - 1);
        SearchRangeBox.SelectionChanged += (_, _) => { _settings.SearchRange = Math.Max(0, SearchRangeBox.SelectedIndex); SaveSettings(); };
        SearchOriginalCheck.IsChecked = _settings.SearchOriginal;
        SearchOriginalCheck.IsCheckedChanged += (_, _) => { _settings.SearchOriginal = SearchOriginalCheck.IsChecked == true; SaveSettings(); };
        SearchCaseCheck.IsChecked = _settings.SearchCase;
        SearchCaseCheck.IsCheckedChanged += (_, _) => { _settings.SearchCase = SearchCaseCheck.IsChecked == true; SaveSettings(); };
        SearchAccentsCheck.IsChecked = _settings.SearchIgnoreAccents;
        SearchAccentsCheck.IsCheckedChanged += (_, _) => { _settings.SearchIgnoreAccents = SearchAccentsCheck.IsChecked == true; SaveSettings(); };
        SearchSimilarCheck.IsChecked = _settings.SearchSimilar;
        SearchSimilarCheck.IsCheckedChanged += (_, _) => { _settings.SearchSimilar = SearchSimilarCheck.IsChecked == true; SaveSettings(); };
        SearchBuilderAddBtn.Click += (_, _) => AddBuilderRow(0);
        SearchBuilderRunBtn.Click += async (_, _) => await RunBuilderAsync();
        // a changed option searches again at once, so the effect is visible
        foreach (var box in new[] { SearchMatchBox, SearchRangeBox })
            box.SelectionChanged += async (_, _) => { if (!string.IsNullOrWhiteSpace(SearchBox.Text) && _hits.Count > 0 && IsLoaded) await SearchAsync(); };
        foreach (var check in new[] { SearchSimilarCheck, SearchOriginalCheck, SearchCaseCheck, SearchAccentsCheck })
            check.IsCheckedChanged += async (_, _) => { if (!string.IsNullOrWhiteSpace(SearchBox.Text) && _hits.Count > 0 && IsLoaded) await SearchAsync(); };
        SearchBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await SearchTypedAsync(); };
        SearchGoBtn.Click += async (_, _) => await SearchTypedAsync();
        SearchScopeBox.SelectionChanged += async (_, _) => { if (!string.IsNullOrWhiteSpace(SearchBox.Text) && IsLoaded) await SearchTypedAsync(); };
        SearchQueueBtn.Click += (_, _) => AddToQueue(_queueRefs.Count > 0 ? _queueRefs : CurrentHits().Take(150).Select(h => h.Ref));
        foreach (var (title, items) in Examples)
        {
            SearchHelpList.Children.Add(new TextBlock { Text = title.ToUpper(), Classes = { "eyebrow" }, Margin = new(0, 12, 0, 2) });
            foreach (var (query, text) in items) SearchHelpList.Children.Add(SearchRow(query, text, null, async () => { ShowSearchCard(null); SearchBox.Text = query; await SearchAsync(); }));
        }
        InitOwnWords();
        InitSearchStart();
    }

    // ---- search builder: pick the kind of condition from a list instead of knowing the syntax -------------------------------

    void AddBuilderRow(int kind)
    {
        var box = new ComboBox { ItemsSource = BuilderKinds.Select(k => k.Name).ToList(), SelectedIndex = kind, Width = 180 };
        var text = new TextBox { PlaceholderText = L("Wort(e) …") };
        text.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await RunBuilderAsync(); };
        var remove = new Button { Content = "✕", Classes = { "tool" }, Width = 28, Height = 28 };
        ToolTip.SetTip(remove, L("Entfernen"));
        var row = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 6 };
        var pill = new Border { Classes = { "pill" }, Child = box };
        Grid.SetColumn(text, 1); Grid.SetColumn(remove, 2);
        row.Children.Add(pill); row.Children.Add(text); row.Children.Add(remove);
        _builderRows.Add((box, text));
        SearchBuilderRows.Children.Add(row);
        remove.Click += (_, _) => { _builderRows.RemoveAll(r => r.Text == text); SearchBuilderRows.Children.Remove(row); };
        AnimateIn(row, 0, 8);
    }

    string BuilderQuery() => string.Join(" ", _builderRows
        .Select(r => BuilderKinds[Math.Max(0, r.Kind.SelectedIndex)].Make((r.Text.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)) is var q && (r.Text.Text ?? "").Trim().Length > 0 ? q : "")
        .Where(q => q.Length > 0));

    async Task RunBuilderAsync()
    {
        var query = BuilderQuery();
        if (query.Length == 0) { SearchInfo.Text = L("Gib in mindestens ein Feld ein Wort ein."); return; }
        SearchBox.Text = query;   // the finished search stays visible, so the syntax can be learned from it
        await SearchAsync();
    }

    /// <summary>The Strong numbers behind the translated search word, as chips: a click searches that one word of the original text.</summary>
    void ShowSearchStrongs(IReadOnlyCollection<string>? ids)
    {
        SearchStrongsPanel.Children.Clear();
        if (ids is not { Count: > 0 }) return;
        SearchStrongsPanel.Children.Add(new TextBlock { Text = L("Grundtext-Wörter hinter dem Suchwort:"), Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 6, 4) });
        foreach (var id in ids.Take(14))
        {
            var chip = FilterChip(id, false, null, () => { SearchBox.Text = id; _ = SearchAsync(); }, L("Nur dieses Wort des Grundtexts suchen"));
            SearchStrongsPanel.Children.Add(chip);
            _ = FillLemmaAsync(chip, id);
        }
        if (ids.Count > 14) SearchStrongsPanel.Children.Add(new TextBlock { Text = $"+{ids.Count - 14}", Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center });
    }

    async Task FillLemmaAsync(Button chip, string id)
    {
        try
        {
            var entry = (await _strongs.SearchAsync(id, 1)).FirstOrDefault(e => e.Id == id);
            if (entry is not null) { chip.Content = $"{id}  {entry.Lemma}"; ToolTip.SetTip(chip, $"{entry.Lemma} – {Shorten(Mean(entry.Definition), 80)}"); }
        }
        catch { /* offline: the number alone is still useful */ }
    }

    static string ShortBook(BookInfo b) => BookData.ShortName(b.Id, BookNameLanguage) ?? b.CommonName;

    /// <summary>The hits shown: all, or those of the chosen book; with a chosen word form only the verses with it, and only it marked.</summary>
    IEnumerable<SearchResult> CurrentHits()
    {
        var hits = _hitBook is null ? _hits : _hits.Where(h => h.Ref.Book == _hitBook);
        if (_hitForm is not { } form) return hits;
        return hits.Select(h => h with { Spans = h.Spans.Where(s => h.Text.Substring(s.Start, s.Len).ToLowerInvariant() == form).ToList() }).Where(h => h.Spans.Count > 0);
    }

    /// <summary>A found word form chosen above the hits (lower case), or null for all.</summary>
    string? _hitForm;

    /// <summary>
    /// Which spellings the search found and how often, as buttons: so it is plain what was counted (Gott finds Gottes and gottlos too when
    /// words are matched by their beginning), and a click shows only the verses with that one form.
    /// </summary>
    void ShowFoundForms(TranslationInfo t)
    {
        SearchFormsPanel.Children.Clear();
        if (_foundByMeaning) return;
        var inBook = _hitBook is null ? _hits : _hits.Where(h => h.Ref.Book == _hitBook).ToList();
        var forms = HitViews.WordForms(inBook);
        if (forms.Count < 2 && _hitForm is null) return;
        SearchFormsPanel.Children.Add(new TextBlock { Text = L("Gefundene Formen:"), Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 6, 4) });
        const int Shown = 8;   // the rest behind "+n more": the list of verses stays in sight
        foreach (var (form, count) in forms.Take(_formsAll ? 400 : Shown))
        {
            var f = form;
            SearchFormsPanel.Children.Add(FilterChip($"{form}  {count:N0}", _hitForm == form, null, () => { _hitForm = _hitForm == f ? null : f; ShowHits(t); },
                _hitForm == form ? L("Wieder alle Formen zeigen") : L("Nur Verse mit „{0}“ zeigen", form)));
        }
        if (forms.Count > Shown)
        {
            var more = new Button { Content = _formsAll ? L("weniger") : L("+{0} weitere", forms.Count - Shown), Classes = { "tool" }, Width = double.NaN, Height = 24, Padding = new(8, 0), FontSize = 11, Margin = new(0, 0, 4, 4) };
            more.Click += (_, _) => { _formsAll = !_formsAll; ShowFoundForms(t); };
            SearchFormsPanel.Children.Add(more);
        }
    }
    bool _formsAll;

    void RememberSearch(string q)
    {
        _settings.SearchHistory.RemoveAll(x => x == q);
        _settings.SearchHistory.Insert(0, q);
        if (_settings.SearchHistory.Count > 12) _settings.SearchHistory.RemoveRange(12, _settings.SearchHistory.Count - 12);
        SaveSettings();
    }

    [GeneratedRegex(@"[\p{IsGreek}\p{IsGreekExtended}\p{IsHebrew}]")] private static partial Regex OriginalScript();

    /// <summary>What belongs to the last search goes before a new one begins.</summary>
    void ClearSearchResults()
    {
        SearchQueueBtn.IsVisible = false; UpdateHitActions(false);
        SearchBooksPanel.Children.Clear(); SearchStrongsPanel.Children.Clear(); SearchFormsPanel.Children.Clear();
        _hitBook = null; _hitForm = null; _formsAll = false; _queueRefs = [];
        _hitNotes.Clear(); _searchExtra = "";
        _similar = []; _similarFirst = _foundByMeaning = false;
        foreach (var fold in _foldSearchRows) fold();
    }

    async Task SearchAsync()
    {
        var text = SearchBox.Text?.Trim() ?? "";
        if (text.Length == 0 || TranslationBox.SelectedItem is not TranslationInfo t) return;
        if (_searching) { _searchNext = SearchAsync; return; }   // asked for while another one runs (it may load a whole Bible first): it comes right after it
        if (text.StartsWith(OwnWordsMark))   // from the history or a saved search
        {
            SearchBox.Text = text = text[OwnWordsMark.Length..].Trim();
            SetOwnWords(true);
            if (text.Length > 0) await SearchOwnWordsAsync(text);
            return;
        }
        SetOwnWords(false);
        _searchCount++;
        _searching = true;
        try
        {
            ClearSearchResults();
            var narrowTo = SearchInHitsCheck.IsChecked == true && _hits.Count > 0 ? _hits.Select(h => h.Ref).ToHashSet() : null;

            // 1. passages: "Joh 3,16" opens, several passages become a list of verses
            if (PassageParser.Parse(text, out var single) is { } passages)
            {
                RememberSearch(text);
                if (single)
                {
                    var p = passages[0];
                    await GoToPassageAsync(p);
                    SearchInfo.Text = L("Aufgeschlagen: {0} {1}{2}", PassageName(p), "", "").TrimEnd();
                    SearchList.ItemsSource = null; _hits = [];
                    return;
                }
                await ShowPassageListAsync(t, passages);
                return;
            }

            // 2. Hebrew/Greek words go to the Strong dictionary (not those of a search of their own: Sinn:ἀφίημι, Wurzel:אבד; nor in a Bible written in these letters)
            if (OriginalScript().IsMatch(text) && !OriginalFilterRx().IsMatch(text) && !GramRx().IsMatch(text) && !EntityRx().IsMatch(text) && !await WrittenInAsync(t, text))
            {
                RememberSearch(text);
                StrongSearchBox.Text = text; SideTabs.SelectedIndex = StrongTab;
                await SearchStrongAsync();
                return;
            }

            // 2b. Person:… / Ort:… / Bezug:"…": what a text is about; the rest of the query is an ordinary search within those verses
            var query = text;
            HashSet<VerseRef>? entityFilter = null;
            Dictionary<VerseRef, int>? entityBest = null;
            if (await ResolveEntitiesAsync(text) is { } entity)
            {
                if (entity.Verses.Count == 0)
                {
                    if (!entity.HasMessage) SearchInfo.Text = L("Keine Treffer in {0}.", t.ShortName);
                    SearchList.ItemsSource = null; _hits = []; return;
                }
                entityFilter = entity.Verses; query = entity.Remaining; entityBest = entity.Best;
                foreach (var (k, v) in entity.Notes) _hitNotes[k] = v;
            }

            // 2c. Gram:"verb aorist" (grammar of the Greek/Hebrew text) and in:"Mt 1-5" (only these passages); the rest is an ordinary search
            if (await ResolveGrammarAsync(query) is { } gram)
            {
                if (gram.Failed || gram.Verses.Count == 0)
                {
                    if (!gram.Failed) SearchInfo.Text = L("Keine Treffer in {0}.", t.ShortName);
                    SearchList.ItemsSource = null; _hits = []; return;
                }
                if (entityFilter is null) entityFilter = gram.Verses; else entityFilter.IntersectWith(gram.Verses);
                query = gram.Rest;
                foreach (var (k, v) in gram.Notes) _hitNotes[k] = _hitNotes.TryGetValue(k, out var old) ? old + "\n" + v : v;
            }

            // 2d. Sinn:, Meint:, LXX:, Kongruenz:, Ereignis: (meaning, persons meant, Septuagint, agreement, events)
            if (await ResolveOriginalFiltersAsync(query, t) is { } meaning)
            {
                if (meaning.Failed || meaning.Verses.Count == 0)
                {
                    if (!meaning.Failed) SearchInfo.Text = L("Keine Treffer in {0}.", t.ShortName);
                    SearchList.ItemsSource = null; _hits = []; return;
                }
                if (entityFilter is null) entityFilter = meaning.Verses; else entityFilter.IntersectWith(meaning.Verses);
                query = meaning.Rest;
                foreach (var (k, v) in meaning.Notes) _hitNotes[k] = _hitNotes.TryGetValue(k, out var old) ? old + "\n" + v : v;
            }
            query = ScopeFilter.Extract(query, out var ranges, out var scopeError);
            if (scopeError is not null) { SearchInfo.Text = scopeError; SearchList.ItemsSource = null; _hits = []; return; }

            // 3. full-text / lemma / Strong search (loading a whole Bible can take a moment: placeholders in the shape of the hits show it)
            ShowSearchSkeleton(true);
            var corpus = await CorpusForAsync(t);

            _currentBookForSearch = _curBook;
            var scope = SearchScopeBox.SelectedIndex is var si and > 0 && si < Scopes.Length ? Scopes[si].Match : null;
            var books = scope is null ? null : _books.Select(b => b.Id).Where(scope).ToHashSet();
            var options = new SearchOptions((WordMatch)Math.Max(0, SearchMatchBox.SelectedIndex), SearchCaseCheck.IsChecked == true, SearchOriginalCheck.IsChecked == true,
                Ranges[Math.Clamp(SearchRangeBox.SelectedIndex, 0, Ranges.Length - 1)].Range, Accents: SearchAccentsCheck.IsChecked != true, Language: t.Language);
            if (IsJesusScope(SearchScopeBox.SelectedIndex))
            {
                corpus = await JesusCorpusAsync(t) ?? [];
                if (corpus.Count == 0) { SearchInfo.Text = _searchExtra.Length > 0 ? _searchExtra : L("Diese Übersetzung kennzeichnet die Worte Jesu nicht (Rotdruck). Wähle eine andere, z. B. eine englische oder die Schlachter."); SearchList.ItemsSource = null; _hits = []; return; }
                books = null;
            }
            var searched = narrowTo is null ? corpus : corpus.Where(c => narrowTo.Contains(c.Ref)).ToList();
            if (entityFilter is not null) searched = searched.Where(c => entityFilter.Contains(c.Ref)).ToList();
            if (ranges is not null) searched = searched.Where(c => ScopeFilter.Contains(ranges, c.Ref)).ToList();

            _strongIndexes.TryGetValue(t.Id, out var strongs);
            var outcome = query.Length == 0
                ? new SearchOutcome(searched.Where(c => books is null || books.Contains(c.Ref.Book)).Select(c => new SearchResult(c.Ref, c.Text, [])).ToList(), null, false)
                : await Task.Run(() => SearchEngine.Run(searched, query, strongs, options, books));
            var again = outcome.NeedsStrongs;
            if (outcome.NeedsStrongs)
            {
                strongs = await StrongsForAsync(t);
                if (strongs is null) return;
            }
            // a translation without Strong numbers: "no hits" would not be true. The numbers are looked up in the Greek and Hebrew text instead
            if (strongs is { IsEmpty: true } && query.Length > 0 && SearchQuery.Parse(query, out _) is { } parsed && (SearchEngine.UsesStrongs(parsed) || options.Original))
            {
                if (options.Original || NeedsTranslatedWords(parsed))
                {
                    SearchInfo.Text = L("{0} hat keine Strong-Nummern. „Im Grundtext suchen“, O=… und G…=Wort brauchen eine Übersetzung mit Strong-Nummern (z. B. KJV); eine Strong-Nummer allein (G3056) geht auch hier.", t.ShortName);
                    SearchList.ItemsSource = null; _hits = []; return;
                }
                strongs = await OriginalStrongsAsync(QueryHasGreekNumber(query), QueryHasHebrewNumber(query));
                if (strongs is null) return;
                _searchExtra += (_searchExtra.Length > 0 ? "\n" : "") + L("{0} hat keine Strong-Nummern: Die Verse sind über den hebräischen und griechischen Grundtext gefunden, das Wort ist darin nicht markiert.", t.ShortName);
                again = true;
            }
            if (again) outcome = await Task.Run(() => SearchEngine.Run(searched, query, strongs, options, books));
            if (outcome.Error is not null) { SearchInfo.Text = outcome.Error; SearchList.ItemsSource = null; _hits = []; return; }

            // 4. what only nearly fits: misspelt, half remembered, described
            if (_settings.SearchSimilar && !options.Original && outcome.Results.Count == 0 && query.Length > 0
                && await Task.Run(() => SearchEngine.WithoutAccents(searched, query, strongs, options, books)) is { } loose)
            {
                var typed = query;
                (outcome, query, options) = loose;
                _searchExtra += (_searchExtra.Length > 0 ? "\n" : "") + (query != typed ? L("Kein Vers mit „{0}“. Gesucht wurde „{1}“.", typed, query)
                    : L("Kein Vers mit „{0}“ in genau dieser Schreibweise. Gesucht wurde ohne Rücksicht auf Umlaute und Akzente.", typed));
            }
            if (_settings.SearchSimilar && !options.Original && PassageFinder.IsPlain(text))
            {
                var fit = await FindSimilarAsync(t, text, searched, books);
                if (outcome.Results.Count == 0 && fit.Corrected is { } corrected && await Task.Run(() => SearchEngine.Run(searched, corrected, strongs, options, books)) is { Results.Count: > 0 } right)
                {
                    outcome = right; query = corrected;
                    _searchExtra = L("Kein Vers mit „{0}“. Gesucht wurde „{1}“.", text, corrected);
                }
                if (outcome.Results.Count == 0 && fit.Verses.Count > 0)
                {
                    RememberSearch(text);
                    ShowFound(t, fit.Verses, L("Kein Vers enthält genau diese Wörter. Das passt am besten, das Passendste zuerst."));
                    return;
                }
                PlaceSimilar(text, fit, outcome.Results);
            }

            RememberSearch(text);
            _hits = outcome.Results.ToList();
            var (runFilter, runEntity, runRanges) = (narrowTo, entityFilter, ranges);
            NoteSearchRun(new(query, options, books, IsJesusScope(SearchScopeBox.SelectedIndex), r => (runFilter is null || runFilter.Contains(r)) && (runEntity is null || runEntity.Contains(r)) && (runRanges is null || ScopeFilter.Contains(runRanges, r))));
            if (entityBest is { Count: > 0 }) _hits = _hits.OrderByDescending(h => entityBest.GetValueOrDefault(h.Ref)).ToList();   // strongest references first
            ShowHits(t);
            ShowSearchStrongs(outcome.Strongs);
            SuggestOwnWords(text);
        }
        catch (Exception ex) { SearchInfo.Text = L("Fehler: ") + NetError.Describe(ex); }
        finally { SearchDone(); }
    }

    /// <summary>True when the open translation is written in the letters of the search (a Greek New Testament, a Hebrew Bible): its own text is searched then.</summary>
    async Task<bool> WrittenInAsync(TranslationInfo t, string text)
    {
        if (!OriginalScript().IsMatch(t.Name + t.ShortName) && t.Language is not ("grc" or "ell" or "el" or "hbo" or "heb" or "he" or "yid" or "yi")) return false;
        var corpus = await CorpusForAsync(t);
        var greek = OriginalSearch.IsGreek(text);
        return corpus.Take(200).Concat(corpus.TakeLast(200)).Any(v => greek ? OriginalSearch.IsGreek(v.Text) : OriginalSearch.IsHebrew(v.Text));
    }

    /// <summary>What was asked for while a search was still running (only the last of it): before, it was dropped without a word.</summary>
    Func<Task>? _searchNext;

    void SearchDone()
    {
        _searching = false;
        ShowSearchSkeleton(false);
        if (_searchNext is not { } next) return;
        _searchNext = null;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = next());
    }

    Control? _searchSkeleton;

    /// <summary>The breathing placeholders over the list of hits while a search runs (only after a short moment: a fast search shows none).</summary>
    void ShowSearchSkeleton(bool on)
    {
        if (SearchList.Parent is not Panel host) return;
        if (!on) { if (_searchSkeleton is { } old) host.Children.Remove(old); _searchSkeleton = null; SearchList.Opacity = 1; return; }
        if (_searchSkeleton is not null) return;
        ShowSearchStart(false);
        var sk = _searchSkeleton = Skeleton.Rows();
        Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (_searchSkeleton == sk && _searching) { host.Children.Add(sk); SearchList.Opacity = 0; } }, TimeSpan.FromMilliseconds(120));
    }

    static bool NeedsTranslatedWords(SearchNode n) => n switch
    {
        OriginalNode or StrongWordNode => true,
        NotNode x => NeedsTranslatedWords(x.Inner),
        NearNode nn => NeedsTranslatedWords(nn.Left) || NeedsTranslatedWords(nn.Right),
        AndNode a => a.Items.Any(NeedsTranslatedWords),
        OrNode o => o.Items.Any(NeedsTranslatedWords),
        _ => false,
    };

    static bool QueryHasGreekNumber(string query) => Regex.IsMatch(query, @"(?<![\p{L}\p{N}])[Gg][0-9]");
    static bool QueryHasHebrewNumber(string query) => Regex.IsMatch(query, @"(?<![\p{L}\p{N}])[Hh][0-9]");

    readonly Dictionary<(bool, bool), StrongIndex> _originalIndexes = [];

    /// <summary>The Strong numbers of the Greek New Testament and the Hebrew Old Testament, verse by verse: for translations that carry none.</summary>
    async Task<StrongIndex?> OriginalStrongsAsync(bool greek, bool hebrew)
    {
        if (!greek && !hebrew) greek = hebrew = true;
        if (_originalIndexes.TryGetValue((greek, hebrew), out var known)) return known;
        try
        {
            var words = new List<GrammarWord>();
            if (greek) words.AddRange(await GreekWordsAsync());
            if (hebrew) words.AddRange(await HebrewWordsAsync());
            return _originalIndexes[(greek, hebrew)] = await Task.Run(() => new StrongIndex(words.Where(w => w.Strong.Length > 1).Select(w => new StrongsOccurrence(w.Strong, new VerseRef(w.Book, w.Chapter, w.Verse), ""))));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            SearchInfo.Text = L("Der Grundtext ließ sich nicht laden: {0}", NetError.Describe(ex));
            SearchList.ItemsSource = null; _hits = [];
            return null;
        }
    }

    void ShowHits(TranslationInfo t)
    {
        var list = CurrentHits().ToList();
        _fillingHits = true;
        var entries = list.Take(ShownHits).Select(h => new Entry(h.Ref, $"{Label(h.Ref)}\n{h.Marked()}" + (_hitNotes.TryGetValue(h.Ref, out var note) ? "\n" + note : ""))).ToList();
        SearchList.ItemsSource = _hitBook is null && _hitForm is null ? WithSimilar(entries) : entries;   // one book or one form was asked for: only that
        _fillingHits = false;
        ShowSearchView();
        var words = _foundByMeaning ? 0 : list.Sum(h => h.Spans.Count);
        SearchInfo.Text = _hits.Count == 0 ? L("Keine Treffer in {0}.", t.ShortName)
            : words == 0 ? L("{0} Verse in {1}{2}", list.Count.ToString("N0"), t.ShortName, (list.Count > ShownHits ? L(" (erste {0} angezeigt)", ShownHits) : ""))
            : L("{0} Verse · {1} Fundstellen in {2}{3}", list.Count.ToString("N0"), words.ToString("N0"), t.ShortName, (list.Count > ShownHits ? L(" (erste {0} angezeigt)", ShownHits) : ""));
        if (_hitForm is not null) SearchInfo.Text += " · " + L("nur „{0}“", _hitForm);
        if (_hits.Count > 0 && _searchExtra.Length > 0) SearchInfo.Text += "\n" + _searchExtra;
        SearchQueueBtn.IsVisible = false; UpdateHitActions(list.Count > 0);   // it is in "Treffer ▾" (at the foot of the folded head it was half hidden behind the row of views)
        ShowFoundForms(t);

        // hits per book, in Bible order; click narrows the list to that book, click again shows all (with a chosen form: the verses with it)
        SearchBooksPanel.Children.Clear();
        var perBook = (_hitForm is null ? _hits : _hits.Where(h => h.Spans.Any(s => h.Text.Substring(s.Start, s.Len).ToLowerInvariant() == _hitForm)))
            .GroupBy(h => h.Ref.Book).ToDictionary(g => g.Key, g => g.Count());
        if (perBook.Count > 1)
            foreach (var b in _books.Where(b => perBook.ContainsKey(b.Id)))
            {
                var active = _hitBook == b.Id;
                var chip = new Button
                {
                    Content = $"{(ShortBook(b))} {perBook[b.Id]}", Classes = { "tool" }, Width = double.NaN, Height = 24, Padding = new(7, 0),
                    FontSize = 11, Margin = new(0, 0, 4, 4), Background = active ? Res("BsAccentSoft") : null, BorderBrush = new SolidColorBrush(HomeView.ColorOf(b.Id)), BorderThickness = new(0, 0, 0, 2),
                };
                ToolTip.SetTip(chip, L("{0}: {1} Verse", b.CommonName, perBook[b.Id]));
                var id = b.Id;
                chip.Click += (_, _) => { _hitBook = _hitBook == id ? null : id; ShowHits(t); };
                SearchBooksPanel.Children.Add(chip);
            }
    }

    async Task ShowPassageListAsync(TranslationInfo t, IReadOnlyList<PassageRef> passages)
    {
        var entries = new List<Entry>();
        var capped = false;
        foreach (var p in passages)
        {
            for (var c = p.Chapter; c <= (p.ToChapter ?? p.Chapter) && !capped; c++)
            {
                var ch = await _provider.GetChapterAsync(t.Id, p.Book, c);
                foreach (var v in ch.Verses)
                {
                    if (p.FromVerse is int from && p.ToChapter is null && (v.Number < from || v.Number > (p.ToVerse ?? from))) continue;
                    if (p.FromVerse is int f2 && p.ToChapter is int tc && ((c == p.Chapter && v.Number < f2) || (c == tc && v.Number > (p.ToVerse ?? int.MaxValue)))) continue;
                    var r = new VerseRef(p.Book, c, v.Number);
                    entries.Add(new Entry(r, $"{Label(r)}\n{v.Text.Trim()}"));
                    if (entries.Count >= 150) { capped = true; break; }
                }
            }
        }
        _hits = [];
        SearchList.ItemsSource = entries;
        SearchInfo.Text = (passages.Count == 1 ? L("{0} Verse aus 1 Stelle{1} · {2}", entries.Count, (capped ? L(" (Maximum 150)") : ""), t.ShortName) : L("{0} Verse aus {1} Stellen{2} · {3}", entries.Count, passages.Count, (capped ? L(" (Maximum 150)") : ""), t.ShortName));
        SearchQueueBtn.IsVisible = false;
        if (entries.Count > 0)
        {
            SearchQueueBtn.IsVisible = true;
            _queueRefs = entries.Select(e => e.Ref).ToList();
        }
    }
}
