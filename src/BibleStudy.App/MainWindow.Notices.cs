using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The small notices (phone: above the bar at the bottom, desktop: bottom right) that go again after a few seconds. Several at the same time
/// lie on top of each other: the newest one at the bottom, the older ones move up. Each one goes away on its own, with its X, a tap or a swipe to the side.
/// Every one is a quiet card; its round sign is green for what went well (connected, synchronised), blue for a plain note, violet for a message
/// or suggestion of the program.
/// What was shown is kept for the time the program runs, so it can be read again in the message center.
/// </summary>
public partial class MainWindow
{
    const string NoticeGood = "#2F7D4F", NoticeInfo = "#3B5BDB", NoticeMessage = "#7048E8";
    const int MaxNotices = 4;

    StackPanel? _notices;
    Panel? _noticeHost;
    readonly Dictionary<Border, IDisposable> _noticeTimers = [];

    /// <summary>A notice of the program shown during this run (newest last), for the list in the message center.</summary>
    sealed record NoticeLogEntry(DateTime At, string Title, string Text, string Color);
    readonly List<NoticeLogEntry> _noticeLog = [];

    Border? Notify(string title, string text, bool good = false, string? actionLabel = null, Action? action = null, TimeSpan? stay = null) =>
        ShowNotice(title, text, good ? NoticeGood : NoticeInfo, actionLabel, action, stay);

    /// <summary>A message or a suggestion of the program: looks like the other notices, in violet, and stays a little longer.</summary>
    Border? NotifyMessage(string title, string text, string? actionLabel = null, Action? action = null, string? secondLabel = null, Action? second = null) =>
        ShowNotice(title, text, NoticeMessage, actionLabel, action, TimeSpan.FromSeconds(actionLabel is null ? 10 : 25), secondLabel, second);

    bool EnsureNoticeHost()
    {
        if (_notices is not null) return true;
        // the notices lie in a grid over the whole content (the content is wrapped once)
        if (TopBar.Parent is not DockPanel dock) return false;
        Panel host;
        if (dock.Parent is Grid g) host = g;
        else
        {
            host = new Grid();
            if (dock.Parent is Panel p) { var at = p.Children.IndexOf(dock); p.Children.RemoveAt(at); host.Children.Add(dock); p.Children.Insert(at, host); }
            else if (dock.Parent is ContentControl cc) { cc.Content = null; host.Children.Add(dock); cc.Content = host; }
            else return false;
        }
        _noticeHost = host;
        _notices = new StackPanel { Spacing = 8, MaxWidth = 340, ZIndex = 1000, VerticalAlignment = VerticalAlignment.Bottom };
        host.Children.Add(_notices);
        return true;
    }

