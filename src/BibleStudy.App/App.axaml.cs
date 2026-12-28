using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using BibleStudy.Core;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        // a tooltip never stands in the way of a click (Elias: the tip of the version number covered the number itself, which could
        // no longer be clicked): every tip is shown inside the window, where it can let the pointer through (a tip in a window of its
        // own would catch the click), and the tip lets it through (style in Design/Polish.axaml)
        ToolTip.TipProperty.Changed.AddClassHandler<Control>((c, e) => { if (e.NewValue is not null) ToolTip.SetShouldUseOverlayLayer(c, true); });
        ListenForLinks();
    }

    bool _listening;

    /// <summary>
    /// iPhone: a pairing QR code opened from the camera app, or a link biblestudy://Joh3,16, reaches the app as an activation of its scene, not through
    /// the app delegate (Avalonia 12 runs the app in a scene): the link is taken from there. A Mac hands over links the same way.
    /// As early as possible, so the link that started the app is not missed.
    /// </summary>
    void ListenForLinks()
    {
#if IOS || !MOBILE
        if (!OperatingSystem.IsIOS() && !OperatingSystem.IsMacOS()) return;
        if (_listening || this.TryGetFeature<Avalonia.Controls.ApplicationLifetimes.IActivatableLifetime>() is not { } life) return;
        _listening = true;
        life.Activated += (_, e) =>
        {
            if (e is Avalonia.Controls.ApplicationLifetimes.ProtocolActivatedEventArgs { Uri: { } uri }) OfferLink(uri.OriginalString);
        };
#endif
    }

    /// <summary>An address that opened the app: a pairing link (biblestudy-sync://…), a tap on a widget (biblestudy-widget://…) or a Bible passage (biblestudy://Joh3,16).</summary>
    public static void OfferLink(string url)
    {
#if MOBILE
        if (url.StartsWith("biblestudy-sync:", StringComparison.OrdinalIgnoreCase)) { OfferPairLink(url); return; }
        // a tap on a widget of the home or lock screen: biblestudy-widget://verse, …://plan or …://open
        if (url.StartsWith("biblestudy-widget:", StringComparison.OrdinalIgnoreCase)) { if (Uri.TryCreate(url, UriKind.Absolute, out var w)) OfferWidgetTap(w.Host); return; }
#endif
        if (BibleStudy.Core.Search.VerseLink.IsVerseLink(url)) OfferPassage(url);
    }

    static string? _pendingPassage;

    /// <summary>A Bible passage that a link (biblestudy://Joh3,16) or a shared text named: opened at once, or as soon as the program is ready.</summary>
    public static void OfferPassage(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        _pendingPassage = text;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => OpenMain()?.OpenPendingPassage());
    }

    public static string? TakePendingPassage() { var t = _pendingPassage; _pendingPassage = null; return t; }

    /// <summary>The program's main view, once it is there (not while the terms are still asked).</summary>
    static MainWindow? OpenMain()
    {
#if MOBILE
        return _main;
#else
        return (Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow as MainWindow;
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
#if !MOBILE
        // (the small window of an update is no run of the program: in the log it would look like one that never ended)
        if (!Environment.GetCommandLineArgs().Contains(UpdateWindow.Argument))
#endif
        ErrorLog.Install();
        DispatcherClock.Align();
        PerfProbe.Start();
        ListenForLinks();
        FallbackFonts.Prepare();   // Android: before the first text is drawn
        MenuSymbols.Install();   // the same symbols in every menu (before the first menu is made)
#if !MOBILE
        Window.WindowOpenedEvent.AddClassHandler<Window>((w, _) => KeepOnScreen(w));
        // every submenu shows the same "›" (the theme's own arrow is hidden in App.axaml, it was cut off at the edge)
        Control.LoadedEvent.AddClassHandler<MenuItem>((m, _) => { if (m.ItemCount > 0 && m.Header is string s) m.Header = MainWindow.SubHeader(s); });
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = Environment.GetCommandLineArgs();
            if (LinkInbox.FromArgs(args) is { } link) OfferPassage(link);   // started by a click on biblestudy://Joh3,16
            var path = Path.Combine(AppPaths.Root, "settings.json");
            try { Loc.Use(File.Exists(path) ? AppSettings.Load(path).Language : Loc.FromSystem()); } catch { Loc.Use(null); }
            if (args.Contains(UpdateWindow.Argument)) desktop.MainWindow = UpdateWindow.Create(args);
            else if (args.Contains("--uninstall")) desktop.MainWindow = new UninstallWindow(args);
            else
            {
                AppSettings st;
                try { st = AppSettings.Load(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // held by another program (sync, virus scanner) for longer: starting with empty settings would save them over the real ones
                    desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    var close = new Button { Content = L("Beenden"), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right };
                    var w = new Window
                    {
                        Title = "BibleStudy", Width = 440, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen, CanResize = false,
                        Content = new StackPanel
                        {
                            Margin = new Thickness(20), Spacing = 14,
                            Children = { new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, Text = L("Die Einstellungen sind gerade von einem anderen Programm gesperrt (etwa Sync oder Virenscanner). Bitte gleich neu starten; deine Einstellungen bleiben erhalten.") }, close },
                        },
                    };
                    close.Click += (_, _) => w.Close();
                    w.Closed += (_, _) => desktop.Shutdown();
                    desktop.MainWindow = w;
                    w.Show();
                    base.OnFrameworkInitializationCompleted();
                    return;
                }
                catch { st = new(); }
                if (st.Language is null && !File.Exists(path)) st.Language = Loc.FromSystem();   // first start: the system's language, else English
                UseTheme(st);

                if (st.TermsAccepted.StartsWith(TermsWindow.Version + "|", StringComparison.Ordinal)) StartMain(desktop, st);
                else
                {
                    // The terms come first and alone: the program itself is not loaded (not even its start window) until they are accepted;
                    // declining or closing the window ends the program.
                    desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    var terms = new TermsWindow();
                    terms.Closed += (_, _) =>
                    {
                        if (!terms.Accepted) { desktop.Shutdown(); return; }
                        st.TermsAccepted = $"{TermsWindow.Version}|{DateTime.Now:yyyy-MM-dd}";
                        try { st.Save(path); } catch { /* asked again next time */ }
                        desktop.ShutdownMode = ShutdownMode.OnLastWindowClose;
                        StartMain(desktop, st);
                    };
                    desktop.MainWindow = terms;
                    terms.Show();
                    DeltaFinish.Confirm();   // a new version asks about its terms first: it did start
                }
            }
        }
#endif

#if MOBILE
        if (ApplicationLifetime is ISingleViewApplicationLifetime single) StartMobile(single);
#endif
        base.OnFrameworkInitializationCompleted();
    }

