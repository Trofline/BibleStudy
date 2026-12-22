using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// The projector view: a verse or a piece of the materials large and calm on a second screen (a projector or a TV), whatever the program looks
/// like; the program's own window stays as it is. Behind the words lies the landscape of the book, the plain night or paper. Long texts get
/// smaller, so all of it fits. One text fades softly into the next.
/// Keys: arrows, space and Page up/down go on or back, + and − change the size, L the ground, B makes the screen black and back, F11 or a double
/// click switches full screen, Esc closes. The mouse (or a tap) brings up a small bar with the same; a swipe goes on or back.
/// </summary>
public sealed class ProjectorWindow : Window
{
    /// <summary>What lies behind the words.</summary>
    public enum Ground { Scene, Night, Paper }

    readonly FontFamily _font;
    readonly Border _back = new();
    readonly BookScene _scene = new();
    readonly Border _dim = new() { Background = new SolidColorBrush(Color.FromArgb(0x38, 6, 8, 14)) };
    readonly Panel _stage = new();
    readonly Border _black = new() { Background = Brushes.Black, IsVisible = false };
    readonly Border _bar;
    readonly DispatcherTimer _barTimer = new() { Interval = TimeSpan.FromSeconds(2.6) };
    Control? _page;
    Ground _ground = Ground.Scene;
    double _size = 1;
    BookScene.Spec? _spec;
    bool _verses, _qr;
    (string Url, string Caption) _qrShown;
    Point? _down;

    /// <summary>On (+1) or back (−1), asked for with the keys, the bar or a swipe.</summary>
    public event Action<int>? Step;
    /// <summary>The ground or the size was changed here (to remember it).</summary>
    public event Action? LookChanged;

    public bool IsBlack { get; private set; }
    public string ShownTitle { get; private set; } = "";
    public string ShownText { get; private set; } = "";
    public bool ShowsQr => _qr;

