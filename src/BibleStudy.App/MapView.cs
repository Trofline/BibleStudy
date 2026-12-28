using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>Map of the places of a chapter or a whole book: places as dots, the order of mention as a dashed route.</summary>
public sealed class MapView : UserControl
{
    /// <summary>Book id, chapter, verse.</summary>
    public event Action<string, int, int>? OpenVerse;
    public event Action? CloseRequested;

    public Func<Task<WorldMap>>? MapProvider { get; set; }
    public Func<string, int, Task<IReadOnlyList<MapPlace>>>? PlacesProvider { get; set; }
    public Func<string, string>? BookNames { get; set; }
    public Func<string, int>? BookOrder { get; set; }
    /// <summary>The user asked for the journey of a person (name as typed).</summary>
    public event Action<string>? RouteRequested;
    readonly TextBox _personBox = new() { Width = 215 };
    readonly Button _personBtn = new();
    bool _hitMode;
    readonly Dictionary<string, List<VerseRef>> _hitMentions = [];

    readonly MapCanvas _canvas = new();
    readonly ToggleButton _chapterBtn = new() { Content = L("Kapitel"), IsChecked = true };
    readonly ToggleButton _bookBtn = new() { Content = L("Ganzes Buch") };
    readonly CheckBox _routeBox = new() { Content = L("Weg in Reihenfolge der Erwähnung"), IsChecked = true };
    readonly Button _playBtn = new() { IsVisible = false };
    readonly ComboBox _speedBox = new() { IsVisible = false, ItemsSource = new[] { L("Langsam"), L("Normal"), L("Schnell") }, SelectedIndex = 1 };
    /// <summary>False when the program runs without animations: the journey then jumps from place to place.</summary>
    public Func<bool>? AnimationsEnabled { get; set; }
    readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _hint = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _detailTitle = new() { FontWeight = FontWeight.SemiBold, FontSize = 15 };
    readonly TextBlock _detailInfo = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    readonly WrapPanel _detailChips = new();
    readonly Border _detail = new() { CornerRadius = new(12), Padding = new(14, 10), Margin = new(16, 0, 16, 8), IsVisible = false, BorderThickness = new(1) };

    string _book = "", _bookName = "";
    int _chapter, _chapters;
    WorldMap? _map;
    readonly Dictionary<string, List<(int Chapter, int Verse)>> _mentions = [];
    int _generation;

