using Avalonia.Controls;
using Avalonia.Threading;
using LiquidGlassAvaloniaUI;

namespace BibleStudy.App;

/// <summary>
/// BIBLESTUDY_GLASSDIAG=1: every two seconds one line on the console about the glass (how often the backdrop was asked for, captured,
/// published or skipped, and whether the bottom bar of the phone has its picture). Made for the iPhone simulator run, where the glass
/// never got its backdrop and nothing showed why.
/// </summary>
public partial class MainWindow
{
    void StartGlassDiag()
    {
        // BIBLESTUDY_LIVETEST=1: some verses are read aloud by themselves, so the simulator run can show the Live Activity and see it go again
        // BIBLESTUDY_LIVETEST=bar: the speed is changed while the voice reads, then it is stopped (the bar must stay, and stop must bring silence)
        var liveTest = Environment.GetEnvironmentVariable("BIBLESTUDY_LIVETEST");
        if (liveTest is "1" or "bar")
        {
            // as soon as the chapter is there: how long that takes depends on the Mac and on its internet
            var begin = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            begin.Tick += async (_, _) =>
            {
                var there = _curChapterData is not null && TranslationBox.SelectedItem is BibleStudy.Core.Models.TranslationInfo;
                Console.WriteLine($"[livetest] {_curBook} {_curChapter}, chapter {(there ? "there" : "not there yet")}: {StatusText.Text}");
                if (!there) return;
                begin.Stop();
                ShowReader();
                await ToggleSpeakAsync([1, 2, 3, 4, 5, 6]);
                Console.WriteLine($"[livetest] voice {(_speechMode ? "began" : "did not begin")}: {StatusText.Text}");
                if (liveTest == "bar") await TestSpeakBarAsync();
            };
            begin.Start();
        }
        if (Environment.GetEnvironmentVariable("BIBLESTUDY_GLASSDIAG") != "1") return;
        // BIBLESTUDY_GLASSDIAG_SHOW=tools|more: a sheet of the phone opens by itself after a while, so the simulator run can show it
        var show = Environment.GetEnvironmentVariable("BIBLESTUDY_GLASSDIAG_SHOW");
        if (show is "tools" or "more")
            DispatcherTimer.RunOnce(() => { if (!_phone) return; if (show == "tools") ShowToolsSheet(); else ShowMoreSheet(); }, TimeSpan.FromSeconds(25));
        // …=rooms: every place in 3D is entered and walked through, station by station
        if (show == "rooms") DispatcherTimer.RunOnce(() => _ = WalkRoomsAsync(), TimeSpan.FromSeconds(8));
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) =>
        {
            var d = LiquidGlassDiagnostics.Snapshot;
            var bar = _pNav?.Child is GlassJelly { Child: LiquidGlassSurface g } ? g : null;
            var top = bar is null ? null : TopLevel.GetTopLevel(bar);
            var line = ($"[glassdiag] on={_glassOn} phone={_phone} bar={(bar is null ? "none" : $"{bar.Bounds.Width:0}x{bar.Bounds.Height:0}")} top={top?.GetType().Name} client={top?.ClientSize} scale={top?.RenderScaling} " +
                $"snapshot={(bar is null ? "-" : LiquidGlassBackdropProvider.TryGetSnapshot(bar) is null ? "NONE" : "ok")} " +
                $"req={d.CaptureQueueRequests} coalesced={d.CaptureQueueCoalesced} started={d.CapturesStarted} published={d.CapturesPublished} " +
                $"emptyClip={d.CapturesSkippedEmptyClip} noSubs={d.CapturesSkippedNoSubscribers} reentrant={d.CapturesSkippedReentrant} hash={d.CapturesSkippedByHash} " +
                $"cadence={d.CapturesSkippedByCadence} dirty={d.CapturesSkippedByDirtyRect} invalidations={d.RendererInvalidations} copies={d.FullBitmapCopies} " +
                $"probeCaptures={LiquidGlassBackdropProvider.ProbeCaptures}");
            Console.WriteLine(line);
            try { File.AppendAllText(Path.Combine(BibleStudy.Core.AppPaths.Root, "glassdiag.log"), line + Environment.NewLine); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        };
        timer.Start();
    }

    /// <summary>What a person does with the bar of reading aloud: faster, slower, normal again, stop. One line for each step.</summary>
    async Task TestSpeakBarAsync()
    {
        static void Click(Button b) => b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(4000);
        var ok = _speechMode;
        foreach (var (name, button) in new[] { ("faster", AudioFasterBtn), ("slower", AudioSlowerBtn), ("normal", AudioSpeedBtn) })
        {
            Click(button);
            await Task.Delay(3000);   // (half a second until the voice begins again, and time for a late report of the old one)
            // a busy simulator stops the old voice only after seconds, and the new one begins after that: it gets up to 15 s more, but it has to come and stay
            var late = 0;
            for (; late < 15000 && !VoiceSounds(); late += 500) await Task.Delay(500);
            if (late > 0) await Task.Delay(1500);
            Console.WriteLine($"[bartest] {name}: bar {AudioBar.IsVisible}, reading {_speechMode}, voice {VoiceSounds()}, waited {late} ms more");
            ok &= AudioBar.IsVisible && _speechMode && VoiceSounds();
        }
        Click(AudioCloseBtn);
        await Task.Delay(1500);
        Console.WriteLine($"[bartest] stop: bar {AudioBar.IsVisible}, reading {_speechMode}, voice {VoiceSounds()}");
        ok &= !AudioBar.IsVisible && !_speechMode && !VoiceSounds();
        Console.WriteLine($"[bartest] {(ok ? "PASSED" : "FAILED")}");
    }

    bool VoiceSounds() =>
#if IOS
        _speech?.Sounding == true;
#else
        _speech?.State == System.Speech.Synthesis.SynthesizerState.Speaking;
#endif

    /// <summary>Each place as a person enters it (down from above, every station, once more from above), with a line for each step: the last line before a crash names the place.</summary>
    async Task WalkRoomsAsync()
    {
        try
        {
            // the way a person comes: the start page first
            ShowHome(); await Task.Delay(4000);
            await ShowWonderAsync(Wonder.Rooms); await Task.Delay(2000);
            var rooms = WonderPane.Rooms; var only = Environment.GetEnvironmentVariable("BIBLESTUDY_ROOM");
            foreach (var place in BibleStudy.Core.Rooms.RoomInfo.Load().Where(p => string.IsNullOrEmpty(only) || p.Id == only))
            {
                Console.WriteLine($"[rooms] {place.Id}: build");
                await rooms.EnterAsync(place);
                Console.WriteLine($"[rooms] {place.Id}: {(rooms.Canvas.Shown is null ? "NOT BUILT" : "built")}, {Environment.WorkingSet >> 20} MB");
                await Task.Delay(5000);
                for (var i = 0; i < rooms.Canvas.StationCount; i++) { rooms.Canvas.GoTo(i); await Task.Delay(1500); Console.WriteLine($"[rooms] {place.Id}: station {i}"); }
                rooms.Canvas.SeeFromAbove(true); await Task.Delay(3000);
                Console.WriteLine($"[rooms] {place.Id}: done");
                rooms.Choose();
            }
            Console.WriteLine("[rooms] all done");
        }
        catch (Exception ex) { Console.WriteLine("[rooms] FAILED " + ex); }
    }
}
