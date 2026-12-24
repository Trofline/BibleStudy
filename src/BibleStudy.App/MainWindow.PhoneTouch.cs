using System.Runtime.CompilerServices;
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
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// The finger on a phone (and a tablet): rows and pictures that scroll sideways inside a page that scrolls up and down, the signs that
/// show there is more to the right, text that is selected by accident while scrolling, and the head of the search that takes the room
/// of the hits.
/// </summary>
public partial class MainWindow
{
    void InitTouch()
    {
        InstallAxisLock();
        InstallScrollHints();
        GuardTextDrag();
        InstallSearchFold();
        // a swipe glides on in even steps, one per refresh of the screen (Design/EvenFling.cs)
        if (TopLevel.GetTopLevel(this) is { } top) EvenFling.Install(top);
        else AttachedToVisualTree += (_, _) => { if (TopLevel.GetTopLevel(this) is { } t) EvenFling.Install(t); };
    }

    // ---- sideways or up and down ----------------------------------------------------------------------------------------------------

    sealed class AxisDrag
    {
        public required ScrollViewer Scroller { get; init; }
        public required IPointer Pointer { get; init; }
        public Point Start { get; set; }
        public double Base { get; set; }
        public bool Sideways { get; set; }
        public readonly List<(long Time, double X)> Samples = [];
    }

    AxisDrag? _axis;
    int _flingRun;

