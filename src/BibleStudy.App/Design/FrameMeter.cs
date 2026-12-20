using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// A small display in the corner that shows how smoothly the app really draws (settings: "Bildrate anzeigen"), for checking a phone with a
/// fast screen (a Galaxy S24 Ultra at 120 Hz) without a computer. While it is on, the app draws a frame at every refresh of the screen (a tiny
/// dot changes), so the numbers say what the device manages, not only what happened to move:
/// <list type="bullet">
/// <item>the rate the screen runs at now (Android tells it; elsewhere it is estimated from the frames) and the frames drawn per second,</item>
/// <item>frames missed in the last two seconds (a refresh without a new frame: that is a stutter) and the longest gap,</item>
/// <item>the longest UI-thread work of one frame, garbage collections, and what the glass backdrop costs per capture.</item>
/// </list>
/// Not saved: it is off again at the next start. The same line goes to the console every two seconds ([fps], logcat on Android).
/// </summary>
static class FrameMeter
{
    /// <summary>The refresh rate of the screen right now (Android: Display.RefreshRate); null where the platform does not say.</summary>
    public static Func<double?>? PlatformRefreshHz { get; set; }

    static TopLevel? _top;
    static Border? _pill;
    static TextBlock? _text;
    static Ellipse? _dot;
    static int _run;
    static readonly List<double> Gaps = [];      // ms between frames, last report period
    static readonly List<double> Work = [];      // ms of UI-thread work per frame
    static TimeSpan? _last;
    static readonly Stopwatch Since = new();
    static int _g0, _g1, _g2, _captures;
    static double _captureMs;
    static int _missed2s;
    static readonly Queue<(long At, int Missed)> Window = new();

    public static bool On => _pill is not null;

    public static void Set(TopLevel top, bool on)
    {
        if (on == On && top == _top) return;
        Stop();
        if (!on) return;
        if (OverlayLayer.GetOverlayLayer(top) is not { } layer) return;
        _top = top;
        _text = new TextBlock { FontSize = 11, Foreground = Brushes.White, FontFamily = new FontFamily("monospace"), LineHeight = 14 };
        _dot = new Ellipse { Width = 2, Height = 2, Fill = Brushes.White, Opacity = 0.5, VerticalAlignment = VerticalAlignment.Top };
        _pill = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xC8, 0x10, 0x10, 0x14)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 5),
            IsHitTestVisible = false,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _dot, _text } },
        };
        Place();
        layer.Children.Add(_pill);
        // the app left with the back key (Android makes a new view when it comes back): the meter goes with the old one; the
        // settings switch shows it again on the new one (MainWindow)
        var pill = _pill;
        pill.DetachedFromVisualTree += (_, _) => { if (ReferenceEquals(_pill, pill)) Stop(later: true); };
        _last = null; Gaps.Clear(); Work.Clear(); Window.Clear(); _missed2s = 0;
        Reset();
        var run = ++_run;
        void Frame(TimeSpan frame)
        {
            if (run != _run || _top is null) return;
            var now = FrameClock.Phone(frame);
            if (_last is { } l && (now - l).TotalMilliseconds < 500) Gaps.Add((now - l).TotalMilliseconds);   // (a pause of the app, not a stutter)
            _last = now;
            // the UI thread's work of this frame: from here until the jobs of the render pass are done
            var start = Stopwatch.GetTimestamp();
            Dispatcher.UIThread.Post(() => Work.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds), DispatcherPriority.Render);
            if (_dot is not null) _dot.Opacity = _dot.Opacity > 0.5 ? 0.5 : 0.51;   // a change in every frame keeps the frames coming
            if (Since.Elapsed.TotalMilliseconds >= 500) Show();
            _top.RequestAnimationFrame(Frame);
        }
        top.RequestAnimationFrame(Frame);
    }

    /// <summary>
    /// On the right, a quarter down: not over the bars (their buttons and title, and a change under the glass would make it capture anew).
    /// Placed again at every update: a view made anew (Android, after the back key) has no size yet when the meter comes back.
    /// </summary>
    static void Place()
    {
        if (_pill is null || _top is null) return;
        Canvas.SetRight(_pill, 8);
        Canvas.SetTop(_pill, Math.Max((_top.InsetsManager?.SafeAreaPadding.Top ?? 0) + 6, _top.ClientSize.Height * 0.25));
    }

    static void Stop(bool later = false)
    {
        _run++;
        // later: the layer is being taken out of the window right now; removing a child of it in the middle of that throws
        // "Index was out of range" (issue #170), so the pill is taken off once that is done
        if (_pill?.Parent is Panel p) { var pill = _pill; if (later) Dispatcher.UIThread.Post(() => p.Children.Remove(pill)); else p.Children.Remove(pill); }
        _pill = null; _text = null; _dot = null; _top = null;
    }

    static void Reset()
    {
        Since.Restart();
        _g0 = GC.CollectionCount(0); _g1 = GC.CollectionCount(1); _g2 = GC.CollectionCount(2);
        _captures = LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures;
        _captureMs = LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptureMs;
    }

    static int _lines;

    static void Show()
    {
        if (_text is null || _top is null) return;
        Place();
        var secs = Since.Elapsed.TotalSeconds;
        var sorted = Gaps.OrderBy(g => g).ToList();
        // the refresh: as the platform says, else the shortest steady gap between frames
        var hz = PlatformRefreshHz?.Invoke() ?? (sorted.Count > 4 ? 1000 / sorted[sorted.Count / 10] : 0);
        var period = hz > 0 ? 1000 / hz : 0;
        var missed = period > 0 ? Gaps.Sum(g => Math.Max(0, (int)Math.Round(g / period) - 1)) : 0;
        var now = Environment.TickCount64;
        Window.Enqueue((now, missed)); _missed2s += missed;
        while (Window.Count > 0 && now - Window.Peek().At > 2000) _missed2s -= Window.Dequeue().Missed;
        var fps = Gaps.Count / secs;
        var longest = sorted.Count > 0 ? sorted[^1] : 0;
        var work = Work.Count > 0 ? Work.Max() : 0;
        var caps = LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptures - _captures;
        var capMs = caps > 0 ? (LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.ProbeCaptureMs - _captureMs) / caps : 0;
        var glassScale = LiquidGlassAvaloniaUI.LiquidGlassBackdropProvider.CurrentCaptureScaling(_top);
        var lines = new List<string>
        {
            L("Bildschirm {0:0} Hz · {1:0} Bilder/s", hz, fps),
            L("verpasst {0} (2 s) · längste Lücke {1:0} ms", _missed2s, longest),
            L("UI-Arbeit max {0:0.0} ms · GC {1}/{2}/{3}", work, GC.CollectionCount(0) - _g0, GC.CollectionCount(1) - _g1, GC.CollectionCount(2) - _g2),
        };
        if (caps > 0 && glassScale > 0 && capMs > 0.05) lines.Add(L("Glas {0:0.0} ms je Aufnahme · {1:0.0} px/pt", capMs, glassScale));
        _text.Text = string.Join("\n", lines);
        if (++_lines % 4 == 0) Console.WriteLine("[fps] " + string.Join(" | ", lines));
        Gaps.Clear(); Work.Clear();
        Reset();
    }
}