    public ProjectorWindow(FontFamily font)
    {
        _font = font;
        Title = "BibleStudy – Beamer";
        Width = 1100; Height = 680; MinWidth = 320; MinHeight = 240;
        Background = new SolidColorBrush(Color.Parse("#0E0D0B"));
        _bar = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 26), Padding = new(8, 6), CornerRadius = new(26),
            Background = new SolidColorBrush(Color.FromArgb(0xD8, 24, 26, 32)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), BorderThickness = new(1), Opacity = 0, IsHitTestVisible = false,
        };
        BuildBar();
        // the landscape is always the evening one: light letters on it are easy to read
        var scene = new ThemeVariantScope { RequestedThemeVariant = ThemeVariant.Dark, Child = _scene };
        Content = new Panel { Background = Brushes.Transparent, Children = { _back, scene, _dim, _stage, _black, _bar } };
        ApplyGround();
        SizeChanged += (_, _) => Fit();
        KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Escape: Close(); break;
                case Key.Right or Key.Down or Key.Space or Key.PageDown or Key.Enter: Step?.Invoke(1); break;
                case Key.Left or Key.Up or Key.PageUp or Key.Back: Step?.Invoke(-1); break;
                case Key.B or Key.OemPeriod: ToggleBlack(); break;
                case Key.F11 or Key.F: ToggleFullScreen(); break;
                case Key.L: NextGround(); break;
                case Key.OemPlus or Key.Add: Resize(1); break;
                case Key.OemMinus or Key.Subtract: Resize(-1); break;
                default: return;
            }
            e.Handled = true;
        };
        DoubleTapped += (_, e) => { if (e.Source is Visual v && !OnBar(v)) ToggleFullScreen(); };
        PointerMoved += (_, e) => { if (e.Pointer.Type == PointerType.Mouse) ShowBar(); };
        PointerPressed += (_, e) => _down = e.Source is Visual v && OnBar(v) ? null : e.GetPosition(this);
        PointerReleased += (_, e) =>
        {
            if (_down is not { } from) return;
            _down = null;
            var d = e.GetPosition(this) - from;
            if (Math.Abs(d.X) > 60 && Math.Abs(d.X) > 1.5 * Math.Abs(d.Y)) Step?.Invoke(d.X < 0 ? 1 : -1);
            else if (e.Pointer.Type != PointerType.Mouse && Math.Abs(d.X) < 12 && Math.Abs(d.Y) < 12) { if (_bar.IsHitTestVisible) HideBar(); else ShowBar(); }
        };
        _barTimer.Tick += (_, _) => { if (!_bar.IsPointerOver) HideBar(); };
        Closed += (_, _) => _barTimer.Stop();
    }

    // ---- the ground and the size ----------------------------------------------------------------------------------------

    public Ground Look { get => _ground; set { if (_ground == value) return; _ground = value; ApplyGround(); Redraw(); } }

    /// <summary>How large the letters are, 1 = normal (0.6 to 1.8).</summary>
    public double LetterSize { get => _size; set { value = Math.Clamp(value, 0.6, 1.8); if (Math.Abs(_size - value) < 0.001) return; _size = value; Redraw(); } }

    public void NextGround() { Look = (Ground)(((int)_ground + 1) % 3); LookChanged?.Invoke(); }
    public void Resize(int by) { LetterSize = Math.Round(_size + by * 0.1, 2); LookChanged?.Invoke(); }

    /// <summary>The landscape of the book that is shown (null: none, then the night takes its place).</summary>
    public void SetScene(BookScene.Spec? spec) { if (_spec == spec) return; _spec = spec; ApplyGround(); }

    bool Paper => _ground == Ground.Paper;
    IBrush TextInk => new SolidColorBrush(Color.Parse(Paper ? "#2B2620" : "#F6F1E7"));
    IBrush PlaceInk => new SolidColorBrush(Color.Parse(Paper ? "#8A6A2F" : "#E2C27E"));

    void ApplyGround()
    {
        var scene = _ground == Ground.Scene && _spec is not null;
        _scene.IsVisible = _dim.IsVisible = scene;
        _scene.Show(scene ? _spec : null);
        _back.Background = Paper ? new SolidColorBrush(Color.Parse("#FBF6EA")) : new RadialGradientBrush
        {
            GradientStops = { new GradientStop(Color.Parse("#1A1C22"), 0), new GradientStop(Color.Parse("#0A0B0E"), 1) },
            RadiusX = new RelativeScalar(0.8, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.9, RelativeUnit.Relative),
        };
    }

    // ---- the words ------------------------------------------------------------------------------------------------------

    /// <summary>Shows a text; <paramref name="verses"/>: Bible verses (the place stands below them), else a piece with its title above. <paramref name="dir"/>: on (+1) or back (−1), for the way it moves in.</summary>
    public void Show(string title, string text, bool verses = false, int dir = 0)
    {
        var same = !_qr && title == ShownTitle && text == ShownText;
        ShownTitle = title; ShownText = text; _verses = verses; _qr = false;
        if (IsBlack) ToggleBlack();
        if (!same || _page is null) Put(MakePage(), dir);
    }

    /// <summary>
    /// The QR code that takes the phones into the Bible study, with the address below it for whoever types it in. The whole of it is
    /// scaled to the screen, so that no part of the code is ever cut off; <see cref="Show"/> goes back to the text.
    /// </summary>
    public void ShowQr(string url, string caption)
    {
        _qr = true; _qrShown = (url, caption);
        Put(MakeQr(), 0);
        if (IsBlack) ToggleBlack();
    }

    void Redraw() { if (_page is not null) Put(_qr ? MakeQr() : MakePage(), 0); }

    Control MakePage()
    {
        // laid out on a page as high as 1080 and as wide as the screen asks for; the whole page shrinks to the screen: short verses stay
        // large, long passages still fit
        var text = new TextBlock { Text = ShownText, FontFamily = _font, FontSize = 66 * _size, LineHeight = 98 * _size, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = TextInk };
        var title = new TextBlock { Text = ShownTitle, FontFamily = _font, FontSize = 38 * Math.Sqrt(_size), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = PlaceInk, IsVisible = ShownTitle.Length > 0, LetterSpacing = 0.6 };
        var line = new Border { Width = 84, Height = 3, CornerRadius = new(2), Background = PlaceInk, Opacity = 0.8, HorizontalAlignment = HorizontalAlignment.Center, IsVisible = title.IsVisible };
        var page = new StackPanel { Spacing = 34, Margin = new(60, 50), VerticalAlignment = VerticalAlignment.Center };
        page.Children.AddRange(_verses ? [text, line, title] : [title, line, text]);
        if (!Paper) text.Effect = title.Effect = new DropShadowEffect { BlurRadius = 18, OffsetX = 0, OffsetY = 2, Color = Colors.Black, Opacity = 0.55 };
        return new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = page, Margin = new(30) };
    }

    Control MakeQr()
    {
        var qr = new QrView { Size = 720, Width = 720, Height = 720, Text = _qrShown.Url };
        var page = new StackPanel
        {
            Spacing = 28, Margin = new(60), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = _qrShown.Caption, FontSize = 44, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Foreground = PlaceInk, FontFamily = _font, TextWrapping = TextWrapping.Wrap, MaxWidth = 1400 },
                new Border { Background = Brushes.White, CornerRadius = new(18), Padding = new(16), HorizontalAlignment = HorizontalAlignment.Center, Child = qr },
                new TextBlock { Text = _qrShown.Url, FontSize = 34, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Foreground = TextInk },
            },
        };
        return new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new(30), Child = page };
    }

    void Put(Control page, int dir)
    {
        var old = _page;
        _page = page;
        Fit();
        // (whatever still fades from an earlier change goes at once: quick steps must not pile up)
        foreach (var c in _stage.Children.Where(c => c != old).ToList()) _stage.Children.Remove(c);
        _stage.Children.Add(page);
        if (!Motion.Enabled() || old is null) { if (old is not null) _stage.Children.Remove(old); return; }
        var way = Motion.A(46) * dir;
        static Transitions Soft(double ms) =>
        [
            new DoubleTransition { Property = OpacityProperty, Duration = Motion.D(ms), Easing = new CubicEaseInOut() },
            new TransformOperationsTransition { Property = RenderTransformProperty, Duration = Motion.D(ms * 1.3), Easing = new CubicEaseOut() },
        ];
        static ITransform Shift(double x) => TransformOperations.Parse(FormattableString.Invariant($"translateX({x}px)"));
        page.Opacity = 0; page.RenderTransform = Shift(way);
        old.Transitions = Soft(260);
        old.Opacity = 0; old.RenderTransform = Shift(-way);
        // the new words come when the old ones are almost gone: two texts over each other cannot be read
        DispatcherTimer.RunOnce(() => { page.Transitions = Soft(420); page.Opacity = 1; page.RenderTransform = Shift(0); }, Motion.Ms(170));
        DispatcherTimer.RunOnce(() => _stage.Children.Remove(old), Motion.Ms(400));
    }

    /// <summary>The page of the words is as wide as the screen is for its height (a phone held upright gets a narrow one, so its letters stay large).</summary>
    void Fit()
    {
        if (_qr || _page is not Viewbox { Child: StackPanel page }) return;
        var w = Bounds.Width > 0 ? Bounds.Width : double.IsNaN(Width) ? 1100 : Width; var h = Bounds.Height > 0 ? Bounds.Height : double.IsNaN(Height) ? 680 : Height;
        page.Width = Math.Clamp(1080 * w / Math.Max(1, h), 720, 1800);
    }

    /// <summary>A black screen (to talk without the text), and back.</summary>
    public void ToggleBlack()
    {
        IsBlack = !IsBlack;
        _black.IsVisible = IsBlack;
        if (IsBlack && Motion.Enabled()) { _black.Transitions = null; _black.Opacity = 0; _black.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = Motion.D(350) }]; Dispatcher.UIThread.Post(() => _black.Opacity = 1, DispatcherPriority.Background); }
        else { _black.Transitions = null; _black.Opacity = 1; }
    }

    public void ToggleFullScreen() => WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;

    // ---- the bar --------------------------------------------------------------------------------------------------------

    bool OnBar(Visual v) => v == _bar || _bar.IsVisualAncestorOf(v);

    void BuildBar()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        void B(object content, string tip, Action act)
        {
            var b = new Button { Width = 42, Height = 40, Padding = new(0), CornerRadius = new(20), Background = Brushes.Transparent, BorderThickness = new(0), Foreground = Brushes.WhiteSmoke, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Focusable = false,
                Content = content is string path ? new Icon { Data = Geometry.Parse(path), IconSize = 18 } : content };
            b.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(Color.FromArgb(0x33, 255, 255, 255)); b.Resources["ButtonForegroundPointerOver"] = Brushes.White;
            b.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(Color.FromArgb(0x4C, 255, 255, 255)); b.Resources["ButtonForegroundPressed"] = Brushes.White;
            ToolTip.SetTip(b, tip); Avalonia.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => { act(); ShowBar(); };
            row.Children.Add(b);
        }
        B("M15 18l-6-6 6-6", L("Zurück"), () => Step?.Invoke(-1));
        B("M9 18l6-6-6-6", L("Weiter"), () => Step?.Invoke(1));
        B(new TextBlock { Text = "A−", FontSize = 14 }, L("Schrift kleiner"), () => Resize(-1));
        B(new TextBlock { Text = "A+", FontSize = 17 }, L("Schrift größer"), () => Resize(1));
        B("M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M3 17l5-6 4 4 3-3 6 6", L("Hintergrund wechseln: Landschaft, Nacht, Papier"), NextGround);
        B("M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9z", L("Schwarz an/aus"), ToggleBlack);
        if (!AppPlatform.IsMobile) B("M8 3H3v5 M16 3h5v5 M8 21H3v-5 M16 21h5v-5", L("Vollbild an/aus"), ToggleFullScreen);
        B("M6 6l12 12 M18 6L6 18", L("Beamer-Ansicht schließen"), Close);
        _bar.Child = row;
        _bar.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = Motion.D(180) }];
    }

    void ShowBar()
    {
        _bar.Opacity = 1; _bar.IsHitTestVisible = true;
        Cursor = Cursor.Default;
        _barTimer.Stop(); _barTimer.Start();
    }

    void HideBar()
    {
        _barTimer.Stop();
        _bar.Opacity = 0; _bar.IsHitTestVisible = false;
        if (WindowState == WindowState.FullScreen) Cursor = new Cursor(StandardCursorType.None);   // no arrow over the verse
    }

    /// <summary>Opens on the other screen in full screen when there is one; with only one screen as a window that can be dragged to the projector.</summary>
    public void OpenBeside(Window owner)
    {
#if MOBILE
        Show(owner);
        return;
#else
        var mine = owner.Screens.ScreenFromWindow(owner);
        var other = owner.Screens.All.FirstOrDefault(s => mine is null || !s.Bounds.Equals(mine.Bounds));
        if (other is not null)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = other.WorkingArea.Position + new PixelPoint(40, 40);
            Show();
            WindowState = WindowState.FullScreen;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Show();
        }
#endif
    }
}
