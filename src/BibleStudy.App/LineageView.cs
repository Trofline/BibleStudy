using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// From Adam to Jesus: the whole line to scroll and tap (<see cref="LineageCanvas"/>), a card with who someone is and where the Bible says so, and a
/// light that runs down all generations. Part of the program, nothing is loaded.
/// </summary>
public sealed class LineageView : UserControl
{
    public event Action<string, int, int>? OpenVerse;
    public event Action? CloseRequested;
    public Func<VerseRef, string> Label { get; set; } = r => $"{r.Book} {r.Chapter}:{r.Verse}";

    readonly IReadOnlyList<LineagePerson> _people = Lineage.Load();
    readonly LineageCanvas _tree;
    readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    readonly TextBlock _kind = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _name = new() { FontSize = 20, FontWeight = FontWeight.SemiBold };
    readonly TextBlock _text = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
    readonly Button _verse = new() { Padding = new(12, 5) };
    readonly Border _card;
    readonly Button _run = new() { Classes = { "primary" }, VerticalAlignment = VerticalAlignment.Center };
    VerseRef _where;
    int _running;

    public LineageView()
    {
        _tree = new LineageCanvas(_people);
        _kind.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        _name.FontFamily = (FontFamily)Application.Current!.FindResource("UiSerif")!;

        var back = new Button { Content = L("← Zum Text"), VerticalAlignment = VerticalAlignment.Center };
        back.Click += (_, _) => CloseRequested?.Invoke();
        _run.Click += (_, _) => { if (_running > 0 && _light) Stop(); else _ = RunLightAsync(); };
        var bar = new WrapPanel { Margin = new(16, 10, 16, 8), ItemSpacing = 6, LineSpacing = 6, Children = { back, _run } };
        // the great names, to jump to
        foreach (var id in new[] { "adam", "noah", "abraham", "david", "zerubbabel", "jesus" })
        {
            var p = _people.First(x => x.Id == id);
            var jump = new Button { Content = p.Name, Classes = { "ghost" }, VerticalAlignment = VerticalAlignment.Center, Padding = new(8, 5) };
            jump.Click += (_, _) => { Stop(); _tree.Choose(p); Tell(p, null); GlideTo(p.Id); };
            bar.Children.Add(jump);
        }

        _verse.Click += (_, _) => OpenVerse?.Invoke(_where.Book, _where.Chapter, _where.Verse);
        var close = new Button { Classes = { "ghost" }, Width = 34, Height = 34, Padding = default, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, -6, -8, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Content = new Icon { Data = Geometry.Parse("M18 6L6 18 M6 6l12 12"), IconSize = 14 } };
        ToolTip.SetTip(close, L("Schließen"));
        close.Click += (_, _) => { _card!.IsVisible = false; _tree.Choose(null); };
        var words = new StackPanel { Spacing = 4, Children = { _kind, _name, _text, new Border { Child = _verse, Margin = new(0, 6, 0, 0) } } };
        _kind.Margin = new(0, 0, 30, 0);
        _card = new Border { CornerRadius = new(18), BorderThickness = new(1), Padding = new(18, 14), IsVisible = false, VerticalAlignment = VerticalAlignment.Bottom, Child = new Grid { Children = { words, close } } };
        _card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        _card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        _card.Bind(Border.BoxShadowProperty, this.GetResourceObservable("BsLiftShadow"));

        _tree.MaxWidth = 900;
        _tree.Tapped += (p, kin) => { Stop(); Tell(p, kin); };
        var note = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new(24, 0, 24, 200), MaxWidth = 620,
            Text = L("Nach 1. Mose 5 und 11, Rut 4, Matthäus 1 und Lukas 3. Gestrichelt: steht nur in einer der Listen. Matthäus und Lukas nennen nach David verschiedene Linien.") };
        note.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        _scroll.Content = new StackPanel { Children = { _tree, note } };
        _scroll.PointerWheelChanged += (_, _) => Stop(); _scroll.PointerPressed += (_, _) => _running++;
        var stage = new Grid { Children = { _scroll, _card } };
        stage.SizeChanged += (_, e) => Fit(e.NewSize);

