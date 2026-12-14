using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// Measures how smoothly the window really scrolls (for tuning to fast monitors). Only with BIBLESTUDY_FPSLOG=&lt;file&gt;: a few seconds after
/// the start the reader scrolls down and up by itself, first one step per frame (how many frames are drawn), then with turns of the mouse wheel
/// as a hand makes them (the glide of <see cref="SmoothScroll"/>, once timed by the drawing and once by the refreshes of the screen), then the
/// same in the side panel when it scrolls. The results go to that file: frames per second, frames per refresh of the screen, and how even the
/// steps are that the screen shows (the size of each step against the one before; 0 % is perfectly even).
/// </summary>
static class FrameProbe
{
    public static void Start(TopLevel top, ScrollViewer reader, Func<Task>? longChapter = null, Func<Task>? back = null, Action<bool>? panel = null, Func<bool>? panelOpen = null)
    {
        var file = Environment.GetEnvironmentVariable("BIBLESTUDY_FPSLOG");
        if (string.IsNullOrEmpty(file)) return;
        var lines = new List<string>
        {
            $"glass {Environment.GetEnvironmentVariable("BIBLESTUDY_GLASS")} off {Environment.GetEnvironmentVariable("BIBLESTUDY_GLASSOFF")} all {Environment.GetEnvironmentVariable("BIBLESTUDY_GLASSALL")} cap {Environment.GetEnvironmentVariable("BIBLESTUDY_GLASSCAP")}, composition {Environment.GetEnvironmentVariable("BIBLESTUDY_COMPOSITION")}, render {Environment.GetEnvironmentVariable("BIBLESTUDY_RENDER")}, scale {top.RenderScaling}, graphics {Graphics()}",
        };
        void Save() { try { File.WriteAllLines(file, lines); } catch { } }
        void Finish() { Save(); if (back is not null) _ = back(); }
        void End() { Save(); if (panel is null) { Finish(); return; } Slide(reader, panel, panelOpen?.Invoke() ?? true, lines, Finish); }
        // a long chapter first (a short one has nothing to scroll)
        if (longChapter is not null) DispatcherTimer.RunOnce(() => _ = longChapter(), TimeSpan.FromSeconds(5));
        DispatcherTimer.RunOnce(() => Steps(top, reader, lines, () =>
        {
            Save();
            Wheel(top, reader, "reader", false, lines, () =>
            {
                Save();
                Wheel(top, reader, "reader", true, lines, () =>
                {
                    Save();
                    var side = top.GetVisualDescendants().OfType<ScrollViewer>()
                        .FirstOrDefault(s => s.IsEffectivelyVisible && s.Extent.Height - s.Viewport.Height > 400
                            && s.GetVisualAncestors().OfType<Control>().Any(a => a.Name == "SidePanel"));
                    void Side()
                    {
                        Save();
                        if (side is null) { lines.Add("side panel: nothing to scroll"); End(); return; }
                        Wheel(top, side, "side panel", true, lines, End);
                    }
                    Long(top, reader, lines, Side);
                });
            });
        }), TimeSpan.FromSeconds(8));
    }

