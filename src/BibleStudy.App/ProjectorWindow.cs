using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>An entry of the overview of the slides: a verse of the chapter, or a slide put aside. Pick(true): together with the ones shown now.</summary>
public sealed record ShowCard(string Label, string Text, bool Current, Action<bool> Pick);

/// <summary>
/// What the listeners see: the slide (see <see cref="SlideView"/>) large on a second screen (a projector or a TV), whatever the program looks
/// like; the program's own window stays as it is.
/// Keys, as in other programs for presentations: arrows, space and Page up/down go on or back, a number and Enter goes to that verse, B or "."
/// makes the screen black, W white, G shows the overview, Ctrl+L the red point, Ctrl+P the pen, Ctrl+I the marker, Ctrl+A the arrow, E wipes the
/// drawing away, + and − change the size, L the ground, F11 or a double click switches full screen, Esc ends. The mouse (or a tap) brings up a
/// small bar with the same; a swipe goes on or back.
/// </summary>
public sealed class ProjectorWindow : Window
{
    public enum Cover { None, Black, White }

    readonly SlideView _view;
    readonly Border _cover = new() { IsVisible = false };
    readonly Border _bar;
    readonly StackPanel _inks = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 2, IsVisible = false };
    readonly DispatcherTimer _barTimer = new() { Interval = TimeSpan.FromSeconds(2.6) };
    readonly List<(Button Button, ShowBoard.Tool Tool)> _tools = [];
    readonly Panel _root;
    Control? _overview;
    Point? _down;
    string _typed = "";

    public ShowBoard Board { get; }

    /// <summary>On (+1) or back (−1), asked for with the keys, the bar or a swipe.</summary>
    public event Action<int>? Step;
    /// <summary>A verse number was typed.</summary>
    public event Action<int>? GoVerse;
    /// <summary>The ground, the size or the cover was changed here.</summary>
    public event Action? LookChanged;
    /// <summary>The verses of the chapter so many chapters away from the one shown, for the overview.</summary>
    public Func<int, Task<(string Title, IReadOnlyList<ShowCard> Cards)>>? Overview { get; set; }

    public Cover Covered { get; private set; }
    public bool IsBlack => Covered == Cover.Black;
    public Slide? Shown => _view.Current;
    public string ShownTitle => Shown is { Qr: null } s ? s.Title : "";
    public string ShownText => Shown is { Qr: null } s ? s.Text : "";
    public bool ShowsQr => Shown?.Qr is not null;
    /// <summary>The shape of the screen, width by height.</summary>
    public double Aspect => _view.Bounds is { Width: > 0, Height: > 0 } b ? b.Width / b.Height : 16 / 9.0;

    public ProjectorWindow(FontFamily font, ShowBoard board)
    {
        Board = board;
        Title = "BibleStudy – Beamer";
        Width = 1100; Height = 680; MinWidth = 320; MinHeight = 240;
        Background = new SolidColorBrush(Color.Parse("#0E0D0B"));
        _view = new SlideView(font, board);
        _bar = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(8, 0, 8, 26), Padding = new(8, 6), CornerRadius = new(26),
            Background = new SolidColorBrush(Color.FromArgb(0xD8, 24, 26, 32)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), BorderThickness = new(1), Opacity = 0, IsHitTestVisible = false,
        };
        BuildBar();
        Content = _root = new Panel { Background = Brushes.Transparent, Children = { _view, _cover, _bar } };
        SizeChanged += (_, _) => LookChanged?.Invoke();   // (the small picture of the speaker takes the shape of the screen)
        board.ToolChanged += ToolChanged;
        KeyDown += (_, e) => { if (HandleKey(e)) e.Handled = true; };
        DoubleTapped += (_, e) => { if (Board.Mode == ShowBoard.Tool.Arrow && _overview is null && e.Source is Visual v && !OnBar(v)) ToggleFullScreen(); };
        PointerMoved += (_, e) =>
        {
            // while one draws or points, the bar comes only near the lower edge
            if (e.Pointer.Type == PointerType.Mouse && (Board.Mode == ShowBoard.Tool.Arrow || e.GetPosition(this).Y > Bounds.Height - 120)) ShowBar();
        };
        PointerPressed += (_, e) => _down = _overview is not null || Board.Draws || e.Source is Visual v && OnBar(v) ? null : e.GetPosition(this);
        PointerReleased += (_, e) =>
        {
            if (_down is not { } from) return;
            _down = null;
            var d = e.GetPosition(this) - from;
            if (Board.Mode == ShowBoard.Tool.Arrow && Math.Abs(d.X) > 60 && Math.Abs(d.X) > 1.5 * Math.Abs(d.Y)) Step?.Invoke(d.X < 0 ? 1 : -1);
            else if (e.Pointer.Type != PointerType.Mouse && Math.Abs(d.X) < 12 && Math.Abs(d.Y) < 12) ToggleBar();
        };
        _barTimer.Tick += (_, _) => { if (!_bar.IsPointerOver && !(AppPlatform.IsMobile && Board.Mode != ShowBoard.Tool.Arrow)) HideBar(); };
        Closed += (_, _) => { _barTimer.Stop(); board.ToolChanged -= ToolChanged; };
    }

    // ---- the keys ---------------------------------------------------------------------------------------------------------

    /// <summary>The keys of the presentation; the speaker's view uses the same ones.</summary>
    public bool HandleKey(KeyEventArgs e)
    {
        var mods = e.KeyModifiers & ~KeyModifiers.Shift;
        if (mods is KeyModifiers.Control or KeyModifiers.Meta)
        {
            switch (e.Key)
            {
                case Key.L: Use(ShowBoard.Tool.Laser); return true;
                case Key.P: Use(ShowBoard.Tool.Pen); return true;
                case Key.I: Use(ShowBoard.Tool.Marker); return true;
                case Key.A: Board.Mode = ShowBoard.Tool.Arrow; return true;
                case Key.Z: Board.Undo(); return true;
                default: return false;
            }
        }
        if (mods != KeyModifiers.None) return false;
        var digit = e.Key is >= Key.D0 and <= Key.D9 ? e.Key - Key.D0 : e.Key is >= Key.NumPad0 and <= Key.NumPad9 ? e.Key - Key.NumPad0 : -1;
        if (digit >= 0) { if (_typed.Length < 3) _typed += digit; return true; }
        var typed = _typed; _typed = "";
        switch (e.Key)
        {
            case Key.Escape:
                if (_overview is not null) CloseOverview();
                else if (Board.Mode != ShowBoard.Tool.Arrow) Board.Mode = ShowBoard.Tool.Arrow;
                else if (WindowState == WindowState.FullScreen && OnlyScreen) WindowState = WindowState.Normal;   // back to the program: with one screen it lies behind
                else Close();
                return true;
            case Key.Enter when int.TryParse(typed, out var verse) && verse > 0: GoVerse?.Invoke(verse); return true;
            case Key.Right or Key.Down or Key.Space or Key.PageDown or Key.Enter or Key.N: GoOn(1); return true;
            case Key.Left or Key.Up or Key.PageUp or Key.Back: GoOn(-1); return true;
            case Key.B or Key.OemPeriod or Key.Decimal: Hide(Cover.Black); return true;
            case Key.W or Key.OemComma: Hide(Cover.White); return true;
            case Key.G: ToggleOverview(); return true;
            case Key.E: Board.Clear(); return true;
            case Key.F11 or Key.F: ToggleFullScreen(); return true;
            case Key.L: NextGround(); return true;
            case Key.OemPlus or Key.Add: Resize(1); return true;
            case Key.OemMinus or Key.Subtract: Resize(-1); return true;
            default: return false;
        }
    }

    /// <summary>A step; from a black or white screen the first one only brings the slide back, as people know it.</summary>
    public void GoOn(int dir)
    {
        if (Covered != Cover.None) { Hide(Covered); return; }
        Step?.Invoke(dir);
    }

    /// <summary>Takes a tool, or puts it down when it is in the hand already.</summary>
    public void Use(ShowBoard.Tool tool) => Board.Mode = Board.Mode == tool ? ShowBoard.Tool.Arrow : tool;

    void ToolChanged()
    {
        foreach (var (b, tool) in _tools) b.Background = Board.Mode == tool ? new SolidColorBrush(Color.FromArgb(0x55, 255, 255, 255)) : Brushes.Transparent;
        _inks.IsVisible = Board.Mode is ShowBoard.Tool.Pen or ShowBoard.Tool.Marker;
        foreach (var c in _inks.Children.OfType<Button>()) if (c.Content is Border ring) ring.BorderBrush = c.Tag is Color ink && ink == Board.Ink ? Brushes.White : Brushes.Transparent;
        if (Board.Mode != ShowBoard.Tool.Arrow) Cursor = Cursor.Default;
    }

    // ---- the slide --------------------------------------------------------------------------------------------------------

    public SlideView.Ground Look { get => _view.Look; set { if (_view.Look == value) return; _view.Look = value; LookChanged?.Invoke(); } }
    public double LetterSize { get => _view.LetterSize; set { _view.LetterSize = value; LookChanged?.Invoke(); } }
    public void NextGround() => Look = (SlideView.Ground)(((int)Look + 1) % 3);
    public void Resize(int by) => LetterSize = Math.Round(LetterSize + by * 0.1, 2);

    /// <summary>Shows a slide. <paramref name="keepCover"/>: a black screen stays black (the speaker looks something up meanwhile).</summary>
    public void Show(Slide slide, int dir = 0, bool keepCover = false)
    {
        if (!keepCover && Covered != Cover.None) Hide(Covered);
        Board.Turn(slide.Key);
        _view.Show(slide, dir);
    }

    /// <summary>A black or white screen (to talk without the text); the same again brings the slide back.</summary>
    public void Hide(Cover cover)
    {
        var on = Covered != cover && cover != Cover.None;
        Covered = on ? cover : Cover.None;
        if (on)
        {
            _cover.Background = cover == Cover.Black ? Brushes.Black : Brushes.White;
            var fade = !_cover.IsVisible && Motion.Enabled();
            _cover.Transitions = null; _cover.Opacity = fade ? 0 : 1; _cover.IsVisible = true;
            if (fade) { _cover.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = Motion.D(350) }]; Dispatcher.UIThread.Post(() => _cover.Opacity = 1, DispatcherPriority.Background); }
        }
        else _cover.IsVisible = false;
        LookChanged?.Invoke();
    }

    // ---- the screens ------------------------------------------------------------------------------------------------------

    public void ToggleFullScreen() => WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;

    bool OnlyScreen => (Screens?.All.Count ?? 1) <= 1;

    /// <summary>Opens on the other screen in full screen when there is one; with only one screen as a window that can be dragged to the projector.</summary>
    public void OpenBeside(Window owner)
    {
#if MOBILE
        Show(owner);
#else
        var other = OtherScreen(owner);
        WindowStartupLocation = other is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.Manual;
        if (other is not null) Position = other.WorkingArea.Position + new PixelPoint(40, 40);
        Show();
        if (other is not null)
        {
            WindowState = WindowState.FullScreen;
            owner.Activate();   // the speaker goes on working in the program
        }
        // a projector plugged in later is used at once; pulled out, the picture must not cover the speaker's own screen
        void ScreensChanged(object? s, EventArgs e) => Dispatcher.UIThread.Post(() =>
        {
            if (!IsVisible) return;
            if (OnlyScreen) { if (WindowState == WindowState.FullScreen) WindowState = WindowState.Normal; }
            else if (WindowState != WindowState.FullScreen && OtherScreen(owner) is { } screen) { MoveTo(screen); owner.Activate(); }
        }, DispatcherPriority.Background);
        Screens.Changed += ScreensChanged;
        Closed += (_, _) => Screens.Changed -= ScreensChanged;
#endif
    }

