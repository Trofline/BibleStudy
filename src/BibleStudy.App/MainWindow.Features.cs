using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using BibleStudy.Core.Features;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// "Alle Funktionen" on the help page: one long collection of everything the program can do, with a search field that stays on top.
/// A feature opens under its name and says how it is used, where it is and which keys it has; a button leads there. The texts are in
/// <see cref="FeatureGuide"/>.
/// </summary>
public partial class MainWindow
{
    Control? _helpHome;
    Grid? _features;
    TextBox? _featureSearch;
    TextBlock? _featureCount, _featureNone;
    StackPanel? _featureAll, _featureHits;
    ScrollViewer? _featureScroll;
    Control? _featureEasy;
    int _featureSearchNo;

    /// <summary>The first row of the help page, and the place for the collection beside it (built when it is opened for the first time).</summary>
    void InitFeatures(StackPanel page)
    {
        var row = Grouped(DisclosureRow(L("Alle Funktionen"), L("Jede Funktion erklärt: wie du sie benutzt und wo du sie findest"), IcoGrid, ShowFeatures));
        page.Children.Insert(0, row);
        if (page.Parent is not ScrollViewer { Parent: TabItem tab } scroll) return;
        tab.Content = null;
        _helpHome = scroll;
        _features = new Grid { RowDefinitions = new("Auto,*"), IsVisible = false };
        tab.Content = new Grid { Children = { scroll, _features } };
    }

    /// <summary>Opens the help on the collection of all features.</summary>
    internal void ShowFeatures()
    {
        if (_features is null) return;
        if (!TabActive(13)) RevealSideTab(13);
        if (_featureAll is null) BuildFeatures();
        _featureEasy!.IsVisible = Easy;
        _helpHome!.IsVisible = false;
        _features.IsVisible = true;
        AnimateIn(_features, 24, 0);
        if (!IsPhone) Dispatcher.UIThread.Post(() => _featureSearch!.Focus(), DispatcherPriority.Background);   // on a phone the keyboard would cover the list
    }

    /// <summary>Back from the collection to the help page; false when it is not on screen.</summary>
    bool CloseFeatures()
    {
        if (_features is not { IsEffectivelyVisible: true }) return false;
        _features.IsVisible = false;
        _helpHome!.IsVisible = true;
        AnimateIn(_helpHome, -24, 0);
        return true;
    }

