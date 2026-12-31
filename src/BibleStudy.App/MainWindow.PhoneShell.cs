using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Styling;

namespace BibleStudy.App;

/// <summary>
/// The shell of the program on a phone. It is not the desktop made smaller: the reading screen has one slim bar on top (back, where I am,
/// translation, chapter back / forward) and a navigation bar at the bottom (read, search, tools, collection, more). Everything else that the
/// desktop shows as rows of buttons lives in two sheets that come up from the bottom: "Tools" (what I can do with this chapter) and "More"
/// (the areas of the program and its settings). The buttons of the desktop stay where they are, folded to nothing: they hold the logic and the
/// sheets press them, so every function is still there.
/// </summary>
public partial class MainWindow
{
    bool _shellOn;
    Grid? _sheetLayer;
    Border? _sheetBox;
    StackPanel? _sheetBody;
    TextBlock? _sheetTitle;
    Border? _pBar, _pNav;
    Button? _pBack, _pTitle, _pTrans, _pPrev, _pNext;
    TextBlock? _pTitleText, _pTransText;
    readonly Dictionary<string, Button> _navBtns = [];
    DispatcherTimer? _shellTimer;

    static Geometry Geo(string path) => Geometry.Parse(path);

    // ---- building ---------------------------------------------------------------------------------------------------------