    public MapView()
    {
        _hint.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        _detailInfo.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        _detailTitle.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        _detail.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        _detail.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        _detail.Child = new StackPanel { Children = { _detailTitle, _detailInfo, _detailChips } };

        var back = new Button { Content = L("← Zum Text") };
        back.Click += (_, _) => CloseRequested?.Invoke();
        var strip = new WrapPanel { Margin = new(16, 10, 16, 6) };
        void Add(Control c, double right = 10) { c.Margin = new(0, 0, right, 4); c.VerticalAlignment = VerticalAlignment.Center; strip.Children.Add(c); }
        Add(back, 16); Add(_chapterBtn, 4); Add(_bookBtn, 16); Add(_routeBox, 16); Add(_title);
        _personBox.PlaceholderText = L("Reiseweg von … (Person)"); _personBtn.Content = L("Reiseweg zeigen");
        ToolTip.SetTip(_personBtn, L("Die Orte, die in der Nähe der Verse einer Person genannt werden, in der Reihenfolge der Bibel"));
        Add(_personBox, 6); Add(_personBtn, 10);
        _playBtn.Content = L("▶ Reise abspielen");
        ToolTip.SetTip(_playBtn, L("Zeigt den Weg Schritt für Schritt: Der Reihe nach erscheinen die Orte, ein Punkt wandert von einem zum nächsten"));
        Add(_playBtn, 6); Add(_speedBox, 16);
        _playBtn.Click += (_, _) => { if (_canvas.IsPlaying) _canvas.Stop(); else { _detail.IsVisible = false; _canvas.Play(AnimationsEnabled?.Invoke() ?? true, _speedBox.SelectedIndex); } };
        _speedBox.SelectionChanged += (_, _) => _canvas.SpeedLevel = _speedBox.SelectedIndex;
        _canvas.PlayStateChanged += () => { _playBtn.Content = _canvas.IsPlaying ? L("⏸ Anhalten") : L("▶ Reise abspielen"); };
        _canvas.StepChanged += StepShown;
        _personBtn.Click += (_, _) => { if (!string.IsNullOrWhiteSpace(_personBox.Text)) RouteRequested?.Invoke(_personBox.Text.Trim()); };
        _personBox.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter && !string.IsNullOrWhiteSpace(_personBox.Text)) RouteRequested?.Invoke(_personBox.Text.Trim()); };
        var hintRow = new Border { Height = 24, Padding = new(16, 0), Child = _hint };

        var source = new TextBlock { FontSize = 11, Margin = new(16, 4, 16, 8), Text = $"{WorldMap.Attribution} · {Core.Providers.HelloAoProvider.PlacesAttribution}", TextWrapping = TextWrapping.Wrap };
        source.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        var bottom = new StackPanel { Children = { _detail, source } };

        var dock = new DockPanel();
        DockPanel.SetDock(strip, Dock.Top); DockPanel.SetDock(hintRow, Dock.Top); DockPanel.SetDock(bottom, Dock.Bottom);
        dock.Children.Add(strip); dock.Children.Add(hintRow); dock.Children.Add(bottom); dock.Children.Add(_canvas);
        Content = dock;

        _chapterBtn.Click += async (_, _) => { _chapterBtn.IsChecked = true; _bookBtn.IsChecked = false; await LoadAsync(); };
        _bookBtn.Click += async (_, _) => { _bookBtn.IsChecked = true; _chapterBtn.IsChecked = false; await LoadAsync(); };
        _routeBox.IsCheckedChanged += (_, _) => { _canvas.ShowRoute = _routeBox.IsChecked == true; UpdatePlayButton(); };
        _canvas.Hovered += text => _hint.Text = text;
        _canvas.Selected += ShowDetail;
    }

    public async Task OpenAsync(string book, string bookName, int chapter, int chapters)
    {
        _hitMode = false; _chapterBtn.IsVisible = true; _bookBtn.IsVisible = true; _routeBox.IsVisible = true; _canvas.ShowRoute = _routeBox.IsChecked == true;
        await OpenCoreAsync(book, bookName, chapter, chapters);
    }

    async Task OpenCoreAsync(string book, string bookName, int chapter, int chapters)
    {
        _book = book; _bookName = bookName; _chapter = chapter; _chapters = chapters;
        _detail.IsVisible = false;
        await LoadAsync();
    }

    /// <summary>The places named in the verses that a search found: the bigger the dot, the more of the hits mention it.</summary>
    public void ShowMessage(string text) => _hint.Text = text;

    public async Task OpenHitsAsync(string title, IReadOnlyList<VerseRef> hits, bool route = false)
    {
        _hitMode = true; _detail.IsVisible = false;
        _chapterBtn.IsVisible = false; _bookBtn.IsVisible = false; _routeBox.IsVisible = false;
        _canvas.ShowRoute = route;
        var generation = ++_generation;
        _title.Text = title;
        try
        {
            if (_map is null)
            {
                _hint.Text = L("Karte wird geladen (einmalig, danach offline) …");
                _map = await MapProvider!();
                _canvas.SetMap(_map);
                if (generation != _generation) return;
            }
            var byChapter = hits.GroupBy(h => (h.Book, h.Chapter)).ToList();
            var found = new Dictionary<string, (MapPlace Place, List<VerseRef> Verses)>();
            using var gate = new SemaphoreSlim(8);
            var done = 0; var shown = false;   // a late count must not stand over the result
            await Task.WhenAll(byChapter.Select(async group =>
            {
                await gate.WaitAsync();
                try
                {
                    var places = await PlacesProvider!(group.Key.Book, group.Key.Chapter);
                    var verses = group.Select(h => h.Verse).ToHashSet();
                    if (route) foreach (var v in verses.ToList()) { verses.Add(v - 1); verses.Add(v + 1); }   // a journey names its places next to the person
                    lock (found)
                        foreach (var place in places)
                            foreach (var v in place.Verses.Where(verses.Contains))
                            {
                                if (!found.TryGetValue(place.Id, out var entry)) found[place.Id] = entry = (place, []);
                                entry.Verses.Add(new VerseRef(group.Key.Book, group.Key.Chapter, v));
                            }
                }
                catch (HttpRequestException) { /* a chapter without data is skipped */ }
                finally
                {
                    gate.Release();
                    var n = Interlocked.Increment(ref done);
                    if (n % 10 == 0) Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (generation == _generation && !shown) _hint.Text = L("Orte der Treffer werden gesucht … {0}/{1} Kapitel", n, byChapter.Count); });
                }
            }));
            if (generation != _generation) return;
            shown = true;
            var ordered = route
                ? found.Values.OrderBy(e => e.Verses.Min(v => (BookOrder?.Invoke(v.Book) ?? 0) * 1_000_000 + v.Chapter * 1000 + v.Verse)).ToList()
                : found.Values.OrderByDescending(e => e.Verses.Distinct().Count()).ToList();
            _hitMentions.Clear();
            foreach (var e in ordered) _hitMentions[e.Place.Id] = e.Verses.Distinct().OrderBy(v => BookOrder?.Invoke(v.Book) ?? 0).ThenBy(v => v.Chapter).ThenBy(v => v.Verse).ToList();
            _canvas.SetPlaces(ordered.Select(e => e.Place).ToList(), route ? null : ordered.Select(e => e.Verses.Distinct().Count()).ToList());
            UpdatePlayButton();
            _hint.Text = ordered.Count == 0 ? L("In den Treffern kommen keine Orte mit Koordinaten vor.")
                : L("{0} Orte in {1} Treffern · Punktgröße = Zahl der Verse · Ort anklicken: Stellen", ordered.Count, hits.Count);
        }
        catch (Exception ex) { if (generation == _generation) _hint.Text = L("Karte nicht verfügbar: ") + NetError.Describe(ex); }
    }

    async Task LoadAsync()
    {
        var generation = ++_generation;
        var wholeBook = _bookBtn.IsChecked == true;
        _title.Text = wholeBook ? _bookName : $"{_bookName} {_chapter}";
        try
        {
            if (_map is null)
            {
                _hint.Text = L("Karte wird geladen (einmalig, danach offline) …");
                _map = await MapProvider!();
                _canvas.SetMap(_map);
                if (generation != _generation) return;
            }
            _hint.Text = wholeBook ? L("Orte des Buches werden geladen …") : "";
            var places = new List<MapPlace>();
            var seen = new HashSet<string>();
            var chapters = wholeBook ? Enumerable.Range(1, _chapters).ToList() : [_chapter];
            using var gate = new SemaphoreSlim(8);
            var results = await Task.WhenAll(chapters.Select(async c =>
            {
                await gate.WaitAsync();
                try { return (Chapter: c, Places: await PlacesProvider!(_book, c)); }
                catch (HttpRequestException) { return (Chapter: c, Places: (IReadOnlyList<MapPlace>)[]); }
                finally { gate.Release(); }
            }));
            if (generation != _generation) return; // the user switched scope meanwhile
            _mentions.Clear();   // only now: until here the places before stand on the map and can be tapped
            foreach (var (chapter, list) in results.OrderBy(r => r.Chapter))
                foreach (var place in list)
                {
                    if (!_mentions.TryGetValue(place.Id, out var mentions)) _mentions[place.Id] = mentions = [];
                    mentions.AddRange(place.Verses.Select(v => (chapter, v)));
                    if (seen.Add(place.Id)) places.Add(place);
                }
            _canvas.SetPlaces(places);
            UpdatePlayButton();
            _hint.Text = places.Count == 0 ? L("Keine Orte mit Koordinaten in diesem Abschnitt.") : L("{0} Orte · Mausrad: zoomen · ziehen: verschieben · Ort anklicken: Stellen", places.Count);
        }
        catch (Exception ex) { if (generation == _generation) _hint.Text = L("Karte nicht verfügbar: ") + NetError.Describe(ex); }
    }

    void UpdatePlayButton()
    {
        var can = _canvas.CanPlay;
        _playBtn.IsVisible = can; _speedBox.IsVisible = can;
        if (!can) _canvas.Stop();
    }

    /// <summary>While the journey plays: which place we are at and where the text mentions it.</summary>
    void StepShown(int index, int count, MapPlace place)
    {
        var first = _hitMode
            ? _hitMentions.GetValueOrDefault(place.Id)?.FirstOrDefault() is { } r ? $"{BookNames?.Invoke(r.Book) ?? r.Book} {Loc.Place(r.Chapter, r.Verse)}" : ""
            : _mentions.GetValueOrDefault(place.Id) is { Count: > 0 } m ? $"{_bookName} {Loc.Place(m[0].Chapter, m[0].Verse)}" : "";
        _hint.Text = $"{index + 1}/{count} · {place.Name}" + (first.Length > 0 ? " · " + first : "");
    }

    void ShowDetail(MapPlace? place)
    {
        if (place is null) { _detail.IsVisible = false; return; }
        _detailTitle.Text = place.Name;
        _detailInfo.Text = $"{(string.IsNullOrEmpty(place.FeatureType) ? L("Ort") : place.FeatureType)} · {place.Latitude.ToString("0.00", CultureInfo.InvariantCulture)}°, {place.Longitude.ToString("0.00", CultureInfo.InvariantCulture)}°";
        _detailChips.Children.Clear();
        if (_hitMode)
        {
            foreach (var r in _hitMentions.GetValueOrDefault(place.Id, []).Take(40))
            {
                var chip = new Button { Content = $"{BookNames?.Invoke(r.Book) ?? r.Book} {Loc.Place(r.Chapter, r.Verse)}", FontSize = 12, Padding = new(8, 2), Margin = new(0, 6, 6, 0) };
                var target = r;
                chip.Click += (_, _) => OpenVerse?.Invoke(target.Book, target.Chapter, target.Verse);
                _detailChips.Children.Add(chip);
            }
            _detailInfo.Text += $" · {L("{0} Verse", _hitMentions.GetValueOrDefault(place.Id, []).Count)}";
            _detail.IsVisible = true;
            return;
        }
        foreach (var (chapter, verse) in _mentions.GetValueOrDefault(place.Id, []).Take(30))
        {
            var chip = new Button { Content = $"{_bookName} {Loc.Place(chapter, verse)}", FontSize = 12, Padding = new(8, 2), Margin = new(0, 6, 6, 0) };
            var (c, v) = (chapter, verse);
            chip.Click += (_, _) => OpenVerse?.Invoke(_book, c, v);
            _detailChips.Children.Add(chip);
        }
        _detail.IsVisible = true;
    }
}

