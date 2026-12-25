using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// A touch is a scroll as often as it is a tap: acting when the finger goes down selects things the user only wanted to scroll past.
/// For a finger the action therefore waits until it lifts, on the spot where it went down; if it moved (a scroll) or stayed long (a long press,
/// which has its own meaning) nothing happens. A mouse and a pen act at the press, as before.
/// </summary>
static class TouchTap
{
    const double Slop = 9;          // how far a finger may wander and still be a tap (device-independent pixels)
    const long LongMs = 650;        // longer than this is no tap

    /// <summary>
    /// How long a finger rests before a long press counts (the verse menu, the menu of a row). Avalonia waits only 300 ms: an older hand that
    /// is not quick, or a thumb laid down to scroll, opened a menu all the time. iOS and Android wait about 500 ms; a little more is calmer.
    /// </summary>
    public const int HoldMs = 800;

    /// <summary>
    /// How long a finger rests on running text (a commentary, an answer, a lexicon entry) before its small menu with "copy" comes: the thumb
    /// lies on such text most of the time while reading and scrolling, and copying is rare there.
    /// </summary>
    public const int HoldTextMs = 1500;

    /// <summary>
    /// False once the finger scrolls the page (or has lifted). The page takes the finger after only a few pixels, and from then on neither its
    /// moves nor its lifting reach the handlers of the window: a long press that waits for them alone would still open its menu in mid-scroll.
    /// </summary>
    public static bool StillRests(IPointer finger) => finger.Captured is not null;

    static bool _slipGuard;

    /// <summary>
    /// The entry of a list, a drop-down or a menu is chosen by a tap, never by a swipe that ends on it. Avalonia looks only at where the finger
    /// lifts: a list that cannot scroll further that way (its top, its end, a short menu) does not take the finger, and the entry that
    /// was under it was chosen although the finger had moved.
    /// </summary>
    public static void InstallSlipGuard()
    {
        if (_slipGuard) return;
        _slipGuard = true;
        IPointer? finger = null;
        Point down = default;
        void Down(PointerPressedEventArgs e) { if (e.Pointer.Type == PointerType.Touch) { finger = e.Pointer; down = e.GetPosition(null); } }
        void Up(Control entry, PointerReleasedEventArgs e)
        {
            if (e.Pointer != finger || e.Source is not Visual source) return;
            // a button inside an entry keeps its own way (it would stay pressed)
            if (source.GetSelfAndVisualAncestors().TakeWhile(v => v != entry).Any(v => v is Button)) return;
            var p = e.GetPosition(null);
            if (Math.Abs(p.X - down.X) > Slop || Math.Abs(p.Y - down.Y) > Slop) e.Handled = true;
        }
        InputElement.PointerPressedEvent.AddClassHandler<ListBoxItem>((_, e) => Down(e), RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerPressedEvent.AddClassHandler<MenuItem>((_, e) => Down(e), RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerReleasedEvent.AddClassHandler<ListBoxItem>(Up, RoutingStrategies.Tunnel);
        InputElement.PointerReleasedEvent.AddClassHandler<MenuItem>(Up, RoutingStrategies.Tunnel);
        // A finger inside a popup (the list of a drop-down, a menu) never scrolls the page behind it. At its top or end the list lets the finger
        // go on to the page, which moved away under the list, and the drop-down closed. The page is around the popup on the way of the
        // event, so gestures stop here for the press (the page does not begin to follow the finger) and go on for the moves (the list does).
        IPointer? held = null;
        InputElement.PointerPressedEvent.AddClassHandler<Popup>((_, e) => { if (e.Pointer.Type == PointerType.Touch) { held = e.Pointer; e.PreventGestureRecognition(); } }, RoutingStrategies.Bubble, handledEventsToo: true);
        InputElement.PointerMovedEvent.AddClassHandler<Popup>((_, e) =>
        {
            if (held is null || e.Pointer != held) return;
            held = null;   // once: later moves may be held back on purpose (a row that moves sideways, see InstallAxisLock)
            if (e.Pointer is Pointer p) p.IsGestureRecognitionSkipped = false;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>Like <c>PointerPressed +=</c>, but for a finger only after it lifted without having moved.</summary>
    public static void OnPress(this InputElement control, EventHandler<PointerPressedEventArgs> handler)
    {
        control.PointerPressed += (sender, e) =>
        {
            if (e.Pointer.Type != PointerType.Touch) { handler(sender, e); return; }
            Defer(control, e, () => handler(sender, e));
        };
    }

    /// <summary>Runs <paramref name="act"/> when the touch of <paramref name="e"/> lifts without a scroll; nothing happens if it moved or was held.</summary>
    public static void Defer(Visual from, PointerPressedEventArgs e, Action act, long maxMs = LongMs)
    {
        if (TopLevel.GetTopLevel(from) is not { } top) { act(); return; }
        var start = e.GetPosition(top);
        var pointer = e.Pointer;
        var begin = Environment.TickCount64;

        void Stop()
        {
            top.RemoveHandler(InputElement.PointerReleasedEvent, Up);
            top.RemoveHandler(InputElement.PointerMovedEvent, Move);
        }
        void Move(object? s, PointerEventArgs a)
        {
            if (a.Pointer != pointer) return;
            var p = a.GetPosition(top);
            if (Math.Abs(p.X - start.X) > Slop || Math.Abs(p.Y - start.Y) > Slop) Stop();
        }
        void Up(object? s, PointerReleasedEventArgs a)
        {
            if (a.Pointer != pointer) return;
            Stop();
            var p = a.GetPosition(top);
            if (Math.Abs(p.X - start.X) > Slop || Math.Abs(p.Y - start.Y) > Slop || Environment.TickCount64 - begin > maxMs) return;
            act();
        }
        top.AddHandler(InputElement.PointerReleasedEvent, Up, RoutingStrategies.Tunnel, handledEventsToo: true);
        top.AddHandler(InputElement.PointerMovedEvent, Move, RoutingStrategies.Tunnel, handledEventsToo: true);
    }
}

/// <summary>The key that does what Ctrl does on Windows: Ctrl there, ⌘ (Meta) on a Mac.</summary>
static class Mods
{
    public static readonly KeyModifiers Ctrl = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
}
