using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// Everything is loaded once at the beginning, so that nothing has to be waited for later: what is marked <c>Basic</c> in the download manager and
/// not yet on the device – first the chosen translation and its search index, then the rest from small to big (dictionaries, map, cross
/// references, original text, syntax, on Windows FFmpeg). After the installation, and once after an update that brings something new, a page shows
/// how far it is; "Schon lesen" puts it into the background, where a chip at the bottom goes on showing it. Each part is on the disk as soon as it is
/// done, and the big ones consist of single files: broken off, it goes on where it stopped, at the next start or after a few minutes when
/// the connection was gone. A phone leaves out what is very big (the Hebrew syntax) and asks before it uses mobile data. Switched off in the setup or in
/// the download manager.
/// </summary>
public partial class MainWindow
{
    /// <summary>Less than this comes quietly in the background, without a page.</summary>
    const double PrepPageFromMb = 20;

    bool _basicsRunning, _managerBusy, _prepAsked, _prepMobileOk, _prepFinished;
    int _prepRetries, _prepMissing;
    string _prepLabel = "", _prepProblem = "";
    LoadMeter? _prepMeter;
    CancellationTokenSource? _prepStop;
    /// <summary>The page, while it is open: paints the current state.</summary>
    Action? _prepPaint;
    DateTime _prepPainted;

    // automated tests and the phone audit run without network and must not fill the cache
    static bool NoAutoLoad => Environment.GetEnvironmentVariable("BIBLESTUDY_NOAUTOLOAD") == "1";

    void InitAutoResources()
    {
        PrepChip.Click += (_, _) => _ = ShowPrepAsync();
        if (NoAutoLoad) return;
        DispatcherTimer.RunOnce(() => _ = LoadBasicsAsync(), TimeSpan.FromSeconds(20));   // what was broken off last time goes on
    }

    /// <summary>Whether this device loads it by itself. In the browser everything kept is in the memory while the page is open: only what is small.</summary>
    bool IsBasicHere(DownloadItem i) => i.Basic && !(_phone && i.OnlyOnRequest) && !(OperatingSystem.IsBrowser() && i.SizeMb > 40);

    /// <summary>What belongs to the basic equipment of this device and is not there yet, in the order it is loaded.</summary>
    async Task<List<DownloadItem>> MissingBasicsAsync()
    {
        var items = DownloadItems().Where(IsBasicHere).ToList();
        return await Task.Run(() => items.Where(i => !i.Installed()).OrderBy(i => i.First ? 0 : i.SizeMb).ToList());   // (the translation before its search, which needs its chapters; counts thousands of files)
    }

    /// <summary>About how much the basic equipment is in all.</summary>
    double BasicMb() => DownloadItems().Where(IsBasicHere).Sum(i => (double)i.SizeMb);

    /// <summary>At the start, after the setup and before the questions and patch notes: the page, when there is something to load, then the start goes on.</summary>
    async Task PrepareThenGoOnAsync()
    {
        _prepAsked = true;
        try
        {
            if (!NoAutoLoad && _settings.AutoBasics && _settings.PreparedFor != AppPaths.Version)
            {
                // the chosen translation is part of it: its list may still be on its way
                for (var i = 0; i < 50 && TranslationBox.SelectedItem is null && !_exiting; i++) await Task.Delay(200);
                var missing = await MissingBasicsAsync();
                if (_exiting) return;
                if (missing.Sum(i => i.SizeMb) >= PrepPageFromMb) await ShowPrepAsync();
                else { _settings.PreparedFor = AppPaths.Version; SaveSettings(); }
            }
        }
        catch (Exception ex) { ErrorLog.Write(ex); }
        if (!_exiting) OfferTour();
    }