#if !MOBILE
    static Screen? OtherScreen(Window owner)
    {
        var mine = owner.Screens.ScreenFromWindow(owner);
        return owner.Screens.All.FirstOrDefault(s => mine is null || !s.Bounds.Equals(mine.Bounds));
    }

    void MoveTo(Screen screen)
    {
        WindowState = WindowState.Normal;
        Position = screen.WorkingArea.Position + new PixelPoint(40, 40);
        WindowState = WindowState.FullScreen;
    }

    /// <summary>To the next screen (the picture came up on the wrong one). False: there is only one.</summary>
    public bool NextScreen()
    {
        var all = Screens.All;
        if (all.Count < 2) return false;
        var mine = Screens.ScreenFromWindow(this);
        var at = Enumerable.Range(0, all.Count).FirstOrDefault(i => mine is not null && all[i].Bounds.Equals(mine.Bounds));
        MoveTo(all[(at + 1) % all.Count]);
        return true;
    }
#endif

    // ---- the overview -----------------------------------------------------------------------------------------------------

    public void ToggleOverview() { if (_overview is not null) CloseOverview(); else _ = OpenOverviewAsync(0); }

    void CloseOverview() { if (_overview is null) return; _root.Children.Remove(_overview); _overview = null; }

    bool _several;

    /// <summary>All verses of the chapter to jump to; with "several" on, every tap adds a verse to the slide or takes it away.</summary>
    async Task OpenOverviewAsync(int chapter, Vector scrolled = default)
    {
        if (Overview is not { } ask) return;
        var (title, cards) = await ask(chapter);
        if (cards.Count == 0 && _overview is null) return;
        CloseOverview();
        Button Round(string path, string tip, Action act)
        {
            var b = new Button { Classes = { "tool" }, Width = 44, Height = 44, Content = new Icon { Data = Geometry.Parse(path), IconSize = 18 } };
            ToolTip.SetTip(b, tip); Avalonia.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => act();
            return b;
        }
        var back = Round("M15 18l-6-6 6-6", L("Voriges Kapitel"), () => _ = OpenOverviewAsync(chapter - 1));
        var on = Round("M9 18l6-6-6-6", L("Nächstes Kapitel"), () => _ = OpenOverviewAsync(chapter + 1));
        var close = Round("M6 6l12 12 M18 6L6 18", L("Schließen"), CloseOverview);
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { back, new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }, on } };
        var several = new ToggleButton { Classes = { "pillbtn" }, Content = L("Mehrere"), IsChecked = _several, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 4, 0) };
        ToolTip.SetTip(several, L("Mehrere Verse zusammen zeigen: jedes Tippen nimmt einen Vers dazu oder weg"));
        several.IsCheckedChanged += (_, _) => _several = several.IsChecked == true;
        DockPanel.SetDock(close, Dock.Right); DockPanel.SetDock(several, Dock.Right);
        var top = new DockPanel { Margin = new(8, 6), Children = { close, several, head } };
        DockPanel.SetDock(top, Dock.Top);
        var list = new StackPanel { Spacing = 2, Margin = new(8, 0, 8, 12) };
        var scroll = new ScrollViewer { Content = list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        foreach (var c in cards)
        {
            var number = new TextBlock { Text = c.Label, FontWeight = FontWeight.SemiBold, Width = 38, TextAlignment = TextAlignment.Right };
            var text = new TextBlock { Text = c.Text, TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis };
            DockPanel.SetDock(number, Dock.Left);
            var row = new Button { Classes = { "listrow" }, MinHeight = 44, Content = new DockPanel { HorizontalSpacing = 12, Children = { number, text } } };
            if (c.Current) row.Bind(BackgroundProperty, row.GetResourceObservable("BsAccentSoft"));
            row.Click += async (_, _) =>
            {
                c.Pick(_several);
                if (!_several) { CloseOverview(); return; }
                await Task.Delay(120);
                if (_overview is not null) await OpenOverviewAsync(chapter, scroll.Offset);
            };
            list.Children.Add(row);
            if (c.Current && scrolled == default) row.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => row.BringIntoView(), DispatcherPriority.Background);
        }
        var sheet = new Border { CornerRadius = new(18), ClipToBounds = true, MaxWidth = 760, Margin = new(16, 24), Child = new DockPanel { Children = { top, scroll } } };
        sheet.Bind(Border.BackgroundProperty, sheet.GetResourceObservable("BsSurface"));
        var veil = new Border { Background = new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)) };
        veil.PointerPressed += (_, e) => { e.Handled = true; CloseOverview(); };
        _overview = new ThemeVariantScope { RequestedThemeVariant = Look == SlideView.Ground.Paper ? ThemeVariant.Light : ThemeVariant.Dark, Child = new Panel { Children = { veil, sheet } } };
        _root.Children.Add(_overview);
        HideBar();
        if (scrolled != default) Dispatcher.UIThread.Post(() => scroll.Offset = scrolled, DispatcherPriority.Background);
    }

    // ---- the bar ----------------------------------------------------------------------------------------------------------

    bool OnBar(Visual v) => v == _bar || _bar.IsVisualAncestorOf(v);

    internal const string IcoLaser = "M12 9a3 3 0 1 0 0 6a3 3 0 1 0 0-6z M12 2v3 M12 19v3 M2 12h3 M19 12h3", IcoPen = "M12 20h9 M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z",
        IcoMarker = "M9 11l-6 6v3h9l3-3 M22 12l-4.6 4.6a2 2 0 0 1-2.8 0l-5.2-5.2a2 2 0 0 1 0-2.8L14 4", IcoEraser = "M20 20H8l-5-5a2 2 0 0 1 0-2.8L12.2 3a2 2 0 0 1 2.8 0l5.5 5.5a2 2 0 0 1 0 2.8L12 20 M7.5 8l8 8",
        IcoWipe = "M3 6h18 M8 6V4h8v2 M6 6l1 15h10l1-15", IcoBlack = "M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9z", IcoGround = "M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M3 17l5-6 4 4 3-3 6 6",
        IcoAll = "M3 3h7v7H3z M14 3h7v7h-7z M14 14h7v7h-7z M3 14h7v7H3z", IcoFull = "M8 3H3v5 M16 3h5v5 M8 21H3v-5 M16 21h5v-5";

    void BuildBar()
    {
        var row = new WrapPanel { ItemSpacing = 2, LineSpacing = 2, HorizontalAlignment = HorizontalAlignment.Center };
        Button B(object content, string tip, Action act)
        {
            var b = new Button { Width = 42, Height = 40, Padding = new(0), CornerRadius = new(20), Background = Brushes.Transparent, BorderThickness = new(0), Foreground = Brushes.WhiteSmoke, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Focusable = false,
                Content = content is string path ? new Icon { Data = Geometry.Parse(path), IconSize = 18 } : content };
            b.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(Color.FromArgb(0x33, 255, 255, 255)); b.Resources["ButtonForegroundPointerOver"] = Brushes.White;
            b.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(Color.FromArgb(0x4C, 255, 255, 255)); b.Resources["ButtonForegroundPressed"] = Brushes.White;
            ToolTip.SetTip(b, tip); Avalonia.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => { act(); if (_overview is null) ShowBar(); };
            return b;
        }
        void T(string path, string tip, ShowBoard.Tool tool) { var b = B(path, tip, () => Use(tool)); _tools.Add((b, tool)); row.Children.Add(b); }
        row.Children.Add(B("M15 18l-6-6 6-6", L("Zurück"), () => GoOn(-1)));
        row.Children.Add(B("M9 18l6-6-6-6", L("Weiter"), () => GoOn(1)));
        row.Children.Add(B(IcoAll, L("Alle Verse des Kapitels: einen anderen oder mehrere zeigen"), ToggleOverview));
        T(IcoLaser, L("Zeiger: ein roter Punkt"), ShowBoard.Tool.Laser);
        T(IcoPen, L("Stift"), ShowBoard.Tool.Pen);
        T(IcoMarker, L("Textmarker"), ShowBoard.Tool.Marker);
        T(IcoEraser, L("Radierer: nimmt ganze Striche weg"), ShowBoard.Tool.Eraser);
        row.Children.Add(B(new TextBlock { Text = "A−", FontSize = 14 }, L("Schrift kleiner"), () => Resize(-1)));
        row.Children.Add(B(new TextBlock { Text = "A+", FontSize = 17 }, L("Schrift größer"), () => Resize(1)));
        row.Children.Add(B(IcoGround, L("Hintergrund wechseln: Landschaft, Nacht, Papier"), NextGround));
        row.Children.Add(B(IcoBlack, L("Schwarz an/aus"), () => Hide(Cover.Black)));
        if (!AppPlatform.IsMobile) row.Children.Add(B(IcoFull, L("Vollbild an/aus"), ToggleFullScreen));
        if (!AppPlatform.IsMobile) row.Children.Add(B("M6 6l12 12 M18 6L6 18", L("Beamer-Ansicht schließen"), Close));   // (a phone has its arrow back at the top)
        foreach (var ink in ShowBoard.Inks)
        {
            var b = B(new Border { Width = 26, Height = 26, CornerRadius = new(13), BorderThickness = new(2), Padding = new(3), Child = new Border { CornerRadius = new(9), Background = new SolidColorBrush(ink) } }, L("Farbe"), () => Board.Ink = ink);
            b.Tag = ink; _inks.Children.Add(b);
        }
        _bar.Child = new StackPanel { Children = { _inks, row } };
        _bar.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = Motion.D(180) }];
        ToolChanged();
    }

    void ToggleBar() { if (_bar.IsHitTestVisible) HideBar(); else ShowBar(); }

    void ShowBar()
    {
        if (_overview is not null) return;
        _bar.Opacity = 1; _bar.IsHitTestVisible = true;
        Cursor = Cursor.Default;
        _barTimer.Stop(); _barTimer.Start();
    }

    void HideBar()
    {
        _barTimer.Stop();
        _bar.Opacity = 0; _bar.IsHitTestVisible = false;
        if (WindowState == WindowState.FullScreen && _overview is null) Cursor = new Cursor(StandardCursorType.None);   // no arrow over the verse
    }
}
