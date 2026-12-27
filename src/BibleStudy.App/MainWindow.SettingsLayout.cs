using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The settings: the areas at the left (in four sections, with a search above), the chosen area at the right, as the settings of an iPad or a Mac.
/// Where there is no room for both (a phone, a narrow window) the list fills the page and an area opens in its place, with a way back.
/// What stands in the areas is written down in MainWindow.SettingsPages.cs.
/// </summary>
public partial class MainWindow
{
    /// <summary>From this width on the list of areas stands beside the area.</summary>
    const double SettingsWide = 760;

    /// <summary>One area of the settings. The names are used by "Alle Funktionen" ("set:area:Vaults") and by the handbook.</summary>
    internal sealed record SettingsArea(string Section, string Name, string Hint, string Icon, Func<MainWindow, SetGroup[]> Page, bool ComputerOnly = false);

    readonly List<StackPanel> _settingsPages = [];
    readonly List<Button> _settingsNavRows = [];
    readonly List<Border> _settingsNavCards = [];
    readonly List<Control> _settingsNavOnlyNarrow = [];
    readonly List<SetEntry> _setEntries = [];
    readonly List<(Control Body, Action Open)> _setFolds = [];
    StackPanel? _settingsAreaList, _settingsResults;
    Grid? _settingsNav, _settingsPageSide;
    Button? _settingsBack;
    TextBlock? _settingsHeadTitle, _settingsHeadHint, _settingsNone;
    TextBox? _settingsSearch;
    bool _settingsWide = true;

    /// <summary>The open area; null: none was chosen yet (a phone shows the list then, a wide window the first area).</summary>
    int? _settingsArea;

    void InitSettingsLayout()
    {
        // Out of the window until everything is in its place: a control that comes into the window gets its styles then, and all the settings
        // came in twice (over half a second of the start on a PC).
        (SettingsScroll.Parent as Panel)?.Children.Remove(SettingsScroll);
        for (var a = 0; a < SettingsAreas.Length; a++)
        {
            var area = SettingsAreas[a];
            var page = new StackPanel { Spacing = 22, IsVisible = false, Classes = { "setpage" } };
            _settingsPages.Add(page);
            // what only a computer has is not there on a phone: windows, shortcuts, plugins
            if (area.ComputerOnly && AppPlatform.IsMobile) continue;
            foreach (var group in area.Page(this))
            {
                page.Children.Add(group.Root);
                foreach (var e in group.Entries) { e.Area = a; _setEntries.Add(e); }
            }
        }
        SettingsScroll.Content = new Panel { Classes = { "setpages" } };
        ((Panel)SettingsScroll.Content).Children.AddRange(_settingsPages);

        _settingsNav = BuildSettingsNav();
        _settingsPageSide = BuildSettingsPageSide();
        SettingsHost.Children.Add(_settingsNav);
        SettingsHost.Children.Add(_settingsPageSide);
        _settingsWide = !AppPlatform.IsMobile;
        SettingsHost.SizeChanged += (_, e) =>
        {
            if (e.NewSize.Width <= 0 || e.NewSize.Width >= SettingsWide == _settingsWide) return;
            _settingsWide = !_settingsWide;
            FitSettings();
        };
        FitSettings();
    }

