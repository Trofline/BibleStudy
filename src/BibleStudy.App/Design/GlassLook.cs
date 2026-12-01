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
        ActualThemeVariantChanged += (_, _) => { foreach (var w in _glassWraps) Tint(w.Glass); if (_glassOn) ApplyGlassCardStyle(); };
        // whatever changes whether the reading bar or the phone bar can float: work that out again
        foreach (var c in new Control[] { TabBar, ReadBar, ParallelBar, ParallelHeader, AudioBar, QueueBar, FocusBar, SidePanel, SideSplitter })
            c.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty || e.Property == BoundsProperty) QueueGlassFloat(); };
        // the panels of the program as they come from MainWindow.axaml (taken at the start, before code builds rows and lists of its own:
        // those may be moved or removed by their code, which must find them where it put them)
        _glassCandidates = this.GetLogicalDescendants().OfType<Control>().Where(IsGlassCandidate).Select(c => new WeakReference<Control>(c)).ToList();
        // only the buttons of the bars at the top move with the pointer, nothing in the panels, menus or pages
        GlassMagnet.Allowed = c => c.GetVisualAncestors().Any(a => a == TopBar || a == ReadBar);
        GlassMagnet.Install();
        InstallGlassPopups();
        ApplyGlassLook();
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
        Styles.Add(_glassCardStyle);
        // the side panel: a sheet of glass that floats beside the text (rounded, a light rim, a shadow), its rail part of the sheet
        SidePanel.BorderBrush = Rim();
        SidePanel.BoxShadow = BoxShadows.Parse(dark ? "0 10 30 0 #60000000" : "0 10 30 0 #223C2A10");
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
            SidePanel.BoxShadow = default;
        }
        _railClear?.Dispose(); _railClear = null;
        if (sheet) _railClear = RailPane.SetValue(Border.BackgroundProperty, null, Avalonia.Data.BindingPriority.Animation);
        // the tab bar has no ground of its own: one surface with the page, the tabs are the glass on it
        _tabBarClear?.Dispose(); _tabBarClear = null;
        if (on) _tabBarClear = TabBar.SetValue(Border.BackgroundProperty, null, Avalonia.Data.BindingPriority.Animation);
        TabBar.BorderThickness = on ? new Thickness(0) : new Thickness(0, 0, 0, 1);
        TabBar.Padding = on ? new Thickness(16, 5, 16, 3) : new Thickness(16, 6, 16, 0);
        ApplySideMargin();
    }

    IDisposable? _railClear, _tabBarClear;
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
            var glass = NewGlass(30, 3, frost: true);   // clear enough that the text runs through and bends and splits at the rim, a touch of frost so the labels stay readable
            glass.Content = inner;
            _pNav.Child = new GlassJelly { Child = glass, Wobbly = true };
            _pNav.Classes.Add("inglass");
            // (above its own resource color, which a theme change would bring back otherwise)
            _pNavClear = _pNav.SetValue(Border.BackgroundProperty, null, Avalonia.Data.BindingPriority.Animation);
            _pNav.BorderThickness = new Thickness(0);
            _pNav.Margin = new Thickness(14, 0, 14, 10);
        }
        else if (!want && wrapped && _pNav.Child is GlassJelly { Child: LiquidGlassSurface g } jelly)
        {
            var inner = (Control)g.Content!;
            g.Content = null; jelly.Child = null;
            _pNav.Child = inner;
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
            g.SurfaceColor = dark ? Color.FromArgb(236, 26, 25, 24) : Color.FromArgb(240, 252, 250, 246);
            g.Brightness = 0; g.ShadowColor = dark ? Color.FromArgb(110, 0, 0, 0) : Color.FromArgb(46, 60, 42, 16);
            return;
        }
        g.SurfaceColor = frost ? (hover ? (dark ? Color.FromArgb(205, 18, 17, 16) : Color.FromArgb(210, 248, 245, 240))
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
        glass.Content = inner;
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
        w.Glass.Content = null; w.Host.Child = null;
        w.Inner.Margin = w.Margin;
        parent.Children.Insert(index, w.Inner);
    }

    /// <summary>While the Glassy Look is on, the popups of this window (menus, drop-down lists) run inside it instead of in windows of their own,
    /// so they can be glass over the page too: the card of a menu sits in liquid glass. (On the phone they are inside anyway.)</summary>
    static readonly Style PopupsInside = new(x => x.OfType<Popup>()) { Setters = { new Setter(Popup.ShouldUseOverlayLayerProperty, true) } };
    bool _glassPopupsInstalled;

    void InstallGlassPopups()
    {
        if (_glassPopupsInstalled) return;
        _glassPopupsInstalled = true;
        Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((popup, e) =>
        {
            if (e.NewValue is not true || !_glassOn || !(popup.ShouldUseOverlayLayer || AppPlatform.IsMobile) || popup.Child is not Control card || card is LiquidGlassSurface) return;
            // (the popup of a flyout is not in the visual tree: its target is)
            if (TopLevel.GetTopLevel(popup.PlacementTarget ?? popup) != this) return;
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
            var clear = new SolidColorBrush(ActualThemeVariant == ThemeVariant.Dark ? Color.FromArgb(225, 30, 28, 26) : Color.FromArgb(230, 252, 250, 246));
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
            if (!_phone && ReadBar.IsVisible && !_settings.SplitView && !_settings.FocusMode && !ParallelBar.IsVisible && !ParallelHeader.IsVisible)
                top = ReadBar.Bounds.Height;
            if (_phone && _pNav is { IsVisible: true } nav && !AudioBar.IsVisible && !QueueBar.IsVisible && !FocusBar.IsVisible)
                bottom = nav.Bounds.Height + nav.Margin.Top + nav.Margin.Bottom;
        }
        ReadBar.ZIndex = top > 0 ? 50 : 0;
        // with glass the side panel is a sheet that reaches up to the tab bar: the bars above the reader (tabs, reading bar, parallel
        // columns) end where it begins, and it takes their height (Elias: the sheet as high as the tabs)
        var side = _glassOn && !_phone && SidePanel.IsVisible && !_settings.FocusMode;
        var beside = side ? new Thickness(0, 0, SidePanel.Width + SideGap + (SideSplitter.IsVisible ? SideSplitter.Width : 0), 0) : default;
        double lift = 0;
        foreach (var bar in new Control[] { TabBar, ReadBar, ParallelBar })
        {
            bar.Margin = beside;
            if (side && bar.IsVisible) lift += bar.Bounds.Height;
        }
        _sideLift = lift;
        ApplySideMargin();
        if (_pNav is not null) _pNav.ZIndex = bottom > 0 ? 50 : 0;
        MainArea.Margin = new Thickness(0, -top, 0, -bottom);
        if (Math.Abs(top - _glassTop) < 0.5 && Math.Abs(bottom - _glassBottom) < 0.5) return;
        _glassTop = top; _glassBottom = bottom;
        FitReader();
    }
}
