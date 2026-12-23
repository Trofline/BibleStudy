using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// "Meine Übersetzung": a chapter as a page that fills up. Every verse is a row; the open one shows its words in Hebrew or Greek with their meaning, another
/// Bible to compare, and a field for the own words. What is typed is saved by itself. Where the data comes from is set by the window (<see cref="Source"/>).
/// </summary>
public sealed class TranslateView : UserControl
{
    /// <summary>A word of the original with its meaning in the program's language and how a known Bible translates it here ("" = not known).</summary>
    public sealed record Word(InterlinearWord W, string Text, string Meaning, string Rendering);

    /// <summary>The words of a verse; <paramref name="RenderedBy"/> = the Bible the renderings come from, <paramref name="Place"/> = where the original counts the verse, when that differs.</summary>
    public sealed record Words(IReadOnlyList<Word> List, string RenderedBy, string? Place, string? Problem);

    /// <summary>What the page needs from the program.</summary>
    public sealed class Source
    {
        public required OwnTranslationStore Store;
        /// <summary>The chapter in the Bible to compare with (its verse numbers are the rows) and the name of that Bible ("" = not to be shown).</summary>
        public required Func<string, int, Task<(Chapter? Chapter, string Name, string? Problem)>> Compare;
        public required Func<VerseRef, int, Task<Words>> WordsOf;
        /// <summary>Asks for missing meanings in the program's language, then calls back.</summary>
        public required Func<IEnumerable<string>, Action, Task> Warm;
        public required Func<string, Task<string>> Definition;
        public required Func<VerseRef, string> Label;
        public required Func<string, int, string> Title;
        /// <summary>The chapter before (-1) or after (1), null at the ends of the Bible.</summary>
        public required Func<string, int, int, (string Book, int Chapter)?> Neighbour;
        public required Action<VerseRef> Opened;
        public required Action<string> Study;
    }

    public event Action? CloseRequested, ReadRequested;
    public event Action<Control>? PlaceMenu, SettingsMenu;
    /// <summary>The page is left: what was written is saved.</summary>
    public event Action? Left;

    public Source? From { get; set; }
    public string Book { get; private set; } = "";
    public int Chapter { get; private set; }
    public int? OpenVerse { get; private set; }

    static bool Phone => AppPlatform.IsMobile;
    static FontFamily Serif => (FontFamily)Application.Current!.FindResource("UiSerif")!;

    readonly StackPanel _rows = new() { Spacing = 4 };
    readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    readonly TextBlock _place = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _progress = new() { FontSize = 12.5 };
    readonly Border _fill = new() { Height = 4, CornerRadius = new(2), HorizontalAlignment = HorizontalAlignment.Left };
    readonly Border _track = new() { Height = 4, CornerRadius = new(2) };
    readonly Button _previous, _next, _read;
    readonly DispatcherTimer _later = new() { Interval = TimeSpan.FromMilliseconds(700) };

    sealed class Row(int number, Border box) { public int Number => number; public Border Box => box; public string Compare = ""; }
    readonly List<Row> _list = [];
    string _compareName = "";
    int _turn;   // counts the loads: only the newest fills the page

    // the open verse
    TextBox? _text, _note;
    CheckBox? _done;
    OwnVerse? _saved;   // as it was read from the file: only what differs from it is written back
    IReadOnlyList<string>? _strongs;
    TextBlock? _state;

