using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Work areas (books, documents, planning, settings) are tabs of the main window, like in a browser: a click switches in place.
/// Dragging a tab out of the strip makes it a loose window (also on a second monitor); dragging that window back onto the strip
/// snaps it in again. Single side panel tabs can be dragged out as well. The arrangement can be saved as a named layout.
/// </summary>
public partial class MainWindow
{
    /// <summary>One work area: its content either sits in the main window (Win == null) or in a window of its own.</summary>
    sealed class Detached
    {
        public Window? Win { get; set; }
        public required List<(TabItem Tab, Control Content, Border Wrap)> Items { get; init; }
        public required string Key { get; init; }
        public required string Title { get; set; }
        public string? Icon { get; init; }   // a tab that is not one of the fixed work areas brings its own
        public required Control Panel { get; set; }
        public Action? Rebuild { get; set; }   // makes new controls before the tab changes between the strip and a window (null: the controls move)
        public required Grid Host { get; init; }
        public required List<int> Indices { get; init; }
        public required bool Side { get; init; }        // a single side panel tab that was dragged out
        public Action<int>? SelectAction { get; set; }
        public int Current { get; set; }
        public bool Redock { get; set; }
    }

    readonly Dictionary<string, Detached> _windows = [];
    string? _activeWork;
    int _lastSideIndex;
    bool _revertingTab;
    bool _exiting;

    NavGroup? GroupOf(int tabIndex) => NavGroups.FirstOrDefault(g => g.Tabs.Any(t => t.Index == tabIndex));

    string TabLabel(int index) => GroupOf(index) is { } g && g.Tabs.First(t => t.Index == index) is var t ? (g.Tabs.Length > 1 ? $"{L(g.Name)} – {L(t.Label)}" : L(g.Name)) : L("Fenster {0}", index);

    TabItem? TabItemAt(int index) => SideTabs.Items.OfType<TabItem>().ElementAtOrDefault(index);

    /// <summary>True while the tab is on screen: in the side panel, in the main window's work area or in its own window.</summary>
    bool TabActive(int index) =>
        SideTabs.SelectedIndex == index || _windows.Values.Any(d => d.Current == index && (d.Win is not null || d.Key == _activeWork || InPane(d.Key)));

    /// <summary>
    /// Brings a side tab into view for a result that was just put into it: its own window to the front when it was dragged out,
    /// otherwise the side panel opens (a closed panel used to swallow the result without a sign).
    /// </summary>
    void RevealSideTab(int index)
    {
        if (_windows.Values.FirstOrDefault(d => d.Side && d.Indices.Contains(index)) is { Win: { } win }) { win.Activate(); return; }
        // a tab of a work area (Studium, Planen …) is not in the side panel: its work tab opens (or comes to the front) on that tab
        if (GroupOf(index) is { Windowed: true } group) { OpenWork(group, index); return; }
        SetPanelOpen(true);
        SideTabs.SelectedIndex = index;
    }

    /// <summary>A tab became visible: load what it shows (for the current chapter, vault, settings …).</summary>
    void TabShown(int index)
    {
        if (index == CommentaryTab) _ = ShowCommentaryAsync();
        else if (index == LexiconTab) _ = ShowLexiconAsync();
        else if (index == SettingsTab) UpdateOfflineInfo();
        else if (index == KnowledgeTab) RefreshDocs();
        else if (index == PlanTab) BuildPlanUi();
        else if (index == PrayerTab) BuildPrayerUi();
        else if (index == LearnTab) BuildLearnUi();
        else if (index == MemoryTab) BuildMemoryUi();
        else if (index == BookmarksTab) { BuildOwnList(); RefreshOwnList(); }
        else if (index == StatsTab) BuildStatsUi();
        else if (index == 2 && _notesStale) RefreshNotesTree();
        else if (index == SentenceTab) _ = ShowSentenceAsync(true);
        else if (index == PericopeTab) _ = ShowPericopeAsync(false);
        else if (index == EchoTab) _ = ShowEchoesAsync();
        else if (index == HandbookTab) BuildHandbookUi();
        else if (index == ExplorerTab) { BuildExplorer(); RefreshExplorer(); ExplorerHost.Focus(); }
        else if (index == MaterialsTab) BuildMaterials();
        else if (index == LiveTab) BuildLiveUi();
        else if (index == ArchiveTab) BuildArchiveUi();
        else if (index == SynopsisTab) _ = ShowSynopsisAsync();
        else if (index == RolesTab) _ = ShowRolesAsync();
        else if (index == QuickTab) ShowQuickEditor();
        else if (index == GrundtextTab && _selected is int gv) _ = ShowGrundtextAsync(new VerseRef(_curBook, _curChapter, gv));
        else if (index == CollabTab && CollabPanel.Children.Count == 0) BuildCollabUi();
        else if (index == AnalysisTab) BuildAnalysisUi();
        else if (index == SermonTab && (_sermonVault != _vault.Name || SermonPanel.Children.Count == 0)) BuildSermonUi();
        MaybeTabTour(index);
    }

    // ---- building a work area ------------------------------------------------------------------------------------------

    Detached? Build(string key, List<int> indices, string title, int startIndex, bool side)
    {
        if (_windows.TryGetValue(key, out var open)) return open;
        var items = new List<(TabItem, Control, Border)>();
        foreach (var i in indices)
            if (TabItemAt(i) is { Content: Control c } tab) items.Add((tab, c, new Border()));
        if (items.Count == 0) return null;

        var host = new Grid();
        var pills = new WrapPanel { Margin = new(14, 10, 14, 0) };
        var hint = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(14, 4, 14, 4) };
        var group = GroupOf(indices[0]);
        // detach first, then attach: a control may have only one parent
        foreach (var it in items) { it.Item1.Content = null; it.Item3.Child = it.Item2; host.Children.Add(it.Item3); }