/// <summary>Mercator map drawn from Natural Earth outlines; wheel zooms, dragging pans.</summary>
sealed class MapCanvas : Control
{
    public event Action<string>? Hovered;
    public event Action<MapPlace?>? Selected;

    static readonly IBrush Ocean = new SolidColorBrush(Color.Parse("#0d1b2a"));
    static readonly IBrush Land = new SolidColorBrush(Color.Parse("#24303d"));
    static readonly Pen Coast = new(new SolidColorBrush(Color.Parse("#3a4a5c")), 0.6);

    public MapCanvas()
    {
        ClipToBounds = true; // the map is larger than the window
        // two fingers zoom (a phone has no mouse wheel)
        GestureRecognizers.Add(new PinchGestureRecognizer());
        AddHandler(PinchEvent, (_, e) =>
        {
            if (_pinchBase < 0) { _pinchBase = _scale; _dragFrom = null; }
            ZoomAt(e.ScaleOrigin, _pinchBase * e.Scale);
            e.Handled = true;
        });
        AddHandler(PinchEndedEvent, (_, _) => _pinchBase = -1);
    }

    double _pinchBase = -1;

    /// <summary>Another scale; the place at <paramref name="p"/> stays where it is.</summary>
    void ZoomAt(Point p, double scale)
    {
        var before = (X: _cx + (p.X - Bounds.Width / 2) / _scale, Y: _cy - (p.Y - Bounds.Height / 2) / _scale);
        _scale = Math.Clamp(scale, 2, 3000);
        _cx = before.X - (p.X - Bounds.Width / 2) / _scale; _cy = before.Y + (p.Y - Bounds.Height / 2) / _scale;
        InvalidateVisual();
    }