    static string Graphics()
    {
        try
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var loc = typeof(AvaloniaLocator).GetProperty("Current", any)?.GetValue(null);
            var g = loc?.GetType().GetMethod("GetService", any, [typeof(Type)])?.Invoke(loc, [typeof(Avalonia.Platform.IPlatformGraphics)]);
            return g is null ? "none (software)" : g.GetType().FullName ?? "?";
        }
        catch (Exception e) { return "? " + e.GetType().Name; }
    }

    /// <summary>The side panel closes and opens twice (first reaction in the opposite direction): the frame intervals while it slides.</summary>
    static void Slide(Control kick, Action<bool> panel, bool wasOpen, List<string> lines, Action done)
    {
        var times = new List<double>();
        var round = 0;
        void Next()
        {
            if (round == 4) { panel(wasOpen); Report(); return; }
            var open = round % 2 == 0 ? !wasOpen : wasOpen;
            round++;
            var started = Stopwatch.GetTimestamp();
            void Frame(TimeSpan _)
            {
                times.Add(Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency);
                if (Stopwatch.GetElapsedTime(started).TotalMilliseconds < 420) { Motion.NextFrame(kick, Frame); return; }
                times.Add(double.NaN);
                DispatcherTimer.RunOnce(Next, TimeSpan.FromMilliseconds(300));
            }
            panel(open);
            Motion.NextFrame(kick, Frame);
        }
        void Report()
        {
            var d = new List<double>();
            for (var i = 1; i < times.Count; i++) if (!double.IsNaN(times[i]) && !double.IsNaN(times[i - 1])) d.Add(times[i] - times[i - 1]);
            d.Sort();
            if (d.Count == 0) { lines.Add("side slide: no frames"); done(); return; }
            var span = d.Sum();
            lines.Add($"side slide (4 slides): frames {d.Count} in {span / 1000:F2} s = {d.Count * 1000 / span:F1} Hz; interval ms median {d[d.Count / 2]:F2}, p90 {d[(int)(d.Count * 0.9)]:F2}, p99 {d[(int)(d.Count * 0.99)]:F2}, max {d[^1]:F2}");
            done();
        }
        Next();
    }

    /// <summary>One step of 4 px per frame for 4 s: how many frames the window draws.</summary>
    static void Steps(TopLevel top, ScrollViewer reader, List<string> lines, Action done)
    {
        var times = new List<double>(); var work = new List<double>();
        LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures = 0; LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptureMs = 0; LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeRedraws = 0; LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeKept = 0; LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeDrawMs = 0; LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCopyMs = 0; LiquidGlassAvaloniaUI.LiquidGlassProbe.Reset();
        TimeSpan? first = null; var dir = 1;
        void Frame(TimeSpan now)
        {
            var sw = Stopwatch.StartNew();
            first ??= now;
            times.Add(now.TotalMilliseconds);
            var max = reader.Extent.Height - reader.Viewport.Height;
            var y = reader.Offset.Y + dir * 4;
            if (y >= max || y <= 0) dir = -dir;
            reader.Offset = new Vector(reader.Offset.X, Math.Clamp(y, 0, Math.Max(0, max)));
            Dispatcher.UIThread.Post(() => work.Add(sw.Elapsed.TotalMilliseconds), DispatcherPriority.Render);
            if ((now - first.Value).TotalSeconds < 4) { Motion.NextFrame(reader, Frame); return; }
            var d = times.Zip(times.Skip(1), (a, b) => b - a).OrderBy(x => x).ToList();
            var (period, _, _) = FrameClock.Timing();
            lines.Add($"reader: extent {reader.Extent.Height:F0} px, viewport {reader.Viewport.Height:F0} px");
            lines.Add($"steps: frames {times.Count} in {(times[^1] - times[0]) / 1000:F2} s = {(times.Count - 1) * 1000 / (times[^1] - times[0]):F1} Hz, screen {(period > 0 ? Stopwatch.Frequency / (double)period : 0):F1} Hz");
            lines.Add($"  interval ms: median {d[d.Count / 2]:F2}, p90 {d[(int)(d.Count * 0.9)]:F2}, p99 {d[(int)(d.Count * 0.99)]:F2}, max {d[^1]:F2}");
            lines.Add($"  glass captures {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures}, avg {(LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptureMs / Math.Max(1, LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures)):F2} ms; glass redrawn {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeRedraws}, kept {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeKept}; {LiquidGlassAvaloniaUI.LiquidGlassProbe.Report()}");
            lines.Add($"  capture split: drawing {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeDrawMs / Math.Max(1, LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures):F2} ms, copy+hash {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCopyMs / Math.Max(1, LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures):F2} ms per capture; clip {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeClip}");
            lines.Add($"  ui work ms: median {work.OrderBy(x => x).ElementAtOrDefault(work.Count / 2):F2}, max {(work.Count > 0 ? work.Max() : 0):F2}");
            reader.Offset = new Vector(reader.Offset.X, 0);
            DispatcherTimer.RunOnce(done, TimeSpan.FromMilliseconds(500));
        }
        Motion.NextFrame(reader, Frame);
    }

    /// <summary>
    /// Ten seconds of wheel turns as a reading hand makes them (bursts down and up, with short pauses), to find short freezes: every frame
    /// that took more than two refreshes, when it came, and what the garbage collector did meanwhile.
    /// </summary>
    static void Long(TopLevel top, ScrollViewer sv, List<string> lines, Action done)
    {
        sv.Offset = new Vector(sv.Offset.X, 0);
        var frames = new List<long>();
        LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures = 0; LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptureMs = 0; LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeDrawMs = 0; LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCopyMs = 0;
        var g0 = GC.CollectionCount(0); var g1 = GC.CollectionCount(1); var g2 = GC.CollectionCount(2);
        var pause = GC.GetTotalPauseDuration(); var alloc = GC.GetTotalAllocatedBytes();
        var start = Stopwatch.GetTimestamp();
        var turns = 0;
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(60) };
        timer.Tick += (_, _) =>
        {
            turns++;
            // 25 turns down, a pause of 5, 10 up, a pause of 5 ... (net downward, so it travels through the chapter)
            var k = turns % 45;
            if (k < 25) SmoothScroll.Turn(top, sv, -1);
            else if (k is >= 30 and < 40) SmoothScroll.Turn(top, sv, 1);
        };
        var running = true;
        void Frame(TimeSpan _) { frames.Add(Stopwatch.GetTimestamp()); if (running) Motion.NextFrame(sv, Frame); }
        Motion.NextFrame(sv, Frame);
        timer.Start();
        DispatcherTimer.RunOnce(() =>
        {
            running = false; timer.Stop();
            var (period, _, _) = FrameClock.Timing();
            var refresh = period > 0 ? period * 1000.0 / Stopwatch.Frequency : 1000.0 / 60;
            double Ms(long q) => (q - start) * 1000.0 / Stopwatch.Frequency;
            var d = new List<(double At, double Len)>();
            for (var i = 1; i < frames.Count; i++) d.Add((Ms(frames[i - 1]), (frames[i] - frames[i - 1]) * 1000.0 / Stopwatch.Frequency));
            if (d.Count < 10) { lines.Add("long wheel: no frames"); done(); return; }
            var sorted = d.Select(x => x.Len).OrderBy(x => x).ToList();
            var span = d.Sum(x => x.Len);
            var hitches = d.Where(x => x.Len > Math.Max(2.5 * refresh, 8)).ToList();
            lines.Add($"long wheel (10 s): frames {d.Count} = {d.Count * 1000 / span:F1} Hz; interval ms median {sorted[sorted.Count / 2]:F2}, p90 {sorted[(int)(sorted.Count * 0.9)]:F2}, p99 {sorted[(int)(sorted.Count * 0.99)]:F2}, max {sorted[^1]:F2}");
            lines.Add($"  frames longer than {Math.Max(2.5 * refresh, 8):F1} ms: {hitches.Count}, together {hitches.Sum(h => h.Len):F0} ms; >16 ms {d.Count(x => x.Len > 16)}, >33 ms {d.Count(x => x.Len > 33)}");
            lines.Add($"  at (ms after start: length): {string.Join(", ", hitches.OrderByDescending(h => h.Len).Take(25).OrderBy(h => h.At).Select(h => $"{h.At:F0}:{h.Len:F1}"))}");
            lines.Add($"  GC during it: gen0 {GC.CollectionCount(0) - g0}, gen1 {GC.CollectionCount(1) - g1}, gen2 {GC.CollectionCount(2) - g2}, paused {(GC.GetTotalPauseDuration() - pause).TotalMilliseconds:F1} ms, allocated {(GC.GetTotalAllocatedBytes() - alloc) / 1048576.0:F1} MB; heap {GC.GetTotalMemory(false) / 1048576.0:F0} MB");
            var caps = Math.Max(1, LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures);
            lines.Add($"  glass captures {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures}, avg {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptureMs / caps:F2} ms (drawing {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeDrawMs / caps:F2}, copy+hash {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCopyMs / caps:F2}); clip {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeClip}");
            DispatcherTimer.RunOnce(done, TimeSpan.FromMilliseconds(400));
        }, TimeSpan.FromMilliseconds(10_000));
    }

    /// <summary>
    /// Wheel turns every 70 ms (down for 1.5 s, up for 1.5 s, as a quick hand), glided by <see cref="SmoothScroll"/>. For each refresh of the
    /// screen the last place set before it is what the screen shows; the steps between refreshes should grow and shrink smoothly.
    /// </summary>
    static void Wheel(TopLevel top, ScrollViewer sv, string name, bool vsync, List<string> lines, Action done)
    {
        FrameClock.On = vsync;
        sv.Offset = new Vector(sv.Offset.X, 0);
        var sets = new List<(long Qpc, double Y)>();
        var frames = new List<long>();
        LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures = 0; LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptureMs = 0; LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeRedraws = 0; LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeKept = 0; LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeDrawMs = 0; LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCopyMs = 0; LiquidGlassAvaloniaUI.LiquidGlassProbe.Reset();
        SmoothScroll.Trace = (_, y) => sets.Add((Stopwatch.GetTimestamp(), y));
        var start = Stopwatch.GetTimestamp();
        var turns = 0;
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(70) };
        timer.Tick += (_, _) =>
        {
            turns++;
            if (turns <= 42) SmoothScroll.Turn(top, sv, turns <= 21 ? -1 : 1);
            else timer.Stop();
        };
        var running = true;
        void Frame(TimeSpan _) { frames.Add(Stopwatch.GetTimestamp()); if (running) Motion.NextFrame(sv, Frame); }
        Motion.NextFrame(sv, Frame);
        timer.Start();
        DispatcherTimer.RunOnce(() =>
        {
            running = false; SmoothScroll.Trace = null; FrameClock.On = true;
            var (period, vblank, _) = FrameClock.Timing();
            var label = $"wheel {name}, glide timed by {(vsync ? "the refreshes" : "the drawing")}";
            if (period <= 0 || sets.Count < 10) { lines.Add($"{label}: {sets.Count} steps, no refresh timing"); done(); return; }
            long Slot(long q) => (long)Math.Floor((q - vblank) / (double)period);
            // frames drawn per refresh, while it moved
            var from = Slot(sets[0].Qpc); var to = Slot(sets[^1].Qpc);
            var perSlot = new Dictionary<long, int>();
            foreach (var f in frames) { var s = Slot(f); if (s >= from && s <= to) perSlot[s] = perSlot.GetValueOrDefault(s) + 1; }
            var slots = to - from + 1;
            var empty = slots - perSlot.Count;
            var many = perSlot.Values.Count(c => c >= 2);
            // what the screen shows at each refresh: the last place set before it
            var shown = new List<double>();
            var k = 0; var last = sets[0].Y;
            for (var s = from; s <= to; s++)
            {
                while (k < sets.Count && Slot(sets[k].Qpc) <= s) last = sets[k++].Y;
                shown.Add(last);
            }
            var steps = shown.Zip(shown.Skip(1), (a, b) => b - a).ToList();
            var moving = steps.Zip(steps.Skip(1), (a, b) => (a, b)).Where(p => Math.Abs(p.a) > 1 && Math.Abs(p.b) > 1).ToList();
            var uneven = moving.Count > 0 ? moving.Average(p => Math.Abs(p.b - p.a)) / moving.Average(p => Math.Abs(p.a)) * 100 : 0;
            var stalls = steps.Zip(steps.Skip(1), (a, b) => (a, b)).Count(p => Math.Abs(p.a) > 2 && Math.Abs(p.b) < 0.01);
            var jerks = moving.Count(p => Math.Abs(p.b - p.a) > 0.5 * Math.Max(Math.Abs(p.a), Math.Abs(p.b)));
            lines.Add($"{label}: {slots} refreshes, frames drawn {frames.Count}; refreshes without a new frame {empty} ({empty * 100.0 / slots:F1} %), with 2+ frames {many}");
            lines.Add($"  glass captures {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures}, avg {(LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptureMs / Math.Max(1, LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures)):F2} ms; glass redrawn {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeRedraws}, kept {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeKept}; {LiquidGlassAvaloniaUI.LiquidGlassProbe.Report()}");
            lines.Add($"  capture split: drawing {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeDrawMs / Math.Max(1, LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures):F2} ms, copy+hash {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCopyMs / Math.Max(1, LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures):F2} ms per capture; clip {LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeClip}");
            lines.Add($"  shown steps: unevenness {uneven:F1} %, standstills inside the motion {stalls}, jerks (step changes by >50 %) {jerks} of {moving.Count}, fastest {steps.Select(Math.Abs).DefaultIfEmpty().Max():F1} px");
            DispatcherTimer.RunOnce(done, TimeSpan.FromMilliseconds(400));
        }, TimeSpan.FromMilliseconds(3600));
    }
}
