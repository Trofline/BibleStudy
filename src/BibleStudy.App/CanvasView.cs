using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using BibleStudy.Core.Canvas;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>What the canvas needs from the program around it.</summary>
public sealed class CanvasHost
{
    public required bool Phone { get; init; }
    public required Func<VaultStore> Vault { get; init; }
    /// <summary>"JHN 3:16-18" as it is written: "Johannes 3,16–18".</summary>
    public required Func<string, string> Place { get; init; }
    /// <summary>The passages typed ("Joh 3,16-18; Ps 23") with their words.</summary>
    public required Func<string, Task<List<(string Ref, string Text)>>> FindVerses { get; init; }
    public required Func<string, Bitmap?> Picture { get; init; }
    public required Func<string, bool> IsHandwriting { get; init; }
    public required Func<Task<List<string>>> PickPictures { get; init; }
    /// <summary>Opens the paper, empty or with a page; the id of the page written, null when nothing came of it.</summary>
    public required Func<string?, string, Task<string?>> Write { get; init; }
    public required Action<CanvasCard> Open { get; init; }
    public required Action<string> Say { get; init; }
    public required Action<string, Func<Task>> SayWithUndo { get; init; }
    public required Action<RenderTargetBitmap, string> SavePicture { get; init; }
    public required Action<string> OwnWindow { get; init; }
    /// <summary>Something on a canvas was saved (the same canvas may be open in a second window).</summary>
    public required Action<CanvasView, string> Saved { get; init; }
    public required FontFamily Serif { get; init; }
}

/// <summary>The page of the canvases: first all of them as small pictures, then the one that is open with its bars.</summary>
public sealed class CanvasView : UserControl
{
    const string IcoText = "M4 7V4h16v3 M12 4v16 M9 20h6", IcoArea = "M4 8V6a2 2 0 0 1 2-2h2 M16 4h2a2 2 0 0 1 2 2v2 M20 16v2a2 2 0 0 1-2 2h-2 M8 20H6a2 2 0 0 1-2-2v-2",
        IcoUndo = "M9 14L4 9l5-5 M4 9h10a6 6 0 0 1 0 12h-3", IcoRedo = "M15 14l5-5-5-5 M20 9H10a6 6 0 0 0 0 12h3", IcoMinus = "M5 12h14", IcoFit = "M8 3H3v5 M16 3h5v5 M21 16v5h-5 M3 16v5h5",
        IcoMore = "M4 12a1 1 0 1 0 2 0a1 1 0 1 0-2 0z M11 12a1 1 0 1 0 2 0a1 1 0 1 0-2 0z M18 12a1 1 0 1 0 2 0a1 1 0 1 0-2 0z", IcoTrash = "M3 6h18 M8 6V4h8v2 M6 6l1 15h10l1-15", IcoWindow = "M14 4h6v6 M20 4l-9 9 M18 14v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1h5",
        IcoColor = "M12 22a10 10 0 1 1 10-10c0 2.8-2.2 4-4 4h-2a2 2 0 0 0-1.5 3.3A1.6 1.6 0 0 1 12 22z M7.5 10.5h.01 M10.5 6.5h.01 M15.5 7.5h.01",
        IcoJoin = "M4 5h6v5H4z M14 14h6v5h-6z M10 7.5h4a3 3 0 0 1 3 3V14 M14.8 11.8L17 14l2.2-2.2", IcoCopy = "M9 9h11v11H9z M5 15H4a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1h10a1 1 0 0 1 1 1v1", IcoEnds = "M4 12h16 M8 8l-4 4 4 4 M16 8l4 4-4 4";
    public const string IcoCanvas = "M3 4h7v6H3z M14 14h7v6h-7z M10 7h3a4 4 0 0 1 4 4v3";

    public event Action? CloseRequested;