    void BuildFeatures()
    {
        var side = IsPhone ? 12.0 : 16.0;
        var back = new Button { Content = L("← Zurück zur Hilfe"), Classes = { "tinted" }, HorizontalAlignment = HorizontalAlignment.Left, Padding = new(12, 6), CornerRadius = new(16) };
        back.Click += (_, _) => CloseFeatures();
        _featureCount = new TextBlock { Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(10, 0, 0, 3) };
        var title = new DockPanel { Children = { new TextBlock { Text = L("Alle Funktionen"), FontSize = 22, FontWeight = FontWeight.SemiBold, [DockPanel.DockProperty] = Dock.Left }, _featureCount } };
        _featureSearch = new TextBox { PlaceholderText = L("Funktion suchen, z. B. „Timer“ oder „Schrift“") };
        AutomationProperties.SetName(_featureSearch, L("Alle Funktionen"));
        _featureSearch.TextChanged += (_, _) =>
        {
            var no = ++_featureSearchNo;
            DispatcherTimer.RunOnce(() => { if (no == _featureSearchNo) FilterFeatures(); }, TimeSpan.FromMilliseconds(110));   // not at every letter while typing fast
        };
        var head = new StackPanel { Spacing = 8, Margin = new(side, 12, side, 8), MaxWidth = 900, Children = { back, title, _featureSearch } };
        _features!.Children.Add(head);

        var leave = new Button { Content = L("Alle Funktionen zeigen"), Classes = { "tinted" }, HorizontalAlignment = HorizontalAlignment.Left };
        leave.Click += async (_, _) => { await LeaveEasyModeAsync(); _featureEasy!.IsVisible = Easy; };
        _featureEasy = new Border
        {
            Classes = { "section" }, Padding = new(14, 10), IsVisible = Easy,
            Child = new StackPanel { Spacing = 8, Children = { new TextBlock { Text = L("Der Einfach-Modus ist an und blendet viele Knöpfe aus."), TextWrapping = TextWrapping.Wrap }, leave } },
        };
        _featureNone = new TextBlock { Text = L("Nichts gefunden. Versuch es mit einem anderen oder kürzeren Wort."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new(4, 4) };
        _featureAll = new StackPanel { Spacing = 10 };
        _featureHits = new StackPanel { Spacing = 10, IsVisible = false };
        _featureScroll = new ScrollViewer
        {
            Content = new StackPanel { Spacing = 10, Margin = new(side, 2, side, 16), MaxWidth = 900, Children = { _featureEasy, _featureNone, _featureHits, _featureAll } },
        };
        Grid.SetRow(_featureScroll, 1);
        _features.Children.Add(_featureScroll);
        _featureCount.Text = L("{0} Funktionen", FeatureGuide.All.Count);

        // the first categories at once, the rest while the page already stands (some hundred rows are a noticeable wait on a phone)
        var categories = FeatureGuide.All.GroupBy(f => f.Category).ToList();
        void Add(int i)
        {
            if (i >= categories.Count) return;
            var section = Section(L(categories[i].Key), FeatureIcon(i), FeatureRows(categories[i], false), key: "feature:" + categories[i].Key);
            section.Body.Padding = new(2, 0, 2, 4);
            section.SetCount(categories[i].Count());
            _featureAll.Children.Add(section.Root);
            if (i < 1) Add(i + 1); else Dispatcher.UIThread.Post(() => Add(i + 1), DispatcherPriority.Background);
        }
        Add(0);
    }

    /// <summary>The symbols of the categories, in the order of the collection.</summary>
    static string FeatureIcon(int category) => ((string[])
        [IcoBook, IcoLanguages, IcoEye, "M11 5L6 9H2v6h4l5 4z M15.5 8.5a5 5 0 0 1 0 7 M19 5a10 10 0 0 1 0 14", IcoMark, IcoNote, IcoFind, IcoSchool, IcoPin, IcoDoc, IcoScreen, IcoList, IcoUsers,
            IcoKey, IcoSave, IcoSettings, "M8 2h8a2 2 0 0 1 2 2v16a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2z M11 18h2"]).ElementAtOrDefault(category) ?? IcoGrid;

    void FilterFeatures()
    {
        var typed = !string.IsNullOrWhiteSpace(_featureSearch!.Text);
        _featureAll!.IsVisible = !typed;
        _featureHits!.IsVisible = typed;
        _featureHits.Children.Clear();
        var found = FeatureGuide.Find(_featureSearch.Text, IsPhone);
        if (typed && found.Count > 0) _featureHits.Children.Add(new Border { Classes = { "section" }, Child = FeatureRows(found, true) });
        _featureNone!.IsVisible = found.Count == 0;
        _featureCount!.Text = typed ? L("{0} von {1} Funktionen", found.Count, FeatureGuide.All.Count) : L("{0} Funktionen", found.Count);
        _featureScroll!.Offset = default;
    }

    StackPanel FeatureRows(IEnumerable<Feature> features, bool found)
    {
        var rows = new StackPanel();
        foreach (var f in features)
        {
            if (rows.Children.Count > 0)
            {
                var line = new Border { Height = 1, Margin = new(12, 0) };
                line.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsBorder"));
                rows.Children.Add(line);
            }
            rows.Children.Add(FeatureRow(f, found));
        }
        // the only hit is what was looked for: it stands open
        if (found && rows.Children is [StackPanel { Children: [Button only] }]) only.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return rows;
    }

    /// <summary>The name of a feature; a click opens what there is to know about it right under it.</summary>
    Control FeatureRow(Feature f, bool found)
    {
        var chevron = new Icon { Data = Geo(IcoChevron), IconSize = 14, Opacity = 0.5, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = RelativePoint.Center };
        var title = new TextBlock { Text = L(f.Title), FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap };
        var texts = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 0), Children = { title } };
        if (found) texts.Children.Add(new TextBlock { Text = L(f.Category), Classes = { "caption" } });
        Grid.SetColumn(chevron, 1);
        var button = new Button { Classes = { "listrow" }, Content = new Grid { ColumnDefinitions = new("*,Auto"), Children = { texts, chevron } } };
        AutomationProperties.SetName(button, L(f.Title));
        var whole = new StackPanel { Children = { button } };
        Control? more = null;
        button.Click += (_, _) =>
        {
            if (more is null) whole.Children.Add(more = FeatureDetails(f)); else more.IsVisible = !more.IsVisible;
            chevron.RenderTransform = TransformOperations.Parse(more.IsVisible ? "rotate(90deg)" : "rotate(0deg)");
            title.FontWeight = more.IsVisible ? FontWeight.SemiBold : FontWeight.Medium;
            if (more.IsVisible) AnimateIn(more, 0, -6);
        };
        return whole;
    }

    Control FeatureDetails(Feature f)
    {
        var panel = new StackPanel { Spacing = 9, Margin = new(12, 0, 12, 13) };
        panel.Children.Add(new TextBlock { Text = L(f.Text), TextWrapping = TextWrapping.Wrap, LineHeight = 21 });

        Control Fact(string label, string value)
        {
            var name = new TextBlock { Text = label, Classes = { "caption" }, FontWeight = FontWeight.SemiBold, MinWidth = 44, Margin = new(0, 1, 10, 0) };
            var text = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(text, 1);
            return new Grid { ColumnDefinitions = new("Auto,*"), Children = { name, text } };
        }
        panel.Children.Add(Fact(L("Wo"), string.Join(" › ", FeatureGuide.Way(f, IsPhone).Select(L))));
        if (!IsPhone && FeatureKeys(f) is { Length: > 0 } keys) panel.Children.Add(Fact(L("Tasten"), keys));

        var here = f.Here(IsPhone, OperatingSystem.IsWindows(), OperatingSystem.IsIOS());
        if (f.On != FeatureOn.Everywhere)
            panel.Children.Add(new TextBlock
            {
                Classes = { "caption" },
                Text = f.On switch { FeatureOn.Windows => L("Nur unter Windows"), FeatureOn.Linux => L("Nur unter Linux"), FeatureOn.Phone => L("Nur am Handy"), FeatureOn.IPhone => L("Nur am iPhone"), _ => L("Nur am Computer") },
            });
        if (here && FeatureAction(f.Go) is { } go)
        {
            var open = new Button { Content = f.Go == "cmd:text" ? L("Zum Text") : L("Öffnen"), Classes = { "tinted" }, HorizontalAlignment = HorizontalAlignment.Left };
            open.Click += (_, _) => go();
            panel.Children.Add(open);
        }
        return panel;
    }

    /// <summary>The keys of a feature as the user has set them ("Strg + K").</summary>
    string FeatureKeys(Feature f) => string.Join(", ", f.Keys.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(k => k[0] != '@' ? k : _keyActions.FirstOrDefault(a => a.Id == k[1..]) is { } a ? GestureOf(a) : "")
        .Where(g => g.Length > 0).Select(Pretty));

    /// <summary>What the "open" button of a feature does; null when there is nothing to open (or the place is not known: a test looks for that).</summary>
    internal Action? FeatureAction(string go)
    {
        if (go.Split(':', 2) is not [var kind, var what]) return null;
        switch (kind)
        {
            case "url": return () => OpenUrl(what);
            case "set" when what.StartsWith("area:", StringComparison.Ordinal):
                var area = Array.FindIndex(SettingsAreas, a => a.Name == what[5..]);
                return area < 0 ? null : () => { OpenWork(GroupOf(SettingsTab)!, SettingsTab); if (_settingsSearch is { } s) s.Text = ""; ShowSettingsArea(area); };
            case "set": return this.FindControl<Control>(what) is { } control ? () => ShowSetting(control) : null;
            case "tab" when what is "own" or "keep": return () => ShowOwn(what == "keep" ? SavedKind.Bookmark : null);
            case "tab":
                int? tab = what switch
                {
                    "search" => 0, "verse" => GuideTab, "basic" => GrundtextTab, "word" => 3, "xref" => 4, "occ" => 5, "notes" => 2, "explorer" => ExplorerTab,
                    "quick" => QuickTab, "docs" => KnowledgeTab, "materials" => MaterialsTab, "live" => LiveTab, "archive" => ArchiveTab, "roles" => RolesTab, "queue" => 6, "todos" => 7, "prayer" => PrayerTab,
                    "plans" => PlanTab, "memory" => MemoryTab, "sermon" => SermonTab, "stats" => StatsTab, "together" => CollabTab, "ai" => AiTab, "pericope" => PericopeTab, "echoes" => EchoTab,
                    "sentence" => SentenceTab, "analysis" => AnalysisTab, "synopsis" => SynopsisTab, "strong" => StrongTab, "languages" => LearnTab, "settings" => SettingsTab,
                    "handbook" => HandbookTab, "measures" => 14, "lexicon" => LexiconTab, _ => null,
                };
                return tab is { } t ? () => RevealSideTab(t) : null;
        }
        if (kind != "cmd") return null;
        static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        // what lies over the reading text or begins there: the text first, then the tool
        Action Over(Action act) => () => { ShowReader(); DispatcherTimer.RunOnce(act, TimeSpan.FromMilliseconds(350)); };
        return what switch
        {
            "home" => ShowHome,
            "text" => ShowReader,
            "palette" => OpenPalette,
            "split" => () => SplitTopBtn.IsChecked = SplitTopBtn.IsChecked != true,
            "quiet" => ShowQuiet,
            "trash" => OpenTrash,
            "chiasm" => () => _ = ShowChiasmFinderAsync(),
            "report" => () => _ = ShowChapterReportAsync(),
            "keywords" => Over(ShowKeywordList),
            "edits" => () => _ = ShowVerseEditsAsync(),
            "translate" => () => _ = ShowTranslateAsync(),
            "graph" => () => _ = ShowGraphAsync(),
            "otnt" => async () => { await ShowGraphAsync(); GraphPane.ShowOtNt(); },
            "map" => () => _ = ShowMapAsync(),
            "timeline" => () => Click(TimelineBtn),
            "family" => () => Click(FamilyBtn),
            "globe" => () => _ = ShowWonderAsync(Wonder.Globe),
            "lineage" => () => _ = ShowWonderAsync(Wonder.Lineage),
            "art" => () => _ = ShowWonderAsync(Wonder.Art),
            "rooms" => () => _ = ShowWonderAsync(Wonder.Rooms),
            "canvas" => () => _ = ShowWonderAsync(Wonder.Canvas),
            "thoughts" => () => _ = ShowWonderAsync(Wonder.Thoughts),
            "knowledge" => ShowKnowledgeGraph,
            "timer" => () => ShowTimerFlyout(ClockChip.IsVisible ? ClockChip : StatusBar),
            "present" => () => _ = ProjectChosenVersesAsync(),
            "keys" => ShowKeysWindow,
            "whatsnew" => () => _ = ShowWhatsNewAsync(),
            "myfeedback" => () => OpenMyFeedback(),
            "messages" => ShowMessageCenter,
            "quiz" => ShowQuiz,
            "intro" => Over(() => _ = ShowIntroAsync()),
            "tour" => Over(StartTour),
            "deeptour" => Over(() => StartDeepTour()),
            _ => null,
        };
    }
}
