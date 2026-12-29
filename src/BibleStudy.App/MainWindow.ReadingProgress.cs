using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace BibleStudy.App;

/// <summary>
/// How far one is in the chapter: a breath of the accent color in the ground of the footer that grows to the right while scrolling (on the
/// phone in the bottom bar, in focus mode in its bar). It has no edge and hardly any contrast, so it does not draw the eye while reading.
/// On the phone that breath was too faint to be seen behind the tabs (Elias): there it is a clear tint with a sharp front edge.
/// Only its scale changes while scrolling (no layout, no new drawing of the text). A chapter that fits on the screen has none, and neither
/// have columns that scroll each on their own.
/// </summary>
public partial class MainWindow
{
    /// <summary>Where the color begins to fade out, as a part of the wash: this place stands at the progress, the rest runs out softly beyond it.</summary>
    const double WashFront = 0.72;

    /// <summary>On the phone the wash ends sharp, right at the progress; on the computer it runs out softly beyond it.</summary>
    double WashEnd => _phone ? 1 : WashFront;

    readonly List<Border> _readingWashes = [];
    readonly ScaleTransform _readingWashScale = new(0, 1);

    void InitReadingProgress()
    {
        foreach (var bar in new[] { StatusBar, FocusBar })
        {
            var content = bar.Child!;
            bar.Child = null;
            bar.Child = WithReadingWash(content, bar.Padding);
        }
        ReadingLineCheck.IsChecked = _settings.ReadingLine;
        ReadingLineCheck.IsCheckedChanged += (_, _) => { _settings.ReadingLine = ReadingLineCheck.IsChecked == true; SaveSettings(); MoveReadingProgress(); };
        ReaderScroll.ScrollChanged += (_, _) => MoveReadingProgress();
        // the footer stays when the text goes (start page, graph, a work tab over it): its progress goes with the text
        foreach (var c in new Control[] { ReaderHost, WorkHost, SidePanel })
            c.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) MoveReadingProgress(); };
    }

    /// <summary>Lays the wash behind the content of a bar, over its whole ground (<paramref name="padding"/>: the bar's own, which it reaches across;
    /// <paramref name="tabs"/>: the bottom bar of the phone, whose chosen place is written in the accent color, over the same color of the wash).</summary>
    Panel WithReadingWash(Control content, Thickness padding, bool tabs = false)
    {
        var wash = new Border { IsVisible = false, RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative), RenderTransform = _readingWashScale };
        PaintReadingWash(wash, glass: false);
        foreach (var color in new[] { "BsAccent", "BsSurface" })
            wash.GetResourceObservable(color).Subscribe(new Avalonia.Reactive.AnonymousObserver<object?>(_ => PaintReadingWash(wash, wash.Tag is GlassWash)));
        // the quiet grey of the small texts is too weak over the tint: in these bars it stands closer to the color of the text
        void Strengthen()
        {
            if (Res("BsMuted") is ISolidColorBrush { Color: var muted } && Res("BsText") is ISolidColorBrush { Color: var text })
                content.Resources["BsMuted"] = new SolidColorBrush(Mix(muted, text, 0.65));
            if (tabs && Res("BsAccent") is ISolidColorBrush { Color: var accent } && Res("BsText") is ISolidColorBrush { Color: var ink })
                content.Resources["BsAccent"] = new SolidColorBrush(Mix(accent, ink, 0.35));
        }
        foreach (var color in new[] { "BsMuted", "BsText", "BsAccent" })
            wash.GetResourceObservable(color).Subscribe(new Avalonia.Reactive.AnonymousObserver<object?>(_ => Strengthen()));
        _readingWashes.Add(wash);
        var ground = new Border
        {
            Child = wash, ClipToBounds = true, IsHitTestVisible = false,
            Margin = new Thickness(-padding.Left, -padding.Top, -padding.Right, -padding.Bottom),
        };
        return new Panel { Children = { ground, content } };
    }

    const string GlassWash = "glass";

    /// <summary>
    /// The colors of the wash. On a plain bar they are solid, mixed with the color of the bar: a see-through tint this faint falls into
    /// visible steps. On glass (<paramref name="glass"/>) it is see-through, as the glass is.
    /// </summary>
    void PaintReadingWash(Border wash, bool glass)
    {
        var accent = (Res("BsAccent") as ISolidColorBrush)?.Color ?? Colors.SteelBlue;
        var bar = (Res("BsSurface") as ISolidColorBrush)?.Color ?? Colors.Transparent;
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var peak = _phone ? (dark ? 0.28 : 0.24) : dark ? 0.13 : 0.07;
        GradientStop Stop(double part, double at) =>
            new(glass ? new Color((byte)Math.Round(255 * peak * part), accent.R, accent.G, accent.B) : Mix(bar, accent, peak * part), at);
        wash.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = _phone ? [Stop(0.7, 0), Stop(1, 1)] : [Stop(0.3, 0), Stop(1, WashFront), Stop(0.45, (1 + WashFront) / 2), Stop(0, 1)],
        };
    }

    /// <summary>The window became a phone layout or a desktop one again: each has its own strength and front.</summary>
    void RepaintReadingWashes()
    {
        foreach (var wash in _readingWashes) PaintReadingWash(wash, wash.Tag is GlassWash);
        MoveReadingProgress();
    }

    /// <summary>The bottom bar of the phone becomes a glass capsule (or a plain bar again): the wash keeps to its round ends and lets the glass through.</summary>
    void FitReadingWash(Control bar, bool glass, double radius = 0)
    {
        if (bar is not Panel { Children: [Border { Child: Border wash } ground, ..] }) return;
        ground.CornerRadius = new CornerRadius(radius);
        wash.Tag = glass ? GlassWash : null;
        PaintReadingWash(wash, glass);
    }

    void MoveReadingProgress()
    {
        var way = ReaderScroll.Extent.Height - ReaderScroll.Viewport.Height;
        var reading = ReaderHost.IsVisible && !WorkHost.IsVisible && !(_phone && SidePanel.IsVisible);
        var on = _settings.ReadingLine && reading && !_independent && way > 40;
        foreach (var wash in _readingWashes)
            if (wash.IsVisible != on) wash.IsVisible = on;
        if (on) _readingWashScale.ScaleX = Math.Clamp(ReaderScroll.Offset.Y / way, 0, 1) / WashEnd;
    }
}