        var dock = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        dock.Children.Add(bar); dock.Children.Add(stage);
        Content = dock;
        RunLook();
    }

    void Fit(Size s)
    {
        var narrow = s.Width < 1240;   // beside the tree there is room for the card only on a wide screen
        _card.HorizontalAlignment = narrow ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        _card.Width = narrow ? Math.Min(460, s.Width - 24) : Math.Min(340, (s.Width - 640) / 2);
        _card.Margin = narrow ? new(12, 0, 12, 12) : new(24, 0, 0, 24);
    }

    /// <summary>Shows who someone is: what the person is in the tree, the years, a sentence, the verse.</summary>
    void Tell(LineagePerson p, LineageKin? kin)
    {
        _where = kin?.Verse ?? p.Verse;
        _name.Text = kin?.Name ?? p.Name;
        // the generation is counted as far as both gospels go the same way (Cainan stands only in Luke)
        var upTo = _people.TakeWhile(x => x.Id != "solomon").Where(x => x.Id != "cainan").ToList(); var number = upTo.IndexOf(p) + 1;
        var next = _people.FirstOrDefault(x => x.Fathers.Contains(p.Id))?.Name ?? "";
        _kind.Text = kin is { } k ? k.Kind switch { KinKind.Wife => L("Frau von {0}", p.Name), KinKind.Mother => L("Mutter von {0}", next), _ => L("Kind von {0}", p.Name) }
            : string.Join(" · ", new[]
            {
                p.Lane switch { LineageLane.Matthew => L("Matthäus 1"), LineageLane.Luke => L("Lukas 3"), LineageLane.Kings => L("Bücher der Könige"), _ => number > 0 ? L("{0}. Generation", number) : L("Matthäus 1") + " · " + L("Lukas 3") },
                p.Years is { } y ? L("wurde {0} Jahre alt", y) : "",
            }.Where(x => x.Length > 0));
        _text.Text = kin?.Text ?? p.Text; _text.IsVisible = _text.Text.Length > 0;
        _verse.Content = L("{0} lesen", Label(_where));
        var fresh = !_card.IsVisible;
        _card.IsVisible = true;
        if (fresh) Motion.Enter(_card, 0, 18);
    }

    void GlideTo(string id)
    {
        if (_tree.PlaceOf(id) is not { } to) return;
        _running++;
        var from = _scroll.Offset.Y; var target = Math.Clamp(to.Y - _scroll.Viewport.Height * 0.36, 0, Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height)); var turn = _running;
        Motion.Run(_tree, 900, t => { if (turn == _running) _scroll.Offset = new Vector(0, from + (target - from) * t); });
    }

    // ---- the light through all generations ----------------------------------------------------------------------------

    bool _light;

    void RunLook() => _run.Content = _light ? L("Anhalten") : L("Licht laufen lassen");

    public void Stop()
    {
        _running++;
        if (!_light) return;
        _light = false; _tree.LightTo(double.MaxValue); RunLook();
    }

    /// <summary>A light runs from Adam to Jesus, the page goes with it.</summary>
    async Task RunLightAsync()
    {
        Stop();
        _card.IsVisible = false; _tree.Choose(null);
        if (!Motion.Enabled() || _tree.PlaceOf("jesus") is not { } end) { GlideTo("jesus"); return; }
        _light = true; RunLook();
        var turn = ++_running; var start = _tree.PlaceOf("adam")!.Value.Y;
        _tree.LightTo(start); _scroll.Offset = default;
        await Task.Delay(Motion.Ms(500));
        if (turn != _running) { if (_light) Stop(); return; }
        TimeSpan? last = null; var y = start; var speed = 0.0;
        void Frame(TimeSpan now)
        {
            if (turn != _running || TopLevel.GetTopLevel(_tree) is null || !IsEffectivelyVisible) { Stop(); return; }
            var dt = Math.Clamp((now - (last ?? now)).TotalSeconds, 0, 0.1) / Motion.SlowMo; last = now;
            speed = Math.Min(230, speed + dt * 160);   // sets out slowly
            if (end.Y - y < 260) speed = Math.Max(60, speed - dt * 330);   // and arrives slowly
            y = Math.Min(end.Y + 30, y + speed * dt);
            _tree.LightTo(y);
            var target = Math.Clamp(y - _scroll.Viewport.Height * 0.45, 0, Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height));
            _scroll.Offset = new Vector(0, target);
            if (y < end.Y + 30) { Motion.NextFrame(_tree, Frame); return; }
            _light = false; _tree.LightTo(double.MaxValue); RunLook();
            var jesus = _people[^1]; _tree.Choose(jesus); Tell(jesus, null);
        }
        Motion.NextFrame(_tree, Frame);
    }
}
