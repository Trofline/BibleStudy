using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;

namespace BibleStudy.App;

/// <summary>
/// A row of buttons that wraps cleanly: the same gap between buttons and between lines, and a wrapped button starts flush left
/// under the first one. The gap comes from the panel, never from the buttons: a button's own margin (often "6 to the left")
/// pushed it in when it wrapped to a new line, and without a line gap the second line sat on the first.
/// </summary>
public class ButtonRow : WrapPanel
{
    public const double Gap = 8;

    public ButtonRow()
    {
        ItemSpacing = Gap;
        LineSpacing = Gap;
    }

    protected override void ChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        base.ChildrenChanged(sender, e);
        if (e.NewItems is null) return;
        foreach (var c in e.NewItems.OfType<Control>()) c.Margin = default;
    }
}
