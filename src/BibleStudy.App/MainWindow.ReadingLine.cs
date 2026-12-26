using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// A thin line in the accent color above the text shows how far one is in the chapter. Only its scale changes while scrolling (no layout, no
/// new drawing of the text). A chapter that fits on the screen has none, and neither have columns that scroll each on their own.
/// </summary>
public partial class MainWindow
{
    Border? _readingLine;
    readonly ScaleTransform _readingLineScale = new(0, 1);

    void InitReadingLine()
    {
        _readingLine = new Border
        {
            Height = 2, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, IsVisible = false, ZIndex = 40,
            RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative), RenderTransform = _readingLineScale,
        };
        _readingLine.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccent"));
        Grid.SetRow(_readingLine, 1);
        ReaderHost.Children.Add(_readingLine);
        if (!AppPlatform.IsMobile) LiquidGlassAvaloniaUI.LiquidGlassBackdrop.SetIsExcludedFromCapture(_readingLine, true);   // the glass bar over the text need not be made anew for it
        ReadingLineCheck.IsChecked = _settings.ReadingLine;
        ReadingLineCheck.IsCheckedChanged += (_, _) => { _settings.ReadingLine = ReadingLineCheck.IsChecked == true; SaveSettings(); MoveReadingLine(); };
        ReaderScroll.ScrollChanged += (_, _) => MoveReadingLine();
    }

    void MoveReadingLine()
    {
        if (_readingLine is not { } line) return;
        var way = ReaderScroll.Extent.Height - ReaderScroll.Viewport.Height;
        var on = _settings.ReadingLine && !_independent && way > 40;
        if (line.IsVisible != on) line.IsVisible = on;
        if (!on) return;
        // parallel translations: above their heads, not on the colored lines below them
        Grid.SetRow(line, ParallelHeader.IsVisible ? 0 : 1);
        _readingLineScale.ScaleX = Math.Clamp(ReaderScroll.Offset.Y / way, 0, 1);
    }
}
