using System.Text;
using System.Text.RegularExpressions;

namespace BibleStudy.Core.Materials;

public enum CellAlign { Left, Center, Right }

/// <summary>What the rows of one table share: how wide its columns are to each other. Rows with the same shape (the same object) are one table.</summary>
public sealed class TableShape(IReadOnlyList<double> widths)
{
    public IReadOnlyList<double> Widths { get; } = widths;
}

/// <param name="Start">Where the words of the cell begin in the text of the row (marks and search hits count from the start of the row).</param>
/// <param name="Across">How many columns the cell goes over.</param>
/// <param name="Continued">The cell belongs to the one above it (cells joined downwards); it has no words of its own.</param>
public sealed record TableCell(int Start, int Length, int Column, int Across = 1, bool Continued = false, CellAlign Align = CellAlign.Left);

/// <summary>The place of a row in its table. The text of the row's block is that of all its cells, with <see cref="MaterialTables.Between"/> between them.</summary>
public sealed record TableRowInfo(TableShape Shape, IReadOnlyList<TableCell> Cells, bool Header);

/// <summary>A cell as a reader of a file format found it.</summary>
sealed record RawCell(IReadOnlyList<Span> Spans, int Across = 1, bool Continued = false, CellAlign Align = CellAlign.Left)
{
    public bool Empty => Spans.All(s => string.IsNullOrWhiteSpace(s.Text));
}

/// <summary>The tables of the materials: each row is a block of its own (so marks, search and page numbers count on), which knows its cells.</summary>
public static class MaterialTables
{
    public const string Between = "  │  ";

    /// <summary>One block for a row; <paramref name="before"/> are the columns left empty before its first cell.</summary>
    internal static Block Row(TableShape shape, IReadOnlyList<RawCell> cells, bool header, int before = 0, IReadOnlyList<string>? anchors = null)
    {
        var spans = new List<Span>();
        var placed = new List<TableCell>();
        var at = 0; var column = before;
        foreach (var c in cells)
        {
            if (placed.Count > 0) { spans.Add(new Span(Between)); at += Between.Length; }
            var length = c.Spans.Sum(s => s.Text.Length);
            placed.Add(new TableCell(at, length, column, c.Across, c.Continued, c.Align));
            spans.AddRange(c.Spans);
            at += length; column += c.Across;
        }
        return new Block(BlockKind.TableRow, spans, Anchors: anchors is { Count: > 0 } ? anchors : null, Row: new TableRowInfo(shape, placed, header));
    }

    /// <summary>The shape for rows of so many columns; widths that the file does not name are as wide as the others on average.</summary>
    internal static TableShape Shape(int columns, IReadOnlyList<double>? widths = null)
    {
        var known = (widths ?? []).Where(w => w > 0).ToList();
        var usual = known.Count > 0 ? known.Average() : 1;
        return new TableShape(Enumerable.Range(0, Math.Max(1, columns)).Select(i => widths is not null && i < widths.Count && widths[i] > 0 ? widths[i] : usual).ToList());
    }

    /// <summary>The spans of a row that make up one cell.</summary>
    public static List<Span> CellSpans(Block row, TableCell cell)
    {
        var list = new List<Span>();
        var at = 0;
        foreach (var s in row.Spans)
        {
            var from = Math.Max(at, cell.Start); var to = Math.Min(at + s.Text.Length, cell.Start + cell.Length);
            if (to > from) list.Add(s with { Text = s.Text[(from - at)..(to - at)] });
            at += s.Text.Length;
        }
        return list;
    }

    /// <summary>A table in Markdown, as the documents of the program write it (its first row is the heading there, a cell is one line).</summary>
    public static string ToMarkdown(IReadOnlyList<Block> rows)
    {
        var infos = rows.Where(r => r.Row is not null).ToList();
        if (infos.Count == 0) return "";
        var columns = infos[0].Row!.Shape.Widths.Count;
        var sb = new StringBuilder();
        for (var i = 0; i < infos.Count; i++)
        {
            var cells = Enumerable.Repeat(" ", columns).ToArray();
            foreach (var c in infos[i].Row!.Cells)
                if (c.Column < columns) cells[c.Column] = CellMarkdown(CellSpans(infos[i], c), plain: i == 0);
            sb.Append("| ").Append(string.Join(" | ", cells)).Append(" |\n");
            if (i > 0) continue;
            var align = new CellAlign[columns];
            foreach (var c in infos[0].Row!.Cells) if (c.Column < columns) align[c.Column] = c.Align;
            sb.Append('|').Append(string.Concat(align.Select(a => a switch { CellAlign.Center => " :---: |", CellAlign.Right => " ---: |", _ => " --- |" }))).Append('\n');
        }
        return sb.ToString();
    }

    static string CellMarkdown(List<Span> spans, bool plain)
    {
        var sb = new StringBuilder();
        foreach (var s in spans)
        {
            var text = Regex.Replace(Regex.Replace(s.Text, @"\s+", " "), @"[\\*_|`~]", @"\$0");
            var words = text.Trim();
            var mark = plain || words.Length == 0 ? "" : (s.Bold ? "**" : "") + (s.Italic ? "*" : "");
            if (mark.Length == 0) { sb.Append(text); continue; }
            // the marks stand close to the words, spaces stay outside
            sb.Append(text[..(text.Length - text.TrimStart().Length)]).Append(mark).Append(words).Append(string.Concat(mark.Reverse())).Append(text[text.TrimEnd().Length..]);
        }
        var cell = sb.ToString().Trim();
        return cell.Length == 0 ? " " : cell;
    }
}
