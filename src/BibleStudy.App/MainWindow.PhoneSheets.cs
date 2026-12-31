using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The look of the two sheets of the phone ("Werkzeuge" and "Mehr"), in the manner of iOS: what belongs together sits in one rounded
/// group, each action has a small coloured symbol (the colours of the settings tiles, BookGradient), the actions of the chapter are tiles
/// in a tidy grid and the settings of the program are rows with their current value on the right. Before, both sheets were a loose grid
/// of grey symbols over the whole width, with labels cut off ("Markierungen aus allen Vaul…") and a chevron as the symbol of "Sprache"
/// (Elias: "the More and Tools views just look ugly").
/// </summary>
public partial class MainWindow
{
    /// <summary>A small square of colour with a white symbol (as the symbols of the iOS settings).</summary>
    static Border Chip(Geometry? icon, Color color, double size = 40, double iconSize = 21)
    {
        var mark = new Icon { Data = icon, IconSize = iconSize, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Avalonia.Controls.Documents.TextElement.SetForeground(mark, Brushes.White);
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.28), Child = mark, Classes = { "chip" },
            Background = ChipBrush(color),
            BoxShadow = BoxShadows.Parse("0 1 2 0 #30000000"),
        };
    }

    static IBrush ChipBrush(Color color)
    {
        static Color Lighter(Color c) => Color.FromRgb((byte)(c.R + (255 - c.R) * 0.2), (byte)(c.G + (255 - c.G) * 0.2), (byte)(c.B + (255 - c.B) * 0.2));
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Lighter(color), 0), new GradientStop(color, 1) },
        };
    }

    /// <summary>
    /// The symbols of a sheet take their colours one after the other along the gradient of the settings tiles, from the top of the sheet to
    /// its bottom (gold, orange, rose, violet, blue, teal, green), so the colours run in order instead of jumping (Elias: "zu durchmischt").
    /// </summary>
    static void PaintInOrder(IEnumerable<Control> parts)
    {
        var chips = parts.SelectMany(p => p.GetLogicalDescendants().Prepend(p)).OfType<Border>().Where(b => b.Classes.Contains("chip")).ToList();
        for (var i = 0; i < chips.Count; i++) chips[i].Background = ChipBrush(Hue(i, chips.Count));
    }

    /// <summary>The title of a group, small and quiet above it.</summary>
    static TextBlock SheetGroupTitle(string text) => new()
    {
        Text = text, FontSize = 13, FontWeight = FontWeight.SemiBold, Classes = { "caption" }, Margin = new Thickness(14, 14, 0, 6),
    };

    /// <summary>A rounded group of the sheet: its ground is a step lighter than the sheet, as the grouped lists of iOS.</summary>
    Border Group(Control content)
    {
        var b = new Border { CornerRadius = new CornerRadius(16), ClipToBounds = true, Child = content, Classes = { "sheetgroup" } };
        b.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        return b;
    }

    /// <summary>A tile of a group's grid: a coloured symbol above a label of up to two lines (never cut in the middle of a word).</summary>
    Button GroupTile(string label, Geometry? icon, Color color, Action press, bool on = false)
    {
        var text = new TextBlock
        {
            Text = label, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxLines = 2,
            HorizontalAlignment = HorizontalAlignment.Center, LineHeight = 15,
        };
        Control chip = Chip(icon, color, 44, 22);
        if (on)
        {
            // switched on (the chapter is read …): a check on the corner of its symbol
            var tick = new Border
            {
                Width = 18, Height = 18, CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -5, -5, 0), BorderThickness = new Thickness(2),
                Child = new Icon { Data = Geo("M5 12l5 5 9-10"), IconSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            tick.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccent"));
            tick.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsSurface"));
            Avalonia.Controls.Documents.TextElement.SetForeground(tick.Child, Brushes.White);
            chip = new Grid { Width = 44, Height = 44, HorizontalAlignment = HorizontalAlignment.Center, Children = { chip, tick } };
            text.FontWeight = FontWeight.SemiBold;
        }
        var stack = new StackPanel { Spacing = 7, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Children = { chip, text } };
        var b = new Button
        {
            Classes = { "ghost", "sheettile" }, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Top,
            Padding = new Thickness(2, 12, 2, 8), Margin = new Thickness(2), MinHeight = 92, CornerRadius = new CornerRadius(12), Content = stack,
        };
        Avalonia.Automation.AutomationProperties.SetName(b, label);
        b.Click += (_, _) => press();
        return b;
    }

    /// <summary>The tiles of a group, three to a row.</summary>
    Border TileGroup(IEnumerable<Control> tiles)
    {
        var g = new UniformGrid { Columns = 3, Margin = new Thickness(6) };
        foreach (var t in tiles) g.Children.Add(t);
        return Group(g);
    }

    /// <summary>A row of a list group: symbol, label, the current value or a switch on the right, a fine line below (not under the last).</summary>
    Button GroupRow(string label, Geometry? icon, Color color, Action press, string? value = null, bool? toggle = null, bool chevron = true)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), MinHeight = 34 };
        var chip = Chip(icon, color, 30, 17);
        chip.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(chip);
        var text = new TextBlock { Text = label, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 8, 0) };
        Grid.SetColumn(text, 1); grid.Children.Add(text);
        if (value is not null)
        {
            var v = new TextBlock { Text = value, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 150, Margin = new Thickness(0, 0, 4, 0) };
            v.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
            Grid.SetColumn(v, 2); grid.Children.Add(v);
        }
        if (toggle is bool on)
        {
            // the look of an iOS switch; the whole row turns it over
            var knob = new Border { Width = 23, Height = 23, CornerRadius = new CornerRadius(11.5), Background = Brushes.White, HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(2), BoxShadow = BoxShadows.Parse("0 1 3 0 #40000000") };
            var track = new Border { Width = 46, Height = 27, CornerRadius = new CornerRadius(13.5), Child = knob, VerticalAlignment = VerticalAlignment.Center };
            track.Bind(Border.BackgroundProperty, this.GetResourceObservable(on ? "BsAccent" : "BsBorder"));
            Grid.SetColumn(track, 3); grid.Children.Add(track);
        }
        else if (chevron)
        {
            var c = new Icon { Data = Geo("M9 6l6 6-6 6"), IconSize = 15, Opacity = 0.45, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(c, 3); grid.Children.Add(c);
        }
        var b = new Button
        {
            Classes = { "ghost", "sheetrow" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(12, 8, 14, 8), CornerRadius = new CornerRadius(0), MinHeight = 50, Content = grid,
        };
        Avalonia.Automation.AutomationProperties.SetName(b, label);
        b.Click += (_, _) => press();
        return b;
    }

    /// <summary>The rows of a list group, with fine lines between them that start where the labels start (as in iOS).</summary>
    Border ListGroup(IEnumerable<Control> rows)
    {
        var stack = new StackPanel();
        var first = true;
        foreach (var r in rows)
        {
            if (!first)
            {
                var line = new Border { Height = 0.75, Margin = new Thickness(54, 0, 0, 0) };
                line.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsBorder"));
                stack.Children.Add(line);
            }
            stack.Children.Add(r);
            first = false;
        }
        return Group(stack);
    }

    /// <summary>The symbol of a button of the desktop bars, or one that fits it when it shows only a word.</summary>
    Geometry? IconOf(Control source) => source.GetLogicalDescendants().OfType<Icon>().FirstOrDefault()?.Data ?? FallbackIcon(source);

    /// <summary>Closes the sheet, then presses the button of the desktop bars (its logic stays where it is).</summary>
    Action PressLater(Control source) => () => { ShowSheet(null); Dispatcher.UIThread.Post(() => PressButton(source), DispatcherPriority.Background); };

    /// <summary>A colour along the settings gradient for the i-th of n.</summary>
    static Color Hue(int i, int n) => BookGradient(n <= 1 ? 0 : (double)i / (n - 1));

    /// <summary>What can be done with this chapter: the toolbar of the desktop, with labels, in groups.</summary>
    void ShowToolsSheet()
    {
        // simple mode: "Gelesen", marking, remembering and reading aloud; the chapter report, diagrams, views, columns and word study are for studying
        var chapter = Easy ? new (Control Src, string? Label)[] { (ReadBtn, null) }
            : new (Control Src, string? Label)[] { (ReadBtn, null), (QuickReportBtn, null), (QuickPericopeBtn, null), (QuickSentenceBtn, null), (QuickStatsBtn, null), (QuickMemoryBtn, null) };
        var view = Easy ? Array.Empty<(Control Src, string? Label)>() : new (Control Src, string? Label)[] { (ViewBtn, null), (ViewsBtn, null), (ParallelBtn, null), (StudyBtn, null) };
        var mark = Easy ? new (Control Src, string? Label)[] { (MarkBtn, null), (BookmarkBtn, null), (SpeakBtn, null) }
            : new (Control Src, string? Label)[] { (MarkBtn, null), (QuickMarkBtn, L("Schnellmarkieren")), (BookmarkBtn, null), (SpeakBtn, null), (AudioBtn, null) };
        var all = chapter.Concat(view).Concat(mark).ToList();
        Button Tile((Control Src, string? Label) t) => GroupTile(t.Label ?? SpillLabel(t.Src), IconOf(t.Src), Hue(all.IndexOf(t), all.Count + 1), PressLater(t.Src), t.Src is ToggleButton { IsChecked: true });
        var size = GroupTile(L("Schriftgröße"), Geo("M4 7V4h16v3 M9 20h6 M12 4v16"), Hue(all.Count, all.Count + 1), () => Dispatcher.UIThread.Post(ShowFontBar, DispatcherPriority.Background));
        // the whole chapter onto the Merkliste, to read it later (lit when it is there)
        var keep = GroupTile(_vault.IsChapterBookmarked(_curBook, _curChapter) ? L("Kapitel gemerkt") : L("Kapitel merken"), Geo(IcoBookmark), Hue(chapter.Length, all.Count + 1),
            () => { ShowSheet(null); ToggleChapterBookmark(); }, _vault.IsChapterBookmarked(_curBook, _curChapter));
        var keyWords = GroupTile(L("Schlüsselwörter …"), Geo(IcoKeyword), Hue(all.Count - 1, all.Count + 1), () => { ShowSheet(null); Dispatcher.UIThread.Post(ShowKeywordList, DispatcherPriority.Background); });
        var parts = Easy
            ? new List<Control>
            {
                SheetGroupTitle(L("Dieses Kapitel")), TileGroup(chapter.Select(Tile).Append(keep).Append(size)),
                SheetGroupTitle(L("Markieren") + " · " + L("Anhören")), TileGroup(mark.Select(Tile)),
            }
            : new List<Control>
            {
                SheetGroupTitle(L("Dieses Kapitel")), TileGroup(chapter.Select(Tile).Append(keep)),
                SheetGroupTitle(L("Ansicht")), TileGroup(view.Select(Tile).Append(size)),
                SheetGroupTitle(L("Markieren") + " · " + L("Anhören")), TileGroup(mark.Select(Tile).Append(keyWords)),
            };
        // the device sync, when it is set up: at hand instead of deep in the settings
        if (_syncCfg.Key is not null)
            parts.InsertRange(0, [ListGroup([GroupRow(L("Jetzt synchronisieren"), Geo("M21 12a9 9 0 0 1-15.5 6.2 M3 12a9 9 0 0 1 15.5-6.2 M18 2v4h-4 M6 22v-4h4"), Color.Parse("#4FA6E8"), () => { ShowSheet(null); _ = SyncNowAsync(); }, chevron: false)])]);
        PaintInOrder(parts);
        ShowSheet(L("Werkzeuge"), [.. parts]);
    }

    /// <summary>The areas of the program and what the top bar of the desktop holds.</summary>
    void ShowMoreSheet()
    {
        var rail = Rail.Children.OfType<Button>()
            .Where(b => b.IsVisible && (b.Tag is NavGroup g ? g.Name != K("Suchen") && g.Name != K("Notizen") : b.Tag is "adv"))
            .ToList();
        // the help goes down to "Fehler melden" (a row of its own there; the areas then fill their grid evenly)
        var helpArea = rail.FirstOrDefault(b => b.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == RailName(K("Hilfe"))));
        if (helpArea is not null) rail.Remove(helpArea);
        var areas = rail.Select((b, i) =>
        {
            var icon = b.GetLogicalDescendants().OfType<Icon>().FirstOrDefault()?.Data;
            var label = b.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? "";
            return (Control)GroupTile(label, icon, Hue(i, rail.Count), () => { ShowSheet(null); Dispatcher.UIThread.Post(() => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), DispatcherPriority.Background); });
        }).ToList();

        bool Shown(Control c) => c.IsVisible || _topHidden.Any(h => h.Item == c);
        var rows = new List<Control>();
        rows.Add(GroupRow(L("Gehe zu und Befehle"), Geo(IcoCommand), Color.Parse("#E7A84E"), () => { ShowSheet(null); Dispatcher.UIThread.Post(OpenPalette, DispatcherPriority.Background); }));
        if (Shown(HomeBtn)) rows.Add(GroupRow(L("Startseite"), IconOf(HomeBtn), Color.Parse("#E7A84E"), PressLater(HomeBtn)));
        if (Shown(LangBtn))
            rows.Add(GroupRow(L("Sprache"), Geo("M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20z M2 12h20 M12 2a15 15 0 0 1 0 20 M12 2a15 15 0 0 0 0 20"), Color.Parse("#4FA6E8"), PressLater(LangBtn),
                LanguageBox.SelectedItem is string lang ? LangLabel(lang) : null));
        if (Shown(VaultTopBtn)) rows.Add(GroupRow(L("Vault"), IconOf(VaultTopBtn), Color.Parse("#C26ED1"), PressLater(VaultTopBtn), VaultTopText.Text));
        if (Shown(MarksTopBtn)) rows.Add(GroupRow(L("Markierungen aller Vaults"), IconOf(MarksTopBtn), Color.Parse("#E4687E"), PressLater(MarksTopBtn), toggle: MarksTopBtn.IsChecked == true));
        if (Shown(ThemeBtn))
            rows.Add(GroupRow(L("Design"), IconOf(ThemeBtn), Color.Parse("#7A86EE"), () => PressButton(ThemeBtn) /* stays open: the next press shows the next one */,
                ThemeBox.SelectedIndex switch { 1 => L("Hell"), 2 => L("Dunkel"), _ => L("System") }, chevron: false));
        if (Shown(TodoTopBtn)) rows.Add(GroupRow(L("Meine To-dos"), IconOf(TodoTopBtn), Color.Parse("#66C47A"), PressLater(TodoTopBtn)));
        // simple mode on or off, right here (the sheet is built anew to show what changed)
        rows.Add(GroupRow(L("Einfach-Modus"), Geo("M4 21v-7 M4 10V3 M12 21v-9 M12 8V3 M20 21v-5 M20 12V3 M1 14h6 M9 8h6 M17 16h6"), Color.Parse("#3CBFB4"),
            () => { SetEasyMode(!Easy); Dispatcher.UIThread.Post(ShowMoreSheet, DispatcherPriority.Background); }, toggle: Easy));
        var help = new List<Control>();
        if (helpArea is not null)
            help.Add(GroupRow(SpillLabel(helpArea), helpArea.GetLogicalDescendants().OfType<Icon>().FirstOrDefault()?.Data, Color.Parse("#3CBFB4"),
                () => { ShowSheet(null); Dispatcher.UIThread.Post(() => helpArea.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), DispatcherPriority.Background); }));
        if (Shown(FeedbackTopBtn)) help.Add(GroupRow(L("Fehler melden"), IconOf(FeedbackTopBtn), Color.Parse("#EC9A4E"), PressLater(FeedbackTopBtn)));
        // always there, also before anything was sent (the page then says so), so it can be found
        help.Add(GroupRow(L("Mein Feedback"), Geo("M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z"), Color.Parse("#7048E8"),
            () => { ShowSheet(null); Dispatcher.UIThread.Post(() => OpenMyFeedback(), DispatcherPriority.Background); },
            FeedbackBook.UnreadCount is var unread and > 0 ? L("{0} neu", unread) : null));
        help.Add(GroupRow(L("Nach Updates suchen"), Geo("M21 12a9 9 0 1 1-3-6.7 M21 4v5h-5"), Color.Parse("#4FA6E8"), PressLater(VersionChip), VersionChipText.Text));

        var status = new TextBlock
        {
            Text = string.Join("  ·  ", new[] { StatusText.Text, PrepChip.IsVisible ? PrepChipText.Text : null, UpdateChipText.Text }.Where(s => !string.IsNullOrWhiteSpace(s))),
            Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 10, 14, 0),
        };
        var parts = new List<Control> { SheetGroupTitle(L("Bereiche")), TileGroup(areas), SheetGroupTitle(L("Programm")), ListGroup(rows), new Border { Height = 18 }, ListGroup(help) };
        if (!string.IsNullOrWhiteSpace(status.Text)) parts.Add(status);
        PaintInOrder(parts);
        ShowSheet(L("Mehr"), [.. parts]);
        // the theme row tells what it switched to
        if (Shown(ThemeBtn)) ThemeRowLive();
    }

    /// <summary>After a press on the theme row the sheet shows the new value (the sheet stays open while one goes through the three).</summary>
    void ThemeRowLive()
    {
        void Refresh(object? s, SelectionChangedEventArgs e)
        {
            if (_sheetLayer is not { IsVisible: true } || _sheetTitle?.Text != L("Mehr")) { ThemeBox.SelectionChanged -= Refresh; return; }
            ThemeBox.SelectionChanged -= Refresh;
            Dispatcher.UIThread.Post(() =>
            {
                var offset = (_sheetBody?.Parent as ScrollViewer)?.Offset;
                ShowMoreSheet();
                if (offset is { } o && _sheetBody?.Parent is ScrollViewer sv) sv.Offset = o;
            }, DispatcherPriority.Background);
        }
        ThemeBox.SelectionChanged += Refresh;
    }
}
