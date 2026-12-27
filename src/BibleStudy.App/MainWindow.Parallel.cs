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
/// Parallel translations on the page. Everything that belongs to a column stands in its head above the text (MainWindow.ParallelHeader.cs).
/// The text is laid out in one of three ways: level (verse by verse in one list, the same verse at the same height), below each other (verse by
/// verse too, for a narrow window and the phone) or independent (one scroller per column, for a passage of its own). A column is known by its
/// color: the line under its head and its verse numbers; the text itself lies on the plain page.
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

    /// <summary>The translations stand below each other instead of side by side.</summary>
    bool _stacked;
    /// <summary>One text over the whole width: a single translation, or several below each other.</summary>
    bool OnePane => _singleColumn || _stacked && !_independent;
    (bool Stacked, int Size) _parallelFit;
    bool _parallelFitQueued;

    /// <summary>
    /// How this many columns fit into the reader: side by side as long as a line holds a few words, else below each other; a little smaller
    /// when the columns are narrow.
    /// </summary>
    (bool Stacked, int Size) ParallelFit(int count)
    {
        if (count < 2) return (false, _fontSize);
        var width = ReaderScroll.Bounds.Width;
        if (width <= 0) return (_settings.ParallelStacked, _fontSize);   // not laid out yet: looked at again then
        var each = (width - 56) / count;
        if (_settings.ParallelStacked || each < MinColumn) return (true, _fontSize);
        return (false, Math.Max(Math.Min(_fontSize, 13), each < MinColumn * 1.25 ? _fontSize - 3 : each < MinColumn * 1.6 ? _fontSize - 1 : _fontSize));
    }

    double MinColumn => Math.Max(200, _fontSize * 11);

    /// <summary>After the window, a panel or the split view changed the width: drawn anew only when the columns fit differently now. The verse at the top stays.</summary>
    async void QueueParallelFit()
    {
        if (_parallelFitQueued || _singleColumn || ParallelFit(_colCount) == _parallelFit) return;
        _parallelFitQueued = true;
        await Task.Delay(160);   // a window that is being dragged wider is not drawn anew for every step
        _parallelFitQueued = false;
        if (_singleColumn || ParallelFit(_colCount) == _parallelFit) return;
        var top = _independent || ReaderScroll.Offset.Y < 1 ? null : FirstVisibleVerse();
        await RedrawChapterAsync();
        if (top is int v) ScrollToVerse(v);
    }

    /// <summary>The color of a column as a letter color: darker on the light page, where the colors of the columns are too pale to read.</summary>
    Color ColumnInk(int i)
    {
        var c = ColumnColor(i);
        if (ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark) return c;
        return Color.FromRgb((byte)(c.R * 0.62), (byte)(c.G * 0.62), (byte)(c.B * 0.62));
    }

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
                    if (t.Length == 0) { if (col >= _settings.ParallelColors.Count || _settings.ParallelColors[col] == "") return; SetColumnColor(col, null); }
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

    Task ApplyColumnColorsAsync() => RedrawChapterAsync();

    /// <summary>The line between two columns, with the text to the right of it.</summary>
    Border Divided(Control child, int i, double air)
    {
        var b = new Border { Child = child, Padding = new(i == 0 ? 0 : 14, air, 0, air), BorderThickness = new(i == 0 ? 0 : 1, 0, 0, 0) };
        b.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        return b;
    }

    /// <summary>One verse of a column, level with the same verse of the others.</summary>
    Border ColumnCell(Control cell, int i) => Divided(cell, i, 5);

    /// <summary>One verse of a translation that stands below the others: its name above it, its color at the side.</summary>
    Border StackedCell(Control cell, TranslationInfo t, int i) => new()
    {
        Child = new StackPanel { Children = { new TextBlock { Text = t.ShortName, FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(ColumnInk(i)), TextTrimming = TextTrimming.CharacterEllipsis }, cell } },
        BorderBrush = new SolidColorBrush(ColumnColor(i)), BorderThickness = new(2, 0, 0, 0), Padding = new(10, 0, 0, 0), 
    };

    /// <summary>The headings of every translation above its own verse, all in one row: what follows stays level.</summary>
    void AddColumnHeadings(List<(TranslationInfo T, Chapter? C)> cols, int verse)
    {
        var row = NewRow(cols.Count);
        row.Margin = new(13, 0, 10, 0);   // as the verses stand in their boxes
        var any = false;
        for (var i = 0; i < cols.Count; i++)
        {
            var stack = new StackPanel { Margin = new(-10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom };
            AddTranslationHeadings(stack, cols[i].C, verse);
            any |= stack.Children.Count > 0;
            AddCell(row, i, Divided(stack, i, 0));
        }
        if (any) ReaderPanel.Children.Add(row);
    }

    /// <summary>How far a verse reaches into the left margin on a phone, to be taken by its number (device-independent pixels).</summary>
    const double VerseGrip = 10;

    Border MakeVerseBox(Control content, int n, bool foreign = false, int col = 0)
    {
        // the whole verse can be clicked and touched, also between its lines (text alone only counts where its letters are; a finger often lands between them)
        if (content is Panel inner && inner.Background is null) inner.Background = Brushes.Transparent;
        var box = new Border { Child = content, Padding = new(10, 3), CornerRadius = new(8), BorderThickness = new(3, 0, 0, 0), BorderBrush = Brushes.Transparent, Classes = { "verse" } };
        if (!OnePane && !_independent) box.Padding = new(10, 0);   // (the line between the columns runs through: the air is inside the cells)
        // On a phone the verse number is small for a finger. The verse reaches further to the left, into the margin of the page, and that strip
        // counts as the number (see OnVersePressed and TryStartVerseDrag): the text stays where it is and no word gets covered.
        if (_phone && OnePane && !foreign) { box.Margin = new(-VerseGrip, 0, 0, 0); box.Padding = new(10 + VerseGrip, 3, 10, 3); }
        if (_stacked && !_independent) box.Padding = new(box.Padding.Left, 11, 10, 11);   // more air between the verses than between their translations
        box.AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs e) => OnVersePressed(n, e, foreign), RoutingStrategies.Tunnel, handledEventsToo: true);
        if (!foreign) box.AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs e) => StartLongPress(n, box, e), RoutingStrategies.Tunnel, handledEventsToo: true);
        else
        {
            box.AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs e) => OnForeignVersePressed(col, n, box, e), RoutingStrategies.Tunnel, handledEventsToo: true);   // a column with a passage of its own: chosen, marked and read on its own
            box.AddHandler(PointerReleasedEvent, (object? _, PointerReleasedEventArgs e) => OnForeignVerseReleased(col, n, box, e), RoutingStrategies.Bubble, handledEventsToo: true);   // words selected there: the colors, as in the main text
        }
        return box;
    }

    /// <summary>Each column in its own scroller, side by side or (narrow) one above the other.</summary>
    void BuildIndependent(List<(TranslationInfo T, Chapter? C)> cols, int size, HashSet<int> noted, List<Dictionary<int, (string Letter, string Text)>?> notes, TranslationInfo primary)
    {
        var grid = new Grid();
        for (var i = 0; i < cols.Count; i++)
        {
            if (_stacked) grid.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star)); else grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            var panel = new StackPanel { Spacing = 2, Margin = new(0, 8, 8, 60) };
            var boxes = i == 0 ? _verseBoxes : new Dictionary<int, Border>();
            if (i > 0) _colBoxes.Add(boxes);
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
            // side by side a line between them; one above the other each part begins with its name (the heads are chips above all of them then)
            var frame = new Border { Child = scroll, BorderThickness = _stacked ? new(0, i == 0 ? 0 : 1, 0, 0) : new(i == 0 ? 0 : 1, 0, 0, 0) };
            frame.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
            if (_stacked)
            {
                panel.Children.Insert(0, new TextBlock { Text = cols[i].T.ShortName + " · " + (_colPassage[i] ?? MainPassageLabel()), FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(ColumnInk(i)), Margin = new(13, 2, 0, 4) });
                Grid.SetRow(frame, i);
            }
            else Grid.SetColumn(frame, i);
            grid.Children.Add(frame);
        }
        _indepGrid = grid;
        ReaderPanel.Children.Add(grid);
        FitReader();
    }

    string MainPassageLabel() => $"{BookName(_curBook)} {_curChapter}";

    /// <summary>Columns that scroll on their own take the height that is left below what stands above them (the card of an own translation).</summary>
    void FitIndependent()
    {
        if (_indepGrid is not { } grid) return;
        var above = 0.0;
        foreach (var c in ReaderPanel.Children)
        {
            if (c == grid) break;
            c.Measure(new Size(Math.Max(200, ReaderScroll.Bounds.Width - ReaderPanel.Margin.Left - ReaderPanel.Margin.Right), double.PositiveInfinity));
            above += c.DesiredSize.Height;
        }
        grid.Height = Math.Max(160, ReaderPanel.Height - above);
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

    /// <summary>The column scrolls with the others: all that show the same passage, or only the chosen ones.</summary>
    bool ScrollsAlong(int col) => !IsForeign(col) && (_settings.ParallelSync || _settings.ParallelSyncIds.Contains(_colIds[col]));

    void MirrorScroll(int src)
    {
        if (!_independent || src >= _colIds.Count || !ScrollsAlong(src)) return;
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
            if (j == src || !ScrollsAlong(j) || _colScrolls[j].Content is not Control other) continue;
            var boxes = BoxesOf(j);
            var target = boxes.Where(b => b.Key >= v).OrderBy(b => b.Key).Select(b => b.Value).FirstOrDefault();
            if (target?.TranslatePoint(new Point(0, 0), other) is not { } q) continue;
            // (as far as that column goes: a shorter one that stopped before the wanted place counted as scrolled by hand and pulled this one back from its end)
            var y = Math.Clamp(q.Y + delta, 0, Math.Max(0, _colScrolls[j].Extent.Height - _colScrolls[j].Viewport.Height));
            if (Math.Abs(_colScrolls[j].Offset.Y - y) < 2) continue;
            _mirrorExpect[j] = y;
            _colScrolls[j].Offset = new Vector(0, y);
        }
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
}
