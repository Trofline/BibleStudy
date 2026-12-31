using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using BibleStudy.Core.Thoughts;

namespace BibleStudy.App;

/// <summary>Names and colours of what a line does for the line it hangs on.</summary>
static class ThoughtLook
{
    static readonly Dictionary<string, (Color Light, Color Dark)> Colors = new()
    {
        [LinkKind.Reason] = C("#2F6DB5", "#7FB2F0"), [LinkKind.Purpose] = C("#2C7D4F", "#6CCB92"), [LinkKind.Result] = C("#6A4FB0", "#B9A5F2"), [LinkKind.Contrast] = C("#B5402F", "#FF9A8A"),
        [LinkKind.Condition] = C("#8A5E12", "#E0B45A"), [LinkKind.Concession] = C("#A1457C", "#F09BC8"), [LinkKind.Comparison] = C("#1F7480", "#6CCBD6"), [LinkKind.Time] = C("#5D6470", "#AEB6C2"),
        [LinkKind.Means] = C("#66701C", "#C3CC6A"), [LinkKind.Content] = C("#4A5FA8", "#9FB2F5"), [LinkKind.Series] = C("#6B6354", "#B4AC9B"),
    };

    static (Color, Color) C(string light, string dark) => (Color.Parse(light), Color.Parse(dark));

    public static IBrush Brush(Control at, string kind) => Colors.TryGetValue(kind, out var c) ? new SolidColorBrush(at.ActualThemeVariant == ThemeVariant.Dark ? c.Dark : c.Light) : Res(at, "BsMuted");

    public static IBrush Res(Control c, string key) => c.TryFindResource(key, c.ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Gray;

    public static string Name(string kind) => kind switch
    {
        LinkKind.Reason => L("Grund"), LinkKind.Purpose => L("Absicht"), LinkKind.Result => L("Folge"), LinkKind.Contrast => L("Gegensatz"), LinkKind.Condition => L("Bedingung"), LinkKind.Concession => L("Einräumung"),
        LinkKind.Comparison => L("Vergleich"), LinkKind.Time => L("Zeitpunkt"), LinkKind.Means => L("Mittel und Weg"), LinkKind.Content => L("Erklärung"), LinkKind.Series => L("Weiterer Gedanke"), _ => L("Keine Verbindung"),
    };

    /// <summary>The words that usually show it, in the language of the program.</summary>
    public static string Words(string kind) => kind switch
    {
        LinkKind.Reason => L("denn, weil"), LinkKind.Purpose => L("damit, auf dass"), LinkKind.Result => L("darum, also, sodass"), LinkKind.Contrast => L("aber, sondern, doch"), LinkKind.Condition => L("wenn, falls"),
        LinkKind.Concession => L("obwohl, auch wenn"), LinkKind.Comparison => L("wie, gleichwie"), LinkKind.Time => L("als, nachdem, bis"), LinkKind.Means => L("indem, dadurch"), LinkKind.Content => L("dass, nämlich"), LinkKind.Series => L("und, auch"), _ => "",
    };

    /// <summary>The number of a verse, small and raised.</summary>
    public static string Number(int n) => string.Concat(n.ToString().Select(c => "⁰¹²³⁴⁵⁶⁷⁸⁹"[c - '0']));
}

/// <summary>The lines of a structure as they stand on the page: set in, with their connecting words, and joined by strokes to the line they hang on.</summary>
public sealed class ThoughtBoard : Panel
{
    readonly StackPanel _rows = new() { Spacing = 4 };
    readonly Strokes _strokes;
    readonly Dictionary<int, ThoughtRow> _byLine = [];

    public required bool Phone { get; init; }
    public double TextSize = 19;
    public FontFamily Face = FontFamily.Default;
    /// <summary>A word was pressed (or the line beside its words: then the word is null).</summary>
    public event Action<int, int?>? Pressed;
    public event Action<int, int>? Doubled;
    public event Action<int, Control>? KindPressed;
    public event Action<int>? NotePressed;
    /// <summary>The note being written: its line, and what is done with the words.</summary>
    public event Action<int, string>? NoteWritten;

    public ThoughtMap? Map { get; private set; }
    public double Step => Phone ? 18 : 34;

    public ThoughtBoard()
    {
        _strokes = new Strokes(this) { IsHitTestVisible = false };
        Children.Add(_strokes); Children.Add(_rows);
        _rows.LayoutUpdated += (_, _) => _strokes.Look();
        ActualThemeVariantChanged += (_, _) => { if (Map is { } m) { _byLine.Clear(); Show(m, _line, _word, _noting); } };
    }

    int? _line, _word, _noting;

