using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>How the program starts and ends: icon, system tray, autostart, window position, focus mode.</summary>
public partial class MainWindow
{
    TrayIcon? _tray;
    (WindowState State, bool SideOpen)? _preFocus;

    /// <summary>The book logo as a bitmap, used for the window, the taskbar and the tray.</summary>
    static string LogoAsset(string logo) => logo == "Circle" ? "app-circle.png" : "app.png";

    // the logo files are large; the icon needs 256 pixels at most, and decoding the big picture several times made the start slow
    static readonly Dictionary<string, WindowIcon> IconCache = [];

    static WindowIcon MakeIcon(string logo)
    {
        if (IconCache.TryGetValue(logo, out var cached)) return cached;
        try
        {
            using var s = AssetLoader.Open(new Uri("avares://BibleStudy.App/Assets/" + LogoAsset(logo)));
            return IconCache[logo] = new WindowIcon(Bitmap.DecodeToWidth(s, 256));
        }
        catch { /* fall back to the drawn icon below */ }
        var rtb = new RenderTargetBitmap(new PixelSize(64, 64), new Vector(96, 96));
        using (var ctx = rtb.CreateDrawingContext())
        {
            ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#E3B65F")), null, new RoundedRect(new Rect(0, 0, 64, 64), 16));
            var pen = new Pen(new SolidColorBrush(Color.Parse("#161A20")), 4.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            var scale = Matrix.CreateScale(1.6, 1.6) * Matrix.CreateTranslation(13, 13);
            using var _ = ctx.PushTransform(scale);
            ctx.DrawGeometry(null, pen, Geometry.Parse("M2 3h6a4 4 0 0 1 4 4v14a3 3 0 0 0-3-3H2z M22 3h-6a4 4 0 0 0-4 4v14a3 3 0 0 1 3-3h7z"));
        }
        return new WindowIcon(rtb);
    }

    void InitShell()
    {
        Icon = MakeIcon(_settings.Logo);
        // settings controls
        StartWithWindowsCheck.IsChecked = AutostartEnabled();
        if (!OperatingSystem.IsWindows()) StartWithWindowsCheck.Content = L("Beim Anmelden starten");
        TrayCheck.IsChecked = _settings.Tray; CloseToTrayCheck.IsChecked = _settings.CloseToTray;
        RememberWindowCheck.IsChecked = _settings.RememberWindow; RestoreWindowsCheck.IsChecked = _settings.RestoreWindows;
        StartModeBox.SelectedIndex = _settings.StartMode switch { "Maximized" => 1, "Minimized" => 2, _ => 0 };
        StartWithWindowsCheck.IsCheckedChanged += (_, _) => SetAutostart(StartWithWindowsCheck.IsChecked == true);
        TrayCheck.IsCheckedChanged += (_, _) => { _settings.Tray = TrayCheck.IsChecked == true; SaveSettings(); UpdateTray(); };
        CloseToTrayCheck.IsCheckedChanged += (_, _) => { _settings.CloseToTray = CloseToTrayCheck.IsChecked == true; SaveSettings(); if (_settings.CloseToTray && !_settings.Tray) TrayCheck.IsChecked = true; };
        RememberWindowCheck.IsCheckedChanged += (_, _) => { _settings.RememberWindow = RememberWindowCheck.IsChecked == true; SaveSettings(); };
        RestoreWindowsCheck.IsCheckedChanged += (_, _) => { _settings.RestoreWindows = RestoreWindowsCheck.IsChecked == true; SaveSettings(); };
        StartModeBox.SelectionChanged += (_, _) => { _settings.StartMode = StartModeBox.SelectedIndex switch { 1 => "Maximized", 2 => "Minimized", _ => "Normal" }; SaveSettings(); };
        UpdateTray();
        InitReminder();

        // custom title bar: drag, double click = maximize, own caption buttons
        TopBar.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(TopBar).Properties.IsLeftButtonPressed || e.Source is not (Border or StackPanel or DockPanel or TextBlock or Avalonia.Controls.Shapes.Path)) return;
            if (e.ClickCount == 2) ToggleMaximize(); else BeginMoveDrag(e);
        };
        InitMinimize();
        if (OperatingSystem.IsBrowser()) MinBtn.IsVisible = MaxBtn.IsVisible = CloseBtn.IsVisible = false;   // the window belongs to the browser
        MaxBtn.Click += (_, _) => ToggleMaximize();
        CloseBtn.Click += (_, _) => Close();

#if !MOBILE
        // window position and start mode
        if ((_settings.RememberWindow || _resuming) && _settings.WindowBounds is { } b && Screens.All.Any(s => s.WorkingArea.Contains(new PixelPoint(b.X + 40, b.Y + 20))))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(b.X, b.Y); Width = Math.Max(MinWidth, b.W); Height = Math.Max(MinHeight, b.H);
            if (b.Maximized) WindowState = WindowState.Maximized;
        }
        // a small screen: the window never starts bigger than the usable part of it (sizes are device-independent units, the work area is in pixels)
        if (((WindowStartupLocation == WindowStartupLocation.Manual ? Screens.ScreenFromPoint(Position) : null) ?? Screens.Primary) is { } screen)
        {
            var scale = Math.Max(0.5, screen.Scaling);
            var room = new Size(screen.WorkingArea.Width / scale, screen.WorkingArea.Height / scale);
            MinWidth = Math.Min(MinWidth, room.Width); MinHeight = Math.Min(MinHeight, room.Height);
            Width = Math.Min(Width, room.Width); Height = Math.Min(Height, room.Height);
        }
        if (_settings.StartMode == "Maximized" && !_resuming) WindowState = WindowState.Maximized;
