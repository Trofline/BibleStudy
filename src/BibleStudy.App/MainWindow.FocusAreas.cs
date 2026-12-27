using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// Working without a mouse: F6 goes from area to area (the bar at the top, the tabs, the tools, the page, the side panel), Shift+F6 back.
/// From there Tab goes from button to button. Without F6, Tab keeps switching between two tabs (see <see cref="OnTabKey"/>).
/// </summary>
public partial class MainWindow
{
    void FocusArea(bool back)
    {
        Control[] all = [TopBar, TabBar, ReadBar, Home, WorkHost, ReaderScroll, SidePanel];
        var areas = all.Where(a => a.IsEffectivelyVisible && a.Bounds.Width > 1 && FirstFocusable(a) is not null).ToList();
        if (areas.Count == 0) return;
        var focused = FocusedControl() as Visual;
        var at = focused is null ? -1 : areas.FindIndex(a => a == focused || a.IsVisualAncestorOf(focused));
        var next = at < 0 ? (back ? areas.Count - 1 : 0) : (at + (back ? areas.Count - 1 : 1)) % areas.Count;
        FirstFocusable(areas[next])!.Focus(NavigationMethod.Tab);
    }

    static Control? FirstFocusable(Control area) =>
        area.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Focusable && c.IsTabStop && c.IsEffectivelyEnabled && c.IsEffectivelyVisible && c.Bounds.Width > 0);

    /// <summary>True when a button was reached with the keys (its focus frame shows): then Tab goes on to the next one.</summary>
    static bool ReachedWithKeys(object? focused) => focused is Control c && c is not ReaderTextBlock && c.Classes.Contains(":focus-visible");
}