    public void Show(ThoughtMap map, int? line, int? word, int? noting = null)
    {
        var words = !ReferenceEquals(Map?.Words, map.Words);
        if (words) _byLine.Clear();
        Map = map; (_line, _word, _noting) = (line, word, noting);
        var rows = new List<Control>();
        foreach (var l in map.Lines.Values)
        {
            var state = new ThoughtRow.State(l, map.EndOf(l.At), l.At == line, l.At == line ? word : null, l.At == noting, TextSize);
            if (!_byLine.TryGetValue(l.At, out var row) || row.Now != state) _byLine[l.At] = row = new ThoughtRow(this, map, state);
            rows.Add(row);
        }
        foreach (var gone in _byLine.Keys.Except(map.Lines.Keys).ToList()) _byLine.Remove(gone);
        if (!_rows.Children.SequenceEqual(rows)) { _rows.Children.Clear(); _rows.Children.AddRange(rows); }
        _strokes.InvalidateVisual();
    }

    public ThoughtRow? RowOf(int at) => _byLine.GetValueOrDefault(at);
    internal void Press(int line, int? word) => Pressed?.Invoke(line, word);
    internal void Double(int line, int word) => Doubled?.Invoke(line, word);
    internal void PressKind(int line, Control at) => KindPressed?.Invoke(line, at);
    internal void PressNote(int line) => NotePressed?.Invoke(line);
    internal void Written(int line, string note) => NoteWritten?.Invoke(line, note);

    /// <summary>From under the line above down to the line that hangs on it, in the colour of what it says.</summary>
    sealed class Strokes(ThoughtBoard board) : Control
    {
        int _seen;

        /// <summary>Draws anew when a row got another place or height.</summary>
        public void Look()
        {
            var now = new HashCode(); foreach (var r in board._rows.Children) now.Add(r.Bounds);
            var hash = now.ToHashCode();
            if (hash != _seen) { _seen = hash; InvalidateVisual(); }
        }

        public override void Render(DrawingContext ctx)
        {
            if (board.Map is not { } map) return;
            // from the bottom up: where two run over each other the nearer one is seen
            foreach (var l in map.Lines.Values.Reverse())
            {
                if (map.ParentOf(l.At) is not { } over || board.RowOf(l.At) is not { } row || board.RowOf(over.At) is not { } above || row.Bounds.Height < 1) continue;
                double x = above.Bounds.X + (board.Phone ? 7 : 13), top = above.Bounds.Bottom + 1, y = row.Bounds.Y + row.StrokeAt, to = row.Bounds.X + 2;
                var r = Math.Min(7, Math.Min(to - x, y - top));
                if (r <= 0) continue;
                var line = new StreamGeometry();
                using (var g = line.Open())
                {
                    g.BeginFigure(new(x, top), false); g.LineTo(new(x, y - r)); g.QuadraticBezierTo(new(x, y), new(x + r, y)); g.LineTo(new(to, y)); g.EndFigure(false);
                }
                ctx.DrawGeometry(null, new Pen(l.Kind.Length > 0 ? ThoughtLook.Brush(board, l.Kind) : ThoughtLook.Res(board, "BsMuted"), 1.8, lineCap: PenLineCap.Round), line);
            }
        }
    }
}

/// <summary>One line: what it says for the line above, its words, its note.</summary>
public sealed class ThoughtRow : PressCard
{
    public sealed record State(ThoughtLine Line, int End, bool Chosen, int? Word, bool Noting, double Size);

    public State Now { get; }
    /// <summary>Where the stroke arrives, from the top of the row.</summary>
    public double StrokeAt => _kind is null ? 8 + Now.Size * 0.72 : 8 + _kind.Bounds.Height / 2;

    readonly Control? _kind;
    readonly List<(int Shown, int At, int Length)> _parts = [];   // where a stretch of the shown text comes from (the verse numbers come from nowhere)
    readonly TextBlock _text;
    TextBox? _note;

