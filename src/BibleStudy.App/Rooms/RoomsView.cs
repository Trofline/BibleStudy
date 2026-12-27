using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
    /// <summary>A picture of a place is to be saved or passed on, under this name.</summary>
    public event Action<RenderTargetBitmap, string>? ShareRequested;
    public Func<VerseRef, string> Label { get; set; } = r => $"{r.Book} {r.Chapter}:{r.Verse}";

    readonly RoomCanvas _canvas = new();
    readonly IReadOnlyList<RoomInfo> _places = RoomInfo.Load();
    RoomInfo? _place; CancellationTokenSource? _building;
    readonly RoomTrial _trial = new(System.IO.Path.Combine(BibleStudy.Core.AppPaths.Root, "rooms-3d.txt"), BibleStudy.Core.AppPaths.Version);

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

    readonly Button _pics = new() { Content = L("Bilder"), VerticalAlignment = VerticalAlignment.Center };
    readonly RoomPictureView _picture = new() { IsVisible = false, Focusable = true };
    readonly CheckBox _words = new() { Content = L("Text auf dem Bild"), IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
    readonly Button _share = new() { Classes = { "primary" }, Content = AppPlatform.IsMobile ? L("Teilen") : L("Als Bild speichern"), Padding = new(14, 7) };
    readonly WrapPanel _pictureTools = new() { ItemSpacing = 12, LineSpacing = 6, Margin = new(0, 6, 0, 0), IsVisible = false };
    /// <summary>The picture that is shown instead of the place itself, or -1.</summary>
    int _shownPicture = -1;

    internal RoomCanvas Canvas => _canvas;
    internal RoomPictureView PictureShown => _picture;

    public RoomsView()
    {
        _step.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent")); _doubt.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        _name.FontFamily = _title.FontFamily = (FontFamily)Application.Current!.FindResource("UiSerif")!;

        var back = new Button { Content = L("← Zum Text"), VerticalAlignment = VerticalAlignment.Center };
        back.Click += (_, _) => CloseRequested?.Invoke(); _all.Click += (_, _) => Choose();
        var bar = new WrapPanel { Margin = new(16, 10, 16, 8), ItemSpacing = 8, LineSpacing = 6, Children = { back, _all, _pics, _title, _beta } };

        _choice = new ScrollViewer { Content = Cards(), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };

        _before.Click += (_, _) => Go(-1); _after.Click += (_, _) => Go(1);
        _play.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _playIcon, _playText } };
        _play.Click += (_, _) => { if (_canvas.Playing) _canvas.Pause(); else _canvas.Play(); };
        _over.Click += (_, _) => _canvas.SeeFromAbove(!_canvas.FromAbove);
        _sure.Click += (_, _) => { _doubtBox.IsVisible = !_doubtBox.IsVisible; _doubtBox.Offset = default; };
        _doubtBox.Content = _doubt;

        var walk = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(0, 6, 0, 0), Children = { _before, _play, _after, _over } };
        _pics.Click += (_, _) => { if (_shownPicture < 0) ShowPictures(); else HidePictures(); };
        _words.IsCheckedChanged += (_, _) => _picture.Words = _words.IsChecked == true;
        _share.Click += (_, _) => { if (_canvas.Shown is { } room && _place is { } place && _shownPicture >= 0) ShareRequested?.Invoke(RoomPictureView.Paint(room, place, RoomPictures.Of(place.Id)[_shownPicture], _words.IsChecked == true), $"{place.Name} – {_name.Text}"); };
        _pictureTools.Children.AddRange([_words, _share]);
        _picture.KeyDown += (_, e) => { if (e.KeyModifiers != KeyModifiers.None) return; switch (e.Key) { case Key.Left or Key.PageUp: Go(-1); break; case Key.Right or Key.PageDown: Go(1); break; case Key.Escape: HidePictures(); break; default: return; } e.Handled = true; };
        _verses.Margin = new(0, 4, 0, 0);
        _card = new Border { CornerRadius = new(18), BorderThickness = new(1), Padding = new(18, 14), Child = new StackPanel { Spacing = 4, Children = { _step, _name, _text, _verses, _sure, _doubtBox, walk, _pictureTools } } };
        _card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface")); _card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder")); _card.Bind(Border.BoxShadowProperty, this.GetResourceObservable("BsLiftShadow"));

        _hint = new Border { Background = new SolidColorBrush(Color.Parse("#0E141C"), 0.74), CornerRadius = new(14), Padding = new(14, 8), Margin = new(16, 12), MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, IsVisible = false, Child = _hintText };
        _hintText.Text = AppPlatform.IsMobile ? L("Wischen: umsehen. Auf den Boden tippen oder den Kreis ziehen: gehen. Auf eine Nummer tippen: hingehen.")
            : L("Ziehen: umsehen. Auf den Boden klicken oder W A S D: gehen. Auf eine Nummer klicken: hingehen.");

        _wait = new Panel { Children = { new Border { Background = new SolidColorBrush(Color.Parse("#1A1613")) }, _waitPicture, new Border { Background = new SolidColorBrush(Color.Parse("#0E141C"), 0.74), CornerRadius = new(16), Padding = new(22, 16), Margin = new(20), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = new StackPanel { Children = { _waitText, _done } } } } };

        var scene = new Panel { ClipToBounds = true, Children = { _canvas, _hint, _picture, _wait } };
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
        // a picture lies beside its card, not under it: that takes more width
        var pictures = _shownPicture >= 0; var narrow = s.Width < (pictures ? 960 : 700);
        _picture.Margin = pictures && !narrow ? new(412, 0, 0, 0) : new(0);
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
        HidePictures(); _choice.IsVisible = true; _stage.IsVisible = false; _all.IsVisible = false; _pics.IsVisible = false; _title.IsVisible = false; _beta.IsVisible = true;
    }

    /// <summary>Goes into a place: builds it away from the UI thread, unless it is the one that still stands.</summary>
    public async Task EnterAsync(RoomInfo place)
    {
        HidePictures(); _building?.Cancel(); var stop = _building = new CancellationTokenSource();
        _choice.IsVisible = false; _stage.IsVisible = true; _all.IsVisible = true; _pics.IsVisible = true; _pics.IsEnabled = false; _title.IsVisible = true; _title.Text = place.Name; Fit(_stage.Bounds.Size);
        _place = place; _doubt.Text = place.Doubt; _doubtBox.IsVisible = false; _hint.IsVisible = false; Tell(0);
        if (_canvas.Shown?.Id != place.Id)
        {
            _canvas.Show(null, []); _waitPicture.Source = Picture(place.Id); _waitText.Text = L("{0} wird aufgebaut …", place.Name); _done.Value = 0; _wait.IsVisible = true; _card.IsEnabled = false;
            Room room; ErrorLog.Trace($"3D {place.Id}: building");
            try
            {
                var progress = new Progress<double>(d => { if (!stop.IsCancellationRequested) _done.Value = d; });
                await Task.Delay(OperatingSystem.IsBrowser() ? 50 : 0);   // (one thread: the waiting picture is drawn first)
                await Task.Run(() => _ = RoomTextures.All);
                room = await Room.BuildAsync(place.Id, stop.Token, progress);
            }
            catch (Exception) when (stop.IsCancellationRequested) { return; }
            catch (Exception ex) { ErrorLog.Write(ex); _waitText.Text = L("Der Ort konnte nicht aufgebaut werden: {0}", ex.Message); return; }
            if (stop.IsCancellationRequested) return;
            _wait.IsVisible = false; _card.IsEnabled = true;
            ErrorLog.Trace($"3D {place.Id}: built, {room.Tree.All.Count} faces, {GC.GetTotalMemory(false) >> 20} MB in use");
            _canvas.NoCard = !_trial.Begin(place.Id);
            if (_canvas.NoCard) ErrorLog.Trace($"3D {place.Id}: the app ended here last time, now without the graphics card");
            else DispatcherTimer.RunOnce(() => _trial.Passed(place.Id), TimeSpan.FromSeconds(10));
            _canvas.Show(room, place.Stations.Select(s => s.Name));
        }
        else { _wait.IsVisible = false; _card.IsEnabled = true; Tell(_canvas.Station); }
        _pics.IsEnabled = true; _hint.IsVisible = true; Dispatcher.UIThread.Post(() => _canvas.Focus(), DispatcherPriority.Loaded);
    }

    /// <summary>Nothing moves any more on a page that nobody sees.</summary>
    public void Rest() => _canvas.Rest();

    // ---- telling --------------------------------------------------------------------------------------------------------

    void Tell(int station)
    {
        if (_place is not { } place || _shownPicture >= 0) return;
        var s = place.Stations[station]; Tell(station, place.Stations.Count, s.Name, s.Text, s.Verses);
        ToolTip.SetTip(_before, L("Station davor")); ToolTip.SetTip(_after, L("Nächste Station"));
    }

    void Tell(int at, int count, string name, string text, IReadOnlyList<VerseRef> verses)
    {
        _step.Text = $"{at + 1} / {count}"; _name.Text = name; _text.Text = text;
        _verses.Children.Clear();
        foreach (var v in verses)
        {
            var b = new Button { Content = Label(v), Padding = new(12, 5) }; ToolTip.SetTip(b, L("{0} lesen", Label(v)));
            b.Click += (_, _) => OpenVerse?.Invoke(v.Book, v.Chapter, v.Verse); _verses.Children.Add(b);
        }
        _before.IsEnabled = at > 0; _after.IsEnabled = at < count - 1;
    }

    /// <summary>One station or one picture on or back.</summary>
    void Go(int by)
    {
        if (_shownPicture < 0) { _canvas.GoTo(_canvas.Station + by); return; }
        if (_place is { } place && _shownPicture + by is >= 0 and var next && next < RoomPictures.Of(place.Id).Count) ShowPicture(next);
    }

    // ---- pictures -------------------------------------------------------------------------------------------------------

    /// <summary>The pictures of this place, from the one of the station where one stands, else from the first.</summary>
    void ShowPictures()
    {
        if (_place is not { } place || _canvas.Shown is not { } room || room.Id != place.Id) return;
        var here = place.Stations[_canvas.Station].Id; var all = RoomPictures.Of(place.Id); var at = 0;
        for (var i = 0; i < all.Count; i++) if (all[i].Station == here) { at = i; break; }
        _canvas.Rest(); ShowPicture(at);
    }

    void ShowPicture(int i)
    {
        if (_place is not { } place) return;
        _shownPicture = i; var all = RoomPictures.Of(place.Id); var (name, text, verses) = RoomPictures.Text(place, all[i]);
        Tell(i, all.Count, name, text, verses); ToolTip.SetTip(_before, L("Bild davor")); ToolTip.SetTip(_after, L("Nächstes Bild"));
        _picture.Show(_canvas.Shown, place, all[i]); Swap(true); _picture.Focus();
    }

    void HidePictures()
    {
        if (_shownPicture < 0) return;
        _shownPicture = -1; _picture.Show(null, null, null); Swap(false); if (_place is not null) Tell(_canvas.Station); _canvas.Focus();
    }

    void Swap(bool pictures)
    {
        _picture.IsVisible = _pictureTools.IsVisible = pictures; _canvas.IsVisible = _play.IsVisible = _over.IsVisible = !pictures; _hint.IsVisible = false;
        _pics.Content = pictures ? L("Wieder hineingehen") : L("Bilder"); Fit(_stage.Bounds.Size);
    }

    void PlayLook()
    {
        _playIcon.Data = Geometry.Parse(_canvas.Playing ? "M8 5v14 M16 5v14" : "M7 4l13 8-13 8z");
        _playText.Text = _canvas.Playing ? L("Anhalten") : L("Rundgang");
    }
}
