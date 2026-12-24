using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// Messages of the developer to everybody, without an update: the program reads MESSAGES.md from GitHub (see <see cref="Broadcasts"/>) after the
/// start and every few hours. A new one opens once, when no other window is in the way; one that comes while the program is already in use
/// only shows a small notice in the corner. Without internet nothing happens. Later they are found in the message center.
/// </summary>
public partial class MainWindow
{
    List<Broadcast> _broadcasts = [];
    readonly HashSet<string> _broadcastsNoticed = [];
    Window? _broadcastWin;

    void InitBroadcasts()
    {
        BroadcastsCheck.IsChecked = _settings.ShowBroadcasts;
        BroadcastsCheck.IsCheckedChanged += (_, _) => { _settings.ShowBroadcasts = BroadcastsCheck.IsChecked == true; SaveSettings(); };
        if (NoAutoLoad) return;
        DispatcherTimer.RunOnce(() => _ = CheckBroadcastsAsync(atStart: true), TimeSpan.FromSeconds(6));
        var again = new DispatcherTimer { Interval = TimeSpan.FromHours(3) };
        again.Tick += (_, _) => _ = CheckBroadcastsAsync(atStart: false);
        again.Start();
    }

    async Task CheckBroadcastsAsync(bool atStart)
    {
        if (!_settings.ShowBroadcasts || _exiting) return;
        try { _broadcasts = await Broadcasts.LoadAsync(_http); }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException) { return; }   // no internet: next time
        // something else is on screen (an update, the first tour, a question): wait a few minutes, otherwise the next check brings it
        for (var i = 0; i < 60 && BroadcastMustWait; i++) await Task.Delay(TimeSpan.FromSeconds(5));
        if (_exiting || BroadcastMustWait || !_settings.ShowBroadcasts) return;
        var fresh = FreshBroadcasts();
        if (fresh.Count == 0) return;
        if (atStart) { ShowBroadcasts(fresh); return; }
        // in the middle of reading: no window, only a notice; not opened, it comes at the next start
        if (!fresh.Any(b => _broadcastsNoticed.Add(b.Id))) return;
        NotifyMessage(L("Nachricht von BibleStudy"), fresh[0].In(Loc.Code).Title, L("Lesen"), () => ShowBroadcasts(fresh));
    }

    bool BroadcastMustWait => !IsVisible || _appAway || !_settings.SetupDone || _settings.TourPending || OwnedWindows.Count > 0 || SplashWindow.IsShowing || _touring || DeepTouring
        || _introLayer is not null || _patchNotesWaiting || _patchNotesChecking || SceneQuestionDue || _updating || _updateBlocker is not null || _projector is not null;

    /// <summary>The messages for this device, seen or not. An invitation to the beta only where it can be switched on and is not on yet.</summary>
    List<Broadcast> BroadcastsHere() => _broadcasts.Where(b => b.Fits(Broadcasts.ThisSystem, DateOnly.FromDateTime(DateTime.Now))
        && (b.Link != Broadcasts.BetaLink || (!AppPlatform.IsMobile && !AppPaths.IsStore && !_settings.BetaUpdates))).ToList();

    List<Broadcast> FreshBroadcasts() => BroadcastsHere().Where(b => !_settings.BroadcastsSeen.Contains(b.Id)).Take(3).ToList();

    /// <summary>The page with one or a few messages. Shown counts as seen: it does not come by itself again on this device.</summary>
    void ShowBroadcasts(IReadOnlyList<Broadcast> messages)
    {
        if (_broadcastWin is not null) { _broadcastWin.Activate(); return; }
        foreach (var b in messages) { _settings.BroadcastsSeen.Remove(b.Id); _settings.BroadcastsSeen.Add(b.Id); }
        if (_settings.BroadcastsSeen.Count > 200) _settings.BroadcastsSeen.RemoveRange(0, _settings.BroadcastsSeen.Count - 200);
        SaveSettings();

        var win = new Window { Title = L("Nachricht von BibleStudy"), Width = 520, Height = messages.Count == 1 ? 440 : 600, MinWidth = 360, MinHeight = 300, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var scene = new BookScene();
        scene.Show(new(BookCategory.Gospels, HomeView.Colors[BookCategory.Gospels], 0.6, 11, Card: true, Hour: BookScene.HourNow));
        var name = new TextBlock { Text = L("Nachricht von BibleStudy"), FontSize = 15, FontWeight = FontWeight.SemiBold, Margin = new(24, 18), VerticalAlignment = VerticalAlignment.Top, TextWrapping = TextWrapping.Wrap };
        var head = new Border { Height = 88, ClipToBounds = true, Child = new Panel { Children = { scene, name } } };

        var rows = new StackPanel { Spacing = 22, Margin = new(24, 18, 24, 14) };
        var markdown = new MarkdownView(url => { if (Broadcasts.IsWebLink(url)) OpenUrl(url); }, Res);
        var bar = new ButtonRow { HorizontalAlignment = HorizontalAlignment.Right, Margin = new(24, 10, 24, 18) };
        foreach (var b in messages)
        {
            var text = b.In(Loc.Code);
            var row = new StackPanel { Spacing = 6, Children = { new TextBlock { Text = text.Title, FontSize = 21, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap } } };
            foreach (var block in markdown.Render(text.Body)) row.Children.Add(block.Control);
            if (text.Button is { } label && b.Link is { } link)
            {
                var go = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Left };
                go.Click += (_, _) => { win.Close(); if (link == Broadcasts.BetaLink) ShowSetting(BetaUpdatesCheck); else OpenUrl(link); };
                if (messages.Count == 1) bar.Children.Add(go); else row.Children.Add(go);
            }
            rows.Children.Add(row);
        }
        var ok = new Button { Content = L("Schließen"), Classes = { "primary" }, IsDefault = true };
        ok.Click += (_, _) => win.Close();
        bar.Children.Add(ok);
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(bar, Dock.Bottom);
        win.Content = new DockPanel { Children = { head, bar, new FillScroll { Content = rows } } };
        win.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) { e.Handled = true; win.Close(); } };
        win.Closed += (_, _) => _broadcastWin = null;
        _broadcastWin = win;
        win.Show(this);
    }
}
