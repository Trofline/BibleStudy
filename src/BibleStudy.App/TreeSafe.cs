using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// Avalonia takes a control out of the window by walking its children with a count it took at the start, and it moves the focus
/// away (LostFocus) and raises DetachedFromVisualTree in the middle of that walk. A handler that then adds or removes children
/// of a panel on the way out makes the walk run past the end: "Index was out of range" (issue #170), and the window is left
/// half taken down. Such handlers run here once the walk is done.
/// </summary>
static class TreeSafe
{
    /// <summary>Runs <paramref name="act"/> when <paramref name="c"/> loses the focus; right away, or after the control has left the window.</summary>
    public static void OnLeave(Control c, Action act) => c.LostFocus += (_, _) => AfterDetach(c, act);

    /// <summary>Right away while <paramref name="c"/> is in a window, else once the current change of the tree is over.</summary>
    public static void AfterDetach(Control c, Action act)
    {
        if (c.IsAttachedToVisualTree()) act();
        else Dispatcher.UIThread.Post(act);
    }
}