#endif
        var startupDone = false;
        Opened += (_, _) =>
        {
            if (startupDone) return;   // Opened fires on every Show(), e.g. when coming back from the tray
            startupDone = true;
            if (_settings.StartMode == "Minimized" && !_resuming)
            {
                // hiding inside Opened leaves the window unable to show again; wait until it is fully up
                if (_settings.Tray && _tray is not null) DispatcherTimer.RunOnce(Hide, TimeSpan.FromMilliseconds(400));
                else WindowState = WindowState.Minimized;
            }
            if ((_settings.RestoreWindows || _resuming) && _settings.LastLayout is { Windows.Count: > 0 } last)
                Dispatcher.UIThread.Post(() => OpenLayoutWindows(last), DispatcherPriority.Background);
        };
        Closing += OnWindowClosing;
        Closed += (_, _) => _lan?.Stop();   // a comparison still running would ask the window for its data after it is gone (an error in the log at every quick close)
    }

    void ToggleMaximize() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    Window? _modal;

    /// <summary>A question window that blocks the main window; remembered so that the close button of the main window can end it first.</summary>
    async Task ShowModalAsync(Window win)
    {
        _modal = win;
        try { await win.ShowDialog(this); }
        finally { if (_modal == win) _modal = null; }
    }

    void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        // a question window that is still open (update offer ...) would keep the main window from closing: the first click only ended the
        // animation without effect and the second one was needed. So the question is closed first (as "later"/"no") and then the program closes.
        if (_modal is { } open && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true; _modal = null;
            open.Close();
            Dispatcher.UIThread.Post(Close, DispatcherPriority.Background);
            return;
        }
        var toTray = !_exiting && _settings.CloseToTray && _tray is not null && _settings.Tray;
        if (_closeAnimating) { e.Cancel = true; return; }
        if (!toTray && e.CloseReason == WindowCloseReason.WindowClosing && GuestWorkNeedsQuestion())
        {
            e.Cancel = true;
            Dispatcher.UIThread.Post(() => _ = AskGuestWorkThenCloseAsync());
            return;
        }
        if (!toTray && HoldCloseForPhone(e)) return;   // before the animation: the window stays while it waits for the phone
        if (!_closeAnimated && CloseStyle != "none" && IsVisible && WindowState != WindowState.Minimized && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true; _closeAnimating = true;
            Dispatcher.UIThread.Post(async () =>
            {
                try { await PlayCloseAnimationAsync(); }
                catch (Exception ex) { ErrorLog.Write(ex); }   // otherwise the window could not be closed any more
                _closeAnimating = false;
                if (toTray) { Hide(); ResetAfterCloseAnimation(); }
                else { _closeAnimated = true; Close(); }
            });
            return;
        }
        if (!_exiting && _settings.CloseToTray && _tray is not null && _settings.Tray)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        if (SyncBeforeClose()) { e.Cancel = true; Hide(); return; }
        // remember where and how the program was left (not the focus-mode state)
        var maximized = _preFocus is { } p ? p.State == WindowState.Maximized : WindowState == WindowState.Maximized;
        if (WindowState != WindowState.Minimized && !_settings.FocusMode && WindowState == WindowState.Normal)
            _settings.WindowBounds = new WindowBounds(Position.X, Position.Y, (int)Width, (int)Height, false);
        else if (_settings.WindowBounds is { } old) _settings.WindowBounds = old with { Maximized = maximized };
        if (maximized && _settings.WindowBounds is { } wb) _settings.WindowBounds = wb with { Maximized = true };
        SaveOpenEdits();   // what was typed in the last seconds (the autosave runs every few seconds) is kept
        _settings.LastLayout = CaptureLayout();
        if (_settings.FocusMode && _preFocus is { } pre) _settings.LastLayout.SideOpen = pre.SideOpen;
        CloseAllDetached();
        SaveSettings();
        _hotkey?.Dispose();
        _tray?.Dispose();
    }

    /// <summary>
    /// On Android the app is not closed but sent to the background, and Android may end it there without asking: what is typed and
    /// where the reader stands is saved every time, as when the window closes on a desktop.
    /// </summary>
    /// <summary>Saves everything; the task ends when what was just written has gone to the devices in reach (the system lets the app run a little longer for it).</summary>
    public Task SaveForBackground()
    {
        SaveOpenEdits();
        try { _settings.LastLayout = CaptureLayout(); SaveSettings(); } catch (Exception ex) { ErrorLog.Write(ex); }
        _ = RefreshWidgetsAsync();   // a plan chosen or a chapter read meanwhile: the widget shows it when the person is back on the home screen
        _ = PlanReminderAsync();
        if (_lan is not { } lan || _syncCfg.Key is null) return Task.CompletedTask;
        return Task.WhenAny(Task.Run(lan.SyncKnownAsync), Task.Delay(TimeSpan.FromSeconds(25)));
    }

    // ---- tray ---------------------------------------------------------------------------------------------------------

    void RestoreFromTray()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    string? _trayUpdateText;
    NativeMenuItem? _trayUpdateItem;

    /// <summary>With the program in the tray it is not "closed" by the window: the menu says that a downloaded update is installed when the program is really quit.</summary>
    void UpdateTrayUpdateItem()
    {
        if (_trayUpdateItem is null) return;
        _trayUpdateItem.Header = _trayUpdateText ?? "";
        _trayUpdateItem.IsVisible = !string.IsNullOrEmpty(_trayUpdateText);
    }

    void UpdateTray()
    {
        if (!_settings.Tray)
        {
            if (_tray is not null) { _tray.IsVisible = false; _tray.Dispose(); _tray = null; TrayIcon.SetIcons(Application.Current!, []); }
            return;
        }
        if (_tray is not null) return;

        var menu = new NativeMenu();
        var open = new NativeMenuItem(L("BibleStudy öffnen")); open.Click += (_, _) => RestoreFromTray();
        var quit = new NativeMenuItem(L("Beenden")); quit.Click += (_, _) => { _exiting = true; Close(); };
        _trayUpdateItem = new NativeMenuItem { IsEnabled = false, IsVisible = false };
        menu.Items.Add(open); menu.Items.Add(_trayUpdateItem); menu.Items.Add(new NativeMenuItemSeparator()); menu.Items.Add(quit);
        UpdateTrayUpdateItem();
        _tray = new TrayIcon { Icon = Icon, ToolTipText = "BibleStudy", Menu = menu, IsVisible = true };
        _tray.Clicked += (_, _) => RestoreFromTray();
        TrayIcon.SetIcons(Application.Current!, [_tray]);
    }

    // ---- autostart: the registry on Windows, a file of this user on a Mac and under Linux ---------------------------------------

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    static bool AutostartEnabled()
    {
#if !MOBILE
        if (!OperatingSystem.IsWindows()) return File.Exists(DesktopFiles.Autostart);
#endif
        if (!OperatingSystem.IsWindows()) return false;
        try { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("BibleStudy") is string; } catch { return false; }
    }

    void SetAutostart(bool on)
    {
#if !MOBILE
        if (on == AutostartEnabled()) return;   // the switch was only put back
        var exe = DesktopFiles.Program;
        if (on && exe is null) { StatusText.Text = L("Autostart geht nur mit der fertig gebauten Programmdatei (BibleStudy.exe), nicht beim Start über „dotnet run“."); StartWithWindowsCheck.IsChecked = false; return; }
        if (on && BibleStudy.Core.DesktopEntry.IsTranslocated(exe!)) { StatusText.Text = L("Verschiebe BibleStudy zuerst in den Ordner „Programme“ und öffne es von dort. Danach geht der Autostart."); StartWithWindowsCheck.IsChecked = false; return; }
        try
        {
            if (!OperatingSystem.IsWindows()) { DesktopFiles.SetAutostart(on); return; }
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (on) k?.SetValue("BibleStudy", $"\"{exe}\"");
            else k?.DeleteValue("BibleStudy", throwOnMissingValue: false);
        }
        catch (Exception ex) { StatusText.Text = L("Autostart nicht änderbar: ") + NetError.Describe(ex); StartWithWindowsCheck.IsChecked = AutostartEnabled(); }
#endif
    }
}
