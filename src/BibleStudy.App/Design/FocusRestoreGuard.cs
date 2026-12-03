using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// Keeps the page where it is when the focus only comes back.
/// When a window closes (a color picker, a question), a context menu or drop-down closes, or one returns to the program from another one,
/// Avalonia gives the focus back to the control that had it last. A scroll viewer then scrolls that control into view, wherever it is:
/// a check box clicked long ago further down the page pulled the page away from where one was working (Elias: "removed a color in the
/// settings and the view jumped all the way, I had to scroll back up"; it happened all over the program, now and then).
/// The focus still comes back; only the scrolling to it is left out. A focus moved on purpose (Tab, arrow keys, a click, or code that
/// focuses another control) still scrolls as before.
/// </summary>
static class FocusRestoreGuard
{
    // the control each window had focused last (outside its popups)
    static readonly ConditionalWeakTable<TopLevel, WeakReference<Control>> Last = new();
    static Control? _restored;
    static bool _installed;

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        InputElement.GotFocusEvent.AddClassHandler<Control>(OnGotFocus, RoutingStrategies.Bubble, handledEventsToo: true);
        Control.RequestBringIntoViewEvent.AddClassHandler<Control>(OnBringIntoView, RoutingStrategies.Bubble);
    }

    static void OnGotFocus(Control c, FocusChangedEventArgs e)
    {
        if (!ReferenceEquals(c, e.Source) || InPopup(c) || TopLevel.GetTopLevel(c) is not { } top) return;
        // the same control again, without Tab or a click: the focus is only given back
        if (e.NavigationMethod == NavigationMethod.Unspecified && Last.TryGetValue(top, out var w) && w.TryGetTarget(out var before) && ReferenceEquals(before, c))
        {
            _restored = c;
            Dispatcher.UIThread.Post(() => { if (ReferenceEquals(_restored, c)) _restored = null; }, DispatcherPriority.Background);
        }
        Last.AddOrUpdate(top, new WeakReference<Control>(c));
    }

    static void OnBringIntoView(Control c, RequestBringIntoViewEventArgs e)
    {
        if (_restored is not { } r || !ReferenceEquals(c, e.Source)) return;
        if (ReferenceEquals(c, r) || c.GetVisualAncestors().Contains(r)) e.Handled = true;
    }

    static bool InPopup(Control c) => c is ContextMenu || TopLevel.GetTopLevel(c) is PopupRoot || c.GetVisualAncestors().Any(a => a is OverlayPopupHost or PopupRoot);
}
