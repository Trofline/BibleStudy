using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using BibleStudy.Core.Materials;

namespace BibleStudy.App;

/// <summary>
/// The tables of a file in the materials. Every row is a control of its own (search, marks and notes work by rows), and all rows of a table
/// have the same columns: as wide to each other as in the file, but never narrower than their longest word. A table that then does not fit
/// (a phone, the split view) moves sideways.
/// </summary>
public partial class MainWindow
{
    const double CellPad = 11;
    readonly Dictionary<TableShape, double[]> _matColumns = [];

    /// <summary>The least width of every column of a table.</summary>
    double[] ColumnNeeds(TableShape shape, IEnumerable<Block> blocks)
    {
        if (_matColumns.TryGetValue(shape, out var known)) return known;
        const double letter = 8.6;   // of the 15 px text, bold included
        var needs = Enumerable.Repeat(CellPad * 2 + 22, shape.Widths.Count).ToArray();
        foreach (var row in blocks.Where(b => ReferenceEquals(b.Row?.Shape, shape)))
            foreach (var c in row.Row!.Cells.Where(c => c.Across == 1 && c.Column < needs.Length))
            {
                var text = row.Text.Substring(c.Start, c.Length);
                var word = text.Split([' ', '\n', '-', '–', '/', '\u00A0']).Max(w => w.Length) * letter;
                var line = text.Split('\n').Max(l => l.Length) * letter;
                needs[c.Column] = Math.Max(needs[c.Column], Math.Min(260, Math.Max(word, Math.Min(line, 120)) + CellPad * 2));
            }
        return _matColumns[shape] = needs;
    }

    /// <summary>The frame of a table (or of its part on one page); its rows go into <paramref name="rows"/>.</summary>
    Control MaterialTableFrame(TableShape shape, IReadOnlyList<Block> blocks, out StackPanel rows)
    {
        var needs = ColumnNeeds(shape, blocks);
        var frame = new Border
        {
            Child = rows = new StackPanel(), BorderBrush = Res("BsBorder"), BorderThickness = new(1), CornerRadius = new(8), ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Left, Width = needs.Sum() + 2,
        };
        var scroll = new ScrollViewer { Content = frame, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new(0, 6) };
        // all rows need the same width, or their columns would not stand below each other
        scroll.SizeChanged += (_, e) => frame.Width = Math.Max(needs.Sum() + 2, e.NewSize.Width);
        return scroll;
    }

    /// <summary>A row of a table: each cell is text with links, marks and the right-click menu, as any paragraph.</summary>
    Control MaterialTableRow(Block b, TableRowInfo row, string path, int textNo, bool first)
    {
        var needs = ColumnNeeds(row.Shape, [b]);
        var all = row.Shape.Widths.Sum();
        var grid = new Grid();
        for (var i = 0; i < needs.Length; i++) grid.ColumnDefinitions.Add(new ColumnDefinition(row.Shape.Widths[i] / all, GridUnitType.Star) { MinWidth = needs[i] });
        if (row.Header) grid.Background = new SolidColorBrush(Colors.Gray, 0.14);
        foreach (var c in row.Cells)
        {
            var column = Math.Min(c.Column, needs.Length - 1);
            var box = new Border { Padding = new(CellPad, 7), BorderBrush = Res("BsBorder"), BorderThickness = new(column == 0 ? 0 : 1, first || c.Continued ? 0 : 1, 0, 0) };
            if (c.Length > 0)
            {
                var tb = new SelectableTextBlock
                {
                    TextWrapping = TextWrapping.Wrap, FontSize = 15, LineHeight = 22, Tag = c.Start,
                    TextAlignment = c.Align switch { CellAlign.Center => TextAlignment.Center, CellAlign.Right => TextAlignment.Right, _ => TextAlignment.Left },
                };
                var spans = MaterialTables.CellSpans(b, c);
                FillMaterialText(tb, b with { Spans = row.Header ? spans.Select(s => s with { Bold = true }).ToList() : spans }, textNo, path, c.Start);
                box.Child = tb;
            }
            Grid.SetColumn(box, column); Grid.SetColumnSpan(box, Math.Clamp(c.Across, 1, needs.Length - column));
            grid.Children.Add(box);
        }
        return WithMaterialNotes(grid, textNo);
    }

    /// <summary>The text control in which a place of a block stands, and where its text begins in that of the block (a row of a table has one control for each cell).</summary>
    static (SelectableTextBlock? Text, int From) MaterialTextAt(Control c, int start)
    {
        var cells = c.GetLogicalDescendants().OfType<SelectableTextBlock>().Where(t => t.Tag is int).ToList();
        if (cells.Count == 0) return (TextOf(c), 0);
        var cell = cells.LastOrDefault(t => (int)t.Tag! <= start) ?? cells[0];
        return (cell, (int)cell.Tag!);
    }

    /// <summary>Copies the table a row belongs to as Markdown: pasted into a document of the program it is a table there.</summary>
    async Task CopyMaterialTableAsync(TableShape shape, string path)
    {
        if (!_matCache.TryGetValue(path, out var c) || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(MaterialTables.ToMarkdown(c.Doc.Blocks.Where(b => ReferenceEquals(b.Row?.Shape, shape)).ToList()));
        StatusText.Text = L("Tabelle kopiert. In ein Dokument eingefügt, ist sie dort wieder eine Tabelle.");
    }
}
