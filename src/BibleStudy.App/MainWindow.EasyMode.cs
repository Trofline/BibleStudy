using Avalonia.Controls;
using Avalonia.Interactivity;

namespace BibleStudy.App;

/// <summary>
/// Simple mode for beginners: only what is needed to read the Bible, mark verses, write a note and search. Everything else (studying with the
/// original text, graphs, documents, the reading path, vaults, studying together, AI …) is hidden, not removed: nothing is lost, and one click
/// on "Alle Funktionen zeigen" (top bar), the settings, the "Mehr" sheet of the phone or the Mac menu brings the whole program back.
/// A new installation starts in simple mode (the setup asks); an existing one stays as it was.
/// </summary>
public partial class MainWindow
{
    bool _panelFolded;   // the side panel was folded away because the window got narrow

    /// <summary>The tabs simple mode keeps: search, notes, the verse overview, the explorer of one's marks, remembered verses, reading plans, settings, help and the handbook.</summary>
    static readonly HashSet<int> EasySideTabs = [0, 2, GuideTab, ExplorerTab, BookmarksTab, PlanTab, SettingsTab, 13, HandbookTab];

    /// <summary>The work areas on the rail simple mode keeps (by group name); the rest of them leave the rail.</summary>
    static readonly HashSet<string> EasyWorkAreas = ["Explorer", "Planen", "Mehr", "Hilfe"];

    /// <summary>The rail buttons of the work areas with the name of their group (their Tag is "adv").</summary>
    readonly Dictionary<Button, string> _workRailBtns = [];

    /// <summary>Simple mode is on (a shorthand for the many places that ask).</summary>
    bool Easy => _settings.EasyMode;

    /// <summary>The tabs of a group that are shown now: all of them, or in simple mode only the simple ones (never none).</summary>
    static List<int> ShownTabs(IEnumerable<int> tabs, bool easy)
    {
        var all = tabs.ToList();
        if (!easy) return all;
        var some = all.Where(EasySideTabs.Contains).ToList();
        return some.Count > 0 ? some : all;
    }

    void InitEasyMode()
    {
        ModeTopBtn.Click += async (_, _) => await LeaveEasyModeAsync();
        EasyModeCheck.IsChecked = _settings.EasyMode;
        EasyModeCheck.IsCheckedChanged += (_, _) => { if (EasyModeCheck.IsChecked != _settings.EasyMode) SetEasyMode(EasyModeCheck.IsChecked == true); };
        ApplyEasyMode();
    }

    /// <summary>
    /// The button at the top (and the Mac menu) turned simple mode off at the first click, also by mistake: it asks first, and only a yes shows
    /// every feature. The switch in the settings and the row in the phone's "Mehr" sheet stay without a question (there one switches on purpose).
    /// </summary>
    async Task LeaveEasyModeAsync()
    {
        if (!_settings.EasyMode) return;
        var answer = await AskAsync(L("Einfach-Modus ausschalten?"),
            L("Dann siehst du alle Funktionen: Grundtext, Wortstudie, Graphen, Dokumente, Zusammen studieren und mehr. In den Einstellungen kannst du jederzeit zum Einfach-Modus zurück."),
            L("Ausschalten"), L("Abbrechen"));
        if (answer == 0) SetEasyMode(false);
    }

    /// <summary>Switches simple mode on or off, remembers it and shows the program accordingly.</summary>
    void SetEasyMode(bool on, bool quiet = false)
    {
        if (_settings.EasyMode == on) { ApplyEasyMode(); return; }
        _settings.EasyMode = on;
        SaveSettings();
        ApplyEasyMode();
        if (!quiet) StatusText.Text = (on ? L("Einfach-Modus ist an: nur das Wichtigste ist zu sehen. Alle Funktionen kommen mit einem Klick zurück.") : L("Alle Funktionen sind wieder sichtbar."));
    }

    /// <summary>The extra shortcuts in the reading bar only where there is room: in the normal-sized window the bar is full with its own buttons (they were cut off).</summary>
    double _foldWidth = -1;

