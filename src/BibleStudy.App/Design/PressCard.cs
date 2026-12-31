using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// A card, tile or color dot that is pressed like a button but drawn as a plain border. The mouse and the finger keep their own handlers;
/// this adds the rest: Tab reaches it, Enter and Space press it, the arrow keys go to its neighbours, and a screen reader calls it a button.
/// </summary>
public class PressCard : Border
{
    protected override Type StyleKeyOverride => typeof(Border);

    /// <summary>What Enter, Space and a screen reader do.</summary>
    public Action? Act;
    /// <summary>What Ctrl and Enter do (⌘ on a Mac), where a click with Ctrl means something else.</summary>
    public Action? CtrlAct;

    public PressCard() { Focusable = true; Classes.Add("presscard"); }

    /// <summary>Tab stops once at these cards, not at each of them; the arrow keys go through them.</summary>
    public static T Group<T>(T panel) where T : Panel
    {
        KeyboardNavigation.SetTabNavigation(panel, KeyboardNavigationMode.Once);
        return panel;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Source != this) return;
        if (e.Key is Key.Enter or Key.Space)
        {
            if (e.KeyModifiers == KeyModifiers.None && Act is { } act) { e.Handled = true; Run(act); }
            else if (e.KeyModifiers == Mods.Ctrl && CtrlAct is { } ctrl) { e.Handled = true; Run(ctrl); }
        }
        else if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Left or Key.Right or Key.Up or Key.Down && Neighbour(e.Key) is { } next)
        {
            e.Handled = true;
            next.Focus(NavigationMethod.Directional);
        }
    }

    /// <summary>The press often builds the row anew (another color is chosen now): the focus then goes to the card that took this place.</summary>
    void Run(Action act)
    {
        var panel = Parent as Panel;
        var at = panel?.Children.IndexOf(this) ?? -1;
        act();
        Dispatcher.UIThread.Post(() =>
        {
            if (this.IsAttachedToVisualTree() || panel is null || !panel.IsAttachedToVisualTree() || at >= panel.Children.Count) return;
            if (TopLevel.GetTopLevel(panel)?.FocusManager?.GetFocusedElement() is PressCard or TextBox) return;
            panel.Children[at].Focus(NavigationMethod.Tab);
        }, DispatcherPriority.Background);
    }

    PressCard? Neighbour(Key key)
    {
        if (Parent is not Panel panel) return null;
        var cards = panel.Children.OfType<PressCard>().Where(c => c.IsVisible).ToList();
        var at = cards.IndexOf(this);
        if (key == Key.Left) return at > 0 ? cards[at - 1] : null;
        if (key == Key.Right) return at + 1 < cards.Count ? cards[at + 1] : null;
        // the nearest row above or below, and there the card that lies closest
        var rows = cards.Where(c => key == Key.Up ? c.Bounds.Center.Y < Bounds.Top : c.Bounds.Center.Y > Bounds.Bottom).ToList();
        return rows.OrderBy(c => Math.Abs(c.Bounds.Center.Y - Bounds.Center.Y)).ThenBy(c => Math.Abs(c.Bounds.Center.X - Bounds.Center.X)).FirstOrDefault();
    }

    sealed class Peer(PressCard owner) : ControlAutomationPeer(owner), IInvokeProvider
    {
        public void Invoke() => owner.Run(() => owner.Act?.Invoke());
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetClassNameCore() => "Button";
        protected override bool IsContentElementCore() => true;
        protected override bool IsControlElementCore() => true;
        protected override string? GetNameCore() => AutomationProperties.GetName(owner) is { Length: > 0 } name ? name : Spoken.NameOf(owner);
    }
}
