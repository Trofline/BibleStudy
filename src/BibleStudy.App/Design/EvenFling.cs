using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace BibleStudy.App;

/// <summary>
/// A page that glides on after a swipe moves the same distance at every refresh of the screen.
/// <para>
/// Avalonia's own glide (ScrollGestureRecognizer) moves the page at each frame by speed × the time since its last step, and it reads that time
/// from a stopwatch at the moment its job runs on the UI thread, not from the refresh the frame is shown in. That moment wanders by a few
/// milliseconds from frame to frame (whatever else the frame had to do), so the steps the screen shows grow and shrink by a third and more on a
/// 120 Hz phone: the text visibly stutters although no frame is lost (a friend's Galaxy S24 Ultra: "between 60 and 90 Hz, uneven, stutters").
/// The same was found with the mouse wheel on the desktop (<see cref="SmoothScroll"/>).
/// </para>
/// <para>
/// Here Avalonia keeps its glide (its speed, its slowing down, where it stops, the hand-over to an outer list), only the place of the page at each
/// step is set anew: the exact distance of that glide at the time of the screen refresh the frame belongs to (the display's own frame clock,
/// <see cref="FrameClock.Phone"/>), so every refresh moves the page by the same smoothly shrinking amount.
/// Pages with snap points and lists that scroll by items are left to Avalonia. BIBLESTUDY_EVENFLING=0 turns it off (to compare).
/// </para>
/// </summary>
static class EvenFling
{
    const double Resistance = 0.15;   // Avalonia: the speed falls to 15 % within each second (ScrollGestureRecognizer.InertialResistance)

    sealed class Glide
    {
        public required TopLevel Top;
        public required ScrollContentPresenter Presenter;
        public required int Id;
        public required Vector From, Speed;
        public required long StartedAt;      // Stopwatch, when the finger let go
        public TimeSpan? Zero;               // that moment on the frame clock
        public TimeSpan Frame;               // the refresh of the frame being made now
        public bool Done;
    }

    static Glide? _glide;
    static readonly HashSet<TopLevel> Installed = [];
    static readonly bool Off = Environment.GetEnvironmentVariable("BIBLESTUDY_EVENFLING") == "0";

    public static void Install(TopLevel top)
    {
        if (Off || !Installed.Add(top)) return;
        top.AddHandler(InputElement.ScrollGestureInertiaStartingEvent, (_, e) => Start(top, e), RoutingStrategies.Bubble, handledEventsToo: true);
        top.AddHandler(InputElement.ScrollGestureEvent, (_, e) => Step(e), RoutingStrategies.Bubble, handledEventsToo: true);
        top.AddHandler(InputElement.ScrollGestureEndedEvent, (_, e) => { if (_glide is { } g && g.Id == e.Id) Stop(); }, RoutingStrategies.Bubble, handledEventsToo: true);
        top.AddHandler(InputElement.PointerPressedEvent, (_, _) => Stop(), RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    static void Stop()
    {
        if (_glide is { } g) g.Done = true;
        _glide = null;
    }

    static void Start(TopLevel top, ScrollGestureInertiaStartingEventArgs e)
    {
        Stop();
        if (e.Source is not ScrollContentPresenter p || !Suits(p) || e.Inertia == default) return;
        var g = _glide = new Glide { Top = top, Presenter = p, Id = e.Id, From = p.Offset, Speed = e.Inertia, StartedAt = Stopwatch.GetTimestamp() };
        void Tick(TimeSpan frame)
        {
            var now = FrameClock.Phone(frame);
            if (g.Done) return;
            // the first frame: the time since the finger let go, put on the frame clock
            g.Zero ??= now - TimeSpan.FromMilliseconds(Math.Clamp(Stopwatch.GetElapsedTime(g.StartedAt).TotalMilliseconds, 0, 20));
            g.Frame = now;
            if ((now - g.Zero.Value).TotalSeconds > 6) { Stop(); return; }   // never runs on (Avalonia's glide has long stopped by then)
            top.RequestAnimationFrame(Tick);
        }
        top.RequestAnimationFrame(Tick);
    }

    /// <summary>Plain pixel scrolling only: snap points and lists that scroll by items keep Avalonia's own steps.</summary>
    static bool Suits(ScrollContentPresenter p) =>
        p.Child is not ILogicalScrollable { IsLogicalScrollEnabled: true }
        && p.VerticalSnapPointsType == SnapPointsType.None && p.HorizontalSnapPointsType == SnapPointsType.None;

    static void Step(ScrollGestureEventArgs e)
    {
        if (_glide is not { } g || g.Id != e.Id || g.Zero is not { } zero || !ReferenceEquals(e.Source, g.Presenter)) return;
        var p = g.Presenter;
        var t = Math.Max(0, (g.Frame - zero).TotalSeconds);
        // distance of a speed that falls to 15 % a second: v0 · (0.15^t − 1) / ln 0.15
        var gone = g.Speed * ((Math.Pow(Resistance, t) - 1) / Math.Log(Resistance));
        var x = p.Extent.Width > p.Viewport.Width ? Math.Clamp(g.From.X + gone.X, 0, p.Extent.Width - p.Viewport.Width) : p.Offset.X;
        var y = p.Extent.Height > p.Viewport.Height ? Math.Clamp(g.From.Y + gone.Y, 0, p.Extent.Height - p.Viewport.Height) : p.Offset.Y;
        var at = new Vector(x, y);
        // something else moved the page meanwhile (a jump to a verse): that wins, the glide ends as Avalonia ends it
        if (Math.Abs(p.Offset.X - at.X) > 200 || Math.Abs(p.Offset.Y - at.Y) > 200) { Stop(); return; }
        if (at != p.Offset) p.SetCurrentValue(ScrollContentPresenter.OffsetProperty, at);
    }
}
