using System.Runtime.CompilerServices;
using Android.App;
using Android.Graphics;
using Android.Views;

namespace BibleStudy.Droid;

/// <summary>
/// Asks Android to show the app at the full refresh rate of the screen (120 Hz on a Galaxy S24 Ultra) while it moves.
/// <para>
/// Avalonia draws the whole app into one SurfaceView and never says what frame rate it wants. Android then guesses it from how often new
/// frames arrive, and Samsung's adaptive mode settles on 60 or 90 Hz for such a surface, changing back and forth while one scrolls: a tester saw
/// "between 60 and 90, uneven". Here the surface votes for the highest rate of the current display mode (Surface.setFrameRate, Android 11+),
/// the way games do. The vote only counts while the app actually sends frames: a still page lets the screen go down as before, so it costs
/// no battery while one reads. The rate only changes where that is seamless (no blank flash). BIBLESTUDY_HIGHHZ=0 turns it off (to compare).
/// </para>
/// </summary>
static class HighRefreshRate
{
    static readonly ConditionalWeakTable<SurfaceView, Vote> Hooked = new();
    static readonly bool Off = Environment.GetEnvironmentVariable("BIBLESTUDY_HIGHHZ") == "0";

    /// <summary>Finds the app's drawing surfaces (Avalonia makes them while the activity starts) and lets each vote whenever it is made anew.</summary>
    public static void Apply(Activity activity)
    {
        if (Off || !OperatingSystem.IsAndroidVersionAtLeast(30)) return;
        var root = activity.Window?.DecorView;
        root?.Post(() =>
        {
            try { Hook(activity, root); }
            catch (Exception e) { Console.WriteLine("[hz] " + e.Message); }
        });
    }

    static void Hook(Activity activity, View v)
    {
        if (v is SurfaceView sv)
        {
            if (Hooked.TryGetValue(sv, out _) || sv.Holder is not { } holder) return;
            var vote = new Vote(activity);
            Hooked.Add(sv, vote);
            holder.AddCallback(vote);
            if (holder.Surface is { IsValid: true } s) vote.Cast(s);   // already made: vote now
            return;
        }
        if (v is ViewGroup g)
            for (var i = 0; i < g.ChildCount; i++)
                if (g.GetChildAt(i) is { } child) Hook(activity, child);
    }

    /// <summary>
    /// Glides are timed by the refreshes of the screen: Avalonia's render timer (Avalonia.Android.ChoreographerTimer) keeps the frame time
    /// the Choreographer gave it for the last refresh (_lastTime, nanoseconds). Best effort: when Avalonia changes, glides use Avalonia's time.
    /// </summary>
    public static void UseDisplayClock()
    {
        if (BibleStudy.App.FrameClock.PlatformVsync is not null) return;
        try
        {
            const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var timer = typeof(Avalonia.Android.AvaloniaView).Assembly.GetType("Avalonia.Android.AndroidPlatform")
                ?.GetProperty("Timer", Any | System.Reflection.BindingFlags.Static)?.GetValue(null);
            var last = timer?.GetType().GetField("_lastTime", Any | System.Reflection.BindingFlags.Instance);
            if (timer is null || last is null || last.FieldType != typeof(long)) { Console.WriteLine("[hz] no display clock: Avalonia has changed"); return; }
            BibleStudy.App.FrameMeter.PlatformRefreshHz ??= () =>
            {
                var dm = global::Android.App.Application.Context.GetSystemService(global::Android.Content.Context.DisplayService) as global::Android.Hardware.Display.DisplayManager;
                return dm?.GetDisplay(0)?.RefreshRate;
            };
            BibleStudy.App.FrameClock.PlatformVsync = () => last.GetValue(timer) is long ns and > 0 ? TimeSpan.FromTicks(ns / 100) : null;
        }
        catch (Exception e) { Console.WriteLine("[hz] no display clock: " + e.Message); }
    }

    /// <summary>The highest refresh rate of the screen at its current resolution (switching resolution would blank the screen).</summary>
    static float MaxRate(Activity activity)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30)) return 0;
        var d = activity.Display;
        var now = d?.GetMode();
        if (d is null || now is null) return 0;
        var best = now.RefreshRate;
        foreach (var m in d.GetSupportedModes() ?? [])
            if (m.PhysicalWidth == now.PhysicalWidth && m.PhysicalHeight == now.PhysicalHeight && m.RefreshRate > best) best = m.RefreshRate;
        return best;
    }

    sealed class Vote(Activity activity) : Java.Lang.Object, ISurfaceHolderCallback
    {
        public void Cast(Surface surface)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(30)) return;
            try
            {
                var hz = MaxRate(activity);
                if (hz <= 61) return;   // a 60 Hz screen: nothing to ask for
                if (OperatingSystem.IsAndroidVersionAtLeast(31))
                    surface.SetFrameRate(hz, (int)SurfaceFrameRateCompatibility.Default, (int)SurfaceChangeFrameRate.OnlyIfSeamless);
                else
                    surface.SetFrameRate(hz, (int)SurfaceFrameRateCompatibility.Default);
                Console.WriteLine($"[hz] surface asks for {hz:0} Hz");
            }
            catch (Exception e) { Console.WriteLine("[hz] " + e.Message); }
        }

        public void SurfaceCreated(ISurfaceHolder holder) { if (holder.Surface is { IsValid: true } s) Cast(s); }
        public void SurfaceChanged(ISurfaceHolder holder, Format format, int width, int height) { if (holder.Surface is { IsValid: true } s) Cast(s); }
        public void SurfaceDestroyed(ISurfaceHolder holder) { }
    }
}
