using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The program on a phone (Android, a screen narrower than <see cref="PhoneWidth"/>): the same program, arranged for a narrow screen.
/// The top bar has two rows (above: back, home, "go to", the "…" menu and the side panel; below: translation, book and chapter); the side
/// panel (search, marks, notes, the tools) lies over the whole screen instead of beside the text, and goes away when a passage or a tool is
/// opened from it, or with the back key. A tablet held across keeps the desktop arrangement.
/// </summary>
public partial class MainWindow
{
    const double PhoneWidth = 700;
    bool _phone;

    /// <summary>True while the program is shown in the arrangement for a phone.</summary>
    bool IsPhone => _phone;

    void InitPhone()
    {
        // the work tabs scroll sideways on a computer too: with many of them the last one and the "+" ran off the right edge
        if (!AppPlatform.IsMobile && TabBar.Child == TabStrip) { TabBar.Child = null; TabBar.Child = MakeTabScroller(); }
        if (!AppPlatform.IsMobile) return;
        MinWidth = MinHeight = 0;   // the smallest desktop window (850 wide) is wider than a phone
        // a phone has no window to minimize, maximize or close
        MinBtn.IsVisible = MaxBtn.IsVisible = CloseBtn.IsVisible = false;
        WrapDocumentBar();
        KeysTopBtn.IsVisible = LayoutTopBtn.IsVisible = false;   // no keyboard, no windows to arrange
        // what needs a computer: the Windows start menu, a Syncthing folder, opening a folder in the file manager
        StartMenuBtn.IsVisible = StartMenuInfo.IsVisible = BackupSyncBtn.IsVisible = SourcesCacheBtn.IsVisible = false;
        if (OperatingSystem.IsIOS()) RestartBtn.IsVisible = false;   // an iPhone app cannot start itself again
        if (BibleStudy.Core.AppPaths.IsPortable) RemoveAppBtn.IsVisible = false;   // the portable folder of a PC (only the PC trial of the phone layout has one)
        // the list of sections beside the settings is longer than a low screen: it scrolls on its own
        if (SettingsScroll.Parent is Grid sg && sg.Children.FirstOrDefault(c => Grid.GetColumn(c) == 1) is Control toc and not ScrollViewer)
        {
            sg.Children.Remove(toc);
            var sv = new ScrollViewer { Content = toc, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
            Grid.SetColumn(sv, 1);
            sg.Children.Add(sv);
            // also in a narrow area of the split view the list would only take the room of the settings
            sg.SizeChanged += (_, _) => sv.IsVisible = sg.Bounds.Width >= 520 && !_phone;
        }
        SizeChanged += (_, _) => ApplyPhoneLayout();
        GuardHolding();
        InitTouch();
#if MOBILE
        BackHandler = OnPhoneBack;
#endif
        ApplyPhoneLayout();
    }


    Point _holdFrom;
    bool _holdMoved;
    long _holdDown, _holdScrolled;

    /// <summary>
    /// Holding a finger opens the menu of what is under it (Avalonia's Holding gesture). Avalonia measures the finger against the element it
    /// went down on, and a list that scrolls carries that element along with the finger: so a menu (or a choice) came up in the middle of a
    /// scroll and the app felt as if it acted on its own. Here the finger is measured against the window, and any scroll since it went down
    /// counts too; then the hold is not a hold and nothing opens.
    /// </summary>
    void GuardHolding()
    {
        AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs e) =>
        {
            if (e.Pointer.Type != PointerType.Touch) return;
            _holdFrom = e.GetPosition(this); _holdMoved = false; _holdDown = Environment.TickCount64;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, (object? _, PointerEventArgs e) =>
        {
            if (e.Pointer.Type != PointerType.Touch || _holdMoved) return;
            var p = e.GetPosition(this);
            if (Math.Abs(p.X - _holdFrom.X) > 10 || Math.Abs(p.Y - _holdFrom.Y) > 10) _holdMoved = true;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(ScrollViewer.ScrollChangedEvent, (object? _, ScrollChangedEventArgs e) =>
        {
            if (Math.Abs(e.OffsetDelta.Y) + Math.Abs(e.OffsetDelta.X) > 0.5) _holdScrolled = Environment.TickCount64;
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(HoldingEvent, (object? _, HoldingRoutedEventArgs e) =>
        {
            if (e.PointerType != PointerType.Touch || e.HoldingState != HoldingState.Started) return;
            if (_holdMoved || _holdScrolled >= _holdDown) e.Handled = true;   // handled: Avalonia does not open the menu
        }, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>Rows of buttons that are made for a wide window (the editor of a document) wrap onto a second line instead of being cut off.</summary>
    void WrapDocumentBar()
    {
        if (DocSaveBtn.Parent is not DockPanel dock || dock.Parent is not Grid grid) return;
        var kids = dock.Children.ToList();
        dock.Children.Clear();
        var wrap = new WrapPanel { Margin = dock.Margin };
        foreach (var k in Enumerable.Reverse(kids)) { k.Margin = new Thickness(0, 0, 6, 6); wrap.Children.Add(k); }
        Grid.SetRow(wrap, Grid.GetRow(dock));
        grid.Children.Remove(dock);
        grid.Children.Add(wrap);
    }


    void ApplyPhoneLayout()
    {
        if (!AppPlatform.IsMobile || Bounds.Width <= 0) return;
        var phone = Bounds.Width < PhoneWidth || Bounds.Height < 500;   // a phone held across is as low as a phone is narrow
        var pickers = (Control)BookBtn.Parent!.Parent!.Parent!;   // the row with the language, translation, book and chapter
        if (phone != _phone)
        {
            _phone = phone;
            if (TopGrid.RowDefinitions.Count == 0) TopGrid.RowDefinitions = new RowDefinitions("Auto,Auto");
            Grid.SetRow(pickers, phone ? 1 : 0);
            Grid.SetColumn(pickers, phone ? 0 : 2);
            Grid.SetColumnSpan(pickers, phone ? 6 : 1);
            pickers.Margin = phone ? new Thickness(0, 6, 0, 2) : default;
            pickers.HorizontalAlignment = phone ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
            TopBar.Height = phone ? double.NaN : 60;   // (ApplyCompact sets it for every size)
            TopBar.Padding = phone ? new Thickness(6, 4, 6, 4) : DesktopTopPadding();   // (a Mac: room for its window buttons at the left)
            // the pickers as wide as their text: on a phone the fixed widths of the desktop do not fit side by side
            LangBtn.MinWidth = phone ? 0 : 84; TransBtn.MinWidth = phone ? 0 : 110; BookBtn.MinWidth = phone ? 0 : 100; ChapterBtn.MinWidth = phone ? 0 : 64;
            ((Control)LogoImage.Parent!).IsVisible = !phone;
            ForwardBtn.IsVisible = !phone;
            SideSplitter.IsVisible = !phone && SidePanel.IsVisible;
            // the panel lies over the text and the tools: always on top, and what is below it never draws over it
            SidePanel.ZIndex = phone ? 10 : 0;
            SidePanel.BorderThickness = phone ? default : new Thickness(1, 0, 0, 0);   // the line beside the panel of a desktop: on a phone it is the left edge of the screen
            FitExplorerToScreen();
            ApplyPhoneLists(phone);
            // the work tabs: on a phone they do not fit side by side, the row scrolls sideways with the finger
            if (phone && TabBar.Child == TabStrip)
            {
                TabBar.Child = null;
                TabBar.Child = MakeTabScroller();
            }
            TabBar.Padding = phone ? new Thickness(6, 4, 6, 0) : new Thickness(16, 6, 16, 0);
            // the settings: the list of sections on the right takes half of a phone; the sections are folded and found by scrolling
            if (SettingsScroll.Parent is Grid settings)
            {
                foreach (var c in settings.Children.Where(c => Grid.GetColumn(c) == 1)) c.IsVisible = !phone;
                settings.Margin = phone ? new Thickness(8, 10, 0, 8) : new Thickness(16, 14, 4, 12);
            }
            ApplyPhoneShell();
            if (phone && !_rowsWrapped) { _rowsWrapped = true; WrapRows(SettingsStack); }
        }
        if (phone)
        {
            // the panel takes the whole width: beside it the text would be one word wide
            SidePanel.MaxWidth = double.PositiveInfinity;
            SidePanel.Width = Bounds.Width;
        }
        else SidePanel.Width = Math.Clamp(_settings.SideWidth, 300, 760);
        ApplyCompact();
        _matApplyTree?.Invoke();
        FitTopBar();
        CapFixedWidths();
    }


    readonly HashSet<Control> _capped = [];

    /// <summary>
    /// Controls with a fixed width of a desktop (a slider of 340, a box of 230) reach out of a phone screen: they are made no wider than the screen.
    /// Only the ones that are too wide are touched, and they get their width back when the screen is wide again.
    /// </summary>
    void CapFixedWidths()
    {
        if (!AppPlatform.IsMobile || Bounds.Width <= 0) return;
        var cap = _phone ? Math.Max(120, Bounds.Width - 64) : double.PositiveInfinity;
        foreach (var c in _capped.ToList()) { c.MaxWidth = cap; if (double.IsInfinity(cap)) _capped.Remove(c); }
        if (!_phone) return;
        // The start page fits itself to its own width (HomeView.Fit). It is skipped: at the start of the app its page is built while it is
        // still hidden, with the desktop width of 940; capped then to the screen less 64, the page stayed narrower than its two tiles per row
        // and showed the books in one column until it was built again (a tap on Startseite or another tab and back).
        foreach (var c in Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(this).OfType<Control>())
            if (c != SidePanel && c != ReaderPanel && !double.IsNaN(c.Width) && c.Width > cap && !_capped.Contains(c) && double.IsInfinity(c.MaxWidth)
                && !Avalonia.LogicalTree.LogicalExtensions.IsLogicalAncestorOf(Home, c)) { c.MaxWidth = cap; _capped.Add(c); }
    }


    /// <summary>On a phone a passage or a tool opened from the side panel is shown at once: the panel lies over it and goes away.</summary>
    void ClosePanelOnPhone()
    {
        if (_phone && SidePanel.IsVisible) SetPanelOpen(false);
        if (_phone) Avalonia.Threading.Dispatcher.UIThread.Post(CapFixedWidths, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>The back key of the phone: first the side panel, then an open tool goes back to the text; at the text the app goes to the background.</summary>
    bool OnPhoneBack()
    {
        if (_quietView is not null) { EndQuiet(); return true; }
        if (_sheetLayer is { IsVisible: true }) { CloseSheet(); return true; }
        if (_tabTourCard is not null) { CloseTabTour(seen: true); return true; }       // a "Kurz erklärt" card, as its ✕
        if (_gestureCard is not null) { CloseReadGestures(seen: true); return true; }  // the card on how the reading text is used
        if (_selPopup is not null || _sel is not null) { ClearTextSelection(paint: true); return true; }   // marked words and the color bar over them
        if (CloseFeatures()) return true;   // the collection of all features: back to the help page
        if (SidePanel.IsVisible && _phone) { SetPanelOpen(false); return true; }
        if (_activeWork is not null) { ShowReader(); return true; }
        if (!ReaderHost.IsVisible) { ShowReader(); return true; }
        if (StudyBtn.IsChecked == true) { StudyBtn.IsChecked = false; return true; }
        if (_selected is not null || _selVerses.Count > 0)   // a chosen verse lets go first, as a tap beside the text does
        {
            _selected = null; _selVerses.Clear(); _anchorVerse = null; ClearTextSelection(true); Paint();
            ThreadPane.SelectedVerse = null;
            return true;
        }   // the word study is turned off before the app goes
        return false;
    }
}

public partial class MainWindow
{
    int _longPress;   // the number of the press being timed; a new press or a cancel changes it

    /// <summary>
    /// On a touch screen a long press is the right click: the verse menu. The finger may move a little; when it lifts or scrolls the page first,
    /// it was a tap or a scroll. (The scrolling of the page takes the finger, so the Holding gesture of Avalonia never comes here.)
    /// </summary>
    void StartLongPress(int verse, Border box, Avalonia.Input.PointerPressedEventArgs e)
    {
        var id = ++_longPress;
        if (e.Pointer.Type != Avalonia.Input.PointerType.Touch) return;
        var start = e.GetPosition(this);
        var offset = ReaderScroll.Offset;
        var pointer = e.Pointer;
        // timed with Task.Delay and posted back, not with a DispatcherTimer: on Android its tick did not come while the finger rested
        // completely still and nothing else happened on the UI thread, so the verse menu opened only when the finger wobbled a little
        void Cancel() { if (_longPress == id) _longPress++; RemoveHandler(PointerReleasedEvent, OnUp); RemoveHandler(PointerMovedEvent, OnMove); }
        void OnUp(object? s, Avalonia.Input.PointerReleasedEventArgs a) { if (a.Pointer == pointer) Cancel(); }
        void OnMove(object? s, Avalonia.Input.PointerEventArgs a)
        {
            if (a.Pointer != pointer) return;
            var p = a.GetPosition(this);
            if (Math.Abs(p.X - start.X) > 12 || Math.Abs(p.Y - start.Y) > 12) Cancel();
        }
        AddHandler(PointerReleasedEvent, OnUp, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnMove, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        _ = Task.Delay(TouchTap.HoldMs).ContinueWith(_ => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_longPress != id) return;   // lifted, moved or another press began
            Cancel();
            if (!TouchTap.StillRests(pointer)) return;   // the page scrolls under the finger
            if (Math.Abs(ReaderScroll.Offset.Y - offset.Y) > 8) return;   // the page was scrolled
            OnLongPress(verse, box, start, pointer);
        }), TaskScheduler.Default);
    }

    /// <summary>
    /// What a finger resting on a verse does. Inside several chosen verses the text opens the verse menu for all of them at once
    /// (sharing them as one picture, the beamer …); the number still lets the finger choose anew. Elsewhere: the number chooses verses, a word is selected.
    /// </summary>
    void OnLongPress(int verse, Border box, Point start, Avalonia.Input.IPointer pointer)
    {
        if (TryStartVerseDrag(start, pointer, verse, box)) return;
        if (_selVerses.Count > 1 && _selVerses.Contains(verse)) { ShowVerseMenu(verse, box); return; }
        if (TryStartWordDrag(start, pointer, verse, box)) return;
        if (!_selVerses.Contains(verse)) SelectVerse(verse);
        ShowVerseMenu(verse, box);
    }

    /// <summary>
    /// A long press on a verse number chooses that verse; moving the finger down (or up) without lifting chooses all verses up to the one under it,
    /// lifting shows the colors for all of them. Lifting at once opens the verse menu, as before.
    /// </summary>
    /// <summary>What scrolls under a cell: its own column when the columns scroll on their own, else the page.</summary>
    ScrollViewer ScrollerOf(CellRef c) => _independent && c.Data.Col < _colScrolls.Count ? _colScrolls[c.Data.Col] : ReaderScroll;

    bool TryStartVerseDrag(Point at, Avalonia.Input.IPointer pointer, int verse, Border box)
    {
        var cref = _cells.FirstOrDefault(c => c.Data.Number == verse && !c.Data.Foreign && c.Data.Col == 0 && c.Tb.IsEffectivelyVisible);
        if (cref?.Tb.Tag is not CellInfo info || info.Runs.Count == 0 || this.TranslatePoint(at, cref.Tb) is not { } p) return false;
        // the number and a little room around it (a finger is wide): before the first word of the verse, or left of the text
        var firstWord = cref.Tb.TextLayout.HitTestTextPosition(info.Runs[0].Tb);
        var onNumber = p.X < 0 || (p.Y < firstWord.Bottom && p.X < firstWord.X + 6);
        if (!onNumber) return false;
        ClearTextSelection(true);
        if (!_selVerses.Contains(verse)) SelectVerse(verse);   // several chosen verses stay chosen: lifting at once opens the menu for all of them
        _drag = new DragState { Anchor = cref, Start = at, Last = at, Cells = ColCells(cref), Scroller = ScrollerOf(cref), VerseRange = true, Verse = verse, Box = box };
        pointer.Capture(ReaderScroll);   // the finger now chooses verses; the page does not scroll under it
        return true;
    }

    /// <summary>
    /// A long press on a word selects it, as phones do; moving the finger on (without lifting) stretches the selection, lifting shows the colors.
    /// Lifting at once opens the verse menu for the word. Scrolling never selects: this starts only after the finger rested.
    /// </summary>
    bool TryStartWordDrag(Point at, Avalonia.Input.IPointer pointer, int verse, Border box)
    {
        foreach (var cref in _cells)
        {
            if (cref.Data.Foreign || cref.Tb.Tag is not CellInfo info || !cref.Tb.IsEffectivelyVisible || this.TranslatePoint(at, cref.Tb) is not { } p || !new Rect(cref.Tb.Bounds.Size).Contains(p)) continue;
            var t = info.RawText;
            if (t.Length == 0) return false;
            var i = Math.Clamp(RawAt(info, cref.Tb.TextLayout.HitTestPoint(p).TextPosition), 0, t.Length - 1);
            if (!IsWordChar(t[i]) && i > 0 && IsWordChar(t[i - 1])) i--;
            if (!IsWordChar(t[i])) return false;
            int s = i, en = i + 1;
            while (s > 0 && IsWordChar(t[s - 1])) s--;
            while (en < t.Length && IsWordChar(t[en])) en++;
            ClearTextSelection(true);
            SetSelectionFrom(cref, s, cref, en, ColCells(cref));
            _drag = new DragState { Anchor = cref, AnchorRaw = s, Start = at, Last = at, Cells = ColCells(cref), Scroller = ScrollerOf(cref), TouchWord = true, Verse = verse, Box = box };
            pointer.Capture(ReaderScroll);   // the finger now selects; the page does not scroll under it
            ShowLoupe(at);   // the thumb covers the word: a loupe above it shows it larger
            return true;
        }
        return false;
    }
}

public partial class MainWindow
{
    /// <summary>A phone held across: little height, so the bars take less room (see <see cref="ApplyCompact"/>).</summary>
    bool _compact;
    /// <summary>Tabs and the reading toolbar are folded away (a small handle above unfolds them): the text gets the room.</summary>
    bool _barsFolded;
    Button? _foldHandle;
    Icon? _foldIcon;

    void EnsureFoldHandle()
    {
        if (_foldHandle is not null || TabBar.Parent is not DockPanel dock) return;
        _foldIcon = new Icon { Data = Geometry.Parse("M6 9l6 6 6-6"), IconSize = 14 };
        _foldHandle = new Button { Height = 22, MinHeight = 0, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, BorderThickness = new Thickness(0), Content = _foldIcon, IsVisible = false };
        _foldHandle.Bind(Button.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        _foldHandle.Click += (_, _) => { _barsFolded = !_barsFolded; ApplyFold(); };
        DockPanel.SetDock(_foldHandle, Dock.Top);
        dock.Children.Insert(dock.Children.IndexOf(TabBar), _foldHandle);
    }

    /// <summary>On a phone (also across) the tab row and the reading toolbar fold away; across, they start folded, the screen is only about 360 high.</summary>
    void ApplyCompact()
    {
        var compact = Bounds.Height > 0 && Bounds.Height < 480;
        EnsureFoldHandle();
        if (compact != _compact) { _compact = compact; _barsFolded = compact; }
        TopBar.Height = _phone ? double.NaN : compact ? 46 : 60;
        ApplyFold();
        UpdateOrientationLock();
    }

    void ApplyFold()
    {
        if (_foldHandle is null || _foldIcon is null) return;
        _foldHandle.IsVisible = AppPlatform.IsMobile && !_settings.FocusMode && (_phone || _compact) && !_shellOn;
        if (!_foldHandle.IsVisible) _barsFolded = false;
        TabBar.IsVisible = !_barsFolded && !_settings.FocusMode;
        ParallelBar.ClipToBounds = true;
        ParallelBar.MaxHeight = _barsFolded ? 0 : double.PositiveInfinity;   // the row of the extra translations folds with the others
        _foldIcon.Data = Geometry.Parse(_barsFolded ? "M6 9l6 6 6-6" : "M18 15l-6-6-6 6");
        UpdateReadBar();
    }

    /// <summary>
    /// The tab row scrolls sideways. When the tabs do not fit, an arrow stands at the edge where more of them are hidden (right, and left
    /// once the row was moved); a click on it moves the row on by most of its width. With room for all tabs there is no arrow.
    /// </summary>
    Control MakeTabScroller()
    {
        var scroll = new ScrollViewer { Content = TabStrip, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        NoScrollHint(scroll);   // it has its own arrows
        double Max() => Math.Max(0, scroll.Extent.Width - scroll.Viewport.Width);
        // the glide goes frame by frame (a timer of 15 ms ran at 66 steps a second on a 280 Hz screen); a newer click or the wheel takes over
        var glide = 0;
        void ScrollTo(double x)
        {
            x = Math.Clamp(x, 0, Max());
            var mine = ++glide;
            if (!Motion.Enabled()) { scroll.Offset = new Vector(x, 0); return; }
            var from = scroll.Offset.X; var length = Motion.D(260).TotalMilliseconds; TimeSpan? start = null;
            void Frame(TimeSpan now)
            {
                if (mine != glide) return;
                start ??= now;
                var t = Math.Min(1, (now - start.Value).TotalMilliseconds / length);
                scroll.Offset = new Vector(from + (x - from) * (1 - Math.Pow(1 - t, 3)), 0);
                if (t < 1) Motion.NextFrame(scroll, Frame);
            }
            Motion.NextFrame(scroll, Frame);
        }
        Button Arrow(bool right)
        {
            var b = new Button
            {
                Width = 28, Padding = new(0), CornerRadius = new(8), IsVisible = false, Focusable = false,
                HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Stretch,
                Margin = new(0, 0, 0, 6), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Content = new Icon { Data = Geometry.Parse(right ? "M9 6l6 6-6 6" : "M15 6l-6 6 6 6"), IconSize = 16 },
            };
            b.Classes.Add("tool");
            b.Bind(Button.BackgroundProperty, this.GetResourceObservable("BsSurface"));
            ToolTip.SetTip(b, right ? L("Weitere Tabs rechts") : L("Weitere Tabs links"));
            // the row moves on by most of what is to be seen, so the tab cut at the edge comes fully into view
            b.Click += (_, _) => ScrollTo(scroll.Offset.X + (right ? 1 : -1) * Math.Max(80, scroll.Viewport.Width * 0.7));
            return b;
        }
        var left = Arrow(false);
        var right = Arrow(true);
        void Update()
        {
            var overflow = scroll.Extent.Width > scroll.Viewport.Width + 2;
            left.IsVisible = overflow && scroll.Offset.X > 2;
            right.IsVisible = overflow && scroll.Offset.X < Max() - 2;
        }
        scroll.ScrollChanged += (_, _) => Update();
        scroll.PropertyChanged += (_, e) => { if (e.Property == Visual.BoundsProperty) Update(); };
        // the mouse wheel moves the row sideways (it has nothing to scroll up and down)
        scroll.AddHandler(PointerWheelChangedEvent, (object? _, PointerWheelEventArgs e) =>
        {
            if (scroll.Extent.Width <= scroll.Viewport.Width + 1) return;
            glide++;
            var step = (Math.Abs(e.Delta.Y) > Math.Abs(e.Delta.X) ? e.Delta.Y : e.Delta.X) * 60;
            scroll.Offset = new Vector(Math.Clamp(scroll.Offset.X - step, 0, Max()), 0);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        return new Grid { Children = { scroll, left, right } };
    }

    /// <summary>Two areas side by side need a wide screen: on a phone the split view and the parallel translations turn it across (the phone may go back by itself when they end).</summary>
    void UpdateOrientationLock()
    {
#if ANDROID
        var wide = Math.Min(Bounds.Width, Bounds.Height) >= 600;   // a tablet is wide enough in both positions
        BibleStudy.Droid.MainActivity.Landscape(!wide && (_settings.SplitView || _extras.Any(e => e.Translation is not null)));
#endif
    }
}
