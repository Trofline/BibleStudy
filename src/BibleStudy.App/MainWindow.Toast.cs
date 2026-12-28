using Avalonia;
using BibleStudy.Core.Models;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The small "Markierung entfernt. [Rückgängig]" bar at the bottom of the page: after something was removed, one click takes it back
/// (as Ctrl+Z does). It goes away by itself after a few seconds.
/// </summary>
public partial class MainWindow
{
    Border? _undoToast, _undoToastSign;
    bool _undoToastLeaving;
    TextBlock? _undoToastText;
    Button? _undoToastBtn, _undoToastTrash;
    DispatcherTimer? _undoToastTimer;
    Func<Task>? _undoToastAction;

    void ShowUndoToast(string text, Func<Task> undo, string? button = null, bool trash = false)
    {
        if (_undoToast is null)
        {
            _undoToastSign = MessageSign(IcoInfo, null, 28);
            _undoToastSign.Margin = new(0, 0, 10, 0); _undoToastSign.VerticalAlignment = VerticalAlignment.Center;
            _undoToastText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 };
            _undoToastBtn = new Button { Content = L("Rückgängig"), Classes = { "primary" }, Margin = new(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var close = new Button { Content = new Icon { Data = Geo(IcoClose), IconSize = 14 }, Classes = { "ghost" }, Margin = new(4, 0, 0, 0), Padding = new(8, 6), VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(close, L("Schließen"));
            _undoToastBtn.Click += async (_, _) => { var a = _undoToastAction; HideUndoToast(); if (a is not null) await a(); };
            // what went into the trash: one click shows the trash itself, with everything that lies there
            _undoToastTrash = new Button { Content = L("Papierkorb"), Classes = { "ghost" }, Margin = new(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(_undoToastTrash, L("Papierkorb öffnen"));
            _undoToastTrash.Click += (_, _) => { HideUndoToast(); OpenTrash(); };
            close.Click += (_, _) => HideUndoToast();
            _undoToast = new Border
            {
                Padding = new(10, 8, 8, 8), Margin = new(0, 0, 0, 22), ZIndex = 60,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                Child = new Grid { ColumnDefinitions = new("Auto,*,Auto,Auto,Auto"), RowDefinitions = new("Auto,Auto"), Children = { _undoToastSign, _undoToastText, _undoToastBtn, _undoToastTrash, close } },
            };
            Grid.SetColumn(_undoToastText, 1); Grid.SetColumn(_undoToastBtn, 2); Grid.SetColumn(_undoToastTrash, 3); Grid.SetColumn(close, 4);
            MessageGround(_undoToast);
        }
        // on a phone the bar of the tabs lies at the bottom edge over the text: the toast stands above it (it was hidden behind it, with its
        // undo and its way to the trash)
        _undoToast.Margin = _phone ? new Thickness(10, 0, 10, Math.Max(64, _pNav?.Bounds.Height ?? 0) + 14) : new Thickness(0, 0, 0, 22);
        _undoToast.MaxWidth = _phone ? Math.Max(200, Bounds.Width - 20) : double.PositiveInfinity;   // its ✕ stood beyond the right edge
        var two = _phone && trash && Bounds.Width < 480;   // two buttons beside the text do not fit a phone: they take a row of their own (the ✕ was pushed out)
        _undoToast.MinWidth = two ? _undoToast.MaxWidth : 0;
        _undoToastText!.MaxWidth = _phone ? Math.Max(90, Bounds.Width - (two ? 110 : trash ? 338 : 258)) : 460;
        Grid.SetRow(_undoToastBtn!, two ? 1 : 0); Grid.SetColumn(_undoToastBtn!, two ? 1 : 2); Grid.SetColumnSpan(_undoToastBtn!, two ? 4 : 1); _undoToastBtn!.HorizontalAlignment = HorizontalAlignment.Left;
        _undoToastBtn.Margin = two ? new(0, 6, 0, 0) : new(14, 0, 0, 0);
        Grid.SetRow(_undoToastTrash!, two ? 1 : 0); Grid.SetColumn(_undoToastTrash!, two ? 1 : 3); Grid.SetColumnSpan(_undoToastTrash!, two ? 4 : 1); _undoToastTrash!.HorizontalAlignment = two ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        _undoToastTrash.Margin = two ? new(0, 6, 0, 0) : new(6, 0, 0, 0);
        _undoToastText!.Text = text;
        ((Icon)_undoToastSign!.Child!).Data = Geo(trash ? TrashIcon : IcoInfo);
        if (_undoToastLeaving) { _undoToastLeaving = false; RemoveUndoToast(); }   // a new one while the last still fades
        _undoToastBtn!.Content = button ?? L("Rückgängig");
        _undoToastTrash!.IsVisible = trash;
        _undoToastAction = undo;
        // over the text and over any page that is open in place of it (documents …)
        // on a phone the side panel covers the whole screen: the toast stands on it, not unseen behind it
        Panel host = _phone && SideShown ? SideArea : LeftArea;
        if (_undoToast.Parent is not null && _undoToast.Parent != host) RemoveUndoToast();
        if (_undoToast.Parent is null) { host.Children.Add(_undoToast); Motion.Enter(_undoToast, 0, 28, 0, 0.92); }   // it rises from the bottom edge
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
        if (_undoToast is not { Parent: not null } toast || _undoToastLeaving) return;
        _undoToastLeaving = true;
        AnimateOut(toast, 0, 14, () => { if (_undoToastLeaving) { _undoToastLeaving = false; RemoveUndoToast(); } });
    }

    void RemoveUndoToast() => (_undoToast?.Parent as Panel)?.Children.Remove(_undoToast!);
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