    async Task LoadBasicsAsync()
    {
        if (_basicsRunning || _managerBusy || !_settings.AutoBasics || _exiting) return;
        if (WaitsForWifi) { PaintPrep(true); return; }   // mobile data: by the button on the page, by hand in the download manager, or later
        _basicsRunning = true; _prepProblem = ""; _prepMissing = 0; _prepFinished = false;
        var stop = _prepStop = new CancellationTokenSource();
        var retry = false;
        try
        {
            var todo = await MissingBasicsAsync();
            if (todo.Count == 0) { _prepFinished = true; _prepMeter = null; return; }
            var meter = _prepMeter = new LoadMeter(todo.Sum(i => (double)i.SizeMb), DateTime.UtcNow);
            var offline = 0;
            foreach (var item in todo)
            {
                if (_exiting || stop.IsCancellationRequested || _managerBusy) break;
                if (WaitsForWifi) { retry = true; break; }   // the phone left the Wi-Fi in the middle of it
                _prepLabel = item.Label; meter.Begin(item.SizeMb); PaintPrep(true);
                var ok = false;
                // (room for the packed file next to the unpacked one, and some for everything else on the device)
                if (FreeMb() is { } free && free < item.SizeMb * 2 + 200) _prepProblem = L("Zu wenig freier Speicherplatz: Ein Teil wurde ausgelassen.");
                else
                    try
                    {
                        await item.Run(new Progress<string>(m => { if (_prepLabel == item.Label && _basicsRunning) { meter.Report(m); PaintPrep(false); } }), stop.Token);
                        ok = await Task.Run(item.Installed);
                        offline = 0; retry |= !ok;
                    }
                    catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
                    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
                    {
                        _prepProblem = NetError.Describe(ex); retry = true;
                        if (ex is HttpRequestException { StatusCode: null } or TaskCanceledException) offline++;
                    }
                    catch (Exception ex) { ErrorLog.Write(ex); _prepProblem = NetError.Describe(ex); }
                if (!ok) _prepMissing++;
                if (ok) meter.End(); else meter.Skip();
                if (offline >= 2) break;   // no connection: the others would fail as well, one after the other
            }
            _prepFinished = !_exiting && !stop.IsCancellationRequested && !_managerBusy && !retry && _prepMissing == 0;
            if (_exiting) return;
            UpdateOfflineInfo();
            if (_prepFinished && _prepPaint is null) Notify(L("Alles ist geladen"), L("Texte, Suche und Nachschlagewerke öffnen sich jetzt sofort, auch ohne Internet."), good: true);
        }
        catch (Exception ex) { ErrorLog.Write(ex); }
        finally
        {
            _basicsRunning = false;
            if (_prepFinished) _prepRetries = 0;
            if (!_exiting) PaintPrep(true);
        }
        // the connection may be back in a while: 1, 2, 4 … minutes later, then at the next start
        if (retry && !_exiting && _prepRetries < 6) DispatcherTimer.RunOnce(() => _ = LoadBasicsAsync(), TimeSpan.FromMinutes(1 << _prepRetries++));
    }

    bool WaitsForWifi => _phone && !_prepMobileOk && OnMeteredNetwork();

    /// <summary>The chip in the footer (while the page is closed) and the page. Messages come many times a second: painted a few times a second.</summary>
    void PaintPrep(bool now)
    {
        if (!now && (DateTime.UtcNow - _prepPainted).TotalMilliseconds < 200) return;
        _prepPainted = DateTime.UtcNow;
        PrepChip.IsVisible = _basicsRunning && _prepMeter is not null && _prepPaint is null;
        if (_prepMeter is { } m) PrepChipText.Text = L("Wird vorbereitet: {0} %", (int)(m.Share * 100));
        _prepPaint?.Invoke();
    }

