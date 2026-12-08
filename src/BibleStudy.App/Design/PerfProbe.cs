using System.Collections;
using System.Diagnostics;
using System.Reflection;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// Shows what keeps the UI thread busy while nobody touches the app (for finding battery drain on phones). Only with BIBLESTUDY_PERFLOG=1
/// (on Android: <c>adb shell setprop debug.mono.env BIBLESTUDY_PERFLOG=1</c>, debug build). Every 2 seconds one line goes to the console
/// (logcat on Android): how many frames the render loop ran, how often the dispatcher woke up (jobs, timers, idle work), how many
/// milliseconds the UI thread spent there, and which jobs and timers ran most often.
/// </summary>
static class PerfProbe
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
    static readonly Dictionary<string, int> Jobs = new();
    static readonly Dictionary<string, int> Ticks = new();
    static readonly HashSet<DispatcherTimer> Hooked = new(ReferenceEqualityComparer.Instance);
    static int _frames, _signals, _timers, _idle;
    static double _busyMs;
    static readonly Stopwatch Clock = Stopwatch.StartNew();

    public static void Start()
    {
        if (Environment.GetEnvironmentVariable("BIBLESTUDY_PERFLOG") is not { Length: > 0 }) return;
        try { Install(); }
        catch (Exception e) { Console.WriteLine("[perf] could not start: " + e.Message); }
    }

    static void Install()
    {
        var disp = Dispatcher.UIThread;
        var impl = typeof(Dispatcher).GetField("_impl", All)?.GetValue(disp) ?? throw new InvalidOperationException("no dispatcher impl");
        Wrap(impl, "Signaled", () => { _signals++; Peek(disp); });
        Wrap(impl, "Timer", () => _timers++);
        Wrap(impl, "ReadyForBackgroundProcessing", () => { _idle++; Peek(disp); });

        // the render loop: one tick per frame while anything animates or changes
        var locator = Type.GetType("Avalonia.AvaloniaLocator, Avalonia.Base")?.GetProperty("Current", All)?.GetValue(null);
        var loop = locator?.GetType().GetMethod("GetService", All, [typeof(Type)])?.Invoke(locator, [typeof(Avalonia.Rendering.IRenderLoop)]);
        if (loop?.GetType().GetField("_tick", All) is { } tf && tf.GetValue(loop) is Action<TimeSpan> tick)
            tf.SetValue(loop, new Action<TimeSpan>(t => { Interlocked.Increment(ref _frames); tick(t); }));
        else Console.WriteLine("[perf] render loop not found: " + loop?.GetType().FullName);

        var timers = typeof(Dispatcher).GetField("_timers", All);
        var report = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        report.Tick += (_, _) =>
        {
            if (timers?.GetValue(disp) is IEnumerable list) foreach (var t in list.OfType<DispatcherTimer>().ToList()) Hook(t);
            var jobs = string.Join(", ", Jobs.OrderByDescending(k => k.Value).Take(6).Select(k => $"{k.Key}×{k.Value}"));
            var ticks = string.Join(", ", Ticks.OrderByDescending(k => k.Value).Take(6).Select(k => $"{k.Key}×{k.Value}"));
            Console.WriteLine($"[perf] frames {Interlocked.Exchange(ref _frames, 0)}{Hz()} wake {_signals}/{_timers}/{_idle} busy {_busyMs:0}ms | jobs {jobs} | timers {ticks}");
            _signals = _timers = _idle = 0; _busyMs = 0; Jobs.Clear(); Ticks.Clear();
        };
        report.Start();
        Console.WriteLine("[perf] on");
    }

    /// <summary>The refresh rate the screen runs at right now (Android: whether the app gets 120 Hz while it moves).</summary>
    static string Hz()
    {
#if ANDROID
        try
        {
            var dm = Android.App.Application.Context.GetSystemService(Android.Content.Context.DisplayService) as Android.Hardware.Display.DisplayManager;
            return dm?.GetDisplay(0) is { } d ? $" screen {d.RefreshRate:0} Hz" : "";
        }
        catch { return ""; }
#else
        return "";
#endif
    }

    /// <summary>Puts a counter (and a stopwatch) in front of an event of the platform's dispatcher.</summary>
    static void Wrap(object impl, string name, Action before)
    {
        var f = impl.GetType().GetField(name, All);
        if (f?.GetValue(impl) is not Action inner) { Console.WriteLine("[perf] no event " + name); return; }
        f.SetValue(impl, new Action(() =>
        {
            before();
            var t0 = Clock.Elapsed.TotalMilliseconds;
            try { inner(); }
            finally { _busyMs += Clock.Elapsed.TotalMilliseconds - t0; }
        }));
    }

    /// <summary>The jobs waiting when the dispatcher wakes: where they come from.</summary>
    static void Peek(Dispatcher disp)
    {
        try
        {
            var queue = typeof(Dispatcher).GetField("_queue", All)?.GetValue(disp);
            var op = queue?.GetType().GetMethod("Peek", All)?.Invoke(queue, null);
            for (var n = 0; op is not null && n < 8; n++)
            {
                var cb = op.GetType().GetField("Callback", All)?.GetValue(op) as Delegate;
                var key = cb is null ? op.GetType().Name : Name(cb);
                Jobs[key] = Jobs.GetValueOrDefault(key) + 1;
                op = op.GetType().GetProperty("SequentialNext", All)?.GetValue(op);
            }
        }
        catch { }
    }

    static void Hook(DispatcherTimer t)
    {
        if (!Hooked.Add(t)) return;
        var ev = typeof(DispatcherTimer).GetField("Tick", All)?.GetValue(t) as Delegate;
        var key = (ev is null ? "?" : string.Join("+", ev.GetInvocationList().Select(Name))) + $"@{t.Interval.TotalMilliseconds:0}";
        t.Tick += (_, _) => Ticks[key] = Ticks.GetValueOrDefault(key) + 1;
    }

    static string Name(Delegate d)
    {
        var m = d.Method;
        var type = m.DeclaringType;
        while (type?.DeclaringType is not null && type.Name.StartsWith('<')) type = type.DeclaringType;
        return $"{type?.Name}.{m.Name}";
    }
}
