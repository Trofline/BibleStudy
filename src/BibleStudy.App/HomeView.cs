using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using BibleStudy.Core;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>Start page: all books grouped by testament with reading progress; drill down to a chapter grid.</summary>
public sealed class HomeView : UserControl
{
    internal static readonly Dictionary<BookCategory, Color> Colors = new()
    {
        [BookCategory.Law] = Color.Parse("#eb568f"), [BookCategory.History] = Color.Parse("#cd4805"),
        [BookCategory.Poetry] = Color.Parse("#b48f05"), [BookCategory.MajorProphets] = Color.Parse("#cd489d"),
        [BookCategory.MinorProphets] = Color.Parse("#88a00d"), [BookCategory.Gospels] = Color.Parse("#17a7b4"),
        [BookCategory.Acts] = Color.Parse("#119245"), [BookCategory.Paul] = Color.Parse("#0593e6"),
        [BookCategory.General] = Color.Parse("#03ac8f"), [BookCategory.Revelation] = Color.Parse("#a06aec"),
        [BookCategory.Other] = Color.Parse("#8A8F98"),
    };

    internal static Color ColorOf(string bookId) => Colors[BookCategories.Of(bookId)];

    const string CheckPath = "M20 6L9 17l-5-5";

    /// <summary>Raised when a chapter is picked (book id, chapter).</summary>
    public event Action<string, int>? ChapterChosen;
    /// <summary>Raised to mark chapters of a book as read/unread (book id, chapters, read).</summary>
    public event Action<string, IReadOnlyList<int>, bool>? ReadChanged;

    public string? OpenBook => _openBook;

    /// <summary>Where the user last read; shown as a "continue" button.</summary>
    public (string Book, int Chapter, string Label)? Resume { get; set; }

    /// <summary>Recently edited documents and marks: (kind, title, detail, open).</summary>
    public IReadOnlyList<(string Kind, string Title, string Detail, Action Open)> Recent { get; set; } = [];

    /// <summary>The verse of the day: its label and what a click does; null: no card.</summary>
    public (string Label, Action Open)? Daily { get; set; }

    /// <summary>The card of the quiet time; null: no card.</summary>
    public DevotionCard? Devotion { get; set; }

    /// <summary>What the card of the quiet time shows: today's passage before it, the verse taken along after it, and an earlier entry.</summary>
    public sealed record DevotionCard(string Passage, string Verse, string Where, string Thought, string Back, Action Open, Action? Journal);

    string _dailyText = "";
    TextBlock? _dailyWords;

    /// <summary>The words of the verse of the day; they may arrive while the page is shown already.</summary>
    public string DailyText { get => _dailyText; set { _dailyText = value; FillDaily(); } }

    /// <summary>"This week: 12 chapters · streak: 5 days" under the progress; null when nothing was read lately.</summary>
    public string? ReadingLine { get; set; }

    /// <summary>Whether the landscapes of the books are drawn (settings).</summary>
    public bool Scenes { get; set; } = true;

    /// <summary>The blocks above the books in their order, and what is left out (settings, see <see cref="HomeLayout"/>).</summary>
    public IReadOnlyList<string> Order { get; set; } = HomeLayout.Order(null);
    public IReadOnlyCollection<string> Hidden { get; set; } = [];

    /// <summary>The note that this page can be arranged, called with true for "arrange it" and false for "understood"; null: no note.</summary>
    public Action<bool>? Hint { get; set; }

    /// <summary>In the browser: the note that the installed program is faster and does more, called with true for "download" and false for "understood"; null: no note.</summary>
    public Action<bool>? WebNote { get; set; }

    bool Shows(string id) => HomeLayout.Shows(Hidden, id);

    IReadOnlyList<BookInfo> _books = [];
    HashSet<(string, int)> _read = [];
    string? _openBook;
    bool _journey;          // the map of all books is open (a book opened from it leads back to it)
    double _overviewAt;     // where the page of all books was left
    Border? _headCard;      // the landscape with the name of the opened book
    readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

    StackPanel? _panel;

