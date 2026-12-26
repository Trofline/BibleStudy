using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Parallel columns: change the order (menu of the column, or drag its colored dot onto another column) and save / load arrangements ("presets":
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

    /// <summary>The colored dot in the head of a column is dragged onto the head of another one; a mere click on it does what the name does.</summary>
    void AttachColumnMove(ExtraColumn col, Border dot, Action click)
    {
        dot.Cursor = new Cursor(StandardCursorType.SizeAll);
        ToolTip.SetTip(dot, L("Ziehen, um die Spalte zu verschieben"));
        Point? from = null;
        dot.PointerPressed += (_, e) => { from = e.GetPosition(this); e.Pointer.Capture(dot); e.Handled = true; };
        dot.PointerCaptureLost += (_, _) => from = null;
        dot.PointerReleased += async (_, e) =>
        {
            if (from is not { } start) return;
            from = null; e.Pointer.Capture(null); e.Handled = true;
            var at = e.GetPosition(this);
            if (Math.Abs(at.X - start.X) + Math.Abs(at.Y - start.Y) < 6) { click(); return; }
            var x = e.GetPosition(_headCells).X;
            var target = _headCells.Children.ToList().FindIndex(c => x >= c.Bounds.Left && x < c.Bounds.Right);
            if (target >= 0) await MoveColumnAsync(col, target - 1);   // (the first head is the main text)
        };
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
