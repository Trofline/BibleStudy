using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// The heads of the parallel columns: one row that stays above the text. Each head stands over its own column and holds what belongs to that
/// column (choose the translation, a menu, close). What concerns all of them is behind the two buttons at the right end: one more column,
/// and how the columns are shown.
/// </summary>
public partial class MainWindow
{
    static readonly Geometry HeadPlus = Geometry.Parse("M12 5v14 M5 12h14"), HeadCross = Geometry.Parse("M18 6L6 18 M6 6l12 12"),
        HeadDots = Geometry.Parse("M4 12a1 1 0 1 0 2 0a1 1 0 1 0-2 0z M11 12a1 1 0 1 0 2 0a1 1 0 1 0-2 0z M18 12a1 1 0 1 0 2 0a1 1 0 1 0-2 0z"), HeadSliders = Geometry.Parse("M4 6h10 M18 6h2 M14 4v4 M4 12h2 M10 12h10 M6 10v4 M4 18h8 M16 18h4 M12 16v4");

    static readonly Geometry HeadGrip = Geometry.Parse(string.Concat(from x in new[] { 8, 15 } from y in new[] { 5, 12, 19 } select $"M{x - 1} {y}a1 1 0 1 0 2 0a1 1 0 1 0-2 0z "));

    readonly Grid _headCells = new();
    StackPanel? _headTools;
    Button? _headAdd, _headView;
    string _headKey = "";
    List<ExtraColumn> _headColumns = [];   // the columns the buttons in the heads act on
    int _colCount = 1;

    double HeadButton => _phone ? 40 : 30;

    Button HeadTool(Geometry icon, string tip, Action click, string? name = null)
    {
        var b = new Button { Name = name, Classes = { "tool" }, Width = HeadButton, Height = HeadButton, VerticalAlignment = VerticalAlignment.Center, Content = new Icon { Data = icon, IconSize = 16 } };
        ToolTip.SetTip(b, tip); AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Builds the heads when something about them changed; otherwise they stay, also with a menu that is open on them.</summary>
    void ShowParallelHeader(List<(TranslationInfo T, Chapter? C)> cols)
    {
        _colCount = cols.Count;
        ParallelHeader.IsVisible = cols.Count > 1;
        if (cols.Count < 2) { _headKey = ""; _headColumns = []; _headCells.Children.Clear(); return; }
        if (_headTools is null)
        {
            _headAdd = HeadTool(HeadPlus, L("Spalten öffnen und schließen"), () => ShowColumnChoice(_headAdd), "ColumnAddBtn");
            _headView = HeadTool(HeadSliders, L("Ansicht der Spalten"), ShowParallelView, "ParallelViewBtn");
            _headTools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Children = { _headAdd, _headView } };
            Grid.SetColumn(_headTools, 1);
            ParallelHeader.Children.Add(_headCells);
            ParallelHeader.Children.Add(_headTools);
        }
        var foreign = _colPassage.Any(p => p is not null);
        var key = string.Join("|", cols.Select((c, i) => $"{c.T.Id} {c.T.ShortName} {c.C is null} {_colPassage[i]} {ColumnInk(i)}")) + $"|{_stacked} {HeadsHaveCross} {CanCloseMain} {(foreign ? MainPassageLabel() : "")}";
        // (another reading tab or a saved arrangement can look the same and still be other columns: the old heads would act on columns that are gone)
        var columns = ShownExtras;
        if (key == _headKey && columns.SequenceEqual(_headColumns)) return;
        _headKey = key; _headColumns = columns;
        _headCells.Children.Clear(); _headCells.ColumnDefinitions.Clear();
        for (var i = 0; i < cols.Count; i++)
        {
            _headCells.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            var head = ColumnHead(cols[i].T, i, cols[i].C is null ? L("Kapitel nicht verfügbar") : foreign ? _colPassage[i] ?? MainPassageLabel() : LangLabel(cols[i].T.LanguageName));
            Grid.SetColumn(head, i);
            _headCells.Children.Add(head);
        }
    }

