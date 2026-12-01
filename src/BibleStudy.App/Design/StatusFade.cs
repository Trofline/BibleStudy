using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The footer names what was done last ("Kopiert", "Layout geladen" …). It stays for about seven seconds and then fades out slowly,
/// instead of standing there until the next action. A new message shows at once again. The text itself stays (its tooltip and the tests read it).
/// </summary>
public partial class MainWindow
{
    DispatcherTimer? _statusFade;

    void InstallStatusFade()
    {
        _statusFade = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        _statusFade.Tick += (_, _) =>
        {
            _statusFade!.Stop();
            StatusText.Transitions = Motion.Enabled()
                ? [new DoubleTransition { Property = OpacityProperty, Duration = Motion.D(1400), Easing = new SineEaseInOut() }]
                : null;
            StatusText.Opacity = 0;
        };
        StatusText.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBlock.TextProperty) return;
            StatusText.Transitions = null;   // a new message is there at once, not faded in from where the old one was
            StatusText.Opacity = 1;
            _statusFade.Stop();
            if (!string.IsNullOrWhiteSpace(StatusText.Text)) _statusFade.Start();
        };
    }
}
