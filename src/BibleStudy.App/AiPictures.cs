using BibleStudy.Core.Ai;
using SkiaSharp;

namespace BibleStudy.App;

/// <summary>Makes pictures ready for an AI: a format all of them take, upright, and not bigger than they look at anyway.</summary>
public static class AiPictures
{
    /// <summary>A long screenshot (a whole web page) keeps its width, so its writing stays readable; Claude takes at most 8000 pixels.</summary>
    const int MaxWidth = 1600, MaxHeight = 7900, MaxBytes = 1_500_000;

    /// <summary>The picture for the AI, or null when it cannot be read.</summary>
    public static AiImage? Prepare(byte[] original)
    {
        using var data = SKData.CreateCopy(original);
        using var codec = SKCodec.Create(data);
        if (codec is null) return ByPhone(original) is { } jpeg ? Prepare(jpeg) : null;
        var mime = codec.EncodedFormat switch { SKEncodedImageFormat.Jpeg => "image/jpeg", SKEncodedImageFormat.Png => "image/png", SKEncodedImageFormat.Webp => "image/webp", SKEncodedImageFormat.Gif => "image/gif", _ => null };
        var (w, h) = (codec.Info.Width, codec.Info.Height);
        if (mime is not null && original.Length <= MaxBytes && w <= MaxWidth && h <= MaxHeight && codec.EncodedOrigin == SKEncodedOrigin.TopLeft) return new(original, mime);
        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null || w < 1 || h < 1) return null;
        using var upright = Upright(decoded, codec.EncodedOrigin);
        var scale = Math.Min(1.0, Math.Min(MaxWidth / (double)upright.Width, MaxHeight / (double)upright.Height));
        using var scaled = scale >= 1 ? upright.Copy() : upright.Resize(new SKImageInfo(Math.Max(1, (int)(upright.Width * scale)), Math.Max(1, (int)(upright.Height * scale)), upright.ColorType, upright.AlphaType), new SKSamplingOptions(SKCubicResampler.Mitchell));
        if (scaled is null) return null;
        // white behind see-through parts: a JPEG has none, and black writing on black would be lost
        using var flat = new SKBitmap(new SKImageInfo(scaled.Width, scaled.Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(flat)) { canvas.Clear(SKColors.White); canvas.DrawBitmap(scaled, 0, 0); }
        using var encoded = flat.Encode(SKEncodedImageFormat.Jpeg, 88);
        return encoded is null || encoded.Size == 0 ? null : new(encoded.ToArray(), "image/jpeg");
    }

    /// <summary>Phones write a photo as the sensor lies and note how to turn it: turned here, so the AI does not see it on its side.</summary>
    static SKBitmap Upright(SKBitmap b, SKEncodedOrigin origin)
    {
        var turn = origin switch { SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom => 90, SKEncodedOrigin.BottomRight or SKEncodedOrigin.BottomLeft => 180, SKEncodedOrigin.LeftBottom or SKEncodedOrigin.LeftTop => 270, _ => 0 };
        if (turn == 0) return b.Copy();
        var side = turn != 180;
        var turned = new SKBitmap(side ? b.Height : b.Width, side ? b.Width : b.Height, b.ColorType, b.AlphaType);
        using var canvas = new SKCanvas(turned);
        canvas.Translate(turned.Width / 2f, turned.Height / 2f);
        canvas.RotateDegrees(turn);
        canvas.DrawBitmap(b, -b.Width / 2f, -b.Height / 2f);
        return turned;
    }

    /// <summary>The first pages of a PDF as pictures (a scanned document has no text to read).</summary>
    public static List<AiImage> Pages(byte[] pdf, int max)
    {
        var pages = new List<AiImage>();
        var count = Math.Min(max, PDFtoImage.Conversion.GetPageCount(pdf));
        for (var i = 0; i < count; i++)
        {
            using var page = new MemoryStream();
            PDFtoImage.Conversion.SaveJpeg(page, pdf, i, options: new PDFtoImage.RenderOptions(Dpi: 130));
            if (Prepare(page.ToArray()) is { } image) pages.Add(image);
        }
        return pages;
    }

    /// <summary>A format only the phone itself reads (HEIC photos), as a JPEG.</summary>
    static byte[]? ByPhone(byte[] original)
    {
#if IOS
        using var data = Foundation.NSData.FromArray(original);
        using var image = UIKit.UIImage.LoadFromData(data);
        return image?.AsJPEG(0.9f)?.ToArray();
#elif ANDROID
        if (!OperatingSystem.IsAndroidVersionAtLeast(28)) return null;
        try
        {
            using var bitmap = Android.Graphics.ImageDecoder.DecodeBitmap(Android.Graphics.ImageDecoder.CreateSource(Java.Nio.ByteBuffer.Wrap(original)!));
            using var jpeg = new MemoryStream();
            return bitmap.Compress(Android.Graphics.Bitmap.CompressFormat.Jpeg!, 90, jpeg) ? jpeg.ToArray() : null;
        }
        catch (Java.IO.IOException) { return null; }
#else
        return null;
#endif
    }
}
