using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;

namespace BibleStudy.App;

/// <summary>What the list of verses beside a graph needs from the program.</summary>
public sealed class GraphStudyHost
{
    public required Func<VerseSpan, string> Label { get; init; }
    /// <summary>The words of the verses of one chapter in the shown translation.</summary>
    public required Func<string, int, Task<Func<int, string>>> Texts { get; init; }
    /// <summary>All verses of the shown translation for the search (loaded once, may take a moment: reports what it does).</summary>
    public required Func<Action<string>, Task<Func<VerseRef, string>?>> WholeBible { get; init; }
    public required Action<VerseSpan> Open { get; init; }
    public required Func<StudyPair, bool> IsRemembered { get; init; }
    /// <summary>Remembers both passages or takes them off again; the answer says which.</summary>
    public required Func<StudyPair, Func<VerseSpan, string>, bool> Remember { get; init; }
    public required Action<StudyPair, Func<VerseSpan, string>> Mark { get; init; }
    public required Action<Control, IReadOnlyList<StudyPair>, Func<VerseSpan, string>> Canvas { get; init; }
    /// <summary>The menu with everything else that can be done with one pair.</summary>
    public required Action<Control, StudyPair, Func<VerseSpan, string>> More { get; init; }
    /// <summary>The menu for all pairs of the list: title, a book to search for (if it is about one), the pairs, their words.</summary>
    public required Action<Control, string, string?, IReadOnlyList<StudyPair>, Func<IReadOnlyList<StudyPair>, Task<Func<VerseSpan, string>>>> All { get; init; }
}

/// <summary>
/// Beside a graph: the verses behind a book, a band, a chapter or a node, both sides with their words. The list can be narrowed to one book
/// on the other side, searched and sorted; each pair can be opened, remembered, marked, put on a canvas or taken along in other ways.
/// </summary>
public sealed class GraphStudyPanel : UserControl
{
    const int Page = 30;

    public GraphStudyHost? Host { get; set; }
    public event Action? CloseRequested;
    /// <summary>The list was narrowed to one book on the other side (null: all of them again).</summary>
    public event Action<string?>? PartnerChosen;
    /// <summary>On a phone: a tap on the head makes the list as high as the page, and back.</summary>
    public event Action? HeadTapped;

