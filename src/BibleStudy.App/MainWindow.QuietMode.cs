using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// Quiet mode: after three minutes without a key, a movement of the mouse or a touch the landscape of the verse of the day fills the screen,
/// with the verse in it. Whatever is touched brings everything back as it was, and does nothing else. It never comes while something is
/// going on (reading aloud, a call, the projector, an open question) or while another program is in front.
/// </summary>
public partial class MainWindow
{
    /// <summary>How long nothing is touched before it comes.</summary>
    internal static TimeSpan QuietAfter { get; set; } = TimeSpan.FromMinutes(3);

    static long _lastInput = Environment.TickCount64;
    static MainWindow? _quietOwner;   // whose quiet mode is on
    static bool _inputWatched;

    DispatcherTimer? _quietWatch;
    Control? _quietView;
    Window? _quietWindow;
    (string Book, int Chapter)? _quietPlace;   // the background of the book sounds from here meanwhile
    Point? _quietPointer;

    void InitQuietMode()
    {
        QuietModeCheck.IsChecked = _settings.QuietMode;
        QuietModeCheck.IsCheckedChanged += (_, _) => { _settings.QuietMode = QuietModeCheck.IsChecked == true; SaveSettings(); WatchQuiet(); };
        QuietNowBtn.Click += (_, _) => ShowQuiet();
        WatchInput();
        Closed += (_, _) => { _quietWatch?.Stop(); EndQuiet(atOnce: true); };
        WatchQuiet();
    }

