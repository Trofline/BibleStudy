using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;

namespace BibleStudy.App;

/// <summary>
/// Language, translation, book and chapter are chosen from fixed-size grids (everything at a glance) instead of scrolling dropdown lists.
/// The hidden combo boxes still hold the data, so the rest of the program does not change.
/// </summary>
public partial class MainWindow
{
    /// <summary>Smooth color along the order of the books: gold → orange → rose → violet → blue → teal → green.</summary>
    internal static Color BookGradient(double t)
    {
        (double T, Color C)[] stops =
        [
            (0.00, Color.Parse("#E7C45A")), (0.18, Color.Parse("#EC9A4E")), (0.34, Color.Parse("#E4687E")), (0.48, Color.Parse("#C26ED1")),
            (0.62, Color.Parse("#7A86EE")), (0.74, Color.Parse("#4FA6E8")), (0.86, Color.Parse("#3CBFB4")), (1.00, Color.Parse("#66C47A")),
        ];
        t = Math.Clamp(t, 0, 1);
        for (var i = 1; i < stops.Length; i++)
            if (t <= stops[i].T)
            {
                var k = (t - stops[i - 1].T) / (stops[i].T - stops[i - 1].T);
                Color a = stops[i - 1].C, b = stops[i].C;
                return Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
            }
        return stops[^1].C;
    }

    internal static Color BookColorAt(IReadOnlyList<BookInfo> books, string id)
    {
        var i = books.ToList().FindIndex(b => b.Id == id);
        return BookGradient(books.Count <= 1 || i < 0 ? 0 : (double)i / (books.Count - 1));
    }

    void InitPickers()
    {
        LangBtn.Click += (_, _) => ShowLanguagePicker();
        TransBtn.Click += (_, _) => ShowTranslationPicker();
        BookBtn.Click += (_, _) => ShowBookPicker();
        FocusBookBtn.Click += (_, _) => ShowBookPicker(FocusBookBtn, FocusChapterBtn);
        FocusChapterBtn.Click += (_, _) => ShowChapterPicker(FocusChapterBtn);
        FocusPrevBtn.Click += (_, _) => PrevBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        FocusNextBtn.Click += (_, _) => NextBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        ChapterBtn.Click += (_, _) => ShowChapterPicker();
        LanguageBox.SelectionChanged += (_, _) => UpdatePickerLabels();
        TranslationBox.SelectionChanged += (_, _) => UpdatePickerLabels();
        BookBox.SelectionChanged += (_, _) => UpdatePickerLabels();
        ChapterBox.ValueChanged += (_, _) => UpdatePickerLabels();
        UpdatePickerLabels();
        InitTranslationFavorites();
        InitHomeSettings();
    }

    static Control PickerLabel(string text, Control? lead = null)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children =
            {
                new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 150, VerticalAlignment = VerticalAlignment.Center },
                new Icon { Data = Geometry.Parse("M6 9l6 6 6-6"), IconSize = 14, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        if (lead is not null) row.Children.Insert(0, lead);
        return row;
    }

    void UpdatePickerLabels()
    {
        LangBtn.Content = LanguageBox.SelectedItem is string lang ? PickerLabel(LangLabel(lang)) : PickerLabel(L("Sprache"));
        TransBtn.Content = PickerLabel(TranslationBox.SelectedItem is TranslationInfo t ? t.ShortName : L("Übersetzung"));
        BookBtn.Content = PickerLabel(BookBox.SelectedItem is BookInfo b ? b.CommonName : L("Buch"));
        ChapterBtn.Content = PickerLabel(((int)(ChapterBox.Value ?? 1)).ToString());
        FocusBookBtn.Content = BookBox.SelectedItem is BookInfo fb ? fb.CommonName : L("Buch");
        FocusChapterBtn.Content = ((int)(ChapterBox.Value ?? 1)).ToString();
    }

    readonly Dictionary<string, string> _langLabels = [];

