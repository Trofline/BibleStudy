using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// A light motion blur while a page scrolls fast (wheel, scroll bar, keyboard, touchpad): the faster it moves, the softer the picture,
/// and it is sharp again within a few frames once it slows down. Slow scrolling and reading stay sharp (below a speed nothing happens).
/// The blur sits on the scroll presenter, which is as large as the visible part of the page, not on the whole (long) content, and only while
/// it moves; at rest there is no effect at all, so it costs nothing then. The strength is a setting (off, light, medium, strong).
/// </summary>
static class ScrollBlur
{
    const double FromSpeed = 900;     // DIP/s below which the page stays sharp (reading speed, a single notch)
    const double FullSpeed = 6000;    // DIP/s at which the blur is at its strongest
    const double Fall = 0.06;         // s: how fast the blur goes once the page slows down

    sealed class State
    {
        public double LastY = double.NaN;
        public long LastTicks;
        public double Speed, Shown;
        public bool Running;
        public TimeSpan? LastFrame;
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ScrollViewer, State> States = new();
    static Func<double> _max = () => 0;
    static bool _installed;

    /// <summary>Watches every scroll viewer of the program. <paramref name="maxRadius"/> gives the strongest blur (0 = off), asked at every move.</summary>
    public static void Install(Func<double> maxRadius)
    {
        _max = maxRadius;
        if (_installed) return;
        _installed = true;
        ScrollViewer.ScrollChangedEvent.AddClassHandler<ScrollViewer>((sv, e) => Moved(sv), handledEventsToo: true);
    }

    static void Moved(ScrollViewer sv)
    {
        var s = States.GetValue(sv, _ => new State());
        var now = Stopwatch.GetTimestamp();
        var y = sv.Offset.Y;
        if (!double.IsNaN(s.LastY))
        {
            var dt = (now - s.LastTicks) / (double)Stopwatch.Frequency;
            // a jump (to a verse, a new chapter) is not a movement: only steps that come frame after frame count
            if (dt is > 0.0005 and < 0.1) s.Speed += (Math.Abs(y - s.LastY) / dt - s.Speed) * 0.5;
        }
        s.LastY = y; s.LastTicks = now;
        if (_max() <= 0 && s.Shown == 0) return;
        if (!s.Running && s.Speed > FromSpeed)
        {
            s.Running = true; s.LastFrame = null;
            Motion.NextFrame(sv, t => Frame(sv, s, t));
        }
    }

    static void Frame(ScrollViewer sv, State s, TimeSpan now)
    {
        var dt = s.LastFrame is { } l ? Math.Clamp((now - l).TotalSeconds, 0.001, 0.05) : 1 / 60.0;
        s.LastFrame = now;
        // no new move since the last frame: the page is slowing down or stands
        var idle = (Stopwatch.GetTimestamp() - s.LastTicks) / (double)Stopwatch.Frequency;
        if (idle > 0.03) s.Speed *= Math.Exp(-dt / Fall);
        var max = _max();
        var want = max <= 0 ? 0 : max * Math.Clamp((s.Speed - FromSpeed) / (FullSpeed - FromSpeed), 0, 1);
        // follows quickly up, a little softer down
        s.Shown += (want - s.Shown) * (1 - Math.Exp(-dt / (want > s.Shown ? 0.025 : 0.05)));
        if (s.Shown < 0.25 && want == 0) s.Shown = 0;
        var target = sv.Presenter as Visual;
        if (target is not null)
        {
            // in half pixels: the picture is not made anew for every tiny change of the radius
            var r = Math.Round(s.Shown * 2) / 2;
            if (r <= 0) { if (target.Effect is not null) target.Effect = null; }
            else if (target.Effect is not ImmutableBlurEffect b || b.Radius != r) target.Effect = new ImmutableBlurEffect(r);
        }
        if (s.Shown > 0 && TopLevel.GetTopLevel(sv) is not null) Motion.NextFrame(sv, t => Frame(sv, s, t));
        else
        {
            s.Running = false; s.Shown = 0; s.Speed = 0;
            if (target is not null) target.Effect = null;
        }
    }
}
