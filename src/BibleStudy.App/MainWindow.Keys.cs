using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>Keyboard shortcuts as a table of actions; every binding can be changed in the settings.</summary>
public partial class MainWindow
{
    sealed record KeyAction(string Id, string Label, string Default, Func<Task> Run, bool WhenTyping = false);

    List<KeyAction> _keyActions = [];
    string? _capturing;
    readonly Dictionary<string, Button> _keyButtons = [];

    void InitKeys()
    {
        static Task Sync(Action a) { a(); return Task.CompletedTask; }
        void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        _keyActions =
        [
            new("quickjump", L("Gehe zu Stelle oder suchen"), "Ctrl+K", () => Sync(OpenPalette), true),
            new("search", L("Suche öffnen"), "Ctrl+F", () => Sync(() => { SetPanelOpen(true); SideTabs.SelectedIndex = 0; SearchBox.Focus(); SearchBox.SelectAll(); }), true),
            new("back", L("Zurück zur vorherigen Stelle"), "Alt+Left", GoBackAsync, true),
            new("forward", L("Vorwärts zur nächsten Stelle"), "Alt+Right", GoForwardAsync, true),
            new("home", L("Startseite"), "Alt+Home", () => Sync(ShowHome), true),
            new("prev", L("Voriges Kapitel"), "Ctrl+Left", () => StepChapterAsync(-1)),
            new("next", L("Nächstes Kapitel"), "Ctrl+Right", () => Sync(() => Click(NextBtn))),   // as the button: "mark as read when going on" counts here too
            new("read", L("Kapitel als gelesen markieren"), "Ctrl+R", () => Sync(() => { if (_curBook != "") { var on = !_read.Contains((_curBook, _curChapter)); SetRead(_curBook, [_curChapter], on); if (on) TickSound(); } })),
            new("bookmark", L("Vers merken"), "Ctrl+D", () => Sync(ToggleBookmark)),
            new("copy", L("Vers mit Stelle kopieren"), "Ctrl+Shift+C", CopyVerseAsync, true),
            new("fontplus", L("Schrift größer"), "Ctrl+Plus", () => Sync(() => Click(FontPlusBtn)), true),
            new("fontminus", L("Schrift kleiner"), "Ctrl+Minus", () => Sync(() => Click(FontMinusBtn)), true),
            new("fontreset", L("Schriftgröße zurücksetzen"), "Ctrl+D0", () => Sync(() => FontSlider.Value = 22), true),
            new("panel", L("Seitenleiste ein/aus"), "Ctrl+B", () => Sync(() => SetPanelOpen(!SideShown)), true),
            new("theme", L("Design wechseln (hell/dunkel)"), "Ctrl+T", () => Sync(() => Click(ThemeBtn)), true),
            new("focus", L("Fokus-Modus (nur Text)"), "F11", () => Sync(ToggleFocusMode), true),
            new("present", L("Präsentation starten (Beamer, Fernseher)"), "F5", () => ProjectChosenVersesAsync(), true),
            new("guide", L("Vers-Übersicht öffnen"), "Ctrl+G", () => Sync(() => { SetPanelOpen(true); SideTabs.SelectedIndex = GuideTab; }), true),
            new("docs", L("Dokumente öffnen"), "Ctrl+Shift+D", () => Sync(() => OpenWork(NavGroups.First(g => g.Name == "Dokumente"))), true),
            new("popout", L("Aktuelles Seitenfenster auslagern"), "Ctrl+Shift+O", () => Sync(() => PopOutTab(SideTabs.SelectedIndex)), true),
            new("newreadtab", L("Neuer Lese-Reiter"), "Ctrl+Shift+T", () => NewReadTabAsync(), true),
            new("closetab", L("Aktuellen Reiter schließen"), "Ctrl+W", () => Sync(CloseActiveTab), true),
            new("tabnext", L("Nächster Reiter"), "Ctrl+Tab", () => Sync(() => CycleTab(false))),
            new("tabprev", L("Voriger Reiter"), "Ctrl+Shift+Tab", () => Sync(() => CycleTab(true))),
            new("areanext", L("Zum nächsten Bereich (Bedienung ohne Maus)"), "F6", () => Sync(() => FocusArea(false)), true),
            new("areaprev", L("Zum vorigen Bereich (Bedienung ohne Maus)"), "Shift+F6", () => Sync(() => FocusArea(true)), true),
            new("loupe", L("Lupe am Mauszeiger ein/aus"), "Ctrl+Space", () => Sync(ToggleHoverLoupe)),
        ];
        // a shortcut of the whole system (it also works from the tray and behind other programs): the combination is chosen here like the others
        if (OperatingSystem.IsWindows()) _keyActions.Add(new("bringforward", L("BibleStudy von überall nach vorn holen (ganz Windows, auch aus dem Infobereich)"), "Ctrl+Alt+B", () => Sync(BringForward), true));
        if (IsMacDesktop) _keyActions = [.. _keyActions.Select(a => a with { Default = BibleStudy.Core.KeyNames.MacDefault(a.Id, a.Default), WhenTyping = BibleStudy.Core.KeyNames.MacWhenTyping(a.Id, a.WhenTyping) })];
        BuildKeysPanel();
        ResetKeysBtn.Click += (_, _) => { _settings.KeyBindings.Clear(); SaveSettings(); BuildKeysPanel(); ApplyHotkey(false); };
        KeysTopBtn.Click += (_, _) => ShowKeysWindow();
    }

