using BibleStudy.App;
using SkiaSharp;

namespace BibleStudy.ViewTests;

/// <summary>Pictures on their way to an AI: small enough, upright, in a format it takes.</summary>
public class AiPicturesTests
{
    static byte[] Picture(int w, int h, SKEncodedImageFormat format, SKColor? color = null)
    {
        using var b = new SKBitmap(w, h);
        b.Erase(color ?? SKColors.Teal);
        using var data = b.Encode(format, 90);
        return data.ToArray();
    }

    [Fact]
    public void PicturesAreMadeSmallEnoughAndReadable()
    {
        var small = Picture(300, 200, SKEncodedImageFormat.Png);
        Assert.Same(small, AiPictures.Prepare(small)!.Data);

        // a long screenshot: narrower than the limit, but higher than Claude takes
        var tall = AiPictures.Prepare(Picture(900, 9000, SKEncodedImageFormat.Png))!;
        using (var b = SKBitmap.Decode(tall.Data)) { Assert.Equal((790, 7900), (b.Width, b.Height)); }

        var wide = AiPictures.Prepare(Picture(4000, 1000, SKEncodedImageFormat.Jpeg))!;
        Assert.Equal("image/jpeg", wide.Mime);
        using (var b = SKBitmap.Decode(wide.Data)) { Assert.Equal((1600, 400), (b.Width, b.Height)); }

        Assert.Null(AiPictures.Prepare("kein Bild"u8.ToArray()));
    }

    [Fact]
    public void APhotoOnItsSideIsTurnedUpright()
    {
        // left half red, right half blue; the note in the file says: turn it by 90° to the right
        using var b = new SKBitmap(200, 100);
        using (var c = new SKCanvas(b)) { c.Clear(SKColors.Blue); c.DrawRect(0, 0, 100, 100, new SKPaint { Color = SKColors.Red }); }
        using var data = b.Encode(SKEncodedImageFormat.Jpeg, 95);
        byte[] exif = [0xFF, 0xE1, 0, 34, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0, (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0];
        var jpeg = data.ToArray();
        byte[] turned = [.. jpeg[..2], .. exif, .. jpeg[2..]];

        using var result = SKBitmap.Decode(AiPictures.Prepare(turned)!.Data);
        Assert.Equal((100, 200), (result.Width, result.Height));
        Assert.True(result.GetPixel(50, 30).Red > 200, "red is on top now");
        Assert.True(result.GetPixel(50, 170).Blue > 200);
    }
}
