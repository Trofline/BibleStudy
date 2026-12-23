using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The settings start with an overview: a search field and fifteen tiles (Appearance, Reading, Download Bibles, Backup …; the ones only for a computer are left out on a phone). A tile shows the cards of its
/// area, the search shows every card that has the words. The cards themselves are the ones of the page as before: nothing is left out.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// The areas with the cards they hold, by their position on the page (0 Display, 1 Reading, 2 Windows and layouts, 3 Shortcuts, 4 Program and start,
    /// 5 Vault, 6 Own translation, 7 Download manager, 8 Offline, 9 Sources, 10 Plugins, 11 Feedback, 12 Backup, 13 Sync, 14 AI, 15 Updates, 16 Help, 17 Favourite translations: added in code, see InitTranslationFavorites, 18 Start page: see InitHomeSettings).
    /// </summary>
    static readonly (string Name, string Hint, string Icon, int[] Cards)[] SettingsAreas =
    [
        (K("Aussehen"), K("Sprache, Farben, Schrift"), "M12 22a10 10 0 1 1 10-10c0 2.2-1.8 3-3.5 3H16a2 2 0 0 0-1.5 3.3A1.6 1.6 0 0 1 12 22z M7.5 10.5h.01 M10.5 7.5h.01 M14.5 7.5h.01 M17.5 10.5h.01", [0]),
        (K("Lesen"), K("Markieren, Vorlesen, Verhalten"), "M2 4h6a4 4 0 0 1 4 4v12a3 3 0 0 0-3-3H2z M22 4h-6a4 4 0 0 0-4 4v12a3 3 0 0 1 3-3h7z", [1]),
        (K("Startseite"), K("Was sie zeigt, Reihenfolge"), "M3 11l9-8 9 8 M5 9.5V20h14V9.5 M10 20v-6h4v6", [18]),
        (K("Bibeln herunterladen"), K("Download-Manager, offline lesen"), "M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4 M7 10l5 5 5-5 M12 15V3", [7, 8]),
        (K("Übersetzungen und Quellen"), K("Lieblingsübersetzungen, Import, Quellen"), "M4 19.5v-15A2.5 2.5 0 0 1 6.5 2H20v20H6.5a2.5 2.5 0 0 1 0-5H20 M9 7h7 M9 11h5", [17, 6, 9]),
        (K("Plugins"), K("Bibel-Plugins"), "M12 2v4 M9 2v4 M15 2v4 M7 6h10v5a5 5 0 0 1-10 0z M12 16v6", [10]),
        (K("Vaults"), K("Mappen mit Notizen und Markierungen"), "M4 20h16a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.7-.9l-.8-1.2A2 2 0 0 0 7.9 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2z", [5]),
        (K("Sicherung"), K("Sichern und wiederherstellen"), "M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z M9 12l2 2 4-4", [12]),
        (K("Synchronisieren"), K("PC und Handy"), "M21 12a9 9 0 0 0-9-9 9.75 9.75 0 0 0-6.74 2.74L3 8 M3 3v5h5 M3 12a9 9 0 0 0 9 9 9.75 9.75 0 0 0 6.74-2.74L21 16 M16 16h5v5", [13]),
        (K("Fenster und Tastenkürzel"), K("Layouts, Tastenkürzel"), "M4 4h16a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z M2 9h20 M6 6.5h.01 M9 6.5h.01", [2, 3]),
        (K("Programm und Start"), K("Start, Infobereich, Uhr"), "M12 2v10 M18.4 6.6a9 9 0 1 1-12.8 0", [4]),
        (K("KI"), K("Claude, Ollama"), "M12 3l1.9 5.8L20 11l-6.1 2.2L12 19l-1.9-5.8L4 11l6.1-2.2z M19 3v4 M21 5h-4", [14]),
        (K("Hilfe"), K("Rundgänge, Handbuch, Quiz"), "M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20z M9.1 9a3 3 0 0 1 5.8 1c0 2-3 3-3 3 M12 17h.01", [16]),
        (K("Updates"), K("Version, was ist neu"), "M21 12a9 9 0 1 1-3-6.7L21 8 M21 3v5h-5", [15]),
        (K("Feedback"), K("Fehler melden, Ideen"), "M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20z M12 16v-4 M12 8h.01", [11]),
    ];

    readonly List<Border> _settingCards = [];
    readonly HashSet<Border> _platformHidden = [];
    readonly List<Control> _settingTiles = [];
    StackPanel? _settingsOverview, _settingsHead, _settingsResults;
    UniformGrid? _settingsTilesGrid;
    TextBlock? _settingsHeadTitle, _settingsNone;
    TextBox? _settingsSearch;

    void InitSettingsLayout()
    {
        var cards = SettingsStack.Children.OfType<Border>()
            .Where(b => b.Classes.Contains("card") && b.Child is StackPanel sp && sp.Children.Count > 0 && sp.Children[0] is TextBlock tb && tb.Classes.Contains("eyebrow"))
            .ToList();
        foreach (var card in cards)
        {
            var panel = (StackPanel)card.Child!;
            panel.Spacing = Math.Max(panel.Spacing, 14);   // the rows of a card had too little air between them
            _settingCards.Add(card);
            // what only a computer has, left out on a phone: keyboard shortcuts, windows and layouts, start with Windows and the tray,
            // plugins (programs for a computer). The AI card stays: on a phone it shows only the own API key and the instruction (see InitAiApi)
            if (AppPlatform.IsMobile && panel.GetLogicalDescendants().Any(d => d == KeysPanel || d == LayoutNameBox || d == StartWithWindowsCheck || d == PluginsList))
            {
                card.IsVisible = false; _platformHidden.Add(card); continue;
            }
            if (AppPlatform.IsMobile && panel.GetLogicalDescendants().Contains(StartMenuBtn)) ((TextBlock)panel.Children[0]).Text = L("FEEDBACK");
        }

        // the list of sections beside the page is not needed any more: the tiles and the search take its place
        if (SettingsJump.Parent is ScrollViewer tocScroll) (tocScroll.Parent as Panel)?.Children.Remove(tocScroll);
        else (SettingsJump.Parent as Panel)?.Children.Remove(SettingsJump);

        _settingsSearch = new TextBox { PlaceholderText = L("Einstellung suchen, z. B. „Schrift“ oder „Sicherung“"), Margin = new(0, 0, 0, 4) };
        _settingsSearch.TextChanged += (_, _) => ShowSettingsArea(null);
        _settingsNone = new TextBlock { Text = L("Keine Einstellung gefunden."), Classes = { "caption" }, IsVisible = false };
        _settingsTilesGrid = new UniformGrid { Columns = 2, Margin = new(0, 4, 0, 8) };   // room above and below for a tile that lifts
        for (var a = 0; a < SettingsAreas.Length; a++)
        {
            var area = a;
            var (name, hint, icon, ids) = SettingsAreas[a];
            var content = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    TileIcon(icon, BookGradient(SettingsAreas.Length <= 1 ? 0 : (double)a / (SettingsAreas.Length - 1))),
                    new TextBlock { Text = L(name), FontWeight = FontWeight.SemiBold, FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new(0, 4, 0, 0) },
                    new TextBlock { Text = L(hint), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
                },
            };
            var tile = new Button
            {
                Classes = { "ghost", "tilebtn" }, Padding = new(0), Margin = new(4),
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
                Content = new Border { Classes = { "card", "lift" }, Child = content, MinHeight = 112 },
            };
            tile.Click += (_, _) => ShowSettingsArea(area);
            // an area whose cards are all for a computer only does not show on a phone
            tile.IsVisible = ids.Any(i => i < _settingCards.Count && !_platformHidden.Contains(_settingCards[i]));
            _settingTiles.Add(tile);
            _settingsTilesGrid.Children.Add(tile);
        }
        _settingsResults = new StackPanel { Spacing = 2 };
        _settingsOverview = new StackPanel { Spacing = 8, Children = { _settingsSearch, _settingsNone, _settingsResults, _settingsTilesGrid } };
        // simple mode on or off: on the first page of the settings, above the tiles, where whoever finds the program too full looks first
        if (EasyModeCard.Parent is Panel easyHost) { easyHost.Children.Remove(EasyModeCard); _settingsOverview.Children.Insert(3, EasyModeCard); }

        var back = new Button { Content = L("← Alle Einstellungen"), Classes = { "tinted" }, HorizontalAlignment = HorizontalAlignment.Left, Padding = new(12, 6), CornerRadius = new(16) };
        back.Click += (_, _) => { if (_settingsSearch is { } s) s.Text = ""; ShowSettingsArea(null); };
        _settingsHeadTitle = new TextBlock { FontSize = 22, FontWeight = FontWeight.SemiBold, Margin = new(4, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
        _settingsHead = new StackPanel { Spacing = 4, IsVisible = false, Children = { back, _settingsHeadTitle } };

        // the way back stays above the page while it scrolls (it scrolled away with the page: one had to go all the way up to leave an area)
        if (SettingsScroll.Parent is Grid host)
        {
            host.RowDefinitions = new RowDefinitions("Auto,*");
            foreach (var c in host.Children) Grid.SetRow(c, 1);
            _settingsHead.Margin = new(8, 0, 16, 10);
            _settingsHead.MaxWidth = 1240;
            Grid.SetRow(_settingsHead, 0);
            host.Children.Add(_settingsHead);
        }
        else SettingsStack.Children.Insert(0, _settingsHead);
        SettingsStack.Children.Insert(0, _settingsOverview);
        // two tiles side by side on a phone, up to four on a wide screen
        SettingsScroll.SizeChanged += (_, e) => { if (_settingsTilesGrid is { } g) g.Columns = Math.Clamp((int)(e.NewSize.Width / 230), 2, 4); };
        ShowSettingsArea(null);
    }

    // (the colors of the areas run along the tiles as the colors of the books do in the book picker, gold to green: Elias found
    // a color of its own for every area scattered)
    /// <summary>The symbol of an area: white on a rounded colored square with a soft sheen (as the icons of the iOS settings).</summary>
    static Control TileIcon(string data, Color color)
    {
        var icon = new Icon { Data = Geometry.Parse(data), IconSize = 19, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Avalonia.Controls.Documents.TextElement.SetForeground(icon, Brushes.White);
        return new Border
        {
            Width = 36, Height = 36, CornerRadius = new(10), HorizontalAlignment = HorizontalAlignment.Left, Child = icon,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Lighter(color), 0), new GradientStop(color, 1) },
            },
            BoxShadow = BoxShadows.Parse("0 1 2 0 #33000000"),
        };
        static Color Lighter(Color c) => Color.FromRgb((byte)(c.R + (255 - c.R) * 0.18), (byte)(c.G + (255 - c.G) * 0.18), (byte)(c.B + (255 - c.B) * 0.18));
    }

    int? _settingsArea;

    /// <summary>Null: the overview (or the found cards while something is typed in the search); a number: the cards of that area.</summary>
    void ShowSettingsArea(int? area)
    {
        if (_settingsOverview is null || _settingsHead is null) return;
        var query = area is null ? (_settingsSearch?.Text ?? "").Trim() : "";
        var searching = query.Length > 0;
        _settingsArea = area;
        _settingsOverview.IsVisible = area is null;
        _settingsTilesGrid!.IsVisible = !searching;
        _settingsHead.IsVisible = area is not null;
        if (area is { } a) _settingsHeadTitle!.Text = L(SettingsAreas[a].Name);
        var words = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var shown = 0;
        _settingsResults!.Children.Clear();
        _resultSeen.Clear();
        // the order of the area (the most used card first), the rest of the page after them stays hidden
        var order = area is { } o ? SettingsAreas[o].Cards : [];
        for (var i = 0; i < _settingCards.Count; i++)
        {
            var card = _settingCards[i];
            if (_platformHidden.Contains(card)) continue;
            card.IsVisible = area is not null && order.Contains(i);
            if (searching) shown += AddResults(card, i, words);
        }
        if (area is not null)
        {
            // the cards of the area in its order, right after the heading
            var at = SettingsStack.Children.IndexOf(_settingsHead) + 1;
            foreach (var i in order)
                if (i < _settingCards.Count) { SettingsStack.Children.Remove(_settingCards[i]); SettingsStack.Children.Insert(at++, _settingCards[i]); }
        }
        // the switch for simple mode sits above the tiles, outside the areas: while searching it shows only when its label fits
        // (it stayed under "No setting found" for any word)
        var easyHit = searching && EasyModeCheck.Content is string easyLabel && words.All(w => easyLabel.ToLowerInvariant().Contains(w, StringComparison.Ordinal));
        EasyModeCard.IsVisible = !searching || easyHit;
        if (easyHit) shown++;
        _settingsNone!.IsVisible = searching && shown == 0;
        // the overview: the tiles come in one after the other; an area: its cards rise into place
        if (!searching && SettingsScroll.IsEffectivelyVisible)
        {
            if (area is null) Motion.Stagger(_settingTiles.Where(t => t.IsVisible), stepMs: 22, dy: 14, fromScale: 0.97);
            else Motion.Stagger(SettingsAreas[area.Value].Cards.Where(i => i < _settingCards.Count).Select(i => (Control)_settingCards[i]).Prepend(_settingsHead), stepMs: 45, dy: 18);
        }
        _settingsResults!.IsVisible = searching;
        SettingsScroll.Offset = default;
    }

    readonly HashSet<string> _resultSeen = [];

    /// <summary>Other words for the audio settings: whoever types "Klang" or "Sound" finds them too (here and in the command palette).</summary>
    static readonly string AudioWords = K("Audio Klang Klänge Ton Töne Geräusche Sound Sounds");

    /// <summary>The words of the program's language and the German and English ones, which people type in any language.</summary>
    static string AudioSearchWords => AudioWords + " " + L(AudioWords);

    /// <summary>Words a setting is found by besides its label.</summary>
    string AlsoCalled(Control c) => c == AudioHeading || c == SoundTonesCheck || c == AmbienceCheck || c == SoundVolumeLabel ? AudioSearchWords : "";

    /// <summary>
    /// The settings of a card whose label has all the words: one row each (the label, under it the area), a tap opens the area there.
    /// Labels are the texts of switches and buttons and the headings and captions before a choice.
    /// </summary>
    int AddResults(Border card, int index, string[] words)
    {
        var area = Array.FindIndex(SettingsAreas, a => a.Cards.Contains(index));
        if (area < 0) return 0;
        var count = 0;
        foreach (var d in card.GetLogicalDescendants().OfType<Control>())
        {
            if (_settingsResults!.Children.Count >= 40) break;
            if (!d.IsVisible || d.GetLogicalAncestors().OfType<Control>().Any(x => !x.IsVisible && x != card)) continue;
            var text = d switch
            {
                CheckBox { Content: string c } => c,
                RadioButton { Content: string r } => r,
                Button { Content: string b } => b,
                TextBlock tb when tb.Parent is not ContentControl && !tb.Classes.Contains("eyebrow") && (tb.Text?.Length ?? 0) is > 1 and < 90 => tb.Text,
                _ => null,
            };
            if (string.IsNullOrWhiteSpace(text)) continue;
            var low = (text + " " + AlsoCalled(d)).ToLowerInvariant();
            if (!words.All(w => low.Contains(w, StringComparison.Ordinal)) || !_resultSeen.Add(text)) continue;
            var target = d;
            var row = new Button
            {
                Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new(10, 6),
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = L(SettingsAreas[area].Name), Classes = { "caption" } },
                    },
                },
            };
            row.Click += (_, _) => RevealSetting(target);
            _settingsResults.Children.Add(row);
            count++;
        }
        return count;
    }

    /// <summary>Opens the area of the settings that holds this control (for the tour and for "take me to …"), then shows it.</summary>
    void RevealSetting(Control target)
    {
        var card = target.GetLogicalAncestors().OfType<Border>().FirstOrDefault(_settingCards.Contains) ?? (target as Border is { } b && _settingCards.Contains(b) ? b : null);
        if (card is null) return;
        var index = _settingCards.IndexOf(card);
        var area = Array.FindIndex(SettingsAreas, a => a.Cards.Contains(index));
        if (area < 0) return;
        if (_settingsArea != area) ShowSettingsArea(area);
        // the setting near the top, with what follows it below (only showing it at the lower edge hid what it is about)
        Dispatcher.UIThread.Post(() => target.BringIntoView(new Rect(0, 0, Math.Max(1, target.Bounds.Width), Math.Max(target.Bounds.Height, SettingsScroll.Bounds.Height * 0.75))), DispatcherPriority.Background);
    }
}
