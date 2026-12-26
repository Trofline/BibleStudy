using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The rest of what Markdown can do, as buttons of the document bar, so nobody has to know its signs: a task list, code, a table
/// (picked by size like in a word processor, and rows and columns added later), a link to a web page and a footnote.
/// </summary>
public partial class MainWindow
{
    /// <summary>The paragraph style of a line of a task list ("- [ ] buy bread"); a ticked one ("- [x]") is the same style.</summary>
    const string TaskKind = "- [ ]";

    (int From, int To) DocSelection()
    {
        var t = DocBodyBox.Text ?? "";
        var from = Math.Clamp(Math.Min(DocBodyBox.SelectionStart, DocBodyBox.SelectionEnd), 0, t.Length);
        var to = Math.Clamp(Math.Max(DocBodyBox.SelectionStart, DocBodyBox.SelectionEnd), from, t.Length);
        return (from, to);
    }

    /// <summary>A block of its own: with an empty line before and after it, unless the text already has one there.</summary>
    void InsertBlock(int from, int to, string block, int caretInBlock, int selectLength = 0)
    {
        var t = DocBodyBox.Text ?? "";
        var before = t[..from]; var after = t[to..];
        var lead = before.Length == 0 || before.EndsWith("\n\n", StringComparison.Ordinal) ? "" : before.EndsWith('\n') ? "\n" : "\n\n";
        var tail = after.StartsWith("\n\n", StringComparison.Ordinal) ? "" : after.StartsWith('\n') ? "\n" : "\n\n";
        if (after.Length == 0) tail = "\n";
        var at = from + lead.Length + caretInBlock;
        Splice(from, to, lead + block + tail, at, at + selectLength);
    }

    /// <summary>Code inside a line; a selection over several lines becomes a code block.</summary>
    void InsertInlineCode()
    {
        var (from, to) = DocSelection();
        if ((DocBodyBox.Text ?? "")[from..to].Contains('\n')) InsertCodeBlock();
        else Wrap("`");
    }

    void InsertCodeBlock()
    {
        var (from, to) = DocSelection();
        var t = DocBodyBox.Text ?? "";
        if (to > from)
        {
            var (s, e) = LineRange(from, to);
            var inner = t[s..e];
            // the same again takes the fence away
            if (s > 0 && e < t.Length && Regex.IsMatch(t[..s], @"(^|\n)```[^\n]*\n$") && t[e..].StartsWith("\n```", StringComparison.Ordinal))
            {
                var open = t.LastIndexOf("```", s, StringComparison.Ordinal);
                var close = e + 4;
                var endLine = t.IndexOf('\n', close); if (endLine < 0) endLine = t.Length;
                Splice(open, endLine, inner, open, open + inner.Length);
                return;
            }
            InsertBlock(s, e, "```\n" + inner + "\n```", 4, inner.Length);
            return;
        }
        var (ls, le) = LineRange(from, from);
        var empty = t[ls..le].Trim().Length == 0;
        InsertBlock(empty ? ls : le, empty ? le : le, "```\n\n```", 4);
    }

    // ---- footnotes ------------------------------------------------------------------------------------------------------