    /// <summary>The heads stand exactly over the text of their columns. The two buttons lie at the end of the last head; below each other they stand beside the heads.</summary>
    void FitParallelHeader(double paneWidth)
    {
        if (!ParallelHeader.IsVisible || _headTools is null) return;
        var m = ReaderPanel.Margin;
        var beside = Math.Max(_phone ? 10 : 16, OnePane && double.IsFinite(paneWidth) ? (ReaderScroll.Bounds.Width - paneWidth) / 2 : 0);
        ParallelHeader.Margin = _stacked ? new(beside, 6, beside, 0) : _independent ? new(m.Left, 6, m.Right, 0) : new(m.Left + 13, 6, m.Right + 10, 0);
        Grid.SetColumnSpan(_headCells, _stacked ? 1 : 2);
        var tools = HeadButton * 2;
        for (var i = 0; i < _headCells.Children.Count; i++)
        {
            var last = i == _headCells.Children.Count - 1;
            _headCells.Children[i].Margin = new(_stacked ? 0 : _independent ? (i == 0 ? 13 : 14) : i == 0 ? 0 : 15, 0, last && _stacked ? 0 : _stacked ? 6 : last ? 0 : 12, 0);
            if (_headCells.Children[i] is Border b) b.Padding = new(0, 0, last && !_stacked ? tools : 0, 0);
        }
    }

    /// <summary>Every head has its ✕, except where the heads stand close together (a narrow window, the phone): there it is in the menu and in the list.</summary>
    bool HeadsHaveCross => !_stacked || !_phone && ReaderScroll.Bounds.Width / Math.Max(1, _colCount) > 190;