    public HomeView()
    {
        Content = _scroll;
        if (AppPlatform.IsMobile && Application.Current!.TryGetResource("PrimaryShadow", null, out var primary) && primary is BoxShadows shadow)
            Styles.Add(new Style(x => x.OfType<Button>().Class("primary").Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"))
            {
                Setters = { new Setter(Avalonia.Controls.Presenters.ContentPresenter.BoxShadowProperty, default(BoxShadows)), new Setter(PhoneShadow.ShadowProperty, shadow) },
            });
        _scroll.SizeChanged += (_, _) => Fit();
        ActualThemeVariantChanged += (_, _) => { if (_panel is not null) Show(_books, _read, _openBook); };   // tiles and veils are mixed from its colors
        // The app starts: the page is built before it has a size (tiles of 148 in a panel of 200 = one column) and the size may arrive
        // without a SizeChanged for this page; so the first layout passes with a width fit it too.
        _scroll.LayoutUpdated += (_, _) => { if (_scroll.Bounds.Width > 0 && Math.Abs(_scroll.Bounds.Width - _fitWidth) > 0.5) Fit(); };
        AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(Fit, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    double _fitWidth;

    readonly List<Border> _tiles = [];
    readonly List<Border> _recentTiles = [];
    readonly List<Border> _chips = [];   // the chapters of an opened book (they keep their own size)   // the cards of "Weiterarbeiten": two in a row on a phone, like the books
    bool Narrow => _scroll.Bounds.Width is > 0 and < 520;
    double RecentWidth => Narrow ? TileWidth : 220;

    double PageWidth(double w) => w < 520 ? Math.Max(200, w - 28) : Math.Clamp(w - 64, 400, 940);   // a phone is narrower than the smallest desktop page

    /// <summary>A book tile: on a phone two fill the row (the long names like "Apostelgeschichte" need the room), elsewhere as many as fit with at least 148, which fill it.</summary>
    double TileWidth
    {
        get
        {
            var w = _scroll.Bounds.Width;
            if (w <= 0) return 148;
            var page = PageWidth(w) + 10;   // each tile has a gap of 10 at its right; the last one hangs over the edge of the page
            var n = w < 520 ? 2 : Math.Max(2, (int)(page / 158));
            return Math.Floor(page / n) - 10;
        }
    }

    void Fit()
    {
        if (_panel is null) return;
        var w = _scroll.Bounds.Width;
        if (w <= 0) return;   // no size yet: nothing to fit to (the layout passes call this again)
        _fitWidth = w;
        _panel.Margin = w < 520 ? new(0, 16, 0, 40) : new(0, 40, 0, 70);
        _panel.Width = PageWidth(w);
        foreach (var t in _tiles) if (t.Width != TileWidth) t.Width = TileWidth;
        foreach (var t in _recentTiles) if (t.Width != RecentWidth) { t.Width = RecentWidth; StyleRecent(t, Narrow); }
    }

    /// <summary>
    /// A card of "Weiterarbeiten" small (a phone) or large. The page is first built while it is hidden, with the desktop width: the cards got
    /// the large text (two lines of detail) and later only the small height, so the detail ran out of the bottom of the card.
    /// </summary>
    static void StyleRecent(Border card, bool narrow)
    {
        card.Height = narrow ? 70 : 92;
        card.Padding = narrow ? new(10, 7) : new(12, 10);
        card.ClipToBounds = true;
        if (card.Child is not StackPanel { Children: [TextBlock kind, TextBlock title, TextBlock detail] } stack) return;
        stack.Spacing = narrow ? 1 : 3;
        kind.FontSize = narrow ? 9 : 10; kind.LetterSpacing = narrow ? 0.6 : 1.2;
        if (narrow) title.FontSize = 13.5; else title.ClearValue(TextBlock.FontSizeProperty);
        detail.TextWrapping = narrow ? TextWrapping.NoWrap : TextWrapping.Wrap;
        detail.MaxHeight = narrow ? 18 : 34;
    }

    /// <summary>(Re)builds the page; keeps the chapter grid of <paramref name="openBook"/> open if given.</summary>
    public void Show(IReadOnlyList<BookInfo> books, HashSet<(string, int)> read, string? openBook = null)
    {
        _books = books; _read = read; _openBook = openBook; _tiles.Clear(); _recentTiles.Clear(); _chips.Clear();
        var key = openBook ?? (_journey ? "journey" : "");
        var before = _shownKey;
        var fresh = key != _shownKey; _shownKey = key; _animateBars = fresh;
        var panel = new StackPanel { Width = 940, HorizontalAlignment = HorizontalAlignment.Center, Margin = _scroll.Bounds.Width is > 0 and < 520 ? new(0, 16, 0, 40) : new(0, 40, 0, 70), Spacing = 6 };
        _headCard = null;
        if (_openBook is not null && books.FirstOrDefault(b => b.Id == _openBook) is { } book) BuildChapters(panel, book);
        else if (_journey) BuildJourney(panel, fresh);
        else BuildBooks(panel);
        _panel = panel;
        Fit();
        var offset = _scroll.Offset;
        _scroll.Content = panel;
        // bulk marking rebuilds the page: stay where we are; another page starts at its top, and the page of all books where it was left
        if (fresh && before is not null)
        {
            if (before == "") _overviewAt = offset.Y;
            offset = new Vector(0, key == "" ? _overviewAt : 0);
            var at = offset;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (_shownKey == key) _scroll.Offset = at; }, Avalonia.Threading.DispatcherPriority.Loaded);
        }
        _scroll.Offset = offset;
        // a new page (not a rebuild after marking) comes in: the hero first, then the tiles one after the other
        if (fresh)
        {
            if (_hero is not null) Motion.Enter(_hero, 0, 16, 0, 0.985);
            if (_dailyCard is not null) Motion.Enter(_dailyCard, 0, 16, 60, 0.985);
            Motion.Stagger(_recentTiles.Concat(_tiles).Concat(_chips), stepMs: 14, dy: 16, max: 48, fromScale: 0.96);
        }
    }

    string? _shownKey;
    bool _animateBars;
    Border? _hero, _dailyCard;

    // ---- small helpers ------------------------------------------------------------------------------------------------

    IBrush? Res(string key) => this.TryFindResource(key, ActualThemeVariant, out var v) ? v as IBrush : null;

    T Themed<T>(T control, AvaloniaProperty property, string key) where T : Control
    {
        control.Bind(property, this.GetResourceObservable(key));
        return control;
    }

    TextBlock Heading(string text, double size, string colorKey = "BsText")
    {
        var tb = new TextBlock { Text = text, FontSize = size, FontFamily = (FontFamily)Application.Current!.FindResource("UiSerif")!, FontWeight = FontWeight.SemiBold };
        return Themed(tb, TextBlock.ForegroundProperty, colorKey);
    }

    TextBlock Caption(string text, double size = 12) =>
        Themed(new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap }, TextBlock.ForegroundProperty, "BsMuted");

    Control Bar(double fraction, Color color, double height = 5)
    {
        var track = new Border { Height = height, CornerRadius = new(height / 2), Background = new SolidColorBrush(color, 0.22) };
        var fill = new Border { Height = height, CornerRadius = new(height / 2), Background = new SolidColorBrush(color), HorizontalAlignment = HorizontalAlignment.Left };
        var grid = new Grid { Children = { track, fill } };
        var first = _animateBars;
        grid.SizeChanged += (_, e) =>
        {
            var w = Math.Round(e.NewSize.Width * Math.Clamp(fraction, 0, 1));
            if (first && e.PreviousSize.Width <= 0) Motion.Fill(fill, w, 260);   // a new page: the progress fills from nothing
            else { fill.Transitions = null; fill.Width = w; }
        };
        return grid;
    }


    static Icon Ico(string path, double size) => new() { Data = Geometry.Parse(path), IconSize = size };

    int ReadCount(BookInfo b) => Enumerable.Range(1, b.NumberOfChapters).Count(c => _read.Contains((b.Id, c)));