    void EnsurePhoneShell()
    {
        if (_pBar is not null) return;
        if (TopBar.Parent is not DockPanel dock) return;

        // the layer for the sheets lies over the whole screen
        _sheetLayer = BuildSheetLayer();
        var parent = dock.Parent;
        var host = new Grid();
        if (parent is Panel p)
        {
            var at = p.Children.IndexOf(dock);
            p.Children.RemoveAt(at);
            host.Children.Add(dock);
            host.Children.Add(_sheetLayer);
            p.Children.Insert(at, host);
        }
        else if (parent is ContentControl cc)
        {
            cc.Content = null;
            host.Children.Add(dock);
            host.Children.Add(_sheetLayer);
            cc.Content = host;
        }
        else if (parent is Avalonia.Controls.Presenters.ContentPresenter)
        {
            // the window shows its content through a presenter: the window itself holds it
            Content = null;
            host.Children.Add(dock);
            host.Children.Add(_sheetLayer);
            Content = host;
        }
        else return;

        InstallPhoneStyles();
        HookShortHints();
        _pBar = BuildPhoneBar();
        _pNav = BuildPhoneNav();
        // the room kept free above the floating bar follows it: it goes with the keyboard and is lower on a phone held across
        _pNav.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty || e.Property == BoundsProperty) QueueGlassFloat(); };
        DockPanel.SetDock(_pNav, Dock.Bottom);
        DockPanel.SetDock(_pBar, Dock.Top);
        dock.Children.Insert(0, _pNav);
        dock.Children.Insert(0, _pBar);

        _shellTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _shellTimer.Tick += (_, _) => RefreshPhoneShell();
        _shellTimer.Start();
    }

    Button IconButton(string path, string tip, Action click, double size = 44)
    {
        var b = new Button
        {
            Classes = { "tool" }, Width = size, Height = size, Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Content = new Icon { Data = Geo(path), IconSize = 22 },
        };
        ToolTip.SetTip(b, tip);
        Avalonia.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    Border BuildPhoneBar()
    {
        _pBack = IconButton("M3 12a9 9 0 1 0 3-6.7 M3 4v5h5 M12 7v5l3 2", L("Zuletzt gelesen"), () => { if (!OnPhoneBack()) _ = GoBackAsync(); });
        _pTitleText = new TextBlock { FontSize = 18, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        _pTitle = new Button
        {
            Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Height = 44, Padding = new Thickness(8, 0),
            Content = new DockPanel
            {
                LastChildFill = true,
                Children =
                {
                    Docked(new Icon { Data = Geo("M6 9l6 6 6-6"), IconSize = 16, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) }, Avalonia.Controls.Dock.Right),
                    _pTitleText,
                },
            },
        };
        _pTitle.Click += (_, _) => { if (ReaderBrowsing()) ShowBookPicker(_pTitle, _pTitle); };
        _pTransText = new TextBlock { FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 90, TextTrimming = TextTrimming.CharacterEllipsis };
        _pTrans = new Button { Classes = { "ghost" }, Height = 36, MinHeight = 0, Padding = new Thickness(10, 0), Content = _pTransText };
        ToolTip.SetTip(_pTrans, L("Übersetzung wählen"));
        _pTrans.Click += (_, _) => ShowTranslationPicker(_pTrans);
        _pPrev = IconButton("M15 18l-6-6 6-6", L("Voriges Kapitel"), () => PrevBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), 40);
        _pNext = IconButton("M9 18l6-6-6-6", L("Nächstes Kapitel"), () => NextBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), 40);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"), Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        void Add(Control c, int col) { Grid.SetColumn(c, col); grid.Children.Add(c); }
        Add(_pBack, 0); Add(_pTitle, 1); Add(_pTrans, 2); Add(_pPrev, 3); Add(_pNext, 4);
        var bar = new Border { Child = grid, Height = 52, BorderThickness = new Thickness(0, 0, 0, 1) };
        bar.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        bar.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        return bar;
    }

    static T Docked<T>(T c, Dock d) where T : Control { DockPanel.SetDock(c, d); return c; }

    Border BuildPhoneNav()
    {
        var items = new (string Key, string Label, string Icon, Action Do)[]
        {
            ("read", L("Lesen"), "M2 3h6a4 4 0 0 1 4 4v14a3 3 0 0 0-3-3H2z M22 3h-6a4 4 0 0 0-4 4v14a3 3 0 0 1 3-3h7z", () => { ShowSheet(null); ShowReader(); }),
            ("search", L("Suche"), "M3 11a8 8 0 1 0 16 0a8 8 0 1 0-16 0z M21 21l-4.3-4.3", () => PhoneGoto("Suchen")),
            ("tools", L("Werkzeuge"), "M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.77-3.77a6 6 0 0 1-7.94 7.94l-6.91 6.91a2.12 2.12 0 0 1-3-3l6.91-6.91a6 6 0 0 1 7.94-7.94z", ShowToolsSheet),
            ("marks", L("Notizen"), "M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M7 13h6", () => PhoneGoto("Notizen")),
            ("more", L("Mehr"), "M4 6h16 M4 12h16 M4 18h16", ShowMoreSheet),
        };
        var grid = new UniformGrid { Rows = 1, Columns = items.Length };
        foreach (var it in items)
        {
            var label = new TextBlock { Text = it.Label, FontSize = 11, FontWeight = FontWeight.Medium, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
            var b = new Button
            {
                Classes = { "rail" }, Height = 58, Margin = new Thickness(2, 3),
                Content = new StackPanel { Spacing = 3, Children = { new Icon { Data = Geo(it.Icon), IconSize = 22, HorizontalAlignment = HorizontalAlignment.Center }, Fitted(label) } },
            };
            Avalonia.Automation.AutomationProperties.SetName(b, it.Label);
            var act = it.Do;
            b.Click += (_, _) => act();
            _navBtns[it.Key] = b;
            grid.Children.Add(b);
        }
        // a finger that slides along the bar and lifts over another tab opens that tab (as the tab bar of iOS); the pressed button holds the
        // finger and would otherwise do nothing, so the tab under the finger is found by its place
        grid.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.Pointer.Type != Avalonia.Input.PointerType.Touch) return;
            var p = e.GetPosition(grid);
            var from = (e.Source as Visual)?.FindAncestorOfType<Button>(true);
            var under = _navBtns.Values.FirstOrDefault(b => b.TranslatePoint(default, grid) is { } at && p.X >= at.X && p.X < at.X + b.Bounds.Width && p.Y >= at.Y - 24 && p.Y <= at.Y + b.Bounds.Height + 24);
            if (under is null || under == from) return;
            e.Handled = true;
            under.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }, RoutingStrategies.Tunnel, true);
        var nav = new Border { Classes = { "phonenav" }, Child = WithReadingWash(grid, default, tabs: true), BorderThickness = new Thickness(0, 1, 0, 0) };
        nav.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        nav.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        return nav;
    }

    // ---- the sheet that comes up from below ----------------------------------------------------------------------------------

    Border? _sheetScrim;
    static readonly IBrush ScrimBrush = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));

    Grid BuildSheetLayer()
    {
        var scrim = _sheetScrim = new Border { Background = ScrimBrush };
        scrim.PointerPressed += (_, e) => { CloseSheet(); e.Handled = true; };
        _sheetTitle = new TextBlock { FontSize = 17, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        var close = IconButton("M18 6L6 18 M6 6l12 12", L("Schließen"), CloseSheet, 44);
        var head = new DockPanel { Height = 48, LastChildFill = true };
        DockPanel.SetDock(close, Avalonia.Controls.Dock.Right);
        head.Children.Add(close);
        head.Children.Add(_sheetTitle);
        _sheetBody = new StackPanel { Spacing = 6, Margin = new Thickness(12, 0, 12, 16) };
        var scroll = new ScrollViewer { Content = _sheetBody, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var box = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(head, Avalonia.Controls.Dock.Top);
        box.Children.Add(head);
        box.Children.Add(scroll);
        _sheetBox = new Border
        {
            Child = box, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(20, 20, 0, 0), BorderThickness = new Thickness(0, 1, 0, 0),
        };
        // the ground of the sheet is the darker page colour, its groups sit on it in the bar colour (as the grouped sheets of iOS; Elias found
        // the lighter ground too bright)
        _sheetBox.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsBackground"));
        _sheetBox.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        var layer = new Grid { IsVisible = false, ZIndex = 400 };
        layer.Children.Add(scrim);
        layer.Children.Add(_sheetBox);
        return layer;
    }

    /// <summary>Where closing the sheet goes back to (the font size goes back to the tools it was opened from); null: to what was below.</summary>
    Action? _sheetReturn;

    /// <summary>The sheet is closed with its cross, a tap beside it or the back key: back to the sheet it came from, if any.</summary>
    void CloseSheet()
    {
        var back = _sheetReturn;
        ShowSheet(null);
        if (back is not null) Dispatcher.UIThread.Post(back, DispatcherPriority.Background);
    }

    /// <summary>Shows the sheet with the content, or closes it (null).</summary>
    void ShowSheet(string? title, params Control[] content)
    {
        _sheetReturn = null;
        if (_sheetLayer is null || _sheetBody is null || _sheetBox is null) return;
        if (title is null && SlideSheetAway()) return;
        if (title is null) { _sheetLayer.IsVisible = false; _sheetBody.Children.Clear(); return; }
        _sheetGeneration++;   // a sheet that is shown while the last one still slides away stays
        var wasOpen = _sheetLayer.IsVisible && _sheetLayer.IsHitTestVisible;   // (not one that is just sliding away)
        _sheetLayer.IsHitTestVisible = true;
        _sheetTitle!.Text = title;
        if (_sheetScrim is { } scrim) scrim.Background = ScrimBrush;
        _sheetBody.Children.Clear();
        foreach (var c in content) _sheetBody.Children.Add(c);
        _sheetBox.MaxHeight = Math.Max(260, Bounds.Height * 0.82);
        _sheetLayer.IsVisible = true;
        if (!wasOpen && _sheetBody.Parent is ScrollViewer sv) sv.Offset = default;   // a new sheet starts at its top (it opened where the last one was scrolled to)
        if (wasOpen) { Stagger(_sheetBody.Children.OfType<Control>(), 25); return; }   // one sheet to the next: only its content moves
        FadeScrim(0, instant: true);
        FadeScrim(1);
        AnimateIn(_sheetBox, 0, Math.Max(120, Bounds.Height * 0.25));   // from below the screen edge, as an iPhone sheet comes up
    }

    int _sheetGeneration;

    /// <summary>Closing: the sheet slides down and the shade fades, then the layer goes. False when there is nothing to animate (the plain way then).</summary>
    bool SlideSheetAway()
    {
        if (_sheetLayer is not { } layer || _sheetBody is not { } body || _sheetBox is not { } box || !layer.IsVisible) return false;
        if (!layer.IsHitTestVisible) return true;   // already sliding away
        var generation = ++_sheetGeneration;
        layer.IsHitTestVisible = false;   // what lies below can be touched at once, while the sheet still slides away
        FadeScrim(0);
        AnimateOut(box, 0, Math.Max(80, box.Bounds.Height * 0.6), () =>
        {
            if (generation != _sheetGeneration) return;   // another sheet came up meanwhile
            layer.IsVisible = false; body.Children.Clear();
        });
        return true;
    }

    /// <summary>The dark shade behind the sheet fades in and out with it instead of snapping.</summary>
    void FadeScrim(double to, bool instant = false)
    {
        if (_sheetScrim is not { } scrim) return;
        scrim.Transitions = instant || !_settings.Animations ? null : [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(220), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }];
        scrim.Opacity = to;
    }

    static string TipLabel(Control c)
    {
        var tip = ToolTip.GetTip(c) as string ?? "";
        var cut = tip.IndexOfAny([':', '(', ',', '\n']);
        return (cut > 0 ? tip[..cut] : tip).Trim();
    }

    /// <summary>The press of a button of the desktop bars, as if it had been clicked (a switch is turned over first).</summary>
    void PressButton(Control c)
    {
        if (c is ToggleButton t) t.IsChecked = t.IsChecked != true;
        c.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    /// <summary>A symbol for the buttons of the desktop bars that show only a word or a colour dot.</summary>
    Geometry FallbackIcon(Control source) => Geo(
        source == QuickMarkBtn ? "M12 20h9 M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z"
        : source == ModeTopBtn ? "M4 21v-7 M4 10V3 M12 21v-9 M12 8V3 M20 21v-5 M20 12V3 M1 14h6 M9 8h6 M17 16h6"
        : "M12 12m-3 0a3 3 0 1 0 6 0a3 3 0 1 0-6 0");

    /// <summary>The font size as a small bar at the bottom: the text above stays in sight while it changes.</summary>
    void ShowFontBar()
    {
        var value = new TextBlock { FontSize = 15, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        void Show() => value.Text = $"{FontSlider.Value:0}";
        Button Step(string text, double size, int by)
        {
            var b = new Button { Content = new TextBlock { Text = text, FontSize = size, FontWeight = FontWeight.SemiBold }, Width = 72, Height = 48, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
            b.Click += (_, _) => { FontSlider.Value = Math.Clamp(FontSlider.Value + by, FontSlider.Minimum, FontSlider.Maximum); Show(); };
            return b;
        }
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(4, 0, 4, 4) };
        var minus = Step("A−", 14, -1); var plus = Step("A+", 20, 1);
        Grid.SetColumn(value, 1); Grid.SetColumn(plus, 2);
        row.Children.Add(minus); row.Children.Add(value); row.Children.Add(plus);
        Show();
        ShowSheet(L("Schriftgröße"), row);
        _sheetReturn = ShowToolsSheet;   // closed again, the tools come back: the font size was one step in them
        if (_sheetScrim is { } s) s.Background = Brushes.Transparent;   // the reading text stays bright behind it
    }

    /// <summary>Opens the side panel on a group (search, collection …); a second press on the open group closes it again.</summary>
    void PhoneGoto(string groupName)
    {
        ShowSheet(null);
        var btn = Rail.Children.OfType<Button>().FirstOrDefault(b => b.Tag is NavGroup g && g.Name == K(groupName));
        if (btn is null) return;
        if (SideShown && btn.Classes.Contains("active")) { SetPanelOpen(false); return; }
        btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        // on the phone the notes open on "Alles": remembered verses, notes, marks and documents in one list, the newest on top
        if (groupName == "Notizen" && SideTabs.SelectedIndex != BookmarksTab) SideTabs.SelectedIndex = BookmarksTab;
    }

    // ---- state ------------------------------------------------------------------------------------------------------------

    /// <summary>The reading screen is shown (not the side panel, not a tool, not the start page).</summary>
    bool ReaderBrowsing() => !SidePanel.IsVisible && _activeWork is null && ReaderHost.IsVisible;

    void ApplyPhoneShell()
    {
        var on = _phone;
        if (on) EnsurePhoneShell();
        _shellOn = on && _pBar is not null;
        if (_pBar is null || _pNav is null) return;
        _pBar.IsVisible = _pNav.IsVisible = on;
        // the bars of the desktop keep their buttons (they hold the logic and are the places menus open at) but take no room
        foreach (var b in new Border[] { TopBar, TabBar, ReadBar, StatusBar })
        {
            b.MaxHeight = on ? 0 : double.PositiveInfinity;
            b.ClipToBounds = on;
            b.IsHitTestVisible = !on;
        }
        // the rail of the side panel gives way to the bottom bar and the "More" sheet
        if (RailTrack.Parent?.Parent is Border railBorder) railBorder.IsVisible = !on;
        if (!on) ShowSheet(null);
        ApplyGlassLook();
        RepaintReadingWashes();
        RefreshPhoneShell();
    }

    bool _audioRows;

    /// <summary>
    /// The player of the audio Bible and of reading aloud is made for the width of a computer: on a phone its slider, its time and the ✕ that ends it
    /// lay beyond the right edge. There the buttons take the first row, the slider and the time the second, what is read the third.
    /// </summary>
    void FitAudioBar(bool phone)
    {
        if (_audioRows == phone) return;
        _audioRows = phone;
        void Put(Control c, int row, int col, int cols = 1) { Grid.SetRow(c, row); Grid.SetColumn(c, col); Grid.SetColumnSpan(c, cols); }
        AudioGrid.RowDefinitions = new RowDefinitions(phone ? "Auto,Auto,Auto" : "Auto");
        AudioGrid.ColumnDefinitions = new ColumnDefinitions(phone ? "*,Auto" : "Auto,*,Auto,Auto,Auto");
        AudioGrid.ColumnSpacing = phone ? 6 : 12;
        AudioBar.Padding = phone ? new Thickness(8, 6) : new Thickness(16, 6);
        AudioSpeedBtn.MinWidth = phone ? 84 : 104; AudioSpeedBtn.Padding = new Thickness(phone ? 4 : 10, 0);
        AudioKeys.Spacing = phone ? 2 : 4; AudioSlowerBtn.Margin = new Thickness(phone ? 0 : 8, 0, 0, 0);
        AudioPrevBtn.Width = AudioNextBtn.Width = phone ? 32 : 36;
        AudioKeys.HorizontalAlignment = phone ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        AudioTitle.Margin = phone ? new Thickness(8, 0) : default;
        Put(AudioKeys, 0, 0);
        if (phone) { Put(AudioCloseBtn, 0, 1); Put(AudioSlider, 1, 0); Put(AudioTime, 1, 1); Put(AudioTitle, 2, 0, 2); }
        else { Put(AudioSlider, 0, 1); Put(AudioTime, 0, 2); Put(AudioTitle, 0, 3); Put(AudioCloseBtn, 0, 4); }
    }

    void RefreshPhoneShell()
    {
    WrapOpenAreas();
        if (!_shellOn || _pTitleText is null || _pBack is null || _pTrans is null || _pPrev is null || _pNext is null || _pTitle is null) return;
        // a phone held across is only about 360 high: the bars shrink (the labels of the bottom bar go)
        var low = Bounds.Height < 480;
        // while the keyboard is up the bottom bar goes, as in other apps: the room above the keyboard belongs to what one types in
        var typing = TopLevel.GetTopLevel(this)?.InputPane is { State: Avalonia.Controls.Platform.InputPaneState.Open };
        // the editor of the notes only once a verse is chosen: before, it is an empty box with buttons above the list
        var noting = _noteRef is not null;
        if (NoteEditor.IsVisible != noting) { NoteEditor.IsVisible = noting; if (NoteSaveBtn.Parent is Control noteButtons) noteButtons.IsVisible = noting; }
        if (_pNav is { } navBar && navBar.IsVisible == typing) navBar.IsVisible = !typing;
        if (_pBar is { } pb) pb.Height = low ? 44 : 52;
        foreach (var nb in _navBtns.Values) { nb.Height = low ? 40 : 58; if (nb.Content is StackPanel { Children: [_, Control lb] }) lb.IsVisible = !low; }
        var reader = ReaderBrowsing();
        string title;
        if (SidePanel.IsVisible) title = SideGroupTitle();
        else if (_activeWork is not null && _windows.TryGetValue(_activeWork, out var w)) title = L(w.Title);
        else if (Home.IsVisible) title = L("Bibel");
        else if (WonderPane is { IsVisible: true, Content: TranslateView }) title = L("Meine Übersetzung");
        else if (WonderPane is { IsVisible: true, Content: ThoughtView }) title = L("Gedankengang");
        else title = BookBtnText();
        if (_pTitleText.Text != title) _pTitleText.Text = title;
        _pTrans.IsVisible = _pPrev.IsVisible = _pNext.IsVisible = reader;
        var tr = TranslationBox.SelectedItem is BibleStudy.Core.Models.TranslationInfo t ? t.ShortName : "";
        if (_pTransText!.Text != tr) _pTransText.Text = tr;
        // the back arrow: only where there is something to go back to
        _pBack.IsVisible = SidePanel.IsVisible || _activeWork is not null || !reader || BackBtn.IsEnabled;
        _pTitle.IsHitTestVisible = reader;
        // the bottom bar shows where one is: reading, the search, the bookmarks, or one of the areas under "Mehr" (a work tab, a tab of the
        // side panel, the settings). It said "Lesen" on nearly every screen.
        var sideGroup = SidePanel.IsVisible ? NavGroups.FirstOrDefault(g => g.Tabs.Any(t => t.Index == SideTabs.SelectedIndex)) : null;
        var inSearch = sideGroup?.Name == K("Suchen");
        var inMarks = sideGroup?.Name == K("Notizen");
        var elsewhere = (SidePanel.IsVisible && !inSearch && !inMarks) || (!SidePanel.IsVisible && _activeWork is not null);
        void Mark(string key, bool active) { if (_navBtns.TryGetValue(key, out var b) && b.Classes.Contains("active") != active) b.Classes.Set("active", active); }
        Mark("read", !SidePanel.IsVisible && _activeWork is null);
        Mark("search", inSearch);
        Mark("marks", inMarks);
        Mark("tools", false); Mark("more", elsewhere);
    }

    string BookBtnText()
    {
        var book = BookBox.SelectedItem is BibleStudy.Core.Models.BookInfo b ? b.CommonName : L("Buch");
        return book + " " + (int)(ChapterBox.Value ?? 1);
    }

    string SideGroupTitle()
    {
        var group = NavGroups.FirstOrDefault(g => g.Tabs.Any(t => t.Index == SideTabs.SelectedIndex));
        return group is null ? L("Suche") : RailName(group.Name);
    }
}

public partial class MainWindow
{
    string? _wrappedWork;
    int _wrappedSide = -1;

    /// <summary>
    /// A row made for a desktop (a label, then a box 200 wide, then a button) is wider than a phone: it becomes a wrapping row, so what does not fit
    /// goes to the next line instead of out of the screen. Only plain rows are touched (a row the program holds by name keeps its panel).
    /// </summary>
    void WrapRows(Control root)
    {
        StackLabelGrids(root);
        // a line of text made for a wide window wraps instead of being cut (labels inside buttons, boxes and tab heads keep their one line)
        foreach (var tb in root.GetLogicalDescendants().OfType<TextBlock>())
            if (tb.TextWrapping == TextWrapping.NoWrap && tb.TextTrimming == TextTrimming.None && tb.GetType() == typeof(TextBlock)
                && !tb.GetLogicalAncestors().Any(a => a is Button or ComboBox or TabItem or ToggleButton or MenuItem))
                tb.TextWrapping = TextWrapping.Wrap;
        foreach (var sp in root.GetLogicalDescendants().OfType<StackPanel>().Where(s => s.Orientation == Orientation.Horizontal && s.Name is null && s.GetType() == typeof(StackPanel)).ToList())
        {
            if (sp.Children.Count < 2 || sp.Children.Any(c => c is Icon || c is TextBox { AcceptsReturn: true })) continue;
            if (sp.Parent is not Panel and not Border) continue;
            var wrap = new WrapPanel { ItemSpacing = Math.Max(4, sp.Spacing), LineSpacing = 6, Margin = sp.Margin, HorizontalAlignment = sp.HorizontalAlignment, VerticalAlignment = sp.VerticalAlignment, IsVisible = sp.IsVisible, Tag = sp.Tag };
            DockPanel.SetDock(wrap, DockPanel.GetDock(sp));
            var kids = sp.Children.ToList();
            sp.Children.Clear();
            foreach (var k in kids) wrap.Children.Add(k);
            if (sp.Parent is Panel p) { var at = p.Children.IndexOf(sp); p.Children[at] = wrap; if (Grid.GetColumn(sp) is var col && col != 0) Grid.SetColumn(wrap, col); if (Grid.GetRow(sp) is var row && row != 0) Grid.SetRow(wrap, row); }
            else if (sp.Parent is Border b) b.Child = wrap;
        }
    }

    void WrapOpenAreas()
    {
        if (!_shellOn) return;
        if (SidePanel.IsVisible && SideTabs.SelectedIndex != _wrappedSide && SideTabs.SelectedItem is TabItem { Content: Control sideContent }) { _wrappedSide = SideTabs.SelectedIndex; WrapRows(sideContent); }
        if (_activeWork == _wrappedWork) return;
        _wrappedWork = _activeWork;
        if (_activeWork is not null) WrapRows(WorkHost);
    }
}

public partial class MainWindow
{
    /// <summary>A grid of a label column (170 wide) and a column of a box: on a phone the box goes below its label, the column is the width of the screen.</summary>
    void StackLabelGrids(Control root)
    {
        foreach (var g in root.GetLogicalDescendants().OfType<Grid>().ToList())
        {
            if (g.ColumnDefinitions.Count != 2 || g.ColumnDefinitions[0].Width.GridUnitType == GridUnitType.Star || g.ColumnDefinitions[1].Width.GridUnitType != GridUnitType.Star) continue;
            if (g.ColumnDefinitions[0].Width.Value < 60 || g.Children.Any(c => Grid.GetColumnSpan(c) > 1 || Grid.GetRowSpan(c) > 1)) continue;
            var rows = g.Children.Count == 0 ? 0 : g.Children.Max(c => Grid.GetRow(c)) + 1;
            g.ColumnDefinitions = new ColumnDefinitions("*");
            g.RowDefinitions = new RowDefinitions(string.Join(",", Enumerable.Repeat("Auto", rows * 2)));
            foreach (var c in g.Children)
            {
                Grid.SetRow(c, Grid.GetRow(c) * 2 + Grid.GetColumn(c));
                Grid.SetColumn(c, 0);
                if (c is Control ctl && ctl.HorizontalAlignment == HorizontalAlignment.Stretch) ctl.HorizontalAlignment = HorizontalAlignment.Left;
            }
        }
    }
}

public partial class MainWindow
{
    bool _phoneStyled;

    /// <summary>
    /// Rules that hold only on a phone: the text of a button wraps instead of running out of it, a box shows "…" when its text is longer than
    /// the box, the hint text of an empty field too. On a desktop the window is wide enough for one line.
    /// </summary>
    void InstallPhoneStyles()
    {
        if (_phoneStyled || Application.Current is not { } app) return;
        _phoneStyled = true;
        var styles = new Avalonia.Styling.Styles
        {
            new Avalonia.Styling.Style(x => x.Is<Button>().Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"))
            { Setters = { new Avalonia.Styling.Setter(Avalonia.Controls.Presenters.ContentPresenter.TextWrappingProperty, TextWrapping.Wrap) } },
            new Avalonia.Styling.Style(x => x.Is<Button>().Child().OfType<StackPanel>().Child().OfType<TextBlock>())
            { Setters = { new Avalonia.Styling.Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap) } },
            new Avalonia.Styling.Style(x => x.Is<CheckBox>().Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>())
            { Setters = { new Avalonia.Styling.Setter(Avalonia.Controls.Presenters.ContentPresenter.TextWrappingProperty, TextWrapping.Wrap) } },
            new Avalonia.Styling.Style(x => x.OfType<ComboBox>().Descendant().OfType<TextBlock>())
            { Setters = { new Avalonia.Styling.Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis) } },
            new Avalonia.Styling.Style(x => x.OfType<TextBox>().Template().OfType<TextBlock>())
            { Setters = { new Avalonia.Styling.Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis) } },
            new Avalonia.Styling.Style(x => x.OfType<Expander>().Template().Descendant().OfType<Avalonia.Controls.Presenters.ContentPresenter>())
            { Setters = { new Avalonia.Styling.Setter(Avalonia.Controls.Presenters.ContentPresenter.TextWrappingProperty, TextWrapping.Wrap) } },
            // a finger needs about 34 px: buttons of 22–28 px ("← Alle Einstellungen", "Papierkorb", the small tools) were hard to hit.
            // Only plain buttons (not the arrows of a scroll bar or the days of a calendar, which are buttons of their own kind).
            new Avalonia.Styling.Style(x => x.OfType<Button>())
            { Setters = { new Avalonia.Styling.Setter(MinHeightProperty, 34.0) } },
            new Avalonia.Styling.Style(x => x.OfType<ToggleButton>())
            { Setters = { new Avalonia.Styling.Setter(MinHeightProperty, 34.0) } },
        };
        app.Styles.Add(styles);
        // the short descriptions under the tabs of the side panel: on a phone the room belongs to the content
        SubHint.IsVisible = false;
        // the tabs of a group in the side panel ("Übersicht, Grundtext, Wort, Querverweise, Vorkommen"): one row that scrolls sideways, not two
        if (SubPillsTrack.Parent is StackPanel subNav && subNav.Children.IndexOf(SubPillsTrack) is var at and >= 0)
        {
            subNav.Children.RemoveAt(at);
            subNav.Margin = new Thickness(8, 6, 8, 0);
            subNav.Children.Insert(at, new ScrollViewer { Content = SubPillsTrack, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled });
        }
        // the title of the documents and its two buttons do not fit in one row: the buttons go below it
        if (DocNewBtn.Parent is DockPanel docHead)
        {
            DockPanel.SetDock(DocNewBtn, Avalonia.Controls.Dock.Bottom); DockPanel.SetDock(DocFolderBtn, Avalonia.Controls.Dock.Bottom);
            DocNewBtn.HorizontalAlignment = DocFolderBtn.HorizontalAlignment = HorizontalAlignment.Left;
            DocFolderBtn.Margin = new Thickness(0, 6, 0, 0); DocNewBtn.Margin = new Thickness(0, 6, 0, 0);
            docHead.Children.Remove(DocNewBtn); docHead.Children.Remove(DocFolderBtn); docHead.Children.Remove(DocTrashBtn);
            DocTrashBtn.Margin = new Thickness(0, 6, 0, 0);
            var row = new WrapPanel { ItemSpacing = 8, Children = { DocFolderBtn, DocNewBtn, DocTrashBtn } };
            DockPanel.SetDock(row, Avalonia.Controls.Dock.Bottom);
            docHead.Children.Insert(0, row);
        }
        CompactDocListForPhone();
        Dispatcher.UIThread.Post(CompactSearchForPhone, DispatcherPriority.Background);   // after the search got its extra buttons
        // the notes: a smaller editor, and the links of a note one row to swipe (on an iPhone SE two notes of the list were left)
        NoteEditor.Height = double.NaN; NoteEditor.MinHeight = 64; NoteEditor.MaxHeight = 150;   // grows with the note, up to a third of the screen (76 cut it off)
        // the editor of a document: "Exportieren" as a symbol, the switch of saving as its dot (see ShowAutoSaveState): one row, not two
        ToolTip.SetTip(DocExportBtn, L("Exportieren"));
        DocExportBtn.Content = new Icon { Data = Geometry.Parse("M12 3v12 M7 10l5 5 5-5 M5 21h14"), IconSize = 18 };
        DocAutoSaveBtn.MinWidth = 40;
        ToolTip.SetTip(DocSaveBtn, L("Speichern"));
        DocSaveBtn.Content = new Icon { Data = Geometry.Parse("M19 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11l5 5v11a2 2 0 0 1-2 2z M17 21v-8H7v8 M7 3v5h8"), IconSize = 18 };
        DocSaveBtn.MinWidth = 44;
        ShowAutoSaveState();
        OneSwipeRow(NoteLinksPanel); OneSwipeRow(NoteBacklinksPanel);
    }

    /// <summary>The search on a phone: the same order as on the PC, with a shorter hint in the field.</summary>
    void CompactSearchForPhone()
    {
        // short enough to stay whole: the hint of the desktop was cut to "Wort …", and that half a verse will do was lost
        SearchBox.PlaceholderText = L("Wort oder halber Vers");
        FullHints.AddOrUpdate(SearchBox, SearchBox.PlaceholderText);
        FitHint(SearchBox);
    }

    /// <summary>A row of chips that wraps onto many lines becomes one line that scrolls sideways.</summary>
    static void OneSwipeRow(WrapPanel chips)
    {
        if (chips.Parent is not Panel parent || parent.Children.IndexOf(chips) is not (>= 0 and var at)) return;
        parent.Children.RemoveAt(at);
        var strip = new ScrollViewer { Content = chips, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        strip.Bind(IsVisibleProperty, chips.GetObservable(IsVisibleProperty));
        parent.Children.Insert(at, strip);
    }

    /// <summary>
    /// The list of documents on a phone: above it stood a title with a sentence, three buttons, the search, a check box, the word "KATEGORIEN",
    /// the chips over several lines and the filters, and the documents themselves got the bottom third of the screen. Now the title goes
    /// (the tab says "Dokumente"), the buttons and the search share the top, the categories are one row that scrolls sideways, and the
    /// check box for all vaults moves to "Mehr Filter".
    /// </summary>
    void CompactDocListForPhone()
    {
        if (DocNewBtn.Parent is not WrapPanel buttons || buttons.Parent is not DockPanel docHead || docHead.Parent is not StackPanel top) return;
        foreach (var c in docHead.Children.OfType<StackPanel>().ToList()) c.IsVisible = false;   // "Deine Dokumente" and its sentence
        buttons.Margin = default;
        foreach (var b in buttons.Children.OfType<Control>()) b.Margin = default;
        top.Spacing = 6;
        top.Margin = new Thickness(0, 0, 0, 4);
        DocListPanel.Margin = new Thickness(8, 8, 8, 6);
        // the word above the chips
        foreach (var t in top.Children.OfType<TextBlock>().Where(t => t.Classes.Contains("eyebrow"))) t.IsVisible = false;
        // the chips: one row that scrolls sideways
        if (DocCategoryChips.Parent == top)
        {
            var at = top.Children.IndexOf(DocCategoryChips);
            top.Children.RemoveAt(at);
            DocCategoryChips.Orientation = Orientation.Horizontal;
            var strip = new ScrollViewer
            {
                Content = DocCategoryChips,
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            };
            top.Children.Insert(at, strip);
        }
        // "Dokumente aller Vaults zeigen" goes under "Mehr Filter und Graph"
        if (DocAllVaultsCheck.Parent == top && top.Children.OfType<Expander>().FirstOrDefault() is { Content: StackPanel more })
        {
            top.Children.Remove(DocAllVaultsCheck);
            more.Children.Insert(0, DocAllVaultsCheck);
        }
        // the category and the folder of an open document: side by side even on a small phone (170 + 170 took two rows)
        DocCategoryBox.Width = DocFolderBox.Width = 140;
        foreach (var ex in top.Children.OfType<Expander>()) ex.HorizontalAlignment = HorizontalAlignment.Stretch;   // "Mehr Filter und Graph" was half a box
        // the filter box of a desktop width
        DocFilterBox.Width = double.NaN; DocFilterBox.MinWidth = 200;
    }
}

public partial class MainWindow
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBox, string> FullHints = new();
    static bool _hintsHooked;

    /// <summary>
    /// The hint in an empty field ("Notizen durchsuchen (Text oder Stelle)") is cut in the middle of a letter when the field is narrow: on a phone it is
    /// shortened to its first part (before a bracket, a comma or "z. B."), or ends in "…".
    /// </summary>
    static void HookShortHints()
    {
        if (_hintsHooked) return;
        _hintsHooked = true;
        Visual.BoundsProperty.Changed.AddClassHandler<TextBox>((box, _) => FitHint(box));
    }

    static void FitHint(TextBox box)
    {
        if (box.Bounds.Width <= 0) return;
        if (!FullHints.TryGetValue(box, out var full)) { full = box.PlaceholderText ?? ""; if (full.Length == 0) return; FullHints.AddOrUpdate(box, full); }
        var room = box.Bounds.Width - box.Padding.Left - box.Padding.Right - 14;
        var size = box.FontSize > 0 ? box.FontSize : 14;
        double Width(string s) => new Avalonia.Media.TextFormatting.TextLayout(s, new Typeface(box.FontFamily), size, null).WidthIncludingTrailingWhitespace;
        var text = full;
        if (Width(text) > room)
        {
            foreach (var cut in new[] { " (", ", ", " z. B.", " e.g.", " – ", ": " })
                if (text.IndexOf(cut, StringComparison.Ordinal) is > 3 and var i) text = text[..i] + " …";
            while (text.Length > 4 && Width(text) > room) text = text[..(text.Length - 3)].TrimEnd(' ', '…', ',') + " …";
        }
        if (box.PlaceholderText != text) box.PlaceholderText = text;
    }
}