    /// <summary>A small number at the caret, and its note at the end of the document, where the caret goes to write it.</summary>
    void InsertFootnote()
    {
        var (_, to) = DocSelection();
        var t = DocBodyBox.Text ?? "";
        var next = Regex.Matches(t, @"\[\^(\d+)\]").Select(m => int.TryParse(m.Groups[1].Value, out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1;
        var mark = $"[^{next}]";
        Splice(to, to, mark);
        t = DocBodyBox.Text ?? "";
        var trimmed = t.TrimEnd();
        // notes stand together at the end: right under the last note, else after an empty line
        var lastLine = trimmed[(trimmed.LastIndexOf('\n') + 1)..];
        var gap = FootnoteDef().IsMatch(lastLine) ? "\n" : "\n\n";
        var note = gap + mark + ": ";
        Splice(trimmed.Length, t.Length, note + "\n");
        var caret = trimmed.Length + note.Length;
        DocBodyBox.SelectionStart = DocBodyBox.SelectionEnd = caret; DocBodyBox.CaretIndex = caret;
        _docSel = (caret, caret);
    }

    // ---- links to web pages --------------------------------------------------------------------------------------------

    void ShowWebLinkMenu(Control anchor)
    {
        var all = DocBodyBox.Text ?? "";
        var (from, to) = DocSelection();
        // the caret stands inside a link: this changes that link
        var existing = Regex.Matches(all, @"(?<!!)\[(?<t>[^\]]+)\]\((?<u>[^)\s]+)\)").FirstOrDefault(m => from >= m.Index && to <= m.Index + m.Length);
        if (existing is not null) { from = existing.Index; to = existing.Index + existing.Length; }
        var selected = all[from..to].ReplaceLineEndings(" ").Trim();
        var text = new TextBox { Text = existing?.Groups["t"].Value ?? (selected.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? "" : selected), PlaceholderText = L("z. B. Mehr dazu") };
        var address = new TextBox { Text = existing?.Groups["u"].Value ?? (selected.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? selected : ""), PlaceholderText = "https://…" };
        var info = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        var ok = new Button { Content = existing is null ? L("Link einfügen") : L("Link ändern"), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Left };
        var content = new StackPanel
        {
            Spacing = 6, Width = 340,
            Children =
            {
                new TextBlock { Text = L("Link zu einer Internetseite"), FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = L("Angezeigter Text (leer: die Adresse)"), Classes = { "caption" } }, text,
                new TextBlock { Text = L("Adresse"), Classes = { "caption" } }, address, info, ok,
            },
        };
        var fly = new Flyout { Content = content };
        void Write()
        {
            var url = (address.Text ?? "").Trim();
            if (url.Length == 0) { info.Text = L("Bitte eine Adresse eingeben, z. B. https://example.org"); return; }
            if (!Regex.IsMatch(url, @"^[a-zA-Z][\w+.-]*:")) url = url.Contains('@') && !url.Contains('/') ? "mailto:" + url : "https://" + url;
            url = url.Replace(" ", "%20").Replace(")", "%29");
            var shown = (text.Text ?? "").ReplaceLineEndings(" ").Trim().Replace('[', '(').Replace(']', ')');   // a "]" in the words would end the link
            fly.Hide();
            if (DocReadBtn.IsChecked == true) DocReadBtn.IsChecked = false;
            DocBodyBox.Focus();
            Splice(from, to, shown.Length == 0 ? $"<{url}>" : $"[{shown}]({url})");
            Avalonia.Threading.Dispatcher.UIThread.Post(() => DocBodyBox.Focus());
        }
        ok.Click += (_, _) => Write();
        address.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Write(); } };
        text.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; address.Focus(); } };
        fly.ShowAt(anchor);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => (address.Text is { Length: > 0 } && (text.Text ?? "").Length == 0 ? text : string.IsNullOrEmpty(text.Text) ? text : address).Focus());
    }

    // ---- tables ---------------------------------------------------------------------------------------------------------

    /// <summary>The lines of the table the caret stands in (from the head to the last row), or null.</summary>
    (int First, int Last, string[] Lines)? TableAtCaret()
    {
        var t = DocBodyBox.Text ?? "";
        var lines = t.Split('\n');   // a "\r" at the end of a line stays: the places in the text are counted from these lines
        var (from, _) = DocSelection();
        var row = t[..from].Count(c => c == '\n');
        if (row >= lines.Length || !lines[row].Contains('|')) return null;
        var first = row; while (first > 0 && lines[first - 1].Contains('|') && lines[first - 1].Trim().Length > 0) first--;
        var last = row; while (last + 1 < lines.Length && lines[last + 1].Contains('|') && lines[last + 1].Trim().Length > 0) last++;
        if (last - first < 1 || !TableRule().IsMatch(lines[first + 1].Trim())) return null;
        return (first, last, lines);
    }

    /// <summary>Start of a line (by number) in the text.</summary>
    int LineStart(string[] lines, int n) { var p = 0; for (var i = 0; i < n; i++) p += lines[i].Length + 1; return p; }

    static string TableRow(IEnumerable<string> cells) => "| " + string.Join(" | ", cells.Select(c => c.Replace("|", "\\|").Length == 0 ? " " : c.Replace("|", "\\|"))) + " |";

    string NewTable(int rows, int cols)
    {
        var lines = new List<string>
        {
            TableRow(Enumerable.Range(1, cols).Select(c => L("Spalte {0}", c))),
            "|" + string.Concat(Enumerable.Repeat(" --- |", cols)),
        };
        for (var r = 1; r < rows; r++) lines.Add("|" + string.Concat(Enumerable.Repeat("   |", cols)));
        return string.Join("\n", lines);
    }

    void InsertTable(int rows, int cols)
    {
        var (from, to) = DocSelection();
        var t = DocBodyBox.Text ?? "";
        var (s, e) = LineRange(from, to);
        var empty = t[s..e].Trim().Length == 0;
        var table = NewTable(rows, cols);
        // the first head cell is selected: typing replaces it
        InsertBlock(empty ? s : e, e, table, 2, L("Spalte {0}", 1).Length);
    }

    /// <summary>Changes the table at the caret: a row below the caret's row, a column right of the caret's column, or one of them taken out.</summary>
    void ChangeTable(string what)
    {
        if (TableAtCaret() is not var (first, last, lines)) return;
        var t = DocBodyBox.Text ?? "";
        var (from, _) = DocSelection();
        var row = t[..from].Count(c => c == '\n');
        var inLine = from - LineStart(lines, row);
        var col = Math.Max(0, lines[row][..Math.Min(inLine, lines[row].Length)].Where((c, i) => c == '|' && (i == 0 || lines[row][i - 1] != '\\')).Count() - (lines[row].TrimStart().StartsWith('|') ? 1 : 0));
        var rows = Enumerable.Range(first, last - first + 1).Select(i => TableCells(lines[i]).ToList()).ToList();
        var cols = rows.Max(r => r.Count);
        foreach (var r in rows) while (r.Count < cols) r.Add("");
        col = Math.Min(col, cols - 1);
        var at = row - first;   // 0 head, 1 the rule, then the rows
        int caretRow = at, caretCol = col;
        switch (what)
        {
            case "row":
                var insertAt = Math.Max(2, at + 1);
                rows.Insert(insertAt, Enumerable.Repeat("", cols).ToList());
                caretRow = insertAt; caretCol = 0;
                break;
            case "col":
                for (var r = 0; r < rows.Count; r++) rows[r].Insert(col + 1, r == 0 ? L("Spalte {0}", cols + 1) : r == 1 ? "---" : "");
                caretCol = col + 1;
                break;
            case "delrow":
                if (at < 2 || rows.Count <= 3) return;   // the head stays, and one row
                rows.RemoveAt(at);
                caretRow = Math.Min(at, rows.Count - 1);
                break;
            case "delcol":
                if (cols <= 1) return;
                foreach (var r in rows) r.RemoveAt(col);
                caretCol = Math.Min(col, cols - 2);
                break;
        }
        var newLines = rows.Select((r, i) => i == 1 ? "|" + string.Concat(r.Select(c => " " + (TableRule().IsMatch(c) ? c : "---") + " |")) : TableRow(r)).ToList();
        var start = LineStart(lines, first);
        var end = LineStart(lines, last) + lines[last].TrimEnd('\r').Length;
        var text = string.Join("\n", newLines);
        // the caret into the cell that is new or next to the one taken out
        var lineStart = newLines.Take(caretRow).Sum(l => l.Length + 1);
        var cellAt = 0; var bars = 0; var line = newLines[caretRow];
        for (; cellAt < line.Length && bars <= caretCol; cellAt++) if (line[cellAt] == '|' && (cellAt == 0 || line[cellAt - 1] != '\\')) bars++;
        var caret = start + lineStart + Math.Min(cellAt + 1, line.Length);
        Splice(start, end, text, caret, caret);
    }

    void ShowTableMenu(Control anchor)
    {
        const int Cols = 8, Rows = 8;
        var label = new TextBlock { Text = L("Größe wählen"), Classes = { "caption" } };
        var cells = new Rectangle[Rows, Cols];
        var grid = new Grid { Background = Brushes.Transparent };
        for (var c = 0; c < Cols; c++) grid.ColumnDefinitions.Add(new ColumnDefinition(22, GridUnitType.Pixel));
        for (var r = 0; r < Rows; r++) grid.RowDefinitions.Add(new RowDefinition(22, GridUnitType.Pixel));
        var fly = new Flyout();
        IBrush Empty = new SolidColorBrush(Colors.Gray, 0.12), Edge = new SolidColorBrush(Colors.Gray, 0.55);
        void Mark(int rows, int cols)
        {
            for (var r = 0; r < Rows; r++)
                for (var c = 0; c < Cols; c++)
                {
                    var on = r < rows && c < cols;
                    cells[r, c].Fill = on ? Res("BsAccent") : Empty;
                    cells[r, c].Stroke = on ? Res("BsAccent") : Edge;
                }
            label.Text = rows == 0 ? L("Größe wählen") : L("{0} Spalten × {1} Zeilen", cols, rows);
        }
        for (var r = 0; r < Rows; r++)
            for (var c = 0; c < Cols; c++)
            {
                var (rr, cc) = (r + 1, c + 1);
                var cell = new Rectangle { Width = 18, Height = 18, RadiusX = 3, RadiusY = 3, Fill = Empty, Stroke = Edge, StrokeThickness = 1, Cursor = new Cursor(StandardCursorType.Hand) };
                cell.PointerEntered += (_, _) => Mark(rr, cc);
                cell.PointerPressed += (_, e) =>
                {
                    e.Handled = true;
                    fly.Hide();
                    if (DocReadBtn.IsChecked == true) DocReadBtn.IsChecked = false;
                    RestoreDocSelection();
                    InsertTable(rr, cc);
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => DocBodyBox.Focus());
                };
                cells[r, c] = cell;
                Grid.SetRow(cell, r); Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        grid.PointerExited += (_, _) => Mark(0, 0);
        var content = new StackPanel { Spacing = 8, Children = { new TextBlock { Text = L("Tabelle einfügen"), FontWeight = FontWeight.SemiBold }, grid, label } };
        if (TableAtCaret() is not null)
        {
            // the caret stands in a table: rows and columns can be added or taken out without knowing the signs
            Button Change(string text, string what)
            {
                var b = PickRow(new TextBlock { Text = text });
                b.Click += (_, _) => { fly.Hide(); RestoreDocSelection(); ChangeTable(what); Avalonia.Threading.Dispatcher.UIThread.Post(() => DocBodyBox.Focus()); };
                return b;
            }
            content.Children.Add(new Border { Height = 1, Background = Res("BsBorder"), Margin = new(0, 2) });
            content.Children.Add(new TextBlock { Text = L("Diese Tabelle"), FontWeight = FontWeight.SemiBold });
            content.Children.Add(Change(L("Zeile darunter einfügen"), "row"));
            content.Children.Add(Change(L("Spalte rechts einfügen"), "col"));
            content.Children.Add(Change(L("Zeile löschen"), "delrow"));
            content.Children.Add(Change(L("Spalte löschen"), "delcol"));
        }
        fly.Content = content;
        fly.ShowAt(anchor);
    }
}
