using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LiquidGlassAvaloniaUI;

namespace BibleStudy.App;

/// <summary>
/// The "Glassy Look" (settings, off by default): the pills of the top bar, the reading bar and, on the phone, the bottom bar become liquid
/// glass as in iOS 26: the content behind them is bent at the rim (refraction), split a little into its colors at the edge (chromatic
/// aberration), blurred and lifted, with a light edge that catches the light. The glass itself is not drawn here: it is the shader pipeline
/// of LiquidGlassAvaloniaUI (ThirdParty/LiquidGlass, MIT), a port of the Kyant/AndroidLiquidGlass approach to Avalonia's Skia renderer.
/// Apple's own Liquid Glass (SwiftUI .glassEffect / UIGlassEffect) exists only for native iOS views, not for a program drawn by Skia.
/// On the desktop the reading bar floats over the text, so the verses scroll under the glass; on the phone the bottom bar floats.
/// </summary>
public partial class MainWindow
{
    sealed record GlassWrap(GlassJelly Host, LiquidGlassSurface Glass, Control Inner, Thickness Margin, IDisposable Visible);

    readonly List<GlassWrap> _glassWraps = [];
    bool _glassOn, _glassFloatQueued;
    IDisposable? _readBarClear, _pNavClear;
    double _glassTop, _glassBottom;
    // what the floating phone bar had before (its own frame and color)
    Thickness _pNavMargin; IBrush? _pNavBackground; Thickness _pNavBorder;

