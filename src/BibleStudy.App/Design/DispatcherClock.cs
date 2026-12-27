using System.Reflection;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// Puts the UI dispatcher on the same clock as the platform's own dispatcher (Android, iOS, Linux, macOS).
/// <para>
/// Avalonia creates the platform dispatcher (with a stopwatch of its own) before the <see cref="Dispatcher.UIThread"/> object, which starts a
/// second stopwatch a few milliseconds later and keeps it. The dispatcher works out when a timer is due by its own clock, the platform waits
/// by the other one, so the platform always woke a few milliseconds too early. The dispatcher saw "not yet", asked again for a wake-up
/// "now", and so on until the time had come: thousands of empty wake-ups a second, for every tick of every timer (the clock, the bars,
/// autosave). On the Android emulator that kept about 30 % of a core busy the whole time, also in the background, and drained the battery.
/// On Linux it was the same: thousands of empty wake-ups a second. Windows is left as it is.
/// </para>
/// </summary>
static class DispatcherClock
{
    public static void Align()
    {
        if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("BIBLESTUDY_ALIGNCLOCK") is not ("1" or "force")) return;
        if (Environment.GetEnvironmentVariable("BIBLESTUDY_ALIGNCLOCK") == "0") return;   // to compare
        try
        {
            const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
            var disp = Dispatcher.UIThread;
            var clock = typeof(Dispatcher).GetField("_timeProvider", F);
            var impl = typeof(Dispatcher).GetField("_impl", F)?.GetValue(disp);
            var get = impl?.GetType().GetInterface("Avalonia.Threading.IDispatcherImpl")?.GetProperty("Now", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetGetMethod(true);
            if (impl is null || get is null || clock is null || (impl.GetType().Name == "ManagedDispatcherImpl" && Environment.GetEnvironmentVariable("BIBLESTUDY_ALIGNCLOCK") != "force"))
            {
                Console.WriteLine("[clock] not aligned: Avalonia's dispatcher has changed");
                return;
            }
            var now = (Func<long>)get.CreateDelegate(typeof(Func<long>), impl);
            disp.VerifyAccess();
            var before = ((Func<long>?)clock.GetValue(disp))?.Invoke();
            clock.SetValue(disp, now);
            Console.WriteLine($"[clock] aligned: dispatcher {before} ms, platform {now()} ms");
            // timers already waiting are counted again by the shared clock
            typeof(Dispatcher).GetMethod("RescheduleTimers", F)?.Invoke(disp, null);
        }
        catch (Exception e) { Console.WriteLine("[clock] not aligned: " + e.Message); }
    }
}