    string GestureOf(KeyAction a) => _settings.KeyBindings.TryGetValue(a.Id, out var g) ? g : a.Default;

    static string Pretty(string gesture) => IsMacDesktop ? BibleStudy.Core.KeyNames.PrettyMac(gesture) : gesture.Replace("Ctrl", L("Strg")).Replace("Shift", L("Umschalt")).Replace("Left", "←").Replace("Right", "→").Replace("Home", L("Pos1"))
        .Replace("Plus", "+").Replace("Minus", "−").Replace("D0", "0").Replace("Up", "↑").Replace("Down", "↓").Replace("Space", L("Leertaste"));

    /// <summary>"Ctrl+Shift+K" style text of a key event; null for modifier keys alone.</summary>
    static string? GestureText(KeyEventArgs e)
    {
        var key = e.Key switch
        {
            Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.None => null,
            Key.OemPlus or Key.Add => "Plus", Key.OemMinus or Key.Subtract => "Minus", Key.NumPad0 => "D0",
            var k => k.ToString(),
        };
        if (key is null) return null;
        var m = e.KeyModifiers;
        // on a Mac "Ctrl" is ⌘; its ⌃ key is one of its own (⌃Tab changes tabs) and must not be lost: ⌃K was taken for a plain K
        return (IsMacDesktop && m.HasFlag(KeyModifiers.Control) ? "Control+" : "") + (m.HasFlag(Mods.Ctrl) ? "Ctrl+" : "") + (m.HasFlag(KeyModifiers.Alt) ? "Alt+" : "") + (m.HasFlag(KeyModifiers.Shift) ? "Shift+" : "") + key;
    }

    readonly List<StackPanel> _keyPanels = [];

    /// <summary>Redraws every list of shortcuts that is open (the settings page and the shortcut window).</summary>
    void BuildKeysPanel()
    {
        _keyButtons.Clear();
        _keyPanels.RemoveAll(p => !p.IsAttachedToVisualTree() && p != KeysPanel);
        if (!_keyPanels.Contains(KeysPanel)) _keyPanels.Add(KeysPanel);
        foreach (var panel in _keyPanels) FillKeys(panel);
#if !MOBILE
        if (_macMenu is not null) BuildMacMenus();   // the menu bar of a Mac shows the shortcuts too (made first in InitMac)
#endif
    }