    StreamGeometry? _land, _lakes, _rivers;
    IReadOnlyList<MapPlace> _places = [];
    int _hover = -1, _selected = -1;
    double _cx = 35, _cy = MercY(31.5), _scale = 20;
    Point? _dragFrom; Vector _dragCenter; bool _dragged;
    bool _showRoute = true;

    /// <summary>False: the names stand without the number of their order.</summary>
    public bool Numbered { get; set; } = true;

    public bool ShowRoute { get => _showRoute; set { _showRoute = value; if (!value) Stop(); InvalidateVisual(); } }

    // ---- the journey as an animation ----------------------------------------------------------------------------------
    public event Action? PlayStateChanged;
    /// <summary>Index of the place we are at (or on the way to), count of places, the place.</summary>
    public event Action<int, int, MapPlace>? StepChanged;
    Avalonia.Threading.DispatcherTimer? _timer;
    System.Diagnostics.Stopwatch? _clock;
    double _playPos = -1;       // 0 = at the first place; 1.5 = halfway between the second and the third
    bool _smooth = true;
    int _lastStep = -1;
    public bool IsPlaying => _timer is not null;
    public bool CanPlay => _showRoute && _places.Count > 1 && _weights is null;
    public int SpeedLevel { get; set; } = 1;

    // seconds for one place: slow, normal, fast
    double SecondsPerPlace => SpeedLevel switch { 0 => 2.8, 2 => 0.9, _ => 1.7 };

