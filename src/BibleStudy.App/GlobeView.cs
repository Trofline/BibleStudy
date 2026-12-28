using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// The Bible globe: a turning ball with the journeys of Abraham, Moses and Paul. A card tells what happened at each stop and opens the verse;
/// "Reise abspielen" follows the way. Everything is part of the program, nothing is loaded.
/// </summary>
public sealed class GlobeView : UserControl
{
    public event Action<string, int, int>? OpenVerse;
    public event Action? CloseRequested;
    public Func<VerseRef, string> Label { get; set; } = r => $"{r.Book} {r.Chapter}:{r.Verse}";

    readonly GlobeCanvas _globe = new();
    readonly IReadOnlyList<Journey> _journeys = Journey.Load();
    readonly List<ToggleButton> _chips = [];
    Journey _journey;

    readonly TextBlock _step = new() { FontSize = 12, FontWeight = FontWeight.SemiBold };
    readonly TextBlock _name = new() { FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _text = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
    readonly TextBlock _doubt = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    readonly Button _verse = new() { Padding = new(12, 5) };
    readonly Button _play = new() { Classes = { "primary" }, Padding = new(14, 7) };
    readonly Icon _playIcon = new() { IconSize = 15, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _playText = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Button _before = Round("M15 6l-6 6 6 6"), _after = Round("M9 6l6 6-6 6");
    readonly Border _card;
    readonly TextBlock _wait = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    static Button Round(string icon) => new()
    {
        Width = 40, Height = 40, Padding = default, CornerRadius = new(20), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        Content = new Icon { Data = Geometry.Parse(icon), IconSize = 17 },
    };

    public GlobeView()
    {
        _journey = _journeys[0];
        foreach (var t in new[] { _step }) t.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        foreach (var t in new[] { _doubt, _wait }) t.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        _name.FontFamily = (FontFamily)Application.Current!.FindResource("UiSerif")!;

        var back = new Button { Content = L("← Zum Text"), VerticalAlignment = VerticalAlignment.Center };
        back.Click += (_, _) => CloseRequested?.Invoke();
        var bar = new WrapPanel { Margin = new(16, 10, 16, 8), ItemSpacing = 6, LineSpacing = 6 };
        bar.Children.Add(back);
        foreach (var j in _journeys)
        {
            var chip = new ToggleButton { Content = j.Name, Classes = { "pillbtn" }, VerticalAlignment = VerticalAlignment.Center };
            chip.Click += (_, _) => Choose(j);
            _chips.Add(chip); bar.Children.Add(chip);
        }

        _before.Click += (_, _) => _globe.GoTo(_globe.Current - 1);
        _after.Click += (_, _) => _globe.GoTo(_globe.Current + 1);
        ToolTip.SetTip(_before, L("Station davor")); ToolTip.SetTip(_after, L("Nächste Station"));
        _play.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _playIcon, _playText } };
        _play.Click += (_, _) => { if (_globe.Playing) _globe.Pause(); else _globe.Play(); };
        _verse.Click += (_, _) => { var v = Stop.Verse; OpenVerse?.Invoke(v.Book, v.Chapter, v.Verse); };

        var walk = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _before, _play, _after } };
        var foot = new WrapPanel { ItemSpacing = 10, LineSpacing = 8, Margin = new(0, 6, 0, 0), Children = { walk, _verse } };
        foreach (var c in foot.Children) c.VerticalAlignment = VerticalAlignment.Center;
        _card = new Border { CornerRadius = new(18), BorderThickness = new(1), Padding = new(18, 14), Child = new StackPanel { Spacing = 4, Children = { _step, _name, _text, _doubt, foot } } };
        _card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        _card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        _card.Bind(Border.BoxShadowProperty, this.GetResourceObservable("BsLiftShadow"));

        var plus = Round("M12 5v14 M5 12h14"); var minus = Round("M5 12h14"); var all = Round("M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20z M2 12h20 M12 2a15 15 0 0 1 0 20 M12 2a15 15 0 0 0 0 20"); var way = Round("M5 19a2 2 0 1 0 4 0a2 2 0 1 0-4 0z M15 5a2 2 0 1 0 4 0a2 2 0 1 0-4 0z M9 19h6a3.5 3.5 0 0 0 0-7H9a3.5 3.5 0 0 1 0-7h6");
        plus.Click += (_, _) => _globe.Zoom(1.7); minus.Click += (_, _) => _globe.Zoom(1 / 1.7); all.Click += (_, _) => _globe.FarAway(); way.Click += (_, _) => { _globe.Pause(); _globe.Whole(); };
        ToolTip.SetTip(plus, L("Näher heran")); ToolTip.SetTip(minus, L("Weiter weg")); ToolTip.SetTip(all, L("Ganze Weltkugel")); ToolTip.SetTip(way, L("Ganze Reise zeigen"));
        var tools = new WrapPanel { Orientation = Orientation.Vertical, ItemSpacing = 8, LineSpacing = 8, Margin = new(0, 12, 14, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Children = { plus, minus, way, all } };

        var source = new TextBlock { FontSize = 11, Margin = new(16, 4, 16, 8), TextWrapping = TextWrapping.Wrap,
            Text = L("Die Bibel nennt die Orte, nicht den Weg dazwischen: Die Linien sind ungefähr. ≈ = Lage des Ortes unsicher.") + " " + L("Karte: Natural Earth, ETOPO1, GMTED2010 (gemeinfrei)") };
        source.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));

        _wait.Text = L("Weltkugel wird aufgebaut …");
        var stage = new Grid { Children = { _globe, _wait, tools, _card } };
        // on a small phone the card leaves little of the globe: the tools then stand in two columns above it (the last one lay hidden behind it)
        void FitAll(Size s) { Fit(s); tools.MaxHeight = s.Width < 700 ? Math.Max(40, s.Height - _card.Bounds.Height - 24) : double.PositiveInfinity; }
        stage.SizeChanged += (_, e) => FitAll(e.NewSize);
        _card.SizeChanged += (_, _) => FitAll(stage.Bounds.Size);

        var dock = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top); DockPanel.SetDock(source, Dock.Bottom);
        dock.Children.Add(bar); dock.Children.Add(source); dock.Children.Add(stage);
        Content = dock;

        _globe.Arrived += Tell;
        _globe.PlayingChanged += PlayLook;
        PlayLook();
    }

    /// <summary>Wide: the card lies on the globe at the lower left. Narrow (a phone): over the whole width, and the globe moves up.</summary>
    void Fit(Size s)
    {
        var narrow = s.Width < 700;
        _card.VerticalAlignment = VerticalAlignment.Bottom;
        _card.HorizontalAlignment = narrow ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        _card.Width = narrow ? double.NaN : 380;
        _card.Margin = narrow ? new(12, 0, 12, 4) : new(20, 0, 0, 14);
        _globe.Covered = narrow ? new(0, 0, 0, _card.Bounds.Height + 8) : new(s.Width > 1300 ? 300 : 400, 0, 0, 0);   // the places are beside the card, not behind it
    }

    JourneyStop Stop => _journey.Stops[Math.Clamp(_globe.Current, 0, _journey.Stops.Count - 1)];

    public async Task OpenAsync()
    {
        try
        {
            _globe.SetMap(await GlobeMap.LoadAsync());
            _wait.IsVisible = false;
            Choose(_journey);
            // the size is known after the page has been laid out
            Avalonia.Threading.Dispatcher.UIThread.Post(() => { _globe.Whole(); _globe.ComeIn(); }, Avalonia.Threading.DispatcherPriority.Loaded);
        }
        catch (Exception ex) { ErrorLog.Write(ex); _wait.Text = L("Karte nicht verfügbar: ") + ex.Message; }
    }

    public void Pause() => _globe.Pause();

    void Choose(Journey journey)
    {
        _journey = journey;
        for (var i = 0; i < _chips.Count; i++) _chips[i].IsChecked = _journeys[i] == journey;
        _globe.Show(journey);
        Tell(0);
    }

    void Tell(int index)
    {
        var s = _journey.Stops[index];
        _step.Text = $"{index + 1} / {_journey.Stops.Count}";
        _name.Text = s.Name; _text.Text = s.Text;
        _doubt.Text = s.Certainty switch
        {
            PlaceCertainty.Area => L("≈ Bekannt ist nur die Gegend."),
            PlaceCertainty.Disputed => L("≈ Lage umstritten: Mehrere Orte kommen in Frage."),
            PlaceCertainty.Tradition => L("≈ Ort nach der Überlieferung, nicht gesichert."),
            _ => "",
        };
        _doubt.IsVisible = _doubt.Text.Length > 0;
        _verse.Content = L("{0} lesen", Label(s.Verse));
        _before.IsEnabled = index > 0; _after.IsEnabled = index < _journey.Stops.Count - 1;
    }

    void PlayLook()
    {
        _playIcon.Data = Geometry.Parse(_globe.Playing ? "M8 5v14 M16 5v14" : "M7 4l13 8-13 8z");
        _playText.Text = _globe.Playing ? L("Anhalten") : L("Abspielen");
    }
}