    readonly CanvasHost _host;
    readonly bool _ownWindow;
    readonly CanvasSurface _surface;
    readonly Panel _root = new();
    readonly ScrollViewer _list = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    readonly Panel _page = new() { IsVisible = false };
    readonly TextBox _title;
    readonly Button _undo, _redo;
    readonly TextBlock _percent = new() { FontSize = 12, MinWidth = 40, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly Border _tools, _head, _add, _hint;
    readonly StackPanel _toolRow = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    readonly Border _finder;
    readonly Canvas _over = new();
    string? _open;
    readonly Stack<CanvasBoard> _back = new(), _forth = new();
    readonly Dictionary<string, (double Zoom, Vector Pan)> _views = [];

    /// <summary>The canvas that is open, null in the list.</summary>
    public string? OpenUid => _open;

    public CanvasView(CanvasHost host, bool ownWindow = false)
    {
        _host = host; _ownWindow = ownWindow;
        _surface = new CanvasSurface { Face = Face, Phone = host.Phone };
        _surface.Changed += Save;
        _surface.SelectionChanged += ShowTools;
        _surface.ViewChanged += () => { _percent.Text = $"{_surface.Zoom * 100:0} %"; PlaceTools(); };
        _surface.Opened += Open;

        // ---- the bar above: back, the name, undo
        _title = new TextBox { FontSize = 16, FontWeight = FontWeight.SemiBold, BorderThickness = default, Background = Brushes.Transparent, Padding = new(8, 6), VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 120, PlaceholderText = L("Name der Canvas"), MinWidth = 60, MaxWidth = 380, HorizontalAlignment = HorizontalAlignment.Left };
        // only the name on the bar: neither the look nor the Glassy Look puts a field around it
        _title.Styles.Add(new Style(x => x.OfType<TextBox>().Template().OfType<Border>().Name("PART_BorderElement")) { Setters = { new Setter(Border.BackgroundProperty, Brushes.Transparent), new Setter(Border.BorderBrushProperty, Brushes.Transparent), new Setter(Border.BoxShadowProperty, default(BoxShadows)) } });
        AutomationProperties.SetName(_title, L("Name der Canvas"));
        TreeSafe.OnLeave(_title, Rename);
        _title.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; _surface.Focus(); } };
        _undo = Tool(IcoUndo, L("Rückgängig"), Undo); _redo = Tool(IcoRedo, L("Wiederholen"), Redo);
        var all = Tool("M15 18l-6-6 6-6", L("Alle Canvas"), ShowList);
        var more = Tool(IcoMore, L("Mehr"), () => { }); more.Click += (_, _) => MoreMenu(_open!, more, inside: true);
        var zoom = new StackPanel { Orientation = Orientation.Horizontal, Children = { Tool(IcoMinus, L("Kleiner"), () => _surface.ZoomStep(0.8)), _percent, Tool("M12 5v14 M5 12h14", L("Größer"), () => _surface.ZoomStep(1.25)) }, IsVisible = !host.Phone };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { _undo, _redo, zoom, Tool(IcoFit, L("Alles zeigen"), () => _surface.Fit()), more } };
        var bar = new DockPanel { Children = { all, right, _title } };
        DockPanel.SetDock(all, Dock.Left); DockPanel.SetDock(right, Dock.Right);
        _head = Floating(bar); _head.VerticalAlignment = VerticalAlignment.Top; _head.Margin = new(host.Phone ? 8 : 16, host.Phone ? 8 : 12, host.Phone ? 8 : 16, 0);

        // ---- the bar below: what can be put on the surface
        var things = new StackPanel { Orientation = Orientation.Horizontal, Spacing = host.Phone ? 0 : 2 };
        foreach (var (icon, name, tip, act) in new (string, string, string, Action)[]
        {
            (IcoText, L("Text"), L("Eigene Karte schreiben"), () => _surface.NewText(_surface.MiddleOfView)),
            (MainWindow.IcoBook, L("Vers"), L("Bibelverse einfügen"), ShowVerseFinder),
            (MainWindow.IcoNote, L("Notiz"), L("Eine Notiz oder ein Dokument einfügen"), ShowNoteFinder),
            (MainWindow.IcoPicture, L("Bild"), L("Bild einfügen"), () => _ = AddPicturesAsync()),
            (MainWindow.IcoWrite, host.Phone ? L("Stift") : L("Handschrift"), L("Von Hand schreiben oder zeichnen"), () => _ = AddWritingAsync()),
            (IcoArea, L("Bereich"), L("Eine Fläche mit Namen, die ihre Karten mitnimmt"), AddArea),
        })
        {
            var label = new TextBlock { Text = name, FontSize = host.Phone ? 10 : 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var sign = new Icon { Data = Geometry.Parse(icon), IconSize = host.Phone ? 20 : 17 };
            var b = new Button
            {
                Classes = { "ghost" }, CornerRadius = new(12), Padding = host.Phone ? new(2, 6, 2, 4) : new(11, 8), Width = host.Phone ? 58 : double.NaN, MinHeight = host.Phone ? 48 : 0, HorizontalContentAlignment = HorizontalAlignment.Center,
                Content = new StackPanel { Orientation = host.Phone ? Orientation.Vertical : Orientation.Horizontal, Spacing = host.Phone ? 3 : 7, Children = { sign, label } },
            };
            sign.HorizontalAlignment = HorizontalAlignment.Center;
            ToolTip.SetTip(b, tip); AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => { _surface.CommitEditor(); act(); };
            things.Children.Add(b);
        }
        _add = Floating(things); _add.VerticalAlignment = VerticalAlignment.Bottom; _add.HorizontalAlignment = HorizontalAlignment.Center; _add.Margin = new(6, 0, 6, host.Phone ? 10 : 18);
        _surface.Covered = new Thickness(0, 64, 0, 78);

        // ---- the bar at the chosen card, the finder, the first hint
        _tools = Floating(_toolRow); _tools.IsVisible = false; _tools.Padding = new(4);
        _over.Children.Add(_tools);
        _tools.SizeChanged += (_, _) => PlaceTools();
        _finder = Floating(null); _finder.IsVisible = false; _finder.Padding = new(16); _finder.VerticalAlignment = VerticalAlignment.Top; _finder.Margin = new(12, 68, 12, 90);
        _finder.HorizontalAlignment = host.Phone ? HorizontalAlignment.Stretch : HorizontalAlignment.Center; _finder.Width = host.Phone ? double.NaN : 460;
        _hint = new Border { IsHitTestVisible = false, Child = EmptyState.Make(IcoCanvas, L("Noch ist hier alles frei"),
            host.Phone ? L("Tippe doppelt auf die Fläche für eine eigene Karte oder hol unten Verse, Notizen und Bilder dazu. Zwei Finger zoomen.")
                : L("Doppelklick legt eine eigene Karte an, unten holst du Verse, Notizen und Bilder dazu. Ziehen verschiebt die Fläche, das Mausrad zoomt.")), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };

        _page.Children.Add(_surface); _page.Children.Add(_hint); _page.Children.Add(_over); _page.Children.Add(_add); _page.Children.Add(_head); _page.Children.Add(_finder);
        _root.Children.Add(_list); _root.Children.Add(_page);
        Content = _root;
        ClipToBounds = true;
        _page.AddHandler(KeyDownEvent, (_, e) => { if (HandleKey(e)) e.Handled = true; });
    }

    Border Floating(Control? child)
    {
        var b = new Border { CornerRadius = new(16), BorderThickness = new(1), Padding = new(5), Child = child };
        b.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        b.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        b.Bind(Border.BoxShadowProperty, this.GetResourceObservable("BsLiftShadow"));
        return b;
    }

    Button Tool(string icon, string name, Action act)
    {
        var size = _host.Phone ? 44 : 34;
        var b = new Button { Classes = { "tool" }, Width = size, Height = size, Content = new Icon { Data = Geometry.Parse(icon), IconSize = 17 }, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(b, name); AutomationProperties.SetName(b, name);
        b.Click += (_, _) => act();
        return b;
    }

    // ---- the list of all canvases -------------------------------------------------------------------------------------------

    /// <summary>Opens the page where it was left; after a change of the vault, or the first time, with the list.</summary>
    public void Enter()
    {
        if (_open is { } uid && _host.Vault().GetCanvases().Any(c => c.Uid == uid)) { Reload(); Dispatcher.UIThread.Post(() => _surface.Focus()); }
        else ShowList();
    }

    public void ShowList()
    {
        Leave(); _open = null;
        _page.IsVisible = false; _list.IsVisible = true;
        _surface.Show(CanvasBoard.Empty);
        BuildList();
    }

    void BuildList()
    {
        var vault = _host.Vault(); var all = vault.GetCanvases(); var gone = vault.GetCanvases(gone: true);
        var side = _host.Phone ? 16 : 32;
        var stack = new StackPanel { Margin = new(side, _host.Phone ? 12 : 20, side, 40), Spacing = 16, MaxWidth = 1180 };
        var make = new Button { Classes = { "primary" }, Content = L("Neue Canvas"), VerticalAlignment = VerticalAlignment.Center };
        make.Click += (_, _) => NewCanvas();
        var back = new Button { Content = L("← Zum Text"), VerticalAlignment = VerticalAlignment.Center, IsVisible = !_ownWindow };
        back.Click += (_, _) => CloseRequested?.Invoke();
        stack.Children.Add(new ButtonRow { Children = { back, make } });
        stack.Children.Add(new TextBlock { Text = L("Canvas"), FontFamily = _host.Serif, FontSize = _host.Phone ? 26 : 32, FontWeight = FontWeight.SemiBold });
        if (all.Count == 0)
        {
            var first = new Button { Classes = { "primary" }, Content = L("Erste Canvas anlegen") }; first.Click += (_, _) => NewCanvas();
            make.IsVisible = false;
            stack.Children.Add(EmptyState.Make(IcoCanvas, L("Gedanken auf einer freien Fläche ordnen"), L("Lege Verse, Notizen und Bilder nebeneinander, verbinde sie mit Pfeilen und sieh, wie alles zusammenhängt."), first));
        }
        var tiles = new WrapPanel { ItemSpacing = 14, LineSpacing = 14 };
        foreach (var c in all) tiles.Children.Add(Tile(c, vault));
        stack.Children.Add(tiles);
        if (gone.Count > 0)
        {
            stack.Children.Add(new TextBlock { Text = L("Zuletzt gelöscht"), FontWeight = FontWeight.SemiBold, FontSize = 15, Margin = new(0, 14, 0, -6) });
            stack.Children.Add(new TextBlock { Text = L("Gelöschte Canvas kannst du {0} Tage lang zurückholen.", VaultStore.CanvasKeepDays), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, -6) });
            foreach (var c in gone)
            {
                var again = new Button { Content = L("Wiederherstellen"), VerticalAlignment = VerticalAlignment.Center };
                again.Click += (_, _) => { _host.Vault().SetCanvasGone(c.Uid, false); BuildList(); };
                var row = new DockPanel { MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left, Children = { again, new TextBlock { Text = NameOf(c), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(0, 0, 16, 0), MinWidth = 160 } } };
                DockPanel.SetDock(again, Dock.Right);
                stack.Children.Add(row);
            }
        }
        _list.Content = stack;
        Motion.Stagger(tiles.Children, 24, 10);
    }

    static string NameOf(CanvasInfo c) => c.Title.Length > 0 ? c.Title : L("Ohne Namen");

    Control Tile(CanvasInfo c, VaultStore vault)
    {
        double w = _host.Phone ? 168 : 264, h = _host.Phone ? 116 : 168;
        var picture = new Border { Height = h, CornerRadius = new(16, 16, 0, 0), ClipToBounds = true, Child = new CanvasPreview(vault.GetBoard(c.Uid), _host.Picture) };
        picture.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsBackground"));
        var name = new TextBlock { Text = NameOf(c), FontWeight = FontWeight.SemiBold, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
        var day = new TextBlock { Text = c.Changed.ToString("d", Loc.Culture), Classes = { "caption" } };
        var more = Tool(IcoMore, L("Mehr zu „{0}“", NameOf(c)), () => { }); more.Click += (_, e) => { e.Handled = true; MoreMenu(c.Uid, more, inside: false); };   // the tile around it is a button too: its click would open the canvas
        var foot = new DockPanel { Margin = new(14, 6, 6, 6), Children = { more, new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { name, day } } } };
        DockPanel.SetDock(more, Dock.Right);
        var card = new Border { Width = w, CornerRadius = new(17), BorderThickness = new(1), Cursor = new Cursor(StandardCursorType.Hand), ClipToBounds = true, Child = new StackPanel { Children = { picture, foot } } };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        var open = new Button { Classes = { "ghost" }, Padding = default, CornerRadius = new(17), Content = card };
        AutomationProperties.SetName(open, L("„{0}“ öffnen", NameOf(c)));
        open.Click += (_, _) => OpenCanvas(c.Uid);
        return open;
    }

    void NewCanvas()
    {
        var taken = _host.Vault().GetCanvases().Select(c => c.Title).ToHashSet();
        var n = 1; var name = L("Neue Canvas"); while (taken.Contains(name)) name = L("Neue Canvas") + " " + ++n;
        OpenCanvas(_host.Vault().AddCanvas(name).Uid);
        if (!_host.Phone) Dispatcher.UIThread.Post(() => { _title.Focus(); _title.SelectAll(); }, DispatcherPriority.Background);
    }

    void MoreMenu(string uid, Control at, bool inside)
    {
        var vault = _host.Vault();
        if (vault.GetCanvases().FirstOrDefault(c => c.Uid == uid) is not { } info) return;
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        void Item(string icon, string text, Action act)
        {
            var i = new MenuItem { Header = text, Icon = new Icon { Data = Geometry.Parse(icon), IconSize = 16 } };
            i.Click += (_, _) => act(); menu.Items.Add(i);
        }
        if (!inside) Item(MainWindow.IcoNote, L("Umbenennen"), () => { OpenCanvas(uid); Dispatcher.UIThread.Post(() => { _title.Focus(); _title.SelectAll(); }, DispatcherPriority.Background); });
        if (inside) Item(MainWindow.IcoPicture, _host.Phone ? L("Als Bild teilen") : L("Als Bild exportieren"), ExportPicture);
        if (!_host.Phone && !_ownWindow) Item(IcoWindow, L("In eigenem Fenster öffnen"), () => { Leave(); _host.OwnWindow(uid); });
        Item(IcoCopy, L("Duplizieren"), () => { Leave(); var made = vault.AddCanvas(L("{0} (Kopie)", NameOf(info)), vault.GetBoard(uid).Copy()); OpenCanvas(made.Uid); });
        Item(IcoTrash, L("Löschen"), () =>
        {
            Leave(); vault.SetCanvasGone(uid, true); ShowList();
            _host.SayWithUndo(L("„{0}“ gelöscht.", NameOf(info)), () => { vault.SetCanvasGone(uid, false); if (_open is null) BuildList(); return Task.CompletedTask; });
        });
        menu.ShowAt(at);
    }

    // ---- one canvas -----------------------------------------------------------------------------------------------------------

    public void OpenCanvas(string uid)
    {
        Leave();
        var vault = _host.Vault();
        if (vault.GetCanvases().FirstOrDefault(c => c.Uid == uid) is not { } info) { ShowList(); return; }
        _open = uid; _back.Clear(); _forth.Clear();
        _title.Text = info.Title;
        _list.IsVisible = false; _page.IsVisible = true;
        _surface.Show(vault.GetBoard(uid));
        ShowTools(); ShowState();
        void View() { if (_open != uid) return; if (_views.TryGetValue(uid, out var v)) _surface.SetView(v.Zoom, v.Pan); else _surface.Fit(glide: false); }
        if (_surface.Bounds.Width > 1) View(); else Dispatcher.UIThread.Post(View, DispatcherPriority.Loaded);
        _surface.Focus();
    }

    /// <summary>The canvas anew from the vault (synchronized, changed in the other window). What was written there meanwhile cannot be undone here.</summary>
    public void Reload()
    {
        if (_open is not { } uid) { if (_list.IsVisible) BuildList(); return; }
        if (_surface.Writing) return;   // saving writes only the own card; the rest is shown with the next change
        if (_host.Vault().GetCanvases().FirstOrDefault(c => c.Uid == uid) is not { } info) { ShowList(); return; }
        if (!_title.IsFocused) _title.Text = info.Title;
        var now = _host.Vault().GetBoard(uid);
        if (!Same(now, _surface.Board)) { _back.Clear(); _forth.Clear(); _surface.Show(now); }
        _surface.RefreshFaces(); ShowState();
    }

    static bool Same(CanvasBoard a, CanvasBoard b) => a.Cards.Count == b.Cards.Count && a.Arrows.Count == b.Arrows.Count
        && a.Cards.All(c => b.Cards.GetValueOrDefault(c.Key) == c.Value) && a.Arrows.All(c => b.Arrows.GetValueOrDefault(c.Key) == c.Value);

    /// <summary>Before the page or the vault goes: what is being written is saved, the place in the canvas remembered.</summary>
    public void Leave()
    {
        _finder.IsVisible = false;
        if (_open is not { } uid) return;
        _surface.JoinNext = null; _surface.CommitEditor(); Rename();
        _views[uid] = (_surface.Zoom, _surface.Pan);
    }

    /// <summary>Another vault took over: its canvases are others. What was open was saved with <see cref="Leave"/>.</summary>
    public void VaultChanged() { _open = null; _views.Clear(); ShowList(); }

    void Rename()
    {
        if (_open is not { } uid || _host.Vault().GetCanvases().FirstOrDefault(c => c.Uid == uid) is not { } info) return;
        var name = (_title.Text ?? "").Trim();
        if (name.Length == 0) { _title.Text = info.Title; return; }
        if (name != info.Title) { _host.Vault().RenameCanvas(uid, name); _host.Saved(this, uid); }
    }

    void Save(CanvasBoard before, CanvasBoard after)
    {
        _back.Push(before); _forth.Clear();
        Write(before, after);
    }

    void Write(CanvasBoard before, CanvasBoard after)
    {
        if (_open is not { } uid) return;
        try { _host.Vault().SaveBoard(uid, before, after); }
        catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { ErrorLog.Write(ex); _host.Say(L("Fehler: ") + NetError.Describe(ex)); }
        ShowState();
        _host.Saved(this, uid);
    }

    void Undo() => Step(_back, _forth);
    void Redo() => Step(_forth, _back);
    void Step(Stack<CanvasBoard> from, Stack<CanvasBoard> to)
    {
        _surface.CommitEditor();
        if (!from.TryPop(out var board)) return;
        var now = _surface.Board;
        to.Push(now); _surface.Show(board); Write(now, board); PlaceTools();
    }

    void ShowState()
    {
        _undo.IsEnabled = _back.Count > 0; _redo.IsEnabled = _forth.Count > 0;
        _hint.IsVisible = _surface.Board.Cards.IsEmpty && !_finder.IsVisible;
    }

    /// <summary>The keys of an open canvas; called by the window before its own shortcuts.</summary>
    public bool HandleKey(KeyEventArgs e)
    {
        if (e.Handled || _open is null || !_page.IsVisible) return false;
        if (e.Key == Key.Escape && _finder.IsVisible) { CloseFinder(); return true; }
        var focus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focus is TextBox || _surface.Writing || !IsKeyboardFocusWithin) return false;
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (ctrl && e.Key == Key.Z) { if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) Redo(); else Undo(); return true; }
        if (ctrl && e.Key == Key.Y) { Redo(); return true; }
        if (ctrl && e.Key == Key.V) { _ = PasteAsync(); return true; }
        if (focus is Button && e.Key is Key.Enter or Key.Space) return false;
        return _surface.HandleKey(e);
    }

    // ---- what stands on a card ---------------------------------------------------------------------------------------------------

    Control Face(CanvasCard c)
    {
        Control Titled(string icon, string title, Control body)
        {
            var sign = new Icon { Data = Geometry.Parse(icon), IconSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 6, 0) };
            sign.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
            var name = new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            name.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
            var head = new DockPanel { Children = { sign, name } }; DockPanel.SetDock(sign, Dock.Left);
            return new StackPanel { Margin = new(14, 11, 14, 12), Spacing = 6, Children = { head, body } };
        }
        switch (c.Kind)
        {
            case CanvasKind.Verse:
                return Titled(MainWindow.IcoBook, _host.Place(c.Ref), new TextBlock { Text = c.Text, FontFamily = _host.Serif, FontSize = 16.5, LineHeight = 22.5, TextWrapping = TextWrapping.Wrap });
            case CanvasKind.Note:
            {
                var (words, pictures) = NotePictures.Split(NoteOf(c.Ref));
                var body = words.Trim().Length > 0 ? CanvasLook.Words(words.Trim(), 13.5) : new TextBlock { Text = pictures.Count > 0 ? "" : L("Hier steht noch keine Notiz."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
                if (pictures.Count > 0 && _host.Picture(pictures[0].Id) is { } first) body = new StackPanel { Spacing = 8, Children = { body, new Image { Source = first, Stretch = Stretch.Uniform, MaxHeight = 160, HorizontalAlignment = HorizontalAlignment.Left } } };
                return Titled(MainWindow.IcoNote, L("Notiz zu ") + _host.Place(c.Ref), body);
            }
            case CanvasKind.Document:
                var doc = DocOf(c.Ref);
                return Titled(MainWindow.IcoDoc, c.Ref, doc is null ? new TextBlock { Text = L("Dieses Dokument gibt es nicht mehr."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap } : CanvasLook.Words(Short(doc.Body), 13.5));
            case CanvasKind.Picture:
                var picture = _host.Picture(c.Ref);
                if (picture is null) return new TextBlock { Text = L("Bild fehlt: {0}", c.Text), Classes = { "caption" }, Margin = new(12), TextWrapping = TextWrapping.Wrap };
                var image = new Image { Source = picture, Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
                return new Border { CornerRadius = new(13), ClipToBounds = true, Child = image };
            case CanvasKind.Area:
                return new TextBlock { Text = c.Text.Length > 0 ? c.Text : L("Bereich"), FontSize = 16, FontWeight = FontWeight.SemiBold, Margin = new(16, 9), Opacity = c.Text.Length > 0 ? 1 : 0.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Top };
            default:
                var own = CanvasLook.Words(c.Text); own.Margin = new(14, 11, 14, 12);
                return own;
        }
    }

    string NoteOf(string place) => StudyPassage.ParseList(place).FirstOrDefault() is { } p ? _host.Vault().GetNote(new BibleStudy.Core.Models.VerseRef(p.Book, p.Chapter, p.From))?.Text ?? "" : "";
    Document? DocOf(string title) => _host.Vault().GetDocuments().FirstOrDefault(d => string.Equals(d.Title, title, StringComparison.OrdinalIgnoreCase));

    /// <summary>The beginning of a document as plain words: links as their text, no pictures, no signs of the editor.</summary>
    internal static string Short(string body)
    {
        var text = NotePictures.Split(body).Text;
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\[\[(?:#\d+:)?([^\]|]+)(?:\|([^\]]+))?\]\]", m => m.Groups[2].Success ? m.Groups[2].Value : m.Groups[1].Value);
        text = System.Text.RegularExpressions.Regex.Replace(text, @"!?\[([^\]]*)\]\([^)]*\)", "$1");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"(?m)^>\s?", "");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\n\s*\n+", "\n").Trim();
        return text.Length > 600 ? text[..600].TrimEnd() + " …" : text;
    }

    /// <summary>The same in one line, for the list of the finder.</summary>
    static string Plain(string body) => System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(Short(body), @"(?m)^\s*(?:#+|[-*])\s+|\*\*", ""), @"\s*\n\s*", " · ");

    // ---- putting things on it -------------------------------------------------------------------------------------------------------

    CanvasCard Put(CanvasCard card, int? maxHeight = 420)
    {
        var m = _surface.MiddleOfView;
        var (x, y) = _surface.Board.FreePlace((int)m.X - card.W / 2, (int)m.Y - Math.Min(card.H, 160) / 2, card.W, card.H);
        var made = _surface.Add(card with { X = x, Y = y }, maxHeight);
        _surface.Reveal(made.Uid);
        return made;
    }

    static CanvasCard New(string kind, string text, string refTo, int w, int h) => new(CanvasBoard.NewUid(), kind, 0, 0, w, h, text, refTo);
    static int WidthFor(string text) => text.Length > 420 ? 420 : text.Length > 160 ? 340 : 280;

    CanvasCard PutVerse(string place, string text) => Put(New(CanvasKind.Verse, text, place, WidthFor(text), 150), 560);
    void PutNote(string place) => Put(New(CanvasKind.Note, "", place, WidthFor(NoteOf(place)), 120));
    void PutDocument(Document d) => Put(New(CanvasKind.Document, "", d.Title, WidthFor(Short(d.Body)), 140), 320);

    void PutPicture(string id, string name)
    {
        if (_host.Picture(id) is not { } b) return;
        double w = b.PixelSize.Width, h = b.PixelSize.Height; var fit = Math.Min(1, Math.Min(360 / w, 360 / h));
        Put(New(CanvasKind.Picture, name, id, Math.Max(60, (int)(w * fit)), Math.Max(40, (int)(h * fit))), null);
    }

    async Task AddPicturesAsync()
    {
        var uid = _open;
        foreach (var id in await _host.PickPictures()) if (_open == uid) PutPicture(id, L("Bild"));
    }

    async Task AddWritingAsync()
    {
        var uid = _open;
        if (await _host.Write(null, _title.Text ?? "") is { } id && _open == uid) PutPicture(id, L("Handschrift"));
    }

    void AddArea()
    {
        var chosen = _surface.Board.Moving(_surface.Chosen);
        // around the chosen cards, else an empty one in the middle
        var m = _surface.MiddleOfView;
        var card = _surface.Board.Bounds(chosen) is { } b
            ? New(CanvasKind.Area, "", "", b.W + 48, b.H + 72) with { X = b.X - 24, Y = b.Y - 48 }
            : New(CanvasKind.Area, "", "", 520, 340) with { X = (int)m.X - 260, Y = (int)m.Y - 170 };
        var made = _surface.Add(card, null);
        _surface.Edit(made.Uid);
    }

    async Task PasteAsync()
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } board) return;
        var uid = _open;
        try
        {
            if (await Avalonia.Input.Platform.ClipboardExtensions.TryGetBitmapAsync(board) is { } bitmap)
            {
                using var _ = bitmap; using var memory = new MemoryStream(); bitmap.Save(memory);
                var (data, mime) = MainWindow.ShrinkImage(memory.ToArray(), "image.png");
                if (_open == uid) PutPicture(_host.Vault().AddImage(data, mime), L("Bild"));
                return;
            }
            var text = (await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(board))?.Trim();
            if (string.IsNullOrEmpty(text) || _open != uid) return;
            if (text.Length > 4000) text = text[..4000] + " …";
            Put(New(CanvasKind.Text, text, "", WidthFor(text), 56), 900);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _host.Say(L("Fehler: ") + NetError.Describe(ex)); }
    }

    // ---- finding verses and notes -------------------------------------------------------------------------------------------------------

    void CloseFinder() { _finder.IsVisible = false; ShowState(); ShowTools(); _surface.Focus(); }

    (TextBox Box, StackPanel Hits) ShowFinder(string title, string hint)
    {
        var box = new TextBox { PlaceholderText = hint, FontSize = 15 };
        var hits = new StackPanel { Spacing = 4 };
        var close = Tool(MainWindow.IcoClose, L("Schließen"), CloseFinder); DockPanel.SetDock(close, Dock.Right);
        var head = new DockPanel { Margin = new(0, -6, -8, 0), Children = { close, new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center } } };
        var scroll = new ScrollViewer { Content = hits, MaxHeight = 380, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        _finder.Child = new StackPanel { Spacing = 10, Children = { head, box, scroll } };
        _finder.IsVisible = true; _hint.IsVisible = false; _tools.IsVisible = false;
        Motion.Present(_finder);
        Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Background);
        return (box, hits);
    }

    Button Hit(string icon, string title, string sub, Action act)
    {
        var sign = new Icon { Data = Geometry.Parse(icon), IconSize = 16, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 3, 10, 0) };
        sign.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        DockPanel.SetDock(sign, Dock.Left);
        var words = new StackPanel { Spacing = 1, Children = { new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis } } };
        if (sub.Length > 0) words.Children.Add(new TextBlock { Text = sub, Classes = { "caption" }, MaxLines = 2, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis });
        var b = new Button { Classes = { "ghost" }, Padding = new(10, 8), CornerRadius = new(12), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = new DockPanel { Children = { sign, words } } };
        AutomationProperties.SetName(b, title);
        b.Click += (_, _) => act();
        return b;
    }

    static TextBlock Quiet(string text) => new() { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(4, 2) };

    void ShowVerseFinder()
    {
        var (box, hits) = ShowFinder(L("Verse einfügen"), L("Stelle, z. B. Joh 3,16-18"));
        hits.Children.Add(Quiet(L("Mehrere Stellen trennst du mit einem Strichpunkt. Im Lesetext geht es auch über das Menü eines Verses.")));
        List<(string Ref, string Text)> found = []; var turn = 0;
        void Take(IEnumerable<(string Ref, string Text)> these) { var list = these.ToList(); if (list.Count == 0) return; CloseFinder(); var put = list.Select(x => PutVerse(x.Ref, x.Text).Uid).ToList(); if (put.Count > 1) _surface.Fit(of: put); }
        async Task Look()
        {
            var mine = ++turn; var typed = box.Text ?? "";
            await Task.Delay(160);
            if (mine != turn) return;
            var now = await _host.FindVerses(typed);
            if (mine != turn) return;
            found = now; hits.Children.Clear();
            foreach (var f in found) hits.Children.Add(Hit(MainWindow.IcoBook, _host.Place(f.Ref), f.Text, () => Take([f])));
            if (found.Count > 1) hits.Children.Add(new Button { Classes = { "primary" }, Content = L("Alle einfügen"), Margin = new(4, 6, 0, 0) });
            if (hits.Children.LastOrDefault() is Button { Classes: var k } all && k.Contains("primary")) all.Click += (_, _) => Take(found);
            if (found.Count == 0 && typed.Trim().Length > 2) hits.Children.Add(Quiet(L("Diese Stelle finde ich nicht. So geht es: Joh 3,16-18 oder Psalm 23.")));
        }
        box.TextChanged += (_, _) => _ = Look();
        box.KeyDown += async (_, e) => { if (e.Key != Key.Enter) return; e.Handled = true; ++turn; Take(await _host.FindVerses(box.Text ?? "")); };
    }

    void ShowNoteFinder()
    {
        var (box, hits) = ShowFinder(L("Notiz oder Dokument einfügen"), L("Suchen …"));
        var vault = _host.Vault();
        var docs = vault.GetDocuments().Where(d => !d.IsTemplate).ToList(); var notes = vault.GetNotes().Where(n => n.Text.Trim().Length > 0).ToList();
        void Fill()
        {
            var q = (box.Text ?? "").Trim(); hits.Children.Clear();
            bool Has(string s) => q.Length == 0 || s.Contains(q, StringComparison.CurrentCultureIgnoreCase);
            foreach (var d in docs.Where(d => Has(d.Title) || Has(d.Body)).OrderBy(d => !Has(d.Title)).Take(20)) hits.Children.Add(Hit(MainWindow.IcoDoc, d.Title, Plain(d.Body), () => { CloseFinder(); PutDocument(d); }));
            foreach (var n in notes.Select(n => (n.Text, Ref: PlaceKey(n.Ref))).Where(n => Has(n.Text) || Has(_host.Place(n.Ref))).Take(20))
                hits.Children.Add(Hit(MainWindow.IcoNote, _host.Place(n.Ref), Plain(n.Text), () => { CloseFinder(); PutNote(n.Ref); }));
            if (hits.Children.Count == 0) hits.Children.Add(Quiet(q.Length > 0 ? L("Keine Treffer.") : L("Du hast noch keine Notizen oder Dokumente.")));
        }
        box.TextChanged += (_, _) => Fill();
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter && hits.Children.OfType<Button>().FirstOrDefault() is { } first) { e.Handled = true; first.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); } };
        Fill();
    }

    static string PlaceKey(BibleStudy.Core.Models.VerseRef r) => new StudyPassage(r.Book, r.Chapter, r.Verse, r.Verse).ToString();

    // ---- the bar at what is chosen ---------------------------------------------------------------------------------------------------------

    void ShowTools()
    {
        _toolRow.Children.Clear();
        var board = _surface.Board; var chosen = _surface.Chosen;
        if (_surface.JoinNext is not null)
        {
            _toolRow.Children.Add(new TextBlock { Text = _host.Phone ? L("Tippe auf die Karte am anderen Ende.") : L("Klicke auf die Karte am anderen Ende."), Margin = new(10, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
            _toolRow.Children.Add(Tool(MainWindow.IcoClose, L("Abbrechen"), () => _surface.JoinNext = null));
        }
        else if (chosen.Count == 1 && board.Cards.TryGetValue(chosen.First(), out var card))
        {
            if (card.Kind is CanvasKind.Text or CanvasKind.Area) _toolRow.Children.Add(Tool(MainWindow.IcoNote, card.IsArea ? L("Umbenennen") : L("Bearbeiten"), () => _surface.Edit(card.Uid)));
            else if (card.Kind == CanvasKind.Picture) _toolRow.Children.Add(Tool(_host.IsHandwriting(card.Ref) ? MainWindow.IcoWrite : IcoFit, _host.IsHandwriting(card.Ref) ? L("Weiterschreiben") : L("Groß ansehen"), () => Open(card)));
            else _toolRow.Children.Add(Tool(MainWindow.IcoEnter, card.Kind == CanvasKind.Document ? L("Dokument öffnen") : L("Im Text öffnen"), () => Open(card)));
            if (!card.IsArea) _toolRow.Children.Add(Tool(IcoJoin, L("Mit einer Karte verbinden"), () => _surface.JoinNext = card.Uid));
        }
        else if (chosen.Count == 1 && board.Arrows.TryGetValue(chosen.First(), out var arrow))
        {
            _toolRow.Children.Add(Tool(IcoText, L("Beschriften"), () => _surface.Edit(arrow.Uid)));
            _toolRow.Children.Add(Tool(IcoEnds, L("Pfeilspitzen wechseln"), () =>
            {
                if (!_surface.Board.Arrows.TryGetValue(arrow.Uid, out var a)) return;
                // to the end, back to the start, both, none
                _surface.Commit(_surface.Board.With(a.Ends switch { 1 when string.CompareOrdinal(a.From, a.To) < 0 => a with { From = a.To, To = a.From }, 1 => a with { Ends = 2 }, 2 => a with { Ends = 0 }, _ => string.CompareOrdinal(a.From, a.To) < 0 ? a with { Ends = 1 } : a with { From = a.To, To = a.From, Ends = 1 } }));
            }));
        }
        if (_surface.JoinNext is null && chosen.Count > 0)
        {
            _toolRow.Children.Add(Tool(IcoColor, L("Farbe"), ShowColors));
            _toolRow.Children.Add(Tool(IcoTrash, L("Löschen"), _surface.DeleteChosen));
        }
        _tools.IsVisible = _toolRow.Children.Count > 0 && !_surface.Writing && !_finder.IsVisible;
        PlaceTools();
    }

    void ShowColors()
    {
        _toolRow.Children.Clear();
        var size = _host.Phone ? 30 : 24;
        foreach (var name in CanvasLook.Colors.Select(c => c.Name).Prepend(""))
        {
            var dot = new Border { Width = size, Height = size, CornerRadius = new(size / 2), BorderThickness = new(1.5), Background = CanvasLook.ColorOf(name) is { } c ? new SolidColorBrush(c) : Brushes.Transparent };
            dot.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
            var b = new Button { Classes = { "ghost" }, Padding = new(_host.Phone ? 7 : 5), CornerRadius = new(12), Content = dot };
            ToolTip.SetTip(b, CanvasLook.NameOf(name)); AutomationProperties.SetName(b, CanvasLook.NameOf(name));
            b.Click += (_, _) =>
            {
                var board = _surface.Board;
                foreach (var uid in _surface.Chosen)
                    if (board.Cards.TryGetValue(uid, out var card)) board = board.With(card with { Color = name });
                    else if (board.Arrows.TryGetValue(uid, out var arrow)) board = board.With(arrow with { Color = name });
                _surface.Commit(board); ShowTools();
            };
            _toolRow.Children.Add(b);
        }
        PlaceTools();
    }

    /// <summary>The bar stands above what is chosen, below it when there is no room, and always on the page.</summary>
    void PlaceTools()
    {
        if (!_tools.IsVisible) return;
        var board = _surface.Board; Rect at;
        var uids = _surface.JoinNext is { } from ? new HashSet<string> { from } : _surface.Chosen;
        if (board.Bounds(uids) is { } b) at = _surface.ToScreen(new Rect(b.X, b.Y, b.W, b.H));
        else if (uids.Select(u => board.Arrows.GetValueOrDefault(u)).FirstOrDefault(a => a is not null) is { } arrow) at = new Rect(_surface.ToScreen(CanvasLook.At(_surface.CurveOf(arrow), 0.5)), default(Size)).Inflate(14);
        else { _tools.IsVisible = false; return; }
        _tools.Measure(Size.Infinity);
        var size = _tools.DesiredSize; var room = _surface.Bounds.Size; double top = 66, bottom = room.Height - (_host.Phone ? 80 : 84); var gap = _surface.HandleOut + 12;
        var y = at.Y - gap - size.Height;
        if (y < top) y = at.Bottom + gap;
        Canvas.SetTop(_tools, Math.Clamp(y, top, Math.Max(top, bottom - size.Height)));
        Canvas.SetLeft(_tools, Math.Clamp(at.Center.X - size.Width / 2, 8, Math.Max(8, room.Width - size.Width - 8)));
    }

    void Open(CanvasCard card)
    {
        if (card.Kind == CanvasKind.Picture && _host.IsHandwriting(card.Ref)) { _ = Rewrite(card); return; }
        _surface.CommitEditor();
        _host.Open(card);
    }

    async Task Rewrite(CanvasCard card)
    {
        var uid = _open;
        if (await _host.Write(card.Ref, _title.Text ?? "") is { } id && id != card.Ref && _open == uid && _surface.Board.Cards.TryGetValue(card.Uid, out var now) && _host.Picture(id) is { } b)
            _surface.Commit(_surface.Board.With(now with { Ref = id, H = Math.Max(40, (int)Math.Round(now.W * b.PixelSize.Height / (double)b.PixelSize.Width)) }));
    }

    // ---- the picture -----------------------------------------------------------------------------------------------------------------------------

    void ExportPicture()
    {
        _surface.CommitEditor();
        var board = _surface.Board;
        if (board.Bounds() is not { } b) { _host.Say(L("Auf dieser Canvas liegt noch nichts.")); return; }
        // at most 6000 pixels on a side, whatever the size of the surface
        const int Edge = 40; double w = b.W + 2 * Edge, h = b.H + 2 * Edge; var scale = Math.Min(2, 6000 / Math.Max(w, h));
        var sheet = new Canvas { Width = w, Height = h };
        sheet.Bind(BackgroundProperty, this.GetResourceObservable("BsBackground"));
        var look = new ThemeVariantScope { RequestedThemeVariant = ActualThemeVariant, Child = sheet };
        foreach (var c in board.InOrder)
        {
            var card = new Border { Width = c.W, Height = c.H, ClipToBounds = true, BorderThickness = new(1.2), CornerRadius = new(c.IsArea ? 18 : 14), Background = CanvasLook.Ground(this, c), BorderBrush = CanvasLook.Edge(this, c), Child = Face(c), ZIndex = c.IsArea ? -1 : 10 };
            Canvas.SetLeft(card, c.X - b.X + Edge); Canvas.SetTop(card, c.Y - b.Y + Edge);
            sheet.Children.Add(card);
        }
        var arrows = new Drawn(ctx => { using (ctx.PushTransform(Matrix.CreateTranslation(Edge - b.X, Edge - b.Y))) CanvasSurface.DrawArrows(ctx, this, board); }) { Width = w, Height = h, ZIndex = 5 };
        sheet.Children.Add(arrows);
        // laid out in the window (else no styles), but outside of what is seen
        look.IsHitTestVisible = false; Canvas.SetLeft(look, -20000);
        _over.Children.Add(look);
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                var picture = new RenderTargetBitmap(new PixelSize(Math.Max(1, (int)(w * scale)), Math.Max(1, (int)(h * scale))), new Vector(96 * scale, 96 * scale));
                picture.Render(sheet);
                _host.SavePicture(picture, _title.Text is { Length: > 0 } t ? t : L("Canvas"));
            }
            finally { _over.Children.Remove(look); }
        }, DispatcherPriority.Background);
    }

    sealed class Drawn(Action<DrawingContext> draw) : Control { public override void Render(DrawingContext ctx) => draw(ctx); }
}
