using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;

namespace BibleStudy.App;

/// <summary>
/// Timeline of the Bible: the line to pull and zoom (<see cref="TimelineCanvas"/>) under a strip with all epochs, the same entries as a list, a search over
/// events, people and places, and a card that tells an entry: years, the Bible text, who and where, who lived at that time, a map. Part of the program.
/// </summary>
public sealed class TimelineView : UserControl
{
    /// <summary>Book id, chapter, verse.</summary>
    public event Action<string, int, int>? OpenVerse;
    public event Action? CloseRequested;

    /// <summary>The words of a passage (first and last verse) in the chosen translation; empty when it cannot be read.</summary>
    public Func<VerseRef, int, Task<string>>? TextProvider { get; set; }
    public Func<Task<WorldMap>>? MapProvider { get; set; }
    /// <summary>Whole and short name of a book.</summary>
    public Func<string, string>? BookName { get; set; }
    public Func<string, string>? BookShort { get; set; }

    readonly Timeline _line = Timeline.Load();
    readonly TimelineCanvas _canvas;
    readonly TimelineStrip _strip;
    readonly Grid _bar = new() { ColumnDefinitions = new("Auto,*,Auto") };
    readonly TextBox _search = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _foundRows = new() { Spacing = 1 };
    readonly Border _found;
    readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new(16, 0, 16, 0) };
    readonly Button _here = new() { Classes = { "softpill" }, IsVisible = false }, _only = new() { Classes = { "softpill", "on" }, IsVisible = false };
    readonly Button _lineBtn = new() { Classes = { "seg", "active" }, Content = L("Zeitstrahl") }, _listBtn = new() { Classes = { "seg" }, Content = L("Liste") };
    readonly Button _play, _out, _in, _all;
    readonly TextBlock _playWord = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Icon _playIcon = new() { IconSize = 15 };
    readonly ListBox _list = new() { IsVisible = false, Background = Brushes.Transparent };
    readonly Room _stage = new();
    readonly TextBlock _note = new() { FontSize = 11, Margin = new(16, 5, 16, 7), TextTrimming = TextTrimming.CharacterEllipsis };
    readonly Button _back;

    // the card
    readonly Border _card = new() { CornerRadius = new(18), BorderThickness = new(1), IsVisible = false, ClipToBounds = true };
    readonly ScrollViewer _cardScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    readonly TextBlock _kind = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _told = new() { Spacing = 14, Margin = new(18, 2, 18, 18) };
    readonly Button _before, _after;
    MapCanvas? _map; WorldMap? _world;

    (string Book, int Chapter) _chapter;
    TimelineItem? _item;
    (string Id, bool Person, string Name)? _filter;
    bool _opened;
    int _turn;          // a newer text or map makes an older answer worthless
    bool _wide = true, _besideIt = true;

    /// <summary>Takes the room it is given and asks for none: the room the card leaves to the line is reckoned from its size, and must not hold that size up when the window gets lower (a phone being turned).</summary>
    sealed class Room : Grid { protected override Size MeasureOverride(Size available) { base.MeasureOverride(available); return default; } }

    const string PlayPath = "M7 5l12 7-12 7z", PausePath = "M8 5v14 M16 5v14";

    static Button IconButton(string path, string tip, double size = 34)
    {
        var b = new Button { Classes = { "ghost" }, Width = size, Height = size, Padding = default, VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center, Content = new Icon { Data = Geometry.Parse(path), IconSize = 16 } };
        ToolTip.SetTip(b, tip); Avalonia.Automation.AutomationProperties.SetName(b, tip);
        return b;
    }

    T Muted<T>(T c) where T : TextBlock { c.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted")); return c; }

    public TimelineView()
    {
        _canvas = new TimelineCanvas(_line); _strip = new TimelineStrip(_line, _canvas) { Margin = new(16, 0, 16, 8) };
        _back = new Button { Content = L("← Zum Text"), VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 10, 0) };
        _back.Click += (_, _) => CloseRequested?.Invoke();

        // on a phone the buttons are taller than their words
        Styles.Add(new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.OfType<Button>(x)) { Setters = { new Avalonia.Styling.Setter(VerticalContentAlignmentProperty, VerticalAlignment.Center) } });

        // ---- the bar
        _search.PlaceholderText = L("Ereignis, Person oder Ort suchen …");
        _search.TextChanged += (_, _) => Find();
        _search.GotFocus += (_, _) => Find();
        _search.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { _search.Text = ""; _canvas.Focus(); e.Handled = true; }
            else if (e.Key == Key.Enter && _foundRows.Children.OfType<Button>().FirstOrDefault() is { } first) { first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); e.Handled = true; }
        };
        _lineBtn.Click += (_, _) => ShowList(false); _listBtn.Click += (_, _) => ShowList(true);
        var views = new Border { Classes = { "segtrack" }, VerticalAlignment = VerticalAlignment.Center, Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _lineBtn, _listBtn } } };
        _play = new Button { Classes = { "ghost" }, Padding = new(10, 6), VerticalAlignment = VerticalAlignment.Center, Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { _playIcon, _playWord } } };
        ToolTip.SetTip(_play, L("Reist von selbst durch die Geschichte der Bibel, von Ereignis zu Ereignis"));
        _play.Click += (_, _) => { if (_playing) StopPlaying(); else _ = PlayAsync(); };
        _out = IconButton("M5 12h14", L("Verkleinern")); _in = IconButton("M5 12h14 M12 5v14", L("Vergrößern")); _all = IconButton("M4 12h16 M4 12l4-4 M4 12l4 4 M20 12l-4-4 M20 12l-4 4", L("Die ganze Bibel zeigen"));
        _out.Click += (_, _) => { StopPlaying(); _canvas.ZoomBy(1 / 1.9); }; _in.Click += (_, _) => { StopPlaying(); _canvas.ZoomBy(1.9); }; _all.Click += (_, _) => { StopPlaying(); _canvas.ShowAll(); };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new(10, 0, 0, 0), Children = { views, _play, _out, _in, _all } };
        Grid.SetColumn(_search, 1); Grid.SetColumn(right, 2);
        _bar.Children.Add(_back); _bar.Children.Add(_search); _bar.Children.Add(right);
        _bar.Margin = new(16, 10, 16, 8);

        // ---- the row of chips: this chapter, what is filtered, and the colors of the bars, which are switches too
        _here.Click += (_, _) => { if (_here.Tag is TimelineItem i) Pick(i); };
        _only.Click += (_, _) => Filter(null);
        ToolTip.SetTip(_only, L("Wieder alles zeigen"));
        _chips.Children.Add(_only); _chips.Children.Add(_here);
        foreach (var (kind, name) in new[] { (TimelineKind.Life, L("Leben")), (TimelineKind.Judge, L("Richter")), (TimelineKind.Judah, L("Könige von Juda")), (TimelineKind.Israel, L("Könige von Israel")), (TimelineKind.Prophet, L("Propheten")), (TimelineKind.Period, L("Zeiträume")) })
        {
            var chip = new Button { Classes = { "ghost" }, Padding = new(8, 4), FontSize = 12.5, Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = {
                new Border { Width = 10, Height = 10, CornerRadius = new(3), Background = new ImmutableSolidColorBrush(TimelineLook.Kind(kind)), VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center } } } };
            ToolTip.SetTip(chip, L("Ein- und ausblenden"));
            chip.Click += (_, _) => { _canvas.Hide(kind, !_canvas.IsHidden(kind)); chip.Opacity = _canvas.IsHidden(kind) ? 0.4 : 1; if (_list.IsVisible) FillList(); };
            _chips.Children.Add(chip);
        }
        var chipRow = new ScrollViewer { Content = _chips, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new(0, 0, 0, 8) };

        // ---- the card
        var close = IconButton("M18 6L6 18 M6 6l12 12", L("Schließen")); close.Click += (_, _) => Close();
        _before = IconButton("M15 6l-6 6 6 6", L("Vorheriges Ereignis (←)")); _after = IconButton("M9 6l6 6-6 6", L("Nächstes Ereignis (→)"));
        _before.Click += (_, _) => { StopPlaying(); Step(-1); }; _after.Click += (_, _) => { StopPlaying(); Step(1); };
        var head = new Grid { ColumnDefinitions = new("*,Auto,Auto,Auto"), Margin = new(18, 10, 8, 2), Children = { _kind, _before, _after, close } };
        Grid.SetColumn(_before, 1); Grid.SetColumn(_after, 2); Grid.SetColumn(close, 3);
        _cardScroll.Content = _told;
        var inside = new DockPanel(); DockPanel.SetDock(head, Dock.Top); inside.Children.Add(head); inside.Children.Add(_cardScroll);
        _card.Child = inside;
        _card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface")); _card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder")); _card.Bind(Border.BoxShadowProperty, this.GetResourceObservable("BsLiftShadow"));

        _found = new Border { CornerRadius = new(14), BorderThickness = new(1), Padding = new(6), IsVisible = false, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, MaxHeight = 420,
            Child = new ScrollViewer { Content = _foundRows, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
        _found.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface")); _found.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder")); _found.Bind(Border.BoxShadowProperty, this.GetResourceObservable("BsLiftShadow"));

        _list.ItemTemplate = new FuncDataTemplate<object>((row, _) => Row(row));
        _list.SelectionChanged += (_, _) => { if (_filling) return; if (_list.SelectedItem is TimelineItem i) { StopPlaying(); Tell(i); } else if (_list.SelectedItem is not null) _list.SelectedItem = null; };

        _canvas.Tapped += item => { StopPlaying(); HideFound(); if (item is null) Close(); else Tell(item); };
        _canvas.Touched += () => { StopPlaying(); HideFound(); };
        _strip.Picked += e => { StopPlaying(); if (_list.IsVisible) ScrollList(e); else _canvas.ShowEpoch(e); };
        _stage.Children.Add(_canvas); _stage.Children.Add(_list); _stage.Children.Add(_card);

        Muted(_note);
        var middle = new DockPanel();
        foreach (var c in new Control[] { chipRow, _strip }) { DockPanel.SetDock(c, Dock.Top); middle.Children.Add(c); }
        DockPanel.SetDock(_note, Dock.Bottom); middle.Children.Add(_note); middle.Children.Add(_stage);
        var dock = new DockPanel(); DockPanel.SetDock(_bar, Dock.Top); dock.Children.Add(_bar); dock.Children.Add(new Grid { Children = { middle, _found } });
        Content = dock;
        _stage.SizeChanged += (_, _) => Fit();
        PlayLook();
        ActualThemeVariantChanged += (_, _) => { if (_item is not null) Tell(_item); if (_list.IsVisible) FillList(); };   // some colors are mixed for the theme
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && !IsVisible) StopPlaying(); };
    }

    /// <summary>Shows the timeline; the chapter being read offers its event.</summary>
    public void Open(string book, int chapter)
    {
        _chapter = (book, chapter);
        var here = _line.Items.Where(i => i.IsEvent && i.Passages.Any(p => p.Ref.Book == book && p.Ref.Chapter == chapter)).OrderBy(i => i.Weight).ThenBy(i => i.Passages.Min(p => p.Ref.Book == book && p.Ref.Chapter == chapter ? p.Ref.Verse : 999)).FirstOrDefault();
        _here.IsVisible = here is not null; _here.Tag = here;
        if (here is not null) _here.Content = $"{Short(book)} {chapter}: {here.Name}";
        if (_item is not null) Tell(_item);   // the translation may be another one now
        var first = !_opened; _opened = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _canvas.Focus();
            // a phone sees only a piece of the line: at first the one that is being read
            if (first && _canvas.Compact && here is not null) _canvas.LookAt(here);
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    string Short(string book) => BookShort?.Invoke(book) ?? book;
    string Whole(VerseRef r, int end) => $"{BookName?.Invoke(r.Book) ?? r.Book} {Loc.Place(r.Chapter, r.Verse)}" + (end > r.Verse ? $"–{end}" : "");

    // ---- wide and narrow ----------------------------------------------------------------------------------------------

    protected override Size MeasureOverride(Size available)
    {
        // before the first picture, so that nothing jumps when it stands
        if (double.IsFinite(available.Width) && available.Width > 0) Shape(available.Width);
        return base.MeasureOverride(available);
    }

    double _shaped = -1;
    void Shape(double width)
    {
        if (Math.Abs(width - _shaped) < 0.5) return;
        _shaped = width; _wide = width >= 900;
        var phone = width < 640;
        _canvas.Compact = phone;
        _back.Content = phone ? "←" : L("← Zum Text"); ToolTip.SetTip(_back, phone ? L("← Zum Text") : null);
        _playWord.IsVisible = width >= 1100; _out.IsVisible = _in.IsVisible = _all.IsVisible = !phone;
        _search.HorizontalAlignment = _wide ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        if (_wide) _search.Width = 320; else _search.ClearValue(WidthProperty);
        _strip.Height = phone ? 14 : 34; _search.PlaceholderText = phone ? L("Suchen …") : L("Ereignis, Person oder Ort suchen …");
        _strip.Margin = new(phone ? 10 : 16, 0, phone ? 10 : 16, 8); _bar.Margin = phone ? new(10, 8, 10, 8) : new(16, 10, 16, 8); _chips.Margin = new(phone ? 10 : 16, 0);
        _note.Text = phone ? Timeline.Attribution : L("Ziehen bewegt, das Mausrad zoomt, ein Klick zeigt Einzelheiten.") + "  ·  " + Timeline.Attribution;
        ToolTip.SetTip(_note, Timeline.Attribution);
    }

    void Fit()
    {
        var (w, h) = (_stage.Bounds.Width, _stage.Bounds.Height); if (w < 20) return;
        // beside the line where there is width for it, also on a phone held sideways, which has no height for a sheet below
        _besideIt = w >= 900 || w >= 600 && h < 420; var beside = Math.Min(392, Math.Round(w * 0.46));
        if (_besideIt)
        {
            _card.HorizontalAlignment = HorizontalAlignment.Right; _card.VerticalAlignment = VerticalAlignment.Stretch; _card.Width = beside; _card.Height = double.NaN; _card.Margin = new(0, 6, 16, 8); _card.CornerRadius = new(18); _card.BorderThickness = new(1);
        }
        else
        {
            _card.HorizontalAlignment = HorizontalAlignment.Stretch; _card.VerticalAlignment = VerticalAlignment.Bottom; _card.Width = double.NaN; _card.Height = Math.Round(h * 0.5); _card.Margin = default; _card.CornerRadius = new(18, 18, 0, 0); _card.BorderThickness = new(0, 1, 0, 0);
        }
        // the card takes room, it does not cover the line
        var room = !_card.IsVisible ? default : _besideIt ? new Thickness(0, 0, beside + 28, 0) : new Thickness(0, 0, 0, Math.Round(h * 0.5));
        _canvas.Margin = room; _list.Margin = room;
    }

    // ---- an entry -----------------------------------------------------------------------------------------------------

    static string KindName(TimelineItem i) => i.Kind switch
    {
        TimelineKind.Life => L("Leben"), TimelineKind.Judge => L("Richter in Israel"), TimelineKind.United => L("König über ganz Israel"), TimelineKind.Judah => L("König von Juda"), TimelineKind.Israel => L("König von Israel"),
        TimelineKind.Prophet => L("Prophet"), TimelineKind.Period => L("Zeitraum"), _ => "",
    };

    Color HueOf(TimelineItem i) => i.IsEvent ? TimelineLook.Epoch(_line.EpochAt(i.At).Id) : TimelineLook.Kind(i.Kind);

    static string YearsOf(TimelineItem i)
    {
        if (i.IsEvent) return L("um {0}", Timeline.YearText(i.Year));
        var span = $"{Timeline.YearText(i.Year)} – {Timeline.YearText(i.Year + i.Years)}";
        return i.Years <= 0 ? L("um {0}", Timeline.YearText(i.Year)) : span + " · " + (i.Years == 1 ? L("1 Jahr") : L("{0} Jahre", i.Years));
    }

    /// <summary>From the search, a chip, the arrows: the line travels there and the card opens.</summary>
    void Pick(TimelineItem item)
    {
        HideFound(); Tell(item);
        if (_list.IsVisible) { _filling = true; _list.SelectedItem = item; _filling = false; _list.ScrollIntoView(item); }
        // where the card has just taken its room, the line has its new width only after the next layout
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _canvas.GoTo(item, item.Weight switch { 1 => 11, 2 => 16, 3 => 28, _ => 54 }), Avalonia.Threading.DispatcherPriority.Loaded);
    }

    void Close()
    {
        if (!_card.IsVisible) return;
        _card.IsVisible = false; _item = null; _turn++; _canvas.Choose(null);
        _filling = true; _list.SelectedItem = null; _filling = false;
        Fit();
    }

    TextBlock Title(string text) => Muted(new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new(0, 0, 0, 6) });

    static WrapPanel Wrap(IEnumerable<Control> items) { var p = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 }; p.Children.AddRange(items); return p; }

    /// <summary>Writes the card.</summary>
    void Tell(TimelineItem item)
    {
        var turn = ++_turn; var fresh = !_card.IsVisible; _item = item;
        _canvas.Choose(item);
        var hue = HueOf(item); var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        _kind.Text = item.IsEvent ? _line.EpochAt(item.At).Name : KindName(item);
        _kind.Foreground = new ImmutableSolidColorBrush(TimelineLook.Mix(hue, dark ? Colors.White : Colors.Black, 0.25));
        _told.Children.Clear();
        var name = new TextBlock { Text = item.Name, FontSize = 23, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, FontFamily = (FontFamily)Application.Current!.FindResource("UiSerif")! };
        _told.Children.Add(new StackPanel { Spacing = 3, Children = { name, Muted(new TextBlock { Text = YearsOf(item), FontSize = 13.5, TextWrapping = TextWrapping.Wrap }) } });

        // the passages, the first with its words
        var words = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 15, LineHeight = 23, FontFamily = (FontFamily)Application.Current!.FindResource("UiSerif")!, IsVisible = false };
        var where = Muted(new TextBlock { FontSize = 12, Margin = new(0, 8, 0, 0) });
        var open = new Button { Classes = { "primary" }, Content = L("Im Text öffnen"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 10, 0, 0) };
        var quote = new Border { BorderThickness = new(3, 0, 0, 0), BorderBrush = new ImmutableSolidColorBrush(hue), Padding = new(12, 0, 0, 0), Child = new StackPanel { Children = { words, where } } };
        var chips = new List<Button>(); var shown = item.Passages[0]; var asked = 0;
        async void Read(TimelinePassage p, Button? chip)
        {
            shown = p; var mine = ++asked;
            foreach (var c in chips) c.Classes.Set("on", c == chip);
            where.Text = Whole(p.Ref, p.End);
            var text = "";
            try { if (TextProvider is not null) text = await TextProvider(p.Ref, Math.Min(p.End, p.Ref.Verse + 3)); } catch (Exception) { /* offline and not on the disk: the reference alone */ }
            if (turn != _turn || mine != asked) return;
            words.Text = text.Length > 420 ? text[..(text.LastIndexOf(' ', 420) is > 0 and var cut ? cut : 420)] + " …" : text.Length > 0 && p.End > p.Ref.Verse + 3 ? text + " …" : text;
            words.IsVisible = text.Length > 0;
        }
        open.Click += (_, _) => OpenVerse?.Invoke(shown.Ref.Book, shown.Ref.Chapter, shown.Ref.Verse);
        var passages = new StackPanel { Children = { quote, open } };
        if (item.Passages.Count > 1)
        {
            foreach (var p in item.Passages)
            {
                var chip = new Button { Classes = { "softpill" }, Content = $"{Short(p.Ref.Book)} {Loc.Place(p.Ref.Chapter, p.Ref.Verse)}" };
                chip.Click += (_, _) => { StopPlaying(); Read(p, chip); };
                chips.Add(chip);
            }
            passages.Children.Insert(0, new Border { Child = Some(chips, 6), Margin = new(0, 0, 0, 10) });
        }
        _told.Children.Add(passages);
        Read(item.Passages[0], chips.FirstOrDefault());

        // who and where: a tap leaves only their entries on the line
        Button Chip(string id, bool person, string text)
        {
            var count = _line.Items.Count(i => person ? i.People.Any(x => x.Id == id) : i.Places.Any(x => x.Id == id));
            var b = new Button { Classes = { "softpill" }, Content = count > 1 ? $"{text} · {count}" : text };
            b.Classes.Set("on", _filter?.Id == id);
            ToolTip.SetTip(b, L("Nur die Einträge mit {0} zeigen", text));
            b.Click += (_, _) => { StopPlaying(); Filter(_filter?.Id == id ? null : (id, person, text)); };
            return b;
        }
        if (item.People.Count > 0) _told.Children.Add(new StackPanel { Children = { Title(L("Personen")), Some(item.People.Select(p => Chip(p.Id, true, p.Name)), 8) } });
        if (item.Places.Count > 0)
        {
            var box = new StackPanel { Children = { Title(L("Orte")), Some(item.Places.Select(p => Chip(p.Id, false, p.Name)), 8) } };
            _told.Children.Add(box);
            var known = item.Places.Where(p => p.Latitude is not null && p.Longitude is not null).Select(p => new MapPlace(p.Id, p.Name, p.Kind, p.Latitude!.Value, p.Longitude!.Value, [])).ToList();
            if (known.Count > 0) _ = ShowPlacesAsync(box, known, turn);
        }

        // who lived, ruled or spoke then
        var then = _line.Items.Where(i => !i.IsEvent && i.Id != item.Id && i.Kind != TimelineKind.Period && i.Year < item.Until && i.Until > (item.IsEvent ? item.At : item.Year)
            && !(i.People.Count > 0 && item.IsEvent && item.People.Any(p => p.Id == i.People[0].Id))).OrderBy(i => i.Year).ToList();
        if (then.Count > 0)
            _told.Children.Add(new StackPanel { Children = { Title(L("Zur selben Zeit")), Some(then.Select(i =>
            {
                var b = new Button { Classes = { "softpill" }, Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = {
                    new Border { Width = 9, Height = 9, CornerRadius = new(3), Background = new ImmutableSolidColorBrush(TimelineLook.Kind(i.Kind)), VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = i.Name } } } };
                ToolTip.SetTip(b, $"{KindName(i)} · {YearsOf(i)}");
                b.Click += (_, _) => { StopPlaying(); Pick(i); };
                return b;
            }), 9) } });

        _cardScroll.Offset = default;
        _before.IsEnabled = Next(-1) is not null; _after.IsEnabled = Next(1) is not null;
        _card.IsVisible = true;
        if (!fresh) return;
        Fit();
        if (_stage.Bounds.Width < 20) return;   // not on the screen yet: from where it comes is not known, and nobody sees it come
        if (_besideIt) Motion.Enter(_card, 24, 0); else Motion.Enter(_card, 0, 40);
    }

    /// <summary>The first few, the others behind "+12".</summary>
    static WrapPanel Some(IEnumerable<Button> all, int most)
    {
        var list = all.ToList(); if (list.Count <= most + 1) return Wrap(list);
        var panel = Wrap(list.Take(most)); var more = new Button { Classes = { "softpill" }, Content = $"+{list.Count - most}" };
        more.Click += (_, _) => { panel.Children.Remove(more); panel.Children.AddRange(list.Skip(most)); };
        panel.Children.Add(more);
        return panel;
    }

    async Task ShowPlacesAsync(StackPanel box, List<MapPlace> places, int turn)
    {
        try { _world ??= MapProvider is null ? null : await MapProvider(); } catch (Exception) { return; }   // no map without the internet the first time; the names stand there
        if (_world is null || turn != _turn) return;
        if (_map is null) { _map = new MapCanvas { ShowRoute = false, Numbered = false, IsHitTestVisible = false }; _map.SetMap(_world); }
        (_map.Parent as Border)?.SetValue(Border.ChildProperty, null);
        _map.SetPlaces(places);
        box.Children.Add(new Border { Height = 190, CornerRadius = new(12), ClipToBounds = true, Margin = new(0, 10, 0, 0), Child = _map });
    }

    // ---- one after the other ------------------------------------------------------------------------------------------

    bool Has(TimelineItem i) => _filter is not { } f || (f.Person ? i.People.Any(p => p.Id == f.Id) : i.Places.Any(p => p.Id == f.Id));

    /// <summary>The next entry to walk to: as fine as the line shows its labels, or everything of the filter.</summary>
    TimelineItem? Next(int step)
    {
        if (_item is not { } now) return null;
        var level = Math.Max(now.Weight, _canvas.AtLeast(52) ? 4 : _canvas.AtLeast(24) ? 3 : 2);
        var row = _line.Items.Where(i => i.Id == now.Id || Has(i) && (_filter is not null || i.IsEvent && i.Weight <= level)).OrderBy(i => i.At).ToList();
        var at = row.FindIndex(i => i.Id == now.Id) + step;
        return at >= 0 && at < row.Count ? row[at] : null;
    }

    void Step(int step) { if (Next(step) is { } i) Pick(i); }

    bool _playing; int _playTurn;

    void PlayLook()
    {
        _playIcon.Data = Geometry.Parse(_playing ? PausePath : PlayPath); _playWord.Text = _playing ? L("Anhalten") : L("Zeitreise");
        Avalonia.Automation.AutomationProperties.SetName(_play, _playWord.Text);
    }

    void StopPlaying() { if (!_playing) return; _playing = false; _playTurn++; PlayLook(); }

    /// <summary>Travels through the great events (or those of the filter) by itself, from the chosen one on.</summary>
    async Task PlayAsync()
    {
        if (_list.IsVisible) ShowList(false);
        _playing = true; var turn = ++_playTurn; PlayLook();
        var stops = _line.Items.Where(i => i.IsEvent && Has(i) && (_filter is not null || i.Weight <= 2)).OrderBy(i => i.At).ToList();
        var at = _item is { } now ? stops.FindIndex(i => i.At >= now.At) : 0;
        if (at < 0) at = 0;
        for (; at < stops.Count; at++)
        {
            Pick(stops[at]);
            await Task.Delay(4200);
            if (turn != _playTurn || !IsEffectivelyVisible) { if (turn == _playTurn) StopPlaying(); return; }
        }
        StopPlaying();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Source is TextBox || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift)) return;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Left or Key.Right when _item is not null: StopPlaying(); Step(e.Key == Key.Left ? -1 : 1); break;
            case Key.Left or Key.Right when !_list.IsVisible: StopPlaying(); _canvas.Center((_canvas.Window.From + _canvas.Window.To) / 2 + (_canvas.Window.To - _canvas.Window.From) * (e.Key == Key.Left ? -0.2 : 0.2)); break;
            case Key.Escape when _found.IsVisible: HideFound(); break;
            case Key.Escape when _item is not null: StopPlaying(); Close(); break;
            case Key.Escape when _filter is not null: Filter(null); break;
            case Key.OemPlus or Key.Add: _canvas.ZoomBy(1.6); break;
            case Key.OemMinus or Key.Subtract: _canvas.ZoomBy(1 / 1.6); break;
            case Key.Home when !_list.IsVisible: _canvas.ShowAll(); break;
            default: e.Handled = false; break;
        }
    }

    // ---- filter and search --------------------------------------------------------------------------------------------

    void Filter((string Id, bool Person, string Name)? to)
    {
        _filter = to;
        var left = to is null ? null : _line.Items.Where(Has).ToList();
        _canvas.Only(left?.Select(i => i.Id));
        _only.IsVisible = to is not null; if (to is { } f) _only.Content = L("Nur {0}", f.Name) + "  ✕";
        if (left is not null) { StopPlaying(); _canvas.ShowSpan(left); }
        if (_list.IsVisible) FillList();
        if (_item is not null) Tell(_item);
    }

    void HideFound() => _found.IsVisible = false;

    void Find()
    {
        var term = (_search.Text ?? "").Trim(); _foundRows.Children.Clear();
        if (term.Length < 2) { HideFound(); return; }
        void Add(string text, string info, Color hue, Action go)
        {
            var row = new Grid { ColumnDefinitions = new("Auto,*,Auto"), Children = {
                new Border { Width = 10, Height = 10, CornerRadius = new(5), Background = new ImmutableSolidColorBrush(hue), Margin = new(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = text, FontWeight = FontWeight.Medium, TextTrimming = TextTrimming.CharacterEllipsis }, Muted(new TextBlock { Text = info, FontSize = 12, Margin = new(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }) } };
            Grid.SetColumn(row.Children[1], 1); Grid.SetColumn(row.Children[2], 2);
            var b = new Button { Classes = { "ghost" }, Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new(10, 7) };
            b.Click += (_, _) => { StopPlaying(); go(); HideFound(); _canvas.Focus(); };
            _foundRows.Children.Add(b);
        }
        // a word from the beginning of a name; people and places first, they are few and gather everything about them
        var people = _line.Items.SelectMany(i => i.People).DistinctBy(p => p.Id).Where(p => OriginalSearch.NameMatches(p.Name, term)).ToList();
        var places = _line.Items.SelectMany(i => i.Places).DistinctBy(p => p.Id).Where(p => OriginalSearch.NameMatches(p.Name, term)).ToList();
        int Count(string id, bool person) => _line.Items.Count(i => person ? i.People.Any(p => p.Id == id) : i.Places.Any(p => p.Id == id));
        foreach (var p in people.OrderByDescending(p => Count(p.Id, true)).Take(4)) Add(p.Name, L("Person · {0}×", Count(p.Id, true)), TimelineLook.Kind(TimelineKind.Life), () => Filter((p.Id, true, p.Name)));
        foreach (var p in places.OrderByDescending(p => Count(p.Id, false)).Take(3)) Add(p.Name, L("Ort · {0}×", Count(p.Id, false)), TimelineLook.Kind(TimelineKind.Israel), () => Filter((p.Id, false, p.Name)));
        foreach (var i in _line.Named(term, OriginalSearch.NameMatches).OrderBy(i => OriginalSearch.NameMatches(i.Name, term) ? 0 : 1).ThenBy(i => i.Weight).ThenBy(i => i.At).Take(14))
            Add(i.Name, i.IsEvent ? Timeline.YearText(i.Year) : KindName(i), HueOf(i), () => { if (!Has(i)) Filter(null); Pick(i); });
        if (_foundRows.Children.Count == 0) _foundRows.Children.Add(Muted(new TextBlock { Text = L("Nichts gefunden."), Margin = new(10, 7) }));
        var at = _search.TranslatePoint(default, _bar)?.X ?? 0;
        _found.Width = Math.Min(Bounds.Width - 20, Math.Max(400, _search.Bounds.Width)); _found.Margin = new(Math.Clamp(at + _bar.Margin.Left, 10, Math.Max(10, Bounds.Width - _found.Width - 10)), 0, 0, 0);
        _found.IsVisible = true;
    }

    // ---- the list -----------------------------------------------------------------------------------------------------

    bool _filling;

    void ShowList(bool list)
    {
        StopPlaying();
        _lineBtn.Classes.Set("active", !list); _listBtn.Classes.Set("active", list);
        _list.IsVisible = list; _canvas.IsVisible = !list; _out.IsEnabled = _in.IsEnabled = _all.IsEnabled = !list;
        if (list) { FillList(); if (_item is not null) { _filling = true; _list.SelectedItem = _item; _filling = false; _list.ScrollIntoView(_item); } }
        else if (_item is { } i) Avalonia.Threading.Dispatcher.UIThread.Post(() => _canvas.GoTo(i), Avalonia.Threading.DispatcherPriority.Loaded);
    }

    void FillList()
    {
        var rows = new List<object>(); TimelineEpoch? epoch = null;
        foreach (var i in _line.Items.Where(i => Has(i) && !_canvas.IsHidden(i.Kind == TimelineKind.United ? TimelineKind.Judah : i.Kind)).OrderBy(i => i.At))
        {
            var e = _line.EpochAt(i.At);
            if (e != epoch) rows.Add(epoch = e);
            rows.Add(i);
        }
        _filling = true; _list.ItemsSource = rows; _filling = false;
    }

    void ScrollList(TimelineEpoch e)
    {
        if (_list.ItemsSource is not List<object> rows || rows.IndexOf(e) is not (>= 0 and var at)) return;
        // from below, so that the heading ends up at the top
        _list.ScrollIntoView(rows.Count - 1); _list.UpdateLayout(); _list.ScrollIntoView(at);
    }

    Control Row(object? row)
    {
        if (row is TimelineEpoch e)
            return new TextBlock { Text = e.Name, FontSize = 17, FontWeight = FontWeight.SemiBold, Margin = new(4, 14, 0, 2), FontFamily = (FontFamily)Application.Current!.FindResource("UiSerif")!, IsHitTestVisible = false,
                Foreground = new ImmutableSolidColorBrush(TimelineLook.Mix(TimelineLook.Epoch(e.Id), ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? Colors.White : Colors.Black, 0.25)) };
        if (row is not TimelineItem i) return new Control();
        var hue = HueOf(i); var big = i.IsEvent ? 10 : 12;
        var name = new TextBlock { Text = i.Name, FontWeight = i.Weight == 1 ? FontWeight.SemiBold : FontWeight.Medium, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
        var info = Muted(new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Text = string.Join(" · ", new[] { i.IsEvent ? "" : KindName(i) + (i.Years > 0 ? $", {(i.Years == 1 ? L("1 Jahr") : L("{0} Jahre", i.Years))}" : ""),
            string.Join("; ", i.Passages.Take(3).Select(p => $"{Short(p.Ref.Book)} {Loc.Place(p.Ref.Chapter, p.Ref.Verse)}")), string.Join(", ", i.Places.Take(3).Select(p => p.Name)) }.Where(x => x.Length > 0)) });
        var grid = new Grid { ColumnDefinitions = new("104,22,*"), Margin = new(0, 1), Children = { Muted(new TextBlock { Text = Timeline.YearText(i.Year), FontSize = 12.5, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center }),
            new Border { Width = big, Height = big, CornerRadius = new(i.IsEvent ? 5 : 3), Background = new ImmutableSolidColorBrush(hue), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }, new StackPanel { Margin = new(6, 0, 0, 0), Children = { name, info } } } };
        Grid.SetColumn(grid.Children[1], 1); Grid.SetColumn(grid.Children[2], 2);
        return grid;
    }
}
