using System.IO.Compression;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace BibleStudy.App;

/// <summary>
/// The map of the globe (Assets/Globe, built by tools/Globe/build_globe.py from public domain data): relief, heights and land of the whole world
/// and finer of the lands of the Bible, and the coasts and rivers as lines.
/// </summary>
sealed class GlobeMap
{
    /// <summary>A stretch of coast or river. Kind: 0 the world, 1 the world inside the region, 2 the region in detail, 3 its rivers.</summary>
    public sealed record Line(byte Kind, Vector3D[] Points, Vector3D Middle, double Reach);

    public const float Lon0 = 8, Lon1 = 52, Lat0 = 20, Lat1 = 46;   // the region, as in build_globe.py

    public required SKShader World { get; init; }
    public required SKShader Region { get; init; }
    public required SKSizeI WorldSize { get; init; }
    public required SKSizeI RegionSize { get; init; }
    public required SKRuntimeEffect? Effect { get; init; }
    public required IReadOnlyList<Line> Lines { get; init; }

    static Task<GlobeMap>? s_map;
    /// <summary>The map, read once off the UI thread (about 15 MB of pictures in memory; kept, so the globe opens at once the next time).</summary>
    public static Task<GlobeMap> LoadAsync() => s_map is { IsFaulted: false } m ? m : s_map = Task.Run(Load);

    static Stream Open(string name) => AssetLoader.Open(new Uri("avares://BibleStudy.App/Assets/Globe/" + name));

    static GlobeMap Load()
    {
        var (world, worldSize) = Picture("world", SKShaderTileMode.Repeat);
        var (region, regionSize) = Picture("region", SKShaderTileMode.Clamp);
        using var code = new StreamReader(Open("globe.sksl"));
        var effect = SKRuntimeEffect.CreateShader(code.ReadToEnd(), out var error);
        if (effect is null) ErrorLog.Write(new InvalidOperationException("globe shader: " + error));   // the globe then has one plain color and its coasts
        return new GlobeMap { World = world, WorldSize = worldSize, Region = region, RegionSize = regionSize, Effect = effect, Lines = ReadLines() };
    }

    /// <summary>One picture out of the three grey ones: red = relief, green = height, blue = land.</summary>
    static (SKShader Shader, SKSizeI Size) Picture(string name, SKShaderTileMode across)
    {
        SKBitmap Grey(string file, SKSizeI? size = null)
        {
            using var s = Open(file); using var data = SKData.Create(s); using var full = SKBitmap.Decode(data);
            var info = new SKImageInfo(size?.Width ?? full.Width, size?.Height ?? full.Height, SKColorType.Gray8, SKAlphaType.Opaque);
            var grey = new SKBitmap(info);
            using var canvas = new SKCanvas(grey); using var image = SKImage.FromBitmap(full);
            canvas.DrawImage(image, SKRect.Create(info.Width, info.Height), new SKSamplingOptions(SKFilterMode.Linear));
            return grey;
        }
        using var shade = Grey(name + "-shade.jpg");
        var wh = new SKSizeI(shade.Width, shade.Height);
        using var height = Grey(name + "-height.jpg", wh); using var land = Grey(name + "-land.png", wh);
        var pixels = new byte[wh.Width * wh.Height * 4];
        ReadOnlySpan<byte> r = shade.GetPixelSpan(), g = height.GetPixelSpan(), b = land.GetPixelSpan();
        for (var y = 0; y < wh.Height; y++)
            for (var x = 0; x < wh.Width; x++)
            {
                var p = (y * wh.Width + x) * 4;
                pixels[p] = r[y * shade.RowBytes + x]; pixels[p + 1] = g[y * height.RowBytes + x]; pixels[p + 2] = b[y * land.RowBytes + x]; pixels[p + 3] = 255;
            }
        using var all = SKImage.FromPixelCopy(new SKImageInfo(wh.Width, wh.Height, SKColorType.Rgba8888, SKAlphaType.Opaque), pixels);
        return (all.ToShader(across, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear)), wh);
    }

    static List<Line> ReadLines()
    {
        using var zip = new GZipStream(Open("lines.bin.gz"), CompressionMode.Decompress); using var r = new BinaryReader(zip);
        var lines = new List<Line>();
        for (var n = r.ReadUInt32(); n > 0; n--)
        {
            var kind = r.ReadByte(); var points = new Vector3D[r.ReadUInt16()];
            for (var i = 0; i < points.Length; i++) { var lon = r.ReadInt16() / 180.0; points[i] = OnGlobe(lon, r.ReadInt16() / 360.0); }
            var middle = points.Aggregate((a, b) => a + b); middle *= 1 / Math.Max(1e-9, middle.Length);
            lines.Add(new Line(kind, points, middle, points.Max(p => (p - middle).Length)));
        }
        return lines;
    }

    /// <summary>A place as a point on the ball with the radius 1 (z = north, x = the crossing of the equator and Greenwich).</summary>
    public static Vector3D OnGlobe(double lon, double lat)
    {
        var (sl, cl) = Math.SinCos(lon * Math.PI / 180); var (sp, cp) = Math.SinCos(lat * Math.PI / 180);
        return new Vector3D(cp * cl, cp * sl, sp);
    }
}