    /// <summary>
    /// A row or a picture that scrolls sideways inside a page that scrolls up and down (the tree of a sentence, the bars of the grammar
    /// search, the tabs of an area): Avalonia gives the finger to whichever of the two moves 5 px first. A thumb never moves exactly
    /// sideways, so the page took it after a little shake up or down, and the row could hardly be moved. Here the direction is decided
    /// once, by the larger of the two movements: sideways moves only the row, up and down only the page.
    /// </summary>
    void InstallAxisLock()
    {
        AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs e) =>
        {
            _axis = null;
            if (e.Pointer.Type != PointerType.Touch || e.Source is not Visual v) return;
            _flingRun++;   // a finger on the screen stops a row that still glides
            if (v.FindAncestorOfType<Slider>(true) is not null || v.FindAncestorOfType<TextBox>(true) is not null || v.FindAncestorOfType<ScrollBar>(true) is not null) return;
            if (SidewaysScroller(v) is not { } sv) return;
            MuteOwnRecognizer(sv);
            _axis = new AxisDrag { Scroller = sv, Pointer = e.Pointer, Start = e.GetPosition(this), Base = sv.Offset.X };
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        AddHandler(PointerMovedEvent, (object? _, PointerEventArgs e) =>
        {
            if (_axis is not { } a || e.Pointer != a.Pointer) return;
            var p = e.GetPosition(this);
            var dx = p.X - a.Start.X; var dy = p.Y - a.Start.Y;
            if (!a.Sideways)
            {
                if (Math.Abs(dy) >= 14 && Math.Abs(dy) > Math.Abs(dx) * 1.2)
                {
                    // up or down: the page scrolls as before (its own recognizer still knows where the finger went down)
                    if (e.Pointer is Pointer pt) pt.IsGestureRecognitionSkipped = false;
                    _axis = null;
                    return;
                }
                if (Math.Abs(dx) >= 10 && Math.Abs(dx) >= Math.Abs(dy))
                {
                    a.Sideways = true;
                    a.Start = p;
                    a.Base = a.Scroller.Offset.X;
                    e.Pointer.Capture(a.Scroller);   // a button under the finger is not pressed any more, the page does not take the finger
                }
                else
                {
                    // not decided yet: the page must not start to scroll on a small shake
                    if (Math.Abs(dx) + Math.Abs(dy) > 3) e.PreventGestureRecognition();
                    return;
                }
            }
            var sv = a.Scroller;
            var max = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
            sv.Offset = new Vector(Math.Clamp(a.Base - (p.X - a.Start.X), 0, max), sv.Offset.Y);
            var now = Environment.TickCount64;
            a.Samples.Add((now, p.X));
            a.Samples.RemoveAll(s => now - s.Time > 100);
            e.PreventGestureRecognition();
            e.Handled = true;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        AddHandler(PointerReleasedEvent, (object? _, PointerReleasedEventArgs e) =>
        {
            if (_axis is not { } a || e.Pointer != a.Pointer) return;
            _axis = null;
            if (!a.Sideways) return;
            e.PreventGestureRecognition();
            e.Handled = true;
            e.Pointer.Capture(null);
            // the row glides on, as a page does after a quick swipe
            if (a.Samples.Count >= 2 && a.Samples[^1].Time - a.Samples[0].Time is var ms and > 0)
            {
                var speed = (a.Samples[^1].X - a.Samples[0].X) / ms;   // px per ms
                if (Math.Abs(speed) > 0.25) Glide(a.Scroller, -speed);
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    static readonly ConditionalWeakTable<ScrollViewer, object> MutedScrollers = new();

    /// <summary>
    /// The row's own scrolling by the finger starts after 5 px sideways. Once up and down was decided that took the finger from the page
    /// after all (a thumb moving down drifts a few px sideways). The row is moved here instead, so its own start is set out of reach.
    /// </summary>
    static void MuteOwnRecognizer(ScrollViewer sv)
    {
        if (MutedScrollers.TryGetValue(sv, out _)) return;
        var presenter = sv.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ScrollContentPresenter>().FirstOrDefault();
        if (presenter is null) return;
        MutedScrollers.AddOrUpdate(sv, sv);
        foreach (var r in presenter.GestureRecognizers.OfType<Avalonia.Input.GestureRecognizers.ScrollGestureRecognizer>()) r.ScrollStartDistance = 100_000;
    }

    /// <summary>The scroller that moves only sideways and holds what the finger is on (null when the first one around it also scrolls up and down).</summary>
    static ScrollViewer? SidewaysScroller(Visual v)
    {
        foreach (var sv in v.GetSelfAndVisualAncestors().OfType<ScrollViewer>())
        {
            var wide = sv.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled && sv.Extent.Width > sv.Viewport.Width + 1;
            var tall = sv.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled && sv.Extent.Height > sv.Viewport.Height + 1;
            if (wide && !tall) return sv;
            if (tall) return null;   // a list or a page: it scrolls by itself (also in both directions)
        }
        return null;
    }

    /// <summary>Lets a row glide on after a swipe and slow down, frame by frame (as fast as the screen draws, 120 Hz where it can).</summary>
    void Glide(ScrollViewer sv, double speed)
    {
        var run = ++_flingRun;
        var top = TopLevel.GetTopLevel(this);
        if (top is null) return;
        TimeSpan? last = null;
        void Frame(TimeSpan frame)
        {
            if (run != _flingRun) return;
            var now = FrameClock.Phone(frame);   // the screen's refresh, so every shown step has an even size
            var dt = last is { } l ? Math.Clamp((now - l).TotalMilliseconds, 1, 50) : 16;
            last = now;
            var max = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
            var x = Math.Clamp(sv.Offset.X + speed * dt, 0, max);
            sv.Offset = new Vector(x, sv.Offset.Y);
            speed *= Math.Pow(0.996, dt);
            if (Math.Abs(speed) < 0.02 || x <= 0 || x >= max) return;
            top.RequestAnimationFrame(Frame);
        }
        top.RequestAnimationFrame(Frame);
    }

    // ---- "there is more to the right" ------------------------------------------------------------------------------------------------

    static readonly ConditionalWeakTable<ScrollViewer, ScrollHint> Hints = new();
    static readonly ConditionalWeakTable<ScrollViewer, object> NoHints = new();
    static bool _scrollHintsHooked;

    /// <summary>A row that scrolls sideways shows nothing of the rest: the row is simply cut at the edge. Mark it so it shows no arrow (it has its own).</summary>
    static void NoScrollHint(ScrollViewer sv) => NoHints.AddOrUpdate(sv, sv);

    /// <summary>
    /// Every row and picture that scrolls only sideways shows a small round arrow at the edge where there is more (right, and left once
    /// it was moved). Its scroll bar goes: it lay over the bars of a chart and was the only sign, and a thin one.
    /// </summary>
    static void InstallScrollHints()
    {
        if (_scrollHintsHooked) return;
        _scrollHintsHooked = true;
        ScrollViewer.ScrollChangedEvent.AddClassHandler<ScrollViewer>((sv, _) => UpdateScrollHint(sv));
        Visual.BoundsProperty.Changed.AddClassHandler<ScrollViewer>((sv, _) => UpdateScrollHint(sv));
    }

    static void UpdateScrollHint(ScrollViewer sv)
    {
        if (NoHints.TryGetValue(sv, out _)) return;
        var room = sv.Extent.Width - sv.Viewport.Width;
        var sideways = sv.Viewport.Width > 0 && sv.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled && room > 2
            && !(sv.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled && sv.Extent.Height > sv.Viewport.Height + 2);
        Hints.TryGetValue(sv, out var hint);
        if (!sideways) { hint?.Show(false, false); return; }
        if (hint is null)
        {
            hint = new ScrollHint();
            Hints.AddOrUpdate(sv, hint);
            if (sv.HorizontalScrollBarVisibility is ScrollBarVisibility.Auto or ScrollBarVisibility.Visible) sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
        }
        hint.Show(sv.Offset.X > 2, sv.Offset.X < room - 2);
        // not at once: this may run while the row is being laid out, when its children must not change
        if (!sv.IsVisualAncestorOf(hint)) Dispatcher.UIThread.Post(() => PlaceScrollHint(sv, hint), DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Puts the arrows into the row itself, over its content. They used to lie in the adorner layer of the window, which is above everything:
    /// a sheet that came up over the start page, or the bar the page scrolls under, had the arrows of the row below on top of it.
    /// As a part of the row they are covered, cut off, faded and hidden together with it, whatever comes over it.
    /// </summary>
    static void PlaceScrollHint(ScrollViewer sv, ScrollHint hint)
    {
        var presenter = sv.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ScrollContentPresenter>().FirstOrDefault();
        if (presenter?.GetVisualParent() is not Grid grid || hint.Parent == grid) return;
        (hint.Parent as Panel)?.Children.Remove(hint);   // the row got a new template
        Grid.SetRowSpan(hint, Math.Max(1, grid.RowDefinitions.Count));
        Grid.SetColumnSpan(hint, Math.Max(1, grid.ColumnDefinitions.Count));
        grid.Children.Add(hint);
    }

    /// <summary>The two round arrows over a row that scrolls sideways; they let the finger through.</summary>
    sealed class ScrollHint : Grid
    {
        readonly Border _left, _right;

        public ScrollHint()
        {
            IsHitTestVisible = false;
            _left = Chip("M15 18l-6-6 6-6", HorizontalAlignment.Left);
            _right = Chip("M9 6l6 6-6 6", HorizontalAlignment.Right);
            Children.Add(_left);
            Children.Add(_right);
            Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsText"));   // the colour of the signs, whatever the row around them has
        }

        /// <summary>The arrows ask for no room: a low row must not grow because of them.</summary>
        protected override Size MeasureOverride(Size constraint) { base.MeasureOverride(constraint); return default; }

        static Border Chip(string path, HorizontalAlignment side)
        {
            var chip = new Border
            {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(13), HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0), Opacity = 0, BorderThickness = new Thickness(1),
                BoxShadow = BoxShadows.Parse("0 1 6 0 #55000000"),
                Child = new Icon { Data = Geometry.Parse(path), IconSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(180), Easing = new CubicEaseOut() }],
            };
            chip.Bind(Border.BackgroundProperty, chip.GetResourceObservable("BsSurface"));
            chip.Bind(Border.BorderBrushProperty, chip.GetResourceObservable("BsBorder"));
            return chip;
        }

        public void Show(bool left, bool right)
        {
            _left.Opacity = left ? 0.94 : 0;
            _right.Opacity = right ? 0.94 : 0;
        }
    }

    // ---- a long explanation that opens with a tap ---------------------------------------------------------------------------------

    /// <summary>
    /// On a phone a long explanation above a tool shows its first lines and "Mehr anzeigen" below them (a tap on the text opens it too):
    /// cut with "…" and nothing else, the rest of it was simply gone. On a computer it is shown whole.
    /// </summary>
    Control FoldableText(TextBlock text, int lines = 3)
    {
        if (!IsPhone) return text;
        text.MaxLines = lines;
        text.TextTrimming = TextTrimming.WordEllipsis;
        var more = new Button { Classes = { "ghost" }, Content = L("Mehr anzeigen"), Padding = new Thickness(0, 2), HorizontalAlignment = HorizontalAlignment.Left, FontSize = 12.5 };
        more.Bind(Button.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        void Toggle()
        {
            var open = text.MaxLines != 0;
            text.MaxLines = open ? 0 : lines;
            text.TextTrimming = open ? TextTrimming.None : TextTrimming.WordEllipsis;
            more.Content = open ? L("Weniger anzeigen") : L("Mehr anzeigen");
        }
        more.Click += (_, _) => Toggle();
        text.Tapped += (_, _) => Toggle();
        return new StackPanel { Children = { text, more } };
    }

    // ---- no text selected by a scrolling finger ----------------------------------------------------------------------------------------

    /// <summary>
    /// Text that can be selected (the synopsis, commentaries, answers) selected whatever the finger passed over before the page began to
    /// scroll: a grey block stayed in the middle of the text. A finger does not drag a selection there (a double tap still selects a word);
    /// the reader has its own way of choosing words and verses with the finger and is left alone.
    /// </summary>
    void GuardTextDrag()
    {
        AddHandler(PointerMovedEvent, (object? _, PointerEventArgs e) =>
        {
            if (e.Pointer.Type == PointerType.Touch && e.Pointer.Captured is SelectableTextBlock { Tag: not CellInfo }) e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    // ---- the head of the search folds away -----------------------------------------------------------------------------------------

    bool _searchFolded;

    /// <summary>
    /// On a phone the head of the search (box, filters, forms, books, the choice of the view) took half of the screen, and the hits got the
    /// rest. Scrolling down the hits folds it to the search box; at the top of the hits (or a tap in the box) it opens again.
    /// </summary>
    void InstallSearchFold()
    {
        void OnScroll(object? _, ScrollChangedEventArgs e)
        {
            if (!_phone || Math.Abs(e.OffsetDelta.Y) < 0.5 || e.Source is not ScrollViewer sv) return;
            if (!_searchFolded && e.OffsetDelta.Y > 0 && sv.Offset.Y > 40)
            {
                // only when the hits are long enough: else folding gives them room, they go back to the top and it opens again
                var saved = SearchTopScroll.Bounds.Height - FoldedSearchHeight();
                if (sv.Extent.Height - sv.Viewport.Height > saved + 120) FoldSearch(true);
            }
            else if (_searchFolded && sv.Offset.Y <= 1) FoldSearch(false);
        }
        SearchList.AddHandler(ScrollViewer.ScrollChangedEvent, OnScroll);
        SearchAlt.AddHandler(ScrollViewer.ScrollChangedEvent, OnScroll);
        SearchBox.GotFocus += (_, _) => { if (_searchFolded) FoldSearch(false); };
        SearchTopScroll.Transitions = [new DoubleTransition { Property = Layoutable.MaxHeightProperty, Duration = TimeSpan.FromMilliseconds(220), Easing = new CubicEaseOut() }];
    }

    double FoldedSearchHeight() => (SearchBox.Parent as Control)?.Bounds.Height + 2 ?? 48;

    void FoldSearch(bool fold)
    {
        _searchFolded = fold;
        if (fold) SearchTopScroll.Offset = default;
        FitSearchTop();
    }

    /// <summary>The head of the search: at most a little over half of the side panel, or only the search box while it is folded.</summary>
    void FitSearchTop()
    {
        // without hits below, the cards of the head may take all the room
        var full = Math.Max(160, SearchDock.Bounds.Height * (_searchStart ? 1 : 0.55));
        var target = _searchFolded && _phone ? FoldedSearchHeight() : full;
        if (double.IsInfinity(SearchTopScroll.MaxHeight) || double.IsNaN(SearchTopScroll.MaxHeight))
        {
            // the first height without a transition: there is nothing to slide from
            var t = SearchTopScroll.Transitions;
            SearchTopScroll.Transitions = null;
            SearchTopScroll.MaxHeight = target;
            SearchTopScroll.Transitions = t;
        }
        else SearchTopScroll.MaxHeight = target;
    }
}
