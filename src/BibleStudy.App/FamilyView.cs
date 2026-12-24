using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// The family of one person of the Bible, from the top down: the older generations on a golden thread, brothers and sisters, the person with wives
/// or husbands, the children. Whoever is tapped moves into the middle and brings their own family along. Data: Theographic (CC BY-SA 4.0).
/// </summary>
public sealed class FamilyView : UserControl
{
    public event Action? CloseRequested;
    public event Action<string, int, int>? OpenVerse;
    /// <summary>All verses of a person were asked for (its name in the data).</summary>
    public event Action<string>? FindVerses;
    public Func<string, Task<PersonNode>>? PersonProvider { get; set; }
    public Func<Task<IReadOnlyList<LexiconItem>>>? PeopleProvider { get; set; }
    public Func<VerseRef, string> Label { get; set; } = r => $"{r.Book} {r.Chapter}:{r.Verse}";

    const string Start = "david_994";
    // whom one looks for most, to begin with
    static readonly (string Id, string Name)[] Known = [("adam_78", "Adam"), ("noah_2210", "Noah"), ("abraham_58", "Abraham"), ("israel_682", "Jacob"), ("moses_2108", "Moses"), (Start, "David"), ("jesus_905", "Jesus Christ")];
    const int Few = 6;   // so many brothers and sisters (on a phone fewer) stand there at once, the others on request