    Border? ShowNotice(string title, string text, string color, string? actionLabel, Action? action, TimeSpan? stay,
        string? secondLabel = null, Action? second = null)
    {
        if (!EnsureNoticeHost()) return null;
        var stack = _notices!;
        stack.HorizontalAlignment = _phone ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        stack.Margin = _phone ? new Thickness(16, 0, 16, 78) : new Thickness(0, 0, 16, 36);

        // the same notice again (a second "connected", a suggestion shown again): the old one makes room, so it is not there twice
        foreach (var old in stack.Children.OfType<Border>().Where(b => b.Tag as string == title).ToList()) HideNotice(old, atOnce: true);

        var card = new Border
        {
            Padding = new Thickness(12, 11), Tag = title, RenderTransform = new TranslateTransform(), Opacity = 0,
            Transitions = new Transitions { new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(180) } },
        };
        MessageGround(card);
        var body = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        body.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = 13, TextWrapping = TextWrapping.Wrap });
        if (text.Length > 0) body.Children.Add(NoticeLine(text));
        if ((actionLabel is not null && action is not null) || (secondLabel is not null && second is not null))
        {
            // a notice that asks for a step (open SideStore, start the tour …) has its buttons; it stays longer, so there is time to read and tap
            var row = new ButtonRow { Margin = new Thickness(0, 7, 0, 2) };
            Button Make(string label, Action run, bool main)
            {
                var b = new Button
                {
                    Content = label, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 6), MinHeight = 34, FontSize = 13,
                };
                if (main) b.Classes.Add("primary");
                b.Click += (_, _) => { HideNotice(card); run(); };
                return b;
            }
            if (actionLabel is not null && action is not null) row.Children.Add(Make(actionLabel, action, true));
            if (secondLabel is not null && second is not null) row.Children.Add(Make(secondLabel, second, false));
            body.Children.Add(row);
        }
        // an X to take it away at once, when it is in the way (without waiting until it goes by itself)
        var x = new Button
        {
            Content = new Icon { Data = Geo(IcoClose), IconSize = 13 }, Classes = { "ghost" }, Padding = new Thickness(6), MinWidth = 0, MinHeight = 0,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(6, -3, -5, 0), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
        };
        ToolTip.SetTip(x, L("Schließen"));
        x.Click += (_, e) => { e.Handled = true; HideNotice(card); };
        var frame = new DockPanel();
        DockPanel.SetDock(x, Dock.Right);
        var sign = MessageSign(NoticeIcon(color), Color.Parse(color), 30);
        sign.Margin = new Thickness(0, 0, 11, 0);
        DockPanel.SetDock(sign, Dock.Left);
        frame.Children.Add(x); frame.Children.Add(sign); frame.Children.Add(body);
        card.Child = frame;

        // a swipe to the side moves it with the finger and takes it away; a tap takes it away too
        double startX = 0; var down = false;
        card.PointerPressed += (_, e) => { down = true; startX = e.GetPosition(_noticeHost).X; card.Transitions = null; e.Pointer.Capture(card); e.Handled = true; };
        card.PointerMoved += (_, e) =>
        {
            if (!down || card.RenderTransform is not TranslateTransform t) return;
            t.X = e.GetPosition(_noticeHost).X - startX;
            card.Opacity = Math.Max(0.2, 1 - Math.Abs(t.X) / 200);
        };
        card.PointerReleased += (_, e) =>
        {
            if (!down) return;
            down = false; e.Pointer.Capture(null);
            var dx = e.GetPosition(_noticeHost).X - startX;
            if (Math.Abs(dx) is < 8 or > 50) HideNotice(card);
            else { if (card.RenderTransform is TranslateTransform t) t.X = 0; card.Opacity = 1; }
        };
        // while the mouse rests on it, it stays (there is time to read it to the end); afterwards it goes a few seconds later
        card.PointerEntered += (_, _) => { if (_noticeTimers.Remove(card, out var t)) t.Dispose(); };
        card.PointerExited += (_, _) => { if (card.Parent is not null && !_noticeTimers.ContainsKey(card)) _noticeTimers[card] = DispatcherTimer.RunOnce(() => HideNotice(card), TimeSpan.FromSeconds(4)); };

        stack.Children.Add(card);
        while (stack.Children.Count > MaxNotices && stack.Children[0] is Border oldest) HideNotice(oldest, atOnce: true);
        Dispatcher.UIThread.Post(() => card.Opacity = 1, DispatcherPriority.Background);   // a soft fade in, while it rises into its place
        Motion.Run(card, 320, t => { if (!down && card.RenderTransform is TranslateTransform up) up.Y = Motion.A(18) * (1 - t); });
        _noticeTimers[card] = DispatcherTimer.RunOnce(() => HideNotice(card),
            stay ?? TimeSpan.FromSeconds(action is not null ? 30 : text.Length > 60 ? 7 : 4));

        _noticeLog.Add(new(DateTime.Now, title, text, color));
        if (_noticeLog.Count > 50) _noticeLog.RemoveAt(0);
        return card;
    }

    /// <summary>
    /// Changes a notice that is still shown (title, text, and it stays again from now on), instead of laying a second one on top.
    /// False when it is gone already (then the caller shows a new one).
    /// </summary>
    bool UpdateNotice(Border card, string title, string text, bool good = false)
    {
        if (card.Parent is null || _noticesLeaving.Contains(card) || card.Child is not DockPanel frame || frame.Children.OfType<StackPanel>().FirstOrDefault() is not { } body
            || body.Children.Count == 0 || body.Children[0] is not TextBlock head) return false;
        var oldTitle = card.Tag as string;
        var color = good ? NoticeGood : NoticeInfo;
        head.Text = title;
        if (frame.Children.OfType<Border>().FirstOrDefault() is { } oldSign)
        {
            var sign = MessageSign(NoticeIcon(color), Color.Parse(color), 30);
            sign.Margin = oldSign.Margin;
            DockPanel.SetDock(sign, Dock.Left);
            frame.Children[frame.Children.IndexOf(oldSign)] = sign;
        }
        card.Tag = title;
        var line = body.Children.Count > 1 ? body.Children[1] as TextBlock : null;
        if (text.Length == 0) { if (line is not null) body.Children.Remove(line); }
        else if (line is not null) line.Text = text;
        else body.Children.Insert(1, NoticeLine(text));
        // it stays again from now on (not while the mouse rests on it: then it has no timer and goes after the mouse has left)
        if (_noticeTimers.Remove(card, out var t))
        {
            t.Dispose();
            _noticeTimers[card] = DispatcherTimer.RunOnce(() => HideNotice(card), TimeSpan.FromSeconds(text.Length > 60 ? 7 : 4));
        }
        // the message center keeps the last state only
        var at = _noticeLog.FindLastIndex(e => e.Title == oldTitle);
        if (at >= 0) _noticeLog.RemoveAt(at);
        _noticeLog.Add(new(DateTime.Now, title, text, color));
        return true;
    }

    /// <summary>Takes this notice away (null: does nothing, so a caller may keep the result of <see cref="Notify"/> without checking it).</summary>
    void HideNotice(Border? card, bool atOnce = false)
    {
        if (card is null) return;
        if (_noticeTimers.Remove(card, out var t)) t.Dispose();
        if (atOnce || !_settings.Animations || card.Parent is null) { _noticesLeaving.Remove(card); _notices?.Children.Remove(card); return; }
        if (!_noticesLeaving.Add(card)) return;
        // it slides out to the side it was pushed to (on its own: to the right) and fades
        card.IsHitTestVisible = false;
        card.Transitions = [new DoubleTransition { Property = Visual.OpacityProperty, Duration = Motion.D(160) }];
        card.Opacity = 0;
        var from = (card.RenderTransform as TranslateTransform)?.X ?? 0;
        Motion.Run(card, 180, p => { if (card.RenderTransform is TranslateTransform go) go.X = from + (from < 0 ? -1 : 1) * Motion.A(36) * p; });
        DispatcherTimer.RunOnce(() => { _noticesLeaving.Remove(card); _notices?.Children.Remove(card); }, Motion.Ms(180));
    }

    /// <summary>Notices on their way out (still drawn, but gone for everything else).</summary>
    readonly HashSet<Border> _noticesLeaving = [];

    static string NoticeIcon(string color) => color switch { NoticeGood => IcoCheck, NoticeMessage => IcoBulb, _ => IcoInfo };

    TextBlock NoticeLine(string text)
    {
        var line = new TextBlock { Text = text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
        line.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        return line;
    }
}