    /// <summary>The search and the list of the areas.</summary>
    Grid BuildSettingsNav()
    {
        _settingsSearch = new TextBox { PlaceholderText = L("Einstellung suchen …"), Classes = { "setsearch" } };
        AutomationProperties.SetName(_settingsSearch, L("Einstellung suchen …"));
        _settingsSearch.TextChanged += (_, _) => SearchSettings();
        _settingsSearch.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape && _settingsSearch.Text is { Length: > 0 }) { _settingsSearch.Text = ""; e.Handled = true; } };
        _settingsNone = new TextBlock { Text = L("Keine Einstellung gefunden."), Classes = { "caption" }, IsVisible = false, Margin = new(12, 4) };
        _settingsResults = new StackPanel { Spacing = 2, IsVisible = false };
        _settingsAreaList = new StackPanel { Spacing = 14 };
        var shown = Enumerable.Range(0, SettingsAreas.Length).Where(a => _settingsPages[a].Children.Count > 0).ToList();
        foreach (var section in shown.GroupBy(a => SettingsAreas[a].Section))
        {
            var rows = new StackPanel();
            foreach (var a in section)
            {
                if (rows.Children.Count > 0) { var line = new Border { Classes = { "ownline" }, Margin = new(62, 0, 0, 0) }; _settingsNavOnlyNarrow.Add(line); rows.Children.Add(line); }
                rows.Children.Add(SettingsNavRow(a, (double)shown.IndexOf(a) / Math.Max(1, shown.Count - 1)));
            }
            var card = new Border { Classes = { "setnavcard" }, Child = rows };
            _settingsNavCards.Add(card);
            _settingsAreaList.Children.Add(new StackPanel { Spacing = 5, Children = { new TextBlock { Text = L(section.Key), Classes = { "setsection" } }, card } });
        }
        var list = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = new StackPanel { Classes = { "setnavlist" }, Children = { _settingsNone, _settingsResults, _settingsAreaList } },
        };
        Grid.SetRow(list, 1);
        return new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 12, Children = { _settingsSearch, list } };
    }

    /// <summary>An area in the list: its symbol, its name and (where the list has the page for itself) what is in it.</summary>
    Button SettingsNavRow(int area, double place)
    {
        var a = SettingsAreas[area];
        var hint = new TextBlock { Text = L(a.Hint), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        var chevron = new Icon { Data = Geometry.Parse(IcoChevron), IconSize = 15, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.5 };
        _settingsNavOnlyNarrow.Add(hint); _settingsNavOnlyNarrow.Add(chevron);
        var words = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = L(a.Name), Classes = { "setname" }, TextWrapping = TextWrapping.Wrap }, hint } };
        Grid.SetColumn(words, 1); Grid.SetColumn(chevron, 2);
        var row = new Button
        {
            Classes = { "setnav" },
            // (the colors run along the list as the colors of the books do in the book picker, gold to green: a color of its own for every area looked scattered)
            Content = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 12, Children = { TileIcon(a.Icon, BookGradient(place)), words, chevron } },
        };
        AutomationProperties.SetName(row, L(a.Name));
        row.Click += (_, _) => ShowSettingsArea(area);
        row.Tag = area;
        _settingsNavRows.Add(row);
        return row;
    }

    /// <summary>The page of an area: its name stays above while the settings scroll, with the way back where the list is not beside it.</summary>
    Grid BuildSettingsPageSide()
    {
        _settingsBack = new Button { Content = L("← Alle Einstellungen"), Classes = { "tinted" }, HorizontalAlignment = HorizontalAlignment.Left, Padding = new(12, 6), Margin = new(0, 0, 0, 6), CornerRadius = new(16) };
        _settingsBack.Click += (_, _) => { if (_settingsSearch is { } s) s.Text = ""; ShowSettingsArea(null); };
        _settingsHeadTitle = new TextBlock { FontSize = 24, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        _settingsHeadHint = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        var head = new StackPanel { Classes = { "sethead" }, Spacing = 2, Children = { _settingsBack, _settingsHeadTitle, _settingsHeadHint } };
        Grid.SetRow(SettingsScroll, 1);
        return new Grid { RowDefinitions = new("Auto,*"), Children = { head, SettingsScroll } };
    }

    /// <summary>Both sides beside each other or one at a time.</summary>
    void FitSettings()
    {
        if (_settingsNav is null || _settingsPageSide is null) return;
        SettingsHost.Classes.Set("wide", _settingsWide);
        SettingsHost.ColumnDefinitions = new(_settingsWide ? "278,*" : "*");
        SettingsHost.ColumnSpacing = _settingsWide ? 26 : 0;
        Grid.SetColumn(_settingsPageSide, _settingsWide ? 1 : 0);
        foreach (var c in _settingsNavOnlyNarrow) c.IsVisible = !_settingsWide;
        foreach (var c in _settingsNavCards) c.Classes.Set("card", !_settingsWide);
        _settingsBack!.IsVisible = !_settingsWide;
        ShowSettingsArea(_settingsArea);
    }

    /// <summary>The symbol of an area: white on a rounded colored square with a soft sheen (as the icons of the iOS settings).</summary>
    static Control TileIcon(string data, Color color)
    {
        var icon = new Icon { Data = Geometry.Parse(data), IconSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Avalonia.Controls.Documents.TextElement.SetForeground(icon, Brushes.White);
        return new Border
        {
            Width = 28, Height = 28, CornerRadius = new(8), VerticalAlignment = VerticalAlignment.Center, Child = icon,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Lighter(color), 0), new GradientStop(color, 1) },
            },
        };
        static Color Lighter(Color c) => Color.FromRgb((byte)(c.R + (255 - c.R) * 0.18), (byte)(c.G + (255 - c.G) * 0.18), (byte)(c.B + (255 - c.B) * 0.18));
    }

    /// <summary>Opens an area; null: the list of the areas (where it is beside the area, the first area opens).</summary>
    void ShowSettingsArea(int? area)
    {
        if (_settingsNav is null || _settingsPageSide is null) return;
        if (area is { } wanted && _settingsPages[wanted].Children.Count == 0) area = null;   // an area this device does not have
        var before = Enumerable.Range(0, _settingsPages.Count).FirstOrDefault(i => _settingsPages[i].IsVisible, -1);
        _settingsArea = area;
        var open = area ?? (_settingsWide ? 0 : -1);
        _settingsNav.IsVisible = _settingsWide || open < 0;
        _settingsPageSide.IsVisible = open >= 0;
        for (var i = 0; i < _settingsPages.Count; i++) _settingsPages[i].IsVisible = i == open;
        foreach (var row in _settingsNavRows) row.Classes.Set("active", _settingsWide && row.Tag is int a && a == open);
        if (open >= 0)
        {
            _settingsHeadTitle!.Text = L(SettingsAreas[open].Name);
            _settingsHeadHint!.Text = L(SettingsAreas[open].Hint);
            if (SettingsAreas[open].Name == VaultsArea) ShowVaultRows();   // the numbers of the vaults as they are now
        }
        if (open != before)
        {
            SettingsScroll.Offset = default;
            if (SettingsHost.IsEffectivelyVisible)
            {
                if (open >= 0) Motion.Stagger(_settingsPages[open].Children.Where(c => c.IsVisible), stepMs: 35, dy: 12, max: 6);
                else Motion.Stagger(_settingsAreaList!.Children, stepMs: 35, dy: 12, max: 6);
            }
        }
    }

    /// <summary>On a phone: from an area back to the list. False when there is nothing to go back from.</summary>
    bool SettingsBack()
    {
        if (_settingsWide || _settingsArea is null || !SettingsHost.IsEffectivelyVisible) return false;
        ShowSettingsArea(null);
        return true;
    }

    // ---- search --------------------------------------------------------------------------------------------------------

    /// <summary>Other words for the audio settings: whoever types "Klang" or "Sound" finds them too (here and in the command palette).</summary>
    static readonly string AudioWords = K("Audio Klang Klänge Ton Töne Geräusche Sound Sounds");

    /// <summary>The words of the program's language and the German and English ones, which people type in any language.</summary>
    static string AudioSearchWords => AudioWords + " " + L(AudioWords);

    /// <summary>
    /// The settings that have all the words: in the name (they come first), in what is written under it, or in the name of their area and group.
    /// The list stands in the place of the areas; a tap opens the area there.
    /// </summary>
    void SearchSettings()
    {
        if (_settingsResults is not { } list || _settingsAreaList is null) return;
        var words = (_settingsSearch?.Text ?? "").Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        list.Children.Clear();
        _settingsAreaList.IsVisible = words.Length == 0;
        list.IsVisible = words.Length > 0;
        _settingsNone!.IsVisible = false;
        if (words.Length == 0) return;
        if (!_settingsWide && _settingsArea is not null) ShowSettingsArea(null);
        bool Has(string text) => words.All(w => text.Contains(w, StringComparison.Ordinal));
        var found = new List<(int Rank, string Title, string Where, Action Open)>();
        for (var a = 0; a < SettingsAreas.Length; a++)
        {
            var at = a;
            if (_settingsPages[a].Children.Count > 0 && Has(L(SettingsAreas[a].Name).ToLowerInvariant())) found.Add((0, L(SettingsAreas[a].Name), L(SettingsAreas[a].Hint), () => ShowSettingsArea(at)));
        }
        foreach (var e in _setEntries)
        {
            if (!e.Shows() || e.Title() is not { Length: > 1 } title) continue;
            var place = L(SettingsAreas[e.Area].Name);
            if (e.Group.Title is { Length: > 0 } group && group != place && group != title) place += " › " + group;
            var low = title.ToLowerInvariant();
            var rank = Has(low) ? 1 : Has($"{low} {e.Hint} {e.Words}".ToLowerInvariant()) ? 2 : Has($"{low} {e.Hint} {e.Words} {place}".ToLowerInvariant()) ? 3 : -1;
            if (rank >= 0) found.Add((rank, title, place, () => RevealSetting(e.Target)));
        }
        foreach (var (_, title, where, open) in found.OrderBy(f => f.Rank).DistinctBy(f => (f.Title, f.Where)).Take(40))
        {
            var row = new Button
            {
                Classes = { "setnav", "found" },
                Content = new StackPanel { Spacing = 1, Children = { new TextBlock { Text = title, Classes = { "setname" }, TextWrapping = TextWrapping.Wrap }, new TextBlock { Text = where, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap } } },
            };
            row.Click += (_, _) => open();
            list.Children.Add(row);
        }
        _settingsNone.IsVisible = list.Children.Count == 0;
    }

    /// <summary>Opens the area of the settings that holds this control (for the tour, the search and "take me to …"), shows it and lights its row up for a moment.</summary>
    void RevealSetting(Control target)
    {
        var chain = target.GetLogicalAncestors().OfType<Control>().Prepend(target).ToList();
        var area = _settingsPages.FindIndex(chain.Contains);
        if (area < 0) return;
        if (_settingsArea != area) ShowSettingsArea(area);
        foreach (var (body, open) in _setFolds) if (chain.Contains(body)) open();
        var row = chain.OfType<Border>().FirstOrDefault(b => b.Classes.Contains("setrow"));
        // the setting near the top, with what follows it below (only showing it at the lower edge hid what it is about)
        Dispatcher.UIThread.Post(() =>
        {
            target.BringIntoView(new Rect(0, 0, Math.Max(1, target.Bounds.Width), Math.Max(target.Bounds.Height, SettingsScroll.Bounds.Height * 0.75)));
            if (row is null) return;
            row.Classes.Add("lit");
            DispatcherTimer.RunOnce(() => row.Classes.Remove("lit"), TimeSpan.FromMilliseconds(1600));
        }, DispatcherPriority.Background);
    }
}