    readonly TextBox _search = new() { PlaceholderText = L("Person suchen, z. B. David oder Ruth"), VerticalAlignment = VerticalAlignment.Center };
    readonly ListBox _found = new() { Background = Brushes.Transparent, Padding = new(6) };
    readonly Popup _popup;
    readonly Button _back, _previous;
    readonly Button[] _zoomButtons;
    readonly Grid _top = new() { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(1000, GridUnitType.Star) { MaxWidth = 420 }, new(1, GridUnitType.Star), new(GridLength.Auto), new(GridLength.Auto) }, ColumnSpacing = 8, Margin = new(16, 10, 16, 0) };
    readonly StackPanel _names = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new(16, 8) };
    readonly StackPanel _page = new() { HorizontalAlignment = HorizontalAlignment.Stretch, MaxWidth = 1180, Margin = new(12, 8, 12, 24) };
    readonly ScaleTransform _scale = new(1, 1);
    readonly ScrollViewer _scroll;
    readonly TextBlock _message = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 420 };
    readonly Button _again = new() { Content = L("Erneut versuchen"), HorizontalAlignment = HorizontalAlignment.Center };
    readonly StackPanel _empty;

    readonly Dictionary<string, PersonNode> _known = [];
    readonly Stack<string> _history = new();
    IReadOnlyList<LexiconItem> _people = [];
    List<LexiconItem> _matches = [];
    Family? _family;
    Control? _card;
    string _id = "";
    int _older = 3, _turn;
    bool _allSiblings, _narrow, _center;
    Exception? _failed;

    public FamilyView()
    {
        _back = new Button { Content = L("← Zum Text"), VerticalAlignment = VerticalAlignment.Center };
        _back.Click += (_, _) => CloseRequested?.Invoke();
        _previous = Tool("M9 14L4 9l5-5 M4 9h10a6 6 0 0 1 0 12h-3", L("Zurück zur vorigen Person"));
        _previous.IsEnabled = false;
        _previous.Click += async (_, _) => { if (_history.TryPop(out var id)) await ShowAsync(id, false); };
        var minus = Tool("M5 12h14", L("Kleiner")); var plus = Tool("M5 12h14 M12 5v14", L("Größer"));
        minus.Click += (_, _) => Zoom(_scale.ScaleX / 1.15); plus.Click += (_, _) => Zoom(_scale.ScaleX * 1.15);
        _zoomButtons = [minus, plus];
        _search.InnerLeftContent = new Icon { Data = Geometry.Parse("M11 4a7 7 0 1 0 0 14a7 7 0 1 0 0-14 M20 20l-4-4"), IconSize = 15, Margin = new(10, 0, 0, 0), Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (c, column) in new (Control, int)[] { (_back, 0), (_previous, 1), (_search, 2), (minus, 4), (plus, 5) }) { Grid.SetColumn(c, column); _top.Children.Add(c); }
        foreach (var (id, name) in Known)
        {
            var b = new Button { Content = PersonNames.Of(id, name), Classes = { "softpill" }, Tag = id, VerticalContentAlignment = VerticalAlignment.Center };
            b.Click += async (_, _) => await ShowAsync(id);
            _names.Children.Add(b);
        }

        var sheet = new Border { CornerRadius = new(14), BorderThickness = new(1), Margin = new(8), Child = _found, MinWidth = 300 };
        Bind(sheet, Border.BackgroundProperty, "BsSurface"); Bind(sheet, Border.BorderBrushProperty, "BsBorder"); Bind(sheet, Border.BoxShadowProperty, "BsLiftShadow");
        _popup = new Popup { PlacementTarget = _search, Placement = PlacementMode.BottomEdgeAlignedLeft, Child = sheet, IsLightDismissEnabled = false, HorizontalOffset = -8 };
        _top.Children.Add(_popup);
        _search.TextChanged += (_, _) => { if (_search.IsFocused) Suggest(); };
        _search.GotFocus += (_, _) => Suggest();
        _search.LostFocus += (_, _) => Dispatcher.UIThread.Post(() => { if (!_search.IsFocused) _popup.IsOpen = false; }, DispatcherPriority.Background);
        _search.AddHandler(KeyDownEvent, SearchKey, RoutingStrategies.Tunnel);
        // the rows neither: a row that has the focus is taken out of the list while the closing list is being taken down ("Index was out of range"),
        // and with a slow click the list was gone before the button was let go, because the field had lost the focus to the row
        _found.Focusable = false; _found.ContainerPrepared += (_, e) => e.Container.Focusable = false;
        _found.AddHandler(TappedEvent, (_, e) => { if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true) is { } item) Take(_found.IndexFromContainer(item)); });

        _scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new LayoutTransformControl { Child = _page, LayoutTransform = _scale } };
        _scroll.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if (!e.KeyModifiers.HasFlag(Mods.Ctrl)) return;
            Zoom(_scale.ScaleX * (e.Delta.Y > 0 ? 1.1 : 1 / 1.1)); e.Handled = true;
        }, RoutingStrategies.Tunnel);
        var pinchFrom = 0.0;
        _scroll.GestureRecognizers.Add(new PinchGestureRecognizer());
        _scroll.AddHandler(PinchEvent, (_, e) => { if (pinchFrom <= 0) pinchFrom = _scale.ScaleX; Zoom(pinchFrom * e.Scale); e.Handled = true; });
        _scroll.AddHandler(PinchEndedEvent, (_, _) => pinchFrom = 0);
        DragToScroll();

        _again.Click += async (_, _) => await OpenAsync();
        Bind(_message, TextBlock.ForegroundProperty, "BsMuted");
        _empty = new StackPanel { Spacing = 14, Margin = new(24), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { _message, _again }, IsVisible = false };

        var names = new ScrollViewer { Content = _names, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var dock = new DockPanel { Children = { _top, names, new Grid { Children = { _scroll, _empty } } } };
        DockPanel.SetDock(_top, Dock.Top); DockPanel.SetDock(names, Dock.Top);
        Content = dock;
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
        ActualThemeVariantChanged += (_, _) => Build(false);
    }

    static Button Tool(string icon, string tip)
    {
        var b = new Button { Classes = { "ghost" }, Width = 36, Height = 36, Padding = default, VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center, Content = new Icon { Data = Geometry.Parse(icon), IconSize = 17 } };
        ToolTip.SetTip(b, tip); Avalonia.Automation.AutomationProperties.SetName(b, tip);
        return b;
    }

    void Bind(Control c, AvaloniaProperty property, string key) => c.Bind(property, this.GetResourceObservable(key));

    void Fit(double width)
    {
        var narrow = width < 600;
        if (narrow == _narrow) return;
        _narrow = narrow;
        _back.Content = narrow ? new Icon { Data = Geometry.Parse("M19 12H5 M12 19l-7-7 7-7"), IconSize = 17 } : L("← Zum Text");
        _back.Padding = narrow ? new(10, 8) : new(14, 7);
        ToolTip.SetTip(_back, narrow ? L("Zum Text") : null);
        foreach (var b in _zoomButtons) b.IsVisible = !narrow;   // two fingers do it there
        Grid.SetColumnSpan(_search, narrow ? 4 : 1);
        _top.Margin = narrow ? new(12, 8, 12, 0) : new(16, 10, 16, 0); _names.Margin = narrow ? new(12, 8) : new(16, 8);
        Build(false);
    }

    // ---- scrolling and size ---------------------------------------------------------------------------------------------

    /// <summary>Everything bigger or smaller; the persons then stand in more or fewer rows, nothing runs out at the side.</summary>
    void Zoom(double to)
    {
        var old = _scale.ScaleX; to = Math.Clamp(to, 0.5, 2);
        if (Math.Abs(to - old) < 0.001) return;
        var at = _card?.TranslatePoint(default, _scroll)?.Y;
        _scale.ScaleX = _scale.ScaleY = to;
        _scroll.UpdateLayout();
        // the person in the middle stays where they are
        if (at is { } y && _card?.TranslatePoint(default, _scroll)?.Y is { } now) _scroll.Offset += new Vector(0, now - y);
    }

    /// <summary>With the mouse the page can be drawn up and down by its empty places (a finger does so anyway).</summary>
    void DragToScroll()
    {
        Point? from = null; var start = 0.0;
        _scroll.PointerPressed += (_, e) =>
        {
            if (e.Pointer.Type != PointerType.Mouse || !e.GetCurrentPoint(_scroll).Properties.IsLeftButtonPressed) return;
            if ((e.Source as Visual)?.FindAncestorOfType<ScrollBar>(true) is not null || _scroll.Extent.Height <= _scroll.Viewport.Height) return;
            from = e.GetPosition(_scroll); start = _scroll.Offset.Y; e.Pointer.Capture(_scroll); _scroll.Cursor = new Cursor(StandardCursorType.SizeAll);
        };
        _scroll.PointerMoved += (_, e) => { if (from is { } f) _scroll.Offset = new Vector(0, start + f.Y - e.GetPosition(_scroll).Y); };
        void End() { from = null; _scroll.Cursor = Cursor.Default; }
        _scroll.PointerReleased += (_, e) => { if (from is not null) { e.Pointer.Capture(null); End(); } };
        _scroll.PointerCaptureLost += (_, _) => End();
    }

    // ---- looking for someone --------------------------------------------------------------------------------------------

    void Suggest()
    {
        _matches = PersonNames.Find(_people, _search.Text ?? "");
        if (_matches.Count == 0) { _popup.IsOpen = false; return; }
        var rows = new List<Control>();
        foreach (var m in _matches)
        {
            var name = PersonNames.Of(m.Id, m.Name);
            var about = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, Text = About(m, null) };
            Bind(about, TextBlock.ForegroundProperty, "BsMuted");
            rows.Add(new StackPanel { Tag = m.Id, Margin = new(4, 2), Children = { new TextBlock { Text = name, FontSize = 15, FontWeight = FontWeight.SemiBold }, about } });
            _ = TellMoreAsync(m, about);
        }
        _found.ItemsSource = rows;
        _found.SelectedIndex = 0;
        _popup.IsOpen = _search.IsFocused;
    }

    /// <summary>Several bear the same name (five Tamars): whose child it is tells them apart.</summary>
    async Task TellMoreAsync(LexiconItem m, TextBlock about)
    {
        if (await GetAsync(m.Id) is { } p) about.Text = About(m, p);
    }

    static string About(LexiconItem m, PersonNode? p) => string.Join(" · ", new[]
    {
        p?.Parents.Count > 0 ? L("Kind von {0}", PersonNames.Of(p.Parents[0].Id, p.Parents[0].Name)) : "",
        m.References == 1 ? L("in einem Vers") : L("in {0} Versen", m.References),
    }.Where(x => x.Length > 0));

    void SearchKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down or Key.Up when _popup.IsOpen:
                _found.SelectedIndex = Math.Clamp(_found.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, _matches.Count - 1); e.Handled = true; break;
            case Key.Enter when _popup.IsOpen: Take(_found.SelectedIndex); e.Handled = true; break;
            case Key.Escape when _popup.IsOpen: _popup.IsOpen = false; e.Handled = true; break;
        }
    }

    void Take(int index)
    {
        if (index < 0 || index >= _matches.Count) return;
        var id = _matches[index].Id;
        _popup.IsOpen = false; _search.Text = ""; _scroll.Focus();
        _ = ShowAsync(id);
    }

    // ---- loading --------------------------------------------------------------------------------------------------------

    public async Task OpenAsync(string? personId = null)
    {
        await ShowAsync(personId ?? (_id.Length > 0 ? _id : Start), _id.Length > 0);
        if (_people.Count == 0 && PeopleProvider is not null)
            try { _people = await PeopleProvider(); if (_family is not null) Build(false); }   // now it is known whose verses the search can find
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException) { /* the tree still works, only the search stays empty */ }
    }

    async Task<PersonNode?> GetAsync(string id)
    {
        if (_known.TryGetValue(id, out var n)) return n;
        try { return _known[id] = await PersonProvider!(id); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException) { _failed = ex; return null; }
    }

    /// <summary>Puts a person into the middle.</summary>
    async Task ShowAsync(string id, bool remember = true)
    {
        var turn = ++_turn; _failed = null;
        if (id != _id) { _older = 3; _allSiblings = false; }
        if (_family is null) Say(L("Lade Verwandtschaft …"), false);
        var family = await Family.LoadAsync(id, _older, GetAsync);
        if (turn != _turn) return;   // someone else was tapped meanwhile
        if (family is null)
        {
            if (_family is null) Say(_failed is null ? L("Person nicht gefunden.") : L("Nicht verfügbar: ") + NetError.Describe(_failed), true);
            return;
        }
        if (remember && _id.Length > 0 && _id != id) _history.Push(_id);
        _previous.IsEnabled = _history.Count > 0;
        var other = _id != id;
        _id = id; _family = family; _empty.IsVisible = false; _scroll.IsVisible = true;
        Build(true, other);
    }

    void Say(string text, bool again) { _message.Text = text; _again.IsVisible = again; _empty.IsVisible = true; _scroll.IsVisible = false; }

    // ---- the page -------------------------------------------------------------------------------------------------------

    /// <summary>Builds the page anew. <paramref name="move"/>: who was there before glides to the new place; <paramref name="center"/>: the person comes into sight.</summary>
    void Build(bool move, bool center = false)
    {
        if (_family is not { } f) return;
        var before = move && Motion.Enabled() ? Places() : [];
        _center |= center;   // built twice before the first is laid out: still into sight
        var cardWas = _card?.TranslatePoint(default, _scroll)?.Y;
        _page.Children.Clear();

        if (f.HasOlder)
        {
            var more = new Button { Classes = { "softpill" }, HorizontalAlignment = HorizontalAlignment.Center, Content = L("Ältere Generationen zeigen") };
            more.Click += async (_, _) => { _older += 5; await ShowAsync(_id, false); };
            _page.Children.Add(more); _page.Children.Add(new FamilyThread { Height = 18 });
        }
        foreach (var a in f.Ancestors)
        {
            _page.Children.Add(Couple(a));
            if (a != f.Ancestors[^1] || f.Siblings.Count == 0) _page.Children.Add(new FamilyThread { Height = 18 });
        }
        if (f.Siblings.Count > 0)
        {
            var row = new FamilyBranches { Through = true }; var few = _narrow ? 4 : Few;
            var shown = _allSiblings || f.Siblings.Count <= few ? f.Siblings : f.Siblings.Take(few - 1).ToList();
            foreach (var s in shown) row.Add(Kin(s.Person, s.OtherParent));
            if (shown.Count < f.Siblings.Count) row.Add(MoreSiblings(f.Siblings.Count - shown.Count));
            _page.Children.Add(row);
        }
        _page.Children.Add(_card = Card(f));
        if (f.Children.Count > 0)
        {
            _page.Children.Add(new FamilyThread { Height = 12, Golden = false });
            _page.Children.Add(Caption(f.Children.Count == 1 ? L("1 Kind") : L("{0} Kinder", f.Children.Count)));
            var row = new FamilyBranches();
            foreach (var c in f.Children) row.Add(Kin(c.Person, c.OtherParent));
            _page.Children.Add(row);
        }
        else _page.Children.Add(Small(L("Keine Kinder überliefert"), new(0, 12, 0, 0)));
        _page.Children.Add(Small(L("Stammbaum: Theographic Bible Metadata (CC BY-SA 4.0) – nicht alle Verwandtschaften sind überliefert."), new(12, 32, 12, 0)));

        var card = _card;
        _page.LayoutUpdated += Settled;
        void Settled(object? s, EventArgs e)
        {
            _page.LayoutUpdated -= Settled;
            if (_card != card) return;   // built anew meanwhile, that one does it
            if (_card?.TranslatePoint(default, _scroll)?.Y is not { } y) return;
            var target = _scroll.Offset.Y;
            if (_center)
            {
                _center = false;
                // everything in sight when it fits; else the person rather high, so that the children are seen below
                var height = _card!.Bounds.Height * _scale.ScaleX; var view = _scroll.Viewport.Height;
                var under = _scroll.Extent.Height - (_scroll.Offset.Y + y + height);
                target = _scroll.Offset.Y + y - Math.Max(_narrow ? 96 : 100, Math.Min(view * 0.45, view - height - under));
            }
            else if (cardWas is { } was) target = _scroll.Offset.Y + y - was;   // grown above or below: the person stays put
            _scroll.Offset = new Vector(0, Math.Clamp(target, 0, Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height)));
            if (before.Count > 0) { _scroll.UpdateLayout(); Glide(before); }
        }
    }

    TextBlock Small(string text, Thickness margin)
    {
        var t = new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = margin };
        Bind(t, TextBlock.ForegroundProperty, "BsMuted");
        return t;
    }

    /// <summary>What the next row is, written on the branch.</summary>
    Control Caption(string text)
    {
        var t = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeight.SemiBold };
        Bind(t, TextBlock.ForegroundProperty, "BsMuted");
        var b = new Border { Child = t, Padding = new(12, 3), CornerRadius = new(11), HorizontalAlignment = HorizontalAlignment.Center };
        Bind(b, Border.BackgroundProperty, "BsSurface2");
        return b;
    }

    static string Name(PersonNode p) => PersonNames.Of(p.Id, p.Name);

    static string Years(PersonNode p) => (p.BirthYear, p.DeathYear) switch
    {
        (int b, int d) => $"{Year(b)} – {Year(d)}",
        (int b, null) => L("geboren {0}", Year(b)),
        (null, int d) => L("gestorben {0}", Year(d)),
        _ => "",
    };
    static string Year(int y) => y < 0 ? L("{0} v. Chr.", -y) : L("{0} n. Chr.", y);

    /// <summary>The round sign of a person: the first letter, blue for a man, rose for a woman.</summary>
    Border Sign(PersonNode p, double size)
    {
        var hue = FamilyLook.Hue(this, p.Gender); var name = Name(p);
        return new Border
        {
            Width = size, Height = size, CornerRadius = new(size / 2), VerticalAlignment = VerticalAlignment.Center, Background = new ImmutableSolidColorBrush(hue, 0.2),
            Child = new TextBlock { Text = name.Length > 0 ? name[..1] : "", FontSize = size * 0.46, FontWeight = FontWeight.SemiBold, Foreground = new ImmutableSolidColorBrush(hue), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
    }

    /// <summary>Someone to tap: they move into the middle.</summary>
    Button Person(PersonNode p, Control content, double radius, bool golden = false)
    {
        var plate = new Border { CornerRadius = new(radius), BorderThickness = new(golden ? 1.4 : 1), Child = content };
        Bind(plate, Border.BackgroundProperty, "BsCard");
        if (golden) plate.BorderBrush = new ImmutableSolidColorBrush(FamilyLook.Gold(this), 0.75); else Bind(plate, Border.BorderBrushProperty, "BsBorder");
        var b = new Button { Classes = { "ghost" }, Padding = default, CornerRadius = new(radius), Content = plate, Tag = p.Id, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch };
        b.PointerEntered += (_, _) => Bind(plate, Border.BackgroundProperty, "BsHover"); b.PointerExited += (_, _) => Bind(plate, Border.BackgroundProperty, "BsCard");
        ToolTip.SetTip(b, string.Join("\n", new[] { Name(p), Years(p), p.Children.Count switch { 0 => "", 1 => L("1 Kind"), var n => L("{0} Kinder", n) } }.Where(x => x.Length > 0)));
        Avalonia.Automation.AutomationProperties.SetName(b, Name(p));
        b.Click += async (_, _) => await ShowAsync(p.Id);
        return b;
    }

    /// <summary>A brother, sister or child.</summary>
    Button Kin(PersonNode p, PersonNode? otherParent)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = Name(p), FontSize = 15, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, [!TextBlock.ForegroundProperty] = this.GetResourceObservable("BsText").ToBinding() } } };
        var under = otherParent is null ? "" : _narrow ? L("von {0}", Name(otherParent)) : otherParent.Gender == "Female" ? L("Mutter: {0}", Name(otherParent)) : L("Vater: {0}", Name(otherParent));
        if (under.Length > 0) words.Children.Add(new TextBlock { Text = under, FontSize = 12, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, [!TextBlock.ForegroundProperty] = this.GetResourceObservable("BsMuted").ToBinding() });
        var row = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 9, Margin = new(8, 7, 10, 7), MinHeight = 34 };
        row.Children.Add(Sign(p, 30)); Grid.SetColumn(words, 1); row.Children.Add(words);
        if (p.Children.Count > 0)
        {
            // the line goes on here: so many children
            var on = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children =
            {
                new TextBlock { Text = p.Children.Count.ToString(Loc.Culture), FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                new Icon { Data = Geometry.Parse("M6 9l6 6 6-6"), IconSize = 13, VerticalAlignment = VerticalAlignment.Center },
            } };
            Grid.SetColumn(on, 2); row.Children.Add(on);
        }
        return Person(p, row, 14);
    }

    Button MoreSiblings(int count)
    {
        var text = new TextBlock { Text = L("+ {0} weitere", count), FontSize = 14, FontWeight = FontWeight.Medium, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var plate = new Border { CornerRadius = new(14), Child = text };
        Bind(plate, Border.BackgroundProperty, "BsSurface2");
        var b = new Button { Classes = { "ghost" }, Padding = default, CornerRadius = new(14), Content = plate, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        b.Click += (_, _) => { _allSiblings = true; Build(true); };
        return b;
    }

    /// <summary>An older generation: the father on the thread, the mother beside him.</summary>
    Control Couple(FamilyAncestor a)
    {
        var row = new Grid { ColumnDefinitions = new("*,Auto,*") };
        Button Pill(PersonNode p, bool golden) => Person(p, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(6, 5, 14, 5), Children = { Sign(p, 26),
            new TextBlock { Text = Name(p), FontSize = 15, FontWeight = golden ? FontWeight.SemiBold : FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, [!TextBlock.ForegroundProperty] = this.GetResourceObservable("BsText").ToBinding() } } }, 19, golden);
        var first = Pill(a.Person, true); Grid.SetColumn(first, 1); row.Children.Add(first);
        if (a.Partner is { } p)
        {
            var with = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Margin = new(7, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Children = { Rings(16), Pill(p, false) } };
            Grid.SetColumn(with, 2); row.Children.Add(with);
        }
        return row;
    }

    /// <summary>Two rings: husband and wife.</summary>
    Icon Rings(double size)
    {
        var rings = new Icon { Data = Geometry.Parse("M9 7a5 5 0 1 0 0 10a5 5 0 1 0 0-10 M15 7a5 5 0 1 0 0 10a5 5 0 1 0 0-10"), IconSize = size, VerticalAlignment = VerticalAlignment.Center };
        rings.SetValue(Avalonia.Controls.Documents.TextElement.ForegroundProperty, new ImmutableSolidColorBrush(FamilyLook.Gold(this)));
        return rings;
    }

    /// <summary>The person in the middle: name, years, wives or husbands, the way into the text.</summary>
    Control Card(Family f)
    {
        var p = f.Person; var gold = FamilyLook.Gold(this);
        var name = new TextBlock { Text = Name(p), FontSize = _narrow ? 24 : 27, FontWeight = FontWeight.SemiBold, FontFamily = (FontFamily)Application.Current!.FindResource("UiSerif")!, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var words = new StackPanel { Spacing = 10 };
        words.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, Children = { Sign(p, 40), name } });
        var about = string.Join(" · ", new[] { Years(p), p.References.Count switch { 0 => "", 1 => L("in einem Vers"), var n => L("in {0} Versen", n) } }.Where(x => x.Length > 0));
        if (about.Length > 0) words.Children.Add(Small(about, new(0, -4, 0, 0)));

        if (f.Partners.Count > 0)
        {
            var with = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, ItemSpacing = 6, LineSpacing = 6, ItemsAlignment = WrapPanelItemsAlignment.Center, Children = { Rings(18) } };
            foreach (var w in f.Partners)
                with.Children.Add(Person(w, new TextBlock { Text = Name(w), FontSize = 14, FontWeight = FontWeight.Medium, Margin = new(12, 6), VerticalAlignment = VerticalAlignment.Center, Foreground = new ImmutableSolidColorBrush(FamilyLook.Hue(this, w.Gender)) }, 16));
            words.Children.Add(with);
        }
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, ItemSpacing = 8, LineSpacing = 8, ItemsAlignment = WrapPanelItemsAlignment.Center };
        if (p.References.Count > 0)
        {
            var at = p.Id == "jesus_905" ? new VerseRef("MAT", 1, 1) : p.References[0];   // his first verses in the data are promises (Genesis 49:10)
            var read = new Button { Content = L("{0} lesen", Label(at)), Padding = new(12, 6), FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center };
            read.Click += (_, _) => OpenVerse?.Invoke(at.Book, at.Chapter, at.Verse);
            actions.Children.Add(read);
        }
        // the search goes by the name: only offered when it finds this person and not another of the same name
        if (p.References.Count > 1 && _people.FirstOrDefault(i => i.Id == p.Id && i.Kind == "people") is { } item && BibleStudy.Core.Search.EntityNames.Find(_people, "people", item.Name)?.Id == p.Id)
        {
            var all = new Button { Content = L("Alle Verse suchen"), Padding = new(12, 6), FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center };
            all.Click += (_, _) => FindVerses?.Invoke(item.Name);
            actions.Children.Add(all);
        }
        if (actions.Children.Count > 0) words.Children.Add(actions);

        var card = new Border { Tag = p.Id, CornerRadius = new(22), BorderThickness = new(2), BorderBrush = new ImmutableSolidColorBrush(gold), Padding = new(_narrow ? 16 : 28, 16), MinWidth = 280, MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Center, Child = words };
        Bind(card, Border.BackgroundProperty, "BsCard"); Bind(card, Border.BoxShadowProperty, "BsLiftShadow");
        return card;
    }

    // ---- moving ---------------------------------------------------------------------------------------------------------

    IEnumerable<Control> Persons() => _page.GetVisualDescendants().OfType<Control>().Where(c => c.Tag is string && c is Button or Border { Tag: string });

    Rect? Place(Control c) => c.TranslatePoint(default, _page) is { } a && _page.TranslatePoint(a, _scroll) is { } p ? new Rect(p, c.Bounds.Size) : null;

    Dictionary<string, Rect> Places()
    {
        var all = new Dictionary<string, Rect>();
        foreach (var c in Persons()) if (Place(c) is { } r) all.TryAdd((string)c.Tag!, r);
        return all;
    }

    /// <summary>Who stood on the page before glides from there to the new place; the others, and the branches, fade in.</summary>
    void Glide(Dictionary<string, Rect> before)
    {
        var moving = new List<(Control Who, Vector From)>(); var fresh = new List<Control>(); var scale = _scale.ScaleX;
        foreach (var c in Persons())
            if (before.TryGetValue((string)c.Tag!, out var was) && Place(c) is { } now)
                moving.Add((c, new Vector((was.X + was.Width * scale / 2 - now.X - now.Width * scale / 2) / scale, (was.Y - now.Y) / scale) * Motion.Strength));
            else fresh.Add(c);
        Motion.Run(_page, 460, t =>
        {
            foreach (var (who, from) in moving) who.RenderTransform = new TranslateTransform(from.X * (1 - t), from.Y * (1 - t));
            foreach (var c in fresh) c.Opacity = t;
        }, () => { foreach (var (who, _) in moving) who.ClearValue(RenderTransformProperty); foreach (var c in fresh) c.ClearValue(OpacityProperty); });
    }
}
