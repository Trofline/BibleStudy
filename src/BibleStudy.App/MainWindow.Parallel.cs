using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Parallel columns: every column has its own color (header, tint, dot in the bar) so the translations are easy to tell apart.
/// Scrolling is either synchronous (verse by verse in one list, headers stay on top) or independent (one scroller per column).
/// </summary>
public partial class MainWindow
{
    static readonly string[] ColumnColors = ["", "#14B8A6", "#A855F7", "#F43F5E"];

    bool _independent;
    Grid? _indepGrid;
    readonly List<Dictionary<int, Border>> _colBoxes = [];
    readonly List<ScrollViewer> _colScrolls = [];
    /// <summary>Per column: the passage text when it differs from the main text (shown in the header), and whether it does.</summary>
    List<string?> _colPassage = [];
    readonly List<bool> _colForeign = [];
    bool IsForeign(int col) => col > 0 && col < _colForeign.Count && _colForeign[col];
    Border? _syncPill;
    bool _settingSyncCheck;

    Color ColumnColor(int i)
    {
        if (i >= 0 && i < _settings.ParallelColors.Count && Color.TryParse(_settings.ParallelColors[i], out var own)) return own;
        return i == 0 ? (Res("BsAccent") as ISolidColorBrush)?.Color ?? Colors.Goldenrod : Color.Parse(ColumnColors[i % ColumnColors.Length]);
    }

    static readonly string[] ColorChoices = ["#D4A017", "#14B8A6", "#A855F7", "#F43F5E", "#3B82F6", "#22C55E", "#F97316", "#EAB308", "#EC4899", "#94A3B8"];

    void SetColumnColor(int i, string? hex)
    {
        while (_settings.ParallelColors.Count <= i) _settings.ParallelColors.Add("");
        _settings.ParallelColors[i] = hex ?? "";
        if (_settings.ParallelColors.All(string.IsNullOrEmpty)) _settings.ParallelColors.Clear();
    }

