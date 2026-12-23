using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// Sliding selection (design system, docs/design-system.md): in the rail and in every segmented control the chosen item does not simply light up;
/// a pill slides on a spring from the old item to the new one and takes its size, as the segmented control of iOS does.
/// </summary>
public partial class MainWindow
{
    readonly Dictionary<Panel, Border> _glides = [];

    /// <summary>
    /// Puts a sliding pill under the buttons of <paramref name="items"/>, which sits as the child of <paramref name="track"/>.
    /// <paramref name="thumbClass"/>: "segthumb" (white lifted pill), "chatthumb" (flat pill without a track) or "railthumb" (soft accent).
    /// </summary>
    void AddGlide(Decorator track, Panel items, string thumbClass)
    {
        if (_glides.ContainsKey(items)) return;
        var thumb = new Border { Classes = { thumbClass }, Opacity = 0 };
        track.Child = null;
        track.Child = new Panel { Classes = { "glide" }, Children = { thumb, items } };
        _glides[items] = thumb;
        items.SizeChanged += (_, _) => UpdateGlide(items, animate: false);
    }

    /// <summary>Moves the pill of <paramref name="items"/> under its button with the class "active" (after the layout, so the place is known).</summary>
    void UpdateGlide(Panel items, bool animate = true)
    {
        if (!_glides.TryGetValue(items, out var thumb)) return;
        Dispatcher.UIThread.Post(() =>
        {
            var active = items.Children.OfType<Button>().FirstOrDefault(b => b.IsVisible && b.Classes.Contains("active"));
            if (active is null || thumb.Parent is not Visual host || active.TranslatePoint(default, host) is not { } p) { thumb.Opacity = 0; return; }
            Motion.Glide(thumb, new Rect(p, active.Bounds.Size), animate);
        }, DispatcherPriority.Loaded);
    }
}