#if MOBILE
    static MainWindow? _main;

    /// <summary>
    /// Phone (Android, iPhone): one view, no windows. The terms come first and alone, as on a desktop; then the program. The view of the activity is
    /// set once (Android does not take a second one well); what it shows is changed inside it.
    /// </summary>
    static void StartMobile(ISingleViewApplicationLifetime single)
    {
        var host = new ContentControl();
        host.Bind(Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty, host.GetResourceObservable("BsBackground"));
        host.AttachedToVisualTree += (_, _) => KeepInsideSafeArea(host);
        single.MainView = host;
        var path = Path.Combine(AppPaths.Root, "settings.json");
        AppSettings st;
        try { st = AppSettings.Load(path); } catch { st = new(); }
        if (st.Language is null && !File.Exists(path)) st.Language = Loc.FromSystem();   // first start: the system's language, else English
        try { Loc.Use(st.Language); } catch { Loc.Use(null); }
        UseTheme(st);
        if (st.TermsAccepted.StartsWith(TermsWindow.Version + "|", StringComparison.Ordinal)) { StartMobileMain(host, st); return; }
        var terms = new TermsWindow { IsRootView = true };
        terms.Closed += (_, _) =>
        {
            if (!terms.Accepted)
            {
#if ANDROID
                Android.OS.Process.KillProcess(Android.OS.Process.MyPid());
#elif BROWSER
                BrowserHost.Leave();
#else
                Environment.Exit(0);   // (an iPhone app that does not agree has to be left by the person)
#endif
                return;
            }
            st.TermsAccepted = $"{TermsWindow.Version}|{DateTime.Now:yyyy-MM-dd}";
            try { st.Save(path); } catch { /* asked again next time */ }
            StartMobileMain(host, st);
        };
        host.Content = terms;
    }

    /// <summary>
    /// Newer Android versions draw an app under the status bar, the camera cut-out and the navigation bar. Everything is kept inside the free area:
    /// otherwise the top bar hides below the status bar and the lowest buttons (the terms!) cannot be reached. The strip left over takes the color of the app.
    /// </summary>
    static void KeepInsideSafeArea(ContentControl host)
    {
        if (TopLevel.GetTopLevel(host)?.InsetsManager is not { } insets) return;
        try { insets.DisplayEdgeToEdgePreference = true; } catch { /* the system decides */ }
        void Apply()
        {
            // (the first report comes before the view has a size and is in screen pixels: wait for the real size, the value is then in device-independent pixels)
            if (host.Bounds.Width < 10) return;
            var pad = insets.SafeAreaPadding;
            // the keyboard: drawn edge to edge, the app is not made smaller by Android when it comes up, and it covered the field one types in
            // (and the lower half of every list). The part it covers is kept free; if the system already made the app smaller, nothing is.
            if (TopLevel.GetTopLevel(host)?.InputPane is { State: Avalonia.Controls.Platform.InputPaneState.Open } pane && pane.OccludedRect.Height > 0)
            {
                var covered = host.Bounds.Height - pane.OccludedRect.Top;
                if (covered > pad.Bottom) pad = new Thickness(pad.Left, pad.Top, pad.Right, covered);
            }
            host.Padding = pad;
            try { if (host.Background is Avalonia.Media.ISolidColorBrush b) insets.SystemBarColor = b.Color; } catch { /* old versions keep their bar */ }
        }
        insets.SafeAreaChanged += (_, _) => Apply();
        if (TopLevel.GetTopLevel(host)?.InputPane is { } keyboard) keyboard.StateChanged += (_, _) => Apply();
        host.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty) Apply(); };
        host.SizeChanged += (_, _) => Apply();   // after a turn too: the free area is another one
        Apply();
    }

    /// <summary>The start picture at once, the program right after: built inside a tap or before the first picture, Android would call the app frozen.</summary>
    static void StartMobileMain(ContentControl host, AppSettings st)
    {
        var status = new TextBlock { Text = L("Starte …"), FontSize = 12.5, Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#d5dbea")) };
        host.Content = new Panel
        {
            Margin = new Thickness(-host.Padding.Left, -host.Padding.Top, -host.Padding.Right, -host.Padding.Bottom),   // up to the edges of the screen
            Children = { new StartScene(st.SceneDaylight ? DayLight.Now : 7.25, StartMotion(st)), new Border { Padding = host.Padding, Child = SplashWindow.Words(st.Logo, status) } },
        };
        void Open() => Avalonia.Threading.DispatcherTimer.RunOnce(() => host.Content = _main = new MainWindow(), TimeSpan.FromMilliseconds(50));
#if ANDROID
        // Android also starts the process for a widget or the reminder alone, with nothing on the screen: the program itself waits until somebody looks
        if (TopLevel.GetTopLevel(host) is null)
        {
            void Seen(object? sender, VisualTreeAttachmentEventArgs e) { host.AttachedToVisualTree -= Seen; Open(); }
            host.AttachedToVisualTree += Seen;
            return;
        }
#endif
        Open();
    }

    static string? _pendingPair;

    /// <summary>A pairing address (biblestudy-sync://pair?k=…) that the camera app or another app opened: taken over at once, or when the program is ready.</summary>
    public static void OfferPairLink(string url)
    {
        _pendingPair = url;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (_main is not null && TakePendingPair() is { } u) _main.JoinWithCode(u); });
    }

    public static string? TakePendingPair() { var u = _pendingPair; _pendingPair = null; return u; }

    static string? _pendingWidget;

    /// <summary>A tap on a widget of the home or lock screen ("verse", "plan" or "open"): carried out at once, or when the program is ready.</summary>
    public static void OfferWidgetTap(string target)
    {
        _pendingWidget = target;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (_main is not null && TakePendingWidget() is { } t) _main.OpenFromWidget(t); });
    }

    public static string? TakePendingWidget() { var t = _pendingWidget; _pendingWidget = null; return t; }

    /// <summary>Since when the app is in front; null while it is not (also when only a widget or the reminder started its process).</summary>
    public static DateTime? FrontSince { get; private set; }
    public static bool InFront => FrontSince is not null;

    /// <summary>The activity stops (the app goes to the background): save what would be saved when the window closes.</summary>
    public static Task SaveForBackground()
    {
        FrontSince = null;
        Wake(false);
#if IOS
        _main?.LiveReadingAway(true);
#endif
        return _main?.SaveForBackground() ?? Task.CompletedTask;
    }