    /// <summary>One row per column: round swatches, an own hex value and back to the standard color.</summary>
    void ShowColumnColors(Control anchor)
    {
        var names = new List<string>();
        if (TranslationBox.SelectedItem is TranslationInfo primary) names.Add(primary.ShortName);
        names.AddRange(_extras.Select(e => (e.Translation as TranslationInfo)?.ShortName ?? "?"));
        var fly = new Flyout();
        void Redraw()
        {
            var panel = new StackPanel { Spacing = 8, Width = 330 };
            panel.Children.Add(new TextBlock { Text = L("Farbe jeder Spalte"), FontWeight = FontWeight.SemiBold });
            for (var i = 0; i < names.Count; i++)
            {
                var col = i;
                var row = new WrapPanel();
                row.Children.Add(new TextBlock { Text = names[i], Width = 70, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(ColumnColor(i)), FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                foreach (var hex in ColorChoices)
                {
                    var chosen = ColumnColor(i) == Color.Parse(hex);
                    var sw = new Button { Width = 22, Height = 22, Margin = new(2), Padding = new(0), CornerRadius = new(11), Background = new SolidColorBrush(Color.Parse(hex)), BorderBrush = chosen ? Brushes.White : Brushes.Transparent, BorderThickness = new(2) };
                    sw.Click += async (_, _) => { SetColumnColor(col, hex); Redraw(); await ApplyColumnColorsAsync(); };
                    row.Children.Add(sw);
                }
                var entry = new TextBox { Width = 84, Height = 26, Margin = new(2, 0, 0, 0), PlaceholderText = "#RRGGBB", Text = i < _settings.ParallelColors.Count ? _settings.ParallelColors[i] : "" };
                TreeSafe.OnLeave(entry, async () =>
                {
                    var t = (entry.Text ?? "").Trim();
                    if (t.Length == 0) SetColumnColor(col, null);
                    else if (Color.TryParse(t.StartsWith('#') ? t : "#" + t, out var c)) SetColumnColor(col, $"#{c.R:X2}{c.G:X2}{c.B:X2}");   // (a color's own text can be a name: "#FF0000" came out as "Red")
                    else return;
                    await ApplyColumnColorsAsync();
                });
                row.Children.Add(entry);
                var reset = new Button { Classes = { "tool" }, Width = double.NaN, Height = 26, Padding = new(8, 0), Content = L("Standard") };
                reset.Click += async (_, _) => { SetColumnColor(col, null); Redraw(); await ApplyColumnColorsAsync(); };
                row.Children.Add(reset);
                panel.Children.Add(row);
            }
            fly.Content = panel;
        }
        Redraw();
        fly.ShowAt(anchor);
    }

    async Task ApplyColumnColorsAsync() { RecolorPills(); await RedrawChapterAsync(); }

    Border ColumnHeader(TranslationInfo t, Chapter? c, int i)
    {
        var color = ColumnColor(i);
        var name = new TextBlock { Text = t.ShortName + (i < _colPassage.Count && _colPassage[i] is { } passage ? " · " + passage : "") + (c is null ? L(" (Kapitel nicht verfügbar)") : ""), FontWeight = FontWeight.Bold, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
        var sub = new TextBlock { Text = LangLabel(t.LanguageName), FontSize = 11.5, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis };
        return new Border
        {
            Background = new SolidColorBrush(color, 0.16), BorderBrush = new SolidColorBrush(color), BorderThickness = new(0, 0, 0, 3),
            CornerRadius = new(8, 8, 0, 0), Padding = new(10, 5), Margin = new(0, 0, 6, 0),
            Child = new StackPanel { Children = { name, sub } },
        };
    }

    /// <summary>One verse cell of a column inside the synchronous list: colored bar and light tint.</summary>
    Control ColumnCell(Control cell, int i, int count)
    {
        if (count < 2) return cell;
        var color = ColumnColor(i);
        return new Border { Child = cell, Background = new SolidColorBrush(color, 0.06), BorderBrush = new SolidColorBrush(color, 0.7), BorderThickness = new(3, 0, 0, 0), Padding = new(10, 2, 0, 2), Margin = new(0, 0, 6, 0) };
    }

    void BuildStickyHeader(List<(TranslationInfo T, Chapter? C)> cols)
    {
        ParallelHeader.ColumnDefinitions.Clear(); ParallelHeader.Children.Clear();
        for (var i = 0; i < cols.Count; i++)
        {
            ParallelHeader.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            var h = ColumnHeader(cols[i].T, cols[i].C, i);
            Grid.SetColumn(h, i);
            ParallelHeader.Children.Add(h);
        }
        ParallelHeader.IsVisible = true;
    }

    /// <summary>How far a verse reaches into the left margin on a phone, to be taken by its number (device-independent pixels).</summary>
    const double VerseGrip = 10;

    Border MakeVerseBox(Control content, int n, bool foreign = false, int col = 0)
    {
        // the whole verse can be clicked and touched, also between its lines (text alone only counts where its letters are; a finger often lands between them)
        if (content is Panel inner && inner.Background is null) inner.Background = Brushes.Transparent;
        var box = new Border { Child = content, Padding = new(10, 3), CornerRadius = new(8), BorderThickness = new(3, 0, 0, 0), BorderBrush = Brushes.Transparent, Classes = { "verse" } };
        // On a phone the verse number is small for a finger. The verse reaches further to the left, into the margin of the page, and that strip
        // counts as the number (see OnVersePressed and TryStartVerseDrag): the text stays where it is and no word gets covered.
        if (_phone && _singleColumn && !foreign) { box.Margin = new(-VerseGrip, 0, 0, 0); box.Padding = new(10 + VerseGrip, 3, 10, 3); }
        box.AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs e) => OnVersePressed(n, e, foreign), RoutingStrategies.Tunnel, handledEventsToo: true);
        if (!foreign) box.AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs e) => StartLongPress(n, box, e), RoutingStrategies.Tunnel, handledEventsToo: true);
        else
        {
            box.AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs e) => OnForeignVersePressed(col, n, box, e), RoutingStrategies.Tunnel, handledEventsToo: true);   // a column with a passage of its own: chosen, marked and read on its own
            box.AddHandler(PointerReleasedEvent, (object? _, PointerReleasedEventArgs e) => OnForeignVerseReleased(col, n, box, e), RoutingStrategies.Bubble, handledEventsToo: true);   // words selected there: the colors, as in the main text
        }
        return box;
    }

    /// <summary>Each column in its own scroller, verses of the same number are not forced onto one line.</summary>
    void BuildIndependent(List<(TranslationInfo T, Chapter? C)> cols, int size, HashSet<int> noted, List<Dictionary<int, (string Letter, string Text)>?> notes, TranslationInfo primary)
    {
        var grid = new Grid { Margin = new(8, 4, 8, 0) };
        for (var i = 0; i < cols.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            var panel = new StackPanel { Spacing = 2, Margin = new(4, 6, 8, 60) };
            var boxes = i == 0 ? _verseBoxes : new Dictionary<int, Border>();
            if (i > 0) _colBoxes.Add(boxes);
            var color = ColumnColor(i);
            var foreign = i > 0 && i < _colPassage.Count && _colPassage[i] is not null;   // another book or chapter than the main text: chosen, marked and read on its own (MainWindow.ForeignColumn)
            _colForeign.Add(foreign); _colData.Add(cols[i]);
            foreach (var v in cols[i].C?.Verses ?? [])
            {
                var num = v.Number;
                var cell = VerseCell(v, num, cols[i].T, size, i == 0 && noted.Contains(num), notes[i], i, foreign);
                var chips = i == 0 ? XrefChips(num, primary.Id) : foreign && _colOwn[i] is { } own ? ForeignPathChips(own.Book, own.Chapter, num, cols[i].C?.Verses.Select(x => x.Number).DefaultIfEmpty(int.MaxValue).Max() ?? int.MaxValue) : null;
                var box = MakeVerseBox(chips is not null ? new StackPanel { Children = { cell, chips } } : cell, num, foreign, i);
                if (i == 0 || foreign) AddTranslationHeadings(panel, cols[i].C, num);   // the headings of the translation, as in the main text
                if (i == 0) AddHeadings(panel, num);
                boxes[num] = box; panel.Children.Add(box);
            }
            var scroll = new ScrollViewer { Content = panel };
            _colScrolls.Add(scroll);
            var tapped = i;
            scroll.AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs _) => _jumpCol = tapped, RoutingStrategies.Tunnel, handledEventsToo: true);   // a typed verse number goes to the column touched last
            _colIds.Add(cols[i].T.Id);
            var col = i;
            scroll.ScrollChanged += (_, _) => { MirrorScroll(col); if (col == 0 && PathMargin.HasContent) PathMargin.InvalidateVisual(); };   // the circles of the reading paths go with the main text
            var column = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
            var header = ColumnHeader(cols[i].T, cols[i].C, i);
            header.Margin = new(0);
            column.Children.Add(header);
            Grid.SetRow(scroll, 1); column.Children.Add(scroll);
            var frame = new Border
            {
                Child = column, Margin = new(i == 0 ? 0 : 8, 0, 0, 0), CornerRadius = new(8), ClipToBounds = true,
                Background = new SolidColorBrush(color, 0.05), BorderBrush = new SolidColorBrush(color, 0.45), BorderThickness = new(1),
            };
            Grid.SetColumn(frame, i); grid.Children.Add(frame);
        }
        _indepGrid = grid;
        ReaderPanel.Children.Add(grid);
        FitReader();
    }

    /// <summary>Under a verse of a column with a passage of its own: the reading paths that have a step there (as under the main text).</summary>
    Control? ForeignPathChips(string book, int chapter, int verse, int lastVerse)
    {
        var paths = PathChips(book, chapter, verse, null, lastVerse).ToList();
        if (paths.Count == 0) return null;
        var wrap = new WrapPanel { Margin = new(_phone ? 6 : 30, 0, 0, 6) };
        foreach (var p in paths) wrap.Children.Add(p);
        return wrap;
    }

    // ---- selective sync: columns on their own, but the chosen ones follow each other verse by verse -------------------------

    readonly List<string> _colIds = [];
    readonly Dictionary<int, double> _mirrorExpect = [];

    Dictionary<int, Border> BoxesOf(int col) => col == 0 ? _verseBoxes : col - 1 < _colBoxes.Count ? _colBoxes[col - 1] : [];

    void MirrorScroll(int src)
    {
        if (!_independent || src >= _colIds.Count || IsForeign(src) || !_settings.ParallelSyncIds.Contains(_colIds[src])) return;
        var scroll = _colScrolls[src];
        if (_mirrorExpect.TryGetValue(src, out var expected) && Math.Abs(scroll.Offset.Y - expected) < 2) { _mirrorExpect.Remove(src); return; }
        if (scroll.Content is not Control content) return;
        // the verse at the top of this column and how far into it we are
        int? verse = null; double top = 0;
        foreach (var (n, box) in BoxesOf(src).OrderBy(b => b.Key))
            if (box.TranslatePoint(new Point(0, 0), content) is { } p && p.Y + box.Bounds.Height > scroll.Offset.Y + 2) { verse = n; top = p.Y; break; }
        if (verse is not int v) return;
        var delta = scroll.Offset.Y - top;
        for (var j = 0; j < _colScrolls.Count; j++)
        {
            if (j == src || IsForeign(j) || !_settings.ParallelSyncIds.Contains(_colIds[j]) || _colScrolls[j].Content is not Control other) continue;
            var boxes = BoxesOf(j);
            var target = boxes.Where(b => b.Key >= v).OrderBy(b => b.Key).Select(b => b.Value).FirstOrDefault();
            if (target?.TranslatePoint(new Point(0, 0), other) is not { } q) continue;
            var y = Math.Max(0, q.Y + delta);
            if (Math.Abs(_colScrolls[j].Offset.Y - y) < 2) continue;
            _mirrorExpect[j] = y;
            _colScrolls[j].Offset = new Vector(0, y);
        }
    }

    /// <summary>The bar above the text: sync switch (all columns together), a choice of which columns scroll together, one colored dot per column.</summary>
    void EnsureSyncPill()
    {
        if (_syncPill is not null) return;
        var check = new CheckBox { Content = L("Synchron scrollen"), IsChecked = _settings.ParallelSync, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(check, L("An: alle Spalten laufen Vers für Vers nebeneinander und scrollen gemeinsam. Aus: jede Spalte scrollt für sich."));
        check.IsCheckedChanged += async (_, _) =>
        {
            if (_settingSyncCheck) return;
            _settings.ParallelSync = check.IsChecked == true;
            if (_settings.ParallelSync) _settings.ParallelSyncIds.Clear();
            SaveSettings();   // (it was forgotten at the next start)
            await RedrawChapterAsync();
        };
        var diff = new CheckBox { Content = L("Unterschiede"), IsChecked = _settings.ShowDifferences, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(diff, L("Wörter, die sich von der Nachbarspalte unterscheiden, werden getönt (nur bei Übersetzungen derselben Sprache)."));
        diff.IsCheckedChanged += async (_, _) => { _settings.ShowDifferences = diff.IsChecked == true; await RedrawChapterAsync(); };
        var pick = new Button { Classes = { "tool" }, Width = 28, Height = 28, Content = new Icon { Data = Geometry.Parse("M4 6h16 M7 12h10 M10 18h4"), IconSize = 14 }, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(pick, L("Auswählen, welche Spalten zusammen scrollen"));
        pick.Click += (_, _) => ShowSyncChoice(pick, check);
        var colors = new Button { Classes = { "tool" }, Width = 28, Height = 28, Content = new Icon { Data = Geometry.Parse("M12 3a9 9 0 1 0 0 18c1.1 0 2-.9 2-2 0-.5-.2-1-.5-1.3-.3-.3-.5-.8-.5-1.3 0-1.1.9-2 2-2h2.3a3.7 3.7 0 0 0 3.7-3.7C21 6.8 17 3 12 3z"), IconSize = 14 }, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(colors, L("Farben der Spalten ändern"));
        colors.Click += (_, _) => ShowColumnColors(colors);
        _syncPill = new Border { Classes = { "pill" }, Margin = PillMargin, Padding = new(12, 0, 4, 0), Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { check, diff, pick, colors } } };
    }

    void ShowSyncChoice(Control anchor, CheckBox all)
    {
        var cols = new List<TranslationInfo>();
        if (TranslationBox.SelectedItem is TranslationInfo primary) cols.Add(primary);
        cols.AddRange(_extras.Select(e => e.Translation).OfType<TranslationInfo>());
        var chosen = _settings.ParallelSync ? cols.Select(c => c.Id).ToHashSet() : _settings.ParallelSyncIds.ToHashSet();
        var panel = new StackPanel { Spacing = 4, Width = 260 };
        panel.Children.Add(new TextBlock { Text = L("Diese Spalten scrollen zusammen, die anderen für sich:"), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
        for (var i = 0; i < cols.Count; i++)
        {
            var id = cols[i].Id;
            var box = new CheckBox { Content = cols[i].ShortName, IsChecked = chosen.Contains(id), Foreground = new SolidColorBrush(ColumnColor(i)) };
            box.IsCheckedChanged += (_, _) => { if (box.IsChecked == true) chosen.Add(id); else chosen.Remove(id); };
            panel.Children.Add(box);
        }
        var apply = new Button { Content = L("Übernehmen"), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 6, 0, 0) };
        var fly = new Flyout { Content = panel };
        apply.Click += async (_, _) =>
        {
            fly.Hide();
            var allOn = chosen.Count == cols.Count;
            _settings.ParallelSync = allOn;
            _settings.ParallelSyncIds = allOn ? [] : chosen.Where(c => cols.Any(x => x.Id == c)).ToList();
            _settingSyncCheck = true;   // the switch only shows the new state; drawing happens once, below
            all.IsChecked = allOn;
            _settingSyncCheck = false;
            SaveSettings();
            await RedrawChapterAsync();
        };
        panel.Children.Add(apply);
        fly.ShowAt(anchor);
    }

    // ---- a column with a passage of its own ----------------------------------------------------------------------------

    void UpdatePassageButton(ExtraColumn col) =>
        col.PassageBtn.Content = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, Text = col.Own is { } o ? $"{BookName(o.Book)} {o.Chapter}" : L("Wie links"), FontWeight = col.Own is null ? FontWeight.Normal : FontWeight.SemiBold, Opacity = col.Own is null ? 0.7 : 1 };

    /// <summary>Book, then chapter, for one column; the main text keeps its place.</summary>
    void ChooseColumnPassage(ExtraColumn col)
    {
        async Task Apply((string Book, int Chapter)? own) { col.Own = own; UpdatePassageButton(col); await RedrawChapterAsync(); }
        ShowBookPicker(col.PassageBtn, col.Own?.Book ?? (BookBox.SelectedItem as BookInfo)?.Id, book =>
        {
            if (book.NumberOfChapters > 1) ShowChapterPicker(col.PassageBtn, book, col.Own is { } o && o.Book == book.Id ? o.Chapter : 1, c => _ = Apply((book.Id, c)));
            else _ = Apply((book.Id, 1));
        }, (L("Wie die Hauptspalte (folgt dem Text links)"), () => _ = Apply(null)));
    }

    List<(TranslationInfo T, Chapter? C)> _diffCols = [];

    /// <summary>
    /// The words of this cell that differ from the neighbouring column (the main text is compared with the first extra column, an extra column with the main text),
    /// when the switch is on and both are in one language: between two languages every word would differ.
    /// </summary>
    List<(int Start, int End)> DifferingRanges(CellData d, string rawText)
    {
        if (!_settings.ShowDifferences || d.Foreign || _diffCols.Count < 2 || d.Col >= _diffCols.Count) return [];
        var other = d.Col == 0 ? 1 : 0;
        if (IsForeign(other) || _diffCols[other].T.LanguageName != d.T.LanguageName || _diffCols[other].C?.Verses.FirstOrDefault(v => v.Number == d.Number) is not { } verse) return [];
        return WordDiff.Differing(MarkLogic.RawText(verse.Segments), rawText);
    }

    /// <summary>The tint of a differing word: warm, mixed with the page colour once (see HighlightBrush), clear against the text but not a mark colour.</summary>
    IBrush DifferenceBrush() => HighlightBrush("#E0A526", false);

    /// <summary>Space around the pills of the bar of extra columns: on a phone every pixel of height is taken from the reading.</summary>
    static Thickness PillMargin => AppPlatform.IsMobile ? new(8, 3, 0, 3) : new(16, 8, 0, 8);

    /// <summary>
    /// The controls of one extra column. On a computer: in a row, remove at the end. On a phone the row would be wider than the screen (the x ran off it):
    /// remove sits right behind the colour dot, the controls wrap into a second line when they must, and the move arrows (the column is moved by dragging its
    /// dot) are left out.
    /// </summary>
    static Panel ColumnPillContent(Border dot, Button moveLeft, Button moveRight, ComboBox lang, ComboBox trans, Button passage, Button remove)
    {
        if (!AppPlatform.IsMobile) return new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { dot, moveLeft, moveRight, lang, trans, passage, remove } };
        lang.Width = 104; trans.Width = 150; passage.MaxWidth = 110;
        remove.Margin = new(0, 0, 4, 0);
        return new WrapPanel { Children = { dot, remove, lang, trans, passage } };
    }

    void RecolorPills()
    {
        for (var i = 0; i < _extras.Count; i++)
            if (_extras[i].Root is Border { Child: Panel { Children: [Border dot, ..] } })
                dot.Background = new SolidColorBrush(ColumnColor(i + 1));
    }
}
