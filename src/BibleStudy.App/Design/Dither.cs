using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// Soft gradients over a large area without steps: a wash that changes by only a few shades over a thousand pixels shows as bands with
/// 8 bits per channel (Elias saw lines in the ground of the settings). The gradient is drawn once into a picture of the control's size with
/// a little noise (dithering), which the eye averages into a smooth run, and drawn again when the size changes (after the resize settles).
/// Until then, and when the picture cannot be made, the plain gradient shows.
/// </summary>
static class Dither
{
    sealed class State
    {
        public LinearGradientBrush? Gradient;
        public Action<IBrush>? Set;
        public IDisposable? Wait;
        public Size Made;
    }

    static readonly ConditionalWeakTable<Control, State> States = new();

    /// <summary>Gives <paramref name="target"/> the gradient through <paramref name="set"/>, then the smooth picture of it.</summary>
    public static void Ground(Control target, LinearGradientBrush gradient, Action<IBrush> set)
    {
        var first = !States.TryGetValue(target, out var s);
        s ??= States.GetValue(target, _ => new State());
        s.Gradient = gradient; s.Set = set; s.Made = default;
        set(gradient);
        // in the backdrop of the glass the plain gradient (the picture cost most of each capture while text scrolled under the glass)
        LiquidGlassAvaloniaUI.LiquidGlassBackdrop.SetCaptureGround(target, gradient);
        if (first) target.SizeChanged += (_, _) => Later(target, s);
        Later(target, s, 0);
    }

    /// <summary>Stops making pictures for the control (the gradient is gone).</summary>
    public static void Stop(Control target)
    {
        if (States.TryGetValue(target, out var s)) { s.Gradient = null; s.Set = null; s.Wait?.Dispose(); }
        target.ClearValue(LiquidGlassAvaloniaUI.LiquidGlassBackdrop.CaptureGroundProperty);
    }

    static void Later(Control target, State s, int ms = 160)
    {
        if (s.Gradient is null) return;
        s.Wait?.Dispose();
        s.Wait = DispatcherTimer.RunOnce(() => Make(target, s), TimeSpan.FromMilliseconds(Math.Max(1, ms)), DispatcherPriority.Background);
    }

    static void Make(Control target, State s)
    {
        if (s.Gradient is not { } g || s.Set is not { } set) return;
        var size = target.Bounds.Size;
        if (size.Width < 2 || size.Height < 2 || size == s.Made) return;
        var scale = TopLevel.GetTopLevel(target)?.RenderScaling ?? 1;
        var w = (int)Math.Ceiling(size.Width * scale); var h = (int)Math.Ceiling(size.Height * scale);
        if ((long)w * h > 16_000_000) return;
        try
        {
            var bmp = Raster(g, w, h, scale);
            s.Made = size;
            set(new ImageBrush(bmp) { Stretch = Stretch.Fill });
        }
        catch (Exception ex) { ErrorLog.Write(ex); }
    }

    /// <summary>The linear gradient (relative start and end) as a picture of w × h pixels, with noise of about one shade.</summary>
    static WriteableBitmap Raster(LinearGradientBrush g, int w, int h, double scale)
    {
        var stops = g.GradientStops.OrderBy(x => x.Offset).ToArray();
        var sx = g.StartPoint.Point.X * w; var sy = g.StartPoint.Point.Y * h;
        var ex = g.EndPoint.Point.X * w; var ey = g.EndPoint.Point.Y * h;
        var dx = ex - sx; var dy = ey - sy; var len2 = Math.Max(1e-6, dx * dx + dy * dy);
        // the colors of the run, in fine steps (premultiplied, as the picture is stored)
        const int N = 1024;
        var lut = new float[N * 4];
        for (var i = 0; i < N; i++)
        {
            var (ca, cr, cg, cb) = At(stops, i / (double)(N - 1));
            var a = (float)(ca / 255);
            lut[i * 4] = (float)cb * a; lut[i * 4 + 1] = (float)cg * a; lut[i * 4 + 2] = (float)cr * a; lut[i * 4 + 3] = (float)ca;
        }
        var bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96 * scale, 96 * scale), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = bmp.Lock();
        var rng = new Random(7);
        var row = new byte[w * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var t = ((x - sx) * dx + (y - sy) * dy) / len2;
                var k = (int)(Math.Clamp(t, 0, 1) * (N - 1)) * 4;
                // triangular noise of ±1 shade: no pattern, no visible grain, the steps dissolve
                var n = (float)(rng.NextDouble() - rng.NextDouble());
                var p = x * 4;
                var a = lut[k + 3];
                row[p] = Clamp(lut[k] + n, a); row[p + 1] = Clamp(lut[k + 1] + n, a); row[p + 2] = Clamp(lut[k + 2] + n, a);
                row[p + 3] = (byte)MathF.Round(a);
            }
            System.Runtime.InteropServices.Marshal.Copy(row, 0, fb.Address + y * fb.RowBytes, row.Length);
        }
        return bmp;
    }

    static byte Clamp(float v, float max) => (byte)Math.Clamp(MathF.Round(v), 0, MathF.Round(max));

    /// <summary>The color at t, in fractions of a shade (not rounded: the noise decides the rounding).</summary>
    static (double A, double R, double G, double B) At(GradientStop[] stops, double t)
    {
        static (double, double, double, double) Of(Color c) => (c.A, c.R, c.G, c.B);
        if (stops.Length == 0) return (0, 0, 0, 0);
        if (t <= stops[0].Offset) return Of(stops[0].Color);
        for (var i = 1; i < stops.Length; i++)
        {
            if (t > stops[i].Offset) continue;
            var a = stops[i - 1].Color; var b = stops[i].Color;
            var f = (t - stops[i - 1].Offset) / Math.Max(1e-9, stops[i].Offset - stops[i - 1].Offset);
            return (a.A + (b.A - a.A) * f, a.R + (b.R - a.R) * f, a.G + (b.G - a.G) * f, a.B + (b.B - a.B) * f);
        }
        return Of(stops[^1].Color);
    }
}