        var panel = new DockPanel();
        // on a phone the tabs are one row that scrolls sideways (they took two rows), and the sentence under them goes: the area itself
        // says the same in its heading, and the room belongs to the content
        // the views as one segmented control (a soft track, the chosen one lifted out)
        Control pillRow = new Border { Classes = { "segtrack" }, Child = pills, Margin = pills.Margin };
        pills.Margin = default;
        if (IsPhone)
        {
            pillRow.Margin = new(8, 6, 8, 2);
            pillRow = new ScrollViewer { Content = pillRow, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }
        // the desktop gets a large title over the area (as iOS does): what it is in big letters, what it does in one line under it;
        // the views of the area follow as a segmented control whose pill slides to the chosen view
        var large = !IsPhone && !side && group is not null && LargeTitleAreas.Contains(group.Name);
        if (large)
        {
            hint.Classes.Remove("caption"); hint.Classes.Add("subtitle"); hint.Margin = default; hint.MaxWidth = 760; hint.HorizontalAlignment = HorizontalAlignment.Left;
            var head = new StackPanel { Classes = { "workhead" }, Children = { new TextBlock { Text = L(title), Classes = { "largetitle" } }, hint } };
            DockPanel.SetDock(head, Dock.Top); panel.Children.Add(head);
            if (pillRow is Border pb) pb.Margin = new(22, 8, 24, 6);
            if (items.Count > 1) { DockPanel.SetDock(pillRow, Dock.Top); panel.Children.Add(pillRow); }
        }
        else if (items.Count > 1) { DockPanel.SetDock(pillRow, Dock.Top); panel.Children.Add(pillRow); DockPanel.SetDock(hint, Dock.Top); panel.Children.Add(hint); }
        if (pillRow is Border glideTrack) AddGlide(glideTrack, pills, "segthumb");
        else if (pillRow is ScrollViewer { Content: Border inner }) AddGlide(inner, pills, "segthumb");
        host.ClipToBounds = true;   // content taller than the room must not be drawn over the bars below it
        if (IsPhone) foreach (var it in items) HideTopEyebrow(it.Item2);
        panel.Children.Add(host);

        var d = new Detached { Items = items, Key = key, Title = title, Panel = panel, Host = host, Indices = indices, Side = side };
        _windows[key] = d;

        if (pillRow is ScrollViewer) pillRow.SizeChanged += (_, _) => ChosenIntoView(pills);   // first shown, or the phone was turned

        void Select(int index)
        {
            if (!indices.Contains(index)) return;   // a tab of another work area would leave this one empty
            var changed = d.Current != index && d.Current != 0;
            d.Current = index;
            for (var k = 0; k < items.Count; k++)
            {
                items[k].Item3.IsVisible = indices[k] == index;
                if (changed && indices[k] == index) AnimateIn(items[k].Item3, 0, 14);   // the new view rises softly into place
            }
            foreach (var b in pills.Children.OfType<Button>()) b.Classes.Set("active", (int)b.Tag! == index);
            UpdateGlide(pills);
            ChosenIntoView(pills);
            hint.Text = group?.Tabs.FirstOrDefault(t => t.Index == index)?.Hint ?? "";
            pillRow.IsVisible = hint.IsVisible = !(index == MaterialsTab && _settings.MaterialsCompact);   // the materials can fold their heading away
            if (large && hint.Parent is Control headBox) headBox.IsVisible = pillRow.IsVisible && index != SettingsTab;   // the settings bring a heading of their own for each area
            if (items.Count < 2) pillRow.IsVisible = false;
            if (IsPhone) hint.IsVisible = false;
            TabShown(index);
            if (d.Win is null && _activeWork == key) SideForSettings();
        }
        if (items.Count > 1)
            foreach (var t in group!.Tabs.Where(t => indices.Contains(t.Index)))
            {
                var idx = t.Index;
                var b = new Button { Classes = { "seg" }, Content = L(t.Label), Tag = idx };
                b.Click += (_, _) => Select(idx);
                pills.Children.Add(b);
            }
        d.SelectAction = Select;

        if (side)
        {
            var back = new Button { Content = L("Zurück in die Leiste holen"), HorizontalAlignment = HorizontalAlignment.Left, Classes = { "primary" } };
            back.Click += (_, _) => d.Win?.Close();
            items[0].Item1.Content = new StackPanel
            {
                Margin = new(16, 24), Spacing = 10,
                Children = { new TextBlock { Text = L("Dieser Bereich ist ausgelagert."), FontWeight = FontWeight.SemiBold }, new TextBlock { Text = L("Ziehe das Fenster zurück auf die Leiste, oder klicke:"), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap }, back },
            };
        }
        Select(indices.Contains(startIndex) ? startIndex : indices[0]);
        return d;
    }

    /// <summary>
    /// On a phone the row of views is wider than the screen: the chosen one moves to its middle (as far as the row reaches). Else "Statistik"
    /// was open while the row still showed its beginning, with nothing lit in it.
    /// </summary>
    static void ChosenIntoView(Panel pills) => Dispatcher.UIThread.Post(() =>
    {
        if (pills.FindLogicalAncestorOfType<ScrollViewer>() is not { Content: Control track } row || !track.Classes.Contains("segtrack")) return;
        if (pills.Children.OfType<Button>().FirstOrDefault(b => b.Classes.Contains("active")) is not { } chosen) return;
        var max = row.Extent.Width - row.Viewport.Width;
        if (max <= 0 || chosen.TranslatePoint(new Point(chosen.Bounds.Width / 2, 0), track) is not { } middle) return;
        row.Offset = new Vector(Math.Clamp(middle.X + track.Margin.Left - row.Viewport.Width / 2, 0, max), 0);
    }, DispatcherPriority.Loaded);

    /// <summary>The work areas that carry a large title on the desktop (editors and the explorer keep all their room for the content).</summary>
    static readonly HashSet<string> LargeTitleAreas = ["Planen", "Studium", "Lernen", "Mehr", "Hilfe", "Material"];

    /// <summary>
    /// On a phone the heading in capitals at the top of an area ("LESEPLÄNE", "ARCHIV DER BIBELSTUNDEN") only repeats the tab that is
    /// lit above it, and costs a line: it goes. Headings further down (sections inside the area) stay.
    /// </summary>
    static void HideTopEyebrow(Control content)
    {
        var c = content;
        for (var depth = 0; depth < 6 && c is not null; depth++)
        {
            if (c is StackPanel sp)
            {
                foreach (var k in sp.Children.Take(2))
                    if (k is TextBlock { Classes: var cls } tb && cls.Contains("eyebrow")) { tb.IsVisible = false; return; }
                c = sp.Children.FirstOrDefault() as Control;
                continue;
            }
            c = c switch
            {
                ScrollViewer sv => sv.Content as Control,
                Decorator d => d.Child,
                ContentControl cc => cc.Content as Control,
                DockPanel dp => dp.Children.LastOrDefault() as Control,
                Panel p when p.Children.Count == 1 => p.Children[0],
                _ => null,
            };
        }
    }

    /// <summary>Puts the content back into its (hidden) tab items and forgets the work area.</summary>
    void Restore(Detached d)
    {
        if (!_windows.Remove(d.Key)) return;
        _contextTabs.Remove(d.Key);
        d.Host.Children.Clear();
        foreach (var (tab, c, wrap) in d.Items) { wrap.Child = null; tab.Content = c; }
        if (d.Panel.Parent is Panel p) p.Children.Remove(d.Panel);
        if (Panes.Contains(d.Key)) { Panes.Remove(d.Key); _settings.SplitWidths.Clear(); if (_settings.SplitView) LayoutPanes(); }
        if (_activeWork == d.Key) ShowWork(null); else RebuildTabStrip();
        SyncNav();
    }

    // ---- docked: tabs of the main window ---------------------------------------------------------------------------------

    void OpenWork(NavGroup g, int? start = null)
    {
        var key = "group:" + g.Name;
        if (_windows.TryGetValue(key, out var d))
        {
            if (start is int s) d.SelectAction?.Invoke(s);
            if (d.Win is not null) d.Win.Activate(); else ShowWork(key);
            return;
        }
        d = Build(key, ShownTabs(g.Tabs.Select(t => t.Index), _settings.EasyMode), GroupTitle(g.Name), start ?? g.Tabs[0].Index, side: false);   // simple mode: only its tabs
        if (d is null) return;
        DockWork(d);
        ShowWork(key);
    }

    void DockWork(Detached d)
    {
        d.Win = null;
        d.Panel.IsVisible = false;
        if (d.Panel.Parent is null) WorkHost.Children.Add(d.Panel);
    }

    /// <summary>Shows the work tab with the key in the main window, or the reader when null.</summary>
    void ShowWork(string? key)
    {
        if (key is not null && !(_windows.TryGetValue(key, out var d) && d.Win is null)) key = null;
        // split view: the tab goes into an area beside the others (null leaves the areas as they are)
        if (_settings.SplitView) { if (key is not null) ShowInPane(key); else { UpdateReadBar(); RebuildTabStrip(); } return; }
        if (key is not null && _windows.TryGetValue(key, out var left) && left.Panel.Parent != WorkHost) { (left.Panel.Parent as Panel)?.Children.Remove(left.Panel); WorkHost.Children.Add(left.Panel); }
        var before = _activeWork;
        _activeWork = key;
        if (key is not null) _lastWorkTab = key;
        foreach (var w in _windows.Values.Where(w => w.Win is null && w.Panel.Parent == WorkHost)) w.Panel.IsVisible = w.Key == key;
        if (key is not null && key != before && _windows.TryGetValue(key, out var fresh)) AnimateIn(fresh.Panel);
        WorkHost.IsVisible = key is not null;
        if (key is not null) ClosePanelOnPhone();
        SideForSettings();
        UpdateReadBar();
        RebuildTabStrip();
        if (key is not null && _windows.TryGetValue(key, out var shown)) TabShown(shown.Current);
        if (key is not null && _contextTabs.TryGetValue(key, out var context)) _ = DrawContextTabAsync(context);
    }