    /// <summary>One head: the name (a click chooses another translation) with its language or passage below, then the menu and the cross of an added column.</summary>
    Control ColumnHead(TranslationInfo t, int i, string below)
    {
        var col = i > 0 && i <= ShownExtras.Count ? ShownExtras[i - 1] : null;
        // with a mouse a handle in the color of the column, so it is seen that the column can be taken and moved; on the phone (menu) a mere dot
        var tint = new SolidColorBrush(ColumnColor(i), 0.16);
        Control grip = _phone
            ? new Border { Width = 10, Height = 10, CornerRadius = new(5), Background = new SolidColorBrush(ColumnColor(i)), Margin = new(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }
            : new Border
            {
                Name = "ColumnGrip", Width = 24, Height = 32, CornerRadius = new(7), Background = tint, Margin = new(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.SizeAll),
                Child = new Icon { Data = HeadGrip, IconSize = 19, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, [Avalonia.Controls.Documents.TextElement.ForegroundProperty] = new SolidColorBrush(ColumnInk(i)) },
            };
        if (!_phone) ToolTip.SetTip(grip, L("Ziehen, um die Spalte zu verschieben"));
        var name = new TextBlock { Text = t.ShortName, FontWeight = FontWeight.SemiBold, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
        name.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsText"));
        var sub = new TextBlock { Text = below, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
        sub.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Children = { name, sub } };
        var chevron = new Icon { Data = Geometry.Parse("M6 9l6 6 6-6"), IconSize = 13, Opacity = 0.7, Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsVisible = !_stacked };
        var row = new Grid { ColumnDefinitions = new("Auto,*,Auto"), Children = { grip, texts, chevron } };
        Grid.SetColumn(texts, 1); Grid.SetColumn(chevron, 2);
        var choose = new Button { Name = "ColumnNameBtn", Classes = { "tool" }, Width = double.NaN, Height = 42, Padding = new(0, 0, 6, 0), HorizontalAlignment = _stacked ? HorizontalAlignment.Stretch : HorizontalAlignment.Left, HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = row };
        var tip = L("Übersetzung wechseln …") + "\n" + t.Name + (_phone ? "" : "\n" + L("Ziehen, um die Spalte zu verschieben"));
        ToolTip.SetTip(choose, tip); AutomationProperties.SetName(choose, t.ShortName + ", " + below);
        void Choose() { if (col is null) ShowTranslationPicker(choose); else if (_stacked) ShowColumnMenu(col, choose); else ChooseColumnTranslation(col, choose); }
        choose.Click += (_, _) => Choose();
        var head = new Grid { ColumnDefinitions = new("*,Auto"), Children = { choose } };
        StackPanel? actions = null;
        if (HeadsHaveCross && (col is not null || CanCloseMain))
        {
            actions = new StackPanel { Orientation = Orientation.Horizontal };
            if (col is not null && !_stacked)
            {
                Button menu = null!;
                menu = HeadTool(HeadDots, L("Mehr zu dieser Spalte"), () => ShowColumnMenu(col, menu), "ColumnMenuBtn");
                actions.Children.Add(menu);
            }
            actions.Children.Add(HeadTool(HeadCross, L("Spalte schließen"), () => { if (col is null) _ = CloseMainColumnAsync(); else RemoveColumn(col); }, "ColumnCloseBtn"));
            Grid.SetColumn(actions, 1);
            head.Children.Add(actions);
        }
        var whole = new Border { Child = head, Background = Brushes.Transparent, BorderBrush = new SolidColorBrush(ColumnColor(i)), BorderThickness = new(0, 0, 0, 2) };
        if (!_phone)
        {
            AttachColumnMove(whole, i, t.ShortName, actions);
            whole.PointerEntered += (_, _) => tint.Opacity = 0.34;
            whole.PointerExited += (_, _) => tint.Opacity = 0.16;
        }
        return whole;
    }

    /// <summary>The added columns that are drawn, in the order of the page.</summary>
    List<ExtraColumn> ShownExtras => _extras.Where(e => e.Translation is not null).ToList();

    void RemoveColumn(ExtraColumn col)
    {
        if (_extras.Remove(col)) _ = RedrawChapterAsync();
    }

    /// <summary>What can be done with one column, in one menu.</summary>
    void ShowColumnMenu(ExtraColumn col, Control anchor)
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        void Item(string text, Action click, bool enabled = true)
        {
            var item = new MenuItem { Header = text, IsEnabled = enabled };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
        }
        // (a list opened from a menu waits until the menu is closed)
        void Later(Action a) => Avalonia.Threading.Dispatcher.UIThread.Post(a, Avalonia.Threading.DispatcherPriority.Background);
        var at = _extras.IndexOf(col);
        Item(L("Übersetzung wechseln …"), () => Later(() => ChooseColumnTranslation(col, anchor)));
        Item(L("Andere Bibelstelle …"), () => Later(() => ChooseColumnPassage(col, anchor)));
        if (col.Own is not null) Item(L("Wieder wie der Haupttext"), () => { col.Own = null; _ = RedrawChapterAsync(); });
        menu.Items.Add(new Separator());
        Item(L("Spalte nach links"), () => _ = MoveColumnAsync(col, at - 1), at > 0 || col.Own is null);   // (a passage of its own cannot be the main text)
        Item(L("Spalte nach rechts"), () => _ = MoveColumnAsync(col, at + 1), at < _extras.Count - 1);
        Item(L("Farben der Spalten ändern"), () => Later(() => ShowColumnColors(_headView!)));
        menu.Items.Add(new Separator());
        Item(L("Spalte schließen"), () => RemoveColumn(col));
        menu.ShowAt(anchor);
    }

    void ChooseColumnTranslation(ExtraColumn col, Control anchor, string? language = null)
    {
        var lang = language ?? col.Translation?.LanguageName ?? LanguageBox.SelectedItem as string ?? "";
        PickTranslation(anchor, _all.Where(t => t.LanguageName == lang).OrderBy(t => t.Name).ToList(), col.Translation?.Id,
            t => { col.Translation = t; _ = RedrawChapterAsync(); },
            (lang, () => PickLanguage(anchor, lang, l => ChooseColumnTranslation(col, anchor, l))), openAll: language is not null);
    }

    /// <summary>Book, then chapter, for one column; the main text keeps its place.</summary>
    void ChooseColumnPassage(ExtraColumn col, Control anchor)
    {
        void Apply((string Book, int Chapter)? own) { col.Own = own; _ = RedrawChapterAsync(); }
        ShowBookPicker(anchor, col.Own?.Book ?? (BookBox.SelectedItem as BookInfo)?.Id, book =>
        {
            if (book.NumberOfChapters > 1) ShowChapterPicker(anchor, book, col.Own is { } o && o.Book == book.Id ? o.Chapter : 1, c => Apply((book.Id, c)));
            else Apply((book.Id, 1));
        }, (L("Wie die Hauptspalte (folgt dem Text links)"), () => Apply(null)));
    }

    // ---- how the columns are shown --------------------------------------------------------------------------------------

    /// <summary>Everything about all columns in one place: side by side or below each other, scrolling, differences, colors, saved arrangements.</summary>
    void ShowParallelView()
    {
        var fly = NewPickerFlyout(new Panel());
        fly.Placement = PlacementMode.BottomEdgeAlignedRight;
        void Fill()
        {
            var panel = new StackPanel { Spacing = 10, Width = PW(340) };
            // in a narrow window they stand below each other anyway: nothing to choose there
            if (_settings.ParallelStacked || !ParallelFit(_colCount).Stacked)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (var stacked in new[] { false, true })
                {
                    var b = new Button { Classes = { "seg" }, Content = stacked ? L("Untereinander") : L("Nebeneinander") };
                    b.Classes.Set("active", _settings.ParallelStacked == stacked);
                    b.Click += async (_, _) => { _settings.ParallelStacked = stacked; SaveSettings(); Fill(); await RedrawChapterAsync(); };
                    row.Children.Add(b);
                }
                panel.Children.Add(new Border { Classes = { "segtrack" }, HorizontalAlignment = HorizontalAlignment.Left, Child = row });
            }
            CheckBox Switch(string text, string note, bool on, Action<bool> set)
            {
                var box = new CheckBox { Classes = { "switch" }, Content = text, IsChecked = on };
                box.IsCheckedChanged += async (_, _) => { set(box.IsChecked == true); SaveSettings(); Avalonia.Threading.Dispatcher.UIThread.Post(Fill, Avalonia.Threading.DispatcherPriority.Background); await RedrawChapterAsync(); };
                panel.Children.Add(new StackPanel { Spacing = 2, Children = { box, new TextBlock { Text = note, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap } } });
                return box;
            }
            Switch(L("Synchron scrollen"), L("Gleiche Verse stehen auf gleicher Höhe. Aus: Jede Spalte scrollt für sich."), _settings.ParallelSync || SyncPicked().Count > 1,
                on => { _settings.ParallelSync = on; _settings.ParallelSyncIds = []; });
            AddSyncChoice(panel, Fill);
            Switch(L("Unterschiede"), L("Tönt Wörter, die in der Nachbarspalte anders stehen. Nur bei Übersetzungen derselben Sprache."), _settings.ShowDifferences, on => _settings.ShowDifferences = on);

            panel.Children.Add(new Separator());
            panel.Children.Add(new TextBlock { Text = L("Gespeicherte Anordnungen"), FontWeight = FontWeight.SemiBold });
            foreach (var preset in _settings.ParallelPresets.ToList())
            {
                var p = preset;
                var open = new Button { Classes = { "tool" }, Width = double.NaN, Height = _phone ? 40 : 32, Padding = new(8, 0), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Content = new TextBlock { Text = p.Name, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap } };
                open.Click += async (_, _) => { fly.Hide(); await ApplyParallelPresetAsync(p); };
                var del = HeadTool(HeadCross, L("Gespeicherte Anordnung löschen"), () => { _settings.ParallelPresets.Remove(p); SaveSettings(); StatusText.Text = L("„{0}“ gelöscht.", p.Name); Fill(); });
                var row = new Grid { ColumnDefinitions = new("*,Auto"), Children = { open, del } };
                Grid.SetColumn(del, 1);
                panel.Children.Add(row);
            }
            void Button(WrapPanel buttons, string text, Action click, bool enabled = true)
            {
                var b = new Button { Classes = { "seg" }, Content = text, Margin = new(0, 0, 6, 6), IsEnabled = enabled };
                b.Click += (_, _) => click();
                buttons.Children.Add(b);
            }
            var saving = new WrapPanel();
            Button(saving, L("Diese Spalten speichern"), () => { SaveParallelPreset(); Fill(); }, _settings.ParallelPresets.All(p => p.Name != PresetName()));
            panel.Children.Add(saving);
            panel.Children.Add(new Separator());
            var all = new WrapPanel();
            Button(all, L("Farben …"), () => { fly.Hide(); ShowColumnColors(_headView!); });
            Button(all, L("Alle Spalten schließen"), () => { fly.Hide(); _extras.Clear(); _ = RedrawChapterAsync(); });
            panel.Children.Add(all);
            fly.Content = new ScrollViewer { Content = panel, MaxHeight = Math.Max(300, Bounds.Height - 160), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        }
        Fill();
        fly.ShowAt(_headView!);
    }

    /// <summary>The columns on the page from left to right; one with a passage of its own never scrolls along.</summary>
    List<(TranslationInfo T, ExtraColumn? Col)> SyncColumns()
    {
        var list = ShownExtras.Select(e => (T: e.Translation!, Col: (ExtraColumn?)e)).ToList();
        if (TranslationBox.SelectedItem is TranslationInfo main) list.Insert(0, (main, null));
        return list;
    }

    /// <summary>The columns that are ticked to scroll together.</summary>
    List<string> SyncPicked() => [.. SyncColumns().Where(c => c.Col?.Own is null && (_settings.ParallelSync || _settings.ParallelSyncIds.Contains(c.T.Id))).Select(c => c.T.Id).Distinct()];

    /// <summary>
    /// A tick for every column, always there: which ones scroll together is seen and chosen without having to switch anything off first.
    /// All ticked is the same as the switch above being on; one tick taken away lets that column scroll on its own.
    /// </summary>
    void AddSyncChoice(StackPanel panel, Action refill)
    {
        panel.Children.Add(new TextBlock { Text = L("Mit Haken scrollt eine Spalte mit den anderen zusammen, ohne Haken für sich:"), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
        var row = new WrapPanel();
        var (columns, picked) = (SyncColumns(), SyncPicked());
        for (var i = 0; i < columns.Count; i++)
        {
            var (t, col) = columns[i];
            var box = new CheckBox { Name = "ColumnSyncBox", Tag = t.Id, Content = t.ShortName, IsChecked = col?.Own is null && picked.Contains(t.Id), Foreground = new SolidColorBrush(ColumnInk(i)), Margin = new(0, 0, 12, 0) };
            if (col?.Own is { } own) { box.IsEnabled = false; box.Content = $"{t.ShortName} · {BookName(own.Book)} {own.Chapter}"; }
            box.IsCheckedChanged += (_, _) => PickSync(t.Id, box.IsChecked == true, refill);
            row.Children.Add(box);
        }
        panel.Children.Add(row);
    }

    void PickSync(string id, bool on, Action refill)
    {
        var picked = SyncPicked();
        picked.Remove(id);
        if (on) picked.Add(id);
        var all = SyncColumns().Where(c => c.Col?.Own is null).All(c => picked.Contains(c.T.Id));
        var redraw = _settings.ParallelSync != all;
        (_settings.ParallelSync, _settings.ParallelSyncIds) = (all, all ? [] : picked);
        SaveSettings();
        Avalonia.Threading.Dispatcher.UIThread.Post(refill, Avalonia.Threading.DispatcherPriority.Background);
        if (redraw) _ = RedrawChapterAsync();
    }
}
