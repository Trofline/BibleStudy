using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The search before anything was searched: its tools as tiles, the saved searches and the last ones, under the search field. Once there are
/// hits they have this place, and the tools are behind "⋯" beside the filters. Emptying the search field brings the page back.
/// </summary>
public partial class MainWindow
{
    const string IcoClock = "M2 12a10 10 0 1 0 20 0a10 10 0 1 0-20 0z M12 6v6l4 2", IcoCalc = "M18 20V10 M12 20V4 M6 20v-6", IcoTopic = "M12 2L2 7l10 5 10-5z M2 12l10 5 10-5 M2 17l10 5 10-5";
    const int ShownSaved = 4, ShownRecent = 6;

    /// <summary>True while the page of the tools has the place of the hits.</summary>
    bool _searchStart = true;

    sealed record SearchTool(string Title, string Text, string Tip, string Icon, Action Run, bool WordsOnly, bool Easy);

    /// <summary>What the search can do beyond the field; the same list for the tiles and the menu "⋯".</summary>
    IEnumerable<SearchTool> SearchTools() => new SearchTool[]
    {
        new(L("Suche bauen"), L("Aus Listen wählen, ohne Schreibweise"), L("Die Suche aus Auswahlfeldern zusammenstellen, ohne die Schreibweise zu kennen"), IcoList, () => ShowSearchCard(SearchBuilder), true, false),
        new(L("Themensuche"), L("Ein Thema samt verwandten Wörtern"), L("Ein Thema (z. B. Vergebung) mit verwandten Wörtern im ganzen Text suchen"), IcoTopic, ShowTopicFlyout, true, true),
        new(L("Wort-Rechner"), L("Wörter je Buch zählen und vergleichen"), L("Zählt ein Wort je Buch, zieht Treffer einer zweiten Suche ab und rechnet auf 1000 Wörter um"), IcoCalc, () => _ = ShowCalculatorAsync(), true, false),
        new(L("Suchhilfe"), L("Alle Möglichkeiten mit Beispielen"), L("Alle Suchmöglichkeiten mit Beispielen"), IcoQuestion, () => ShowSearchCard(SearchHelp), true, true),
    }.Where(t => (!t.WordsOnly || !_ownWords) && (t.Easy || !_settings.EasyMode));

