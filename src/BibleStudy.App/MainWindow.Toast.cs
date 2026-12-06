using Avalonia;
using BibleStudy.Core.Models;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The small "Markierung entfernt. [Rückgängig]" bar at the bottom of the reader: after something was removed, one click takes it back
/// (as Ctrl+Z does). It goes away by itself after a few seconds.
/// </summary>
public partial class MainWindow
{
    Border? _undoToast;
    TextBlock? _undoToastText;
    Button? _undoToastBtn, _undoToastTrash;
    DispatcherTimer? _undoToastTimer;
    Func<Task>? _undoToastAction;

    void ShowUndoToast(string text, Func<Task> undo, string? button = null, bool trash = false)
    {
        if (_undoToast is null)
        {
            _undoToastText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 };
            _undoToastBtn = new Button { Content = L("Rückgängig"), Classes = { "primary" }, Margin = new(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var close = new Button { Content = "✕", Classes = { "ghost" }, Margin = new(4, 0, 0, 0), Padding = new(8, 4), VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(close, L("Schließen"));
            _undoToastBtn.Click += async (_, _) => { var a = _undoToastAction; HideUndoToast(); if (a is not null) await a(); };
            // what went into the trash: one click shows the trash itself, with everything that lies there
            _undoToastTrash = new Button { Content = L("Papierkorb"), Classes = { "ghost" }, Margin = new(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(_undoToastTrash, L("Papierkorb öffnen"));
            _undoToastTrash.Click += (_, _) => { HideUndoToast(); OpenTrash(); };
            close.Click += (_, _) => HideUndoToast();
            _undoToast = new Border
            {
                CornerRadius = new(10), Padding = new(14, 6, 6, 6), Margin = new(0, 0, 0, 22), BorderThickness = new(1), ZIndex = 60,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                BoxShadow = BoxShadows.Parse("0 4 18 0 #33000000"),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _undoToastText, _undoToastBtn, _undoToastTrash, close } },
            };
            _undoToast.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface2"));
            _undoToast.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsAccent"));
            Grid.SetRowSpan(_undoToast, 2);
        }
        // on a phone the bar of the tabs lies at the bottom edge over the text: the toast stands above it (it was hidden behind it, with its
        // undo and its way to the trash)
        _undoToast.Margin = _phone ? new Thickness(10, 0, 10, Math.Max(64, _pNav?.Bounds.Height ?? 0) + 14) : new Thickness(0, 0, 0, 22);
        _undoToast.MaxWidth = _phone ? Math.Max(200, Bounds.Width - 20) : double.PositiveInfinity;   // its ✕ stood beyond the right edge
        _undoToastText!.MaxWidth = _phone ? Math.Max(90, Bounds.Width - (trash ? 300 : 220)) : 460;
        _undoToastText!.Text = text;
        _undoToastBtn!.Content = button ?? L("Rückgängig");
        _undoToastTrash!.IsVisible = trash;
        _undoToastAction = undo;
        if (_undoToast.Parent is null) { ReaderHost.Children.Add(_undoToast); Motion.Enter(_undoToast, 0, 28, 0, 0.92); }   // it rises from the bottom edge
        else Motion.Pop(_undoToast, 1.03);
        _undoToastTimer?.Stop();
        _undoToastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _undoToastTimer.Tick += (_, _) => HideUndoToast();
        _undoToastTimer.Start();
    }

    void HideUndoToast()
    {
        _undoToastTimer?.Stop();
        _undoToastAction = null;
        if (_undoToast?.Parent is not null) ReaderHost.Children.Remove(_undoToast);
    }
}

public partial class MainWindow
{
    /// <summary>
    /// A chapter that could not be loaded (offline, server down): the pickers go back to the chapter that is still shown, so the text and
    /// everything done with it (marks, notes) stay on the same place, and a bar that cannot be missed offers to try again.
    /// </summary>
    void ChapterFailed(Exception ex, int? focusVerse)
    {
        var wanted = (Book: (BookBox.SelectedItem as BookInfo)?.Id, Chapter: (int)(ChapterBox.Value ?? 1));
        StatusText.Text = L("Kapitel nicht verfügbar: ") + NetError.Describe(ex);
        if (_curBook != "" && _books.FirstOrDefault(b => b.Id == _curBook) is { } shown && (wanted.Book != _curBook || wanted.Chapter != _curChapter))
        {
            _loading = true;
            BookBox.SelectedItem = shown;
            ChapterBox.Value = _curChapter;
            _loading = false;
        }
        // another translation that could not be loaded: the picker goes back to the one still shown (its name stood over the old text)
        var wantedT = TranslationBox.SelectedItem as TranslationInfo;
        if (wantedT is not null && _diffCols.Count > 0 && _diffCols[0].T.Id != wantedT.Id
            && (TranslationBox.ItemsSource as IEnumerable<object>)?.OfType<TranslationInfo>().FirstOrDefault(t => t.Id == _diffCols[0].T.Id) is { } shownT)
        {
            _quietPickers = true;
            try { TranslationBox.SelectedItem = shownT; } finally { _quietPickers = false; }
        }
        else wantedT = null;
        var name = wanted.Book is { } id ? $"{BookName(id)} {wanted.Chapter}" : "";
        ShowUndoToast(L("{0} konnte nicht geladen werden (keine Verbindung?).", name).Trim(),
            async () =>
            {
                if (wantedT is not null) { TranslationBox.SelectedItem = wantedT; return; }   // loads its books and the chapter again
                if (wanted.Book is { } id) await GoToAsync(id, wanted.Chapter, focusVerse);
            }, L("Erneut versuchen"));
    }
}