    // ---- book overview ------------------------------------------------------------------------------------------------

    void BuildBooks(StackPanel panel)
    {
        _hero = _dailyCard = null; _dailyWords = null;
        BuildWebNote(panel);
        BuildHint(panel);
        foreach (var block in Order)
        {
            if (!Shows(block)) continue;
            switch (block)
            {
                case HomeLayout.Hero: BuildHero(panel); break;
                case HomeLayout.Devotion: BuildDevotion(panel); break;
                case HomeLayout.Daily: BuildDaily(panel); break;
                case HomeLayout.Journey: BuildJourneyCard(panel); break;
                case HomeLayout.Discover when Discover is { } discover:
                    panel.Children.Add(new DiscoverRow(discover, ArtOf, Shows));
                    break;
                case HomeLayout.Recent: BuildRecent(panel); break;
            }
        }
        Section(panel, L("Altes Testament"), _books.Where(b => BookCategories.IsOldTestament(BookCategories.Of(b.Id))));
        Section(panel, L("Neues Testament"), _books.Where(b => BookCategories.IsNewTestament(BookCategories.Of(b.Id))));
        Section(panel, L("Weitere Bücher"), _books.Where(b => BookCategories.Of(b.Id) == BookCategory.Other));
    }

    /// <summary>Says once that this page can be arranged, and leads to where.</summary>
    void BuildHint(StackPanel panel)
    {
        if (Hint is not { } answer || WebNote is not null) return;   // one note at a time
        BuildNote(panel, L("Richte dir deine Startseite ein"), L("Du kannst Karten ausblenden und ihre Reihenfolge ändern. Das geht jederzeit in den Einstellungen unter „Startseite“."),
            L("Startseite anpassen"), open => { Hint = null; answer(open); return true; });
    }

    /// <summary>Whoever tries BibleStudy in the browser should know that this is not all of it.</summary>
    void BuildWebNote(StackPanel panel)
    {
        if (WebNote is not { } answer) return;
        BuildNote(panel, L("Das Programm kann mehr als die Web-Version"),
            L("Im Browser läuft BibleStudy deutlich langsamer. Das installierte Programm ist schneller, sieht schöner aus und hat mehr Funktionen, zum Beispiel automatische Sicherungen, Abgleich im WLAN und gespeicherte KI-Schlüssel. Es ist kostenlos."),
            L("Programm herunterladen"), open => { if (!open) WebNote = null; answer(open); return !open; });
    }

