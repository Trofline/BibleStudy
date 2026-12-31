using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>Old words of the King James Version: a fine dotted line under them, a click says what they meant.</summary>
public partial class MainWindow
{
    Flyout? _oldWordFly;

    void InitOldWords()
    {
        // the reading text stays usable while the explanation is open (a double click selects the word), so it is closed from here
        ReaderScroll.AddHandler(PointerPressedEvent, (_, _) => _oldWordFly?.Hide(), RoutingStrategies.Tunnel, handledEventsToo: true);
        ReaderScroll.ScrollChanged += (_, e) => { if (e.OffsetDelta != default) _oldWordFly?.Hide(); };
        AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Key.Escape && _oldWordFly is { } open) { open.Hide(); e.Handled = true; } }, RoutingStrategies.Tunnel, handledEventsToo: true);
        // a finger gets the explanation when it lets go without scrolling, and so does the mouse in a column that is only read; in the main text see EndDrag
        ReaderScroll.AddHandler(InputElement.TappedEvent, (_, e) =>
        {
            // (between the letters the tap lands on the box behind the text)
            if ((e.Source as SelectableTextBlock ?? (e.Source as Visual)?.GetVisualDescendants().OfType<SelectableTextBlock>().FirstOrDefault(t => t.Tag is CellInfo && new Rect(t.Bounds.Size).Contains(e.GetPosition(t)))) is not { Tag: CellInfo cell } tb) return;
            var finger = e.Pointer.Type == PointerType.Touch;
            if ((!finger && _cells.Any(c => ReferenceEquals(c.Tb, tb) && !c.Data.Foreign)) || e.KeyModifiers != KeyModifiers.None) return;
            var p = e.GetPosition(tb);
            if (NoteAt(tb, cell, p) is not null || (finger && NoteNear(tb, cell, p) is not null)) return;
            if (OldWordAt(tb, cell, p) is { } old) ShowOldWord(tb, cell, old, p);
        }, handledEventsToo: true);
    }

    /// <summary>The switch in the settings. Switching it on warns first and takes effect only after a yes.</summary>
    async Task OldWordsSwitchedAsync()
    {
        var on = OldWordsCheck.IsChecked == true;
        if (on == _settings.ExplainOldWords) return;   // the switch only follows the setting (another device, or a no to the warning)
        if (on && await AskAsync(L("Beta: nicht alles geprüft"), L("Die Erklärungen der alten Wörter sind noch nicht alle geprüft. Einzelne können falsch sein oder an der falschen Stelle stehen.\n\nVerlass dich nicht allein darauf und vergleiche im Zweifel mit der Wortstudie oder einer anderen Übersetzung."), L("Trotzdem einschalten"), L("Abbrechen")) != 0)
        {
            OldWordsCheck.IsChecked = _settings.ExplainOldWords;
            return;
        }
        _settings.ExplainOldWords = on;
        SaveSettings();
        _ = RedrawChapterAsync();
    }

    IReadOnlyList<OldWordPlace> OldWordsOf(CellData d, string rawText)
    {
        if (!_settings.ExplainOldWords || !OldWords.Covers(d.T)) return [];
        if (!d.Foreign) return OldWords.In(_curBook, _curChapter, d.Number, rawText);
        return ColState(d.Col) is { } own ? OldWords.In(own.Book, own.Chapter, d.Number, rawText) : [];
    }

    TextDecorationCollection OldWordLine() =>
    [
        new TextDecoration
        {
            Location = TextDecorationLocation.Underline, StrokeThickness = 1.4, StrokeThicknessUnit = TextDecorationUnit.Pixel, StrokeOffset = 2, StrokeOffsetUnit = TextDecorationUnit.Pixel,
            StrokeDashArray = [0.1, 2.4], StrokeLineCap = PenLineCap.Round, Stroke = Res("BsAccent"),
        },
    ];

    /// <summary>The old word whose letters lie under the point; null when none.</summary>
    static OldWordPlace? OldWordAt(SelectableTextBlock tb, CellInfo cell, Point p)
    {
        if (cell.Old.Count == 0) return null;
        // by the boxes of its letters: the layout's own "is inside" only knows the first line of a verse
        return cell.Old.FirstOrDefault(o => cell.Runs.Any(r => Math.Max(o.Start, r.Raw) is var from && Math.Min(o.End, r.Raw + r.Len) is var to && to > from
            && tb.TextLayout.HitTestTextRange(r.Tb + from - r.Raw, to - from).Any(box => box.Contains(p))));
    }

    /// <summary>A plain click with the mouse: explains the old word under it. Not when just this word is marked: then the click opens the colors of the mark, as everywhere.</summary>
    bool ExplainOldWordAt(CellRef cell, Point inWindow)
    {
        if (cell.Tb.Tag is not CellInfo info || this.TranslatePoint(inWindow, cell.Tb) is not { } p || OldWordAt(cell.Tb, info, p) is not { } old) return false;
        if (_settings.SelectionPopup && CellMarks(cell.Data, info.RawText).Any(m => m.Start >= old.Start && m.End <= old.End)) return false;
        ShowOldWord(cell.Tb, info, old, p);
        return true;
    }

    void ShowOldWord(SelectableTextBlock anchor, CellInfo cell, OldWordPlace old, Point at)
    {
        var title = new TextBlock { Text = Loc.Quote(cell.RawText[old.Start..old.End]), FontSize = 17, FontWeight = FontWeight.SemiBold, LineHeight = double.NaN };
        title.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        var body = new StackPanel { Spacing = 4, MaxWidth = 340, Children = { title, Line(L("Hier gemeint"), old.Word.Then, false) } };
        if (old.Word.Now.Length > 0) body.Children.Add(Line(L("Heute"), old.Word.Now, true));
        // under the line, or over it near the lower edge of the window, so that the word stays in view
        var line = anchor.TextLayout.HitTestTextPosition(anchor.TextLayout.HitTestPoint(at).TextPosition);
        var over = anchor.TranslatePoint(line.BottomLeft, this) is { } low && low.Y + 140 > Bounds.Height;
        // (the first press of a double click opens it: the second one still has to reach the text)
        var fly = new Flyout { Content = body, Placement = PlacementMode.Pointer, VerticalOffset = over ? line.Top - at.Y - 4 : line.Bottom - at.Y + 4, OverlayInputPassThroughElement = ReaderScroll };
        fly.Closed += (_, _) => { if (ReferenceEquals(_oldWordFly, fly)) _oldWordFly = null; };
        _oldWordFly?.Hide();
        _oldWordFly = fly;
        fly.ShowAt(anchor);

        TextBlock Line(string label, string text, bool quiet)
        {
            var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = double.NaN };   // (not the wide lines of the reading text)
            tb.Inlines!.Add(new Avalonia.Controls.Documents.Run(label + ": ") { FontWeight = FontWeight.SemiBold });
            tb.Inlines.Add(new Avalonia.Controls.Documents.Run(text));
            if (quiet) tb.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
            return tb;
        }
    }
}