    public void Play(bool smooth, int speedLevel)
    {
        if (!CanPlay) return;
        Stop();
        SpeedLevel = speedLevel; _smooth = smooth; _playPos = 0; _lastStep = -1;
        _clock = System.Diagnostics.Stopwatch.StartNew();
        var last = TimeSpan.Zero;
        _timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(smooth ? 16 : 100) };
        _timer.Tick += (_, _) =>
        {
            var now = _clock!.Elapsed;
            _playPos += (now - last).TotalSeconds / SecondsPerPlace;
            last = now;
            if (_playPos >= _places.Count - 1 + 0.9) { Stop(); return; }   // a short rest on the last place, then the normal picture
            var step = (int)Math.Min(_places.Count - 1, Math.Floor(_playPos + (_smooth ? 0.35 : 0)));
            if (step != _lastStep) { _lastStep = step; StepChanged?.Invoke(step, _places.Count, _places[step]); }
            InvalidateVisual();
        };
        _timer.Start();
        PlayStateChanged?.Invoke();
        InvalidateVisual();
    }

    public void Stop()
    {
        if (_timer is null) return;
        _timer.Stop(); _timer = null; _clock = null; _playPos = -1; _lastStep = -1;
        PlayStateChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Position of the moving point: it travels in the first part of each step and rests on the place for the rest.</summary>
    Point? Marker()
    {
        if (_playPos < 0 || _places.Count == 0) return null;
        var k = (int)Math.Min(Math.Floor(_playPos), _places.Count - 1);
        if (k >= _places.Count - 1) return ToScreen(_places[^1]);
        var f = _smooth ? Math.Clamp((_playPos - k) / 0.65, 0, 1) : (_playPos - k >= 0.5 ? 1 : 0);
        f = f * f * (3 - 2 * f);
        var a = ToScreen(_places[k]); var b = ToScreen(_places[k + 1]);
        return new Point(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
    }

    /// <summary>How many places the journey has reached (the one the point is on, or is travelling to).</summary>
    int Reached => _playPos < 0 ? _places.Count - 1 : (int)Math.Min(_places.Count - 1, Math.Floor(_playPos + (_smooth ? 0.65 : 0.5)));

    static double MercY(double lat) => 180 / Math.PI * Math.Log(Math.Tan(Math.PI / 4 + Math.Clamp(lat, -85, 85) * Math.PI / 360));

    static StreamGeometry Build(IEnumerable<double[]> shapes, bool closed)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        foreach (var s in shapes)
        {
            if (s.Length < 4) continue;
            ctx.BeginFigure(new Point(s[0], MercY(s[1])), closed);
            for (var i = 2; i < s.Length; i += 2) ctx.LineTo(new Point(s[i], MercY(s[i + 1])));
            ctx.EndFigure(closed);
        }
        return g;
    }

    public void SetMap(WorldMap map)
    {
        _land = Build(map.Land, true); _lakes = Build(map.Lakes, true); _rivers = Build(map.Rivers, false);
        InvalidateVisual();
    }

    IReadOnlyList<int>? _weights;

    public void SetPlaces(IReadOnlyList<MapPlace> places, IReadOnlyList<int>? weights = null)
    {
        Stop();
        _places = places; _weights = weights; _hover = -1; _selected = -1;
        Selected?.Invoke(null);
        Fit();
        InvalidateVisual();
    }

    void Fit()
    {
        if (_places.Count == 0 || Bounds.Width < 50) return;
        double minX = _places.Min(p => p.Longitude), maxX = _places.Max(p => p.Longitude), minY = _places.Min(p => MercY(p.Latitude)), maxY = _places.Max(p => MercY(p.Latitude));
        _cx = (minX + maxX) / 2; _cy = (minY + maxY) / 2;
        var spanX = Math.Max(maxX - minX, 4) * 1.35; var spanY = Math.Max(maxY - minY, 4) * 1.35;
        _scale = Math.Clamp(Math.Min(Bounds.Width / spanX, Bounds.Height / spanY), 4, 250);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); Fit(); }

    Point ToScreen(MapPlace p) => new((p.Longitude - _cx) * _scale + Bounds.Width / 2, -(MercY(p.Latitude) - _cy) * _scale + Bounds.Height / 2);

    static IBrush ColorOf(string type) => new SolidColorBrush(Color.Parse(type switch
    {
        "City" or "Town" => "#f2c14e", "Region" or "Country" => "#8ab4f8", "Mountain" or "Hill" => "#c58a5a",
        "River" or "Sea" or "Lake" or "Water" or "Wadi" => "#5bc0de", _ => "#d98cb3",
    }));

    public override void Render(DrawingContext dc)
    {
        dc.DrawRectangle(Ocean, null, new Rect(Bounds.Size));
        if (_land is not null)
        {
            var m = Matrix.CreateTranslation(-_cx, -_cy) * Matrix.CreateScale(_scale, -_scale) * Matrix.CreateTranslation(Bounds.Width / 2, Bounds.Height / 2);
            using (dc.PushTransform(m))
            {
                dc.DrawGeometry(Land, new Pen(Coast.Brush, 0.7 / _scale), _land);
                dc.DrawGeometry(Ocean, null, _lakes!);
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.Parse("#2f6f9f")), 1.2 / _scale), _rivers!);
            }
        }
        var accent = this.TryFindResource("BsAccent", ActualThemeVariant, out var a) && a is IBrush ab ? ab : Brushes.Gold;
        IBrush text = new SolidColorBrush(Color.Parse("#F1EDE4"));   // the map is dark in every theme
        var playing = _playPos >= 0;
        var marker = playing ? Marker() : null;
        if (_showRoute && _places.Count > 1)
        {
            // dashed route; while playing, the part that was travelled is drawn solid and the rest only faintly
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(ToScreen(_places[0]), false);
                for (var i = 1; i < _places.Count; i++) ctx.LineTo(ToScreen(_places[i]));
                ctx.EndFigure(false);
            }
            var accentColor = (accent as ISolidColorBrush)?.Color ?? Colors.Gold;
            dc.DrawGeometry(null, new Pen(playing ? new SolidColorBrush(accentColor, 0.22) : accent, 1.8, new DashStyle([4, 3], 0)), geometry);
            if (playing && marker is { } m)
            {
                var k = (int)Math.Min(Math.Floor(_playPos), _places.Count - 1);
                var done = new StreamGeometry();
                using (var ctx = done.Open())
                {
                    ctx.BeginFigure(ToScreen(_places[0]), false);
                    for (var i = 1; i <= k; i++) ctx.LineTo(ToScreen(_places[i]));
                    if (k < _places.Count - 1) ctx.LineTo(m);
                    ctx.EndFigure(false);
                }
                dc.DrawGeometry(null, new Pen(accent, 3.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), done);
            }
        }
        var written = new List<Rect>();   // a small map has no room for all names: one that would lie on another is left out
        for (var i = 0; i < _places.Count; i++)
        {
            var p = ToScreen(_places[i]);
            if (p.X < -20 || p.Y < -20 || p.X > Bounds.Width + 20 || p.Y > Bounds.Height + 20) continue;
            var radius = Radius(i) + (i == _selected ? 3 : i == _hover ? 2 : 0);
            var ahead = playing && i > Reached;   // not yet visited: only a faint dot
            using (dc.PushOpacity(ahead ? 0.28 : 1))
                dc.DrawEllipse(ColorOf(_places[i].FeatureType), new Pen(i == _selected ? text : Brushes.Black, i == _selected ? 2 : 1), p, radius, radius);
            if (playing && i == Reached)
            {
                var pulse = 5 + 3 * Math.Sin(_clock!.Elapsed.TotalSeconds * 6);
                dc.DrawEllipse(null, new Pen(accent, 2.2), p, radius + pulse, radius + pulse);
            }
            if (ahead) continue;
            if (_places.Count <= 40 || i == _hover || i == _selected || _scale > 40 || (playing && i == Reached))
            {
                var label = new FormattedText($"{(Numbered && _weights is null && _places.Count <= 60 ? (i + 1) + " " : "")}{_places[i].Name}{(_weights is null ? "" : $" ({_weights[i]})")}", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 11, text);
                // left of the place where the right edge would cut its name off
                var x = p.X + 14 + label.Width > Bounds.Width && p.X - 14 - label.Width > 0 ? p.X - label.Width - 14 : p.X + 8;
                var box = new Rect(x, p.Y - label.Height / 2 - 1, label.Width + 6, label.Height + 2);
                if (!Numbered && written.Any(w => w.Intersects(box))) continue;
                written.Add(box);
                dc.DrawRectangle(new SolidColorBrush(Color.Parse("#0d1b2a"), 0.65), null, box);
                dc.DrawText(label, new Point(x + 3, p.Y - label.Height / 2));
            }
        }
        if (marker is { } mk)
        {
            dc.DrawEllipse(new SolidColorBrush((accent as ISolidColorBrush)?.Color ?? Colors.Gold, 0.3), null, mk, 13, 13);
            dc.DrawEllipse(accent, new Pen(Brushes.Black, 1.5), mk, 7, 7);
        }
        if (_places.Count == 0)
            dc.DrawText(new FormattedText(L("Keine Orte mit Koordinaten in diesem Abschnitt."), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 14, text) { MaxTextWidth = Math.Max(40, Bounds.Width - 48) }, new Point(24, 20));
    }

    double Radius(int i) => _weights is null ? 5 : Math.Min(22, 4 + 2.4 * Math.Sqrt(_weights[i]));

    int HitTest(Point p)
    {
        for (var i = _places.Count - 1; i >= 0; i--) { var s = ToScreen(_places[i]); var r = Math.Max(9, Radius(i)); if (Math.Abs(s.X - p.X) <= r && Math.Abs(s.Y - p.Y) <= r) return i; }
        return -1;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_dragFrom is { } from && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            if (Math.Abs(p.X - from.X) + Math.Abs(p.Y - from.Y) > 3) _dragged = true;
            if (_dragged)
            {
                _cx = _dragCenter.X - (p.X - from.X) / _scale; _cy = _dragCenter.Y + (p.Y - from.Y) / _scale;
                InvalidateVisual();
            }
            return;
        }
        var i = HitTest(p);
        if (i == _hover) return;
        _hover = i;
        Cursor = i >= 0 ? new Cursor(StandardCursorType.Hand) : null;
        Hovered?.Invoke(i < 0 ? "" : $"{_places[i].Name} · {_places[i].FeatureType}");
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragFrom = e.GetPosition(this); _dragCenter = new Vector(_cx, _cy); _dragged = false;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_dragFrom is { } from && !_dragged)
        {
            _selected = HitTest(from);
            Selected?.Invoke(_selected >= 0 ? _places[_selected] : null);
            InvalidateVisual();
        }
        _dragFrom = null;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); _dragFrom = null; }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (e.Delta.Y == 0) return;   // a wheel pushed sideways zoomed out
        ZoomAt(e.GetPosition(this), _scale * (e.Delta.Y > 0 ? 1.25 : 1 / 1.25));
        e.Handled = true;
    }
}
