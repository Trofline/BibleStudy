using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

/// <summary>
/// Finds what a person can never get to see or touch on a phone. Every list and page is scrolled to its start and to its end; there nothing may
///   BAR  lie under the bottom bar (it floats over the page with the Glassy Look),
///   END  reach below the edge that cuts it off, though the page is already scrolled to its end,
///   TOP  reach above the edge that cuts it off, though the page is scrolled to its start,
///   SIDE reach out of the screen sideways where nothing scrolls sideways,
///   HIT  be a button that a finger does not reach, because something else lies over it.
/// </summary>
static class Covered
{
    static readonly Rect Everything = new(-1e5, -1e5, 2e5, 2e5);

    /// <param name="layout">Lays the window out anew.</param>
    /// <param name="draw">Draws it, which hit testing needs; null: not looked for what lies over a button (the Glassy Look takes seconds to draw here).</param>
    public static List<string> Check(Visual window, Visual root, Visual? bar, Action layout, Action? draw)
    {
        // what is found only once was a page still being filled: it counts when it is there the second time too
        var first = Once(window, root, bar, layout, draw);
        return first.Count == 0 ? first : first.Intersect(Once(window, root, bar, layout, draw)).ToList();
    }

    static List<string> Once(Visual window, Visual root, Visual? bar, Action layout, Action? draw)
    {
        var found = new List<string>();
        Scroll(root, layout, toEnd: false);
        draw?.Invoke();
        Look(window, root, bar, atEnd: false, draw is not null, found);
        Scroll(root, layout, toEnd: true);
        draw?.Invoke();
        Look(window, root, bar, atEnd: true, draw is not null, found);
        Scroll(root, layout, toEnd: false);
        return found.Distinct().ToList();
    }

    static IEnumerable<ScrollViewer> Scrollers(Visual root) =>
        root.GetSelfAndVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.FindAncestorOfType<TextBox>() is null);

    static void Scroll(Visual root, Action layout, bool toEnd)
    {
        // (a list builds its rows as it is scrolled and learns its height by that: again until it stands still)
        for (var round = 0; round < 12; round++)
        {
            var moved = false;
            foreach (var s in Scrollers(root).ToList())
            {
                var to = toEnd ? Math.Max(0, s.Extent.Height - s.Viewport.Height) : 0;
                if (Math.Abs(s.Offset.Y - to) < 0.5) continue;
                s.Offset = new Vector(s.Offset.X, to); moved = true;
            }
            layout();
            if (!moved) return;
        }
    }

    static void Look(Visual window, Visual root, Visual? bar, bool atEnd, bool touches, List<string> found)
    {
        var barBox = bar is { IsEffectivelyVisible: true } ? Box(bar, window) : null;
        foreach (var c in root.GetVisualDescendants().OfType<Control>())
        {
            var touch = c is Button or ToggleButton or TextBox or ComboBox or Slider;
            if (!touch && c is not TextBlock { Text.Length: > 0 } || !c.IsEffectivelyVisible || c.Bounds.Width < 1 || c.Bounds.Height < 1) continue;
            if (c is RepeatButton || c.FindAncestorOfType<ScrollBar>() is not null || c.FindAncestorOfType<TextBox>() is not null || c.FindAncestorOfType<TextBlock>() is not null) continue;   // (a link inside a line of text belongs to it)
            if (Invisible(c) || Box(c, window) is not { } box) continue;
            var clip = Clip(c, window);
            if (clip.Width < 5 || clip.Height < 5) continue;          // folded to nothing on purpose (the bars of the desktop)
            var seen = box.Intersect(clip);
            if (touch && !Sideways(c) && (box.Right > clip.Right + 3 || box.X < clip.X - 3)) { found.Add($"SIDE  {What(c)}  {box.X:0}..{box.Right:0}, cut at {clip.X:0}..{clip.Right:0}"); continue; }
            if (box.Right < clip.X + 1 || box.X > clip.Right - 1) continue;   // further along a row that scrolls sideways
            // (a line of text has a few empty pixels below its letters)
            if (atEnd && box.Bottom > clip.Bottom + 3) { found.Add($"END  {What(c)}  {box.Bottom - clip.Bottom:0} px below {clip.Bottom:0}"); continue; }
            if (!atEnd && box.Y < clip.Y - 3) { found.Add($"TOP  {What(c)}  {clip.Y - box.Y:0} px above {clip.Y:0}"); continue; }
            if (seen.Width < 2 || seen.Height < 2) continue;
            if (atEnd && barBox is { } b && seen.Intersect(b) is { Width: > 1, Height: > 1 } under) { found.Add($"BAR  {What(c)}  {under.Height:0} px under the bottom bar"); continue; }
            if (!touches || !touch || !c.IsEffectivelyEnabled || !c.IsHitTestVisible || seen.Height < 12 || seen.Width < 12) continue;
            if (c.GetVisualAncestors().OfType<Control>().Any(a => !a.IsHitTestVisible)) continue;
            if (barBox is { } bb && bb.Contains(seen.Center)) continue;      // not at its end: it can be scrolled out
            if (((IInputElement)window).InputHitTest(seen.Center) is Visual hit && hit != c && !c.IsVisualAncestorOf(hit) && !hit.IsVisualAncestorOf(c)
                && (c.TemplatedParent is null || c.TemplatedParent != (hit as Control)?.TemplatedParent))
                found.Add($"HIT  {What(c)}  lies under {What((Control?)hit.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(x => x.Name is { Length: > 0 }) ?? (Control)hit)}, {Box(hit, window)} over {seen}");
        }
    }

    static bool Sideways(Visual v) => v.GetVisualAncestors().OfType<ScrollViewer>().Any(s => s.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled && s.Extent.Width > s.Viewport.Width + 1);

    static bool Invisible(Visual v) => v.GetSelfAndVisualAncestors().Any(a => a.Opacity < 0.05);

    static Rect? Box(Visual v, Visual window) => v.TransformToVisual(window) is { } m ? new Rect(v.Bounds.Size).TransformToAABB(m) : null;

    /// <summary>The part of the window in which the control can show: cut by every part around it that cuts off what reaches out.</summary>
    static Rect Clip(Visual v, Visual window)
    {
        var clip = Everything;
        foreach (var a in v.GetVisualAncestors())
        {
            if ((a.ClipToBounds || a is ScrollContentPresenter || a == window) && Box(a, window) is { } box) clip = clip.Intersect(box);
            if (a == window) break;
        }
        return clip;
    }

    static string What(Control c)
    {
        var text = c is TextBlock t ? t.Text : c is TextBox b ? b.PlaceholderText : c.GetVisualDescendants().OfType<TextBlock>().Select(x => x.Text).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? ToolTip.GetTip(c) as string;
        text = (text ?? "").ReplaceLineEndings(" ");
        return c.GetType().Name + (c.Name is { Length: > 0 } n ? "#" + n : "") + (text.Length > 0 ? $" \"{(text.Length > 40 ? text[..40] + "…" : text)}\"" : "");
    }
}
