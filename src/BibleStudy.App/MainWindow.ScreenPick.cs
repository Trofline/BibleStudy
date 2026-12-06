using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using BibleStudy.Core.Collab.Media;

namespace BibleStudy.App;

/// <summary>
/// Which screen is shared: before sharing, a small window shows every screen of the computer with a live still picture, and only the chosen
/// one goes out (before, a computer with several screens sent all of them as one wide picture). While it is shared, three things say so:
/// a red capsule in the status bar (click: stop or choose another screen), and on Windows a thin red frame around the shared screen with a
/// capsule at its top edge ("You are sharing this screen · Stop"). Frame and capsule are hidden from the capture, so the others do not see them.
/// </summary>
public partial class MainWindow
{
    ScreenSource? _sharedScreen;
    string _sharedName = "";
    Button? _screenChip;
    Ellipse? _screenDot;
    TextBlock? _screenChipText;
    readonly List<Window> _shareMarks = [];

    /// <summary>The screens of this computer, numbered from left to right (as they stand on the desk), the main screen marked.</summary>
    async Task<List<(ScreenSource Source, string Name)>> ShareableScreensAsync()
    {
        var all = Screens.All.ToList();
        // the Mac reads screens by AVFoundation's numbers: the main screen first, then the others in the system's order
        var mac = OperatingSystem.IsMacOS() && !Ffmpeg.Fake ? await Ffmpeg.MacScreensAsync() : [];
        var macOrder = all.OrderByDescending(s => s.IsPrimary).ToList();
        var list = new List<(ScreenSource, string)>();
        var n = 0;
        foreach (var s in all.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y))
        {
            n++;
            var b = s.Bounds;
            var i = macOrder.IndexOf(s);
            var src = new ScreenSource(n, b.X, b.Y, b.Width, b.Height, s.IsPrimary, OperatingSystem.IsMacOS() && i >= 0 && i < mac.Count ? mac[i] : null);
            var name = L("Bildschirm {0}", n);
            list.Add((src, name));
        }
        return list;
    }

    /// <summary>The choice before sharing. Returns the chosen screen, or null when it was cancelled.</summary>
    async Task<(ScreenSource Source, string Name)?> PickScreenAsync() => await PickScreenAsync(await ShareableScreensAsync());

    async Task<(ScreenSource Source, string Name)?> PickScreenAsync(List<(ScreenSource Source, string Name)> screens)
    {
        if (screens.Count == 0) return null;
#if MOBILE
        PixelRect? here = null;   // a phone shares no screen
#else
        var here = Screens.ScreenFromWindow(this)?.Bounds;
#endif
        int chosen = Math.Max(0, screens.FindIndex(s => _sharedScreen is { } now ? s.Source.Number == now.Number : s.Source.Primary));
        var cards = new List<Border>();
        var share = new Button { Content = L("Teilen"), Classes = { "primary" }, Margin = new(6, 0, 0, 0), MinWidth = 96 };
        var cancel = new Button { Content = L("Abbrechen"), Margin = new(6, 0, 0, 0) };
        (ScreenSource, string)? result = null;
        Window? win = null;
        var cts = new CancellationTokenSource();

        void Select(int i)
        {
            chosen = i;
            for (var k = 0; k < cards.Count; k++)
            {
                cards[k].Classes.Set("chosen", k == i);
                cards[k].BorderBrush = k == i ? Res("BsAccent") : Brushes.Transparent;
            }
        }
        void Done(bool ok) { if (ok) result = screens[chosen]; cts.Cancel(); win?.Close(); }

        var grid = new WrapPanel { ItemSpacing = 12, LineSpacing = 12, HorizontalAlignment = HorizontalAlignment.Center };
        for (var i = 0; i < screens.Count; i++)
        {
            var (src, name) = screens[i];
            var index = i;
            // the picture keeps the screen's shape, so a tall screen looks tall
            double w = 232, h = Math.Clamp(w * src.Height / Math.Max(1, src.Width), 90, 200);
            var picture = new Image { Stretch = Stretch.Uniform, Width = w, Height = h };
            var waiting = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Spacing = 6,
                Children =
                {
                    new Icon { Data = ScreenShape, IconSize = 28, Opacity = 0.45, HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = L("Vorschau wird geladen …"), Classes = { "caption" }, HorizontalAlignment = HorizontalAlignment.Center },
                },
            };
            var frame = new Border
            {
                Width = w, Height = h, CornerRadius = new(8), ClipToBounds = true, Background = Res("BsSurfaceAlt"),
                Child = new Grid { Children = { waiting, picture } },
            };
            var title = new TextBlock { Text = name, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var details = new List<string> { $"{src.Width} × {src.Height}" };
            if (src.Primary) details.Insert(0, L("Hauptbildschirm"));
            if (here is { } hb && hb.X == src.X && hb.Y == src.Y) details.Add(L("BibleStudy ist hier"));
            var sub = new TextBlock { Text = string.Join(" · ", details), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, MaxWidth = w };
            var card = new Border
            {
                Padding = new(8), CornerRadius = new(14), BorderThickness = new(2), BorderBrush = Brushes.Transparent, Background = Res("BsSurface"),
                Cursor = new Cursor(StandardCursorType.Hand), Tag = src.Number,
                Child = new StackPanel { Spacing = 6, Children = { frame, new StackPanel { Spacing = 1, Margin = new(2, 0), Children = { title, sub } } } },
            };
            Avalonia.Automation.AutomationProperties.SetName(card, name);
            card.PointerPressed += (_, e) => { Select(index); if (e.ClickCount >= 2) Done(true); };
            cards.Add(card);
            grid.Children.Add(card);

            // each screen's picture comes on its own (FFmpeg takes one still picture), so the window is there at once
            _ = Task.Run(async () =>
            {
                var jpg = await Ffmpeg.ScreenPictureAsync(src, 464, cts.Token);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (jpg is null) { ((TextBlock)waiting.Children[1]).Text = L("Keine Vorschau"); return; }
                    try { using var ms = new MemoryStream(jpg); picture.Source = new Bitmap(ms); waiting.IsVisible = false; }
                    catch (Exception) { ((TextBlock)waiting.Children[1]).Text = L("Keine Vorschau"); }
                });
            });
        }
        Select(chosen);

        share.Click += (_, _) => Done(true);
        cancel.Click += (_, _) => Done(false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, share } };
        var form = new StackPanel
        {
            Margin = new(20), Spacing = 14,
            Children =
            {
                new TextBlock { Text = screens.Count > 1 ? L("Welchen Bildschirm möchtest du teilen?") : L("Diesen Bildschirm teilen?"), Classes = { "h2" } },
                new TextBlock { Text = L("Die anderen sehen alles, was auf dem gewählten Bildschirm ist, auch Benachrichtigungen. Schließe vorher, was niemand sehen soll."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
                new ScrollViewer { Content = grid, MaxHeight = 560, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
                buttons,
            },
        };
        win = new Window
        {
            Title = L("Bildschirm teilen"), Width = Math.Clamp(screens.Count * 264 + 56, 440, 880), SizeToContent = SizeToContent.Height, CanResize = false,
            Background = Res("BsSurfaceAlt"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = form,
        };
        win.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Done(false);
            else if (e.Key == Key.Enter) Done(true);
            else if (e.Key is Key.Right or Key.Down) Select(Math.Min(cards.Count - 1, chosen + 1));
            else if (e.Key is Key.Left or Key.Up) Select(Math.Max(0, chosen - 1));
            else if (e.Key >= Key.D1 && e.Key <= Key.D9 && e.Key - Key.D1 < cards.Count) { Select(e.Key - Key.D1); Done(true); }
        };
        win.Opened += (_, _) => share.Focus();
        win.Closed += (_, _) => cts.Cancel();
        await ShowModalAsync(win);
        return result;
    }

    // ---- while it is shared ------------------------------------------------------------------------------------------------------

    /// <summary>The red capsule in the status bar: a glowing dot and which screen goes out; a click offers to stop or to switch.</summary>
    void InitScreenChip()
    {
        var icon = new Icon { Data = ScreenShape, IconSize = 14, VerticalAlignment = VerticalAlignment.Center };
        TextElement.SetForeground(icon, Brushes.White);
        _screenDot = new Ellipse { Width = 6, Height = 6, Fill = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        _screenChipText = new TextBlock { Classes = { "caption" }, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        _screenChip = new Button
        {
            Padding = new(8, 0), MinHeight = 0, Height = 22, VerticalAlignment = VerticalAlignment.Center, IsVisible = false,
            Background = MutedBrush, CornerRadius = new(11), BorderThickness = new(0),
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _screenDot, icon, _screenChipText } },
        };
        _screenChip.Classes.Add("sharechip");
        _screenChip.Click += (_, _) => ShowShareMenu(_screenChip);
        CollabChips.Children.Insert(0, _screenChip);
    }

    void ShowShareMenu(Control at)
    {
        var menu = new MenuFlyout();
        var stop = new MenuItem { Header = L("Teilen beenden") };
        stop.Click += async (_, _) => await SetScreenAsync(false);
        var other = new MenuItem { Header = L("Anderen Bildschirm wählen …"), IsVisible = Screens.All.Count > 1 };
        other.Click += async (_, _) => await SwitchScreenAsync();
        menu.Items.Add(stop);
        menu.Items.Add(other);
        menu.ShowAt(at);
    }

    /// <summary>Kept in step by the status bar's timer: visible while sharing, the dot glows slowly.</summary>
    void TickScreenChip()
    {
        if (_screenChip is null) return;
        _screenChip.IsVisible = _screenOn && _screen is not null;
        if (!_screenChip.IsVisible) return;
        _screenChipText!.Text = L("{0} wird geteilt", _sharedName);
        _screenDot!.Opacity = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(DateTime.UtcNow.TimeOfDay.TotalSeconds * Math.PI));
        ToolTip.SetTip(_screenChip, L("Die anderen sehen gerade {0}. Klicken: Teilen beenden oder einen anderen Bildschirm wählen.", _sharedName));
    }

    /// <summary>Another screen while sharing: the stream goes on, only its source changes (the others' tile simply shows the new screen).</summary>
    async Task SwitchScreenAsync()
    {
        if (!_screenOn || await PickScreenAsync() is not { } pick) return;
        if (!_screenOn) return;
        if (pick.Source == _sharedScreen) return;
        try
        {
            var s = await MediaIO.StartScreenAsync(OnOwnScreenUnit, pick.Source, OnScreenEnded);
            var old = _screen;
            _screen = s; _sharedScreen = pick.Source; _sharedName = pick.Name;
            old?.Dispose();
            _mediaInfo.Text = SharingText();
            ShowShareMarks();
        }
        catch (Exception ex) { _mediaInfo.Text = L("Der Bildschirm ließ sich nicht teilen: {0}", NetError.Describe(ex)); }
    }

    string SharingText() => L("Du teilst {0}. Die anderen sehen alles, was darauf ist.", _sharedName);

    /// <summary>FFmpeg stopped by itself (the screen was unplugged, the system took the picture away): sharing ends, and the panel says so.</summary>
    void OnScreenEnded() => OnUi(async () =>
    {
        if (!_screenOn) return;
        await SetScreenAsync(false);
        _mediaInfo.Text = L("Das Teilen hat aufgehört, der Bildschirm ließ sich nicht mehr lesen.");
    });

    // ---- the red frame around the shared screen (Windows) ------------------------------------------------------------------------

#if !MOBILE
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr wnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr wnd, int index, int value);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr wnd, uint affinity);
    const int GwlExStyle = -20, WsExTransparent = 0x20, WsExLayered = 0x80000, WsExToolWindow = 0x80, WsExNoActivate = 0x8000000;
    const uint WdaExcludeFromCapture = 0x11;

    /// <summary>A thin red frame around the shared screen (clicks go through it) and a capsule at its top edge with a stop button. Only on
    /// Windows, where both can be hidden from the capture; elsewhere they would go out with the picture.</summary>
    void ShowShareMarks()
    {
        HideShareMarks();
        if (!OperatingSystem.IsWindows() || _sharedScreen is not { } src || Ffmpeg.Fake) return;
        var screen = Screens.All.FirstOrDefault(s => s.Bounds.X == src.X && s.Bounds.Y == src.Y);
        var scale = screen?.Scaling ?? 1;
        try
        {
            var red = MutedBrush;
            var frame = new Window
            {
                WindowDecorations = Avalonia.Controls.WindowDecorations.None, Topmost = true, ShowActivated = false, ShowInTaskbar = false, CanResize = false,
                Background = Brushes.Transparent, TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
                Width = src.Width / scale, Height = src.Height / scale, WindowStartupLocation = WindowStartupLocation.Manual,
                Position = new PixelPoint(src.X, src.Y), IsHitTestVisible = false,
                Content = new Border { BorderBrush = red, BorderThickness = new(3), IsHitTestVisible = false },
            };
            frame.Opened += (_, _) => Untouchable(frame, clickThrough: true);
            frame.Show();
            _shareMarks.Add(frame);

            var stop = new Button { Content = L("Beenden"), Padding = new(10, 2), MinHeight = 0, Height = 24, Background = Brushes.White, Foreground = red, CornerRadius = new(12), FontWeight = FontWeight.SemiBold };
            stop.Click += async (_, _) => await SetScreenAsync(false);
            var dot = new Ellipse { Width = 8, Height = 8, Fill = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            var text = new TextBlock { Text = L("Du teilst diesen Bildschirm"), Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var pill = new Border
            {
                Background = red, CornerRadius = new(17), Padding = new(14, 5, 5, 5), Margin = new(8),
                BoxShadow = BoxShadows.Parse("0 4 16 0 #40000000"),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { dot, text, stop } },
            };
            var bar = new Window
            {
                WindowDecorations = Avalonia.Controls.WindowDecorations.None, Topmost = true, ShowActivated = false, ShowInTaskbar = false, CanResize = false,
                Background = Brushes.Transparent, TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
                SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.Manual, Content = pill,
                Position = new PixelPoint(src.X + src.Width / 2 - (int)(150 * scale), src.Y),
            };
            bar.Opened += (_, _) =>
            {
                Untouchable(bar, clickThrough: false);
                // centred at the top edge once its width is known
                var wPx = (int)(bar.Bounds.Width * scale);
                if (wPx > 0) bar.Position = new PixelPoint(src.X + (src.Width - wPx) / 2, src.Y);
            };
            // it can be pushed aside when it covers something
            pill.PointerPressed += (_, e) => { if (e.Source is not Button && e.GetCurrentPoint(pill).Properties.IsLeftButtonPressed) bar.BeginMoveDrag(e); };
            bar.Show();
            _shareMarks.Add(bar);
        }
        catch (Exception) { HideShareMarks(); }   // the frame is a help, sharing works without it
    }
#else
    void ShowShareMarks() { }
#endif

    void HideShareMarks()
    {
        foreach (var w in _shareMarks) try { w.Close(); } catch { }
        _shareMarks.Clear();
    }

#if !MOBILE
    /// <summary>Hidden from screen captures (Windows 10 2004 and later), not in Alt+Tab, never takes the focus; the frame also lets clicks through.</summary>
    static void Untouchable(Window w, bool clickThrough)
    {
        if (!OperatingSystem.IsWindows() || w.TryGetPlatformHandle()?.Handle is not { } h || h == IntPtr.Zero) return;
        try
        {
            var ex = GetWindowLong(h, GwlExStyle) | WsExToolWindow | WsExNoActivate;
            if (clickThrough) ex |= WsExTransparent | WsExLayered;
            SetWindowLong(h, GwlExStyle, ex);
            SetWindowDisplayAffinity(h, WdaExcludeFromCapture);
        }
        catch (Exception) { }
    }
#endif
}