    void FillKeys(StackPanel panel)
    {
        panel.Children.Clear();
        foreach (var a in _keyActions)
        {
            var action = a;
            var b = new Button { Content = Pretty(GestureOf(a)), MinWidth = 150, HorizontalContentAlignment = HorizontalAlignment.Center };
            ToolTip.SetTip(b, L("Klicken, dann die neue Tastenkombination drücken (Esc bricht ab, Entf löscht)"));
            b.Click += (_, _) =>
            {
                _capturing = action.Id; b.Content = L("Taste drücken …"); b.Focus();
                if (action.Id == "bringforward") { _hotkey?.Dispose(); _hotkey = null; }   // the system would take the very combination that is to be recorded
            };
            // clicking somewhere else ends the recording; otherwise the next key typed anywhere (even in a text field) became the new shortcut
            b.LostFocus += (_, _) => { if (_capturing == action.Id) { _capturing = null; b.Content = Pretty(GestureOf(action)); if (action.Id == "bringforward") ApplyHotkey(false); } };
            _keyButtons[a.Id] = b;
            var row = new DockPanel { Margin = new(0, 2) };
            DockPanel.SetDock(b, Dock.Right);
            row.Children.Add(b);
            row.Children.Add(new TextBlock { Text = a.Label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 8, 0) });
            panel.Children.Add(row);
        }
    }

    // ---- keys of the reading tab: a number jumps to that verse, with Ctrl to that chapter, Page up / Page down scroll ------------------------------------------

    readonly BibleStudy.Core.TypedNumber _jumpNumber = new(); string _jumpChapter = "";
    int _jumpCol;   // side by side: the column touched last (see JumpToTypedVerse)

    /// <summary>True when the keys belong to the text: the reading view is shown and nothing that takes keys itself (a text box, a list, an open menu) has the focus.</summary>
    bool ReadingKeysApply(KeyEventArgs e, KeyModifiers with = KeyModifiers.None)
    {
        if (e.KeyModifiers != with || !ReaderHost.IsVisible || Home.IsVisible || _capturing is not null || _curBook == "") return false;
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focused is TextBox or ComboBox or ListBoxItem or ListBox or Slider or MenuItem or TabItem) return false;
        return focused is not Visual v || !v.GetVisualAncestors().Contains(SidePanel);

    }

    static int DigitOf(Key k) => k is >= Key.D0 and <= Key.D9 ? k - Key.D0 : k is >= Key.NumPad0 and <= Key.NumPad9 ? k - Key.NumPad0 : -1;

    /// <summary>Digits typed one after the other make the verse number: 1 jumps to verse 1, a 2 right after it to verse 12, if there is one. After a pause a new number starts.</summary>
    void JumpToTypedVerse(int digit)
    {
        if (_chapterGoing) { _versesWaiting.Add(digit); return; }   // Ctrl+3 and at once 16: the verse belongs to the chapter that is still loading
        // the column touched last shows another passage (side by side, "eigene Stelle"): the number goes to that column, the main text stays where it is
        if (_independent && IsForeign(_jumpCol) && _jumpCol - 1 < _colBoxes.Count && _jumpCol < _colScrolls.Count)
        {
            var boxes = _colBoxes[_jumpCol - 1];
            if (boxes.Count == 0) return;
            var key = $"col{_jumpCol} {_colPassage.ElementAtOrDefault(_jumpCol)}";
            if (key != _jumpChapter) { _jumpChapter = key; _jumpNumber.Reset(); }
            var max = boxes.Keys.Max();
            if (_jumpNumber.Type(digit, Environment.TickCount64, x => x >= 1 && x <= max && boxes.ContainsKey(x)) is not int v) return;
            var scroll = _colScrolls[_jumpCol];
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (boxes.TryGetValue(v, out var box) && scroll.Content is Control content && box.TranslatePoint(new Point(0, 0), content) is { } q)
                    scroll.Offset = new Vector(0, Math.Max(0, q.Y - 40));
            }, Avalonia.Threading.DispatcherPriority.Background);
            StatusText.Text = L("Vers {0}", v);
            _jumpNumber.Finished(Environment.TickCount64);
            return;
        }
        // (columns that scroll on their own: the main text can lack a verse, or the whole chapter, that another column has)
        var numbers = _verseBoxes.Keys.Concat(_colBoxes.Where((_, k) => !IsForeign(k + 1)).SelectMany(b => b.Keys)).ToHashSet();
        if (numbers.Count == 0) return;
        var last = numbers.Max();
        var chapter = _curBook + " " + _curChapter;
        if (chapter != _jumpChapter) { _jumpChapter = chapter; _jumpNumber.Reset(); }
        if (_jumpNumber.Type(digit, Environment.TickCount64, x => x >= 1 && x <= last && numbers.Contains(x)) is not int n) return;
        _typedJumps++;
        SelectVerse(n); ScrollToVerse(n);
        StatusText.Text = L("Vers {0}", n);
        _jumpNumber.Finished(Environment.TickCount64);
    }

    readonly BibleStudy.Core.TypedNumber _chapterNumber = new(); string _chapterNumberIn = "";
    (string Book, int Chapter, int Col)? _typedChapter;   // typed, but Ctrl is still down: more digits may follow
    int _typedChapterRun, _chapterGoingRun; bool _chapterGoing;
    readonly List<int> _versesWaiting = [];

    /// <summary>
    /// Ctrl and digits: the chapter of that number in the open book. It opens when Ctrl is let go, so that 119 does not load the chapters 1 and 11 on the way;
    /// at once when no further digit fits, and after a pause. False when the key is not for this (Ctrl+0 alone stays "reset the font size").
    /// </summary>
    bool TypeChapter(int digit)
    {
        // as with the verses: the column touched last goes on its own when it shows another passage
        var col = _independent && IsForeign(_jumpCol) && _jumpCol <= ShownExtras.Count ? _jumpCol : 0;
        var bookId = col > 0 && ShownExtras[col - 1].Own is { } own ? own.Book : _curBook;
        if (_books.FirstOrDefault(b => b.Id == bookId) is not { } book) return false;
        var place = $"{col} {bookId}";
        if (place != _chapterNumberIn) { _chapterNumberIn = place; _chapterNumber.Reset(); }
        if (digit == 0 && !_chapterNumber.IsOpen(Environment.TickCount64)) return false;
        if (_chapterNumber.Type(digit, Environment.TickCount64, x => x >= 1 && x <= book.NumberOfChapters) is not int n) { _typedChapter = null; return true; }
        _typedChapter = (bookId, n, col);
        StatusText.Text = L("Kapitel {0}", n);
        var run = ++_typedChapterRun;
        if (n * 10 > book.NumberOfChapters) _ = GoToTypedChapterAsync();
        else Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (run == _typedChapterRun) _ = GoToTypedChapterAsync(); }, TimeSpan.FromMilliseconds(BibleStudy.Core.TypedNumber.ResetAfterMs));
        return true;
    }

    void OnChapterKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LWin or Key.RWin) _ = GoToTypedChapterAsync();
    }

    async Task GoToTypedChapterAsync()
    {
        if (_typedChapter is not { } to) return;
        _typedChapter = null;
        if (!ReaderHost.IsVisible || Home.IsVisible) return;   // gone somewhere else meanwhile
        var run = ++_chapterGoingRun;   // counted here, not while typing: a number that leads nowhere must not leave _chapterGoing on
        _chapterGoing = true; _versesWaiting.Clear();
        try
        {
            if (to.Col == 0) { if (to.Book == _curBook) await GoToAsync(to.Book, to.Chapter); }
            else if (to.Col <= ShownExtras.Count && ShownExtras[to.Col - 1] is { Own: { } own } column && own.Book == to.Book)
            {
                column.Own = (to.Book, to.Chapter);
                await RedrawChapterAsync();
                _jumpCol = to.Col;   // (drawing again forgets the column)
                if (to.Col < _colScrolls.Count) _colScrolls[to.Col].Offset = default;
            }
        }
        finally
        {
            if (run == _chapterGoingRun)
            {
                _chapterGoing = false;
                _chapterNumber.Finished(Environment.TickCount64);
                foreach (var digit in _versesWaiting) JumpToTypedVerse(digit);
                _versesWaiting.Clear();
            }
        }
    }

    void PageScroll(int direction)
    {
        void By(ScrollViewer s) => s.Offset = new Vector(s.Offset.X, Math.Clamp(s.Offset.Y + direction * Math.Max(40, s.Viewport.Height * 0.9), 0, Math.Max(0, s.Extent.Height - s.Viewport.Height)));
        if (_independent) { for (var j = 0; j < _colScrolls.Count; j++) if (!IsForeign(j)) By(_colScrolls[j]); }
        else By(ReaderScroll);
    }

    async void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (HandlePresentKeys(e) || HandleVerseKeys(e)) return;
        if (!e.Handled && ReadingKeysApply(e))
        {
            if (DigitOf(e.Key) is >= 0 and var digit) { e.Handled = true; JumpToTypedVerse(digit); return; }
            if (e.Key is Key.PageDown or Key.PageUp) { e.Handled = true; PageScroll(e.Key == Key.PageDown ? 1 : -1); return; }
        }
        var gesture = GestureText(e);
        if (gesture is null) return;
        // Ctrl and a number: that chapter (a shortcut the user has put on such a key goes first; the 0 inside a number is part of it)
        if (!e.Handled && DigitOf(e.Key) is >= 0 and var figure && ReadingKeysApply(e, Mods.Ctrl) && (figure == 0 || _keyActions.All(a => GestureOf(a) != gesture)) && TypeChapter(figure)) { e.Handled = true; return; }

        if (_capturing is { } id)   // recording a new binding
        {
            e.Handled = true;
            var action = _keyActions.First(a => a.Id == id);
            _capturing = null;
            if (e.Key == Key.Escape) { BuildKeysPanel(); if (id == "bringforward") ApplyHotkey(false); return; }
            if (e.Key == Key.Delete) _settings.KeyBindings[id] = "";
            else
            {
                // a combination can only belong to one action: take it away from the previous owner
                foreach (var other in _keyActions.Where(o => o.Id != id && GestureOf(o) == gesture)) _settings.KeyBindings[other.Id] = "";
                _settings.KeyBindings[id] = gesture;
            }
            if (_settings.KeyBindings.TryGetValue(id, out var g) && g == action.Default) _settings.KeyBindings.Remove(id);
            SaveSettings(); BuildKeysPanel(); if (id == "bringforward") ApplyHotkey(true);
            return;
        }

        // writing a document: Ctrl+B (bold), Ctrl+I (italic), Ctrl+S, Ctrl+E belong to the editor, not to the program
        if (DocBodyBox.IsFocused && DocEditorGestures.Contains(gesture)) return;

        var typing = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox;
        var hit = _keyActions.FirstOrDefault(a => GestureOf(a) == gesture && GestureOf(a).Length > 0);
        if (hit is null || (typing && !hit.WhenTyping)) return;
        e.Handled = true;
        await hit.Run();
    }

    Window? _keysWindow;

    /// <summary>All keyboard shortcuts in a window of their own (from the keyboard symbol in the top bar): look them up and change them.</summary>
    void ShowKeysWindow()
    {
        if (_keysWindow is not null) { _keysWindow.Activate(); return; }
        var panel = new StackPanel { Spacing = 0 };
        var reset = new Button { Content = L("Alle auf Standard zurücksetzen"), Margin = new(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        reset.Click += (_, _) => { _settings.KeyBindings.Clear(); SaveSettings(); BuildKeysPanel(); ApplyHotkey(false); };
        var content = new StackPanel
        {
            Margin = new(22, 18),
            Children =
            {
                new TextBlock { Text = L("Tastenkürzel"), FontSize = 20, FontWeight = FontWeight.SemiBold, Margin = new(0, 0, 0, 4) },
                new TextBlock { Text = L("Klicke auf ein Kürzel, drücke dann die neue Tastenkombination (Esc bricht ab, Entf löscht)."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 10) },
                panel, reset,
            },
        };
        var win = new Window
        {
            Title = L("BibleStudy – {0}", L("Tastenkürzel")), Width = 560, Height = 640, MinWidth = 380, MinHeight = 300, Background = Res("BsSurface"), Icon = Icon,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new ScrollViewer { Content = content },
        };
        // the window is its own top level: keys pressed there while recording a shortcut go to the same logic as in the main window
        win.AddHandler(KeyDownEvent, (object? s, KeyEventArgs e) => { if (_capturing is not null) OnShortcut(s, e); }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        win.Closed += (_, _) => { _keysWindow = null; _capturing = null; _keyPanels.Remove(panel); };
        _keysWindow = win;
        _keyPanels.Add(panel);
        FillKeys(panel);
        win.Show(this);
    }
}
