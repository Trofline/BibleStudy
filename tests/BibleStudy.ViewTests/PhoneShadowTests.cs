using Avalonia;
using Avalonia.Media;
using BibleStudy.App;
using SkiaSharp;

namespace BibleStudy.ViewTests;

/// <summary>The shadows of the start page on a phone are pictures laid around the tiles (blurring them in every frame made scrolling stutter): around, never on top.</summary>
public class PhoneShadowTests
{
    static SKBitmap Draw(string shadow, Size size, double corner, double scale)
    {
        const int gap = 40;
        var bitmap = new SKBitmap((int)((size.Width + 2 * gap) * scale), (int)((size.Height + 2 * gap) * scale));
        using var canvas = new SKCanvas(bitmap);
        canvas.Scale((float)scale);
        canvas.Translate(gap, gap);
        ShadowPicture.For(BoxShadows.Parse(shadow), corner, size, scale)!.Draw(canvas, size, 1);
        return bitmap;
    }

    [Theory]
    [InlineData(175, 62, 12, 3)]
    [InlineData(58, 48, 12, 2.625)]
    [InlineData(360, 240, 18, 2)]
    [InlineData(20, 12, 6, 3)]
    public void LiesAroundTheTileAndLeavesItFree(double width, double height, double corner, double scale) => Stage.Run(() =>
    {
        using var got = Draw("0 0 16 0 #80FF0000", new Size(width, height), corner, scale);
        SKColor At(double x, double y) => got.GetPixel((int)((x + 40) * scale), (int)((y + 40) * scale));
        Assert.Equal(0, At(width / 2, height / 2).Alpha);
        Assert.Equal(0, At(2, height / 2).Alpha);
        foreach (var at in new[] { At(-2, height / 2), At(width + 2, height / 2), At(width / 2, -2), At(width / 2, height + 2) })
        {
            Assert.InRange(at.Alpha, 15, 80);
            Assert.True(at.Red > 200 && at.Green < 20, at.ToString());
        }
        Assert.Equal(0, At(-30, height / 2).Alpha);
    });

    [Fact]
    public void NothingWithoutAShadow() => Assert.Null(ShadowPicture.For(default, 12, new Size(100, 60), 3));
}
