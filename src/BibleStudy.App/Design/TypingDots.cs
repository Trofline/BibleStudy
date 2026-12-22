using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace BibleStudy.App;

/// <summary>
/// "Someone is writing": three dots in a bubble that rise one after the other (as iMessage shows it), while the assistant thinks and nothing
/// of the answer has arrived yet. The dots stop when the bubble leaves the screen.
/// </summary>
public static class TypingDots
{
    public static Border Make()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        var bubble = new Border { Padding = new(14, 11), CornerRadius = new(16, 16, 16, 6), HorizontalAlignment = HorizontalAlignment.Left, Child = row };
        bubble.Bind(Border.BackgroundProperty, bubble.GetResourceObservable("BsSurface2"));
        for (var i = 0; i < 3; i++)
        {
            var dot = new Ellipse { Width = 8, Height = 8, Opacity = 0.35, RenderTransform = new TranslateTransform() };
            dot.Bind(Shape.FillProperty, bubble.GetResourceObservable("BsMuted"));
            row.Children.Add(dot);
            if (!Motion.Enabled()) continue;
            var anim = new Animation
            {
                Duration = Motion.D(1200), IterationCount = IterationCount.Infinite, Delay = TimeSpan.FromMilliseconds(160 * i),
                Children =
                {
                    Frame(0, 0.35, 0), Frame(0.22, 1, -4), Frame(0.44, 0.35, 0), Frame(1, 0.35, 0),
                },
            };
            // an endless animation runs only from a style (RunAsync refuses it, and the dots stood still); it ends when the dot leaves the screen
            dot.Styles.Add(new Style(x => x.OfType<Ellipse>()) { Animations = { anim } });
        }
        Motion.Enter(bubble, 0, 8, 0, 0.9);
        return bubble;
    }

    static KeyFrame Frame(double cue, double opacity, double y) => new()
    {
        Cue = new Cue(cue),
        Setters = { new Setter(Visual.OpacityProperty, opacity), new Setter(TranslateTransform.YProperty, y) },
    };
}