    string? _lastWorkTab;

    /// <summary>The tab one is on, null = the Bible text; in the split view the area used last (there no tab lies over the text, see <see cref="_activeWork"/>).</summary>
    string? TabInFront => !_settings.SplitView ? _activeWork : _focusPane is { } f && f != ReaderPane && Panes.Contains(f) ? f : null;

    /// <summary>
    /// The tabs with a dot (at most two). The one dot of older versions (PinnedTab) is taken over; a dot on a tab that cannot come back any more
    /// (a closed context tab) counts no longer.
    /// </summary>
    List<string> PinnedTabs()
    {
        if (_settings.PinnedTab is { } old) { if (!_settings.PinnedTabs.Contains(old)) _settings.PinnedTabs.Insert(0, old); _settings.PinnedTab = null; }
        if (_settings.PinnedTabs.Count > MaxPins) _settings.PinnedTabs.RemoveRange(MaxPins, _settings.PinnedTabs.Count - MaxPins);
        return _settings.PinnedTabs.Where(k => _windows.ContainsKey(k) || _contextTabs.ContainsKey(k) || NavGroups.Any(g => "group:" + g.Name == k)).ToList();
    }

    const int MaxPins = 2;

    /// <summary>Goes to a tab (it opens again when it was closed); false when there is no such tab.</summary>
    bool GoToTab(string key)
    {
        if (_contextTabs.TryGetValue(key, out var context)) { FocusContextTab(context); return true; }
        if (NavGroups.FirstOrDefault(g => "group:" + g.Name == key) is { } g) { OpenWork(g); return true; }
        if (_windows.TryGetValue(key, out var w) && !w.Side && w.Win is null) { ShowWork(key); return true; }
        return false;
    }

    /// <summary>
    /// Tab: always between two places. Without a dot: between reading and the tab you were on last. One dot: between reading and that tab.
    /// Two dots: between those two tabs, without reading.
    /// </summary>
    void SwitchReadTab()
    {
        var front = TabInFront;
        _tabSwitches++;
        var pins = PinnedTabs();
        if (pins.Count == 2)
        {
            var to = front == pins[0] ? pins[1] : front == pins[1] ? pins[0] : pins.Contains(_lastWorkTab ?? "") ? _lastWorkTab! : pins[0];
            if (GoToTab(to)) return;
        }
        if (front is not null) { ShowReader(); return; }
        var target = pins.Count == 1 ? pins[0] : _lastWorkTab;
        if (target is null || !GoToTab(target))
            StatusText.Text = L("Noch kein anderer Reiter offen. Öffne einen Reiter oder setze den Punkt an einem Reiter, dann wechselt Tab dorthin.");
    }

    /// <summary>Ctrl+Tab and Ctrl+Shift+Tab: to the next / previous tab of the tab strip (Lesen, Dokumente, …), like in a browser.</summary>
    void CycleTab(bool back)
    {
        // the reading tabs first ("read:0", "read:1" …), then the others, as in the tab strip
        var keys = Enumerable.Range(0, Math.Max(1, _readTabs.Count)).Select(i => (string?)("read:" + i)).ToList();
        keys.AddRange(_windows.Values.Where(w => !w.Side && w.Win is null).OrderBy(w => _settings.TabOrder.IndexOf(w.Key) is var i and >= 0 ? i : int.MaxValue).Select(w => (string?)w.Key));
        if (keys.Count < 2) return;
        var at = Math.Max(0, keys.IndexOf(TabInFront ?? "read:" + _readTab));
        var next = keys[(at + (back ? keys.Count - 1 : 1)) % keys.Count]!;
        if (next.StartsWith("read:")) _ = GoToReadTabAsync(int.Parse(next[5..]));
        else ShowWork(next);
    }

