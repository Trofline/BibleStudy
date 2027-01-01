using System.Diagnostics;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using BibleStudy.Core.Rooms;
using SkiaSharp;

namespace BibleStudy.App;

/// <summary>What the picture of a place shows at one moment.</summary>
readonly record struct RoomShot(Room Room, RoomEye Eye, float Time, int Lit, bool NoRoof, float Opened, bool Moving, IReadOnlyList<RoomCut>? Cuts = null, bool Plain = false);

/// <summary>The brush of a place and how long its last picture took: with it the next one is made as fine as the device can paint in time.</summary>
sealed class RoomBrush
{
    /// <summary>Where Skia itself has to paint without a graphics card (in the browser) every pixel costs time: so many are drawn at most, standing and moving.</summary>
    const int SkiaStill = 700_000, SkiaMoving = 110_000;
    /// <summary>The fewest and the most pixels (and those that still look good) of a picture the processor paints (<see cref="RoomRaster"/>).</summary>
    const float Least = 90_000, Good = 260_000; static readonly float Most = AppPlatform.IsMobile ? 1_200_000 : 3_000_000;

    public readonly RoomPainter Painter = new();
    public readonly RoomRaster? Raster = OperatingSystem.IsBrowser() ? null : new();
    public readonly Lock Gate = new();
    volatile bool _fast;
    /// <summary>The graphics card draws, and quickly: flames may move while nothing else does.</summary>
    public bool Fast => _fast;
    /// <summary>The place whose first picture is in the log: before it and after it, as a crash while drawing leaves no error behind.</summary>
    public string? Logged;
    volatile bool _noCard;
    /// <summary>The app ended while the graphics card drew this place (<see cref="RoomTrial"/>): it is drawn without it.</summary>
    public bool NoCard { get => _noCard; set => _noCard = value; }

    /// <summary>The card turned out to be slower than the processor.</summary>
    bool _slowCard;
    public bool UsesCard => !_noCard && !_slowCard;
    /// <summary>A picture to keep: as many pixels as are asked for, however long it takes.</summary>
    public bool Whole { get; set; }

    double _ms = 10, _card = -1; float _pixels = 350_000; int _count;

    /// <summary>How finely light and far things are drawn while something moves.</summary>
    public float Detail { get; private set; } = 1;
    /// <summary>How finely the graphics card paints: 1 = every pixel of the window with smooth edges; a weak card gets fewer.</summary>
    public float Sharp { get; private set; } = 1;

    /// <summary>How many pixels the processor paints: moving as many as it can in time, standing more than the window has (that makes the edges smooth).</summary>
    public float Pixels(bool moving, float window) =>
        Raster is null ? Math.Min(window, moving ? SkiaMoving : SkiaStill) : Whole ? window : moving ? Math.Min(window, _pixels) : Math.Min(window * 4, Math.Clamp(_pixels * 5, 700_000, Most));

    /// <summary>Whether this picture is waited for until the card has finished it. Else one only knows how long it took to tell the card what to do.
    /// (On a phone and in the browser it is left alone.)</summary>
    public bool Probe() => AppPlatform.IsPc && _count++ % (_card is >= 0 and < 6 && Sharp >= 1 && _count > 60 ? 64 : 8) == 4;

    /// <summary>After a picture while something moves: a slow computer gets coarser ones, and finer ones again as soon as they are ready in time.</summary>
    /// <param name="probed">The time holds the work of the card too.</param><param name="window">So many pixels would be all of them.</param>
    public void Took(double ms, bool gpu, bool probed = false, float window = float.MaxValue)
    {
        if (probed)
        {
            // the first ones hold the making of shaders
            if (_count < 12) return;
            _card = _card < 0 ? ms : _card * 0.5 + ms * 0.5;
            if (_card > 14) { if (Sharp > 0.45f) Sharp = Math.Max(0.4f, Sharp - 0.15f); else if (_card > 22) { _slowCard = true; _ms = 10; } }
            else if (_card < 6 && Sharp < 1) Sharp = Math.Min(1, Sharp + 0.05f);
            _fast = gpu && _ms < 9 && _card < 9; return;
        }
        _ms = _ms * 0.8 + ms * 0.2; _fast = gpu && _ms < 9 && _card < 9;
        if (gpu || Raster is null) { Detail = Math.Clamp(Detail + (_ms > 20 ? -0.06f : _ms < 12 ? 0.03f : 0), 0, 1); return; }
        // the processor: first fewer pixels, then coarser things, and only then a picture one sees the pixels of; back the other way round
        void Pixels(float by) { _pixels = Math.Clamp(Math.Min(_pixels, window) * by, Least, Most); _ms *= by < 1 ? 0.96 : 1.02; }
        if (_ms > 15) { if (_pixels > Good || Detail <= 0) Pixels(0.93f); else Detail = Math.Max(0, Detail - 0.06f); }
        else if (_ms < 10) { if (_pixels < Good) Pixels(1.05f); else if (Detail < 1) Detail = Math.Min(1, Detail + 0.03f); else Pixels(1.05f); }
    }
}