    void WatchQuiet()
    {
        if (_quietWatch is null)
        {
            _quietWatch = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) };
            _quietWatch.Tick += (_, _) => LookForQuiet();
        }
        _lastInput = Environment.TickCount64;
        if (_settings.QuietMode && !NoShell) _quietWatch.Start(); else _quietWatch.Stop();
    }

    void LookForQuiet()
    {
        if (_quietView is not null) return;
        if (!MayRest()) { _lastInput = Environment.TickCount64; return; }   // the three minutes begin when all is quiet
        if (Environment.TickCount64 - _lastInput >= QuietAfter.TotalMilliseconds) ShowQuiet();
    }

    bool MayRest() => !WonderPane.Touring && !(WonderPane.IsVisible && WonderPane.InDevotion) &&
        _books.Count > 0 && _settings.SetupDone && !_appAway && !OtherSound && !_updating && _updateBlocker is null && _bookDone is null && _introLayer is null && !_camOn && !_screenOn && _projector is null
        && (AppPlatform.IsMobile || IsVisible && IsActive && WindowState != WindowState.Minimized) && !OwnedWindows.Any(w => w.IsVisible);

    /// <summary>Every key, movement and touch in any window of the program counts; the one that ends the quiet mode does nothing else.</summary>
    static void WatchInput()
    {
        if (_inputWatched) return;
        _inputWatched = true;
        void On<T>(RoutedEvent<T> what, Action<TopLevel, T> seen) where T : RoutedEventArgs => what.AddClassHandler<TopLevel>((top, e) => seen(top, e), RoutingStrategies.Tunnel, handledEventsToo: true);
        void Touched(TopLevel top, RoutedEventArgs e)
        {
            _lastInput = Environment.TickCount64;
            if (_quietOwner is not { } owner) return;
            e.Handled = true; owner.EndQuiet();
        }
        On(KeyDownEvent, Touched); On(PointerPressedEvent, Touched); On(PointerWheelChangedEvent, Touched);
        On(PointerMovedEvent, (top, e) =>
        {
            // a window that comes up under a resting mouse reports a movement too: only a real way counts
            if (_quietOwner is not { } owner) { _lastInput = Environment.TickCount64; return; }
            var at = e.GetPosition(top);
            if (owner._quietPointer is not { } from) { owner._quietPointer = at; return; }
            if (Math.Abs(at.X - from.X) + Math.Abs(at.Y - from.Y) > 12) Touched(top, e);
        });
    }

    /// <summary>The verse of the day; when the Bible that is open does not have its book, the next one of the list it has, else the chapter that is open.</summary>
    VerseRef? QuietVerse()
    {
        for (var i = 0; i < DailyVerses.Length; i++)
            if (VerseOfTheDay(DateTime.Today.AddDays(i)) is var r && _books.Any(b => b.Id == r.Book)) return r;
        return _curBook == "" ? null : new VerseRef(_curBook, _curChapter, 1);
    }

    internal void ShowQuiet()
    {
        if (_quietView is not null || _quietOwner is not null) return;
        if (QuietVerse() is not { } r || _books.FirstOrDefault(b => b.Id == r.Book) is not { } book) return;
        var view = QuietView(r, book);
        _quietView = view; _quietPlace = (r.Book, r.Chapter); _quietPointer = null;
        // a page of its own over the whole screen; on a phone, and on a Mac (where full screen flies off to a space of its own), over the window
        if (!AppPlatform.IsMobile && !OperatingSystem.IsMacOS()) OpenQuietWindow(view);
        else
        {
            if (!EnsureNoticeHost()) { _quietView = null; _quietPlace = null; return; }
            view.ZIndex = 2500;
            _noticeHost!.Children.Add(view);
            FocusManager?.Focus(null);
        }
        _quietOwner = this;
        FadeTo(view, 1, 1400);
        UpdateAmbience();
    }

    void OpenQuietWindow(Control view)
    {
#if !MOBILE
        var w = new Window
        {
            Title = "BibleStudy", WindowDecorations = WindowDecorations.None, ShowInTaskbar = false, Topmost = true, Background = Brushes.Transparent, TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            RequestedThemeVariant = ActualThemeVariant, FontFamily = FontFamily, Cursor = new Cursor(StandardCursorType.None), Content = view, WindowStartupLocation = WindowStartupLocation.Manual,
        };
        if (Screens?.ScreenFromWindow(this) is { } screen)
        {
            w.Position = screen.Bounds.Position; w.Width = screen.Bounds.Width / screen.Scaling; w.Height = screen.Bounds.Height / screen.Scaling;
        }
        // another program came to the front, or the page was closed from outside: over
        w.Deactivated += (_, _) => { if (_quietWindow == w) EndQuiet(); };
        w.Closed += (_, _) => { if (_quietWindow == w) EndQuiet(atOnce: true); };
        _quietWindow = w;
        w.Show(this);
        w.WindowState = WindowState.FullScreen;
        w.Activate();
#endif
    }

    /// <summary>The landscape over everything, the verse in its sky.</summary>
    Control QuietView(VerseRef r, BookInfo book)
    {
        var scene = new BookScene();
        scene.Show(SceneOf(_books, book, r.Chapter, card: true) with { Low = true, Size = Bounds.Width < 620 ? 0.7 : 0.6 });
        var text = new TextBlock { FontFamily = ScriptureFont, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        text.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsText"));
        // (the words come a moment later when the chapter has to be loaded first)
        _ = FillAsync();
        async Task FillAsync()
        {
            if (TranslationBox.SelectedItem is not TranslationInfo t) return;
            var key = $"{t.Id}|{r}";
            if (_dailyText.Key != key) await LoadDailyTextAsync(t, r, key);
            if (_dailyText.Key == key && _dailyText.Text.Length > 0) text.Text = Loc.Quote(_dailyText.Text);
        }
        var where = new TextBlock { Text = Label(r), FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.78 };
        where.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsText"));
        var words = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { text, where } };
        var page = new Grid { RowDefinitions = new RowDefinitions("66*,34*"), Children = { words } };
        var view = new Panel { Opacity = 0, ClipToBounds = true, Children = { scene, page } };
        // the letters grow with the screen: it is read from the armchair, not from the desk
        view.SizeChanged += (_, e) =>
        {
            var size = Math.Clamp(e.NewSize.Width / 42, 24, 72);
            text.FontSize = size; text.LineHeight = size * 1.46; where.FontSize = Math.Max(15, size * 0.46);
            words.Spacing = size * 0.6; words.MaxWidth = size * 27; words.Margin = new(Math.Min(60, e.NewSize.Width * 0.07), 40, Math.Min(60, e.NewSize.Width * 0.07), 0);
        };
        view.Bind(Panel.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        return view;
    }

    static void FadeTo(Control c, double to, double ms)
    {
        if (!Motion.Enabled()) { c.Transitions = null; c.Opacity = to; return; }
        c.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = Motion.D(ms), Easing = new Avalonia.Animation.Easings.CubicEaseInOut() }];
        Dispatcher.UIThread.Post(() => c.Opacity = to, DispatcherPriority.Background);
    }

    void EndQuiet(bool atOnce = false)
    {
        if (_quietView is not { } view) return;
        var window = _quietWindow;
        _quietView = null; _quietWindow = null; _quietPlace = null; _quietPointer = null;
        if (_quietOwner == this) _quietOwner = null;
        _lastInput = Environment.TickCount64;
        void Gone()
        {
            _noticeHost?.Children.Remove(view);
            window?.Close();
        }
        if (atOnce || !Motion.Enabled()) Gone();
        else { FadeTo(view, 0, 350); DispatcherTimer.RunOnce(Gone, Motion.Ms(400)); }
        if (!atOnce) UpdateAmbience();
    }
}