#if IOS
    /// <summary>The app is closed for good. iOS tells this only to an app that is awake (it reads aloud), not to a sleeping one.</summary>
    public static void Quitting() => _main?.LiveReadingQuit();
#endif

    /// <summary>The app is in front again (after the home screen or another app).</summary>
    public static void CameToFront()
    {
        FrontSince ??= DateTime.Now;
#if ANDROID || IOS
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _main?.ReminderToFront());
#endif
        Wake(true);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { _main?.SyncSoon(); _ = _main?.CheckDeviceAiAsync(); });
#if IOS
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _main?.LiveReadingAway(false));
#endif
    }

    static System.Threading.Timer? _wake;

    /// <summary>
    /// On Android a DispatcherTimer of the UI thread did not always tick while nothing else happened there: it waited for the next touch.
    /// So the verse menu of a long press, a toast going away, the status line fading, the restart after a change of language and the sync
    /// after a change hung until the finger moved. While the app is in front, the UI thread is woken a few times a second (an empty job at
    /// the lowest priority), and the timers that are due run.
    /// </summary>
    static void Wake(bool on)
    {
#if ANDROID
        // twice a second is enough for a toast or a fading line; the job is a normal one (a background one kept the dispatcher asking
        // for idle time again and again)
        if (on) _wake ??= new System.Threading.Timer(_ => Avalonia.Threading.Dispatcher.UIThread.Post(static () => { }), null, 500, 500);
        else { _wake?.Dispose(); _wake = null; }
        Console.WriteLine(on ? "[wake] on" : "[wake] off");
#endif
    }
