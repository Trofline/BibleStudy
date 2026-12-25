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
    /// <summary>Without a graphics card every pixel costs time: so many are drawn at most, standing and moving, and the picture is stretched.</summary>
    internal static int SoftwareStill = 700_000, SoftwareMoving = 110_000;

    public readonly RoomPainter Painter = new();
    public readonly Lock Gate = new();
    volatile bool _fast;
    /// <summary>The graphics card draws, and quickly: flames may move while nothing else does.</summary>
    public bool Fast => _fast;
    double _ms = 10;
    /// <summary>The place whose first picture is in the log: before it and after it, as a crash while drawing leaves no error behind.</summary>
    public string? Logged;
    volatile bool _noCard;
    /// <summary>The app ended while the graphics card drew this place (<see cref="RoomTrial"/>): it is drawn without it.</summary>
    public bool NoCard { get => _noCard; set => _noCard = value; }

    /// <summary>After a picture: a slow device gets coarser ones while it moves, and finer ones again as soon as they are ready in time.</summary>
    public void Took(double ms, bool gpu)
    {
        _ms = _ms * 0.8 + ms * 0.2; _fast = gpu && _ms < 9;
        Detail = Math.Clamp(Detail + (_ms > 20 ? -0.06f : _ms < 12 ? 0.03f : 0), 0, 1);
    }

    public float Detail { get; private set; } = 1;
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
        lock (brush.Gate) Paint(lease.SkCanvas, brush.NoCard ? null : lease.GrContext);
    }

    void Paint(SKCanvas canvas, GRContext? card)
    {
        float w = (float)bounds.Width, h = (float)bounds.Height; var full = SKRect.Create(w, h); var scale = Math.Abs(canvas.TotalMatrix.ScaleX); if (scale < 0.01f) scale = 1;
        var watch = Stopwatch.StartNew(); var gpu = card is not null;
        brush.Painter.Cuts = shot.Cuts ?? []; brush.Painter.Plain = shot.Plain;
        brush.Painter.Detail = shot.Moving ? brush.Detail : 1;
        // more than two pixels to a point are not seen on a phone, but cost
        if (gpu) scale = Math.Min(scale, AppPlatform.IsMobile ? 2 : 3);
        else if (w * h * scale * scale is var pixels && (shot.Moving ? RoomBrush.SoftwareMoving : RoomBrush.SoftwareStill) is var most && pixels > most) scale *= MathF.Sqrt(most / pixels);
        var info = new SKImageInfo(Math.Max(1, (int)MathF.Ceiling(w * scale)), Math.Max(1, (int)MathF.Ceiling(h * scale)), SKColorType.Rgba8888, SKAlphaType.Premul);
        var first = brush.Logged != shot.Room.Id && shot.Cuts is null;
        if (first) { brush.Logged = shot.Room.Id; ErrorLog.Trace($"3D {shot.Room.Id}: drawing, {info.Width}x{info.Height}, graphics card {(gpu ? "yes" : "no")}"); }
        using (var surface = card is not null ? SKSurface.Create(card, true, info, 4) : SKSurface.Create(info))
        {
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
        if (first) { card?.Flush(); ErrorLog.Trace($"3D {shot.Room.Id}: first picture done, {brush.Painter.Triangles} triangles, {watch.ElapsedMilliseconds} ms"); }
        if (shot.Moving) brush.Took(watch.Elapsed.TotalMilliseconds, gpu);
    }
}