    /// <summary>
    /// Tab (and Shift+Tab) switch between two places (see <see cref="SwitchReadTab"/>) instead of moving the focus from button to button.
    /// A text field, a list or a menu keeps Tab for itself, and so does the program while there is no other tab at all.
    /// </summary>
    void OnTabKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Tab || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift) || _capturing is not null) return;
        var focused = FocusedControl();
        if (focused is TextBox or ComboBox or ListBoxItem or ListBox or Slider or MenuItem or TabItem || ReachedWithKeys(focused)) return;
        if (_activeWork is null && _lastWorkTab is null && PinnedTabs().Count == 0) return;   // nothing to switch to: Tab keeps its usual job
        e.Handled = true;
        SwitchReadTab();
    }

    /// <summary>Ctrl+W: closes the tab you are on (the reader itself stays).</summary>
    void CloseActiveTab()
    {
        if (TabInFront is { } key && _windows.TryGetValue(key, out var d) && d.Win is null) Restore(d);
        else if (TabInFront is null && SeveralReadTabs) _ = CloseReadTabAsync(_readTab);
    }

    void UpdateReadBar() => ReadBar.IsVisible = !_barsFolded && ReaderHost.IsVisible && (_settings.SplitView ? Panes.Contains(ReaderPane) : !WorkHost.IsVisible) && !_settings.FocusMode;

    // ---- tab strip -------------------------------------------------------------------------------------------------------

    void RebuildTabStrip()
    {
        TabStrip.Children.Clear();
        // one reading tab is "Lesen" as always; with several each shows its passage (MainWindow.ReadTabs)
        if (SeveralReadTabs) for (var i = 0; i < _readTabs.Count; i++) TabStrip.Children.Add(MakeReadTab(i));
        else TabStrip.Children.Add(MakeTab(L("Lesen"), null, ReadIcon));
        foreach (var d in _windows.Values.Where(w => !w.Side).OrderBy(w => _settings.TabOrder.IndexOf(w.Key) is var i and >= 0 ? i : int.MaxValue).ToList())
        {
            var icon = d.Icon ?? NavGroups.First(x => "group:" + x.Name == d.Key).Icon;
            TabStrip.Children.Add(MakeTab(L(d.Title), d.Key, icon, closable: true));
        }
        // "+" opens a new tab, like in a browser or the Explorer
        var plus = new Button { Classes = { "tool" }, Width = 30, Height = 28, VerticalAlignment = VerticalAlignment.Center, Margin = new(6, 0, 0, 2) };
        var sign = new Icon { Data = Geometry.Parse("M12 5v14 M5 12h14"), IconSize = 14, VerticalAlignment = VerticalAlignment.Center };
        if (TabStrip.Children.Count == 1)
        {
            // one tab alone does not yet look like a row of tabs: the "+" says what it is for
            plus.Width = double.NaN; plus.Padding = new(9, 0, 11, 0);
            plus.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { sign, new TextBlock { Text = L("Neuer Reiter"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center } } };
        }
        else plus.Content = sign;
        ToolTip.SetTip(plus, L("Neuer Reiter"));
        plus.Click += (_, _) => ShowNewTabMenu(plus);
        TabStrip.Children.Add(plus);
        // with more tabs than fit the row scrolls: the open one is always to be seen
        Dispatcher.UIThread.Post(() => TabStrip.Children.OfType<Button>().FirstOrDefault(b => b.Classes.Contains("active") && (b.Tag is string || SeveralReadTabs))?.BringIntoView(), DispatcherPriority.Loaded);
    }

    /// <summary>The tabs that can be opened (from the "+" of the tab strip, or from the empty right side of the split view).</summary>
    void ShowNewTabMenu(Control plus)
    {
        {
            var menu = new MenuFlyout();
            // another reading tab first: a reader of its own that keeps its passage, translation, side panel … (issue #158)
            var reading = new MenuItem { Header = L("Lesen – neuer Lese-Reiter") };
            try { if (_keyActions.FirstOrDefault(a => a.Id == "newreadtab") is { } k) reading.InputGesture = KeyGesture.Parse(GestureOf(k)); } catch (ArgumentException) { }
            reading.Click += (_, _) => _ = NewReadTabAsync();
            menu.Items.Add(reading);
            menu.Items.Add(new Separator());
            foreach (var name in new[] { "Bücher", "Explorer", "Dokumente", "Material", "Planen", "Studium", "Lernen", "Mehr", "Hilfe" })   // the inner names; the menu shows them translated
            {
                if (NavGroups.FirstOrDefault(x => x.Name == name) is not { } g) continue;
                var open = _windows.ContainsKey("group:" + name);
                // in the split view an open tab can still be chosen: it then comes to the side it belongs to
                var item = new MenuItem { Header = name is "Mehr" or "Material" ? L(GroupTitle(name)) : RailName(name), IsEnabled = !open || _settings.SplitView };
                item.Click += (_, _) => OpenWork(g, name == "Mehr" ? SettingsTab : null);
                menu.Items.Add(item);
            }
            menu.ShowAt(plus);
        }
    }

    Button MakeTab(string label, string? key, string icon, bool closable = false)
    {
        var windowed = key is not null && _windows.TryGetValue(key, out var w) && w.Win is not null;
        var active = !windowed && (_settings.SplitView ? Panes.Contains(key ?? ReaderPane) : key == _activeWork);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        row.Children.Add(new Icon { Data = Geometry.Parse(icon), IconSize = 16, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = label + (windowed ? "  ⧉" : ""), VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Classes = { "wtab" }, Content = row };
        b.Classes.Set("active", active);
        ToolTip.SetTip(b, key is null ? L("Zurück zum Bibeltext") : windowed ? L("Liegt in einem eigenen Fenster – klicken holt es nach vorn") : L("Klicken wechselt hierher. Nach unten ziehen macht ein eigenes Fenster daraus."));
        if (closable && key is not null && !AppPlatform.IsMobile)
        {
            // the dot: Tab always switches between reading and this tab; with two dots between those two (no dot anywhere: the tab you were on last)
            var pins = PinnedTabs();
            var pinned = pins.Contains(key);
            var dot = new Button { Classes = { "tool" }, Width = 18, Height = 22, Padding = new(0), Opacity = pinned ? 1 : active ? 0.45 : 0,
                Content = new Ellipse { Width = 8, Height = 8, StrokeThickness = 1.5 } };
            ((Ellipse)dot.Content).Bind(Shape.StrokeProperty, this.GetResourceObservable(pinned ? "BsAccent" : "BsMuted"));
            if (pinned) ((Ellipse)dot.Content).Bind(Shape.FillProperty, this.GetResourceObservable("BsAccent"));
            ToolTip.SetTip(dot, pinned
                ? (pins.Count == 2 ? L("Tab wechselt zwischen den beiden Reitern mit Punkt. Klicken nimmt den Punkt weg.") : L("Tab wechselt immer zwischen Lesen und diesem Reiter. Klicken nimmt den Punkt weg."))
                : pins.Count >= MaxPins ? L("Schon zwei Reiter haben einen Punkt. Nimm erst einen weg.")
                : pins.Count == 1 ? L("Klicken: Tab wechselt dann zwischen diesem Reiter und dem anderen mit Punkt.") : L("Klicken: Tab wechselt dann immer zwischen Lesen und diesem Reiter."));
            dot.Click += (_, e) =>
            {
                e.Handled = true;
                var list = PinnedTabs();
                if (list.Contains(key)) list.Remove(key);
                else if (list.Count >= MaxPins) { StatusText.Text = L("Höchstens zwei Reiter können einen Punkt haben. Nimm erst einen Punkt weg."); return; }
                else list.Add(key);
                _settings.PinnedTabs = list;
                SaveSettings(); RebuildTabStrip();
            };
            row.Children.Insert(0, dot);
            // with ten tabs a dot and an ✕ on each looked restless: they show on the open tab and under the mouse (a set dot always)
            if (!pinned && !active) { b.PointerEntered += (_, _) => dot.Opacity = 0.45; b.PointerExited += (_, _) => dot.Opacity = 0; }
        }
        if (closable)
        {
            var x = new Button { Classes = { "tool" }, Width = 22, Height = 22, Padding = new(0), Opacity = active ? 1 : 0, IsVisible = active || !AppPlatform.IsMobile, Content = new Icon { Data = Geometry.Parse("M18 6L6 18 M6 6l12 12"), IconSize = 12 } };
            ToolTip.SetTip(x, L("Schließen"));
            if (!active) { b.PointerEntered += (_, _) => x.Opacity = 1; b.PointerExited += (_, _) => x.Opacity = 0; }
            x.Click += (_, e) => { e.Handled = true; if (key is not null && _windows.TryGetValue(key, out var d)) { if (d.Win is not null) d.Win.Close(); else Restore(d); } };
            row.Children.Add(x);
        }

        Point? from = null; var dragged = false;
        if (!AppPlatform.IsMobile) b.AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs e) => { if ((key is not null || _settings.SplitView) && e.GetCurrentPoint(b).Properties.IsLeftButtonPressed) { from = e.GetPosition(this); dragged = false; } }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
        b.Tag = key;
        var reordered = false;
        var sideDrag = false;
        // handled events too: the button itself marks the release as handled
        b.AddHandler(PointerReleasedEvent, (object? _, PointerReleasedEventArgs e) =>
        {
            from = null;
            if (sideDrag)
            {
                // split view: the tab goes into the area it was dropped on (middle) or into a new area beside it (edge)
                sideDrag = false; dragged = true;
                ShowSplitDropZone(null);
                if (PaneDropTarget(e.GetPosition(MainArea)) is { } t) PlaceTabAt(key, t.Index, t.Insert);
                return;
            }
            if (!reordered) return;
            // the order the user dragged the tabs into is kept
            _settings.TabOrder = TabStrip.Children.OfType<Button>().Select(x => x.Tag as string).OfType<string>().ToList();
            SaveSettings();
        }, RoutingStrategies.Bubble, true);
        b.PointerCaptureLost += (_, _) => { if (sideDrag) { sideDrag = false; ShowSplitDropZone(null); } };   // broken off (another program came to the front): the area does not stay tinted
        b.PointerMoved += (_, e) =>
        {
            if (sideDrag)
            {
                var at = e.GetPosition(this);
                if (key is not null && (at.X < 0 || at.Y < 0 || at.X > Bounds.Width || at.Y > Bounds.Height))
                {
                    // out of the window: a loose window, as without the split view
                    sideDrag = false; ShowSplitDropZone(null); dragged = true; e.Pointer.Capture(null);
                    TearOutWork(key!, this.PointToScreen(at) - new PixelPoint(160, 20));
                    return;
                }
                ShowSplitDropZone(PaneDropTarget(e.GetPosition(MainArea)));
                return;
            }
            if (from is null || dragged || (key is null && !_settings.SplitView)) return;
            var pos = e.GetPosition(this);
            var top = TabBar.TranslatePoint(new Point(0, 0), this)?.Y ?? 60;
            if (pos.Y < top + TabBar.Bounds.Height + 34 && pos.Y > top - 34)
            {
                // still in the tab strip: moving sideways past a neighbour's middle swaps the two, like tabs in the Explorer
                if (key is null) return;   // "Lesen" stays first
                var x = e.GetPosition(TabStrip).X;
                if (Math.Abs(pos.X - from.Value.X) < 6 && !reordered) return;
                var kids = TabStrip.Children;
                var at = kids.IndexOf(b);
                for (var j = 0; j < kids.Count; j++)
                {
                    if (j == at || kids[j] is not Button { Tag: string } other) continue;
                    var mid = other.Bounds.Left + other.Bounds.Width / 2;
                    if (x < other.Bounds.Left || x > other.Bounds.Right) continue;
                    if ((j > at && x > mid) || (j < at && x < mid)) { kids.Move(at, j); reordered = true; }
                    break;
                }
                return;
            }
            reordered = false;
            if (_settings.SplitView && MainArea.IsVisible)
            {
                // split view: the tab is dragged over the areas; letting go puts it there (out of the window: a loose window)
                sideDrag = true; from = null; dragged = true;
                ShowSplitDropZone(PaneDropTarget(e.GetPosition(MainArea)));
                return;
            }
            if (key is null) return;
            dragged = true; from = null; e.Pointer.Capture(null);
            TearOutWork(key, this.PointToScreen(pos) - new PixelPoint(160, 20));
            if (_contextTabs.TryGetValue(key, out var torn)) UpdatePopButton(torn);
        };
        if (key is not null)
            b.ContextRequested += (_, e) =>
            {
                // right click: which side of the split view, or a window of its own
                e.Handled = true;
                var menu = new MenuFlyout();
                if (_settings.SplitView)
                {
                    menu.Items.Add(MenuAction(L("In einem neuen Bereich daneben zeigen"), () => PlaceTabAt(key, Panes.Count, true)));
                    if (Panes.Contains(key) && Panes.Count > 1) menu.Items.Add(MenuAction(L("Aus der geteilten Ansicht nehmen"), () => RemoveFromPanes(key)));
                }
                else menu.Items.Add(MenuAction(L("Geteilte Ansicht: neben dem Bibeltext zeigen"), () => { SplitTopBtn.IsChecked = true; ShowWork(key); }));
                menu.Items.Add(MenuAction(L("In eigenem Fenster"), () => TearOutWork(key, null)));
                menu.Items.Add(MenuAction(L("Schließen"), () => { if (_windows.TryGetValue(key, out var d)) { if (d.Win is not null) d.Win.Close(); else Restore(d); } }));
                menu.ShowAt(b);
            };
        b.Click += (_, _) =>
        {
            if (reordered) { reordered = false; return; }
            if (dragged) { dragged = false; return; }
            if (key is null) { ShowReader(); return; }
            if (_contextTabs.TryGetValue(key, out var own)) FocusContextTab(own);
            else OpenWork(NavGroups.First(g => "group:" + g.Name == key));
        };
        return b;
    }

    // ---- windows ---------------------------------------------------------------------------------------------------------

    void OpenWorkWindow(NavGroup g, PixelPoint? at)
    {
        var key = "group:" + g.Name;
        if (_windows.ContainsKey(key)) { TearOutWork(key, at); return; }
        var d = Build(key, ShownTabs(g.Tabs.Select(t => t.Index), _settings.EasyMode), GroupTitle(g.Name), g.Tabs[0].Index, side: false);
        if (d is not null) OpenWindowFor(d, at);
    }

    /// <summary>Makes a loose window of an open tab (a window it already is comes to the front).</summary>
    void TearOutWork(string key, PixelPoint? at)
    {
        if (!_windows.TryGetValue(key, out var d)) return;
        if (d.Win is not null) { d.Win.Activate(); return; }
        (d.Panel.Parent as Panel)?.Children.Remove(d.Panel);
        var hadPane = Panes.Remove(key);
        d.Rebuild?.Invoke();
        d.Panel.IsVisible = true;
        var wasActive = _activeWork == key;
        OpenWindowFor(d, at);
        if (wasActive) ShowWork(null);
        if (hadPane && _settings.SplitView) { _settings.SplitWidths.Clear(); LayoutPanes(); RebuildTabStrip(); }
    }

    /// <summary>All tabs of cross references share one remembered window place: each reference of its own would pile up in the settings.</summary>
    static string WindowStateKey(string key) => IsContextKey(key) ? ContextPrefix : key;

    void PopOutTab(int index, PixelPoint? at = null)
    {
        var d = Build("tab:" + index, [index], TabLabel(index), index, side: true);
        if (d is not null && d.Win is null) OpenWindowFor(d, at);
        else d?.Win?.Activate();
    }

    void OpenWindowFor(Detached d, PixelPoint? at)
    {
        // a place on a screen that is no longer connected would open the window where nobody can see it
#if MOBILE
        WindowBounds? saved = null;
#else
        // only a place on the screen of the main window (or the main screen) counts: a second or virtual screen that is gone or that nobody looks at
        // (remote sessions add some) would put the window where it cannot be seen
        var seen = new[] { Screens.ScreenFromWindow(this), Screens.Primary }.OfType<Avalonia.Platform.Screen>().ToList();
        bool Visible(PixelPoint pt) => seen.Any(sc => sc.WorkingArea.Contains(pt));
        var saved = _settings.Windows.TryGetValue(WindowStateKey(d.Key), out var s) && s.W > 0 && Visible(new PixelPoint(s.X + 40, s.Y + 20)) ? s : null;
        if (at is { } wanted && !Visible(new PixelPoint(wanted.X + 40, wanted.Y + 20))) at = null;
#endif
        var win = new Window
        {
            Title = L("BibleStudy – {0}", L(d.Title)), Width = saved?.W ?? (d.Items.Count > 1 ? 640 : 520), Height = saved?.H ?? 800, MinWidth = 320, MinHeight = 240,
            Background = Res("BsSurface"), Content = d.Panel, Icon = Icon,
            WindowStartupLocation = saved is null && at is null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.Manual,
        };
#if !MOBILE
        // the whole window on the screen it is meant for: one that sticks out over an edge is moved by Windows, and with more screens
        // (a virtual one of a remote session, say) it may land on one nobody looks at, which looks as if it vanished
        // Windows also picks the scaling of a new window from where it will reach: near a screen with another scaling (here a virtual one at 300 %)
        // it is made for that screen and then moved onto it. So the window opens in the middle of the main window's screen and moves to its place
        // once it is there.
        PixelPoint? place = at ?? (saved is not null ? new PixelPoint(saved.X, saved.Y) : null);
        var home = seen.FirstOrDefault();
        PixelPoint? target = null;
        var settled = true;   // false while the window still moves to its place: that move is no dragging (it must not dock it again)
        if (place is { } want && (seen.FirstOrDefault(sc => sc.WorkingArea.Contains(new PixelPoint(want.X + 40, want.Y + 20))) ?? home) is { } screen)
        {
            var area = screen.WorkingArea; var scale = screen.Scaling;
            win.Height = Math.Min(win.Height, area.Height / scale - 16);
            win.Width = Math.Min(win.Width, area.Width / scale - 16);
            var (pw, ph) = ((int)(win.Width * scale), (int)(win.Height * scale));
            target = new PixelPoint(Math.Clamp(want.X, area.X, Math.Max(area.X, area.Right - pw)), Math.Clamp(want.Y, area.Y, Math.Max(area.Y, area.Bottom - ph)));
        }
        if (target is { } t0)
        {
            if (home is not null)
            {
                var area = home.WorkingArea; var scale = home.Scaling;
                win.Position = new PixelPoint(area.X + (area.Width - (int)(win.Width * scale)) / 2, area.Y + (area.Height - (int)(win.Height * scale)) / 2);
                settled = false;
                win.Opened += (_, _) => { win.Position = t0; DispatcherTimer.RunOnce(() => settled = true, TimeSpan.FromMilliseconds(400)); };
            }
            else win.Position = t0;
        }
        // and if it still ends up on a screen that does not count, it comes back to the middle of the main window
        void Rescue()
        {
            if (d.Win != win || home is null || win.WindowState == WindowState.Maximized) return;
            if (Screens.ScreenFromWindow(win) is { } now && seen.Any(sc => sc.Bounds == now.Bounds)) return;
            var area = home.WorkingArea; var scale = home.Scaling;
            win.Width = Math.Min(win.Width, area.Width / scale - 16); win.Height = Math.Min(win.Height, area.Height / scale - 16);
            win.Position = new PixelPoint(area.X + (area.Width - (int)(win.Width * scale)) / 2, area.Y + (area.Height - (int)(win.Height * scale)) / 2);
        }
        win.Opened += (_, _) => { DispatcherTimer.RunOnce(Rescue, TimeSpan.FromMilliseconds(120)); DispatcherTimer.RunOnce(Rescue, TimeSpan.FromMilliseconds(600)); };
#else
        if (at is { } p) win.Position = p; else if (saved is not null) win.Position = new PixelPoint(saved.X, saved.Y);
#endif
        if (saved is { Maximized: true }) win.WindowState = WindowState.Maximized;
        d.Win = win; d.Panel.IsVisible = true;

        win.Closing += (_, _) =>
        {
            SaveWindowState(d.Key, win);
            win.Content = null; d.Win = null;
            if (d.Redock && !d.Side) { d.Redock = false; d.Rebuild?.Invoke(); DockWork(d); ShowWork(d.Key); }
            else Restore(d);
        };

        // dragging the loose window back over the tab strip (or the side panel for side tabs) docks it again
        // A window that was just torn out must not fly straight back in: it only docks again after it has been outside the zone once
        // (tearing out ends right below the tab strip, where the zone is). While it is moved, the zone is shown.
        var armed = false;
        bool InZone()
        {
            var target = d.Side ? SidePanel : (Control)TabBar;
            if (!target.IsVisible) return false;
            var scale = RenderScaling;
            var pad = d.Side ? 0 : (int)(20 * scale);
            var topLeft = target.PointToScreen(new Point(0, 0));
            var rect = new PixelRect(topLeft.X, topLeft.Y - pad, (int)(target.Bounds.Width * scale), (int)(target.Bounds.Height * scale) + 2 * pad);
            var center = new PixelPoint(win.Position.X + (int)(win.Bounds.Width * scale / 2), win.Position.Y + (int)(14 * scale));
            return rect.Contains(center);
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            ShowDockZone(d, false, false);
            if (!_windows.ContainsKey(d.Key) || d.Win is null) return;
            if (InZone()) { if (armed) { d.Redock = true; win.Close(); } }
            else armed = true;
        };
        win.PositionChanged += (_, _) =>
        {
#if !MOBILE
            if (!settled) return;
#endif
            timer.Stop(); timer.Start();
            var inside = InZone();
            if (!inside) armed = true;
            ShowDockZone(d, true, inside && armed);   // faint while moving, strong when letting go would dock it
        };
        win.Closed += (_, _) => ShowDockZone(d, false, false);
        win.AddHandler(KeyDownEvent, OnMaterialsKey, RoutingStrategies.Tunnel);   // Tab between the open materials works in their own window too

        win.Show(this);
        RebuildTabStrip();
        SyncNav();
    }

    /// <summary>
    /// Shows where a loose window docks again: the tab strip (or the side panel for a side tab) is tinted while the window is moved,
    /// and clearly so when letting go would dock it.
    /// </summary>
    void ShowDockZone(Detached d, bool on, bool strong)
    {
        var target = d.Side ? (Border)SidePanel : TabBar;
        if (!on)
        {
            target.Bind(Border.BackgroundProperty, this.GetResourceObservable(d.Side ? "BsSurface" : "BsTabStrip"));
            target.Bind(Border.BorderBrushProperty, this.GetResourceObservable(d.Side ? "BsBorder" : "BsTabLine"));
            target.BorderThickness = d.Side ? new Thickness(1, 0, 0, 0) : new Thickness(0, 0, 0, 1);
            return;
        }
        var accent = (Res("BsAccent") as ISolidColorBrush)?.Color ?? Colors.Goldenrod;
        target.Background = new SolidColorBrush(accent, strong ? 0.30 : 0.12);
        target.BorderBrush = new SolidColorBrush(accent, strong ? 1.0 : 0.6);
        target.BorderThickness = d.Side ? new Thickness(strong ? 5 : 3, 0, 0, 0) : new Thickness(0, 0, 0, strong ? 5 : 3);
    }

    void SaveWindowState(string key, Window w)
    {
        key = WindowStateKey(key);
        _settings.Windows[key] = new WindowBounds(w.Position.X, w.Position.Y, (int)w.Width, (int)w.Height, w.WindowState == WindowState.Maximized) { Key = key };
        SaveSettings();
    }

    void CloseAllDetached()
    {
        foreach (var d in _windows.Values.ToList())
        {
            if (d.Win is not null) d.Win.Close(); else Restore(d);
        }
    }

    // ---- layouts (desktops) --------------------------------------------------------------------------------------------

    LayoutPreset CaptureLayout() => new()
    {
        SideOpen = SideShown, SideWidth = SidePanel.Width, SideTab = _lastSideIndex, ActiveWork = _settings.SplitView ? null : _activeWork,
        Windows = _windows.Values.Select(d => d.Win is { } w
            ? new WindowBounds(w.Position.X, w.Position.Y, (int)w.Width, (int)w.Height, w.WindowState == WindowState.Maximized) { Key = d.Key }
            : new WindowBounds(0, 0, 0, 0, false) { Key = d.Key }).ToList(),
        Split = _settings.SplitView, Panes = _settings.SplitView ? [.. Panes] : null,
        PaneWidths = _settings.SplitView && _settings.SplitWidths.Count == Panes.Count ? [.. _settings.SplitWidths] : null,
        WordStudy = StudyBtn.IsChecked == true,
    };

    void ApplyLayout(LayoutPreset l, string? name = null)
    {
        if (_settings.FocusMode) ToggleFocusMode();   // out of full screen first; the focus layout switches it on again at the end
        CloseAllDetached();
        if (name == "Dashboard") PlaceMainForDashboard();
        if (l.Focus) { if (_settings.SplitView) SplitTopBtn.IsChecked = false; ShowWork(null); if (!ReaderHost.IsVisible || Home.IsVisible) ShowReader(); }
        else if (l.Split is bool split) ApplySplit(split, l.Panes, l.PaneWidths);
        SidePanel.Width = Math.Clamp(l.SideWidth, 300, 900); _settings.SideWidth = SidePanel.Width;
        SetPanelOpen(l.SideOpen);
        if (l.SideTab >= 0 && l.SideTab < SideTabs.ItemCount && GroupOf(l.SideTab) is { Windowed: false })
        {
            var same = SideTabs.SelectedIndex == l.SideTab;
            SideTabs.SelectedIndex = l.SideTab;
            // the verse overview shows the verse clicked last (choosing the tab draws it, an already chosen tab is drawn again)
            if (same && l.SideOpen && l.SideTab == GuideTab) _ = ShowGuideAsync(_selected is int v ? new VerseRef(_curBook, _curChapter, v) : default);
        }
        OpenLayoutWindows(l);
        if (l.WordStudy is bool study && !_settings.EasyMode) StudyBtn.IsChecked = study;
        if (l.Focus) ToggleFocusMode();
        // the sermon lives in "Planen" now: the sermon layout opens that area on the sermon
        if (name == "Predigt" && _windows.TryGetValue("group:Planen", out var plan)) plan.SelectAction?.Invoke(SermonTab);
        SetActiveLayout(name);
    }

    /// <summary>Switches the split view on (with these areas, left to right) or off. Areas whose tab does not exist (compact look) are left out.</summary>
    void ApplySplit(bool on, List<string>? panes, List<double>? widths)
    {
        var keep = (panes ?? []).Where(k => k == ReaderPane || _windows.ContainsKey(k) || NavGroups.Any(g => "group:" + g.Name == k)).Distinct().Take(MaxPanes).ToList();
        if (on && panes is not null && keep.Count < 2) on = false;
        if (on && keep.Count >= 2)
        {
            if (!_settings.SplitView) ShowWork(null);   // otherwise the tab open now would become an extra area
            Panes.Clear(); Panes.AddRange(keep);
            _settings.SplitWidths = widths is { } w && w.Count == keep.Count ? [.. w] : [];
            if (_settings.SplitView)
            {
                foreach (var k in keep.Where(k => k != ReaderPane && !_windows.ContainsKey(k)))
                    if (NavGroups.FirstOrDefault(g => "group:" + g.Name == k) is { } g) OpenWork(g);
                _focusPane = Panes[^1];
                LayoutPanes();
                RebuildTabStrip();
            }
        }
        SplitTopBtn.IsChecked = on;   // the switch's handler opens the areas
    }

    /// <summary>Opens the tabs and windows a layout lists (also used to restore the last session).</summary>
    void OpenLayoutWindows(LayoutPreset l)
    {
        foreach (var w in l.Windows)
        {
            if (w.Key.StartsWith("group:") && NavGroups.FirstOrDefault(g => "group:" + g.Name == w.Key) is { } g)
            {
                if (w.W > 0) { _settings.Windows[w.Key] = w; OpenWorkWindow(g, null); }
                else OpenWork(g);
            }
            else if (w.Key.StartsWith("tab:") && int.TryParse(w.Key[4..], out var idx)) { _settings.Windows[w.Key] = w; PopOutTab(idx); }
            else if (IsContextKey(w.Key) && ParseContextKey(w.Key) is { } context)
            {
                OpenContextTab(context.Target, context.End, show: false);
                if (w.W > 0 && _contextTabs.TryGetValue(w.Key, out var tab))
                {
                    _settings.Windows[WindowStateKey(w.Key)] = w;
                    TearOutWork(w.Key, null);
                    UpdatePopButton(tab);
                    _ = DrawContextTabAsync(tab);
                }
            }
        }
        ShowWork(l.ActiveWork);
        SaveSettings();
    }

    void SetActiveLayout(string? name)
    {
        _settings.ActiveLayout = name; SaveSettings();
        ToolTip.SetTip(LayoutTopBtn, name is null ? L("Layouts: Anordnung speichern und laden") : L("Layouts – aktiv: {0}", name));
    }

    static readonly string[] BuiltInLayouts = [K("Lesen"), K("Studium"), K("Wortstudie"), K("Schreiben"), K("Predigt"), K("Bibelstunde"), K("Zusammen"), K("Dashboard")];

    /// <summary>The texts name F11 for the focus mode: on a Mac, or after the shortcut was changed, it is another key.</summary>
    string WithFocusKey(string text) =>
        _keyActions.FirstOrDefault(a => a.Id == "focus") is { } a && GestureOf(a) is { Length: > 0 } g ? text.Replace("F11", Pretty(g)) : text;

    /// <summary>What a built-in layout is for, shown under its name in the layout panel.</summary>
    string LayoutHint(string n) => n switch
    {
        "Lesen" => WithFocusKey(L("Nur der Bibeltext, bildschirmfüllend und ohne Ablenkung (wie F11). F11 oder ✕ unten beendet es.")),
        "Studium" => L("Geteilt: links der Text, rechts die Studien-Werkzeuge, ganz rechts die Vers-Übersicht."),
        "Wortstudie" => L("Wortstudie an: Wörter im Text antippen, ganz rechts Grundtext und Bedeutung, daneben das Strong-Wörterbuch."),
        "Schreiben" => L("Geteilt: links der Text, rechts deine Dokumente."),
        "Predigt" => L("Geteilt: links der Text, rechts der Predigt-Editor, ganz rechts die Vers-Übersicht."),
        "Bibelstunde" => L("Geteilt: links der Text, rechts die Materialien und Live für die Handys."),
        "Zusammen" => L("Der Text mit „Zusammen studieren“ daneben: Chat, geteilte Verse, Mitlesen."),
        "Dashboard" => L("Text links, Bücher (Lexikon) und Notizen als eigene Fenster rechts daneben."),
        _ => "",
    };

    /// <summary>The name of a layout as shown (the built-in ones are translated, the user's own are shown as typed).</summary>
    static string LayoutLabel(string n) => BuiltInLayouts.Contains(n) ? L(n) : n;

    LayoutPreset? BuiltIn(string name) => name switch
    {
        "Lesen" => new() { SideOpen = false, Focus = true, WordStudy = false },
        "Studium" => new() { SideOpen = true, SideWidth = 400, SideTab = GuideTab, Split = true, Panes = [ReaderPane, "group:Studium"], PaneWidths = [0.55, 0.45] },
        "Wortstudie" => new() { SideOpen = true, SideWidth = 430, SideTab = 3, Split = true, Panes = [ReaderPane, "group:Lernen"], PaneWidths = [0.6, 0.4], WordStudy = true },
        "Schreiben" => new() { SideOpen = false, SideTab = GuideTab, Split = true, Panes = [ReaderPane, "group:Dokumente"], WordStudy = false },
        "Predigt" => new() { SideOpen = true, SideWidth = 380, SideTab = GuideTab, Split = true, Panes = [ReaderPane, "group:Planen"], WordStudy = false },
        "Bibelstunde" => new() { SideOpen = false, Split = true, Panes = [ReaderPane, "group:Material"], PaneWidths = [0.5, 0.5], WordStudy = false },
        "Zusammen" => new() { SideOpen = true, SideWidth = 460, SideTab = CollabTab, Split = false, WordStudy = false },
        "Dashboard" => WithoutWordStudy(DashboardLayout()),
        _ => null,
    };

    static LayoutPreset WithoutWordStudy(LayoutPreset l) { l.WordStudy = false; return l; }

    /// <summary>Bible text on the left, commentary and notes tiled on the right – each in its own window on the same screen.</summary>
    LayoutPreset DashboardLayout()
    {
#if MOBILE
        return new() { SideOpen = false, Split = false };
#else
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return new() { SideOpen = false, Split = false };
        var wa = screen.WorkingArea;
        int left = (int)(wa.Width * 0.58), right = wa.Width - left, half = wa.Height / 2;
        double s = screen.Scaling;
        return new()
        {
            SideOpen = false, Split = false,
            Windows =
            [
                new(wa.X + left, wa.Y, (int)(right / s), (int)(half / s) - 28, false) { Key = "group:Bücher" },
                new(wa.X + left, wa.Y + half, (int)(right / s), (int)(half / s) - 28, false) { Key = "tab:2" },
            ],
        };
#endif
    }

    /// <summary>The main window takes the left part of the screen so that the dashboard windows fit beside it.</summary>
    void PlaceMainForDashboard()
    {
#if MOBILE
        return;
#else
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return;
        var wa = screen.WorkingArea;
        WindowState = WindowState.Normal;
        Position = wa.Position;
        Width = wa.Width * 0.58 / screen.Scaling; Height = wa.Height / screen.Scaling;
#endif
    }

    LayoutPreset? FindLayout(string name) => _settings.Layouts.GetValueOrDefault(name) ?? BuiltIn(name);

    void SaveLayoutAs(string name)
    {
        _settings.Layouts[name] = CaptureLayout();
        SetActiveLayout(name);
        RefreshLayoutBox(name);
        StatusText.Text = L("Layout „{0}“ gespeichert: Leiste, Breite, Reiter und offene Fenster mit Position.", name);
    }

    /// <summary>Layout panel: all layouts as a list (click = load), a name field to save the current arrangement as a new layout.</summary>
    void ShowLayoutMenu()
    {
        var fly = new Flyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        var panel = new StackPanel { Spacing = 6, Width = 300 };
        fly.Content = panel;
        var name = new TextBox { PlaceholderText = L("Name, z. B. „Predigtvorbereitung“") };
        var info = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };

        void Fill()
        {
            panel.Children.Clear();
            panel.Children.Add(new TextBlock { Text = L("LAYOUTS"), Classes = { "eyebrow" } });
            panel.Children.Add(new TextBlock { Text = L("Ein Layout merkt sich Seitenleiste, Reiter und Fenster mit Position. Klick lädt es."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
            foreach (var n0 in BuiltInLayouts.Concat(_settings.Layouts.Keys.Except(BuiltInLayouts).Order()))
            {
                var n = n0; var custom = _settings.Layouts.ContainsKey(n);
                var title = (n == _settings.ActiveLayout ? "✓  " : "     ") + LayoutLabel(n);
                var hint = custom ? "" : LayoutHint(n);
                object content = hint.Length == 0 ? title : new StackPanel
                {
                    Spacing = 1,
                    Children =
                    {
                        new TextBlock { Text = title },
                        new TextBlock { Text = hint, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(19, 0, 0, 0) },
                    },
                };
                var load = new Button { Classes = { "seg" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Content = content };
                if (hint.Length > 0) { load.Height = double.NaN; load.MinHeight = 30; load.Padding = new(12, 6); }   // two lines: the hint must not be cut off
                load.Classes.Set("active", n == _settings.ActiveLayout);
                load.Click += (_, _) => { ApplyLayout(FindLayout(n)!, n); StatusText.Text = L("Layout „{0}“ geladen.", LayoutLabel(n)); Fill(); };
                var row = new DockPanel();
                if (custom)
                {
                    var del = new Button { Classes = { "tool" }, Width = 28, Height = 28, Content = new Icon { Data = Geometry.Parse("M18 6L6 18 M6 6l12 12"), IconSize = 13 } };
                    ToolTip.SetTip(del, L("Layout löschen"));
                    del.Click += (_, _) => { _settings.Layouts.Remove(n); if (_settings.ActiveLayout == n) SetActiveLayout(null); else SaveSettings(); RefreshLayoutBox(); Fill(); };
                    DockPanel.SetDock(del, Dock.Right); row.Children.Add(del);
                    var over = new Button { Classes = { "tool" }, Width = 28, Height = 28, Content = new Icon { Data = Geometry.Parse("M19 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11l5 5v11a2 2 0 0 1-2 2z M17 21v-8H7v8 M7 3v5h8"), IconSize = 13 } };
                    ToolTip.SetTip(over, L("Mit der aktuellen Anordnung überschreiben"));
                    over.Click += (_, _) => { SaveLayoutAs(n); info.Text = L("„{0}“ überschrieben.", n); Fill(); };
                    DockPanel.SetDock(over, Dock.Right); row.Children.Add(over);
                }
                row.Children.Add(load);
                panel.Children.Add(row);
            }
            panel.Children.Add(new Separator());
            panel.Children.Add(new TextBlock { Text = L("NEUES LAYOUT SPEICHERN"), Classes = { "eyebrow" } });
            panel.Children.Add(name);
            var save = new Button { Content = L("Als neues Layout speichern"), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Stretch };
            save.Click += (_, _) => Commit();
            panel.Children.Add(save);
            panel.Children.Add(info);
        }

        void Commit()
        {
            var n = name.Text?.Trim() ?? "";
            if (n.Length == 0) { info.Text = L("Gib dem Layout einen Namen."); return; }
            if (BuiltInLayouts.Contains(n)) { info.Text = L("Diesen Namen tragen schon eingebaute Layouts – wähle einen anderen."); return; }
            var existed = _settings.Layouts.ContainsKey(n);
            SaveLayoutAs(n); name.Text = ""; Fill();
            info.Text = existed ? L("„{0}“ überschrieben.", n) : L("Neues Layout „{0}“ gespeichert.", n);
        }
        name.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); };
        Fill();
        fly.ShowAt(Anchor(LayoutTopBtn));
    }

    void InitWindows()
    {
        // the search options and the hit chips never push the hit list out of the panel: they scroll within half of the height
        SearchDock.SizeChanged += (_, _) => FitSearchTop();
        LayoutTopBtn.Click += (_, _) => ShowLayoutMenu();
        // focus mode can be left with the mouse too: the layout "Lesen" switches it on from a menu, and not everyone knows F11
        if (FocusBar.Child is StackPanel focusRow)
        {
            var exitFocus = new Button { Classes = { "tool" }, Width = 44, Height = 34, Margin = new(18, 0, 0, 0), Content = new Icon { Data = Geometry.Parse("M18 6L6 18 M6 6l12 12"), IconSize = 14 } };
            ToolTip.SetTip(exitFocus, WithFocusKey(L("Fokus-Modus beenden (F11)")));
            exitFocus.Click += (_, _) => { if (_settings.FocusMode) ToggleFocusMode(); };
            focusRow.Children.Add(exitFocus);
        }
        SettingsTopBtn.Click += (_, _) => OpenWork(NavGroups.First(g => g.Name == "Mehr"), SettingsTab);
        PopOutDocsBtn.Click += (_, _) => OpenWork(NavGroups.First(g => g.Name == "Dokumente"));
        // anything else that takes over the main area ends the work tab
        foreach (var pane in new Control[] { Home, GraphPane, MapPane, TimelinePane, FamilyPane, KnowledgePane, WonderPane })
            pane.PropertyChanged += (_, e) => { { if (e.Property != IsVisibleProperty || !pane.IsVisible) return; AnimateIn(pane); if (_settings.SplitView) EnsureReaderPane(); else if (_activeWork is not null) ShowWork(null); } };
        WorkHost.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) UpdateReadBar(); };
        RebuildTabStrip();
        SetActiveLayout(_settings.ActiveLayout);
        RefreshLayoutBox();
        LayoutLoadBtn.Click += (_, _) =>
        {
            var name = (LayoutBox.SelectedItem as ComboBoxItem)?.Tag as string;
            var preset = name is null ? null : FindLayout(name);
            if (preset is null) { LayoutInfo.Text = L("Wähle zuerst ein Layout."); return; }
            ApplyLayout(preset, name); LayoutInfo.Text = L("Layout „{0}“ geladen.", name);
        };
        LayoutSaveBtn.Click += (_, _) =>
        {
            var name = LayoutNameBox.Text?.Trim() ?? "";
            if (name.Length == 0) { LayoutInfo.Text = L("Gib dem Layout einen Namen."); return; }
            if (BuiltInLayouts.Contains(name)) { LayoutInfo.Text = L("Diesen Namen tragen schon eingebaute Layouts."); return; }
            LayoutNameBox.Text = ""; SaveLayoutAs(name); LayoutInfo.Text = L("Layout „{0}“ gespeichert (neues Layout).", name);
        };
        LayoutDeleteBtn.Click += (_, _) =>
        {
            if ((LayoutBox.SelectedItem as ComboBoxItem)?.Tag is string n && _settings.Layouts.Remove(n)) { if (_settings.ActiveLayout == n) SetActiveLayout(null); SaveSettings(); RefreshLayoutBox(); LayoutInfo.Text = L("Layout „{0}“ gelöscht.", n); }
            else LayoutInfo.Text = L("Eingebaute Layouts lassen sich nicht löschen.");
        };
    }

    void RefreshLayoutBox(string? select = null)
    {
        var names = BuiltInLayouts.Concat(_settings.Layouts.Keys.Except(BuiltInLayouts).Order()).ToList();
        var items = names.Select(n => new ComboBoxItem { Content = LayoutLabel(n), Tag = n }).ToList();
        LayoutBox.ItemsSource = items;
        var want = select ?? _settings.ActiveLayout ?? names.First();
        LayoutBox.SelectedItem = items.FirstOrDefault(i => (string?)i.Tag == want) ?? items.First();
    }
}

public partial class MainWindow
{
    bool _sideHiddenForSettings;

    /// <summary>
    /// The settings fill the main area: the side panel goes away while they are shown and comes back with the text (only when it was open before).
    /// What the person chose for the panel (open or closed) stays saved as it was.
    /// </summary>
    void SideForSettings()
    {
        if (_phone || _settings.SplitView) return;
        var settings = _activeWork is { } k && _windows.TryGetValue(k, out var w) && w.Win is null && w.Current == SettingsTab;
        if (settings && SidePanel.IsVisible)
        {
            _sideHiddenForSettings = true;
            SetPanelOpen(false);
            _settings.SideOpen = true; SaveSettings();
        }
        else if (!settings && _sideHiddenForSettings)
        {
            _sideHiddenForSettings = false;
            if (!SideShown) SetPanelOpen(true);
        }
    }
}