    /// <summary>A note above everything with one thing to do; <paramref name="answer"/> says whether it is done with.</summary>
    void BuildNote(StackPanel panel, string heading, string message, string action, Func<bool, bool> answer)
    {
        var phone = AppPlatform.IsMobile;
        var title = new TextBlock { Text = heading, FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var text = Caption(message, 13);
        var adjust = new Button { Classes = { "primary" }, Content = action };
        var ok = new Button { Classes = { "ghost" }, Content = L("Verstanden"), VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
        var card = new Border
        {
            CornerRadius = new(phone ? 18 : 22), BorderThickness = new(1), Padding = phone ? new(18, 14) : new(28, 18), Margin = new(0, 0, 0, phone ? 8 : 12),
            Child = new StackPanel { Spacing = 6, Children = { title, text, new ButtonRow { Margin = new(0, 6, 0, 0), Children = { adjust, ok } } } },
        };
        Themed(card, Border.BackgroundProperty, "BsAccentSoft"); Themed(card, Border.BorderBrushProperty, "BsAccent");
        void Done(bool open) { if (answer(open)) panel.Children.Remove(card); }
        adjust.Click += (_, _) => Done(true);
        ok.Click += (_, _) => Done(false);
        panel.Children.Add(card);
    }

    /// <summary>The large card: the greeting, the way back to where one read, the progress.</summary>
    void BuildHero(StackPanel panel)
    {
        var total = _books.Sum(b => b.NumberOfChapters);
        var read = _books.Sum(ReadCount);
        var accent = Res("BsAccent") is ISolidColorBrush sb ? sb.Color : Colors[BookCategory.Law];

        var hero = new DockPanel { Margin = new(0, 0, 0, 4) };
        if (Resume is { } r && Shows(HomeLayout.Continue))
        {
            var go = new Button { Classes = { "primary" }, VerticalAlignment = VerticalAlignment.Center, Content = L("Weiterlesen: {0}  →", r.Label) };
            go.Click += (_, _) => ChapterChosen?.Invoke(r.Book, r.Chapter);
            if (AppPlatform.IsMobile) { DockPanel.SetDock(go, Dock.Bottom); go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new(0, 10, 0, 0); }   // no room beside the title on a phone
            else DockPanel.SetDock(go, Dock.Right);
            hero.Children.Add(go);
        }
        var hour = DateTime.Now.Hour;
        var greet = Themed(new TextBlock { Text = (hour < 11 ? L("Guten Morgen") : hour < 18 ? L("Guten Tag") : L("Guten Abend")).ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.SemiBold, LetterSpacing = 1.6, Margin = new(0, 0, 0, 2) }, TextBlock.ForegroundProperty, "BsMuted");
        var heroText = new StackPanel { Children = { Heading(L("Bibel"), AppPlatform.IsMobile ? 34 : 52, Scenes ? "BsText" : "BsAccent") } };
        if (Shows(HomeLayout.Greeting)) heroText.Children.Insert(0, greet);
        var progress = Shows(HomeLayout.Progress);
        if (progress) heroText.Children.Add(Caption(L("{0} von {1} Kapiteln gelesen · {2} %", read, total, (total == 0 ? 0 : 100 * read / total)), 13));
        if (progress && ReadingLine is { } line) { var c = Caption(line, 13); c.FontWeight = FontWeight.SemiBold; c.Margin = new(0, 2, 0, 0); heroText.Children.Add(c); }
        hero.Children.Add(heroText);
        // the hero: one soft card with a glow of the accent (iOS widgets), the progress of the whole Bible at its foot
        _hero = new Border
        {
            CornerRadius = new(AppPlatform.IsMobile ? 18 : 22), Padding = AppPlatform.IsMobile ? new(18, 16) : new(28, 24), BorderThickness = new(1), ClipToBounds = true,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(46, accent.R, accent.G, accent.B), 0), new GradientStop(Color.FromArgb(10, accent.R, accent.G, accent.B), 0.6), new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1) },
            },
            Child = new StackPanel { Spacing = Scenes ? (AppPlatform.IsMobile ? 26 : 34) : 14, Children = { hero } },
        };
        if (progress) ((StackPanel)_hero.Child).Children.Add(Bar(total == 0 ? 0 : (double)read / total, accent, 6));
        if (panel.Children.Count > 0 && Hint is null) _hero.Margin = new(0, AppPlatform.IsMobile ? 8 : 12, 0, 0);   // another card stands above it
        // the glow drawn with a little noise: a wash this faint over a wide card shows steps (lines) otherwise
        if (_hero.Background is LinearGradientBrush glow) { var h = _hero; Dither.Ground(h, glow, b => h.Background = b); }
        // over the glow the landscape of the book that is read right now
        if (Scenes && _books.FirstOrDefault(b => b.Id == (Resume?.Book ?? "GEN")) is { } sceneBook) SceneBehind(_hero, sceneBook, Resume?.Chapter ?? 1);
        _hero.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsSeparator"));
        PhoneShadow.Bind(_hero, this.GetResourceObservable("BsCardShadow"));
        panel.Children.Add(_hero);
    }

    /// <summary>"Weiterarbeiten": the reading plan, verses that are due, the last documents and marks.</summary>
    void BuildRecent(StackPanel panel)
    {
        if (Recent.Count > 0)
        {
            panel.Children.Add(new Border { Height = AppPlatform.IsMobile ? 10 : 18 });
            panel.Children.Add(Heading(L("Weiterarbeiten"), AppPlatform.IsMobile ? 19 : 22));
            // on a phone the cards are one row that is swiped sideways (they stood one under the other at half the width of the screen,
            // and the books began below the middle of the screen)
            var wrap = PressCard.Group(new WrapPanel { Margin = new(0, 8, -10, 0), Orientation = Orientation.Horizontal });
            foreach (var (kind, title, detail, open) in Recent)
            {
                // on a phone: two small cards in a row (one big card filled the width and showed three of them on a screen)
                var narrow = Narrow;
                var kindText = Themed(new TextBlock { Text = kind.ToUpperInvariant(), FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }, TextBlock.ForegroundProperty, "BsAccent");
                var titleText = new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                var detailText = Caption(detail); detailText.TextTrimming = TextTrimming.CharacterEllipsis;
                var card = new PressCard { Act = open, Width = RecentWidth, Margin = new(0, 0, 10, 10), CornerRadius = new(12), BorderThickness = new(1), Cursor = new Cursor(StandardCursorType.Hand), Classes = { "tile" },
                    Child = new StackPanel { Children = { kindText, titleText, detailText } } };
                StyleRecent(card, narrow);
                _recentTiles.Add(card);
                if (AppPlatform.IsMobile) PhoneShadow.Bind(card, this.GetResourceObservable("BsCardShadow"));   // on a PC the style of the tile gives it, with a lift under the pointer
                Themed(card, Border.BackgroundProperty, "BsSurface"); Themed(card, Border.BorderBrushProperty, "BsBorder");
                var o = open;
                card.OnPress((_, e) => { if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) o(); });
                wrap.Children.Add(card);
            }
            panel.Children.Add(AppPlatform.IsMobile
                ? new ScrollViewer { Content = wrap, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }
                : wrap);
        }
    }

    /// <summary>The quiet time: an invitation, and once it was held the verse that was taken along.</summary>
    void BuildDevotion(StackPanel panel)
    {
        if (Devotion is not { } d) return;
        var phone = AppPlatform.IsMobile;
        var held = d.Where.Length > 0;
        var stack = new StackPanel { Spacing = 8, Children = { Themed(new TextBlock { Text = (held ? L("Dein Vers für heute") : L("Stille Zeit")).ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.SemiBold, LetterSpacing = 1.6 }, TextBlock.ForegroundProperty, "BsAccent") } };
        var big = Heading(held ? Loc.Quote(d.Verse) : L("Nimm dir ein paar ruhige Minuten"), phone ? 18 : 22);
        big.TextWrapping = TextWrapping.Wrap; big.TextTrimming = TextTrimming.CharacterEllipsis; big.MaxLines = 5;
        if (held) big.FontWeight = FontWeight.Normal;
        if (!held || d.Verse.Length > 0) stack.Children.Add(big);
        stack.Children.Add(Caption(held ? d.Where : L("Heute: {0}", d.Passage), 13));
        if (d.Thought.Length > 0) { var t = Caption(d.Thought, 13); t.MaxLines = 3; t.TextTrimming = TextTrimming.CharacterEllipsis; stack.Children.Add(t); }
        if (d.Back.Length > 0) { var t = Caption(d.Back, 13); t.FontStyle = FontStyle.Italic; t.MaxLines = 3; t.TextTrimming = TextTrimming.CharacterEllipsis; stack.Children.Add(t); }
        var row = new ButtonRow { Margin = new(0, 6, 0, 0) };
        if (!held) { var go = new Button { Classes = { "primary" }, Content = L("Beginnen") }; go.Click += (_, _) => d.Open(); row.Children.Add(go); }
        if (d.Journal is { } journal) { var j = new Button { Content = L("Tagebuch") }; j.Click += (_, _) => journal(); row.Children.Add(j); }
        if (row.Children.Count > 0) stack.Children.Add(row);
        var card = new Border { CornerRadius = new(phone ? 18 : 22), BorderThickness = new(1), Margin = new(0, phone ? 8 : 12, 0, 0), Padding = phone ? new(18, 16) : new(28, 22), Child = stack };
        Themed(card, Border.BackgroundProperty, "BsSurface"); Themed(card, Border.BorderBrushProperty, "BsSeparator");
        PhoneShadow.Bind(card, this.GetResourceObservable("BsCardShadow"));
        panel.Children.Add(card);
    }

    /// <summary>The verse of the day with its words, on a plain card: the landscape above it stays the only one on the page.</summary>
    void BuildDaily(StackPanel panel)
    {
        _dailyCard = null; _dailyWords = null;
        if (Daily is not { } daily) return;
        var phone = AppPlatform.IsMobile;
        var kind = Themed(new TextBlock { Text = L("Vers des Tages").ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.SemiBold, LetterSpacing = 1.6 }, TextBlock.ForegroundProperty, "BsAccent");
        _dailyWords = Heading("", 20);
        _dailyWords.FontWeight = FontWeight.Normal; _dailyWords.TextWrapping = TextWrapping.Wrap; _dailyWords.TextTrimming = TextTrimming.CharacterEllipsis; _dailyWords.MaxLines = 6;
        var where = Themed(new TextBlock { Text = daily.Label, FontSize = 13, FontWeight = FontWeight.SemiBold }, TextBlock.ForegroundProperty, "BsText");
        var card = new PressCard
        {
            Act = daily.Open, CornerRadius = new(phone ? 18 : 22), BorderThickness = new(1), ClipToBounds = true, Cursor = new Cursor(StandardCursorType.Hand), Margin = new(0, phone ? 8 : 12, 0, 0),
            Padding = phone ? new(18, 16) : new(28, 22),
            Child = new StackPanel { Spacing = 8, Children = { kind, _dailyWords, where } },
        };
        Themed(card, Border.BackgroundProperty, "BsSurface");
        Themed(card, Border.BorderBrushProperty, "BsSeparator"); PhoneShadow.Bind(card, this.GetResourceObservable("BsCardShadow"));
        ToolTip.SetTip(card, L("Klicken zum Lesen"));
        card.OnPress((_, e) => { if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) daily.Open(); });
        panel.Children.Add(card);
        _dailyCard = card;
        FillDaily();
    }

    void FillDaily()
    {
        if (_dailyWords is not { } words) return;
        var size = _dailyText.Length switch { < 110 => 28, < 200 => 24, _ => 20 };
        words.FontSize = AppPlatform.IsMobile ? size - 6 : size;
        words.LineHeight = words.FontSize * 1.3;
        words.Text = _dailyText.Length > 0 ? Loc.Quote(_dailyText) : "";
        words.IsVisible = _dailyText.Length > 0;
    }

    /// <summary>
    /// Puts the landscape of a book behind the content of a card, with a veil on the side of the text so that it reads well.
    /// </summary>
    void SceneBehind(Border card, BookInfo book, int chapter)
    {
        var content = card.Child!; card.Child = null;
        var pad = card.Padding; card.Padding = default;
        var scene = new BookScene();
        scene.Show(MainWindow.SceneOf(_books, book, chapter, card: true));
        var ground = Res("BsSurface") is ISolidColorBrush s ? s.Color : Avalonia.Media.Colors.Black;
        var veil = new Border
        {
            IsHitTestVisible = false,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(200, ground.R, ground.G, ground.B), 0), new GradientStop(Color.FromArgb(130, ground.R, ground.G, ground.B), 0.35), new GradientStop(Color.FromArgb(0, ground.R, ground.G, ground.B), 0.55) },
            },
        };
        // (a panel measures its largest child: the picture itself wants no room)
        card.Child = new Panel { Children = { scene, veil, new Border { Padding = pad, Child = content } } };
    }

    void Section(StackPanel panel, string title, IEnumerable<BookInfo> books)
    {
        var list = books.OrderBy(b => b.Order).ToList();
        if (list.Count == 0) return;
        var chapters = list.Sum(b => b.NumberOfChapters);
        var read = list.Sum(ReadCount);
        panel.Children.Add(new Border { Height = 22 });

        var head = new DockPanel { Margin = new(0, 0, 0, 8) };
        // One quiet menu instead of a loud button: marking a whole section is rare and should not be done by accident.
        var menu = new MenuFlyout();
        var markAll = new MenuItem { Header = L("Alle {0} Kapitel als gelesen markieren", chapters) };
        markAll.Click += (_, _) => { foreach (var b in list) ReadChanged?.Invoke(b.Id, Enumerable.Range(1, b.NumberOfChapters).ToList(), true); };
        var clear = new MenuItem { Header = L("Lesefortschritt dieses Abschnitts zurücksetzen") };
        clear.Click += (_, _) => { foreach (var b in list) ReadChanged?.Invoke(b.Id, Enumerable.Range(1, b.NumberOfChapters).ToList(), false); };
        menu.Items.Add(markAll); menu.Items.Add(clear);
        var more = new Button { Classes = { "tool" }, Width = 32, Height = 32, Flyout = menu, Content = Ico("M5 12a1 1 0 1 0 2 0a1 1 0 1 0-2 0z M11 12a1 1 0 1 0 2 0a1 1 0 1 0-2 0z M17 12a1 1 0 1 0 2 0a1 1 0 1 0-2 0z", 18) };
        ToolTip.SetTip(more, L("Abschnitt: alles als gelesen markieren oder zurücksetzen"));
        DockPanel.SetDock(more, Dock.Right);
        head.Children.Add(more);
        var meta = Caption(L("{0} / {1} Kapitel", read, chapters));
        meta.VerticalAlignment = VerticalAlignment.Center; meta.Margin = new(0, 0, 8, 0);
        DockPanel.SetDock(meta, Dock.Right);
        head.Children.Add(meta);
        head.Children.Add(Heading(title, 26));
        panel.Children.Add(head);

        var wrap = PressCard.Group(new WrapPanel { Margin = new(0, 0, -10, 0) });   // the gap at the right of the last tile lies outside the page
        foreach (var b in list) wrap.Children.Add(BookTile(b));
        panel.Children.Add(wrap);
    }

    Control BookTile(BookInfo b)
    {
        var color = MainWindow.BookColorAt(_books, b.Id);
        var count = ReadCount(b);
        var done = b.NumberOfChapters > 0 && count == b.NumberOfChapters;
        var frac = b.NumberOfChapters == 0 ? 0 : (double)count / b.NumberOfChapters;

        var name = new TextBlock { Text = b.CommonName, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var number = Themed(new TextBlock { Text = done ? "" : $"{count}/{b.NumberOfChapters}", FontSize = 11, VerticalAlignment = VerticalAlignment.Center }, TextBlock.ForegroundProperty, "BsMuted");
        var top = new DockPanel { LastChildFill = true };
        if (done) { var tickIcon = Ico(CheckPath, 15); tickIcon.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsText")); var check = new Border { Child = tickIcon, Margin = new(6, 0, 0, 0) }; DockPanel.SetDock(check, Dock.Right); top.Children.Add(check); }
        else { DockPanel.SetDock(number, Dock.Right); top.Children.Add(number); }
        top.Children.Add(name);

        var stripe = new Border { Width = 4, CornerRadius = new(2), Background = new SolidColorBrush(color), Margin = new(0, 0, 10, 0) };
        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 8, Children = { top, Bar(frac, color, 4) } };
        var inner = new DockPanel { Children = { stripe, body } };
        DockPanel.SetDock(stripe, Dock.Left);

        var tile = new PressCard
        {
            Width = TileWidth, Height = 62, Margin = new(0, 0, 10, 10), Padding = new(10, 9, 12, 9), CornerRadius = new(12), BorderThickness = new(1),
            Cursor = new Cursor(StandardCursorType.Hand), Child = inner, Classes = { "tile" },
        };
        Themed(tile, Border.BorderBrushProperty, "BsBorder");
        _tiles.Add(tile);
        if (AppPlatform.IsMobile && !done) PhoneShadow.Bind(tile, this.GetResourceObservable("BsCardShadow"));
        // the color of the book fills the card from the left and runs out where the line of the progress ends; a finished book glows as a whole
        var card = Res("BsSurface") is ISolidColorBrush cb ? cb.Color : Avalonia.Media.Colors.Transparent;
        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        Color Tint(double t) => Color.FromRgb((byte)(card.R + (color.R - card.R) * t), (byte)(card.G + (color.G - card.G) * t), (byte)(card.B + (color.B - card.B) * t));
        var fill = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative) };
        if (done)
        {
            fill.EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative);
            fill.GradientStops.AddRange([new GradientStop(Tint(dark ? 0.34 : 0.38), 0), new GradientStop(Tint(dark ? 0.62 : 0.66), 1)]);
            tile.BorderBrush = new SolidColorBrush(color, 0.75);
            PhoneShadow.Set(tile, new BoxShadows(new BoxShadow { Blur = 16, Color = Color.FromArgb(dark ? (byte)95 : (byte)120, color.R, color.G, color.B) }));
        }
        else if (count > 0)
        {
            var end = Math.Min(1, (24 + frac * (tile.Width - 36)) / tile.Width + 0.1);   // the line begins after the stripe and ends before the edge
            // strongest at the left, then ever less until a little behind the end of the line (several steps of a soft curve: a straight run shows its end)
            for (var i = 0; i <= 8; i++) { var t = i / 8.0; fill.GradientStops.Add(new GradientStop(Tint((dark ? 0.52 : 0.56) * (1 - t * t * (3 - 2 * t))), t * end)); }
        }
        else fill.GradientStops.AddRange([new GradientStop(Tint(0.05), 0), new GradientStop(Tint(0.01), 0.4)]);
        tile.Background = fill;
        ToolTip.SetTip(tile, L("{0} · {1}/{2} gelesen", b.CommonName, count, b.NumberOfChapters));
        Avalonia.Automation.AutomationProperties.SetName(tile, L("{0} · {1}/{2} gelesen", b.CommonName, count, b.NumberOfChapters));
        tile.Act = () =>
        {
            OpenFrom(tile, b.Id);
            // with the keys one goes on in the chapters at once
            Avalonia.Threading.Dispatcher.UIThread.Post(() => (_chips.FirstOrDefault(c => c.BorderThickness.Left > 1) ?? _chips.FirstOrDefault())?.Focus(NavigationMethod.Tab), Avalonia.Threading.DispatcherPriority.Background);
        };
        tile.OnPress((_, e) => { if (e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed) OpenFrom(tile, b.Id); });
        return tile;
    }

    // ---- chapter grid of one book -------------------------------------------------------------------------------------

    void BuildChapters(StackPanel panel, BookInfo b)
    {
        _hero = _dailyCard = null; _dailyWords = null;
        var chapters = Enumerable.Range(1, b.NumberOfChapters).ToList();
        var color = MainWindow.BookColorAt(_books, b.Id);
        var count = ReadCount(b);

        var back = new Button { Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(-8, 0, 0, 10), Content = _journey ? L("←  Lesereise") : L("←  Alle Bücher") };
        back.Click += (_, _) => Show(_books, _read);
        panel.Children.Add(back);

        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { new Border { Width = 8, Height = 46, CornerRadius = new(4), Background = new SolidColorBrush(color) }, Heading(b.CommonName, AppPlatform.IsMobile ? 34 : 50, Scenes ? "BsText" : "BsAccent") } };
        var head = new StackPanel { Spacing = 6 };
        head.Children.Add(title);
        head.Children.Add(Caption(L("{0} von {1} Kapiteln gelesen · Klick öffnet · Rechtsklick oder Strg+Klick markiert ein Kapitel", count, b.NumberOfChapters), 13));
        head.Children.Add(new Border { Margin = new(0, Scenes ? 24 : 8, 0, 0), Child = Bar(b.NumberOfChapters == 0 ? 0 : (double)count / b.NumberOfChapters, color, 6) });
        if (Scenes)
        {
            // the head of the book on its landscape; the light stands where you are in the book
            var headCard = new Border { CornerRadius = new(AppPlatform.IsMobile ? 18 : 22), Padding = AppPlatform.IsMobile ? new(18, 16) : new(28, 24), BorderThickness = new(1), ClipToBounds = true, Child = head };
            Themed(headCard, Border.BorderBrushProperty, "BsSeparator"); PhoneShadow.Bind(headCard, this.GetResourceObservable("BsCardShadow"));
            SceneBehind(headCard, b, Math.Clamp(count, 1, b.NumberOfChapters));
            _headCard = headCard;
            panel.Children.Add(headCard);
        }
        else panel.Children.Add(head);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new(0, 12, 0, 16) };
        var markAll = new Button { Content = L("Alle Kapitel als gelesen markieren"), IsEnabled = count < b.NumberOfChapters };
        markAll.Click += (_, _) => ReadChanged?.Invoke(b.Id, chapters, true);
        var clear = new Button { Classes = { "ghost" }, Content = L("Zurücksetzen"), IsEnabled = count > 0 };
        clear.Click += (_, _) => ReadChanged?.Invoke(b.Id, chapters, false);
        actions.Children.Add(markAll); actions.Children.Add(clear);
        panel.Children.Add(actions);

        var next = chapters.FirstOrDefault(c => !_read.Contains((b.Id, c)));
        var wrap = PressCard.Group(new WrapPanel());
        foreach (var c in chapters)
        {
            var isRead = _read.Contains((b.Id, c));
            var isNext = c == next && count > 0 && !isRead;
            var num = new TextBlock { Text = c.ToString(), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 16, FontWeight = isRead || isNext ? FontWeight.SemiBold : FontWeight.Normal };
            Themed(num, TextBlock.ForegroundProperty, isRead || isNext ? "BsAccent" : "BsText");
            var content = new Grid { Children = { num } };
            if (isRead)
            {
                var tick = Ico(CheckPath, 11); tick.HorizontalAlignment = HorizontalAlignment.Right; tick.VerticalAlignment = VerticalAlignment.Top; tick.Margin = new(0, 4, 4, 0);
                tick.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
                content.Children.Add(tick);
            }
            var chip = new PressCard { Width = 58, Height = 48, Margin = new(0, 0, 8, 8), CornerRadius = new(12), BorderThickness = new(isNext ? 2 : 1), Cursor = new Cursor(StandardCursorType.Hand), Child = content, Classes = { "tile" } };
            Themed(chip, Border.BackgroundProperty, isRead ? "BsAccentSoft" : "BsSurface");
            Themed(chip, Border.BorderBrushProperty, isRead || isNext ? "BsAccent" : "BsBorder");
            ToolTip.SetTip(chip, isNext ? L("Kapitel {0}: als Nächstes ungelesen", c) : L("Kapitel {0}{1}", c, (isRead ? L(" · gelesen") : "")));
            var chapter = c;
            Avalonia.Automation.AutomationProperties.SetName(chip, isNext ? L("Kapitel {0}: als Nächstes ungelesen", c) : L("Kapitel {0}{1}", c, isRead ? L(" · gelesen") : ""));
            chip.Act = () => ChapterChosen?.Invoke(b.Id, chapter);
            chip.CtrlAct = () => ReadChanged?.Invoke(b.Id, [chapter], !_read.Contains((b.Id, chapter)));
            chip.PointerPressed += (_, e) =>
            {
                if (e.Pointer.Type == PointerType.Touch) { TouchChip(e, b.Id, chapter); return; }   // a finger that scrolls must not open a chapter
                var p = e.GetCurrentPoint(chip).Properties;
                if (p.IsRightButtonPressed || e.KeyModifiers.HasFlag(Mods.Ctrl)) ReadChanged?.Invoke(b.Id, [chapter], !_read.Contains((b.Id, chapter)));
                else if (p.IsLeftButtonPressed) ChapterChosen?.Invoke(b.Id, chapter);
            };
            wrap.Children.Add(chip);
            _chips.Add(chip);
            if (AppPlatform.IsMobile) PhoneShadow.Bind(chip, this.GetResourceObservable("BsCardShadow"));
        }
        panel.Children.Add(wrap);
    }

    /// <summary>A finger on a chapter: lifting without moving opens it, holding marks it read or unread (no right click on a phone), moving is a scroll.</summary>
    void TouchChip(PointerPressedEventArgs e, string book, int chapter)
    {
        var start = e.GetPosition(this);
        var pointer = e.Pointer;
        var over = false;
        var timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TouchTap.HoldMs) };
        void Stop() { timer.Stop(); RemoveHandler(PointerReleasedEvent, Up); RemoveHandler(PointerMovedEvent, Move); }
        void Move(object? s, PointerEventArgs a)
        {
            if (a.Pointer != pointer) return;
            var p = a.GetPosition(this);
            if (Math.Abs(p.X - start.X) > 9 || Math.Abs(p.Y - start.Y) > 9) { over = true; Stop(); }
        }
        void Up(object? s, PointerReleasedEventArgs a)
        {
            if (a.Pointer != pointer) return;
            Stop();
            if (!over) ChapterChosen?.Invoke(book, chapter);
        }
        timer.Tick += (_, _) => { over = true; Stop(); if (TouchTap.StillRests(pointer)) ReadChanged?.Invoke(book, [chapter], !_read.Contains((book, chapter))); };
        AddHandler(PointerReleasedEvent, Up, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, Move, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        timer.Start();
    }

    // ---- a book opens -------------------------------------------------------------------------------------------------

    /// <summary>The landscape with the name of the opened book, in points of <paramref name="of"/>; null when no book is open.</summary>
    public Rect? HeadCardIn(Visual of) => _headCard is { } card && card.TranslatePoint(default, of) is { } at ? new Rect(at, card.Bounds.Size) : null;

    /// <summary>
    /// Opens a book out of its tile: the tile grows into the head of the page of the book. What is seen of the head card grows from the tile to its full
    /// size while the card moves to its place, and a copy of the tile fades out over it. The page is laid out once, nothing in it is measured again.
    /// </summary>
    void OpenFrom(Border tile, string book)
    {
        var from = tile.TranslatePoint(default, _scroll) is { } at ? new Rect(at, tile.Bounds.Size) : (Rect?)null;
        var (fill, line) = (tile.Background, tile.BorderBrush);
        Show(_books, _read, book);
        if (from is not { } start || _headCard is not { } card || !Motion.Enabled()) return;
        card.Opacity = 0;
        // when the new page has its places
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(card, _headCard) || card.TranslatePoint(default, _scroll) is not { } to || card.Bounds.Width < 1 || card.Parent is not Panel) { card.Opacity = 1; return; }
            var size = card.Bounds.Size; var way = new Point(start.X, start.Y) - to;
            var move = new TranslateTransform(way.X, way.Y);
            var cover = new Border { Background = fill, BorderBrush = line, BorderThickness = new(1), IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            var inside = card.Child as Panel;
            inside?.Children.Add(cover);
            card.RenderTransform = move; card.ZIndex = 5; card.Opacity = 1;
            Motion.Run(card, 480, t =>
            {
                move.X = way.X * (1 - t); move.Y = way.Y * (1 - t);
                var seen = new Rect(0, 0, start.Width + (size.Width - start.Width) * t, start.Height + (size.Height - start.Height) * t);
                card.Clip = t >= 1 ? null : Motion.Between(seen, seen, 12 + (card.CornerRadius.TopLeft - 12) * t, 12 + (card.CornerRadius.TopLeft - 12) * t, 0);
                cover.Width = seen.Width; cover.Height = seen.Height; cover.CornerRadius = new(12 + 10 * t);
                cover.Opacity = Math.Clamp(1 - t * 1.25, 0, 1);
            }, () => { card.RenderTransform = null; card.Clip = null; card.ZIndex = 0; inside?.Children.Remove(cover); });
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    // ---- the journey --------------------------------------------------------------------------------------------------

    List<JourneyMap.Stop> Journey() => _books.Where(b => BookCategories.Of(b.Id) != BookCategory.Other).OrderBy(b => b.Order).Select(b =>
    {
        var done = ReadCount(b);
        return new JourneyMap.Stop(b.Id, b.CommonName, BookData.ShortName(b.Id, MainWindow.BookNameLanguage) ?? b.CommonName, MainWindow.BookColorAt(_books, b.Id),
            b.NumberOfChapters == 0 ? 0 : (double)done / b.NumberOfChapters, done, b.NumberOfChapters, BookCategories.IsOldTestament(BookCategories.Of(b.Id)));
    }).ToList();

    /// <summary>On the page of all books: the way through the Bible in one line; a click opens the map.</summary>
    void BuildJourneyCard(StackPanel panel)
    {
        var stops = Journey();
        if (stops.Count < 2) return;
        var phone = AppPlatform.IsMobile;
        var kind = Themed(new TextBlock { Text = L("Lesereise").ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.SemiBold, LetterSpacing = 1.6 }, TextBlock.ForegroundProperty, "BsAccent");
        var count = Caption(L("{0} von {1} Büchern gelesen", stops.Count(s => s.Read >= 1), stops.Count));
        var head = new DockPanel { Children = { count, kind } };
        DockPanel.SetDock(count, Dock.Right);
        var rest = Res("BsMuted") is ISolidColorBrush m ? m.Color : Avalonia.Media.Colors.Gray;
        var card = new PressCard
        {
            Act = OpenJourney, CornerRadius = new(phone ? 18 : 22), BorderThickness = new(1), Cursor = new Cursor(StandardCursorType.Hand), Margin = new(0, phone ? 8 : 12, 0, 0), Padding = phone ? new(18, 14) : new(28, 18),
            Child = new StackPanel { Spacing = 8, Children = { head, new JourneyLine(stops, rest) } },
        };
        Themed(card, Border.BackgroundProperty, "BsSurface"); Themed(card, Border.BorderBrushProperty, "BsSeparator"); PhoneShadow.Bind(card, this.GetResourceObservable("BsCardShadow"));
        ToolTip.SetTip(card, L("Karte aller Bücher öffnen"));
        card.OnPress((_, e) => { if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) OpenJourney(); });
        panel.Children.Add(card);
    }

    /// <summary>Opens the view of a card of "Entdecken", named as in <see cref="HomeLayout"/>.</summary>
    public Action<string>? Discover;
    public Func<BibleArt.Data>? ArtOf;

    /// <summary>Opens the map of all books.</summary>
    public void OpenJourney() { _journey = true; Show(_books, _read); }

    void BuildJourney(StackPanel panel, bool fresh)
    {
        _hero = _dailyCard = null; _dailyWords = null;
        var stops = Journey();
        var total = stops.Sum(s => s.Chapters); var read = stops.Sum(s => s.Done);
        var back = new Button { Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(-8, 0, 0, 10), Content = L("←  Alle Bücher") };
        back.Click += (_, _) => { _journey = false; Show(_books, _read); };
        panel.Children.Add(back);
        panel.Children.Add(Heading(L("Lesereise"), AppPlatform.IsMobile ? 34 : 50));
        panel.Children.Add(Caption(L("{0} von {1} Büchern gelesen", stops.Count(s => s.Read >= 1), stops.Count) + (AppPlatform.IsMobile ? "\n" : " · ") + L("{0} von {1} Kapiteln gelesen · {2} %", read, total, total == 0 ? 0 : 100 * read / total), 13));
        panel.Children.Add(Caption(L("Jedes gelesene Kapitel bringt Licht auf die Karte."), 13));
        var map = new JourneyMap();
        map.Show(stops, Resume?.Book, fresh);
        map.Chosen += id => Show(_books, _read, id);
        var frame = new Border { CornerRadius = new(AppPlatform.IsMobile ? 18 : 22), BorderThickness = new(1), ClipToBounds = true, Margin = new(0, 14, 0, 0), Child = map };
        Themed(frame, Border.BorderBrushProperty, "BsSeparator"); PhoneShadow.Bind(frame, this.GetResourceObservable("BsCardShadow"));
        panel.Children.Add(frame);
    }
}
