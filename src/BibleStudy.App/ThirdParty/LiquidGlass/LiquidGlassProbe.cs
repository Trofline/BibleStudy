using System;
using System.Diagnostics;
using System.Threading;

namespace LiquidGlassAvaloniaUI
{
    /// <summary>
    /// BibleStudy (frame probe): how long the render thread spends on each part of the glass (CPU side), and, for measuring only,
    /// BIBLESTUDY_GLASSOFF=shadow,highlight,blur,lens leaves parts out (that changes the look; never set it otherwise).
    /// </summary>
    internal static class LiquidGlassProbe
    {
        public static double LensMs, HighlightMs, ShadowMs;
        public static int Lens, Highlight, Shadow;
        private static readonly string s_off = Environment.GetEnvironmentVariable("BIBLESTUDY_GLASSOFF") ?? "";

        public static bool Off(string part) => s_off.Length > 0 && s_off.Contains(part, StringComparison.OrdinalIgnoreCase);

        public static void Add(ref double ms, ref int count, long start)
        {
            double d = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            lock (s_lock) { ms += d; count++; }
        }

        private static readonly object s_lock = new();

        public static void Reset() { LiquidGlassLayerCache.Hits = LiquidGlassLayerCache.Misses = 0; lock (s_lock) { LensMs = HighlightMs = ShadowMs = 0; Lens = Highlight = Shadow = 0; } }

        public static string Report()
        {
            lock (s_lock)
                return $"cache hits {LiquidGlassLayerCache.Hits}, misses {LiquidGlassLayerCache.Misses}; render thread: lens {Lens}x {LensMs / Math.Max(1, Lens):F3} ms, highlight {Highlight}x {HighlightMs / Math.Max(1, Highlight):F3} ms, shadow {Shadow}x {ShadowMs / Math.Max(1, Shadow):F3} ms";
        }
    }
}
