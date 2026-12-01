using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// Measures how many frames per second the window really draws while the reader scrolls (for tuning to fast monitors).
/// Only with BIBLESTUDY_FPSLOG=&lt;file&gt;: a few seconds after the start the reader scrolls down and up by itself for 4 s, one step per frame,
/// and the frame times go to that file (average rate, slow frames, how long each frame took on the UI thread).
/// </summary>
static class FrameProbe
{
    public static void Start(TopLevel top, ScrollViewer reader)
    {
        var file = Environment.GetEnvironmentVariable("BIBLESTUDY_FPSLOG");
        if (string.IsNullOrEmpty(file)) return;
        DispatcherTimer.RunOnce(() =>
        {
            var times = new List<double>(); var work = new List<double>();
            TimeSpan? first = null; var dir = 1;
            void Frame(TimeSpan now)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                first ??= now;
                times.Add(now.TotalMilliseconds);
                var max = reader.Extent.Height - reader.Viewport.Height;
                var y = reader.Offset.Y + dir * 4;
                if (y >= max || y <= 0) dir = -dir;
                reader.Offset = new Vector(reader.Offset.X, Math.Clamp(y, 0, Math.Max(0, max)));
                Dispatcher.UIThread.Post(() => work.Add(sw.Elapsed.TotalMilliseconds), DispatcherPriority.Render);
                if ((now - first.Value).TotalSeconds < 4) { top.RequestAnimationFrame(Frame); return; }
                var d = times.Zip(times.Skip(1), (a, b) => b - a).OrderBy(x => x).ToList();
                var lines = new List<string>
                {
                    $"frames {times.Count} in {(times[^1] - times[0]) / 1000:F2} s = {(times.Count - 1) * 1000 / (times[^1] - times[0]):F1} Hz",
                    $"interval ms: median {d[d.Count / 2]:F2}, p90 {d[(int)(d.Count * 0.9)]:F2}, p99 {d[(int)(d.Count * 0.99)]:F2}, max {d[^1]:F2}",
                    $"ui work ms: median {work.OrderBy(x => x).ElementAtOrDefault(work.Count / 2):F2}, max {(work.Count > 0 ? work.Max() : 0):F2}",
                    $"glass {Environment.GetEnvironmentVariable("BIBLESTUDY_GLASS")} cap {Environment.GetEnvironmentVariable("BIBLESTUDY_GLASSCAP")}, composition {Environment.GetEnvironmentVariable("BIBLESTUDY_COMPOSITION")}, render {Environment.GetEnvironmentVariable("BIBLESTUDY_RENDER")}",
                };
                File.WriteAllLines(file, lines);
            }
            top.RequestAnimationFrame(Frame);
        }, TimeSpan.FromSeconds(8));
    }
}