    public ThoughtRow(ThoughtBoard board, ThoughtMap map, State now)
    {
        Now = now;
        var line = now.Line;
        Margin = new(line.Level * board.Step, 0, 0, 0); Padding = new(board.Phone ? 9 : 12, 8, board.Phone ? 9 : 14, 8); CornerRadius = new(11);
        HorizontalAlignment = HorizontalAlignment.Left; Cursor = new Cursor(StandardCursorType.Hand);
        Background = now.Chosen ? ThoughtLook.Res(board, "BsAccentSoft") : Brushes.Transparent;
        var color = ThoughtLook.Brush(board, line.Kind); var name = ThoughtLook.Name(line.Kind);

        var stack = new StackPanel { Spacing = 3 };
        if (line.Kind.Length > 0)
        {
            var label = new TextBlock { Text = name, FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = color };
            var b = new Button { Classes = { "ghost" }, Padding = new(0, 1, 6, 1), MinHeight = 0, CornerRadius = new(6), HorizontalAlignment = HorizontalAlignment.Left, Content = label, Focusable = false };
            AutomationProperties.SetName(b, L("Verbindung: {0}", name));
            b.Click += (_, _) => board.PressKind(line.At, b);
            stack.Children.Add(b); _kind = b;
        }
        _text = Words(board, map, color);
        stack.Children.Add(_text);
        if (now.Noting)
        {
            _note = new TextBox { Text = line.Note, PlaceholderText = L("Notiz zu dieser Zeile"), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 14.5, MinWidth = board.Phone ? 220 : 360, MaxHeight = 220, Margin = new(0, 5, 0, 2), HorizontalAlignment = HorizontalAlignment.Stretch };
            stack.Children.Add(_note);
        }
        else if (line.Note.Length > 0)
        {
            var words = new TextBlock { Text = line.Note, FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = ThoughtLook.Res(board, "BsMuted") };
            var note = new Border { BorderThickness = new(2.5, 0, 0, 0), BorderBrush = ThoughtLook.Res(board, "BsAccent"), Padding = new(9, 1, 0, 1), Margin = new(0, 5, 0, 2), Background = Brushes.Transparent, Child = words };
            note.Tapped += (_, e) => { e.Handled = true; board.PressNote(line.At); };
            stack.Children.Add(note);
        }
        Child = stack; Act = () => board.Press(line.At, null);
        AutomationProperties.SetName(this, (line.Kind.Length > 0 ? name + ": " : "") + map.TextOf(line.At));
        Tapped += (_, e) => { if (!e.Handled && e.Source is Visual v && v.FindAncestorOfType<Button>(true) is null && v.FindAncestorOfType<TextBox>(true) is null) board.Press(line.At, WordAt(map, e)); };
        DoubleTapped += (_, e) => { if (e.Source is Visual v && v.FindAncestorOfType<TextBox>(true) is null && WordAt(map, e) is { } word) board.Double(line.At, word); };
    }

    TextBlock Words(ThoughtBoard board, ThoughtMap map, IBrush color)
    {
        var tb = new TextBlock { FontFamily = board.Face, FontSize = Now.Size, LineHeight = Now.Size * 1.42, TextWrapping = TextWrapping.Wrap, Inlines = [] };
        int from = Now.Line.At, end = Now.End, shown = 0; while (end > from && map.Words.Text[end - 1] == ' ') end--;
        var link = map.LinkOf(from);
        TextWord? word = Now.Word is { } w ? map.Words.Words.FirstOrDefault(x => x.Start == w) : null;
        // the text falls into pieces wherever something begins or ends
        var cuts = new SortedSet<int> { from, end };
        foreach (var v in map.Words.Verses) if (v.At > from && v.At < end) cuts.Add(v.At);
        if (link is { } l) { cuts.Add(l.Start); cuts.Add(l.End); }
        if (word is { } t) { cuts.Add(t.Start); cuts.Add(Math.Min(end, t.End)); }
        var all = cuts.ToList();
        for (var i = 0; i < all.Count - 1; i++)
        {
            foreach (var v in map.Words.Verses) if (v.At == all[i])
            {
                var number = ThoughtLook.Number(v.Verse) + "\u202F";
                tb.Inlines.Add(new Run(number) { Foreground = ThoughtLook.Res(board, "BsVerseNumber"), FontWeight = FontWeight.SemiBold, FontFamily = FontFamily.Default, FontSize = Now.Size * 0.9 }); shown += number.Length;
            }
            var run = new Run(map.Words.Text[all[i]..all[i + 1]]);
            if (link is { } k && all[i] >= k.Start && all[i] < k.End) { run.FontWeight = FontWeight.Bold; if (Now.Line.Kind.Length > 0) run.Foreground = color; }
            if (word is { } c && all[i] >= c.Start && all[i] < c.End) { run.Background = ThoughtLook.Res(board, "BsAccent"); run.Foreground = ThoughtLook.Res(board, "BsAccentFg"); }
            tb.Inlines.Add(run); _parts.Add((shown, all[i], all[i + 1] - all[i])); shown += all[i + 1] - all[i];
        }
        return tb;
    }

    /// <summary>The beginning of the word under the pointer.</summary>
    int? WordAt(ThoughtMap map, TappedEventArgs e)
    {
        var p = e.GetPosition(_text);
        if (p.Y < -4 || p.Y > _text.Bounds.Height + 4) return null;
        var hit = _text.TextLayout.HitTestPoint(p);
        var i = hit.TextPosition; int? at = null;
        foreach (var part in _parts) if (i >= part.Shown) at = part.At + Math.Min(i - part.Shown, Math.Max(0, part.Length - 1));
        at ??= Now.Line.At;
        foreach (var w in map.Words.Words.Where(w => w.Start >= Now.Line.At && w.Start < Now.End).Reverse()) if (w.Start <= at) return w.Start;
        return Now.Line.At;
    }

    /// <summary>What was written in the field of the note, null when it is not open.</summary>
    public string? NoteText => _note?.Text;
    public void WriteNote() { _note?.Focus(); if (_note is not null) _note.CaretIndex = _note.Text?.Length ?? 0; }
}
