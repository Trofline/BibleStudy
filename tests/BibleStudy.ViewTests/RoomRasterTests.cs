using System.Numerics;
using BibleStudy.App;
using BibleStudy.Core.Rooms;
using SkiaSharp;

namespace BibleStudy.ViewTests;

/// <summary>The places in 3D without a graphics card: the processor must paint the same picture as Skia, and no triangle may lead it out of its memory.</summary>
public class RoomRasterTests
{
    const int W = 480, H = 300;

    static RoomEye Eye(Spot s) => new(s.At + new Vector3(0, Room.Eye, 0), s.Yaw, s.Pitch, 0.8f * H, new(W / 2f, H / 2f));

    static SKBitmap Quick(RoomRaster raster, Action<SKCanvas> paint)
    {
        raster.Begin(W, H, 1); using (var behind = SKSurface.Create(raster.Info, raster.Behind)) paint(behind.Canvas);
        var b = new SKBitmap(raster.Info); using var image = SKImage.FromPixelCopy(raster.Info, raster.Pixels); image.ReadPixels(raster.Info, b.GetPixels(), b.RowBytes, 0, 0); return b;
    }

    [Fact]
    public void ThePictureIsTheSameAsFromSkia()
    {
        var room = Room.Build("tabernacle"); var raster = new RoomRaster();
        foreach (var i in new[] { 0, 3, 6, 9, room.Opens })
        {
            var eye = Eye(room.Spots[i]); var painter = new RoomPainter(); void Paint(SKCanvas c) => painter.Paint(c, room, eye, W, H, 1, -1, false, i == room.Opens ? 1 : 0, false);
            using var slow = new SKBitmap(new SKImageInfo(W, H, SKColorType.Rgba8888, SKAlphaType.Premul)); using (var c = new SKCanvas(slow)) Paint(c);
            painter.Raster = raster; using var quick = Quick(raster, Paint);
            double apart = 0; var far = 0;
            for (var y = 0; y < H; y++) for (var x = 0; x < W; x++)
                {
                    SKColor a = slow.GetPixel(x, y), b = quick.GetPixel(x, y); var d = (Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue)) / 3.0; apart += d; if (d > 60) far++; Assert.Equal(255, b.Alpha);
                }
            Assert.True(apart / (W * H) < 5 && far < W * H / 50, $"station {i}: {apart / (W * H):0.0} apart, {far} pixels quite different");
        }
    }

    [Fact]
    public void WildTrianglesStayInThePicture()
    {
        var any = new Random(7); var raster = new RoomRaster(); const int many = 6000; var at = new SKPoint[many]; var uv = new SKPoint[many]; var color = new SKColor[many]; var index = new ushort[many];
        float[] odd = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1e30f, -1e30f, 1e7f, -1e7f, 0, W, H, -0.5f];
        float Wild(float size) => any.Next(12) == 0 ? odd[any.Next(odd.Length)] : (any.NextSingle() * 3 - 1) * size;
        for (var turn = 0; turn < 5; turn++)
        {
            for (var i = 0; i < many; i++) { at[i] = new(Wild(W), Wild(H)); uv[i] = new(Wild(1900), Wild(1600)); color[i] = new((uint)any.Next()); index[i] = (ushort)i; }
            using var _ = Quick(raster, c => { c.Clear(SKColors.White); raster.Add(at, uv, color, many, index, many); raster.End(); });
        }
    }

    [Fact]
    public void TwoTrianglesAtOneEdgeLeaveNoGap()
    {
        // a fan of white paper around a point, over black: every pixel is covered, none twice as dense as the others
        var raster = new RoomRaster(); var (x, y) = RoomTextures.At(Stuff.Glow); var at = new SKPoint[38]; var uv = new SKPoint[38]; var color = new SKColor[38]; var index = new ushort[37 * 3];
        for (var i = 0; i < 38; i++) { var (s, c) = MathF.SinCos((i - 1) * MathF.Tau / 37); at[i] = i == 0 ? new(200.3f, 150.7f) : new(200.3f + c * 900, 150.7f + s * 900); uv[i] = new(x + 20, y + 20); color[i] = new SKColor(255, 255, 255, 128); }
        for (var i = 0; i < 37; i++) (index[i * 3], index[i * 3 + 1], index[i * 3 + 2]) = (0, (ushort)(i + 1), (ushort)((i + 1) % 37 + 1));
        using var b = Quick(raster, c => { c.Clear(SKColors.Black); raster.Add(at, uv, color, 38, index, index.Length); raster.End(); });
        for (var py = 0; py < H; py++) for (var px = 0; px < W; px++) Assert.InRange(b.GetPixel(px, py).Red, 126, 130);
    }
}
