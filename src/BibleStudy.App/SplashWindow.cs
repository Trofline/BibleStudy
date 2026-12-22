using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// The start window: a small landscape in the light of the hour in which the sun comes up (<see cref="StartScene"/>), with the name and a thin
/// progress line. Everything in it is animated by the compositor (render thread), so it keeps moving smoothly while the UI thread is busy
/// building the main window. It never waits for anything: it closes as soon as the first chapter is on screen (<see cref="Done"/>).
/// </summary>
sealed class SplashWindow : Window
{
    static SplashWindow? _current;
    public static bool IsShowing => _current is not null;

    // The bar eases from 2 % towards 97 % over this time; Done() finishes it from wherever it is.
    const double GrowSeconds = 3.6;
    const double From = 0.02, To = 0.97;
    const double CardWidth = 480, CardHeight = 300, Shade = 30;

    readonly Border _fill = new() { Background = new SolidColorBrush(Color.Parse("#F2D08A")) };
    readonly TextBlock _text = new() { Text = L("Starte …"), FontSize = 12.5, Foreground = new SolidColorBrush(Color.Parse("#d5dbea")) };
    readonly DateTime _started = DateTime.UtcNow;
    readonly bool _animate;

    /// <param name="hour">The light of the picture (<see cref="DayLight"/>).</param>
    /// <param name="strength">How far things move: 1 normally, 0.5 with "Reduced motion", 0 without animations.</param>
    public SplashWindow(string logo, double hour, double strength)
    {
        _current = this;
        _animate = strength > 0;
        Width = CardWidth + 2 * Shade; Height = CardHeight + 2 * Shade; CanResize = false; ShowInTaskbar = false; Topmost = true;
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
#if !MOBILE
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
#endif
        Background = Brushes.Transparent;
        Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(260), Easing = new CubicEaseOut() }];

        var scene = new StartScene(hour, strength);
        scene.Build(new Size(CardWidth, CardHeight));
        var track = new Border { Height = 3, VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(Colors.White, 0.16), Child = _fill };
        var card = new Border { CornerRadius = new(26), ClipToBounds = true, Child = new Panel { Children = { scene, Words(logo, _text), track } } };
        var panel = new Border { Margin = new(Shade), CornerRadius = new(26), BoxShadow = BoxShadows.Parse("0 8 26 0 #66000000"), Child = card };
        Content = panel;

        Opened += (_, _) => { if (_animate) StartAnimations(panel); };
        // never stay for good, whatever happens
        DispatcherTimer.RunOnce(Done, TimeSpan.FromSeconds(25));
    }

    /// <summary>On the nearest hill: the logo with the name, below it what is being loaded, and the version on the right.</summary>
    internal static Control Words(string logo, TextBlock status)
    {
        using var s = AssetLoader.Open(new Uri("avares://BibleStudy.App/Assets/" + (logo == "Circle" ? "app-circle.png" : "app.png")));
        var picture = new Image { Source = Bitmap.DecodeToWidth(s, 112), Width = 46, Height = 46, VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = L("BibleStudy"), FontSize = 23, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White };
        var version = new TextBlock { Text = AppPaths.Version, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#aeb8d0")), VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 3) };
        DockPanel.SetDock(picture, Dock.Left); DockPanel.SetDock(version, Dock.Right);
        return new DockPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new(22, 0, 22, 20), HorizontalSpacing = 13,
            Children = { picture, version, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1, Children = { name, status } } },
        };
    }

    /// <summary>Animations that run on the render thread and therefore do not stall while the main window is being built.</summary>
    void StartAnimations(Control panel)
    {
        try
        {
            var fill = ElementComposition.GetElementVisual(_fill);
            if (fill is not null)
            {
                fill.CenterPoint = new Avalonia.Vector3D(0, 0, 0);
                var grow = fill.Compositor.CreateVector3DKeyFrameAnimation();
                grow.Duration = TimeSpan.FromSeconds(GrowSeconds);
                grow.InsertKeyFrame(0f, new Avalonia.Vector3D(From, 1, 1));
                grow.InsertKeyFrame(1f, new Avalonia.Vector3D(To, 1, 1), new CubicEaseOut());
                fill.StartAnimation("Scale", grow);
            }
            if (ElementComposition.GetElementVisual(panel) is { } pv)
            {
                var fade = pv.Compositor.CreateScalarKeyFrameAnimation();
                fade.Duration = TimeSpan.FromMilliseconds(420);
                fade.InsertKeyFrame(0f, 0f); fade.InsertKeyFrame(1f, 1f, new CubicEaseOut());
                pv.StartAnimation("Opacity", fade);
            }
        }
        catch { /* animations are decoration only */ }
    }

    /// <summary>Where the compositor's bar is right now (same curve as the animation: cubic ease-out).</summary>
    double CurrentProgress()
    {
        var x = Math.Clamp((DateTime.UtcNow - _started).TotalSeconds / GrowSeconds, 0, 1);
        return From + (To - From) * (1 - Math.Pow(1 - x, 3));
    }

    /// <summary>What is being loaded; safe to call from any thread, does nothing when there is no splash.</summary>
    public static void Report(double progress, string text)
    {
        var s = _current;
        if (s is null) return;
        Dispatcher.UIThread.Post(() => s._text.Text = text, DispatcherPriority.Render);
    }

    public static void Done()
    {
        var s = _current;
        if (s is null) return;
        _current = null;
        Dispatcher.UIThread.Post(() =>
        {
            s._text.Text = L("Fertig");
            try
            {
                if (s._animate && ElementComposition.GetElementVisual(s._fill) is { } fill)
                {
                    var finish = fill.Compositor.CreateVector3DKeyFrameAnimation();
                    finish.Duration = TimeSpan.FromMilliseconds(170);
                    finish.InsertKeyFrame(0f, new Avalonia.Vector3D(s.CurrentProgress(), 1, 1));
                    finish.InsertKeyFrame(1f, new Avalonia.Vector3D(1, 1, 1), new CubicEaseOut());
                    fill.StartAnimation("Scale", finish);
                }
            }
            catch { /* the bar just stays where it is */ }
            DispatcherTimer.RunOnce(() => s.Opacity = 0, TimeSpan.FromMilliseconds(200));
            DispatcherTimer.RunOnce(s.Close, TimeSpan.FromMilliseconds(480));
        });
    }
}