    public TranslateView()
    {
        this.Bind(ForegroundProperty, this.GetResourceObservable("BsText"));
        var back = new Button { Content = L("← Zum Text"), VerticalAlignment = VerticalAlignment.Center, IsVisible = !Phone };   // (a phone has its own arrow)
        back.Click += (_, _) => CloseRequested?.Invoke();
        _previous = Arrow("M15 18l-6-6 6-6", L("Vorheriges Kapitel"), -1);
        _next = Arrow("M9 18l6-6-6-6", L("Nächstes Kapitel"), 1);
        var place = new Button
        {
            Classes = { "picker" }, VerticalAlignment = VerticalAlignment.Center, MaxWidth = Phone ? 190 : 320,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _place, new Icon { Data = Geometry.Parse("M6 9l6 6 6-6"), IconSize = 12, VerticalAlignment = VerticalAlignment.Center } } },
        };
        AutomationProperties.SetName(place, L("Kapitel wählen"));
        place.Click += (_, _) => PlaceMenu?.Invoke(place);
        _read = new Button { Content = L("Lesen"), VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(_read, L("Dieses Kapitel in deiner Übersetzung lesen"));
        _read.Click += (_, _) => ReadRequested?.Invoke();
        var more = new Button { Classes = { "ghost" }, Width = Phone ? 44 : 36, Height = Phone ? 44 : 36, Padding = default, VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Content = new Icon { Data = Geometry.Parse("M4 6h9 M17 6h3 M4 12h3 M11 12h9 M4 18h9 M17 18h3 M15 4v4 M9 10v4 M15 16v4"), IconSize = 16 } };
        ToolTip.SetTip(more, L("Name, Sprache und Vergleichsbibel")); AutomationProperties.SetName(more, L("Name, Sprache und Vergleichsbibel"));
        more.Click += (_, _) => SettingsMenu?.Invoke(more);
        var bar = new WrapPanel { ItemSpacing = 6, LineSpacing = 6, Children = { back, _previous, place, _next, _read, more } };

        Bind(_progress, TextBlock.ForegroundProperty, "BsMuted"); Bind(_fill, Border.BackgroundProperty, "BsAccent"); Bind(_track, Border.BackgroundProperty, "BsSurface2");
        _track.Child = _fill;
        _track.SizeChanged += (_, _) => ShowProgress();
        var head = new StackPanel { Spacing = 8, MaxWidth = 900, Margin = Phone ? new(12, 8, 12, 8) : new(24, 12, 24, 10), Children = { bar, _progress, _track } };

        _scroll.Content = new Border { MaxWidth = 900, Margin = Phone ? new(8, 4, 8, 40) : new(24, 6, 24, 60), Child = _rows };
        var dock = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head); dock.Children.Add(_scroll);
        Content = dock;
        _later.Tick += (_, _) => Flush();
    }

    Button Arrow(string icon, string name, int step)
    {
        var b = new Button { Classes = { "ghost" }, Width = Phone ? 44 : 36, Height = Phone ? 44 : 36, Padding = default, VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Content = new Icon { Data = Geometry.Parse(icon), IconSize = 16 } };
        ToolTip.SetTip(b, name); AutomationProperties.SetName(b, name);
        b.Click += async (_, _) => { if (From?.Neighbour(Book, Chapter, step) is { } to) await OpenAsync(to.Book, to.Chapter); };
        return b;
    }

    void Bind(Control c, AvaloniaProperty p, string resource) => c.Bind(p, this.GetResourceObservable(resource));
    TextBlock Quiet(string text, double size = 12.5) { var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap }; Bind(t, TextBlock.ForegroundProperty, "BsMuted"); return t; }

    // ---- the chapter ----------------------------------------------------------------------------------------------------------

    /// <summary>Opens a chapter; without a verse the first one that is not translated yet.</summary>
    public async Task OpenAsync(string book, int chapter, int? verse = null)
    {
        if (From is not { } from) return;
        Flush();
        var turn = ++_turn;
        (Book, Chapter, OpenVerse) = (book, chapter, null);
        Forget();
        _place.Text = from.Title(book, chapter);
        _previous.IsEnabled = from.Neighbour(book, chapter, -1) is not null; _next.IsEnabled = from.Neighbour(book, chapter, 1) is not null;
        _list.Clear(); _rows.Children.Clear(); _scroll.Offset = default;
        _rows.Children.Add(Quiet(L("Lade Kapitel …"), 14));
        ShowProgress();
        var (compare, name, problem) = await from.Compare(book, chapter);
        if (turn != _turn) return;
        _compareName = name;
        var mine = from.Store.GetVerses(book, chapter);
        var numbers = (compare?.Verses.Select(v => v.Number) ?? []).Concat(mine.Keys).Where(n => n > 0).Distinct().Order().ToList();
        _rows.Children.Clear();
        if (problem is not null) _rows.Children.Add(Quiet(problem, 14));
        foreach (var n in numbers)
        {
            var box = new Border { CornerRadius = new(14), BorderThickness = new(1), BorderBrush = Brushes.Transparent, Background = Brushes.Transparent };
            var row = new Row(n, box) { Compare = compare?.Verses.FirstOrDefault(v => v.Number == n)?.Text ?? "" };
            _list.Add(row);
            box.OnPress((_, e) =>
            {
                if (OpenVerse == n || (e.Pointer.Type != PointerType.Touch && !e.GetCurrentPoint(box).Properties.IsLeftButtonPressed)) return;
                e.Handled = true;
                Open(n, focus: true);
            });
            Closed(row, mine.GetValueOrDefault(n));
            _rows.Children.Add(box);
        }
        ShowProgress();
        var first = verse ?? numbers.Cast<int?>().FirstOrDefault(n => !(mine.GetValueOrDefault(n!.Value)?.Text.Length > 0)) ?? numbers.Cast<int?>().FirstOrDefault();
        if (first is int f && numbers.Contains(f)) Open(f, focus: !Phone);   // on a phone the keyboard comes when the field is tapped
    }

    /// <summary>A verse that is not being worked on: its number and the own text, or a pale line with the beginning of the other Bible while it is still open.</summary>
    void Closed(Row row, OwnVerse? v)
    {
        var has = v is { Text.Length: > 0 };
        var number = new TextBlock { Text = row.Number.ToString(), FontSize = 13, FontWeight = FontWeight.SemiBold, Width = 32, Margin = new(0, 4, 0, 0) };
        Bind(number, TextBlock.ForegroundProperty, has ? "BsVerseNumber" : "BsMuted");
        var text = new TextBlock { Text = has ? v!.Text : _compareName.Length > 0 && row.Compare.Length > 0 ? row.Compare : L("Noch nicht übersetzt"), TextWrapping = has ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = has ? TextTrimming.None : TextTrimming.CharacterEllipsis, FontFamily = has ? Serif : FontFamily.Default, FontSize = has ? 19 : 14, LineHeight = has ? 27 : 22, VerticalAlignment = VerticalAlignment.Center };
        if (!has) Bind(text, TextBlock.ForegroundProperty, "BsMuted");
        Grid.SetColumn(text, 1);
        var grid = new Grid { ColumnDefinitions = new("Auto,*,Auto"), Children = { number, text } };
        if (has)
        {
            var sign = new Icon { Data = Geometry.Parse(v!.Done ? "M20 6L9 17l-5-5" : "M12 20h9 M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z"), IconSize = 13, Margin = new(10, 6, 0, 0), VerticalAlignment = VerticalAlignment.Top };
            Bind(sign, Avalonia.Controls.Documents.TextElement.ForegroundProperty, v.Done ? "BsSuccess" : "BsMuted");
            ToolTip.SetTip(sign, v.Done ? L("Fertig") : L("Entwurf"));
            Grid.SetColumn(sign, 2); grid.Children.Add(sign);
        }
        row.Box.Padding = new(14, 7); row.Box.Cursor = new Cursor(StandardCursorType.Hand);
        row.Box.Background = Brushes.Transparent; row.Box.BorderBrush = Brushes.Transparent; row.Box.BoxShadow = default;
        row.Box.Child = grid;
        AutomationProperties.SetName(row.Box, L("Vers {0}", row.Number) + ": " + (has ? v!.Text : L("Noch nicht übersetzt")));
    }

    void ShowProgress()
    {
        var total = _list.Count;
        var done = From is { } f && total > 0 ? f.Store.GetVerses(Book, Chapter).Values.Count(v => v.Text.Length > 0) : 0;
        _progress.Text = total == 0 ? "" : done == total ? L("Alle {0} Verse übersetzt", total) : L("{0} von {1} Versen übersetzt", done, total);
        _fill.Width = total == 0 ? 0 : _track.Bounds.Width * Math.Min(1, done / (double)total);
        _read.IsEnabled = done > 0;
    }

    // ---- the open verse ---------------------------------------------------------------------------------------------------------

    void Forget() { _later.Stop(); (_text, _note, _done, _saved, _strongs, _state) = (null, null, null, null, null, null); }

    void Open(int number, bool focus)
    {
        if (From is not { } from || _list.FirstOrDefault(r => r.Number == number) is not { } row) return;
        Flush();
        if (OpenVerse is int was && _list.FirstOrDefault(r => r.Number == was) is { } old) Closed(old, from.Store.GetVerses(Book, Chapter).GetValueOrDefault(was));
        Forget();
        OpenVerse = number;
        var r = new VerseRef(Book, Chapter, number);
        from.Opened(r);
        var saved = _saved = from.Store.GetVerses(Book, Chapter).GetValueOrDefault(number) ?? new OwnVerse(r, "", "", false);

        var title = new TextBlock { Text = from.Label(r), FontSize = 17, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _state = Quiet(""); _state.VerticalAlignment = VerticalAlignment.Center; _state.HorizontalAlignment = HorizontalAlignment.Right;
        var words = new StackPanel { Spacing = 10, Children = { Quiet(L("Lade Grundtext …")) } };

        _text = new TextBox
        {
            Text = saved.Text, PlaceholderText = L("Deine Übersetzung von Vers {0} …", number), TextWrapping = TextWrapping.Wrap, FontFamily = Serif, FontSize = 20, MinHeight = 84, Padding = new(14, 12),
            MaxLength = OwnTranslationStore.MaxText, VerticalContentAlignment = VerticalAlignment.Top,
        };
        AutomationProperties.SetName(_text, L("Deine Übersetzung"));
        _note = new TextBox { Text = saved.Note, PlaceholderText = L("Anmerkung, zum Beispiel warum du so übersetzt (steht als Fußnote im Text)"), TextWrapping = TextWrapping.Wrap, FontSize = 14, MaxLength = OwnTranslationStore.MaxNote };
        AutomationProperties.SetName(_note, L("Anmerkung"));
        _done = new CheckBox { Classes = { "switch" }, Content = L("Fertig"), IsChecked = saved.Done, VerticalAlignment = VerticalAlignment.Center };
        foreach (var box in new[] { _text, _note }) { box.TextChanged += (_, _) => { if (box == _text || box == _note) { _later.Stop(); _later.Start(); if (_state is not null) _state.Text = ""; } }; }
        _done.IsCheckedChanged += (_, _) => Flush();
        _text.AddHandler(KeyDownEvent, Keys, RoutingStrategies.Tunnel); _note.AddHandler(KeyDownEvent, Keys, RoutingStrategies.Tunnel);

        var onward = new Button { Classes = { "primary" }, Content = L("Fertig, weiter") };
        ToolTip.SetTip(onward, L("Speichert den Vers als fertig und öffnet den nächsten (Enter)"));
        onward.Click += (_, _) => Onward();
        var study = new StackPanel { Spacing = 14, Children = { new Grid { ColumnDefinitions = new("*,Auto"), Children = { title, At(_state, 1) } }, words } };
        if (_compareName.Length > 0 && row.Compare.Length > 0)
        {
            var other = new SelectableTextBlock { Text = row.Compare, TextWrapping = TextWrapping.Wrap, FontFamily = Serif, FontSize = 16, LineHeight = 23 };
            study.Children.Add(new StackPanel { Spacing = 3, Children = { Quiet(_compareName), other } });
        }
        study.Children.Add(_text); study.Children.Add(_note);
        study.Children.Add(new WrapPanel { ItemSpacing = 16, LineSpacing = 8, Children = { onward, _done } });

        row.Box.Padding = Phone ? new(14, 14) : new(20, 18); row.Box.Cursor = Cursor.Default;
        Bind(row.Box, Border.BackgroundProperty, "BsCard"); Bind(row.Box, Border.BorderBrushProperty, "BsSeparator"); Bind(row.Box, Border.BoxShadowProperty, "BsCardShadow");
        row.Box.Child = study;
        _ = FillWordsAsync(r, words);
        Dispatcher.UIThread.Post(() =>
        {
            if (OpenVerse != number) return;
            ScrollTo(row);
            if (focus) _text?.Focus();
        }, DispatcherPriority.Background);
    }

    static T At<T>(T c, int column) where T : Control { Grid.SetColumn(c, column); return c; }

    void ScrollTo(Row row)
    {
        if (row.Box.TranslatePoint(default, _rows) is not { } p) return;
        var target = Math.Clamp(p.Y - 40, 0, Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height));
        var from = _scroll.Offset.Y;
        if (Math.Abs(target - from) < 2) return;
        var turn = _turn; var verse = OpenVerse;
        Motion.Run(row.Box, 260, t => { if (turn == _turn && verse == OpenVerse) _scroll.Offset = new Vector(0, from + (target - from) * t); });
    }

    void Keys(object? sender, KeyEventArgs e)
    {
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Control) ? e.Key switch { Key.Up => -1, Key.Down => 1, _ => 0 } : 0;
        if (e.Key == Key.Enter) { e.Handled = true; if (sender == _text) Onward(); else Flush(); }
        else if (step != 0) { e.Handled = true; Step(step); }
    }

    void Step(int by)
    {
        var at = _list.FindIndex(r => r.Number == OpenVerse) + by;
        if (at >= 0 && at < _list.Count) Open(_list[at].Number, focus: true);
    }

    /// <summary>The verse is finished: on to the next one (an empty verse is only passed over). After the last one the chapter is closed up to be read.</summary>
    void Onward()
    {
        if (_text is null || _done is null) return;
        if (!string.IsNullOrWhiteSpace(_text.Text)) _done.IsChecked = true;
        Flush();
        if (_list.Count > 0 && _list[^1].Number != OpenVerse) { Step(1); return; }
        if (OpenVerse is int was && _list.FirstOrDefault(r => r.Number == was) is { } row && From is { } from) Closed(row, from.Store.GetVerses(Book, Chapter).GetValueOrDefault(was));
        OpenVerse = null; Forget();
    }

    /// <summary>Saves the open verse when it was changed here.</summary>
    public void Flush()
    {
        _later.Stop();
        if (From is not { } from || _saved is not { } saved || _text is null || _note is null || _done is null) return;
        var now = new OwnVerse(saved.Ref, OwnTranslationStore.Clean(_text.Text, OwnTranslationStore.MaxText), OwnTranslationStore.Clean(_note.Text, OwnTranslationStore.MaxNote), _done.IsChecked == true);
        now = now with { Done = now.Done && now.Text.Length > 0 };
        if (now == saved) return;
        try { from.Store.Save(now.Ref, now.Text, now.Note, now.Done, _strongs); }
        catch (Microsoft.Data.Sqlite.SqliteException ex) { ErrorLog.Write(ex); if (_state is not null) _state.Text = L("Nicht gespeichert: {0}", ex.Message); _later.Start(); return; }   // the text stays in the field and is tried again
        _saved = now;
        if (_state is not null) _state.Text = L("Gespeichert");
        ShowProgress();
    }

    /// <summary>Verses came from another device: the rows are read again; what is being typed here stays.</summary>
    public void Refresh()
    {
        if (From is not { } from || _list.Count == 0) return;
        Flush();
        var mine = from.Store.GetVerses(Book, Chapter);
        foreach (var row in _list.Where(r => r.Number != OpenVerse)) Closed(row, mine.GetValueOrDefault(row.Number));
        if (_saved is { } saved && _text is not null && _note is not null && _done is not null)
        {
            var now = mine.GetValueOrDefault(saved.Ref.Verse) ?? new OwnVerse(saved.Ref, "", "", false);
            if (now != saved) { _saved = now; _text.Text = now.Text; _note.Text = now.Note; _done.IsChecked = now.Done; _later.Stop(); }
        }
        ShowProgress();
    }

    /// <summary>The page is no longer seen.</summary>
    public void Leave() { Flush(); Left?.Invoke(); }

    // ---- the words of the original ------------------------------------------------------------------------------------------------

    async Task FillWordsAsync(VerseRef r, StackPanel into)
    {
        if (From is not { } from) return;
        bool Here() => OpenVerse == r.Verse && Book == r.Book && Chapter == r.Chapter && into.Parent is not null;
        var words = await from.WordsOf(r, _list.Count);
        if (!Here()) return;
        into.Children.Clear();
        if (words.Problem is { } problem) { into.Children.Add(Quiet(problem)); return; }
        _strongs = [.. words.List.Select(w => WordAnalyzer.Normalize(w.W.Strongs) ?? "").Where(s => s.Length > 0)];
        var hebrew = words.List.Count > 0 && words.List[0].W.IsHebrew;
        var tiles = new WrapPanel { FlowDirection = hebrew ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, ItemSpacing = 6, LineSpacing = 6 };
        var detail = new Border { CornerRadius = new(12), Padding = new(14, 12), IsVisible = false };
        Bind(detail, Border.BackgroundProperty, "BsCardInner");
        Border? chosen = null;
        foreach (var w in words.List)
        {
            var tile = Tile(w);
            tile.OnPress((_, e) =>
            {
                if (e.Pointer.Type != PointerType.Touch && !e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                if (chosen is not null) chosen.BorderBrush = Brushes.Transparent;
                if (chosen == tile) { chosen = null; detail.IsVisible = false; return; }
                chosen = tile;
                Bind(tile, Border.BorderBrushProperty, "BsAccent");
                detail.Child = Detail(r, w); detail.IsVisible = true;
            });
            tiles.Children.Add(tile);
        }
        into.Children.Add(tiles);
        var hint = L("Wort antippen: Bedeutung und Grammatik.");
        if (words.RenderedBy.Length > 0 && words.List.Any(w => w.Rendering.Length > 0)) hint = L("Farbig: das Wort in {0}.", words.RenderedBy) + " " + hint;
        if (words.Place is { } place) hint += " " + L("Im Grundtext zählt dieser Vers als {0}.", place);
        into.Children.Add(Quiet(hint));
        into.Children.Add(detail);
        // meanings that are not in the program's language yet: asked for, then the tiles are drawn once more
        await from.Warm(words.List.Select(w => w.W.Gloss), () => { if (Here() && !detail.IsVisible) _ = FillWordsAsync(r, into); });
    }

    Border Tile(Word w)
    {
        TextBlock Line(string text, double size, string? color) { var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, MaxWidth = 130, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; if (color is not null) Bind(t, TextBlock.ForegroundProperty, color); return t; }
        var original = Line(w.Text, 23, null);
        original.FontFamily = Serif; original.FlowDirection = w.W.IsHebrew ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var stack = new StackPanel { Spacing = 1, Children = { original, Line(w.W.Translit, 11, "BsMuted"), Line(w.Meaning.Length > 0 ? w.Meaning : "–", 13, null) } };
        if (w.Rendering.Length > 0) stack.Children.Add(Line(w.Rendering, 13, "BsAccent"));
        var tile = new Border { Child = stack, Padding = new(10, 6), CornerRadius = new(10), BorderThickness = new(1.5), BorderBrush = Brushes.Transparent, FlowDirection = FlowDirection.LeftToRight, Cursor = new Cursor(StandardCursorType.Hand) };
        Bind(tile, Border.BackgroundProperty, "BsSurface2");
        AutomationProperties.SetName(tile, $"{w.W.Translit}: {w.Meaning}");
        return tile;
    }

    /// <summary>One word: grammar, dictionary, how it was translated before, and its words to put into the own text.</summary>
    StackPanel Detail(VerseRef r, Word w)
    {
        var panel = new StackPanel { Spacing = 8 };
        var strong = WordAnalyzer.Normalize(w.W.Strongs) ?? "";
        var head = new TextBlock { Text = string.Join("  ·  ", new[] { w.Text, w.W.Translit, strong }.Where(x => x.Length > 0)), FontFamily = Serif, FontSize = 18, TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(head);
        var grammar = w.W.ParsingFull.Length > 0 ? w.W.ParsingFull : w.W.Parsing;
        if (grammar.Length > 0) panel.Children.Add(Quiet(grammar));
        var definition = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 20, IsVisible = false };
        panel.Children.Add(definition);

        var offers = new[] { w.Rendering, Bare(w.Meaning) }.Where(x => x.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        var buttons = new ButtonRow();
        foreach (var offer in offers)
        {
            var put = new Button { Classes = { "tinted" }, Content = "+ " + offer };
            ToolTip.SetTip(put, L("In deine Übersetzung einfügen"));
            put.Click += (_, _) => Insert(offer);
            buttons.Children.Add(put);
        }
        if (strong.Length > 0)
        {
            var study = new Button { Classes = { "ghost" }, Content = L("Wörterbuch öffnen") };
            study.Click += (_, _) => { Flush(); From?.Study(strong); };
            buttons.Children.Add(study);
        }
        if (buttons.Children.Count > 0) panel.Children.Add(buttons);

        if (strong.Length > 0 && From is { } from)
        {
            var before = from.Store.WithWord(strong, r);
            if (before.Count > 0)
            {
                panel.Children.Add(Quiet(L("Dieses Wort in Versen, die du schon übersetzt hast:")));
                foreach (var v in before) panel.Children.Add(new SelectableTextBlock { Text = $"{from.Label(v.Ref)}  {v.Text}", TextWrapping = TextWrapping.Wrap, FontFamily = Serif, FontSize = 15 });
            }
            _ = Define();
            async Task Define()
            {
                var text = await from.Definition(strong);
                if (text.Length > 0) { definition.Text = text; definition.IsVisible = true; }
            }
        }
        return panel;
    }

    /// <summary>A gloss as words to write: without the brackets and dots of the interlinear ("[is] the" → "is the", ". . ." → "").</summary>
    internal static string Bare(string gloss) =>
        System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(gloss, @"[\[\]{}<>«»–—-]+(?=\s|$)|[\[\]{}<>«»]|\.(\s*\.)+", " "), @"\s+", " ").Trim(' ', ',', ';', '.', ':');

    void Insert(string words)
    {
        if (_text is null) return;
        var text = _text.Text ?? "";
        var from = Math.Clamp(Math.Min(_text.SelectionStart, _text.SelectionEnd), 0, text.Length); var to = Math.Clamp(Math.Max(_text.SelectionStart, _text.SelectionEnd), 0, text.Length);
        // a field never touched has its caret at the start: the word goes to the end
        if (!_text.IsFocused && from == 0 && to == 0) from = to = text.Length;
        var put = (from > 0 && !char.IsWhiteSpace(text[from - 1]) ? " " : "") + words + (to < text.Length && char.IsLetterOrDigit(text[to]) ? " " : "");
        _text.Text = text[..from] + put + text[to..];
        _text.SelectionStart = _text.SelectionEnd = _text.CaretIndex = from + put.Length;
        if (!Phone) _text.Focus();
    }
}