    /// <summary>
    /// The name of a language as its speakers write it ("Deutsch", "Español", "Русский"); the list of translations gives only the English one.
    /// A language .NET does not know keeps its English name.
    /// </summary>
    string LangLabel(string english)
    {
        if (_langLabels.TryGetValue(english, out var known)) return known;
        var code = _all.FirstOrDefault(t => t.LanguageName == english)?.Language ?? "";
        string label = english;
        try
        {
            var c = System.Globalization.CultureInfo.GetCultures(System.Globalization.CultureTypes.NeutralCultures)
                .FirstOrDefault(x => x.ThreeLetterISOLanguageName == code || x.Name == code);
            if (c is { NativeName.Length: > 0 } && c.Name != "" && !c.NativeName.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase))
                label = char.ToUpper(c.NativeName[0], c) + c.NativeName[1..];
        }
        catch (System.Globalization.CultureNotFoundException) { }
        if (code != "") _langLabels[english] = label;   // before the list is loaded nothing is known yet
        return label;
    }

    /// <summary>A width made for a desktop, kept inside the screen of a phone (the grids wrap, so a narrower one only has fewer tiles in a row).</summary>
    double PW(double desktop) => _phone ? Math.Min(desktop, Math.Max(240, Bounds.Width - 56)) : desktop;

    /// <summary>On a phone the filter field of a picker takes the focus (and brings up the keyboard) only when it is tapped, not when the picker opens.</summary>
    void TapToType(TextBox box)
    {
        if (!_phone) return;
        box.Focusable = false;
        box.AddHandler(PointerReleasedEvent, (_, _) => { box.Focusable = true; box.Focus(); }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>
    /// Fills a long list of tiles: what fits into the first view at once, the rest in small portions after the menu is open. Building
    /// hundreds of tiles before the first frame held a menu back for up to two seconds; nobody sees the tiles far down that early.
    /// </summary>
    static void AddLazily(Panel target, List<Func<Control>> makers, Func<bool> alive, int first = 40, int step = 60)
    {
        foreach (var m in makers.Take(first)) target.Children.Add(m());
        void Next(int at)
        {
            if (!alive()) return;
            foreach (var m in makers.Skip(at).Take(step)) target.Children.Add(m());
            if (at + step < makers.Count) Avalonia.Threading.Dispatcher.UIThread.Post(() => Next(at + step), Avalonia.Threading.DispatcherPriority.Background);
        }
        if (makers.Count > first) Avalonia.Threading.Dispatcher.UIThread.Post(() => Next(first), Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>The card of a picker drops in from its button (see <see cref="Dropping"/>).</summary>
    Flyout NewPickerFlyout(Control content) => Dropping(new Flyout { Content = content, Placement = PlacementMode.BottomEdgeAlignedLeft });

    Button PickerTile(string text, bool selected, Action pick, double width, Color? underline = null, double height = 40, string? tip = null, Control? lead = null)
    {
        Control label = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, FontWeight = selected ? FontWeight.Bold : FontWeight.Medium };
        if (lead is not null) label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, Children = { lead, label } };
        var b = new Button
        {
            Content = label,
            Width = width, Height = height, Margin = new(0, 0, 6, 6), Padding = new(4, 0), CornerRadius = new(10),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Background = selected ? Res("BsAccentSoft") : Res("BsSurface2"), Foreground = selected ? Res("BsAccent") : Res("BsText"),
            BorderThickness = underline is null ? new(0) : new(0, 0, 0, 3), BorderBrush = underline is Color c ? new SolidColorBrush(c) : null,
        };
        b.Classes.Add("ghost");
        if (tip is not null) ToolTip.SetTip(b, tip);
        b.Click += (_, _) => pick();
        return b;
    }

    TextBlock PickerHeading(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold, FontSize = 15, Margin = new(0, 4, 0, 8) };

    // ---- books --------------------------------------------------------------------------------------------------------

    /// <summary>The main book button: choosing a book opens the chapters of that book right away (one click less).</summary>
    void ShowBookPicker(Control? bookAnchor = null, Control? chapterAnchor = null) => ShowBookPicker(bookAnchor ?? BookBtn, (BookBox.SelectedItem as BookInfo)?.Id, book =>
    {
        var sameBook = (BookBox.SelectedItem as BookInfo)?.Id == book.Id;
        var chapter = sameBook ? (int)(ChapterBox.Value ?? 1) : 1;
        // a book with several chapters is only entered once a chapter is chosen: picking the book alone must not jump to chapter 1 (that would replace the most recent place)
        if (book.NumberOfChapters > 1) ShowChapterPicker(chapterAnchor ?? ChapterBtn, book, chapter, c => { if (sameBook) ChapterBox.Value = c; else _ = GoToAsync(book.Id, c); });
        else BookBox.SelectedItem = book;
    }, goTo: p => _ = GoToAsync(p.Book, p.Chapter, p.FromVerse));

    /// <summary>Book grid under any button. <paramref name="reset"/> adds a first tile (for a column that may follow the main text again).</summary>
    /// <paramref name="goTo"/>: a whole passage typed into the filter („Joh 3,16“, „John 3:16“, „Röm 8“) is offered as the first tile and
    /// Enter opens it. On a phone this picker (a tap on the title) is the way to a passage, and „Joh 3,16“ only filtered the books to none.
    void ShowBookPicker(Control anchor, string? current, Action<BookInfo> pick, (string Label, Action Do)? reset = null, Action<PassageRef>? goTo = null)
    {
        if (_books.Count == 0) return;
        Flyout? flyout = null;
        void Choose(BookInfo book) { flyout!.Hide(); Avalonia.Threading.Dispatcher.UIThread.Post(() => pick(book)); }
        var search = new TextBox { PlaceholderText = goTo is null ? L("Tippen zum Filtern, z. B. „Joh“ + Enter") : L("Buch oder Stelle, z. B. „Joh“ oder „Joh 3,16“"), Margin = new(0, 0, 0, 6) };
        TapToType(search);
        var tiles = new StackPanel();
        List<BookInfo> shown = [];
        PassageRef? passage = null;
        void Fill()
        {
            tiles.Children.Clear(); shown.Clear();
            var q = SearchQuery.Fold(search.Text?.Trim() ?? "", true).Replace(" ", "").Replace(".", "");
            passage = goTo is not null && PassageParser.Parse(search.Text ?? "", out var single) is [var one] && single && _books.Any(b => b.Id == one.Book) ? one : null;
            if (passage is { } p)
            {
                var label = BookName(p.Book) + " " + p.Chapter + (p.FromVerse is int f ? "," + f + (p.ToVerse is int t && t != f ? "–" + t : "") : "");
                var open = new Button { Content = L("Öffnen: {0}", label), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 44, Margin = new(0, 0, 0, 8) };
                open.Click += (_, _) => GoPassage();
                tiles.Children.Add(open);
            }
            bool Match(BookInfo b) => passage is { } pp ? b.Id == pp.Book : q.Length == 0 || SearchQuery.Fold(b.CommonName + ShortBook(b) + b.Id, true).Replace(" ", "").Replace(".", "").Contains(q);
            foreach (var (title, pred) in new (string, Func<BookInfo, bool>)[]
            {
                (L("Altes Testament"), b => BookCategories.IsOldTestament(BookCategories.Of(b.Id))),
                (L("Neues Testament"), b => BookCategories.IsNewTestament(BookCategories.Of(b.Id))),
                (L("Weitere Bücher"), b => BookCategories.Of(b.Id) == BookCategory.Other),
            })
            {
                var list = _books.Where(pred).Where(Match).OrderBy(b => b.Order).ToList();
                if (list.Count == 0) continue;
                tiles.Children.Add(PickerHeading(title));
                var wrap = new WrapPanel();
                foreach (var b in list)
                {
                    var book = b; shown.Add(b);
                    wrap.Children.Add(PickerTile(ShortBook(b), b.Id == current || (q.Length > 0 && shown.Count == 1), () => Choose(book), 90, BookColorAt(_books, b.Id), 42, b.CommonName));
                }
                tiles.Children.Add(wrap);
            }
        }
        search.TextChanged += (_, _) => Fill();
        void GoPassage() { if (passage is not { } p) return; flyout!.Hide(); Avalonia.Threading.Dispatcher.UIThread.Post(() => goTo!(p)); }
        search.KeyDown += (_, e) =>
        {
            if (e.Key != Avalonia.Input.Key.Enter) return;
            if (passage is not null) { e.Handled = true; GoPassage(); }
            else if (shown.Count > 0) { e.Handled = true; Choose(shown[0]); }
        };
        Fill();
        var panel = new StackPanel { Width = PW(640), Children = { search, tiles } };
        if (reset is { } r)
        {
            var back = new Button { Content = r.Label, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, 6) };
            back.Click += (_, _) => { flyout!.Hide(); r.Do(); };
            panel.Children.Insert(0, back);
        }
        flyout = NewPickerFlyout(new ScrollViewer { Content = panel, MaxHeight = Math.Max(300, Bounds.Height - 130), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        flyout.ShowAt(anchor);
        if (!_phone) search.Focus();   // a phone would pop up its keyboard over the list
    }

    // ---- chapters -----------------------------------------------------------------------------------------------------

    void ShowChapterPicker(Control? anchor = null)
    {
        if (BookBox.SelectedItem is BookInfo book) ShowChapterPicker(anchor ?? ChapterBtn, book, (int)(ChapterBox.Value ?? 1), c => ChapterBox.Value = c);
    }

    void ShowChapterPicker(Control anchor, BookInfo book, int current, Action<int> pick)
    {
        Flyout? flyout = null;
        var color = BookColorAt(_books, book.Id);
        var panel = new StackPanel { Width = PW(Math.Clamp(70 + Math.Ceiling(Math.Sqrt(book.NumberOfChapters)) * 56, 280, 620)) };   // a short book still has room for its heading
        panel.Children.Add(PickerHeading(L("{0} – Kapitel wählen", book.CommonName)));
        var number = new TextBox { PlaceholderText = L("Nummer tippen (1–{0}) + Enter", book.NumberOfChapters), Margin = new(0, 0, 0, 8) };
        TapToType(number);
        number.KeyDown += (_, e) =>
        {
            if (e.Key != Avalonia.Input.Key.Enter || !int.TryParse(number.Text, out var n)) return;
            e.Handled = true; flyout!.Hide(); pick(Math.Clamp(n, 1, book.NumberOfChapters));
        };
        panel.Children.Add(number);
        var wrap = new WrapPanel();
        for (var c = 1; c <= book.NumberOfChapters; c++)
        {
            var chapter = c;
            var read = _read.Contains((book.Id, c));
            var tile = PickerTile(c.ToString(), c == current, () => { flyout!.Hide(); pick(chapter); }, 50, read ? color : null, 40, read ? L("gelesen") : null);
            wrap.Children.Add(tile);
        }
        panel.Children.Add(wrap);
        flyout = NewPickerFlyout(new ScrollViewer { Content = panel, MaxHeight = Math.Max(300, Bounds.Height - 130), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        flyout.ShowAt(anchor);
        if (!_phone) number.Focus();
    }

    // ---- language -----------------------------------------------------------------------------------------------------

    void ShowLanguagePicker() => PickLanguage(Anchor(LangBtn), LanguageBox.SelectedItem as string, lang => LanguageBox.SelectedItem = lang);

    void PickLanguage(Control anchor, string? current, Action<string> pick)
    {
        var langs = (LanguageBox.ItemsSource as IEnumerable<string>)?.ToList() ?? _langs.ToList();
        if (langs.Count == 0) return;
        Flyout? flyout = null;
        var search = new TextBox { PlaceholderText = L("Sprache suchen …"), Margin = new(0, 0, 0, 10) };
        TapToType(search);
        var grid = new WrapPanel();
        var gen = 0;
        void Fill()
        {
            grid.Children.Clear();
            var makers = new List<Func<Control>>();
            var my = ++gen;
            var q = SearchQuery.Fold(search.Text?.Trim() ?? "", true);
            var common = new[] { "German", "English", "French", "Spanish", "Italian", "Latin", "Greek", "Hebrew" };
            foreach (var l in langs.OrderBy(l => q.Length == 0 && Array.IndexOf(common, l) is var i and >= 0 ? i : 99).ThenBy(LangLabel, StringComparer.Create(BibleStudy.Core.Loc.Culture, true)))
            {
                if (q.Length > 0 && !SearchQuery.Fold(l + " " + LangLabel(l), true).Contains(q)) continue;
                var lang = l;
                makers.Add(() => PickerTile(LangLabel(lang), lang == current, () => { flyout!.Hide(); pick(lang); }, 150, null, 38, LangLabel(lang) != lang ? lang : null));
            }
            AddLazily(grid, makers, () => my == gen);
        }
        search.TextChanged += (_, _) => Fill();
        Fill();
        var stack = new StackPanel { Width = PW(660), Children = { search, new ScrollViewer { Content = grid, Height = Math.Min(430, Math.Max(250, Bounds.Height - 230)), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } } };
        flyout = NewPickerFlyout(stack);
        flyout.ShowAt(anchor);
        if (!_phone) search.Focus();
    }

    // ---- translation --------------------------------------------------------------------------------------------------

    void ShowTranslationPicker(Control? anchor = null)
    {
        if (TranslationBox.ItemsSource is IEnumerable<TranslationInfo> list)
            PickTranslation(anchor ?? TransBtn, [.. list], (TranslationBox.SelectedItem as TranslationInfo)?.Id);
    }

    /// <param name="pick">What to do with the chosen translation; null = it becomes the main text.</param>
    /// <param name="language">A button above the list that leads to the translations of another language (for a parallel column, which has no language button of its own).</param>
    /// <param name="openAll">The long list is open from the start.</param>
    void PickTranslation(Control anchor, List<TranslationInfo> items, string? current, Action<TranslationInfo>? pick = null, (string Name, Action Change)? language = null, bool openAll = false)
    {
        Flyout? flyout = null;
        // the favourites first, as books on a shelf; the long list waits behind "All translations"
        var shelf = new WrapPanel { Width = PW(700) };
        StackPanel? all = null;
        var shelfHead = PickerHeading(L("Deine Übersetzungen"));
        var allBtn = new Button { HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 2, 0, 10), CornerRadius = new(10), Padding = new(12, 8) };
        var chevron = new Icon { Data = Geometry.Parse("M6 9l6 6 6-6"), IconSize = 14, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
        allBtn.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = L("Alle Übersetzungen ({0})", items.Count), VerticalAlignment = VerticalAlignment.Center }, chevron } };
        var hint = new TextBlock { Text = L("Tipp: Mit dem Stern heftest du die Übersetzungen, mit denen du arbeitest, oben als Bücher an."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Width = PW(692), Margin = new(2, 0, 0, 10) };
        void FillShelf()
        {
            shelf.Children.Clear();
            var favs = FavoriteTranslationList();
            shelf.IsVisible = shelfHead.IsVisible = allBtn.IsVisible = favs.Count > 0;
            hint.IsVisible = favs.Count == 0;
            foreach (var t in favs) shelf.Children.Add(ShelfBook(t, current, () => flyout!.Hide(), FillShelf, pick));
            FitWidth();
        }
        // the menu is as wide as the books on the shelf need (two books do not get a menu of 700 px); the list of all translations takes the full width
        Border? frame = null;
        void FitWidth()
        {
            var books = Math.Max(1, shelf.Children.Count) * ShelfSlot;
            var open = !shelf.IsVisible || all is { IsVisible: true };
            shelf.Width = Math.Min(PW(700), books);
            if (frame is not null) frame.Width = open ? PW(720) : Math.Min(PW(720), Math.Max(shelf.Width, 320) + 20);
        }
        var panel = new WrapPanel { Width = PW(700) };
        var query = "";
        var tiles = new List<Func<Control>>();
        foreach (var t in items) tiles.Add(() =>
        {
            var tr = t;
            var license = t.License.PublicDomain ? L("gemeinfrei") : t.License.Attribution switch { "required" => L("Namensnennung nötig"), "not-required" => L("ohne Namensnennung"), var a => a };
            var text = new StackPanel
            {
                Spacing = 1, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                // one line each, cut with "…" (the phone style lets the text of a button wrap: a long name took both lines and hid the second)
                Children = { new TextBlock { Text = t.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap }, new TextBlock { Text = $"{t.ShortName} · {Shorten(license, 40)}", Classes = { "caption" }, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap } },
            };
            // a small book beside the name: "Schlachter" alone does not say that it is a Bible
            var content = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 10, Children = { TranslationCover(t, 28, t.Id == current) } };
            Grid.SetColumn(text, 1);
            content.Children.Add(text);
            var b = new Button { Content = content, Width = PW(340), Height = 52, Margin = new(0, 0, 6, 6), Padding = new(8, 0, 76, 0), CornerRadius = new(10), HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = t.Id == current ? Res("BsAccentSoft") : Res("BsSurface2"), Foreground = Res("BsText") };
            b.Classes.Add("ghost");
            b.Click += (_, _) => { if (pick is null) TranslationBox.SelectedItem = tr; flyout!.Hide(); if (tr.Id != current) pick?.Invoke(tr); };
            var menu = new MenuFlyout();
            var rename = new MenuItem { Header = L("Umbenennen …") };
            rename.Click += (_, _) => { flyout!.Hide(); ShowRenameTranslation(tr); };
            menu.Items.Add(rename);
            if (_settings.TranslationAliases.ContainsKey(tr.Id))
            {
                var reset = new MenuItem { Header = L("Ursprünglichen Namen wiederherstellen") };
                reset.Click += async (_, _) => { flyout!.Hide(); _settings.TranslationAliases.Remove(tr.Id); _aliasRemoved.Add(tr.Id); SaveSettings(); await ReloadTranslationsAsync(TranslationId()); };
                menu.Items.Add(reset);
            }
            b.ContextFlyout = menu;
            b.Margin = new(0);
            var pen = new Button { Content = "✎", Classes = { "tool" }, Width = _phone ? 36 : 28, Height = _phone ? 36 : 28, Padding = new(0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 4, 4, 0) };
            ToolTip.SetTip(pen, L("Umbenennen …"));
            pen.Click += (_, _) => { flyout!.Hide(); ShowRenameTranslation(tr); };
            // the star puts the translation on the shelf above (or takes it off)
            var star = new Button { Classes = { "tool" }, FontSize = 17, Width = _phone ? 36 : 28, Height = _phone ? 36 : 28, Padding = new(0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 4, _phone ? 42 : 34, 0),
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
            void ShowStar()
            {
                var on = IsFavoriteTranslation(tr.Id);
                star.Content = on ? "★" : "☆";
                star.Foreground = on ? Res("BsAccent") : Res("BsMuted");
                ToolTip.SetTip(star, on ? L("Aus den Lieblingsübersetzungen nehmen") : L("Zu den Lieblingsübersetzungen"));
            }
            ShowStar();
            star.Click += (_, _) => { ToggleFavoriteTranslation(tr.Id); ShowStar(); FillShelf(); };
            var tile = new Grid { Width = PW(340), Height = 52, Margin = new(0, 0, 6, 6), Children = { b, star, pen }, Tag = SearchQuery.Fold($"{t.Name} {t.ShortName} {t.EnglishName}", true) };
            tile.IsVisible = query.Length == 0 || ((string)tile.Tag).Contains(query, StringComparison.Ordinal);
            return tile;
        });
        // the first tiles at once, the rest a moment later (a language with hundreds of translations held the menu back for seconds)
        AddLazily(panel, tiles, () => panel.IsVisible);
        // the hint belongs here (it used to stand under the books, where it meant nothing)
        var renameHint = new TextBlock { Text = L("Rechtsklick auf eine Übersetzung: eigenen Namen vergeben"), Classes = { "caption" }, Margin = new(2, 4, 0, 0), Width = PW(692), TextWrapping = TextWrapping.Wrap, IsVisible = !_phone };
        // a language with a hundred translations (English) needs a search, as the books and the languages have one
        var search = new TextBox { PlaceholderText = L("Übersetzung suchen …"), Margin = new(0, 0, 0, 10), Width = PW(692), HorizontalAlignment = HorizontalAlignment.Left };
        TapToType(search);
        search.TextChanged += (_, _) =>
        {
            var q = query = SearchQuery.Fold(search.Text?.Trim() ?? "", true);
            foreach (var c in panel.Children.OfType<Grid>()) c.IsVisible = q.Length == 0 || ((string)c.Tag!).Contains(q, StringComparison.Ordinal);
        };
        if (items.Count < 12) search.IsVisible = false;   // a handful of tiles is seen at a glance
        all = new StackPanel { Children = { search, panel, renameHint } };

        void SetAllOpen(bool open)
        {
            all.IsVisible = open;
            chevron.RenderTransform = open ? new RotateTransform(180) : null;
            if (open && all.IsVisible) AnimateIn(all, 0, 8);
            FitWidth();
        }
        allBtn.Click += (_, _) => SetAllOpen(!all.IsVisible);
        FillShelf();
        var hasShelf = shelf.Children.Count > 0;
        SetAllOpen(!hasShelf || openAll);
        if (hasShelf) Stagger(shelf.Children.OfType<Control>());

        var body = new StackPanel { Children = { shelfHead, shelf, allBtn, hint, all } };
        if (language is { } other)
        {
            var otherBtn = new Button { Classes = { "seg" }, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, 10), Content = PickerLabel(L("Sprache") + ": " + LangLabel(other.Name)) };
            otherBtn.Click += (_, _) => { flyout!.Hide(); other.Change(); };
            body.Children.Insert(0, otherBtn);
        }
        frame = new Border { Child = new ScrollViewer { Content = body, MaxHeight = Math.Max(300, Bounds.Height - 130), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
        FitWidth();
        flyout = NewPickerFlyout(frame);
        flyout.ShowAt(anchor);
        if (!hasShelf && search.IsVisible && !_phone) search.Focus();
    }
}
