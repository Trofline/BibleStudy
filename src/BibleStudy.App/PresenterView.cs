using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BibleStudy.Core;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// The speaker's view of a presentation: what the listeners see now (one can point and draw on it), what comes next, the notes, how long one
/// has been speaking, and all slides to jump to. It stands as a column beside the text, so one goes on working in the program, or fills the
/// window. Everything it does goes through the actions the main window sets.
/// </summary>
public sealed class PresenterView : UserControl
{
    public const double ColumnWidth = 372;

    public Action<int> Step = _ => { };
    public Action<ProjectorWindow.Cover> Hide = _ => { };
    public Action End = () => { }, Fold = () => { }, Enlarge = () => { }, ShowChosen = () => { }, AddShown = () => { }, FromStart = () => { };
    public Action<bool> Follow = _ => { }, ShowOwn = _ => { };
    public Action<double> NoteSize = _ => { };
    public Action<Control> More = _ => { };
    public Action<int> OwnPick = _ => { }, OwnRemove = _ => { };
    public Action<int, int> OwnMove = (_, _) => { };
    public Action NoteLeft = () => { };

    readonly ShowBoard _board;
    readonly SlideView _now, _next;
    readonly Panel _nowPage, _nextPage;
    readonly Border _nowCard, _nextCard;
    readonly TextBlock _place = new() { FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _count = new() { Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _nextPlace = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _nextText = new() { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, MaxLines = 4, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _ran = new() { FontSize = 26, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }, _clock = new() { FontSize = 15, VerticalAlignment = VerticalAlignment.Center }, _timer = new() { Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center };
    readonly Button _pause, _black, _white, _large;
    readonly Border _covered;
    readonly TextBlock _coveredText = new() { Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, FontSize = 13 };
    readonly List<(Button Button, ShowBoard.Tool Tool)> _tools = [];
    readonly StackPanel _inks = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    readonly SelectableTextBlock _notes = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBox _ownNote = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 64 };
    readonly TextBlock _noNotes = new() { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
    readonly Button _chapterTab, _ownTab, _chosen;
    readonly CheckBox _follow;
    readonly StackPanel _cards = new() { Spacing = 2 };
    readonly ScrollViewer _cardScroll;
    readonly ButtonRow _ownButtons;
    readonly Control _head, _time, _controls, _nextPart, _notesPart, _stripHead;
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly System.Diagnostics.Stopwatch _watch = System.Diagnostics.Stopwatch.StartNew();
    ShowSlide? _own;
    bool _filling;
    IReadOnlyList<ShowCard> _chapterCards = [];
    IReadOnlyList<ShowSlide> _ownSlides = [];
    int _ownAt = -1;
    bool _ownShown;

    /// <summary>The timer of the program that is running, if there is one ("12:30").</summary>
    public Func<string> TimerText = () => "";
    public bool Large { get; private set; }

    static Button Tool(string path, string tip, Action act, double size = 17)
    {
        var b = new Button { Classes = { "tool" }, Width = 34, Height = 32, Focusable = false, Content = new Icon { Data = Geometry.Parse(path), IconSize = size } };
        ToolTip.SetTip(b, tip); Avalonia.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => act();
        return b;
    }

    static TextBlock Head(string text) => new() { Text = text, Classes = { "eyebrow" }, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>A small screen: the slide is laid out as on a real one and shrunk.</summary>
    static (SlideView, Panel, Border) Screen(FontFamily font, ShowBoard? board, double radius)
    {
        var view = new SlideView(font, board, small: true);
        var page = new Panel { Width = 1920, Height = ShowBoard.Height, Children = { view } };
        var card = new Border { CornerRadius = new(radius), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = new Viewbox { Stretch = Stretch.Uniform, Child = page } };
        return (view, page, card);
    }

    public PresenterView(FontFamily font, ShowBoard board, double noteSize, bool follows)
    {
        _board = board;
        Focusable = true;
        this.Bind(BackgroundProperty, this.GetResourceObservable("BsSurface"));

        // ---- the head
        _large = Tool(ProjectorWindow.IcoFull, L("Referentenansicht groß / als Spalte"), () => Enlarge());
        var fold = Tool("M9 6l6 6-6 6", L("Referentenansicht einklappen (die Präsentation läuft weiter)"), () => Fold());
        var end = new Button { Content = L("Beenden"), Focusable = false, MinHeight = 0, Height = 32, Padding = new(12, 0), VerticalContentAlignment = VerticalAlignment.Center, Margin = new(6, 0, 0, 0) };
        ToolTip.SetTip(end, L("Präsentation beenden"));
        end.Click += (_, _) => End();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { _large, fold, end } };
        DockPanel.SetDock(buttons, Dock.Right);
        _head = new DockPanel { Children = { buttons, new TextBlock { Text = L("Präsentation"), Classes = { "h3" }, VerticalAlignment = VerticalAlignment.Center } } };

        // ---- the time
        _pause = Tool("M8 5v14 M16 5v14", L("Zeit anhalten / weiter"), () => { if (_watch.IsRunning) _watch.Stop(); else _watch.Start(); Tick(); }, 15);
        var reset = Tool("M3 12a9 9 0 1 0 3-6.7 M3 4v5h5", L("Zeit wieder auf null"), () => { if (_watch.IsRunning) _watch.Restart(); else _watch.Reset(); Tick(); }, 15);
        DockPanel.SetDock(_clock, Dock.Right); DockPanel.SetDock(_timer, Dock.Right);
        _clock.Margin = new(10, 0, 0, 0);
        ToolTip.SetTip(_clock, L("Uhrzeit")); ToolTip.SetTip(_ran, L("So lange läuft die Präsentation"));
        _ran.FontFeatures = _clock.FontFeatures = FontFeatureCollection.Parse("tnum");
        _time = new DockPanel { Children = { _clock, _timer, new StackPanel { Orientation = Orientation.Horizontal, Children = { _ran, new Border { Width = 8 }, _pause, reset } } } };

        // ---- what the listeners see
        (_now, _nowPage, _nowCard) = Screen(font, board, 12);
        _covered = new Border { IsVisible = false, IsHitTestVisible = false, CornerRadius = new(14), Padding = new(12, 5), Background = new SolidColorBrush(Color.Parse("#C23A2B")), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 10, 0, 0), Child = _coveredText };

        // ---- on, back, black, tools
        Button Big(string text, string path, bool left, Action act)
        {
            var icon = new Icon { Data = Geometry.Parse(path), IconSize = 16, VerticalAlignment = VerticalAlignment.Center };
            var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
            var b = new Button { Focusable = false, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 38, Margin = default, VerticalContentAlignment = VerticalAlignment.Center,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { left ? icon : label, left ? label : icon } } };
            b.Click += (_, _) => act();
            return b;
        }
        var back = Big(L("Zurück"), "M15 18l-6-6 6-6", true, () => Step(-1)); var on = Big(L("Weiter"), "M9 18l6-6-6-6", false, () => Step(1));
        on.Classes.Add("primary");
        ToolTip.SetTip(back, L("Bild auf")); ToolTip.SetTip(on, L("Bild ab oder ein Presenter"));
        Grid.SetColumn(on, 1);
        var steps = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8, Children = { back, on } };
        var tools = new WrapPanel { ItemSpacing = 1, LineSpacing = 2 };
        void T(string path, string tip, ShowBoard.Tool tool)
        {
            var b = Tool(path, tip, () => board.Mode = board.Mode == tool ? ShowBoard.Tool.Arrow : tool);
            _tools.Add((b, tool)); tools.Children.Add(b);
        }
        T(ProjectorWindow.IcoLaser, L("Zeiger: ein roter Punkt"), ShowBoard.Tool.Laser);
        T(ProjectorWindow.IcoPen, L("Stift"), ShowBoard.Tool.Pen);
        T(ProjectorWindow.IcoMarker, L("Textmarker"), ShowBoard.Tool.Marker);
        T(ProjectorWindow.IcoEraser, L("Radierer: nimmt ganze Striche weg"), ShowBoard.Tool.Eraser);
        tools.Children.Add(Tool(ProjectorWindow.IcoWipe, L("Zeichnung löschen"), board.Clear));
        tools.Children.Add(new Border { Width = 10 });
        _black = Tool(ProjectorWindow.IcoBlack, L("Schwarz an/aus"), () => Hide(ProjectorWindow.Cover.Black));
        _white = Tool("M12 7a5 5 0 1 0 0 10a5 5 0 1 0 0-10z M12 1v2 M12 21v2 M1 12h2 M21 12h2 M4.2 4.2l1.4 1.4 M18.4 18.4l1.4 1.4 M4.2 19.8l1.4-1.4 M18.4 5.6l1.4-1.4", L("Weiß an/aus"), () => Hide(ProjectorWindow.Cover.White));
        var more = Tool("M5 12h.01 M12 12h.01 M19 12h.01", L("Schrift, Hintergrund und Bildschirm"), () => { });
        more.Click += (_, _) => More(more);
        tools.Children.AddRange([_black, _white, more]);
        foreach (var ink in ShowBoard.Inks)
        {
            var b = new Button { Classes = { "ghost" }, Width = 32, Height = 30, MinHeight = 0, Padding = new(0), Focusable = false, Tag = ink, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Content = new Border { Width = 24, Height = 24, CornerRadius = new(12), BorderThickness = new(2), Padding = new(3), Child = new Border { CornerRadius = new(8), Background = new SolidColorBrush(ink), BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 128, 128, 128)), BorderThickness = new(1) } } };
            Avalonia.Automation.AutomationProperties.SetName(b, L("Farbe"));
            b.Click += (_, _) => board.Ink = ink;
            _inks.Children.Add(b);
        }
        DockPanel.SetDock(_count, Dock.Right);
        _follow = new CheckBox { Content = L("Auswahl im Text gleich zeigen"), IsChecked = follows, Focusable = false };
        ToolTip.SetTip(_follow, L("An: Was du im Text wählst, einen Vers, mehrere oder einzelne Wörter, sehen alle sofort. Aus: Du kannst in Ruhe nachschlagen und zeigst es mit dem Knopf daneben."));
        _chosen = new Button { Content = L("Auswahl zeigen"), Focusable = false, IsVisible = !follows, MinHeight = 0, Height = 32, Padding = new(12, 0), VerticalContentAlignment = VerticalAlignment.Center, Margin = default };
        _chosen.Click += (_, _) => ShowChosen();
        _follow.IsCheckedChanged += (_, _) => { _chosen.IsVisible = _follow.IsChecked != true; Follow(_follow.IsChecked == true); };
        DockPanel.SetDock(_chosen, Dock.Right);
        _controls = new StackPanel { Spacing = 8, Children = { new DockPanel { Children = { _count, _place } }, steps, tools, _inks, new DockPanel { Children = { _chosen, _follow } } } };

        // ---- what comes next
        (_next, _nextPage, _nextCard) = Screen(font, null, 8);
        _nextPart = new Panel();

        // ---- the notes
        Button Letter(string text, string tip, double by)
        {
            var b = new Button { Classes = { "tool" }, Width = 32, Height = 28, Focusable = false, Content = new TextBlock { Text = text, FontSize = 13, FontWeight = FontWeight.SemiBold } };
            ToolTip.SetTip(b, tip); Avalonia.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => { SetNoteSize(_notes.FontSize + by); NoteSize(_notes.FontSize); };
            return b;
        }
        var letters = new StackPanel { Orientation = Orientation.Horizontal, Children = { Letter("A−", L("Notizen kleiner"), -1), Letter("A+", L("Notizen größer"), 1) } };
        DockPanel.SetDock(letters, Dock.Right);
        _ownNote.PlaceholderText = L("Was du zu dieser Folie sagen willst. Nur du siehst es.");
        _ownNote.TextChanged += (_, _) => { if (!_filling && _own is { } s) s.Note = _ownNote.Text ?? ""; };
        TreeSafe.OnLeave(_ownNote, () => NoteLeft());
        _notesPart = new StackPanel { Spacing = 6, Children = { new DockPanel { Children = { letters, Head(L("NOTIZEN")) } }, _ownNote, _notes, _noNotes } };
        SetNoteSize(noteSize);

        // ---- all slides
        _chapterTab = new Button { Classes = { "seg" }, Focusable = false }; _ownTab = new Button { Classes = { "seg" }, Focusable = false };
        ToolTip.SetTip(_ownTab, L("Folien, die du dir zurechtgelegt hast. „Weiter“ geht dann durch diese Liste."));
        _chapterTab.Click += (_, _) => ShowOwn(false); _ownTab.Click += (_, _) => ShowOwn(true);
        var add = new Button { Content = L("Diese Folie dazu"), Focusable = false, Classes = { "seg" } }; var start = new Button { Content = L("Von vorn"), Focusable = false, Classes = { "seg" } };
        ToolTip.SetTip(add, L("Legt das, was gerade zu sehen ist, zu deinen Folien")); ToolTip.SetTip(start, L("Zeigt die erste deiner Folien"));
        add.Click += (_, _) => AddShown(); start.Click += (_, _) => FromStart();
        _ownButtons = new ButtonRow { Children = { add, start } };
        _stripHead = new StackPanel { Spacing = 6, Children = { new WrapPanel { Children = { _chapterTab, _ownTab } }, _ownButtons } };
        _cardScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _cards };

        void ToolChanged()
        {
            foreach (var (b, tool) in _tools) Lit(b, board.Mode == tool);
            _inks.IsVisible = board.Mode is ShowBoard.Tool.Pen or ShowBoard.Tool.Marker;
            foreach (var b in _inks.Children.OfType<Button>())
                if (b.Content is Border ring) { if (b.Tag is Color c && c == board.Ink) ring.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsAccent")); else ring.BorderBrush = Brushes.Transparent; }
        }
        ToolChanged();
        _tick.Tick += (_, _) => Tick();
        AttachedToVisualTree += (_, _) => { board.ToolChanged += ToolChanged; ToolChanged(); _tick.Start(); Tick(); };
        DetachedFromVisualTree += (_, _) => { board.ToolChanged -= ToolChanged; _tick.Stop(); };
        SizeChanged += (_, _) => FitScreens();
        Arrange(false);
        Tick();
    }

    readonly Dictionary<Button, IDisposable[]> _lit = [];

    void Lit(Button b, bool on)
    {
        if (on == _lit.ContainsKey(b)) return;
        if (_lit.Remove(b, out var old)) { foreach (var o in old) o.Dispose(); return; }
        _lit[b] = [b.Bind(BackgroundProperty, this.GetResourceObservable("BsAccentSoft")), b.Bind(ForegroundProperty, this.GetResourceObservable("BsAccent"))];
    }

    void SetNoteSize(double size) => _notes.FontSize = _ownNote.FontSize = Math.Clamp(size, 12, 34);

    void Tick()
    {
        var t = _watch.Elapsed;
        _ran.Text = t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
        _ran.Opacity = _watch.IsRunning ? 1 : 0.5;
        ((Icon)_pause.Content!).Data = Geometry.Parse(_watch.IsRunning ? "M8 5v14 M16 5v14" : "M7 4l13 8-13 8z");
        _clock.Text = DateTime.Now.ToString("t", Loc.Culture);
        _timer.Text = TimerText();
    }

    // ---- the two shapes -----------------------------------------------------------------------------------------------------

    static void Free(params Control[] parts)
    {
        foreach (var c in parts)
            switch (c.Parent)
            {
                case Panel p: p.Children.Remove(c); break;
                case Decorator d: d.Child = null; break;
                case ContentControl cc: cc.Content = null; break;
            }
    }

    /// <summary>As a column beside the text, or over the whole window: the slide large on the left, next slide and notes on the right, all slides below.</summary>
    public void Arrange(bool large)
    {
        Large = large;
        Free(_head, _time, _nowCard, _covered, _controls, _nextPart, _nextCard, _nextPlace, _nextText, _notesPart, _stripHead, _cardScroll);
        var screen = new Panel { Children = { _nowCard, _covered } };
        var words = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Children = { _nextPlace, _nextText } };
        _nextPlace.MaxLines = 2;
        var next = new StackPanel { Spacing = 8, Children = { Head(L("ALS NÄCHSTES")) } };
        if (large) next.Children.AddRange([_nextCard, words]);
        else
        {
            Grid.SetColumn(words, 1);
            next.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12, Children = { _nextCard, words } });
        }
        ((Panel)_nextPart).Children.Clear(); ((Panel)_nextPart).Children.Add(next);

        _cards.Orientation = large ? Orientation.Horizontal : Orientation.Vertical; _cards.Spacing = large ? 8 : 2;
        _cardScroll.HorizontalScrollBarVisibility = large ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        if (large)
        {
            var left = new DockPanel { VerticalSpacing = 12, Children = { _controls, screen } };
            DockPanel.SetDock(_controls, Dock.Bottom);
            var right = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new StackPanel { Spacing = 18, Margin = new(0, 0, 12, 0), Children = { _time, _nextPart, _notesPart } } };
            Grid.SetColumn(right, 1);
            var top = new Grid { ColumnDefinitions = new ColumnDefinitions("62*,38*"), ColumnSpacing = 24, Children = { left, right } };
            var strip = new StackPanel { Spacing = 4, Children = { _stripHead, _cardScroll } };
            DockPanel.SetDock(_head, Dock.Top); DockPanel.SetDock(strip, Dock.Bottom);
            Content = new Border { Padding = new(22, 14, 22, 14), Child = new DockPanel { VerticalSpacing = 12, Children = { _head, strip, top } } };
        }
        else
        {
            var fixedPart = new StackPanel { Spacing = 10, Margin = new(14, 12, 14, 12), Children = { _head, _time, screen, _controls } };
            DockPanel.SetDock(fixedPart, Dock.Top);
            var rest = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new StackPanel { Spacing = 18, Margin = new(14, 12, 18, 16), Children = { _nextPart, _notesPart, new StackPanel { Spacing = 6, Children = { _stripHead, _cardScroll } } } } };
            var line = new Border { Height = 1 }; line.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSeparator"));
            DockPanel.SetDock(line, Dock.Top);
            Content = new DockPanel { Children = { fixedPart, line, rest } };
        }
        FillCards();
        FitScreens();
    }

    /// <summary>The small screens have the shape of the real one, as large as there is room.</summary>
    void FitScreens()
    {
        var aspect = _nowPage.Width / _nowPage.Height;
        if (Large)
        {
            // (what stands under the slide and the row of all slides take about 400)
            var h = Math.Max(120, Math.Min((Bounds.Width - 70) * 0.62 / aspect, Bounds.Height - 400));
            _nowCard.Width = h * aspect; _nowCard.Height = h;
            var w = Math.Clamp((Bounds.Width - 70) * 0.38 * 0.72, 120, 380);
            h = Math.Min(w / aspect, 240);
            _nextCard.Width = h * aspect; _nextCard.Height = h; _nextCard.HorizontalAlignment = HorizontalAlignment.Left;
        }
        else
        {
            var h = Math.Min((ColumnWidth - 29) / aspect, 250);
            _nowCard.Width = h * aspect; _nowCard.Height = h;
            h = Math.Min(136 / aspect, 120);
            _nextCard.Width = h * aspect; _nextCard.Height = h;
        }
    }

    // ---- what it shows ------------------------------------------------------------------------------------------------------

    /// <summary>The look of the real screen (its shape, the ground, the letters, whether it is black).</summary>
    public void SetLook(ProjectorWindow p)
    {
        foreach (var v in new[] { _now, _next }) { v.Look = p.Look; v.LetterSize = p.LetterSize; }
        var width = Math.Round(ShowBoard.Height * Math.Clamp(p.Aspect, 0.4, 3));
        if (Math.Abs(_nowPage.Width - width) > 1) { _nowPage.Width = _nextPage.Width = width; FitScreens(); }
        _covered.IsVisible = p.Covered != ProjectorWindow.Cover.None;
        _nowCard.Opacity = _covered.IsVisible ? 0.45 : 1;
        _coveredText.Text = p.Covered == ProjectorWindow.Cover.White ? L("Der Bildschirm ist weiß") : L("Der Bildschirm ist schwarz");
        Lit(_black, p.Covered == ProjectorWindow.Cover.Black); Lit(_white, p.Covered == ProjectorWindow.Cover.White);
    }

    public void SetNow(Slide slide, int dir) { _now.Show(slide, dir); _place.Text = slide.Qr is { } qr ? qr.Caption : slide.Title.Length > 0 ? slide.Title : slide.Text; }

    public void SetNext(Slide? slide, bool endOfOwn)
    {
        _next.Show(slide);
        _nextCard.IsVisible = slide is not null;
        _nextPlace.Text = slide is null ? endOfOwn ? L("Das war deine letzte Folie.") : L("Danach kommt nichts mehr.") : slide.Title.Split("  ·  ")[0];
        _nextText.Text = slide?.Text ?? "";
    }

    /// <summary>The notes of the vault on the verses shown, and what was written to this slide of the own list.</summary>
    public void SetNotes(string notes)
    {
        _notes.Text = notes; _notes.IsVisible = notes.Length > 0;
        _noNotes.IsVisible = _own is null && notes.Length == 0;
    }

    public void SetNotes(string notes, ShowSlide? own)
    {
        _own = own; _filling = true; _ownNote.Text = own?.Note ?? ""; _filling = false;
        _ownNote.IsVisible = own is not null;
        SetNotes(notes);
        _noNotes.Text = L("Zu diesen Versen hast du noch keine Notiz. Schreibst du eine, steht sie hier.");
    }

    /// <summary>The slides below: the verses of the chapter, or the own ones (then "on" goes through these).</summary>
    public void SetCards(string chapter, IReadOnlyList<ShowCard> cards, IReadOnlyList<ShowSlide> own, int ownAt, bool ownShown)
    {
        _chapterCards = cards; _ownSlides = [.. own]; _ownAt = ownAt; _ownShown = ownShown;
        _chapterTab.Content = chapter.Length > 0 ? chapter : L("Kapitel"); _ownTab.Content = L("Meine Folien") + (own.Count > 0 ? $" ({own.Count})" : "");
        _chapterTab.Classes.Set("active", !ownShown); _ownTab.Classes.Set("active", ownShown);
        _count.Text = ownShown && ownAt >= 0 ? L("Folie {0} von {1}", ownAt + 1, own.Count) : "";
        _ownButtons.IsVisible = ownShown;
        FillCards();
    }

    void FillCards()
    {
        _cards.Children.Clear();
        Control? current = null;
        Button Card(string label, string text, bool on, bool wide)
        {
            var number = new TextBlock { Text = label, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            var words = new TextBlock { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, MaxLines = Large ? 3 : 2, TextTrimming = TextTrimming.CharacterEllipsis };
            Control content;
            if (Large || wide) content = new StackPanel { Spacing = 2, Children = { number, words } };
            else { number.Width = 24; number.TextAlignment = TextAlignment.Right; DockPanel.SetDock(number, Dock.Left); content = new DockPanel { HorizontalSpacing = 10, Children = { number, words } }; }
            var b = new Button { Classes = { "listrow" }, Focusable = false, Content = content, Padding = new(8, 6), VerticalContentAlignment = VerticalAlignment.Top };
            if (Large) { b.Width = 190; b.Height = 84; if (!on) b.Bind(BackgroundProperty, this.GetResourceObservable("BsSurface2")); }
            if (on) { b.Bind(BackgroundProperty, this.GetResourceObservable("BsAccentSoft")); current ??= b; }
            return b;
        }
        if (!_ownShown)
            foreach (var c in _chapterCards)
            {
                var b = Card(c.Label, c.Text, c.Current, false);
                b.AddHandler(PointerReleasedEvent, (_, e) => _add = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta) || e.KeyModifiers.HasFlag(KeyModifiers.Shift), Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
                b.Click += (_, _) => { var add = _add; _add = false; c.Pick(add); };
                _cards.Children.Add(b);
            }
        else
        {
            for (var i = 0; i < _ownSlides.Count; i++)
            {
                var at = i; var s = _ownSlides[i];
                var b = Card($"{i + 1}. {(s.Title.Length > 0 ? s.Title.Split("  ·  ")[0] : L("Text"))}", s.Text, i == _ownAt, true);
                b.Click += (_, _) => OwnPick(at);
                var menu = new ContextMenu();
                void Item(string text, Action act, bool can) { var m = new MenuItem { Header = text, IsEnabled = can }; m.Click += (_, _) => act(); menu.Items.Add(m); }
                Item(L("Nach vorn"), () => OwnMove(at, -1), at > 0); Item(L("Nach hinten"), () => OwnMove(at, 1), at < _ownSlides.Count - 1); Item(L("Aus der Liste nehmen"), () => OwnRemove(at), true);
                b.ContextMenu = menu;
                if (Large) { _cards.Children.Add(b); continue; }
                var up = Tool("M6 15l6-6 6 6", L("Nach vorn"), () => OwnMove(at, -1), 14); var down = Tool("M6 9l6 6 6-6", L("Nach hinten"), () => OwnMove(at, 1), 14); var gone = Tool("M18 6L6 18 M6 6l12 12", L("Aus der Liste nehmen"), () => OwnRemove(at), 13);
                foreach (var x in new[] { up, down, gone }) { x.Width = 26; x.Height = 28; }
                up.IsEnabled = at > 0; down.IsEnabled = at < _ownSlides.Count - 1;
                var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { up, down, gone } };
                DockPanel.SetDock(acts, Dock.Right);
                _cards.Children.Add(new DockPanel { Children = { acts, b } });
            }
            if (_ownSlides.Count == 0) _cards.Children.Add(new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, MaxWidth = 520, Margin = new(4), Text = L("Hier legst du dir Folien für die Bibelstunde zurecht: mit „Diese Folie dazu“ oder im Text mit Rechtsklick auf einen Vers → „Mehr mit diesem Vers“ → „Zu meinen Folien“. Sie bleiben für das nächste Mal erhalten.") });
        }
        if (Large && current is { } c2) Dispatcher.UIThread.Post(() => c2.BringIntoView(), DispatcherPriority.Background);
    }

    bool _add;

    /// <summary>Whether one is writing here (then the keys belong to the text).</summary>
    public bool Writing => _ownNote.IsFocused;

    protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); if (!_ownNote.IsPointerOver && !_notes.IsPointerOver) Focus(); }
}
