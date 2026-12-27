using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Parallel columns: change the order (menu of the column, or drag its head onto another column) and save / load arrangements ("presets":
/// which translations and which own passages, in which order).
/// </summary>
public partial class MainWindow
{
    async Task MoveColumnAsync(ExtraColumn col, int to)
    {
        var from = _extras.IndexOf(col);
        if (from < 0 || from == to || to >= _extras.Count) return;
        if (to < 0) { await SwapWithMainAsync(col); return; }
        _extras.RemoveAt(from); _extras.Insert(to, col);
        await RedrawChapterAsync();
    }

    /// <summary>A column moved to the very left becomes the main text, and the main text takes its place.</summary>
    async Task SwapWithMainAsync(ExtraColumn col)
    {
        if (col.Own is not null || col.Translation is not { } t || TranslationBox.SelectedItem is not TranslationInfo main) return;
        col.Translation = main;
        if (t.Id == main.Id) { await RedrawChapterAsync(); return; }
        OpenTranslation(t);   // (draws the chapter)
    }

    /// <summary>Whether the head of one column may change places with another (0 is the main text; a passage of its own cannot be the main text).</summary>
    bool CanMoveColumn(int from, int to)
    {
        var shown = ShownExtras;
        if (from == to || from < 0 || to < 0 || from > shown.Count || to > shown.Count) return false;
        return from > 0 && to > 0 || shown[Math.Max(from, to) - 1].Own is null;
    }

    Task MoveHeadAsync(int from, int to)
    {
        if (!CanMoveColumn(from, to)) return Task.CompletedTask;
        var shown = ShownExtras;
        if (from == 0) return SwapWithMainAsync(shown[to - 1]);
        return MoveColumnAsync(shown[from - 1], to == 0 ? -1 : _extras.IndexOf(shown[to - 1]));
    }

    /// <summary>
    /// A head is taken anywhere (its handle shows that it can be) and carried to another column: a card hangs from the pointer, and a frame lies
    /// around the whole column it would go to. A mere click still does what the button under it does. Escape puts it back.
    /// </summary>
    void AttachColumnMove(Border head, int index, string title, Control? notHere)
    {
        Point? from = null;
        DragCard? card = null;
        Canvas? places = null;
        var target = -1;

        void OnKey(object? sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Reset();
        }
        void Reset()
        {
            from = null; target = -1;
            card?.Cancel(); card = null;
            if (places is not null) ReaderHost.Children.Remove(places);
            places = null;
            RemoveHandler(KeyDownEvent, OnKey);
        }
        // the whole columns, head and text, as places to go to
        void Lift(PointerEventArgs e)
        {
            places = new Canvas { IsHitTestVisible = false };
            Grid.SetRowSpan(places, 2);
            foreach (var h in _headCells.Children)
            {
                var at = h.TranslatePoint(default, ReaderHost) ?? default;
                var place = new Border { Width = h.Bounds.Width + 12, Height = _stacked ? h.Bounds.Height + 4 : Math.Max(h.Bounds.Height, ReaderHost.Bounds.Height - at.Y - 8) };
                Canvas.SetLeft(place, at.X - 6); Canvas.SetTop(place, at.Y - 2);
                places.Children.Add(place);
            }
            ReaderHost.Children.Add(places);
            ReaderHost.UpdateLayout();
            ToolTip.SetIsOpen(head, false);
            card = DragCard.Lift(ReaderHost, head, e.GetPosition, IcoBook, title);
            AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        }

        const Avalonia.Interactivity.RoutingStrategies first = Avalonia.Interactivity.RoutingStrategies.Tunnel;   // (before the button in the head)
        head.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(head).Properties.IsLeftButtonPressed && !(notHere?.IsPointerOver ?? false)) from = e.GetPosition(this);
        }, first);
        head.AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (from is not { } start) return;
            var at = e.GetPosition(this);
            if (card is null)
            {
                if (Math.Abs(at.X - start.X) + Math.Abs(at.Y - start.Y) < 8) return;   // a click must not become a drag
                e.Pointer.Capture(head);   // (the button lets go: no click at the end)
                from = start;
                Lift(e);
                if (card is null) { Reset(); return; }
            }
            var x = e.GetPosition(_headCells).X;
            target = _headCells.Children.ToList().FindIndex(c => x >= c.Bounds.Left && x < c.Bounds.Right);
            if (!CanMoveColumn(index, target)) target = -1;
            card.Move(e.GetPosition, target < 0 ? null : places!.Children[target]);
            e.Handled = true;
        }, first);
        head.AddHandler(PointerReleasedEvent, async (_, e) =>
        {
            if (card is not { } held) { from = null; return; }
            e.Handled = true;
            var to = target;
            if (to >= 0) { held.Land(held.PlaceOf(_headCells.Children[to])); card = null; }
            Reset();
            e.Pointer.Capture(null);
            if (to >= 0) await MoveHeadAsync(index, to);
        }, first);
        head.PointerCaptureLost += (_, e) => { if (card is not null && ReferenceEquals(e.Source, head)) Reset(); };
    }

    // ---- presets ------------------------------------------------------------------------------------------------------------

    string PresetName() => string.Join(" + ", new[] { (TranslationBox.SelectedItem as TranslationInfo)?.ShortName }.Concat(_extras.Select(e => e.Translation?.ShortName)).Where(n => !string.IsNullOrEmpty(n)));

    void SaveParallelPreset()
    {
        var name = PresetName();
        var preset = new ParallelPreset
        {
            Name = name,
            Columns = _extras.Where(e => e.Translation is not null).Select(e => new ParallelPresetColumn { TranslationId = e.Translation!.Id, Book = e.Own?.Book, Chapter = e.Own?.Chapter ?? 0 }).ToList(),
        };
        _settings.ParallelPresets.RemoveAll(x => x.Name == name);
        _settings.ParallelPresets.Add(preset);
        SaveSettings();
        StatusText.Text = L("Anordnung „{0}“ gespeichert.", name);
    }

    async Task ApplyParallelPresetAsync(ParallelPreset preset)
    {
        _extras.Clear();
        foreach (var column in preset.Columns.Take(MaxExtras))
        {
            if (_all.FirstOrDefault(t => t.Id == column.TranslationId) is not { } t) continue;   // a translation that is no longer there is skipped
            if (NewColumn(t) && column.Book is not null) _extras[^1].Own = (column.Book, Math.Max(1, column.Chapter));
        }
        await RedrawChapterAsync();
    }
}