    /// <summary>The page over the window: what is loaded, how far, how long still. Returns when it is closed; the loading goes on.</summary>
    Task ShowPrepAsync()
    {
        if (_introLayer is not null) return _introClosed?.Task ?? Task.CompletedTask;
        if (!EnsureNoticeHost()) return Task.CompletedTask;

        var title = new TextBlock { FontSize = 23, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        var text = new TextBlock { FontSize = 15, LineHeight = 22, Opacity = 0.82, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        var bar = new ProgressBar { Minimum = 0, Maximum = 1, Height = 8, MinHeight = 8, MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new(0, 12, 0, 0) };
        var what = new TextBlock { FontSize = 14, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var percent = new TextBlock { FontSize = 14, FontWeight = FontWeight.SemiBold, Margin = new(12, 0, 0, 0) };
        percent.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        DockPanel.SetDock(percent, Dock.Right);
        var line = new DockPanel { Children = { percent, what } };
        var rest = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        var state = new StackPanel { Spacing = 7, Children = { bar, line, rest } };
        var words = new StackPanel { Spacing = 8, MaxWidth = 460, Children = { title, text, state } };

        var later = new Button { Classes = { "ghost" } };
        var main = new Button { Classes = { "primary" }, MinWidth = 120, HorizontalContentAlignment = HorizontalAlignment.Center };
        foreach (var b in new[] { later, main }) { b.Height = _phone ? 44 : 38; b.VerticalContentAlignment = VerticalAlignment.Center; }
        var buttons = new ButtonRow { HorizontalAlignment = HorizontalAlignment.Center, Children = { later, main } };

        var stage = new Border { ClipToBounds = true, Child = new StartScene(7.25, Motion.Enabled() ? Motion.Strength : 0) };
        var body = new DockPanel();
        var card = new Border { ClipToBounds = true, Child = body };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        DockPanel.SetDock(buttons, Dock.Bottom);
        body.Children.Add(buttons);
        if (_phone)
        {
            buttons.Margin = new(20, 12, 20, 20); words.Margin = new(24, 26, 24, 8); words.MinHeight = 230;
            DockPanel.SetDock(words, Dock.Bottom);
            body.Children.Add(words); body.Children.Add(stage);
        }
        else
        {
            card.Width = 580; card.MaxHeight = 580; card.CornerRadius = new(22); card.Margin = new(24); card.BorderThickness = new(1);
            card.HorizontalAlignment = HorizontalAlignment.Center; card.VerticalAlignment = VerticalAlignment.Center;
            card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
            card.BoxShadow = BoxShadows.Parse("0 14 44 0 #66000000");
            buttons.Margin = new(24, 8, 24, 22); words.Margin = new(24, 24, 24, 14); words.MinHeight = 210; stage.Height = 210;
            DockPanel.SetDock(stage, Dock.Top);
            body.Children.Add(stage); body.Children.Add(new ScrollViewer { Content = words });
        }
        var layer = new Grid { Background = new SolidColorBrush(Color.FromArgb(0x8C, 0, 0, 0)), ZIndex = 2500, Children = { card } };

        Action onMain = CloseIntro;
        void Paint()
        {
            var waiting = !_basicsRunning && !_prepFinished && WaitsForWifi;
            var stopped = !_basicsRunning && !_prepFinished && !waiting;
            state.IsVisible = !waiting && !_prepFinished;
            (title.Text, text.Text) = _prepFinished ? (L("Alles ist bereit"), L("Texte, Suche und Nachschlagewerke öffnen sich jetzt sofort, auch ohne Internet."))
                : waiting ? (L("Jetzt über mobile Daten laden?"), L("BibleStudy lädt einmal alles, was du später brauchst (ca. {0}). Du bist gerade nicht im WLAN.", MbText(BasicMb())))
                : stopped ? (L("Noch nicht alles geladen"), _prepProblem.Length > 0 ? _prepProblem : L("Der Rest wird später von selbst geladen."))
                : (L("Alles wird vorbereitet"), L("Das passiert nur einmal. Danach öffnet sich fast alles sofort, auch ohne Internet. Du kannst auch schon lesen, es lädt dann im Hintergrund weiter."));
            later.IsVisible = waiting || stopped;
            later.Content = waiting ? L("Auf WLAN warten") : L("Später");
            main.Content = _prepFinished ? L("Los geht’s") : waiting ? L("Jetzt laden") : stopped ? L("Erneut versuchen") : L("Schon lesen");
            onMain = waiting ? () => { _prepMobileOk = true; _ = LoadBasicsAsync(); } : stopped ? () => _ = LoadBasicsAsync() : CloseIntro;
            if (_prepMeter is not { } m) { bar.IsIndeterminate = true; what.Text = L("Einen Moment …"); percent.Text = rest.Text = ""; return; }
            bar.IsIndeterminate = false; bar.Value = m.Share;
            what.Text = stopped ? "" : _prepLabel;
            percent.Text = $"{(int)(m.Share * 100)} %";
            rest.Text = L("{0} von {1}", MbText(m.DoneMb), MbText(m.TotalMb)) + (stopped || m.Left(DateTime.UtcNow) is not { } left ? ""
                : " · " + (left.TotalSeconds < 60 ? L("noch weniger als eine Minute") : L("noch etwa {0} Min.", (int)Math.Ceiling(left.TotalMinutes))));
        }
        main.Click += (_, _) => onMain();
        later.Click += (_, _) => CloseIntro();
        _introKey = key => { if (key == Key.Escape) CloseIntro(); else if (key is Key.Enter or Key.Space) onMain(); };
        AddHandler(KeyDownEvent, IntroKeys, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        var closed = _introClosed = new TaskCompletionSource();
        _introLayer = layer;
        _prepPaint = Paint;
        KeepScreenOn(true);   // a phone that goes to sleep stops the downloads
        _noticeHost!.Children.Add(layer);
        AnimateIn(card, 0, 26);
        _ = LoadBasicsAsync();
        PaintPrep(true);
        DispatcherTimer.RunOnce(() => main.Focus(), TimeSpan.FromMilliseconds(60));
        return Closed();

        async Task Closed()
        {
            await closed.Task;
            _prepPaint = null;
            KeepScreenOn(false);
            if (_exiting) return;   // ended in the middle of it: the page comes again at the next start
            PaintPrep(true);
            _settings.PreparedFor = AppPaths.Version; SaveSettings();
        }
    }

    static void KeepScreenOn(bool on)
    {
#if ANDROID
        var window = BibleStudy.Droid.MainActivity.Current?.Window;
        if (on) window?.AddFlags(Android.Views.WindowManagerFlags.KeepScreenOn); else window?.ClearFlags(Android.Views.WindowManagerFlags.KeepScreenOn);
#elif IOS
        UIKit.UIApplication.SharedApplication.IdleTimerDisabled = on;
#elif BROWSER
        BrowserHost.KeepAwake(on);
#endif
    }

    /// <summary>True on mobile data (or a hotspot that says it costs): there the basic equipment waits for Wi-Fi.</summary>
    static bool OnMeteredNetwork()
    {
#if ANDROID
        try
        {
            var cm = (Android.Net.ConnectivityManager?)Android.App.Application.Context.GetSystemService(Android.Content.Context.ConnectivityService);
            return cm?.IsActiveNetworkMetered ?? false;
        }
        catch (Java.Lang.Exception) { return false; }
#elif IOS
#pragma warning disable CA1422   // the newer way (NWPathMonitor) only answers later; this one still works and answers at once
        using var reach = new SystemConfiguration.NetworkReachability("bible.helloao.org");
        return reach.TryGetFlags(out var flags) && flags.HasFlag(SystemConfiguration.NetworkReachabilityFlags.IsWWAN);
#pragma warning restore CA1422
#else
        return Environment.GetEnvironmentVariable("BIBLESTUDY_METERED") == "1";   // only to look at the question on a computer
#endif
    }
}
