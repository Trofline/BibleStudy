using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Animations;
using Path = Avalonia.Controls.Shapes.Path;

namespace BibleStudy.App;

/// <summary>
/// The quiet picture while the program starts: the sun (at night the moon) rises behind the hills, the hills settle into place and the light
/// comes up. The colors are those of the hour (<see cref="DayLight"/>), like the landscapes inside the program.
/// Everything that moves is moved by the compositor (render thread), so it stays smooth while the UI thread builds the main window.
/// </summary>
sealed class StartScene : Panel
{
    readonly double _hour, _strength;
    Size _built;

    /// <param name="hour">The time of day of the light.</param>
    /// <param name="strength">How far things move: 1 normally, 0.5 with "Reduced motion", 0 without animations.</param>
    public StartScene(double hour, double strength)
    {
        _hour = hour; _strength = strength;
        ClipToBounds = true; IsHitTestVisible = false;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (finalSize != _built && finalSize is { Width: > 8, Height: > 8 }) { _built = finalSize; Avalonia.Threading.Dispatcher.UIThread.Post(() => Build(finalSize), Avalonia.Threading.DispatcherPriority.Loaded); }
        return base.ArrangeOverride(finalSize);
    }

    static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    static LinearGradientBrush Down(params (Color Color, double At)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative) };
        foreach (var (c, at) in stops) b.GradientStops.Add(new GradientStop(c, at));
        return b;
    }

    /// <summary>Builds the picture for a size; called before the first frame when the size is known, else as soon as it is.</summary>
    public void Build(Size size)
    {
        _built = size;
        Children.Clear();
        var light = DayLight.At(_hour); var moon = DayLight.IsMoon(_hour);
        var (w, h) = (size.Width, size.Height);
        var horizon = h * 0.60; var k = Math.Min(1.6, h / 300);
        var ink = Color.Parse("#141C38");   // the dark of the nearest hill: white words are easy to read on it at every hour

        Children.Add(new Border { Background = Down((Mix(light.High, ink, 0.12), 0), (light.Low, 0.58), (Mix(light.Low, light.Glow, 0.5), 0.72), (light.Low, 1)) });

        if (light.Stars > 0.05)
            for (var i = 0; i < 34; i++)
            {
                var r = 0.6 + 1.0 * ScenePainter.Hash(i, 71);
                var star = At(new Ellipse { Width = 2 * r, Height = 2 * r, Fill = Brushes.White, Opacity = light.Stars * (0.35 + 0.6 * ScenePainter.Hash(i, 72)) }, w * ScenePainter.Hash(i, 73), horizon * 0.85 * ScenePainter.Hash(i, 74));
                Children.Add(star);
            }

        var sunX = w * 0.68; var sunY = horizon - (moon ? 82 : 58) * k;
        var disc = (moon ? 15 : 21) * k; var wide = 150 * k;
        var glow = new RadialGradientBrush { GradientStops = { new(Color.FromArgb(200, light.Glow.R, light.Glow.G, light.Glow.B), 0), new(Color.FromArgb(70, light.Glow.R, light.Glow.G, light.Glow.B), 0.35), new(Color.FromArgb(0, light.Glow.R, light.Glow.G, light.Glow.B), 1) } };
        var halo = At(new Ellipse { Width = 2 * wide, Height = 2 * wide, Fill = glow }, sunX - wide, sunY - wide);
        var sun = At(new Ellipse { Width = 2 * disc, Height = 2 * disc, Fill = new SolidColorBrush(Color.Parse(moon ? "#F3F1FF" : "#FFF8E6")) }, sunX - disc, sunY - disc);
        Children.Add(halo); Children.Add(sun);

        var hills = new[]
        {
            Hill(size, horizon - 26 * k, 34 * k, 210 * k, 0.4, Mix(light.Low, light.High, 0.55), Mix(light.High, ink, 0.25)),
            Hill(size, horizon + 4 * k, 26 * k, 165 * k, 2.1, Mix(light.High, ink, 0.35), Mix(light.High, ink, 0.6)),
            Hill(size, horizon + 40 * k, 20 * k, 240 * k, 4.0, Mix(light.High, ink, 0.72), ink),
        };
        foreach (var hill in hills) Children.Add(hill);

        if (_strength <= 0) return;
        // (after the first layout: a control has its composition visual once it is in the tree)
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            Slide(sun, 96 * k * _strength, 3.4); Slide(halo, 96 * k * _strength, 3.4);
            for (var i = 0; i < hills.Length; i++) Slide(hills[i], (10 + 12 * i) * _strength, 2.2 + 0.3 * i);
            Breathe(halo);
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    static Control At(Control c, double x, double y)
    {
        c.HorizontalAlignment = HorizontalAlignment.Left; c.VerticalAlignment = VerticalAlignment.Top; c.Margin = new Thickness(x, y, 0, 0);
        return c;
    }

    /// <summary>A soft line of hills from edge to edge; it reaches a little below the picture, so nothing shows under it while it rises.</summary>
    static Path Hill(Size size, double y, double height, double wide, double phase, Color ridge, Color foot)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, size.Height + 60), true);
            for (double x = 0; x <= size.Width + 8; x += 8)
                c.LineTo(new Point(x, y - height * (0.62 * Math.Sin(x / wide * 2.1 + phase) + 0.38 * Math.Sin(x / wide * 4.7 + phase * 2.3))));
            c.LineTo(new Point(size.Width + 8, size.Height + 60));
            c.EndFigure(true);
        }
        return new Path { Data = g, Fill = Down((ridge, 0), (foot, 0.7)), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    }

    /// <summary>From so far below up to its place, with a long soft landing.</summary>
    static void Slide(Visual v, double from, double seconds)
    {
        if (ElementComposition.GetElementVisual(v) is not { } c) return;
        var a = c.Compositor.CreateVector3DKeyFrameAnimation();
        a.Duration = TimeSpan.FromSeconds(seconds);
        a.InsertKeyFrame(0f, new Vector3D(0, from, 0));
        a.InsertKeyFrame(1f, default, new CubicEaseOut());
        c.StartAnimation("Translation", a);
    }

    /// <summary>The light grows with the rising sun and then swells and fades very slowly.</summary>
    static void Breathe(Visual v)
    {
        if (ElementComposition.GetElementVisual(v) is not { } c) return;
        var a = c.Compositor.CreateScalarKeyFrameAnimation();
        a.Duration = TimeSpan.FromSeconds(6); a.IterationBehavior = AnimationIterationBehavior.Forever;
        a.InsertKeyFrame(0f, 0.72f); a.InsertKeyFrame(0.5f, 1f, new SineEaseInOut()); a.InsertKeyFrame(1f, 0.72f, new SineEaseInOut());
        c.StartAnimation("Opacity", a);
    }
}
