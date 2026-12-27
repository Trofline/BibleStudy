using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;
using BibleStudy.Core.Search;

namespace BibleStudy.App;

/// <summary>
/// The echoes tab: which verses of the Bible use the same rare words or fixed expressions as the clicked verse, worked out from the Hebrew and Greek text
/// (<see cref="EchoIndex"/>). Each verse found stands on a card with both originals, and a word they share has the same colour everywhere on the card,
/// in the translation too where that has Strong's numbers. Needs no download and no internet for the comparison.
/// </summary>
public partial class MainWindow
{
    const int EchoTab = 36;
    const int EchoPage = 8, EchoMost = 60;

    /// <summary>The colours of the shared words, laid behind the text: they can be told apart on a light and a dark page.</summary>
    static readonly Color[] EchoColors = [Color.Parse("#E0A526"), Color.Parse("#3B9EE8"), Color.Parse("#4DB86A"), Color.Parse("#E0607E"), Color.Parse("#9A78E0"), Color.Parse("#2FB5B0"), Color.Parse("#E07F3A")];

    readonly StackPanel _echoResults = new() { Spacing = 10 };
    readonly TextBlock _echoStatus = new() { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
    readonly List<(Button Button, string Value)> _echoScopeButtons = [], _echoPartButtons = [];
    bool _echoBuilt, _echoChapter;
    string _echoPart = "";      // "" = the whole Bible, "OT", "NT"
    string _echoShown = "";     // what the list shows: the same again is not worked out anew
    int _echoRun;

    /// <summary>An echo with both places counted as the open Bible counts.</summary>
    sealed record EchoHit(Echo Echo, VerseRef From, VerseRef Place);

    void BuildEchoShell()
    {
        _echoBuilt = true;
        EchoPanel.Children.Clear();
        EchoPanel.Children.Add(new TextBlock { Text = L("ECHOS IM GRUNDTEXT"), Classes = { "eyebrow" } });
        EchoPanel.Children.Add(FoldableText(new TextBlock
        {
            Text = L("Die Bibel zitiert sich oft selbst, manchmal nur mit einem seltenen Wort. Hier siehst du Verse, die im Hebräischen oder Griechischen dieselben seltenen Wörter oder festen Wendungen haben wie der angeklickte Vers. Gemeinsame Wörter haben dieselbe Farbe. Zwischen Altem und Neuem Testament vergleicht BibleStudy über die Septuaginta, die alte griechische Übersetzung. Ob ein Echo gewollt ist, entscheidest du am Text."),
            Classes = { "caption" }, TextWrapping = TextWrapping.Wrap,
        }));
        Border Choice(List<(Button, string)> list, Action<string> pick, params (string Text, string Value)[] options)
        {
            var row = new WrapPanel();
            foreach (var (text, value) in options)
            {
                var b = new Button { Classes = { "seg" }, Content = text };
                b.Click += (_, _) => { pick(value); _ = ShowEchoesAsync(); };
                list.Add((b, value));
                row.Children.Add(b);
            }
            return new Border { Classes = { "segtrack" }, Child = row, HorizontalAlignment = HorizontalAlignment.Left };
        }
        EchoPanel.Children.Add(new ButtonRow
        {
            Children =
            {
                Choice(_echoScopeButtons, v => _echoChapter = v == "chapter", (L("Vers"), "verse"), (L("Ganzes Kapitel"), "chapter")),
                Choice(_echoPartButtons, v => _echoPart = v, (L("Ganze Bibel"), ""), (L("Altes Testament"), "OT"), (L("Neues Testament"), "NT")),
            },
        });
        EchoPanel.Children.Add(_echoStatus);
        EchoPanel.Children.Add(_echoResults);
    }

    /// <summary>Another verse or chapter was chosen while the tab is on screen.</summary>
    void FollowEchoes() { if (TabActive(EchoTab)) _ = ShowEchoesAsync(); }

    /// <summary>Opens the tab with the echoes of the chosen verses (from the menu of a verse).</summary>
    void OpenEchoes()
    {
        _echoChapter = false;
        RevealSideTab(EchoTab);
        _ = ShowEchoesAsync();   // the tab may have been open already
    }

    async Task ShowEchoesAsync()
    {
        if (!_echoBuilt) BuildEchoShell();
        var (book, chapter) = (_curBook, _curChapter);
        if (book == "") return;
        var verses = ChosenVerses();
        var whole = _echoChapter || verses.Count == 0;   // nothing chosen yet: the chapter
        foreach (var (b, v) in _echoScopeButtons) b.Classes.Set("active", v == (whole ? "chapter" : "verse"));
        foreach (var (b, v) in _echoPartButtons) b.Classes.Set("active", v == _echoPart);
        var bible = TranslationBox.SelectedItem as TranslationInfo;
        var key = $"{bible?.Id}|{book}|{chapter}|{(whole ? "" : string.Join(',', verses))}|{_echoPart}";
        if (key == _echoShown) return;
        var run = ++_echoRun;
        _echoShown = key;
        _echoResults.Children.Clear();
        if (!SyntaxProvider.IsAvailable(book)) { _echoStatus.Text = L("Für dieses Buch gibt es keine Grundtextdaten."); return; }
        var place = whole ? $"{BookName(book)} {chapter}" : PlaceOf(verses);
        _echoStatus.Text = L("Vergleiche {0} mit der ganzen Bibel …", place);
        try
        {
            if (whole) verses = [.. Enumerable.Range(1, await VersesInChapterAsync(book, chapter))];
            // the data counts as the Hebrew Bible does, the open Bible perhaps not
            var from = new Dictionary<VerseRef, VerseRef>();
            foreach (var v in verses)
            {
                var r = new VerseRef(book, chapter, v);
                var there = await SyntaxPlaceAsync(r);
                from.TryAdd(new VerseRef(book, there.Chapter, there.Verse), r);
            }
            var counting = await OpenCountingAsync();
            VerseRef ToOpen(VerseRef r)
            {
                if (counting is null || !BookCategories.IsOldTestament(BookCategories.Of(r.Book))) return r;
                var (c, v) = counting.FromHebrew(r.Book, r.Chapter, r.Verse);
                return new VerseRef(r.Book, c, v);
            }
            var part = _echoPart;
            var hits = await Task.Run(() =>
            {
                var index = EchoIndex.Bible;
                var found = from.Count == 1 ? index.Of(from.Keys.First(), int.MaxValue) : index.OfPassage(from.Keys, int.MaxValue);
                return found.Where(e => part == "" || BookCategories.IsOldTestament(BookCategories.Of(e.Place.Book)) == (part == "OT"))
                    .Take(EchoMost).Select(e => new EchoHit(e, from[e.From], ToOpen(e.Place))).ToList();
            });
            if (run != _echoRun) return;
            if (hits.Count == 0)
            {
                _echoStatus.Text = L("Zu {0} gibt es hier kein Echo: Kein anderer Vers teilt genug seltene Wörter.", place);
                return;
            }
            _echoStatus.Text = hits.Count == 1 ? L("1 Echo zu {0}", place) : hits.Count == EchoMost ? L("Die {0} stärksten Echos zu {1}", hits.Count, place) : L("{0} Echos zu {1}, das stärkste zuerst", hits.Count, place);
            await ShowEchoPageAsync(hits, 0, bible, from.Count > 1, run);
        }
        catch (Exception ex)
        {
            if (run != _echoRun) return;
            _echoShown = "";   // the next click tries again
            _echoStatus.Text = L("Echos nicht verfügbar: ") + NetError.Describe(ex);
        }
    }

    /// <summary>The next cards, and a button for more; what needs the internet (text of the translation, known references) may be missing.</summary>
    async Task ShowEchoPageAsync(List<EchoHit> hits, int start, TranslationInfo? bible, bool several, int run)
    {
        var page = hits.Skip(start).Take(EchoPage).ToList();
        async Task<Verse?> TextOf(VerseRef r)
        {
            if (bible is null) return null;
            try { return (await _provider.GetChapterAsync(bible.Id, r.Book, r.Chapter)).Verses.FirstOrDefault(v => r.Verse >= v.Number && r.Verse <= Math.Max(v.Number, v.End)); }
            catch (Exception) { return null; }   // the originals and the shared words are there all the same
        }
        async Task<IReadOnlyList<CrossRef>> KnownOf(VerseRef r)
        {
            try { return await XrefsOfAsync(r); }
            catch (Exception) { return []; }
        }
        var texts = await Task.WhenAll(page.Select(h => TextOf(h.Place)));
        var known = new Dictionary<VerseRef, IReadOnlyList<CrossRef>>();
        foreach (var r in page.Select(h => h.From).Distinct()) known[r] = await KnownOf(r);
        if (run != _echoRun) return;

        for (var i = 0; i < page.Count; i++)
        {
            var h = page[i];
            var listed = known[h.From].Any(x => x.Target.Book == h.Place.Book && x.Target.Chapter == h.Place.Chapter && h.Place.Verse >= x.Target.Verse && h.Place.Verse <= Math.Max(x.Target.Verse, x.EndVerse));
            _echoResults.Children.Add(EchoCard(h, texts[i], several, listed));
        }
        if (start + EchoPage < hits.Count)
        {
            var more = new Button { Content = L("Mehr anzeigen"), HorizontalAlignment = HorizontalAlignment.Left };
            more.Click += async (_, _) => { _echoResults.Children.Remove(more); await ShowEchoPageAsync(hits, start + EchoPage, bible, several, run); };
            _echoResults.Children.Add(more);
        }
        else _echoResults.Children.Add(Muted(SyntaxProvider.Attribution));
    }

    /// <summary>"H0871a" and "H871" are the same word here.</summary>
    static string PlainStrong(string id) =>
        id.Length > 1 && int.TryParse(new string([.. id.Skip(1).TakeWhile(char.IsAsciiDigit)]), out var n) ? char.ToUpperInvariant(id[0]) + n.ToString(System.Globalization.CultureInfo.InvariantCulture) : id;

    static IBrush EchoBrush(int i) => new SolidColorBrush(EchoColors[i % EchoColors.Length], 0.34);

    Border EchoCard(EchoHit h, Verse? text, bool several, bool listed)
    {
        var index = EchoIndex.Bible;
        var e = h.Echo;
        var color = e.Shared.Select((l, i) => (l.Strong, i)).ToDictionary(x => x.Strong, x => x.i);

        // the place, and how strong the echo is
        var name = new TextBlock { Text = several ? $"{Label(h.From)}  →  {Label(h.Place)}" : Label(h.Place), FontSize = 15.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        name.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        var open = new Button { Classes = { "ghost" }, Content = name, Padding = new(0, 2), HorizontalAlignment = HorizontalAlignment.Left };
        ToolTip.SetTip(open, L("Stelle öffnen"));
        open.Click += (_, _) => FollowXref(h.Place, h.Place.Verse);
        var head = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
        var strength = StrengthBars(e.Strength);
        Grid.SetColumn(strength, 1);
        head.Children.Add(open); head.Children.Add(strength);
        var stack = new StackPanel { Spacing = 8, Children = { head } };

        // the verse in the open Bible; the words behind the shared ones are coloured where the Bible names them
        if (text is not null)
        {
            var numbers = new Dictionary<string, int>();
            foreach (var w in index.WordsOf(e.Place))
                if (w.Lemma >= 0 && color.TryGetValue(index.StrongOf(w, e.ThroughGreek), out var c)) numbers.TryAdd(PlainStrong(index.Lemma(w.Lemma).Strong), c);
            var body = new TextBlock { TextWrapping = TextWrapping.Wrap, FontFamily = ScriptureFont, FontSize = 16, LineHeight = 24, Inlines = [] };
            foreach (var s in text.Segments)
            {
                if (s.NoteId is not null) { body.Inlines!.Add(new Run(" ")); continue; }
                var c = s.Strongs?.Select(id => numbers.TryGetValue(PlainStrong(id), out var n) ? n : -1).Where(n => n >= 0).DefaultIfEmpty(-1).Min() ?? -1;
                var core = s.Text.Trim();
                if (c < 0 || core.Length == 0) { body.Inlines!.Add(new Run(s.Text)); continue; }
                var at = s.Text.IndexOf(core, StringComparison.Ordinal);   // the spaces around the word stay without colour
                if (at > 0) body.Inlines!.Add(new Run(s.Text[..at]));
                body.Inlines!.Add(new Run(core) { Background = EchoBrush(c) });
                if (at + core.Length < s.Text.Length) body.Inlines!.Add(new Run(s.Text[(at + core.Length)..]));
            }
            stack.Children.Add(body);
        }

        // both originals, one above the other
        var originals = new StackPanel { Spacing = 6 };
        foreach (var (place, label) in new[] { (e.From, h.From), (e.Place, h.Place) })
        {
            var words = index.WordsOf(place);
            var hebrew = BookCategories.IsOldTestament(BookCategories.Of(place.Book));
            var line = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontFamily = hebrew ? HebrewFont : ScriptureFont, FontSize = hebrew ? 20 : 16.5, LineHeight = hebrew ? 32 : 25, Inlines = [],
                FlowDirection = hebrew ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            };
            for (var i = 0; i < words.Count; i++)
            {
                var run = new Run(hebrew ? Heb(words[i].Text) : words[i].Text);
                if (color.TryGetValue(index.StrongOf(words[i], e.ThroughGreek), out var c)) run.Background = EchoBrush(c);
                line.Inlines!.Add(run);
                if (i < words.Count - 1) line.Inlines.Add(new Run(" "));
            }
            originals.Children.Add(new StackPanel { Spacing = 1, Children = { Muted(Label(label)), line } });
        }
        var box = new Border { Padding = new(12, 8), CornerRadius = new(10), Child = originals };
        box.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface2"));
        stack.Children.Add(box);

        // the shared words; a tap lists everywhere they occur
        var chips = new WrapPanel();
        var meanings = new List<(TextBlock Text, EchoLemma Lemma)>();
        static string Written(EchoLemma l, string meaning) => meaning.Length > 0 ? $"{l.Text}  {meaning}" : l.Text;
        foreach (var l in e.Shared)
        {
            var label = new TextBlock { Text = Written(l, Mean(l.Gloss)), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
            meanings.Add((label, l));
            var dot = new Border { Width = 9, Height = 9, CornerRadius = new(4.5), Background = new SolidColorBrush(EchoColors[color[l.Strong] % EchoColors.Length]), VerticalAlignment = VerticalAlignment.Center };
            var chip = new Button { Classes = { "tool" }, Width = double.NaN, Height = IsPhone ? 36 : 28, Padding = new(9, 0), Margin = new(0, 0, 6, 6), Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { dot, label } } };
            ToolTip.SetTip(chip, L("Alle Vorkommen") + " · " + l.Strong);
            var plain = PlainStrong(l.Strong);
            chip.Click += async (_, _) => await ShowConcordanceAsync($"{plain[0]}{int.Parse(plain[1..]):D4}", $"{plain}  {l.Text}");
            chips.Children.Add(chip);
        }
        stack.Children.Add(chips);
        _ = WarmMeaningsAsync(e.Shared.Select(l => l.Gloss).Where(g => g.Length > 0), () => { foreach (var (t, l) in meanings) t.Text = Written(l, Mean(l.Gloss)); });

        // what kind of echo it is
        var facts = new List<string>();
        if (e.Phrases > 0) facts.Add(L("Wörter stehen in beiden Versen eng beieinander"));
        if (e.ThroughGreek) facts.Add(L("Verglichen über die Septuaginta"));
        if (listed) facts.Add(L("Auch als Querverweis bekannt"));
        if (facts.Count > 0) stack.Children.Add(Muted(string.Join(" · ", facts)));

        var tab = new Button { Content = L("Im Zusammenhang lesen") };
        ToolTip.SetTip(tab, L("Im Zusammenhang in neuem Reiter öffnen"));
        tab.Click += (_, _) => OpenContextTab(h.Place, h.Place.Verse);
        var keep = new Button { Content = L("Als Querverweis merken") };
        keep.Click += async (_, _) =>
        {
            keep.IsEnabled = false;
            _vault.AddMyXref(h.From, h.Place, h.Place.Verse, L("Echo: {0}", string.Join(", ", e.Shared.Take(3).Select(l => l.Text))));
            _myXrefKey = null;
            keep.Content = L("Gespeichert");
            StatusText.Text = L("Querverweis {0} → {1} gespeichert.", Label(h.From), Label(h.Place));
            if (h.From.Book == _curBook && h.From.Chapter == _curChapter) await RedrawChapterAsync();
        };
        stack.Children.Add(new ButtonRow { Children = { tab, keep } });

        var card = Card(stack);
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        return card;
    }

    /// <summary>Three bars that fill with the strength, and its name.</summary>
    StackPanel StrengthBars(EchoStrength s)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < 3; i++)
        {
            var bar = new Border { Width = 4, Height = 6 + i * 4, CornerRadius = new(2), VerticalAlignment = VerticalAlignment.Bottom };
            bar.Bind(Border.BackgroundProperty, this.GetResourceObservable(i <= (int)s ? "BsAccent" : "BsBorder"));
            row.Children.Add(bar);
        }
        row.Children.Add(new TextBlock { Text = s switch { EchoStrength.Strong => L("stark"), EchoStrength.Clear => L("deutlich"), _ => L("leise") }, Classes = { "caption" }, Margin = new(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        return row;
    }
}