    readonly TextBlock _title = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _count = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    readonly TextBox _search = new() { PlaceholderText = L("Wort oder Stelle, z. B. Glaube oder Jes 53") };
    readonly ComboBox _order = new() { ItemsSource = new[] { L("Wichtigste zuerst"), L("In Bibelreihenfolge") }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly Button _all = new() { Content = L("Alle …") };
    readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new(0, 0, 0, 8) };   // below: the bar to scroll
    readonly ScrollViewer _chipRow;
    readonly StackPanel _tools = new() { Spacing = 6, Margin = new(14, 0, 14, 8) };
    readonly StackPanel _cards = new() { Spacing = 10, Margin = new(14, 2, 14, 16) };
    readonly StackPanel _scrolled = new();
    readonly StackPanel _top = new();
    readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    readonly Button _more = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(300) };

    readonly Dictionary<(string, int), Func<int, string>> _texts = [];
    List<StudyPair> _pairs = [], _shown = [];
    string? _partner, _book;
    Func<string, string> _bookName = s => s;
    int _drawn, _version, _textsRun;
    bool _filling;

    /// <summary>The pairs that are in the list now, with the search and the chosen book.</summary>
    public IReadOnlyList<StudyPair> Shown => _shown;
    public string? Partner => _partner;

    public GraphStudyPanel()
    {
        _count.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        this.Bind(BackgroundProperty, this.GetResourceObservable("BsSurface"));
        this.Bind(BorderBrushProperty, this.GetResourceObservable("BsBorder"));

        var close = new Button { Content = new Icon { Data = Geometry.Parse(MainWindow.IcoClose), IconSize = 16 }, Classes = { "ghost" }, Padding = new(8), VerticalAlignment = VerticalAlignment.Top };
        ToolTip.SetTip(close, L("Schließen")); AutomationProperties.SetName(close, L("Schließen"));
        close.Click += (_, _) => CloseRequested?.Invoke();
        var words = new StackPanel { Children = { _title, _count }, Background = Brushes.Transparent };
        words.Tapped += (_, _) => HeadTapped?.Invoke();
        Grid.SetColumn(close, 1);
        var head = new Grid { ColumnDefinitions = new("*,Auto"), Margin = new(14, 10, 8, 8), Children = { words, close } };

        _chipRow = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _chips };
        AutomationProperties.SetName(_search, L("In diesen Versen suchen")); AutomationProperties.SetName(_order, L("Reihenfolge"));
        Grid.SetColumn(_all, 1);
        _tools.Children.Add(_chipRow);
        _tools.Children.Add(_search);
        _tools.Children.Add(new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8, Children = { _order, _all } });
        _typing.Tick += async (_, _) => { _typing.Stop(); await FilterAsync(); };
        _search.TextChanged += (_, _) => { if (_filling) return; _typing.Stop(); _typing.Start(); };
        _order.SelectionChanged += async (_, _) => { if (!_filling) await FilterAsync(); };
        _all.Click += (_, _) => { if (_shown.Count > 0) Host?.All(_all, TitleNow, _book, _shown, TextsForAsync); };
        _more.Click += async (_, _) => await DrawMoreAsync();

        _scrolled.Children.Add(_cards); _scrolled.Children.Add(_more);
        _scroll.Content = _scrolled;
        _top.Children.Add(head); _top.Children.Add(_tools);
        DockPanel.SetDock(_top, Dock.Top);
        Content = new DockPanel { Children = { _top, _scroll } };
    }

    /// <summary>In a low place the search and the books scroll away with the verses, or no verse would be seen.</summary>
    public void Fit(bool low)
    {
        var target = low ? _scrolled : _top;
        if (_tools.Parent == target) return;
        (_tools.Parent as Panel)?.Children.Remove(_tools);
        if (low) _scrolled.Children.Insert(0, _tools); else _top.Children.Add(_tools);
    }

    string _name = "";
    string TitleNow => _partner is { } p ? $"{_name} ↔ {_bookName(p)}" : _name;

    /// <summary>While the verses are being looked for.</summary>
    public void Wait(string name)
    {
        _version++;
        _name = name; _partner = null; _title.Text = name; _count.Text = L("Wird geladen …");
        _pairs = []; _shown = []; _cards.Children.Clear(); _more.IsVisible = _tools.IsVisible = false;
    }

    /// <summary>Shows pairs. <paramref name="partner"/>: only those that lead to this book, <paramref name="book"/>: the book it is all about, if it is one.</summary>
    public async Task ShowAsync(string name, IReadOnlyList<StudyPair> pairs, Func<string, string> bookName, string? partner = null, string? book = null)
    {
        _name = name; _pairs = [.. pairs]; _bookName = bookName; _book = book;
        var partners = LinkStudy.Partners(_pairs);
        _partner = partners.Any(p => p.Book == partner) ? partner : null;
        _filling = true; _search.Text = ""; _filling = false;
        _tools.IsVisible = _pairs.Count > 0;
        _order.IsVisible = _pairs.Any(p => p.B is not null);
        _chips.Children.Clear();
        _chipRow.IsVisible = partners.Count > 1;
        if (partners.Count > 1)
        {
            Chip(null, L("Alle Bücher"));
            foreach (var (id, n) in partners) Chip(id, $"{bookName(id)} ({n})");
        }
        ShowChosenChip();
        await FilterAsync();
    }

    /// <summary>The chosen book is in sight in the row, once the row has its place.</summary>
    void ShowChosenChip() => Dispatcher.UIThread.Post(() =>
    {
        if (_partner is null) _chipRow.Offset = default;
        else _chips.Children.OfType<ToggleButton>().FirstOrDefault(c => c.IsChecked == true)?.BringIntoView();
    }, DispatcherPriority.Loaded);

    /// <summary>The translation was changed: the words are read again.</summary>
    public async Task TextsChangedAsync() { _textsRun++; _texts.Clear(); if (IsVisible && _pairs.Count > 0) await FilterAsync(); }

    void Chip(string? id, string text)
    {
        var chip = new ToggleButton { Content = text, FontSize = 12, Padding = new(10, 4), Tag = id, IsChecked = id == _partner, MinHeight = 0 };
        chip.Click += async (_, _) => { await NarrowAsync(id == _partner ? null : id); PartnerChosen?.Invoke(_partner); };
        _chips.Children.Add(chip);
    }

    /// <summary>Only the pairs that lead to one book.</summary>
    public async Task NarrowAsync(string? partner)
    {
        _partner = partner;
        foreach (var c in _chips.Children.OfType<ToggleButton>())
        {
            c.IsChecked = (string?)c.Tag == partner;
        }
        ShowChosenChip();
        await FilterAsync();
    }

    /// <summary>Looks for a word or a passage in the pairs.</summary>
    public async Task SearchAsync(string text) { _filling = true; _search.Text = text; _filling = false; await FilterAsync(); }

    async Task FilterAsync()
    {
        var version = ++_version;
        _title.Text = TitleNow;
        IEnumerable<StudyPair> list = _partner is null ? _pairs : _pairs.Where(p => p.B?.First.Book == _partner);
        if (_order.SelectedIndex == 1) list = LinkStudy.InBibleOrder(list);
        var typed = _search.Text?.Trim() ?? "";
        if (typed.Length > 0)
        {
            var passages = PassageParser.Parse(typed, out _);
            var words = typed.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Func<VerseRef, string>? bible = null;
            if (passages is not { Count: > 0 } && Host is not null)
            {
                _count.Text = L("Wird geladen …");
                try { bible = await Host.WholeBible(status => { if (version == _version) _count.Text = status; }); }
                catch (Exception ex) { if (version == _version) _count.Text = L("Fehler: ") + NetError.Describe(ex); return; }
                if (version != _version) return;
            }
            string Words(VerseSpan s) => _bookName(s.First.Book) + "\n" + (bible is null ? "" : string.Join(" ", Enumerable.Range(s.First.Verse, Math.Max(1, s.Last - s.First.Verse + 1)).Select(v => bible(s.First with { Verse = v }))));
            var all = list.ToList();
            list = await Task.Run(() => all.Where(p => LinkStudy.Matches(p, passages, words, Words)).ToList());
            if (version != _version) return;
        }
        _shown = [.. list];
        _drawn = 0; _cards.Children.Clear(); _scroll.Offset = default;
        var pairs = _pairs.Any(p => p.B is not null);
        _count.Text = _pairs.Count == 0 ? L("Hier gibt es keine Verse zu zeigen.")
            : _shown.Count == _pairs.Count ? (pairs ? L("{0} Verspaare", _shown.Count.ToString("N0", Loc.Culture)) : L("{0} Verse", _shown.Count.ToString("N0", Loc.Culture)))
            : L("{0} von {1}", _shown.Count.ToString("N0", Loc.Culture), _pairs.Count.ToString("N0", Loc.Culture));
        if (_pairs.Count > 0 && _shown.Count == 0) _cards.Children.Add(Muted(L("Nichts gefunden.")));
        await DrawMoreAsync();
    }

    TextBlock Muted(string text)
    {
        var t = new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap };
        t.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        return t;
    }

    async Task DrawMoreAsync()
    {
        var version = _version;
        var next = _shown.Skip(_drawn).Take(Page).ToList();
        _drawn += next.Count;
        var left = _shown.Count - _drawn;
        _more.IsVisible = left > 0;
        _more.Content = L("Mehr zeigen ({0})", left.ToString("N0", Loc.Culture));
        _more.Margin = new(0, 0, 0, 16);
        var waiting = new List<(VerseSpan Span, TextBlock Text)>();
        foreach (var pair in next) _cards.Children.Add(Card(pair, waiting));
        // chapter by chapter, a few at a time: what is there already shows at once
        using var gate = new SemaphoreSlim(6);
        await Task.WhenAll(waiting.GroupBy(w => (w.Span.First.Book, w.Span.First.Chapter)).Select(async chapter =>
        {
            await gate.WaitAsync();
            try
            {
                if (version != _version) return;
                await LoadAsync(chapter.Key.Book, chapter.Key.Chapter);
                foreach (var (span, text) in chapter) text.Text = TextOf(span) is { Length: > 0 } words ? words : L("Dieser Vers fehlt in der gezeigten Übersetzung.");
            }
            finally { gate.Release(); }
        }));
    }

    async Task LoadAsync(string book, int chapter)
    {
        if (Host is null || _texts.ContainsKey((book, chapter))) return;
        var run = _textsRun;
        var texts = await Host.Texts(book, chapter);
        if (run == _textsRun) _texts[(book, chapter)] = texts;   // else the translation was changed meanwhile: these are the words of the old one
    }

    async Task<Func<VerseSpan, string>> TextsForAsync(IReadOnlyList<StudyPair> pairs)
    {
        foreach (var (book, chapter) in pairs.SelectMany(p => p.B is { } b ? new[] { p.A, b } : [p.A]).Select(s => (s.First.Book, s.First.Chapter)).Distinct()) await LoadAsync(book, chapter);
        return TextOf;
    }

    /// <summary>The words of a passage; several verses carry their small numbers.</summary>
    string TextOf(VerseSpan s)
    {
        if (!_texts.TryGetValue((s.First.Book, s.First.Chapter), out var texts)) return "";
        var verses = Enumerable.Range(s.First.Verse, Math.Max(1, s.Last - s.First.Verse + 1)).Select(v => (v, Text: texts(v).Trim())).Where(v => v.Text.Length > 0).ToList();
        return MainWindow.CanvasQuote(verses);
    }

    Border Card(StudyPair pair, List<(VerseSpan, TextBlock)> waiting)
    {
        var box = new StackPanel { Spacing = 4 };
        void Side(VerseSpan s)
        {
            var link = new Button { Content = Host?.Label(s) ?? s.First.ToString(), Classes = { "ghost" }, Padding = new(6, 3), Margin = new(-6, 0, 0, 0), FontSize = 13.5, FontWeight = FontWeight.SemiBold };
            link.Bind(ForegroundProperty, this.GetResourceObservable("BsAccent"));
            ToolTip.SetTip(link, L("Im Text öffnen"));
            link.Click += (_, _) => Host?.Open(s);
            var words = new TextBlock { Text = "…", TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 20, MaxLines = 8, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(0, 0, 0, 4) };
            box.Children.Add(link); box.Children.Add(words);
            waiting.Add((s, words));
        }
        Side(pair.A);
        if (pair.B is { } b) Side(b);

        var row = new ButtonRow { ItemSpacing = 4, LineSpacing = 4, Margin = new(-6, 2, 0, 0) };
        Button Do(string icon, string text, Action<Button> run)
        {
            var button = new Button { Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { new Icon { Data = Geometry.Parse(icon), IconSize = 14 }, new TextBlock { Text = text, FontSize = 12 } } }, Classes = { "ghost" }, Padding = new(7, 5) };
            button.Click += (_, _) => run(button);
            row.Children.Add(button);
            return button;
        }
        void Remembered(Button button, bool on)
        {
            ((TextBlock)((StackPanel)button.Content!).Children[1]).Text = on ? L("Gemerkt") : L("Merken");
            if (on) button.Bind(ForegroundProperty, this.GetResourceObservable("BsAccent")); else button.ClearValue(ForegroundProperty);
        }
        var keep = Do(MainWindow.IcoBookmark, L("Merken"), me => { if (Host is not null) Remembered(me, Host.Remember(pair, TextOf)); });
        if (Host?.IsRemembered(pair) == true) Remembered(keep, true);
        Do(MainWindow.IcoMark, L("Markieren"), _ => Host?.Mark(pair, TextOf));
        Do(CanvasView.IcoCanvas, L("Canvas"), me => Host?.Canvas(me, [pair], TextOf));
        Do("M5 12h.01 M12 12h.01 M19 12h.01", L("Mehr"), me => Host?.More(me, pair, TextOf));
        box.Children.Add(row);
        return new Border { Classes = { "card" }, Padding = new(12, 8, 12, 6), Child = box };
    }
}