    void InitGlassLook()
    {
        // (the variable is for trying the glass in tests and screenshots, as BIBLESTUDY_PHONE is for the phone layout)
        if (!_settings.GlassLookDefaulted) { _settings.GlassLook = true; _settings.GlassLookDefaulted = true; SaveSettings(); }
        // (1 or 0 forces it on or off, for tests and screenshots: drawn without a graphics card the glass takes seconds per frame)
        var force = Environment.GetEnvironmentVariable("BIBLESTUDY_GLASS");
        if (force is "1" or "0") _settings.GlassLook = force == "1";
        GlassLookCheck.IsChecked = _settings.GlassLook;
        GlassLookCheck.IsCheckedChanged += (_, _) => { _settings.GlassLook = GlassLookCheck.IsChecked == true; SaveSettings(); ApplyGlassLook(); };
        ActualThemeVariantChanged += (_, _) =>
        {
            foreach (var w in _glassWraps) Tint(w.Glass);
            // the bottom bar of the phone too: it kept the light tint when the app turned dark (a pale grey bar with faint labels)
            if (_pNav?.Child is GlassJelly { Child: LiquidGlassSurface bar }) Tint(bar);
            if (_glassOn) ApplyGlassCardStyle();
        };
        // whatever changes whether the reading bar or the phone bar can float: work that out again
        foreach (var c in new Control[] { TabBar, ReadBar, ParallelHeader, AudioBar, QueueBar, FocusBar, SidePanel, SideSplitter })
            c.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty || e.Property == BoundsProperty) QueueGlassFloat(); };
        // the panels of the program as they come from MainWindow.axaml (taken at the start, before code builds rows and lists of its own:
        // those may be moved or removed by their code, which must find them where it put them)
        _glassCandidates = this.GetLogicalDescendants().OfType<Control>().Where(IsGlassCandidate).Select(c => new WeakReference<Control>(c)).ToList();
        // only the buttons of the bars at the top move with the pointer, nothing in the panels, menus or pages
        GlassMagnet.Allowed = c => c.GetVisualAncestors().Any(a => a == TopBar || a == ReadBar);
        GlassMagnet.Install();
        GlassBubble.Enabled = () => _glassOn && _settings.Animations;
        InstallGlassPopups();
        ApplyGlassLook();
        StartGlassDiag();
    }

    List<WeakReference<Control>> _glassCandidates = [];

    /// <summary>Cards, pills, segmented tracks and labelled toggles of the static layout (not inside lists, not named: code works with those).</summary>
    static bool IsGlassCandidate(Control c)
    {
        var kind = c is Border b && (b.Classes.Contains("card") || b.Classes.Contains("pill") || b.Classes.Contains("segtrack"))
                || c is ToggleButton t && t.Classes.Contains("pillbtn");
        if (!kind || !string.IsNullOrEmpty(c.Name) || c.Parent is not Panel) return false;
        for (var x = c.Parent as Control; x is not null; x = x.Parent as Control)
            if (x is ItemsControl and not TabControl and not Menu) return false;
        return true;
    }

    Styles? _glassCardStyle;

    /// <summary>The look of glass for the cards of the panels: a rim that catches the light at the top left and fades, a soft shadow under it.</summary>
    void ApplyGlassCardStyle()
    {
        if (_glassCardStyle is not null) Styles.Remove(_glassCardStyle);
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        IBrush Rim() => new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(dark ? 70 : 230), 255, 255, 255), 0),
                new GradientStop(Color.FromArgb((byte)(dark ? 14 : 70), 255, 255, 255), 0.55),
                new GradientStop(Color.FromArgb((byte)(dark ? 34 : 140), 255, 255, 255), 1),
            },
        };
        var shadow = BoxShadows.Parse(dark ? "0 6 18 0 #50000000" : "0 6 18 0 #1C3C2A10");
        _glassCardStyle =
        [
            new Style(x => x.OfType<Border>().Class("glasscard")) { Setters = { new Setter(Border.BorderBrushProperty, Rim()), new Setter(Border.BorderThicknessProperty, new Thickness(1)), new Setter(Border.BoxShadowProperty, shadow) } },
            // the cards that the panels build in code (sections such as "Im selben Netzwerk", the large action tiles such as "Raum erstellen")
            new Style(x => x.OfType<Border>().Class("section")) { Setters = { new Setter(Border.BorderBrushProperty, Rim()), new Setter(Border.BorderThicknessProperty, new Thickness(1)), new Setter(Border.BoxShadowProperty, shadow) } },
            new Style(x => x.OfType<Border>().Class("card")) { Setters = { new Setter(Border.BorderBrushProperty, Rim()), new Setter(Border.BorderThicknessProperty, new Thickness(1)), new Setter(Border.BoxShadowProperty, shadow) } },
            new Style(x => x.OfType<Button>().Class("actiontile").Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"))
                { Setters = { new Setter(Avalonia.Controls.Presenters.ContentPresenter.BorderBrushProperty, Rim()), new Setter(Avalonia.Controls.Presenters.ContentPresenter.BorderThicknessProperty, new Thickness(1)), new Setter(Avalonia.Controls.Presenters.ContentPresenter.BoxShadowProperty, shadow) } },
            new Style(x => x.OfType<ToggleButton>().Class("glasscard")) { Setters = { new Setter(TemplatedControl.BorderBrushProperty, Rim()), new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)) } },
        ];
        // the work tabs: round pills, the open one a piece of glass (rim and ground) instead of a folder tab
        var ground = Res("BsSurface") ?? Brushes.Transparent;
        _glassCardStyle.Add(new Style(x => x.OfType<Button>().Class("wtab")) { Setters = { new Setter(Button.CornerRadiusProperty, new CornerRadius(15)), new Setter(Button.HeightProperty, 30.0), new Setter(Button.MarginProperty, new Thickness(0, 0, 4, 0)) } });
        _glassCardStyle.Add(new Style(x => x.OfType<Button>().Class("wtab").Class("active").Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"))
            { Setters = { new Setter(Avalonia.Controls.Presenters.ContentPresenter.BorderBrushProperty, Rim()), new Setter(Avalonia.Controls.Presenters.ContentPresenter.BorderThicknessProperty, new Thickness(1)), new Setter(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, ground) } });
        AddGlassControls(_glassCardStyle, dark, Rim, shadow);
        Styles.Add(_glassCardStyle);
        // the side panel: a sheet of glass that floats beside the text (rounded, a light rim, a shadow), its rail part of the sheet
        SidePanel.BorderBrush = Rim();
        SidePanel.BoxShadow = BoxShadows.Parse(dark ? "0 10 30 0 #60000000" : "0 10 30 0 #223C2A10");
    }

    /// <summary>
    /// The look of glass for the everyday controls of the pages (settings, panels, start page): cards and tiles, buttons, the "back" pill,
    /// text fields, drop-downs and the pills around them. A pane of glass on a plain ground has nothing behind it to bend, so it is drawn as
    /// glass reads to the eye: a sheen that is lighter at the top, a rim that catches the light at the top left, a soft shadow; on hover the
    /// pane gets denser. No real glass (no picture of the background), so it costs nothing per frame.
    /// The bars at the top keep their real glass: the pills there have their own styles and are not touched here.
    /// </summary>
    void AddGlassControls(Styles styles, bool dark, Func<IBrush> rim, BoxShadows shadow)
    {
        Color C(string key, Color fallback) => Res(key) is ISolidColorBrush b ? b.Color : fallback;
        static Color Mix(Color a, Color b, double t) => Color.FromArgb(a.A, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        static Color A(Color c, double alpha) => Color.FromArgb((byte)Math.Round(255 * alpha), c.R, c.G, c.B);
        IBrush Pane(Color c, double alpha = 0.94) => new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(A(Mix(c, Colors.White, dark ? 0.07 : 0.6), alpha), 0),
                new GradientStop(A(c, alpha), 0.6),
                new GradientStop(A(Mix(c, dark ? Colors.Black : Colors.White, dark ? 0.08 : 0.2), alpha * 0.96), 1),
            },
        };
        var card = C("BsCard", dark ? Color.Parse("#1C2129") : Color.Parse("#FFFDF8"));
        var inner = C("BsCardInner", C("BsSurface2", card));
        var surface2 = C("BsSurface2", card);
        var hover = Mix(surface2, dark ? Colors.White : Colors.Black, dark ? 0.08 : 0.06);
        var soft = C("BsAccentSoft", surface2);
        var small = BoxShadows.Parse(dark ? "0 2 8 0 #40000000" : "0 2 8 0 #143C2A10");
        static Selector Plain(Selector? x) => x.OfType<Button>().Not(y => y.Class("tool")).Not(y => y.Class("pillbtn")).Not(y => y.Class("primary")).Not(y => y.Class("toolx"))
            .Not(y => y.Class("picker")).Not(y => y.Class("caption")).Not(y => y.Class("rail")).Not(y => y.Class("seg")).Not(y => y.Class("ghost")).Not(y => y.Class("wtab"))
            .Not(y => y.Class("tinted")).Not(y => y.Class("actiontile")).Not(y => y.Class("aiexample")).Not(y => y.Class("aichatx"))
            .Not(y => y.Class("sectionhead")).Not(y => y.Class("listrow")).Not(y => y.Class("droprow")).Not(y => y.Class("link")).Not(y => y.Class("mini"))
            .Not(y => y.Class("setnav")).Not(y => y.Class("setvault")).Not(y => y.Class("setfold")).Not(y => y.Class("searchtile")).Not(y => y.Class("searchrow")).Not(y => y.Class("owntile")).Not(y => y.Class("ownrow"));
        Style S(Func<Selector?, Selector> sel, params (AvaloniaProperty p, object v)[] set)
        {
            var s = new Style(sel);
            foreach (var (p, v) in set) s.Setters.Add(new Setter(p, v));
            return s;
        }
        // the ground of the pages (settings, tools): a faint wash of the accent that rises from the bottom, so that the panes have something
        // to show through them and read as glass (from below: at the top the page meets the tab bar without an edge)
        var bg = C("BsBackground", dark ? Color.Parse("#111418") : Color.Parse("#F5F1E8"));
        var accent = C("BsAccent", Colors.Goldenrod);
        // (drawn with a little noise, so the faint run shows no steps: Dither)
        Dither.Ground(WorkHost, new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.3, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.7, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(bg, 0),
                new GradientStop(bg, 0.3),
                new GradientStop(Mix(bg, accent, dark ? 0.1 : 0.13), 0.75),
                new GradientStop(Mix(bg, accent, dark ? 0.2 : 0.24), 1),
            },
        }, b => { _workGround?.Dispose(); _workGround = WorkHost.SetValue(Panel.BackgroundProperty, b, Avalonia.Data.BindingPriority.Animation); });
        styles.AddRange(
        [
            // cards (the settings tiles are cards inside a button) and sections: a pane with a sheen
            S(x => x.OfType<Border>().Class("card"), (Border.BackgroundProperty, Pane(card, 0.8))),
            S(x => x.OfType<Border>().Class("section"), (Border.BackgroundProperty, Pane(card, 0.8))),
            // the pills inside cards (around drop-downs such as "Schließ-Animation")
            S(x => x.OfType<Border>().Class("card").Descendant().OfType<Border>().Class("pill"),
                (Border.BackgroundProperty, Pane(inner)), (Border.BorderBrushProperty, rim()), (Border.BorderThicknessProperty, new Thickness(1)), (Border.BoxShadowProperty, small)),
            // plain buttons ("Eigenen Kommentar einlesen …"): a small pane of glass, denser under the pointer
            S(x => Plain(x), (Button.BackgroundProperty, Pane(surface2)), (Button.BorderBrushProperty, rim()), (Button.CornerRadiusProperty, new CornerRadius(12))),
            S(x => Plain(x).Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"), (Avalonia.Controls.Presenters.ContentPresenter.BoxShadowProperty, small)),
            S(x => Plain(x).Class(":pointerover").Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"),
                (Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Pane(hover, 1)), (Avalonia.Controls.Presenters.ContentPresenter.BorderBrushProperty, rim())),
            // the tinted pills ("← Alle Einstellungen"): the accent tint as glass, with a rim
            S(x => x.OfType<Button>().Class("tinted"), (Button.BackgroundProperty, Pane(soft, 1)), (Button.BorderBrushProperty, rim()), (Button.BorderThicknessProperty, new Thickness(1))),
            S(x => x.OfType<Button>().Class("tinted").Class(":pointerover").Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"),
                (Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Pane(Mix(soft, dark ? Colors.White : Colors.Black, 0.06), 1)), (Avalonia.Controls.Presenters.ContentPresenter.BorderBrushProperty, rim())),
            // the chosen piece of a segmented choice (the program icon, the theme ...) sits as glass in its track
            // (not the conversations of the AI panel: a rim there would be a second frame inside the flat pill)
            S(x => x.OfType<Button>().Class("seg").Class("active").Not(y => y.Class("chattab")).Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"),
                (Avalonia.Controls.Presenters.ContentPresenter.BorderBrushProperty, rim()), (Avalonia.Controls.Presenters.ContentPresenter.BorderThicknessProperty, new Thickness(1)),
                (Avalonia.Controls.Presenters.ContentPresenter.BoxShadowProperty, small)),
            // text fields (the settings search, the search of the panels): a pane with a rim while not typed in (the focus keeps its accent glow)
            S(x => x.OfType<TextBox>().Not(y => y.Class("paper")).Not(y => y.Class(":focus")).Template().OfType<Border>().Name("PART_BorderElement"),
                (Border.BackgroundProperty, Pane(card)), (Border.BorderBrushProperty, rim()), (Border.BorderThicknessProperty, new Thickness(1)), (Border.BoxShadowProperty, small)),
            // drop-downs that stand alone (not inside a pill and not in the bars, whose pills are glass themselves)
            S(x => x.OfType<ComboBox>().Not(y => y.Class(":pointerover")).Template().OfType<Border>().Name("Background"),
                (Border.BackgroundProperty, Pane(surface2)), (Border.BorderBrushProperty, rim())),
            S(x => x.OfType<Border>().Class("pill").Descendant().OfType<ComboBox>().Template().OfType<Border>().Name("Background"),
                (Border.BackgroundProperty, Brushes.Transparent), (Border.BorderBrushProperty, Brushes.Transparent)),
        ]);
        // the start page of a phone scrolls far and often: its buttons get their shadow as a picture (PhoneShadow)
        if (AppPlatform.IsMobile) styles.Add(S(x => Plain(x.OfType<HomeView>().Descendant()).Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"),
            (Avalonia.Controls.Presenters.ContentPresenter.BoxShadowProperty, default(BoxShadows)), (PhoneShadow.ShadowProperty, small)));
        if (!_phone) AddSideIos(styles, dark, Plain, S, A, Mix);
    }

    /// <summary>
    /// The side panel as an iOS sidebar: its sheet a grouped ground with a faint wash of the accent, the cards on it grouped inset lists of a
    /// lighter material (large radius, a hairline that catches the light, a soft lift), and the controls in it as iOS draws them: capsule
    /// buttons and drop-downs of a tertiary fill without frames, search fields as filled rounded wells, the chosen piece of a segmented
    /// choice a raised white (dark: grey) capsule. Only looks (fills, radii, frames), no real glass, so it costs nothing per frame.
    /// </summary>
    void AddSideIos(Styles styles, bool dark, Func<Selector?, Selector> plain, Func<Func<Selector?, Selector>, (AvaloniaProperty p, object v)[], Style> s,
        Func<Color, double, Color> a, Func<Color, Color, double, Color> mix)
    {
        Color C(string key, Color fallback) => Res(key) is ISolidColorBrush b ? b.Color : fallback;
        var bg = C("BsBackground", dark ? Color.Parse("#0F1216") : Color.Parse("#F6F1E6"));
        var surface = C("BsSurface", dark ? Color.Parse("#161A20") : Color.Parse("#FFFCF6"));
        var accent = C("BsAccent", Colors.Goldenrod);
        Selector Side(Selector? x) => x.OfType<Border>().Name("SidePanel").Descendant();
        IBrush Solid(Color c) => new Avalonia.Media.Immutable.ImmutableSolidColorBrush(c);
        IBrush Hairline() => new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(255, 255, 255, 255), 0),
                new GradientStop(dark ? Color.FromArgb(10, 255, 255, 255) : Color.FromArgb(22, 60, 42, 16), 1),
            },
        };
        // grouped ground: a little darker than the groups in light (as systemGroupedBackground), the surface in dark, the accent faintly at the top
        var ground = dark ? mix(bg, surface, 0.4) : mix(bg, surface, 0.2);
        Dither.Ground(SidePanel, new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.2, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.8, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(mix(ground, accent, dark ? 0.07 : 0.08), 0),
                new GradientStop(ground, 0.35),
                new GradientStop(ground, 1),
            },
        }, b => SidePanel.Background = b);
        var group = dark ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(235, 255, 255, 255);
        var fill = dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(14, 60, 42, 16);
        var fillHover = dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(24, 60, 42, 16);
        // a lift that stays inside the gaps (a wide soft shadow is cut square by the edge of the scrolling list); dark iOS lifts by lightness, not by shadow
        var lift = dark ? default : BoxShadows.Parse("0 1 3 0 #103C2A10");
        var cp = (Func<Selector?, Selector> f) => (Selector? x) => f(x).Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter");
        styles.AddRange(
        [
            // the groups: inset lists of a lighter material with a large radius
            s(x => Side(x).OfType<Border>().Class("card"), [(Border.BackgroundProperty, Solid(group)), (Border.BorderBrushProperty, Hairline()), (Border.BorderThicknessProperty, new Thickness(0.75)), (Border.CornerRadiusProperty, new CornerRadius(20)), (Border.BoxShadowProperty, lift)]),
            s(x => Side(x).OfType<Border>().Class("section"), [(Border.BackgroundProperty, Solid(group)), (Border.BorderBrushProperty, Hairline()), (Border.BorderThicknessProperty, new Thickness(0.75)), (Border.CornerRadiusProperty, new CornerRadius(20)), (Border.BoxShadowProperty, lift)]),
            s(x => Side(x).OfType<Border>().Class("glasscard").Not(y => y.Class("pill")).Not(y => y.Class("segtrack")), [(Border.BackgroundProperty, Solid(group)), (Border.BorderBrushProperty, Hairline()), (Border.BorderThicknessProperty, new Thickness(0.75)), (Border.CornerRadiusProperty, new CornerRadius(20)), (Border.BoxShadowProperty, lift)]),
            // groups inside groups stay flat (no second lift)
            s(x => Side(x).OfType<Border>().Class("card").Descendant().OfType<Border>().Class("card"), [(Border.BoxShadowProperty, default(BoxShadows)), (Border.BackgroundProperty, Solid(fill))]),
            // the head of a section and the rows of a list lie flat in their group (as the cells of an iOS list), lit only under the pointer
            s(x => Side(x).OfType<Button>().Class("sectionhead"), [(Button.BackgroundProperty, Brushes.Transparent), (Button.BorderThicknessProperty, new Thickness(0)), (Button.CornerRadiusProperty, new CornerRadius(20)), (Button.PaddingProperty, new Thickness(14, 11)), (Button.HorizontalAlignmentProperty, Avalonia.Layout.HorizontalAlignment.Stretch), (Button.HorizontalContentAlignmentProperty, Avalonia.Layout.HorizontalAlignment.Stretch)]),
            s(x => Side(x).OfType<Button>().Class("listrow"), [(Button.BackgroundProperty, Solid(group)), (Button.BorderBrushProperty, Hairline()), (Button.BorderThicknessProperty, new Thickness(0.75)), (Button.CornerRadiusProperty, new CornerRadius(20)), (Button.PaddingProperty, new Thickness(14, 11)), (Button.HorizontalAlignmentProperty, Avalonia.Layout.HorizontalAlignment.Stretch), (Button.HorizontalContentAlignmentProperty, Avalonia.Layout.HorizontalAlignment.Stretch)]),
            s(x => Side(x).OfType<Button>().Class("listrow").Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"), [(Avalonia.Controls.Presenters.ContentPresenter.BoxShadowProperty, lift)]),
            s(cp(x => Side(x).OfType<Button>().Class("sectionhead").Class(":pointerover")), [(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Solid(fill)), (Avalonia.Controls.Presenters.ContentPresenter.BorderThicknessProperty, new Thickness(0))]),
            s(cp(x => Side(x).OfType<Button>().Class("listrow").Class(":pointerover")), [(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Solid(dark ? Color.FromArgb(34, 255, 255, 255) : Colors.White))]),
            // capsule buttons of a tertiary fill, no frame
            s(x => plain(Side(x)), [(Button.BackgroundProperty, Solid(fill)), (Button.BorderThicknessProperty, new Thickness(0)), (Button.CornerRadiusProperty, new CornerRadius(100)), (Button.PaddingProperty, new Thickness(14, 7))]),
            s(cp(x => plain(Side(x))), [(Avalonia.Controls.Presenters.ContentPresenter.BoxShadowProperty, default(BoxShadows))]),
            s(cp(x => plain(Side(x)).Class(":pointerover")), [(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Solid(fillHover)), (Avalonia.Controls.Presenters.ContentPresenter.BorderThicknessProperty, new Thickness(0))]),
            s(x => Side(x).OfType<Button>().Class("tinted"), [(Button.CornerRadiusProperty, new CornerRadius(100)), (Button.BorderThicknessProperty, new Thickness(0)), (Button.BackgroundProperty, Solid(a(accent, dark ? 0.2 : 0.14)))]),
            s(cp(x => Side(x).OfType<Button>().Class("tinted").Class(":pointerover")), [(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Solid(a(accent, dark ? 0.28 : 0.2)))]),
            // the pills of the panel (chips, toggles in a row): capsules of the same fill
            s(x => Side(x).OfType<Border>().Class("pill"), [(Border.BackgroundProperty, Solid(fill)), (Border.BorderThicknessProperty, new Thickness(0)), (Border.CornerRadiusProperty, new CornerRadius(100)), (Border.BoxShadowProperty, default(BoxShadows))]),
            s(x => Side(x).OfType<ToggleButton>().Class("pillbtn"), [(ToggleButton.CornerRadiusProperty, new CornerRadius(100))]),
            // search fields: a filled well with round corners, no frame until typed in
            s(x => Side(x).OfType<TextBox>().Not(y => y.Class("paper")).Not(y => y.Class(":focus")).Template().OfType<Border>().Name("PART_BorderElement"),
                [(Border.BackgroundProperty, Solid(fill)), (Border.BorderThicknessProperty, new Thickness(0)), (Border.BoxShadowProperty, default(BoxShadows)), (Border.CornerRadiusProperty, new CornerRadius(12))]),
            s(x => Side(x).OfType<TextBox>().Not(y => y.Class("paper")).Class(":focus").Template().OfType<Border>().Name("PART_BorderElement"), [(Border.CornerRadiusProperty, new CornerRadius(12))]),
            // drop-downs: capsules of the fill
            s(x => Side(x).OfType<ComboBox>(), [(ComboBox.CornerRadiusProperty, new CornerRadius(100))]),
            s(x => Side(x).OfType<ComboBox>().Not(y => y.Class(":pointerover")).Template().OfType<Border>().Name("Background"),
                [(Border.BackgroundProperty, Solid(fill)), (Border.BorderThicknessProperty, new Thickness(0)), (Border.CornerRadiusProperty, new CornerRadius(100))]),
            s(x => Side(x).OfType<ComboBox>().Class(":pointerover").Template().OfType<Border>().Name("Background"),
                [(Border.BackgroundProperty, Solid(fillHover)), (Border.BorderThicknessProperty, new Thickness(0)), (Border.CornerRadiusProperty, new CornerRadius(100))]),
            // segmented choices: a track of the fill, the chosen piece raised (white in light, grey in dark)
            s(x => Side(x).OfType<Border>().Class("segtrack"), [(Border.BackgroundProperty, Solid(fill)), (Border.BorderThicknessProperty, new Thickness(0)), (Border.CornerRadiusProperty, new CornerRadius(11)), (Border.BoxShadowProperty, default(BoxShadows))]),
            s(cp(x => Side(x).OfType<Border>().Class("segtrack").Descendant().OfType<Button>().Class("seg").Class("active")), [(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Solid(dark ? Color.Parse("#5A5E66") : Colors.White)),
                (Avalonia.Controls.Presenters.ContentPresenter.BoxShadowProperty, BoxShadows.Parse(dark ? "0 2 6 0 #50000000" : "0 1 4 0 #223C2A10")), (Avalonia.Controls.Presenters.ContentPresenter.CornerRadiusProperty, new CornerRadius(9)),
                (Avalonia.Controls.Presenters.ContentPresenter.BorderThicknessProperty, new Thickness(0))]),
            // the large action tiles (Notiz, Dokument, Kopieren …): as the controls of the iOS control center
            s(cp(x => Side(x).OfType<Button>().Class("actiontile")), [(Avalonia.Controls.Presenters.ContentPresenter.CornerRadiusProperty, new CornerRadius(18)), (Avalonia.Controls.Presenters.ContentPresenter.BorderBrushProperty, Hairline()), (Avalonia.Controls.Presenters.ContentPresenter.BorderThicknessProperty, new Thickness(0.75)),
                (Avalonia.Controls.Presenters.ContentPresenter.BoxShadowProperty, default(BoxShadows))]),
        ]);
    }

    /// <summary>Turns the side panel and the tab bar into glass, or back.</summary>
    void ApplyGlassChrome(bool on)
    {
        var sheet = on && !_phone;
        SidePanel.CornerRadius = sheet ? new CornerRadius(20) : default;
        SidePanel.ClipToBounds = sheet;
        if (sheet) SidePanel.BorderThickness = new Thickness(1);
        else
        {
            SidePanel.BorderThickness = new Thickness(1, 0, 0, 0);
            SidePanel.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
            Dither.Stop(SidePanel);
            SidePanel.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
            SidePanel.BoxShadow = default;
        }
        _railClear?.Dispose(); _railClear = null;
        if (sheet) _railClear = RailPane.SetValue(Border.BackgroundProperty, null, Avalonia.Data.BindingPriority.Animation);
        // the tab bar has no ground of its own: one surface with the page, the tabs are the glass on it
        _tabBarClear?.Dispose(); _tabBarClear = null;
        if (!on) { Dither.Stop(WorkHost); _workGround?.Dispose(); _workGround = null; }
        if (on) _tabBarClear = TabBar.SetValue(Border.BackgroundProperty, null, Avalonia.Data.BindingPriority.Animation);
        TabBar.BorderThickness = on ? new Thickness(0) : new Thickness(0, 0, 0, 1);
        TabBar.Padding = on ? new Thickness(16, 5, 16, 3) : new Thickness(16, 6, 16, 0);
        ApplySideMargin();
    }

    IDisposable? _railClear, _tabBarClear, _workGround;
    double SideGap => _glassOn && !_phone ? 8 : 0;

    static double GlassRadius(Control c) => c switch
    {
        Border { CornerRadius.TopLeft: > 0 } b => Math.Min(b.CornerRadius.TopLeft, 22),
        ToggleButton => 17,
        _ => 14,
    };

    /// <summary>Turns the glass on or off (after the setting, after the phone layout came or went).</summary>
    void ApplyGlassLook()
    {
        var want = _settings.GlassLook;
        if (want && !_glassOn)
        {
            foreach (var pill in TopBar.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("pill")).ToList()) Wrap(pill, 20, wobbly: true);
            // the reading bar floats over the verses: its glass is frosted and darkened (lightened) enough that its labels stay readable over text
            foreach (var pill in ReadBar.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("pill")).ToList()) Wrap(pill, 20, wobbly: true, frost: true);
            Wrap(ReadBtn, 17, wobbly: true, frost: true);
            // and every card, pill and segmented track of the panels (side panel, settings, start page): they lie on the plain ground of their
            // panel, where real glass has nothing to bend, so they get the look of glass (a light rim, a soft lift) without its cost: every piece
            // of real glass makes the window draw what is behind it again on every change, which pulled the frame rate down to 40 Hz
            foreach (var w in _glassCandidates)
                if (w.TryGetTarget(out var c)) c.Classes.Add("glasscard");
            ApplyGlassCardStyle();
        }
        else if (!want && _glassOn)
        {
            foreach (var w in _glassWraps.ToList()) Unwrap(w);
            _glassWraps.Clear();
            foreach (var w in _glassCandidates)
                if (w.TryGetTarget(out var c)) c.Classes.Remove("glasscard");
            if (_glassCardStyle is not null) { Styles.Remove(_glassCardStyle); _glassCardStyle = null; }
        }
        if (want != _glassOn)
        {
            // the reading bar has no ground of its own under glass (the text shows through between the pills, and clicks go through to it)
            // (above the bar's own resource color, which comes back after every theme change otherwise)
            _readBarClear?.Dispose(); _readBarClear = null;
            if (want) _readBarClear = ReadBar.SetValue(Border.BackgroundProperty, null, Avalonia.Data.BindingPriority.Animation);
            ReadBar.BorderThickness = want ? new Thickness(0) : new Thickness(0, 0, 0, 1);
        }
        if (want && !Styles.Contains(PopupsInside)) Styles.Add(PopupsInside);
        else if (!want) Styles.Remove(PopupsInside);
        _glassOn = want;
        Classes.Set("glass", want);
        ApplyGlassChrome(want);
        GlassMagnet.On = want && _settings.Animations;
        ApplyPhoneGlass();
        QueueGlassFloat();
    }

    /// <summary>The bottom bar of the phone: a floating glass capsule over the text (as the tab bar of iOS 26).</summary>
    void ApplyPhoneGlass()
    {
        if (_pNav is null) return;
        var wrapped = _pNav.Child is GlassJelly;
        var want = _glassOn && _phone;
        if (want && !wrapped)
        {
            _pNavMargin = _pNav.Margin; _pNavBackground = _pNav.Background; _pNavBorder = _pNav.BorderThickness;
            var inner = _pNav.Child!;
            _pNav.Child = null;
            FitReadingWash(inner, glass: true, 30);
            var glass = NewGlass(30, 6, frost: true);   // the same glass as the reading bar on the computer: it bends the text at its rim and splits it into colours (Elias: exactly as on the PC)
            // under the finger a bubble of lighter glass glides from tab to tab, as the tab bar of iOS (GlassBubble)
            glass.Content = new GlassBubble(inner);
            _pNav.Child = new GlassJelly { Child = glass, Wobbly = true };
            _pNav.Classes.Add("inglass");
            // (above its own resource color, which a theme change would bring back otherwise)
            _pNavClear = _pNav.SetValue(Border.BackgroundProperty, null, Avalonia.Data.BindingPriority.Animation);
            _pNav.BorderThickness = new Thickness(0);
            _pNav.Margin = new Thickness(14, 0, 14, 10);
        }
        else if (!want && wrapped && _pNav.Child is GlassJelly { Child: LiquidGlassSurface g } jelly)
        {
            var inner = g.Content is GlassBubble bubble ? bubble.Release() : (Control)g.Content!;
            g.Content = null; jelly.Child = null;
            _pNav.Child = inner;
            FitReadingWash(inner, glass: false);
            _pNav.Classes.Remove("inglass");
            _pNav.Margin = _pNavMargin; _pNav.BorderThickness = _pNavBorder;
            _pNavClear?.Dispose(); _pNavClear = null;
        }
    }

    /// <summary>A piece of glass; <paramref name="frost"/>: one that lies over text (the reading bar, menus) and must keep its own labels readable.</summary>
    LiquidGlassSurface NewGlass(double radius, double blur = 0.6, bool frost = false)
    {
        var g = new LiquidGlassInteractiveSurface
        {
            CornerRadius = new CornerRadius(radius),
            // the iOS look: the whole rim is a lens that bends and pulls in what is behind it (the bend reaches almost to the middle
            // of a pill), splits it into red, green and blue at the edge, a clear body with only a breath of blur, a bright rim
            RefractionHeight = radius * 0.55,
            RefractionAmount = radius * 1.7,
            DepthEffect = true,
            ChromaticAberration = true,
            BlurRadius = blur,
            Vibrancy = 1.7,
            HighlightEnabled = true,
            HighlightWidth = 1.0,
            HighlightBlurRadius = 0.5,
            HighlightOpacity = 0.9,
            HighlightAngle = 55,
            // pressed it grows and follows the finger like a drop of gel, with a light under the finger (LiquidGlassInteractiveSurface)
            InteractiveMaxScaleDip = 1.5,   // (it grew by 7 DIP and looked bloated, Elias)
            FollowDrag = !AppPlatform.IsMobile,   // (on the phone the bottom bar jumped about when the finger slid along it, Elias)
            ShadowEnabled = true,
            ShadowRadius = 18,
            ShadowOffset = new Vector(0, 5),
            Padding = new Thickness(0),
            ClipToBounds = false,
            Tag = frost ? FrostTag : null,
        };
        Tint(g);
        if (frost) { g.PointerEntered += (_, _) => Tint(g); g.PointerExited += (_, _) => Tint(g); }
        return g;
    }

    /// <summary>Light glass lifts what is behind it a little toward white, dark glass a little toward black (so labels stay readable).</summary>
    const string FrostTag = "frost", MenuTag = "menu";

    void Tint(LiquidGlassSurface g)
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var frost = Equals(g.Tag, FrostTag);
        // over text the glass has a ground of its own, light at rest (clear glass, the text behind bends at the rim) and denser under the
        // pointer, so the hovered button stands out and its label is easy to read (Elias: clear at rest, darker when the mouse is over it)
        var hover = frost && g.IsPointerOver;
        // a menu or drop-down is read, not looked through: nearly solid glass (Elias found the lighter one far too see-through)
        if (Equals(g.Tag, MenuTag))
        {
            // (a touch darker again, Elias: the ground of the context menu and the book picker)
            g.SurfaceColor = dark ? Color.FromArgb(246, 17, 16, 15) : Color.FromArgb(244, 243, 239, 232);
            g.Brightness = 0; g.ShadowColor = dark ? Color.FromArgb(110, 0, 0, 0) : Color.FromArgb(46, 60, 42, 16);
            return;
        }
        // (on the phone a touch clearer still than on the PC: the page should show through the bottom bar, Elias)
        var phone = AppPlatform.IsMobile || _phone;
        g.SurfaceColor = frost ? (hover ? (dark ? Color.FromArgb(205, 18, 17, 16) : Color.FromArgb(210, 248, 245, 240))
                                        : phone ? (dark ? Color.FromArgb(88, 22, 21, 20) : Color.FromArgb(96, 252, 250, 246))
                                        : (dark ? Color.FromArgb(118, 22, 21, 20) : Color.FromArgb(128, 252, 250, 246)))
                       : dark ? Color.FromArgb(40, 24, 22, 20) : Color.FromArgb(36, 255, 255, 255);
        g.Brightness = dark ? 0.0 : 0.04;
        g.ShadowColor = dark ? Color.FromArgb(90, 0, 0, 0) : Color.FromArgb(34, 60, 42, 16);
    }

    void Wrap(Control inner, double radius, bool wobbly = false, bool frost = false)
    {
        if (inner.Parent is not Panel parent) return;
        var glass = NewGlass(radius, frost ? 3 : 0.6, frost);
        // the glass takes the place of the control (its spot in the panel, its alignment and outer margin); the control sits inside
        // (only the glass of the bars at the top follows the pointer; the cards of the panels stand still)
        var host = new GlassJelly { Child = glass, Wobbly = wobbly };
        host.Margin = inner.Margin;
        host.HorizontalAlignment = inner.HorizontalAlignment;
        host.VerticalAlignment = inner.VerticalAlignment;
        DockPanel.SetDock(host, DockPanel.GetDock(inner));
        Grid.SetColumn(host, Grid.GetColumn(inner)); Grid.SetRow(host, Grid.GetRow(inner));
        Grid.SetColumnSpan(host, Grid.GetColumnSpan(inner)); Grid.SetRowSpan(host, Grid.GetRowSpan(inner));
        var index = parent.Children.IndexOf(inner);
        var margin = inner.Margin;
        parent.Children.RemoveAt(index);
        inner.Margin = default;
        // the groups of the bars get the gliding bubble under the button the pointer is over
        glass.Content = wobbly ? new GlassBubble(inner) : inner;
        parent.Children.Insert(index, host);
        // a pill the bar hid (too narrow) takes its glass with it
        var visible = inner.GetObservable(IsVisibleProperty).Subscribe(new Avalonia.Reactive.AnonymousObserver<bool>(v => host.IsVisible = v));
        _glassWraps.Add(new GlassWrap(host, glass, inner, margin, visible));
    }

    void Unwrap(GlassWrap w)
    {
        w.Visible.Dispose();
        if (w.Host.Parent is not Panel parent) return;
        var index = parent.Children.IndexOf(w.Host);
        parent.Children.RemoveAt(index);
        var bubble = w.Glass.Content as GlassBubble;
        w.Glass.Content = null; w.Host.Child = null;
        bubble?.Release();
        w.Inner.Margin = w.Margin;
        parent.Children.Insert(index, w.Inner);
    }

    /// <summary>While the Glassy Look is on, the popups of this window (menus, drop-down lists) run inside it instead of in windows of their own,
    /// so they can be glass over the page too: the card of a menu sits in liquid glass. (On the phone they are inside anyway.)</summary>
    static readonly Style PopupsInside = new(x => x.OfType<Popup>()) { Setters = { new Setter(Popup.ShouldUseOverlayLayerProperty, true) } };
    bool _glassPopupsInstalled;

    static readonly Dictionary<ComboBox, DateTime> _openDrops = [];

    void InstallGlassPopups()
    {
        if (_glassPopupsInstalled) return;
        _glassPopupsInstalled = true;
        // a drop-down whose page scrolls closes (as on Windows): its list would otherwise stay where it was, over the page, cut off at the
        // edge of the window, while the box it belongs to scrolls away
        // the list of a drop-down brings its chosen item into view when it opens; that request travels on through the box to the page
        // around it, which then jumped by a screen while the list stayed where it was put (Elias: the list over "Ansicht und Bewegung",
        // cut off at the bottom of the window). The list scrolls itself; the page must not move for it.
        RequestBringIntoViewEvent.AddClassHandler<ComboBox>((c, e) => { if (e.TargetObject is Visual t && t != c) e.Handled = true; });
        ComboBox.IsDropDownOpenProperty.Changed.AddClassHandler<ComboBox>((c, e) => { if (e.NewValue is true) _openDrops[c] = DateTime.UtcNow; else _openDrops.Remove(c); });
        ScrollViewer.ScrollChangedEvent.AddClassHandler<ScrollViewer>((sv, e) =>
        {
            // (only the page itself: the event of the list inside the drop-down travels on through the box to the page around it, and the list
            // closed under the finger as soon as it was scrolled, as if the entry under the finger had been chosen)
            if (_openDrops.Count == 0 || Math.Abs(e.OffsetDelta.Y) < 0.5 || !ReferenceEquals(e.Source, sv)) return;
            // (not in the first moments: opening may bring the box into view itself)
            foreach (var (c, at) in _openDrops.ToList())
                if ((DateTime.UtcNow - at).TotalMilliseconds > 350 && c.GetVisualAncestors().Contains(sv)) c.IsDropDownOpen = false;
        }, handledEventsToo: true);
        Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((popup, e) =>
        {
            // (not on a phone: there the glass of a menu let the Bible text show through so that a picker could hardly be read, Elias;
            // its menus and pickers keep their own solid card, as they are with the Glassy Look off)
            if (e.NewValue is not true || !_glassOn || AppPlatform.IsMobile || !popup.ShouldUseOverlayLayer || popup.Child is not Control card || card is LiquidGlassSurface) return;
            // a tooltip keeps its plain card (it runs inside the window too, so that clicks go through it)
            if (card is ToolTip) return;
            // (the popup of a flyout is not in the visual tree: its target is)
            if (TopLevel.GetTopLevel(popup.PlacementTarget ?? popup) != TopLevel.GetTopLevel(this)) return;   // on a phone this program is a view inside the TopLevel, not one itself
            var radius = card is Border b ? Math.Max(10, b.CornerRadius.TopLeft) : card is TemplatedControl tc ? Math.Max(10, tc.CornerRadius.TopLeft) : 12;
            popup.Child = null;
            // a menu is read, not looked through: frosted much more than a bar, the page behind only a soft glow (as the iOS menus)
            var glass = NewGlass(radius, 30);
            glass.Tag = MenuTag; Tint(glass);
            glass.ShadowRadius = 28; glass.ShadowOffset = new Vector(0, 10);
            glass.Content = card;
            popup.Child = glass;
            // the card loses its own ground (the glass is its ground now), above whatever color its template or code gave it
            // (dense enough that a menu over text reads like a page of its own: Elias found the lighter one hard to read)
            var clear = new SolidColorBrush(ActualThemeVariant == ThemeVariant.Dark ? Color.FromArgb(240, 19, 18, 17) : Color.FromArgb(238, 245, 241, 234));
            if (card is Border cb) cb.SetValue(Border.BackgroundProperty, clear, Avalonia.Data.BindingPriority.Animation);
            else if (card is TemplatedControl t) t.SetValue(TemplatedControl.BackgroundProperty, clear, Avalonia.Data.BindingPriority.Animation);
        });
    }

    void QueueGlassFloat()
    {
        if (_glassFloatQueued) return;
        _glassFloatQueued = true;
        Dispatcher.UIThread.Post(() => { _glassFloatQueued = false; UpdateGlassFloat(); }, DispatcherPriority.Background);
    }

    /// <summary>
    /// Lets the text run under the glass: the reading area reaches up under the reading bar (desktop) or down under the bottom bar (phone),
    /// and the reader leaves that much room before the first and after the last line. Not with bars between them (parallel columns,
    /// audio player, reading list) or in the split view, where the bar spans tabs that are not the reader.
    /// </summary>
    void UpdateGlassFloat()
    {
        double top = 0, bottom = 0;
        if (_glassOn)
        {
            if (!_phone && ReadBar.IsVisible && !_settings.SplitView && !_settings.FocusMode && !ParallelHeader.IsVisible)
                top = ReadBar.Bounds.Height;
            if (_phone && _pNav is { IsVisible: true } nav && !AudioBar.IsVisible && !QueueBar.IsVisible && !FocusBar.IsVisible)
                bottom = nav.Bounds.Height + nav.Margin.Top + nav.Margin.Bottom;
        }
        ReadBar.ZIndex = top > 0 ? 50 : 0;
        // the scroll bar of the text runs up under the floating bar: its last button (word study) keeps clear of it
        ReadBar.Padding = new Thickness(16, 7, top > 0 ? 30 : 16, 7);
        // with glass the side panel is a sheet that reaches up to the tab bar: the bars above the reader (tabs, reading
        // bar) end where it begins, and it takes their height (Elias: the sheet as high as the tabs)
        var side = _glassOn && !_phone && SidePanel.IsVisible && !_settings.FocusMode;
        var beside = side ? new Thickness(0, 0, SidePanel.Width + SideGap + (SideSplitter.IsVisible ? SideSplitter.Width : 0), 0) : default;
        double lift = 0;
        foreach (var bar in new Control[] { TabBar, ReadBar })
        {
            bar.Margin = beside;
            if (side && bar.IsVisible) lift += bar.Bounds.Height;
        }
        _sideLift = lift;
        ApplySideMargin();
        if (_pNav is not null) _pNav.ZIndex = bottom > 0 ? 50 : 0;
        MainArea.Margin = new Thickness(0, -top, 0, -bottom);
        // the other pages (start page, graph, map, time line, family tree, knowledge graph) do not leave that room themselves: their
        // ground runs on under the bar, their content ends above it (Elias: the list of the graph lay hidden behind the bottom bar)
        foreach (var pane in new UserControl[] { Home, GraphPane, MapPane, TimelinePane, FamilyPane, KnowledgePane, WonderPane })
            pane.Padding = new Thickness(0, 0, 0, bottom);
        // the cross-reference graph beside the text (phone): its column of books ends above the bar, else the last books (Acts to
        // Revelation) lay hidden behind it and one could not see how far it goes (Elias)
        ThreadPane.Margin = new Thickness(0, 0, 8, bottom);
        if (Math.Abs(top - _glassTop) < 0.5 && Math.Abs(bottom - _glassBottom) < 0.5) return;
        _glassTop = top; _glassBottom = bottom;
        FitReader();
    }
}
