using System.Collections.Concurrent;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// Soft scrolling with the mouse wheel on the desktop: a notch of the wheel no longer jumps the page by its step but glides there in a short
/// moment (about a sixth of a second), the way a page follows the finger on the phone. Further notches while it glides add to where it is
/// going, so fast scrolling covers the same distance as before and is never held back.
/// It takes over only plain vertical wheel turns over a scroll viewer that can move that way; Ctrl (zoom), Shift (sideways), controls that use
/// the wheel themselves (graphs, maps, drop-downs, number boxes) and anything that moves the page itself in between (a jump to a verse)
/// keep working as before.
/// </summary>
static class SmoothScroll
{
    const double Step = 50;        // DIP per notch, as Avalonia's own step
    const double Omega = 30;       // stiffness of the glide (1/s): a critically damped spring, there after ~0.18 s

    sealed class Glide
    {
        public required ScrollViewer Viewer;
        public double Target, Set, Speed;
        public TimeSpan? Last;
    }

    static readonly Dictionary<ScrollViewer, Glide> Running = [];
    static double _step = 1 / 120.0;   // running average of the time between frames (s)
    static readonly ConcurrentDictionary<Type, bool> OwnWheel = new();

    /// <summary>Hooks the wheel of a window; <paramref name="enabled"/> is asked at every turn (animations on, not the phone).</summary>
    public static void Install(TopLevel top, Func<bool> enabled)
    {
        top.AddHandler(InputElement.PointerWheelChangedEvent, (_, e) =>
        {
            if (e.Handled || !enabled() || e.KeyModifiers != KeyModifiers.None || Math.Abs(e.Delta.Y) < 1e-6 || Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y)) return;
            if (e.Source is not Visual source || Find(source, e.Delta.Y) is not { } sv) return;
            Turn(top, sv, e.Delta.Y);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>The innermost scroll viewer under the pointer that can still move in that direction; none if a control on the way uses the wheel itself.</summary>
    static ScrollViewer? Find(Visual source, double delta)
    {
        for (Visual? v = source; v is not null; v = v.GetVisualParent())
        {
            if (v is ScrollViewer sv)
            {
                var max = sv.Extent.Height - sv.Viewport.Height;
                if (max > 0.5 && sv.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled && !IsLogical(sv))
                {
                    var at = Running.TryGetValue(sv, out var g) ? g.Target : sv.Offset.Y;
                    if (delta > 0 ? at > 0.5 : at < max - 0.5) return sv;
                }
                continue;
            }
            if (v is not ScrollContentPresenter and not ScrollBar && v is InputElement && UsesWheel(v.GetType())) return null;
        }
        return null;
    }

    static bool IsLogical(ScrollViewer sv) => sv.Presenter?.Child is ILogicalScrollable { IsLogicalScrollEnabled: true };

    static bool UsesWheel(Type t) => OwnWheel.GetOrAdd(t, static t =>
    {
        var m = t.GetMethod("OnPointerWheelChanged", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(PointerWheelEventArgs)]);
        return m is not null && m.DeclaringType != typeof(InputElement);
    });

    /// <summary>For the frame probe: each glide step (the time it was computed for, the offset).</summary>
    public static Action<TimeSpan, double>? Trace;

    internal static void Turn(TopLevel top, ScrollViewer sv, double delta)
    {
        var max = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
        if (!Running.TryGetValue(sv, out var g) || Math.Abs(sv.Offset.Y - g.Set) > 1)
        {
            // a new glide (or the page was moved by something else meanwhile: start from where it is)
            g = new Glide { Viewer = sv, Target = sv.Offset.Y, Set = sv.Offset.Y };
            var first = Running.Count == 0;
            Running[sv] = g;
            if (first) Motion.NextFrame(sv, now => Frame(top, now));
        }
        g.Target = Math.Clamp(g.Target - delta * Step, 0, max);
    }

    static void Frame(TopLevel top, TimeSpan _)
    {
        foreach (var g in Running.Values.ToList())
        {
            var sv = g.Viewer;
            // moved by something else (a jump, a search hit, the keyboard) or gone: that wins
            if (Math.Abs(sv.Offset.Y - g.Set) > 1 || TopLevel.GetTopLevel(sv) is null) { Running.Remove(sv); continue; }
            // computed for the refresh of the screen this frame will be shown in, so every shown step has the same size (see FrameClock);
            // a second frame drawn for the same refresh shows the same place
            var at = FrameClock.Present();
            var real = g.Last is { } l ? Math.Min((at - l).TotalSeconds, 0.05) : _step;
            if (real <= 0) continue;
            g.Last = at;
            // the step of time is the running average of the frame times, not the time of this one frame: when a frame comes one refresh
            // late (measured on a 280 Hz screen: frames 3.6 and 7.1 ms apart, mixed), a step for the real time doubles and the next one
            // halves, and the text visibly stutters; with the average every frame moves the same amount (Elias: the probe that moves 4 px
            // every frame looked "extremely smooth", the wheel did not). The glide still ends at its place, only its pace follows the average.
            _step += (Math.Clamp(real, 0.002, 0.034) - _step) * 0.12;
            var dt = _step;
            var max = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
            g.Target = Math.Min(g.Target, max);
            // a spring, not an easing toward the target: the speed carries over from notch to notch, so fast turning of the wheel is one
            // even run instead of a burst at each notch that slows down before the next (that pulsing read as a low frame rate)
            var w = Omega / Motion.SlowMo;
            var y = g.Set; var v = g.Speed;
            var steps = (int)Math.Ceiling(dt / 0.002);
            for (var i = 0; i < steps; i++)
            {
                var h = dt / steps;
                v += (-w * w * (y - g.Target) - 2 * w * v) * h;
                y += v * h;
            }
            if (Math.Abs(g.Target - y) < 0.3 && Math.Abs(v) < 8) { y = g.Target; v = 0; }
            y = Math.Clamp(y, 0, max);
            g.Set = y; g.Speed = v;
            sv.Offset = new Vector(sv.Offset.X, y);
            Trace?.Invoke(at, y);
            if (y == g.Target) Running.Remove(sv);
        }
        if (Running.Count > 0) Motion.NextFrame(Running.Keys.First(), n => Frame(top, n));
    }
}
