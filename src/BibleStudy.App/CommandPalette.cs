using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using BibleStudy.Core.Search;

namespace BibleStudy.App;

/// <summary>One line of the palette: what kind of thing it is, its title, a line below it, the drawing beside it, the shortcut that does the same, and other words it is found by.</summary>
public sealed record PaletteItem(string Kind, string Title, string Sub, Func<Task> Run, string? Icon = null, string? Keys = null, string? Id = null, string Words = "");

/// <summary>
/// The command palette: one large field in the middle of the window over the dimmed program, below it what fits. It lies in the overlay layer
/// and is there only while it is open. The arrow keys move a soft pill over the lines, Enter opens the line, Esc or a click beside it closes.
/// What the lines are is up to the window (MainWindow.Palette.cs).
/// </summary>
public sealed class CommandPalette : Panel
{
    readonly Control _owner;
    readonly Border _shade = new() { Background = new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)) };
    readonly Border _card;
    readonly StackPanel _rows = new();
    readonly Border _pill = new() { CornerRadius = new(10), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    readonly ScrollViewer _scroll;
    readonly StackPanel _hints = new() { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new(18, 9) };
    readonly List<(PaletteItem Item, Button Row)> _items = [];
    int _selected = -1, _opening;
    bool _open, _byMouse;
    Panel? _layer;

    public TextBox Box { get; } = new() { FontSize = 19, BorderThickness = new(0), Background = Brushes.Transparent, MinHeight = 34, VerticalContentAlignment = VerticalAlignment.Center };

    /// <summary>What the lines were made for: Enter before they caught up with the typing goes by the text itself.</summary>
    public string MadeFor { get; private set; } = "";

    public event Action? Asked;                  // the text changed or the palette opened: new lines are wanted
    public event Action<PaletteItem?, string>? Chosen;   // a line (null: none) and the text that stood in the field

    public IReadOnlyList<PaletteItem> Items => [.. _items.Select(i => i.Item)];

    public CommandPalette(Control owner)
    {
        _owner = owner;
        Box.Classes.Add("aiinput");   // a field without a frame of its own, also while it has the focus
        var glass = new Icon { Data = Geometry.Parse("M11 4a7 7 0 1 0 0 14a7 7 0 1 0 0-14z M20.5 20.5l-4.6-4.6"), IconSize = 21, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center, Margin = new(18, 0, 8, 0) };
        var head = new DockPanel { Margin = new(0, 12, 14, 12), Children = { glass, Box } };
        DockPanel.SetDock(glass, Dock.Left);
        var line = new Border { Height = 1 }; var line2 = new Border { Height = 1 };
        foreach (var l in new[] { line, line2 }) l.Bind(Border.BackgroundProperty, owner.GetResourceObservable("BsBorder"));
        _pill.Bind(Border.BackgroundProperty, owner.GetResourceObservable("BsSurface2"));
        _scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new(8), Content = new Panel { Children = { _pill, _rows } } };
        var grid = new Grid { RowDefinitions = new("Auto,Auto,*,Auto,Auto") };
        void At(Control c, int row) { Grid.SetRow(c, row); grid.Children.Add(c); }
        At(head, 0); At(line, 1); At(_scroll, 2); At(line2, 3); At(_hints, 4);
        line2.Bind(IsVisibleProperty, _hints.GetObservable(IsVisibleProperty));
        _card = new Border
        {
            CornerRadius = new(18), BorderThickness = new(1), ClipToBounds = true, Child = grid,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
        };
        _card.Bind(Border.BackgroundProperty, owner.GetResourceObservable("BsSurface"));
        _card.Bind(Border.BorderBrushProperty, owner.GetResourceObservable("BsBorder"));
        _card.Bind(Border.BoxShadowProperty, owner.GetResourceObservable("Elevation3"));
        Children.Add(_shade); Children.Add(_card);

        _shade.PointerPressed += (_, e) => { e.Handled = true; IsOpen = false; };
        Box.TextChanged += (_, _) => { if (_open) Asked?.Invoke(); };
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        // a line under the resting mouse is not chosen just because the list moved below it
        _rows.PointerMoved += (_, _) => _byMouse = true;
    }

    public bool IsOpen
    {
        get => _open;
        set { if (value) Open(); else CloseIt(); }
    }

    /// <summary>The keys that work here, at the bottom (none on a phone).</summary>
    public void SetHints(params (string Key, string What)[] hints)
    {
        _hints.Children.Clear();
        _hints.IsVisible = hints.Length > 0;
        foreach (var (key, what) in hints)
            _hints.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { KeyCap(key), new TextBlock { Text = what, FontSize = 12, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center } } });
    }

    Border KeyCap(string text)
    {
        var cap = new Border { CornerRadius = new(5), BorderThickness = new(1), Padding = new(6, 1), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = text, FontSize = 11.5, Opacity = 0.75 } };
        cap.Bind(Border.BorderBrushProperty, _owner.GetResourceObservable("BsBorder"));
        cap.Bind(Border.BackgroundProperty, _owner.GetResourceObservable("BsBackground"));
        return cap;
    }

    void Open()
    {
        if (_open) { Box.Focus(); Box.SelectAll(); return; }
        if (OverlayLayer.GetOverlayLayer(_owner) is not { } layer) return;
        _open = true; _opening++; _byMouse = false;
        (Parent as Panel)?.Children.Remove(this);
        _layer = layer;
        layer.SizeChanged += OnLayerSize;
        Fit(layer.Bounds.Size);
        layer.Children.Add(this);
        Box.Text = "";
        IsHitTestVisible = true;
        _card.RenderTransformOrigin = new RelativePoint(0.5, 0, RelativeUnit.Relative);
        if (Motion.Enabled())
        {
            _shade.Transitions = null; _shade.Opacity = 0;
            _shade.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = Motion.D(200), Easing = new CubicEaseOut() }];
            _card.Transitions = null;
            Motion.Present(_card, 0.94, -14);
            Dispatcher.UIThread.Post(() => { if (_open) _shade.Opacity = 1; }, DispatcherPriority.Background);
        }
        else { _shade.Transitions = _card.Transitions = null; _shade.Opacity = _card.Opacity = 1; _card.RenderTransform = null; }
        Asked?.Invoke();
        Dispatcher.UIThread.Post(() => { if (_open) Box.Focus(); }, DispatcherPriority.Input);
    }

    void CloseIt()
    {
        if (!_open) return;
        _open = false;
        var time = ++_opening;
        IsHitTestVisible = false;   // what lies below can be used at once, while the card still fades
        if (_layer is { } l) l.SizeChanged -= OnLayerSize;
        if (IsKeyboardFocusWithin) _owner.Focus();
        void Gone() { if (time == _opening) (Parent as Panel)?.Children.Remove(this); }
        if (!Motion.Enabled()) { Gone(); return; }
        _card.Transitions =
        [
            new DoubleTransition { Property = OpacityProperty, Duration = Motion.D(130), Easing = new CubicEaseIn() },
            new TransformOperationsTransition { Property = RenderTransformProperty, Duration = Motion.D(150), Easing = new CubicEaseIn() },
        ];
        _card.Opacity = 0; _shade.Opacity = 0;
        _card.RenderTransform = TransformOperations.Parse(FormattableString.Invariant($"translateY({Motion.A(-8)}px) scale({Motion.S(0.97)})"));
        DispatcherTimer.RunOnce(Gone, Motion.Ms(210));
    }

    void OnLayerSize(object? sender, SizeChangedEventArgs e) => Fit(e.NewSize);

    void Fit(Size size)
    {
        Width = size.Width; Height = size.Height;
        var small = size.Width < 700;
        var top = small ? Math.Max(12, TopLevel.GetTopLevel(_owner)?.InsetsManager?.SafeAreaPadding.Top ?? 0) + 8 : Math.Max(24, size.Height * 0.12);
        _card.Width = Math.Max(0, Math.Min(680, size.Width - (small ? 20 : 80)));
        _card.Margin = new(0, top, 0, 0);
        // (on a phone the keyboard takes the lower half)
        _card.MaxHeight = Math.Max(180, small ? size.Height * 0.5 : Math.Min(620, size.Height - top - 40));
    }

    /// <summary>New lines; a heading stands above the first of each kind. The chosen line stays the same thing when it is still there.</summary>
    public void Show(IReadOnlyList<PaletteItem> items, string typed)
    {
        var fresh = typed != MadeFor || _items.Count == 0;
        var kept = !fresh && _selected > 0 && _selected < _items.Count ? _items[_selected].Item : null;
        MadeFor = typed;
        _rows.Children.Clear(); _items.Clear();
        string? kind = null;
        foreach (var item in items)
        {
            if (item.Kind != kind)
            {
                kind = item.Kind;
                _rows.Children.Add(new TextBlock { Text = kind, FontSize = 12, FontWeight = FontWeight.SemiBold, Opacity = 0.55, Margin = new(12, _items.Count == 0 ? 4 : 12, 0, 4) });
            }
            var row = Row(item, typed);
            _items.Add((item, row));
            _rows.Children.Add(row);
        }
        _selected = -1;
        _pill.Tag = null;   // the first place of the pill is a jump, not a flight across the list
        var at = kept is null ? 0 : Math.Max(0, _items.FindIndex(i => i.Item.Kind == kept.Kind && i.Item.Title == kept.Title));
        if (fresh) _scroll.Offset = default;
        // (the places of the lines are known after the layout)
        Dispatcher.UIThread.Post(() => { if (_selected < 0) Select(at, scroll: at > 0); }, DispatcherPriority.Loaded);
    }

    Button Row(PaletteItem item, string typed)
    {
        var icon = new Icon { Data = Geometry.Parse(item.Icon ?? "M9 18l6-6-6-6"), IconSize = 17, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        icon.Bind(TextElement.ForegroundProperty, _owner.GetResourceObservable("BsAccent"));
        var mark = new Border { Width = 32, Height = 32, CornerRadius = new(9), Child = icon, Margin = new(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        mark.Bind(Border.BackgroundProperty, _owner.GetResourceObservable("BsBackground"));
        var title = new TextBlock { FontSize = 14.5, TextTrimming = TextTrimming.CharacterEllipsis };
        var pos = 0;
        foreach (var (start, length) in PaletteRank.Hits(item.Title, typed))
        {
            if (start > pos) title.Inlines!.Add(new Run(item.Title[pos..start]));
            title.Inlines!.Add(new Run(item.Title.Substring(start, length)) { FontWeight = FontWeight.Bold });
            pos = start + length;
        }
        if (pos < item.Title.Length) title.Inlines!.Add(new Run(item.Title[pos..]));
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title } };
        if (item.Sub.Length > 0) texts.Children.Add(new TextBlock { Text = item.Sub, Classes = { "caption" }, TextTrimming = TextTrimming.CharacterEllipsis });
        var line = new DockPanel { Children = { mark } };
        DockPanel.SetDock(mark, Dock.Left);
        if (item.Keys is { Length: > 0 } keys)
        {
            var cap = KeyCap(keys); cap.Margin = new(10, 0, 0, 0);
            DockPanel.SetDock(cap, Dock.Right);
            line.Children.Add(cap);
        }
        line.Children.Add(texts);
        var row = new Button { Classes = { "paletterow" }, Focusable = false, Content = line, MinHeight = 44, Padding = new(8, 5), CornerRadius = new(10), Background = Brushes.Transparent, BorderThickness = new(0), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        foreach (var key in new[] { "ButtonBackgroundPointerOver", "ButtonBackgroundPressed" }) row.Resources[key] = Brushes.Transparent;   // the pill shows where one is
        Avalonia.Automation.AutomationProperties.SetName(row, item.Title);
        row.PointerMoved += (_, e) => { if (_byMouse && e.Pointer.Type != PointerType.Touch) Select(IndexOf(row), scroll: false); };
        row.Click += (_, _) => Take(IndexOf(row));
        return row;
    }

    int IndexOf(Button row) => _items.FindIndex(i => i.Row == row);

    void Select(int index, bool scroll)
    {
        if (_items.Count == 0) { _selected = -1; _pill.Opacity = 0; return; }
        index = Math.Clamp(index, 0, _items.Count - 1);
        if (index == _selected) return;
        _selected = index;
        var row = _items[index].Row;
        if (row.TranslatePoint(default, _rows) is { } p) Motion.Glide(_pill, new Rect(p, row.Bounds.Size));
        if (scroll) { if (index == 0) _scroll.Offset = default; else row.BringIntoView(); }
    }

    void Take(int index)
    {
        var item = index >= 0 && index < _items.Count ? _items[index].Item : null;
        var text = Box.Text?.Trim() ?? "";
        if (text != MadeFor) item = null;
        IsOpen = false;
        Chosen?.Invoke(item, text);
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (!_open) return;
        switch (e.Key)
        {
            case Key.Down: Move(1); break;
            case Key.Up: Move(-1); break;
            case Key.PageDown: Move(8); break;
            case Key.PageUp: Move(-8); break;
            case Key.Tab: Move(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1); break;   // the focus stays in the field
            case Key.Enter: Take(_selected < 0 ? 0 : _selected); break;
            case Key.Escape: if (Box.Text is { Length: > 0 }) Box.Text = ""; else IsOpen = false; break;
            default: return;
        }
        e.Handled = true;
    }

    void Move(int by)
    {
        _byMouse = false;
        // one step beyond the end begins again at the other one
        var to = _selected + by;
        if (Math.Abs(by) == 1 && _items.Count > 0) to = (to + _items.Count) % _items.Count;
        Select(to, scroll: true);
    }
}