    void InitSearchStart()
    {
        SearchOptionsBtn.IsCheckedChanged += (_, _) =>
        {
            if (SearchOptionsBtn.IsChecked == true) ShowSearchCard(SearchOptionsCard);
            else if (SearchOptionsCard.IsVisible) ShowSearchCard(null);
        };
        SearchBuilderCloseBtn.Click += (_, _) => ShowSearchCard(null);
        SearchHelpCloseBtn.Click += (_, _) => ShowSearchCard(null);
        SearchMoreBtn.Click += (_, _) => ShowSearchMenu();
        SearchClearBtn.Click += (_, _) => { SearchBox.Text = ""; SearchBox.Focus(); };
        SearchOptionsResetBtn.Click += (_, _) =>
        {
            SearchRangeBox.SelectedIndex = 0;
            foreach (var c in new[] { SearchOriginalCheck, SearchCaseCheck, SearchAccentsCheck, SearchInHitsCheck }) c.IsChecked = false;
            SearchSimilarCheck.IsChecked = true;
        };
        foreach (var c in new[] { SearchOriginalCheck, SearchCaseCheck, SearchAccentsCheck, SearchInHitsCheck }) c.IsCheckedChanged += (_, _) => MarkSearchOptions();
        SearchSimilarCheck.IsCheckedChanged += (_, _) => MarkSearchOptions();
        SearchRangeBox.SelectionChanged += (_, _) => MarkSearchOptions();
        MarkSearchOptions();
        SearchBox.TextChanged += (_, _) =>
        {
            var empty = string.IsNullOrEmpty(SearchBox.Text);
            SearchClearBtn.IsVisible = !empty;
            // "only in the last hits" needs them in sight while the next word is typed
            if (!empty || _searching || SearchInHitsCheck.IsChecked == true) return;
            ClearSearchResults();   // (the hits themselves are kept in mind for "only in the last hits")
            SearchInfo.Text = ""; SearchList.ItemsSource = null;
            ShowSearchStart(true);
        };
        // whatever is said or listed takes the place of the start page
        SearchInfo.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBlock.TextProperty) return;
            SearchInfoRow.IsVisible = !string.IsNullOrEmpty(SearchInfo.Text);
            if (SearchInfoRow.IsVisible) ShowSearchStart(false);
        };
        SearchList.PropertyChanged += (_, e) => { if (e.Property == ItemsControl.ItemsSourceProperty && SearchList.ItemsSource is not null) ShowSearchStart(false); };
        // the saved and the last searches may have changed (another device, the settings) since the tab was last open
        SideTabs.SelectionChanged += (_, e) => { if (e.Source == SideTabs && SideTabs.SelectedIndex == 0 && SearchStart.IsVisible) FillSearchStart(); };
        // the Strong numbers, the found forms and the books with hits: each one row, swiped sideways on a phone, unfolded with an arrow on the PC.
        // Over several lines they pushed the hits down to the lower third (on an iPhone SE ~190 px were left; on the PC the books were cut in half).
        foreach (var chips in new[] { SearchStrongsPanel, SearchFormsPanel, SearchBooksPanel })
        {
            if (AppPlatform.IsMobile) OneSwipeRow(chips); else OneFoldedRow(chips);
            chips.IsVisible = false;   // an empty row would leave a gap
            chips.Children.CollectionChanged += (_, _) => chips.IsVisible = chips.Children.Count > 0;
        }
        ShowSearchControls();
    }

    /// <summary>The rows of chips above the hits that are unfolded go back to one line with a new search.</summary>
    readonly List<Action> _foldSearchRows = [];

    /// <summary>A row of chips shows its first line and an arrow at the end that opens the others (for a mouse; a finger swipes, see OneSwipeRow).</summary>
    void OneFoldedRow(WrapPanel chips)
    {
        if (chips.Parent is not Panel parent || parent.Children.IndexOf(chips) is not (>= 0 and var at)) return;
        parent.Children.RemoveAt(at);
        const double Line = 28;   // a chip and its margin
        var open = false;
        var frame = new Border { Child = chips, ClipToBounds = true, MaxHeight = Line };
        var arrow = new Icon { Data = Geo("M6 9l6 6 6-6"), IconSize = 14 };
        var more = new Button { Classes = { "tool" }, Width = 28, Height = 24, Content = arrow, IsVisible = false, VerticalAlignment = VerticalAlignment.Top };
        ToolTip.SetTip(more, L("Alle zeigen"));
        var row = new Grid { ColumnDefinitions = new("*,Auto") };
        void Set(bool o) { open = o; frame.MaxHeight = o ? double.PositiveInfinity : Line; arrow.Data = Geo(o ? "M6 15l6-6 6 6" : "M6 9l6 6 6-6"); }
        // after the layout: whether there is a second line is known only then
        void Check() => Avalonia.Threading.Dispatcher.UIThread.Post(() => more.IsVisible = open || chips.Children.Any(c => c.Bounds.Y > Line / 2), Avalonia.Threading.DispatcherPriority.Background);
        more.Click += (_, _) => { Set(!open); Check(); };
        chips.Children.CollectionChanged += (_, _) => Check();
        frame.SizeChanged += (_, _) => Check();
        _foldSearchRows.Add(() => Set(false));
        Grid.SetColumn(more, 1);
        row.Children.Add(frame); row.Children.Add(more);
        row.Bind(IsVisibleProperty, chips.GetObservable(IsVisibleProperty));
        parent.Children.Insert(at, row);
    }

    /// <summary>A dot on the button of the options while one of them is on: a search that finds less than expected is explained at a glance.</summary>
    void MarkSearchOptions() =>
        SearchOptionsDot.IsVisible = SearchOptionsResetBtn.IsVisible = SearchRangeBox.SelectedIndex > 0 || SearchSimilarCheck.IsChecked == false || new[] { SearchOriginalCheck, SearchCaseCheck, SearchAccentsCheck, SearchInHitsCheck }.Any(c => c.IsChecked == true);

    /// <summary>Opens one of the cards under the filters (options, builder, help) and closes the others; null closes all.</summary>
    void ShowSearchCard(Border? card)
    {
        foreach (var c in new[] { SearchOptionsCard, SearchBuilder, SearchHelp }) c.IsVisible = c == card;
        SearchOptionsBtn.IsChecked = card == SearchOptionsCard;
        if (card == SearchBuilder && _builderRows.Count == 0) { AddBuilderRow(0); AddBuilderRow(0); }
        if (card is not null) SearchTopScroll.Offset = default;
        PlaceSearchStart();
    }

    /// <summary>What the mode (words or own words) and the simple mode leave of the search.</summary>
    void ShowSearchControls()
    {
        if (SearchMatchBox.Parent is Control match) match.IsVisible = !_ownWords;
        if (SearchScopeBox.Parent is Control scope) { Grid.SetColumnSpan(scope, _ownWords ? 2 : 1); scope.Margin = new(0, 0, _ownWords ? 0 : 8, 0); }
        SearchOptionsBtn.IsVisible = !_ownWords;
        if (_searchKeyboardBtn is not null) _searchKeyboardBtn.IsVisible = !_ownWords && !_settings.EasyMode;
        SearchBox.Padding = new(12, 9, _searchKeyboardBtn is { IsVisible: true } ? 74 : 40, 9);   // room for the buttons inside the field
        if (_searchStart) FillSearchStart();
    }

    void ShowSearchStart(bool on)
    {
        if (on == _searchStart) return;
        _searchStart = on;
        if (on) FillSearchStart();
        PlaceSearchStart();
    }

    void PlaceSearchStart()
    {
        SearchStart.IsVisible = _searchStart && !SearchBuilder.IsVisible && !SearchHelp.IsVisible;
        SearchMoreBtn.IsVisible = !_searchStart;
        FitSearchTop();
    }

    void FillSearchStart()
    {
        SearchStartPanel.Children.Clear();
        var tools = SearchTools().ToList();
        if (tools.Count > 0)
        {
            SearchStartPanel.Children.Add(StartHeading(L("Werkzeuge")));
            var grid = new UniformGrid { Columns = 2, RowSpacing = 8, ColumnSpacing = 8 };
            foreach (var t in tools) grid.Children.Add(ToolTile(t));
            SearchStartPanel.Children.Add(grid);
        }
        if (_ownWords)
        {
            SearchStartPanel.Children.Add(StartHeading(L("Zum Beispiel")));
            foreach (var q in new[] { L("Gott tröstet mich in der Nacht"), L("Ich habe Angst vor der Zukunft"), L("Jesus geht auf dem Wasser") })
                SearchStartPanel.Children.Add(SearchRow(q, null, IcoBulb, async () => { SearchBox.Text = q; await SearchTypedAsync(); }));
        }
        var saved = _settings.SavedSearches.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (saved.Count > 0)
        {
            SearchStartPanel.Children.Add(StartHeading(L("Gemerkte Suchen"), saved.Count > ShownSaved ? L("Alle zeigen") : L("Verwalten"), ShowSavedMenu));
            foreach (var s in saved.Take(ShownSaved))
                SearchStartPanel.Children.Add(SearchRow(s.Name, s.Name == s.Query ? null : s.Query, IcoStar, async () => await RunSavedSearchAsync(s)));
        }
        if (_settings.SearchHistory.Count > 0)
        {
            SearchStartPanel.Children.Add(StartHeading(L("Zuletzt gesucht"), L("Leeren"), () => { _settings.SearchHistory.Clear(); SaveSettings(); FillSearchStart(); }, L("Suchverlauf löschen")));
            foreach (var q in _settings.SearchHistory.Take(ShownRecent))
                SearchStartPanel.Children.Add(SearchRow(q, null, IcoClock, async () => { SearchBox.Text = q; await SearchAsync(); }));
        }
    }

    static Control StartHeading(string title, string? action = null, Action? act = null, string? tip = null)
    {
        var row = new DockPanel { MinHeight = 28, Margin = new(2, 8, 0, 0) };
        if (action is not null)
        {
            var b = new Button { Content = action, Classes = { "ghost" }, MinHeight = 0, Height = 28, Padding = new(10, 0), FontSize = 12, VerticalContentAlignment = VerticalAlignment.Center };
            if (tip is not null) ToolTip.SetTip(b, tip);
            b.Click += (_, _) => act?.Invoke();
            DockPanel.SetDock(b, Dock.Right);
            row.Children.Add(b);
        }
        row.Children.Add(new TextBlock { Text = title.ToUpper(), Classes = { "eyebrow" }, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    Button ToolTile(SearchTool t)
    {
        var texts = new StackPanel
        {
            Spacing = 2,
            Children = { new TextBlock { Text = t.Title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }, new TextBlock { Text = t.Text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap } },
        };
        var badge = IconBadge(t.Icon);
        badge.HorizontalAlignment = HorizontalAlignment.Left;
        var b = new Button { Classes = { "searchtile" }, Content = new StackPanel { Spacing = 8, Children = { badge, texts } } };
        ToolTip.SetTip(b, t.Tip);
        Avalonia.Automation.AutomationProperties.SetName(b, t.Title);
        b.Click += (_, _) => t.Run();
        return b;
    }

    /// <summary>One line of the search that searches when it is pressed: a last or saved search, or an example of the help.</summary>
    static Button SearchRow(string title, string? text, string? icon, Action act)
    {
        var texts = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = title, FontWeight = text is null ? FontWeight.Normal : FontWeight.Medium, TextTrimming = TextTrimming.CharacterEllipsis } } };
        if (text is not null) texts.Children.Add(new TextBlock { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
        var row = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = icon is null ? 0 : 12 };
        if (icon is not null) row.Children.Add(new Icon { Data = Geo(icon), IconSize = 16, Opacity = 0.55, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);
        var b = new Button { Classes = { "searchrow" }, MinHeight = AppPlatform.IsMobile ? 44 : 34, Content = row };
        Avalonia.Automation.AutomationProperties.SetName(b, title);
        b.Click += (_, _) => act();
        return b;
    }

    /// <summary>"⋯" beside the filters while hits are shown: the tools and the saved searches.</summary>
    void ShowSearchMenu()
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        void Add(string title, string icon, Action act)
        {
            var item = new MenuItem { Header = title, Icon = new Icon { Data = Geo(icon), IconSize = 16 } };
            item.Click += (_, _) => act();
            menu.Items.Add(item);
        }
        foreach (var t in SearchTools()) Add(t.Title, t.Icon, t.Run);
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        Add(L("Gemerkte Suchen"), IcoStar, ShowSavedMenu);
        menu.ShowAt(SearchMoreBtn);
    }
}