    void UpdateReadQuick()
    {
        var wide = Bounds.Width - PresenterWidth;   // (the speaker's view of a presentation stands beside everything else)
        if (!IsPhone) SidePanel.MaxWidth = Math.Max(300, wide - 460);   // a narrow window keeps room for the text: the panel gives way
        // below about 1000 wide the open panel took half of the window: it folds away by itself and comes back when there is room again
        // (the choice saved in the settings stays the user's)
        // on a phone only when the width changed (turned): the keyboard coming up for a text box makes the window lower, and that folded
        // the page away under the finger (the name of a new folder in the explorer opened over the reading text)
        if (IsPhone && Math.Abs(wide - _foldWidth) < 1) { FitReadBar(); return; }
        _foldWidth = wide;
        if (wide > 0 && wide < 1000 && SidePanel.IsVisible && !_panelFolded) { _panelFolded = true; var keep = _settings.SideOpen; SetPanelOpen(false); _settings.SideOpen = keep; SaveSettings(); }
        else if (wide >= 1100 && _panelFolded) { _panelFolded = false; if (_settings.SideOpen && !SideShown) SetPanelOpen(true); }
        FitReadBar();
    }

    void ApplyEasyMode()
    {
        if (_ownWords) SetOwnWords(false);   // it keeps in mind which buttons of the search to bring back
        var easy = _settings.EasyMode;
        if (EasyModeCheck.IsChecked != easy) EasyModeCheck.IsChecked = easy;
        // the way back is always in sight: in simple mode the top bar says how to see everything (in the full program the switch lives in the settings)
        ModeTopBtn.IsVisible = easy && !AppPlatform.IsMobile;
        ModeTopText.Text = L("Alle Funktionen zeigen");
        ToolTip.SetTip(ModeTopBtn, L("Einfach-Modus ist an. Klick: alle Funktionen zeigen."));
        for (var i = 0; i < SideTabs.ItemCount; i++)
            if (SideTabs.Items[i] is TabItem tab) tab.IsVisible = !easy || EasySideTabs.Contains(i);
        // word study and the extra columns need the original text and several translations: off in simple mode (their buttons are gone)
        if (easy && StudyBtn.IsChecked == true) StudyBtn.IsChecked = false;
        // the search keeps its field, scope, more options, help and the topic search; building a search, the Greek/Hebrew keyboard and the word calculator go
        SearchBuilderBtn.IsVisible = !easy;
        _calcBtn.IsVisible = !easy;
        if (_searchKeyboardBtn is not null) _searchKeyboardBtn.IsVisible = !easy;
        // a group of the side panel stays in the rail when simple mode keeps one of its tabs (the verse overview, not the Greek; no AI, no studying together)
        foreach (var b in Rail.Children.OfType<Button>()) if (b.Tag is NavGroup g) b.IsVisible = !easy || g.Tabs.Any(t => EasySideTabs.Contains(t.Index));
        // the work areas below the line: in simple mode only the explorer, planning (reading plans), settings and help
        foreach (var c in Rail.Children.OfType<Control>())
            if (c.Tag is "adv")
                c.IsVisible = !CompactLook && (!easy || c is not Button b || (_workRailBtns.TryGetValue(b, out var name) && EasyWorkAreas.Contains(name)));
        // work areas already open were built with all their tabs: they are built anew with the tabs of this mode when they are opened again
        ForgetDockedWorkAreas();
        UpdateReadQuick();
        // the chosen side tab might be hidden now: go to the first one that is shown
        if (easy && !EasySideTabs.Contains(SideTabs.SelectedIndex)) SideTabs.SelectedIndex = 0;
        SyncNav(); FitTopBar(); FitReadBar();
        if (_shellOn) RefreshPhoneShell();
    }

    /// <summary>
    /// Work areas docked in the main window were built with the tabs of the mode they were opened in: those whose tabs differ now are put back
    /// (their tab closes) and come again with the right tabs at the next click. Loose windows stay as they are.
    /// </summary>
    void ForgetDockedWorkAreas()
    {
        foreach (var d in _windows.Values.Where(d => d.Key.StartsWith("group:") && d.Win is null && !d.Side).ToList())
        {
            var group = NavGroups.FirstOrDefault(g => "group:" + g.Name == d.Key);
            if (group is null) continue;
            if (!ShownTabs(group.Tabs.Select(t => t.Index), _settings.EasyMode).SequenceEqual(d.Indices)) Restore(d);
        }
    }
}
