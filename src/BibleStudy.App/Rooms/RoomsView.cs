using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using BibleStudy.Core.Models;
using BibleStudy.Core.Rooms;

namespace BibleStudy.App;

/// <summary>
/// The places of the Bible in 3D (Beta): first cards to choose from (the tabernacle, the temples, the ark), then the place itself to walk through,
/// with a card that tells what stands at each station and opens the verses. Everything is built by the program, nothing is loaded.
/// </summary>
public sealed class RoomsView : UserControl
{
    public event Action<string, int, int>? OpenVerse;
    public event Action? CloseRequested;
    public Func<VerseRef, string> Label { get; set; } = r => $"{r.Book} {r.Chapter}:{r.Verse}";

    readonly RoomCanvas _canvas = new();
    readonly IReadOnlyList<RoomInfo> _places = RoomInfo.Load();
    RoomInfo? _place; CancellationTokenSource? _building;

    readonly Button _all = new() { Content = L("Alle Orte"), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _title = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly ScrollViewer _choice; readonly Grid _stage; readonly Border _card;
    readonly TextBlock _step = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _name = new() { FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _text = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
    readonly TextBlock _doubt = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    readonly ScrollViewer _doubtBox = new() { MaxHeight = 190, IsVisible = false };
    readonly WrapPanel _verses = new() { ItemSpacing = 6, LineSpacing = 6 };
    readonly Button _play = new() { Classes = { "primary" }, Padding = new(14, 7) };
    readonly Icon _playIcon = new() { IconSize = 15, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _playText = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Button _before = Round("M15 6l-6 6 6 6"), _after = Round("M9 6l6 6-6 6"), _over = Round("M12 3l9 5-9 5-9-5z M3 12.5l9 5 9-5 M3 17l9 5 9-5");
    readonly Button _sure = new() { Classes = { "link" }, Content = L("Was ist überliefert, was angenommen?"), HorizontalAlignment = HorizontalAlignment.Left };
    readonly Border _hint; readonly TextBlock _hintText = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Foreground = Brushes.White };
    readonly Panel _wait; readonly Image _waitPicture = new() { Stretch = Stretch.UniformToFill, Opacity = 0.55 }; readonly TextBlock _waitText = new() { FontSize = 14, Foreground = Brushes.White, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
    readonly ProgressBar _done = new() { Minimum = 0, Maximum = 1, Width = 220, Height = 4, Margin = new(0, 10, 0, 0) };

    static Button Round(string icon) => new()
    {
        Width = 40, Height = 40, Padding = default, CornerRadius = new(20), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        Content = new Icon { Data = Geometry.Parse(icon), IconSize = 17 },
    };

    internal RoomCanvas Canvas => _canvas;

    public RoomsView()
    {
        _step.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent")); _doubt.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        _name.FontFamily = _title.FontFamily = (FontFamily)Application.Current!.FindResource("UiSerif")!;

        var back = new Button { Content = L("← Zum Text"), VerticalAlignment = VerticalAlignment.Center };
        back.Click += (_, _) => CloseRequested?.Invoke(); _all.Click += (_, _) => Choose();
        var bar = new WrapPanel { Margin = new(16, 10, 16, 8), ItemSpacing = 8, LineSpacing = 6, Children = { back, _all, _title, _beta } };

        _choice = new ScrollViewer { Content = Cards(), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };

        _before.Click += (_, _) => _canvas.GoTo(_canvas.Station - 1); _after.Click += (_, _) => _canvas.GoTo(_canvas.Station + 1);
        ToolTip.SetTip(_before, L("Station davor")); ToolTip.SetTip(_after, L("Nächste Station"));
        _play.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _playIcon, _playText } };
        _play.Click += (_, _) => { if (_canvas.Playing) _canvas.Pause(); else _canvas.Play(); };
        _over.Click += (_, _) => _canvas.SeeFromAbove(!_canvas.FromAbove);
        _sure.Click += (_, _) => { _doubtBox.IsVisible = !_doubtBox.IsVisible; _doubtBox.Offset = default; };
        _doubtBox.Content = _doubt;

        var walk = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(0, 6, 0, 0), Children = { _before, _play, _after, _over } };
        _verses.Margin = new(0, 4, 0, 0);
        _card = new Border { CornerRadius = new(18), BorderThickness = new(1), Padding = new(18, 14), Child = new StackPanel { Spacing = 4, Children = { _step, _name, _text, _verses, _sure, _doubtBox, walk } } };
        _card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface")); _card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder")); _card.Bind(Border.BoxShadowProperty, this.GetResourceObservable("BsLiftShadow"));

        _hint = new Border { Background = new SolidColorBrush(Color.Parse("#0E141C"), 0.74), CornerRadius = new(14), Padding = new(14, 8), Margin = new(16, 12), MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, IsVisible = false, Child = _hintText };
        _hintText.Text = AppPlatform.IsMobile ? L("Wischen: umsehen. Auf den Boden tippen oder den Kreis ziehen: gehen. Auf eine Nummer tippen: hingehen.")
            : L("Ziehen: umsehen. Auf den Boden klicken oder W A S D: gehen. Auf eine Nummer klicken: hingehen.");

        _wait = new Panel { Children = { new Border { Background = new SolidColorBrush(Color.Parse("#1A1613")) }, _waitPicture, new Border { Background = new SolidColorBrush(Color.Parse("#0E141C"), 0.74), CornerRadius = new(16), Padding = new(22, 16), Margin = new(20), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = new StackPanel { Children = { _waitText, _done } } } } };

        var scene = new Panel { ClipToBounds = true, Children = { _canvas, _hint, _wait } };
        _stage = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Children = { scene, _card }, IsVisible = false };
        _stage.SizeChanged += (_, e) => Fit(e.NewSize);

        var dock = new DockPanel(); DockPanel.SetDock(bar, Dock.Top);
        dock.Children.Add(bar); dock.Children.Add(new Panel { Children = { _choice, _stage } });
        Content = dock;

        _canvas.Arrived += i => { _hint.IsVisible = false; Tell(i); }; _canvas.PlayingChanged += PlayLook; _canvas.Touched += () => _hint.IsVisible = false;
        _canvas.AboveChanged += () => ToolTip.SetTip(_over, _canvas.FromAbove ? L("Wieder hineingehen") : L("Von oben ansehen"));
        _canvas.StayAt = i => _place is { } p && i < p.Stations.Count ? Math.Clamp(2.5 + p.Stations[i].Text.Length * 0.045, 5, 12) : 6;
        PlayLook(); Choose();
    }

    readonly Border _beta = Beta();
    static Border Beta()
    {
        var word = new TextBlock { Text = "Beta", FontSize = 11, FontWeight = FontWeight.Bold }; var tag = new Border { CornerRadius = new(8), Padding = new(8, 2), VerticalAlignment = VerticalAlignment.Center, Child = word };
        tag.Bind(Border.BackgroundProperty, tag.GetResourceObservable("BsAccentSoft")); word.Bind(TextBlock.ForegroundProperty, word.GetResourceObservable("BsAccent"));
        return tag;
    }

    /// <summary>Wide: the card lies on the picture at the lower left. Narrow (a phone): below it, over the whole width.</summary>
    void Fit(Size s)
    {
        var narrow = s.Width < 700;
        _beta.IsVisible = !narrow || _choice.IsVisible;   // no room for it beside the name of a place; the cards say it
        Grid.SetRow(_card, narrow ? 1 : 0); _canvas.Covered = narrow ? 0 : Math.Min(320, s.Width * 0.3);
        _card.VerticalAlignment = VerticalAlignment.Bottom; _card.HorizontalAlignment = narrow ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        _card.Width = narrow ? double.NaN : 380; _card.Margin = narrow ? new(0) : new(20, 0, 0, 18); _card.CornerRadius = narrow ? new(18, 18, 0, 0) : new(18);
        _card.Padding = narrow ? new(16, 10, 16, 12) : new(18, 14);
    }

    // ---- choosing -------------------------------------------------------------------------------------------------------

    static readonly Dictionary<string, Bitmap?> s_pictures = [];
    internal static Bitmap? Picture(string id)
    {
        if (s_pictures.TryGetValue(id, out var b)) return b;
        try { b = new Bitmap(AssetLoader.Open(new Uri($"avares://BibleStudy.App/Assets/Rooms/{id}.jpg"))); }
        catch { b = null; }   // the card works without its picture
        return s_pictures[id] = b;
    }

    Control Cards()
    {
        var head = new TextBlock { Text = L("Orte der Bibel in 3D"), FontSize = 26, FontWeight = FontWeight.SemiBold, FontFamily = _title.FontFamily, TextWrapping = TextWrapping.Wrap };
        var under = new TextBlock { Text = L("Such dir einen Ort aus und geh hindurch. Gebaut nach den Maßen der Bibel; was sie nicht sagt, steht dabei."), FontSize = 14, TextWrapping = TextWrapping.Wrap };
        under.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        var grid = new Grid { ColumnSpacing = 14, RowSpacing = 14, Margin = new(0, 14, 0, 0) };
        foreach (var place in _places)
        {
            var name = new TextBlock { Text = place.Name, FontSize = 18, FontWeight = FontWeight.SemiBold, FontFamily = _title.FontFamily, TextWrapping = TextWrapping.Wrap };
            var text = new TextBlock { Text = place.Text, FontSize = 13, TextWrapping = TextWrapping.Wrap }; text.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
            var picture = new Border { CornerRadius = new(17, 17, 0, 0), ClipToBounds = true, Height = 170, Child = new Image { Source = Picture(place.Id), Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var card = new Button
            {
                Padding = default, CornerRadius = new(18), BorderThickness = new(1), Cursor = new Cursor(StandardCursorType.Hand), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top, Content = new StackPanel { Children = { picture, new StackPanel { Spacing = 3, Margin = new(16, 12, 16, 14), Children = { name, text } } } },
            };
            card.Bind(Button.BackgroundProperty, this.GetResourceObservable("BsSurface")); card.Bind(Button.BorderBrushProperty, this.GetResourceObservable("BsSeparator"));
            Avalonia.Automation.AutomationProperties.SetName(card, place.Name);
            card.Click += (_, _) => _ = EnterAsync(place);
            grid.Children.Add(card);
        }
        var columns = 0;
        void Lay(double width)
        {
            var n = width < 560 ? 1 : width < 900 ? 2 : 3; if (n == columns) return; columns = n;
            grid.ColumnDefinitions = new ColumnDefinitions(string.Join(',', Enumerable.Repeat("*", n))); grid.RowDefinitions = new RowDefinitions(string.Join(',', Enumerable.Repeat("Auto", (grid.Children.Count + n - 1) / n)));
            for (var i = 0; i < grid.Children.Count; i++) { Grid.SetColumn(grid.Children[i], i % n); Grid.SetRow(grid.Children[i], i / n); }
        }
        Lay(AppPlatform.IsMobile ? 390 : 1000); grid.SizeChanged += (_, e) => Lay(e.NewSize.Width);
        return new StackPanel { MaxWidth = 1100, Margin = new(16, 8, 16, 24), Spacing = 4, Children = { head, under, grid } };
    }

    /// <summary>Back to the cards.</summary>
    public void Choose()
    {
        _building?.Cancel(); _building = null; _canvas.Rest();
        _choice.IsVisible = true; _stage.IsVisible = false; _all.IsVisible = false; _title.IsVisible = false; _beta.IsVisible = true;
    }

    /// <summary>Goes into a place: builds it away from the UI thread, unless it is the one that still stands.</summary>
    public async Task EnterAsync(RoomInfo place)
    {
        _building?.Cancel(); var stop = _building = new CancellationTokenSource();
        _choice.IsVisible = false; _stage.IsVisible = true; _all.IsVisible = true; _title.IsVisible = true; _title.Text = place.Name; Fit(_stage.Bounds.Size);
        _place = place; _doubt.Text = place.Doubt; _doubtBox.IsVisible = false; _hint.IsVisible = false; Tell(0);
        if (_canvas.Shown?.Id != place.Id)
        {
            _canvas.Show(null, []); _waitPicture.Source = Picture(place.Id); _waitText.Text = L("{0} wird aufgebaut …", place.Name); _done.Value = 0; _wait.IsVisible = true; _card.IsEnabled = false;
            Room room;
            try
            {
                var progress = new Progress<double>(d => { if (!stop.IsCancellationRequested) _done.Value = d; });
                room = await Task.Run(() => { _ = RoomTextures.All; return Room.Build(place.Id, true, stop.Token, progress); });
            }
            catch (Exception) when (stop.IsCancellationRequested) { return; }
            catch (Exception ex) { ErrorLog.Write(ex); _waitText.Text = L("Der Ort konnte nicht aufgebaut werden: {0}", ex.Message); return; }
            if (stop.IsCancellationRequested) return;
            _wait.IsVisible = false; _card.IsEnabled = true;
            _canvas.Show(room, place.Stations.Select(s => s.Name));
        }
        else { _wait.IsVisible = false; _card.IsEnabled = true; Tell(_canvas.Station); }
        _hint.IsVisible = true; Dispatcher.UIThread.Post(() => _canvas.Focus(), DispatcherPriority.Loaded);
    }

    /// <summary>Nothing moves any more on a page that nobody sees.</summary>
    public void Rest() => _canvas.Rest();

    // ---- telling --------------------------------------------------------------------------------------------------------

    void Tell(int station)
    {
        if (_place is not { } place) return;
        var s = place.Stations[station];
        _step.Text = $"{station + 1} / {place.Stations.Count}"; _name.Text = s.Name; _text.Text = s.Text;
        _verses.Children.Clear();
        foreach (var v in s.Verses)
        {
            var b = new Button { Content = Label(v), Padding = new(12, 5) }; ToolTip.SetTip(b, L("{0} lesen", Label(v)));
            b.Click += (_, _) => OpenVerse?.Invoke(v.Book, v.Chapter, v.Verse); _verses.Children.Add(b);
        }
        _before.IsEnabled = station > 0; _after.IsEnabled = station < place.Stations.Count - 1;
    }

    void PlayLook()
    {
        _playIcon.Data = Geometry.Parse(_canvas.Playing ? "M8 5v14 M16 5v14" : "M7 4l13 8-13 8z");
        _playText.Text = _canvas.Playing ? L("Anhalten") : L("Rundgang");
    }
}
