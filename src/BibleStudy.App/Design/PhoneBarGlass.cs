using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using LiquidGlassAvaloniaUI;

namespace BibleStudy.App;

/// <summary>
/// The glass of the phone's bottom bar (Lesen, Suche, Werkzeuge …) in the Glassy Look. It is as dense as the bars on the computer: the
/// colour of the bar (BsSurface) at nearly full strength, with a soft blur. The clear glass let the Bible text run visibly behind the
/// labels; in the dark the bar turned pale grey and its symbols were hard to read (Elias: "on the PC it is darker and looks much better").
/// </summary>
public partial class MainWindow
{
    const string PhoneBarTag = "phonebar";

    /// <summary>Gives the bottom bar its dense glass whenever the Glassy Look wraps it (and again when the theme changes).</summary>
    void WatchPhoneBarGlass(Border nav)
    {
        void Apply()
        {
            if (nav.Child is not GlassJelly { Child: LiquidGlassSurface g }) return;
            g.Tag = PhoneBarTag;
            g.BlurRadius = Math.Max(g.BlurRadius, 14);
            Tint(g);
        }
        nav.PropertyChanged += (_, e) => { if (e.Property == Decorator.ChildProperty) Apply(); };
        ActualThemeVariantChanged += (_, _) => Apply();
    }

    /// <summary>Tints the glass of the bottom bar, when it is that glass (then true).</summary>
    bool TintPhoneBar(LiquidGlassSurface g)
    {
        if (!Equals(g.Tag, PhoneBarTag)) return false;
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var surface = (this.TryFindResource("BsSurface", ActualThemeVariant, out var r) && r is ISolidColorBrush b) ? b.Color : dark ? Color.Parse("#161A20") : Color.Parse("#FFFCF6");
        // fully covering: with even a few percent of see-through the lens pulled the verses below visibly into the labels
        g.SurfaceColor = Color.FromArgb(255, surface.R, surface.G, surface.B);
        g.Brightness = 0;
        g.ShadowColor = dark ? Color.FromArgb(120, 0, 0, 0) : Color.FromArgb(40, 60, 42, 16);
        return true;
    }
}