/// <summary>Where one looks at the globe from: the place in the middle of the picture, north up, and the radius of the ball in pixels.</summary>
readonly record struct GlobeEye(double Lon, double Lat, double Radius, Point Center)
{
    public Vector3D Front => GlobeMap.OnGlobe(Lon, Lat);
    public Vector3D East { get { var (s, c) = Math.SinCos(Lon * Math.PI / 180); return new Vector3D(-s, c, 0); } }
    public Vector3D Up => GlobeMap.OnGlobe(Lon, Lat + 90);
}

/// <summary>The ball itself: sea, land with its relief, light and the shine of the air, drawn by a shader (assets globe.sksl).</summary>
sealed class GlobeGround(Rect bounds, GlobeMap map, GlobeEye eye, bool dark, bool moving) : ICustomDrawOperation
{
    /// <summary>Without a graphics card every pixel costs time (3 µs): so many are drawn at most, standing and moving, and the picture is stretched.</summary>
    internal static int SoftwareStill = 300_000, SoftwareMoving = 30_000;

    public Rect Bounds => bounds;
    public bool HitTest(Point p) => false;
    public bool Equals(ICustomDrawOperation? other) => false;
    public void Dispose() { }

    public void Render(ImmediateDrawingContext context)
    {
        if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature) return;
        using var lease = feature.Lease();
        var canvas = lease.SkCanvas;
        var center = new SKPoint((float)eye.Center.X, (float)eye.Center.Y); var radius = (float)eye.Radius;
        using var paint = new SKPaint { IsAntialias = true };
        if (map.Effect is not { } effect)
        {
            paint.Color = dark ? new SKColor(0x12, 0x2C, 0x4A) : new SKColor(0x9C, 0xC4, 0xE0);
            canvas.DrawCircle(center, radius, paint);
            return;
        }
        var all = SKRect.Create((float)bounds.X, (float)bounds.Y, (float)bounds.Width, (float)bounds.Height);
        all.Intersect(SKRect.Create(center.X - radius * 1.25f, center.Y - radius * 1.25f, radius * 2.5f, radius * 2.5f));
        if (all.Width < 1 || all.Height < 1) return;
        var scale = Math.Abs(canvas.TotalMatrix.ScaleX);
        var most = moving ? SoftwareMoving : SoftwareStill; var pixels = all.Width * all.Height * scale * scale;
        var small = lease.GrContext is null && pixels > most;
        if (small) scale *= MathF.Sqrt(most / pixels);
        static float[] V(Vector3D v) => [(float)v.X, (float)v.Y, (float)v.Z];
        using var uniforms = new SKRuntimeEffectUniforms(effect)
        {
            ["center"] = new[] { center.X, center.Y }, ["radius"] = radius, ["pixel"] = 1f / Math.Max(0.1f, scale),
            ["east"] = V(eye.East), ["up"] = V(eye.Up), ["front"] = V(eye.Front),
            ["worldSize"] = new float[] { map.WorldSize.Width, map.WorldSize.Height }, ["regionSize"] = new float[] { map.RegionSize.Width, map.RegionSize.Height },
            ["box"] = new[] { GlobeMap.Lon0, GlobeMap.Lat0, GlobeMap.Lon1, GlobeMap.Lat1 }, ["dark"] = dark ? 1f : 0f,
        };
        using var children = new SKRuntimeEffectChildren(effect) { ["world"] = map.World, ["region"] = map.Region };
        using var shader = effect.ToShader(uniforms, children);
        paint.Shader = shader;
        if (!small) { canvas.DrawRect(all, paint); return; }
        using var surface = SKSurface.Create(new SKImageInfo(Math.Max(1, (int)(all.Width * scale)), Math.Max(1, (int)(all.Height * scale)), SKColorType.Rgba8888, SKAlphaType.Premul));
        surface.Canvas.Scale(surface.Canvas.DeviceClipBounds.Width / all.Width, surface.Canvas.DeviceClipBounds.Height / all.Height);
        surface.Canvas.Translate(-all.Left, -all.Top);
        surface.Canvas.DrawRect(all, paint);
        using var picture = surface.Snapshot();
        canvas.DrawImage(picture, all, new SKSamplingOptions(SKFilterMode.Linear));
    }
}