#endif

    /// <summary>How far the start picture moves, as the settings want it (the main window, which knows that later, is not there yet).</summary>
    static double StartMotion(AppSettings st) => !st.Animations ? 0 : st.ReducedMotion ? Motion.Reduced : 1;

    /// <summary>The saved light/dark choice already for the terms and start windows, before the main window applies it.</summary>
    static void UseTheme(AppSettings st) =>
        Current!.RequestedThemeVariant = st.Theme switch { "Light" => Avalonia.Styling.ThemeVariant.Light, "Dark" => Avalonia.Styling.ThemeVariant.Dark, _ => Avalonia.Styling.ThemeVariant.Default };

#if !MOBILE
    /// <summary>A window made for a big screen must not reach beyond a small one: the other windows (not the main window, which has its own rules) never grow past the usable area and are moved back inside it.</summary>
    static void KeepOnScreen(Window w)
    {
        if (w is MainWindow || w is SplashWindow || w is UpdateWindow.NoticeWindow || w.WindowState != WindowState.Normal || w.Screens.ScreenFromWindow(w) is not { } screen) return;
        var k = Math.Max(0.5, w.RenderScaling); var area = screen.WorkingArea;
        w.MaxWidth = Math.Min(w.MaxWidth, area.Width / k); w.MaxHeight = Math.Min(w.MaxHeight, area.Height / k);
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var size = new PixelSize((int)(w.Bounds.Width * k), (int)(w.Bounds.Height * k));
            var x = Math.Clamp(w.Position.X, area.X, Math.Max(area.X, area.Right - size.Width));
            var y = Math.Clamp(w.Position.Y, area.Y, Math.Max(area.Y, area.Bottom - size.Height));
            if (x != w.Position.X || y != w.Position.Y) w.Position = new PixelPoint(x, y);
            // a form taller than the space it got (a small screen) scrolls instead of cutting off its buttons; one whose middle scrolls by itself (its buttons stay at the bottom) is left as it is
            if (w.Content is Control body and not ScrollViewer and not DockPanel { Children: [.., ScrollViewer] } && w.Bounds.Width > 0)
            {
                body.Measure(new Size(w.Bounds.Width, double.PositiveInfinity));
                if (body.DesiredSize.Height > w.Bounds.Height + 1)
                {
                    w.Content = null;
                    w.Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
                }
            }
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    static void StartMain(IClassicDesktopStyleApplicationLifetime desktop, AppSettings st)
    {
        // A start window shows the loading progress (not when the program starts minimized into the tray).
        if (st.StartMode != "Minimized" && st.Resume is null)   // right after an update the window just comes back
        {
            try { new SplashWindow(st.Logo, st.SceneDaylight ? DayLight.Now : 7.25, StartMotion(st)).Show(); SplashWindow.Report(0.1, L("Starte …")); } catch { /* the splash is optional */ }
        }
        // build the main window after the splash had a chance to paint
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var main = new MainWindow();
            desktop.MainWindow = main;
            main.Show();
            DeltaFinish.Confirm();
        }, Avalonia.Threading.DispatcherPriority.Background);
    }
#endif
}