/// <summary>Paints a <see cref="RoomShot"/> onto the canvas of Avalonia; with a graphics card with smooth edges.</summary>
sealed class RoomGround(Rect bounds, RoomBrush brush, RoomShot shot) : ICustomDrawOperation
{
    public Rect Bounds => bounds;
    public bool HitTest(Point p) => false;
    public bool Equals(ICustomDrawOperation? other) => false;
    public void Dispose() { }

    public void Render(ImmediateDrawingContext context)
    {
        if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature) return;
        using var lease = feature.Lease();
        lock (brush.Gate) Paint(lease.SkCanvas, brush.UsesCard ? lease.GrContext : null, lease.GrContext is not null);
    }

    void Paint(SKCanvas canvas, GRContext? card, bool onCard)
    {
        float w = (float)bounds.Width, h = (float)bounds.Height; var full = SKRect.Create(w, h); var scale = Math.Abs(canvas.TotalMatrix.ScaleX); if (scale < 0.01f) scale = 1; var own = scale;
        var watch = Stopwatch.StartNew(); var gpu = card is not null;
        brush.Painter.Cuts = shot.Cuts ?? []; brush.Painter.Plain = shot.Plain;
        brush.Painter.Detail = shot.Moving ? brush.Detail : 1; var window = w * h * scale * scale; var samples = 4;
        // more than two pixels to a point are not seen on a phone, but cost
        if (gpu) { scale = Math.Min(scale, AppPlatform.IsMobile ? 2 : 3); if (shot.Moving) { scale *= brush.Sharp; samples = brush.Sharp > 0.6f ? 4 : 2; } }
        else scale = MathF.Sqrt(brush.Pixels(shot.Moving, window) / (w * h));
        brush.Painter.Grain = gpu ? 1 : 1 / scale; var probed = gpu && shot.Moving && brush.Probe(); if (probed) { card!.Flush(true, true); watch.Restart(); }
        var info = new SKImageInfo(Math.Max(1, (int)MathF.Ceiling(w * scale)), Math.Max(1, (int)MathF.Ceiling(h * scale)), SKColorType.Rgba8888, SKAlphaType.Premul);
        var first = brush.Logged != shot.Room.Id && shot.Cuts is null;
        if (first) { brush.Logged = shot.Room.Id; ErrorLog.Trace($"3D {shot.Room.Id}: drawing, {info.Width}x{info.Height}, graphics card {(gpu ? "yes" : "no")}"); }
        if (card is null && brush.Raster is { } raster)
        {
            raster.Begin(info.Width, info.Height, info.Width / w);
            using (var behind = SKSurface.Create(raster.Info, raster.Behind))
            {
                behind.Canvas.Scale(info.Width / w, info.Height / h); brush.Painter.Raster = raster;
                brush.Painter.Paint(behind.Canvas, shot.Room, shot.Eye, w, h, shot.Time, shot.Lit, shot.NoRoof, shot.Opened, false);
            }
            // the card stretches the picture by itself; else it is brought to the size of the window here, and only has to be copied
            int fw = onCard ? info.Width : Math.Max(1, (int)MathF.Ceiling(w * own)), fh = onCard ? info.Height : Math.Max(1, (int)MathF.Ceiling(h * own));
            using var picture = SKImage.FromPixelCopy(new SKImageInfo(fw, fh, RoomRaster.Order, SKAlphaType.Opaque), raster.Fit(fw, fh));
            if (onCard) canvas.DrawImage(picture, full, new SKSamplingOptions(SKFilterMode.Linear)); else canvas.DrawImage(picture, SKRect.Create(fw / own, fh / own), new SKSamplingOptions(SKFilterMode.Nearest));
        }
        else using (var surface = card is not null ? SKSurface.Create(card, true, info, samples) : SKSurface.Create(info))
        {
            brush.Painter.Raster = null;
            if (surface is null)   // the card cannot do it: straight onto the window
            {
                canvas.Save(); canvas.ClipRect(full); brush.Painter.Paint(canvas, shot.Room, shot.Eye, w, h, shot.Time, shot.Lit, shot.NoRoof, shot.Opened, gpu); canvas.Restore();
            }
            else
            {
                surface.Canvas.Scale(info.Width / w, info.Height / h);
                brush.Painter.Paint(surface.Canvas, shot.Room, shot.Eye, w, h, shot.Time, shot.Lit, shot.NoRoof, shot.Opened, gpu);
                using var picture = surface.Snapshot(); canvas.DrawImage(picture, full, new SKSamplingOptions(SKFilterMode.Linear));
            }
        }
        if (probed) card!.Flush(true, true);
        if (first) { card?.Flush(); ErrorLog.Trace($"3D {shot.Room.Id}: first picture done, {brush.Painter.Triangles} triangles, {watch.ElapsedMilliseconds} ms"); }
        if (shot.Moving) brush.Took(watch.Elapsed.TotalMilliseconds, gpu, probed, window);
    }
}
