using Avalonia;
using Avalonia.Controls;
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
    sealed record GlassWrap(LiquidGlassSurface Glass, Control Inner, Thickness Margin, IDisposable Visible);

    readonly List<GlassWrap> _glassWraps = [];
    bool _glassOn, _glassFloatQueued;
    IDisposable? _readBarClear;
    double _glassTop, _glassBottom;
    // what the floating phone bar had before (its own frame and color)
    Thickness _pNavMargin; IBrush? _pNavBackground; Thickness _pNavBorder;

    void InitGlassLook()
    {
        GlassLookCheck.IsChecked = _settings.GlassLook;
        GlassLookCheck.IsCheckedChanged += (_, _) => { _settings.GlassLook = GlassLookCheck.IsChecked == true; SaveSettings(); ApplyGlassLook(); };
        ActualThemeVariantChanged += (_, _) => { foreach (var w in _glassWraps) Tint(w.Glass); };
        // whatever changes whether the reading bar or the phone bar can float: work that out again
        foreach (var c in new Control[] { ReadBar, ParallelBar, ParallelHeader, AudioBar, QueueBar, FocusBar })
            c.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty || e.Property == BoundsProperty) QueueGlassFloat(); };
        ApplyGlassLook();
    }

    /// <summary>Turns the glass on or off (after the setting, after the phone layout came or went).</summary>
    void ApplyGlassLook()
    {
        var want = _settings.GlassLook;
        if (want && !_glassOn)
        {
            foreach (var pill in TopBar.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("pill")).ToList()) Wrap(pill, 20);
            foreach (var pill in ReadBar.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("pill")).ToList()) Wrap(pill, 20);
            Wrap(ReadBtn, 17);
        }
        else if (!want && _glassOn)
        {
            foreach (var w in _glassWraps.ToList()) Unwrap(w);
            _glassWraps.Clear();
        }
        if (want != _glassOn)
        {
            // the reading bar has no ground of its own under glass (the text shows through between the pills, and clicks go through to it)
            // (above the bar's own resource color, which comes back after every theme change otherwise)
            _readBarClear?.Dispose(); _readBarClear = null;
            if (want) _readBarClear = ReadBar.SetValue(Border.BackgroundProperty, null, Avalonia.Data.BindingPriority.Animation);
            ReadBar.BorderThickness = want ? new Thickness(0) : new Thickness(0, 0, 0, 1);
        }
        _glassOn = want;
        Classes.Set("glass", want);
        ApplyPhoneGlass();
        QueueGlassFloat();
    }

    /// <summary>The bottom bar of the phone: a floating glass capsule over the text (as the tab bar of iOS 26).</summary>
    void ApplyPhoneGlass()
    {
        if (_pNav is null) return;
        var wrapped = _pNav.Child is LiquidGlassSurface;
        var want = _glassOn && _phone;
        if (want && !wrapped)
        {
            _pNavMargin = _pNav.Margin; _pNavBackground = _pNav.Background; _pNavBorder = _pNav.BorderThickness;
            var inner = _pNav.Child!;
            _pNav.Child = null;
            var glass = NewGlass(30, 7);   // a bar with labels over running text: more frost, as the iOS tab bar
            glass.Content = inner;
            _pNav.Child = glass;
            _pNav.ClearValue(Border.BackgroundProperty);
            _pNav.Background = null;
            _pNav.BorderThickness = new Thickness(0);
            _pNav.Margin = new Thickness(14, 0, 14, 10);
        }
        else if (!want && wrapped && _pNav.Child is LiquidGlassSurface g)
        {
            var inner = (Control)g.Content!;
            g.Content = null;
            _pNav.Child = inner;
            _pNav.Margin = _pNavMargin; _pNav.BorderThickness = _pNavBorder;
            _pNav.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        }
    }

    LiquidGlassSurface NewGlass(double radius, double blur = 3.5)
    {
        var g = new LiquidGlassSurface
        {
            CornerRadius = new CornerRadius(radius),
            // the iOS look: a lens rim that bends what is behind it, a slight color split at the edge, a little blur and lift
            RefractionHeight = Math.Min(12, radius * 0.6),
            RefractionAmount = 26,
            DepthEffect = true,
            ChromaticAberration = true,
            BlurRadius = blur,
            Vibrancy = 1.6,
            HighlightEnabled = true,
            HighlightWidth = 0.7,
            HighlightBlurRadius = 0.4,
            HighlightOpacity = 0.7,
            HighlightAngle = 55,
            ShadowEnabled = true,
            ShadowRadius = 18,
            ShadowOffset = new Vector(0, 5),
            Padding = new Thickness(0),
            ClipToBounds = false,
        };
        Tint(g);
        return g;
    }

    /// <summary>Light glass lifts what is behind it a little toward white, dark glass a little toward black (so labels stay readable).</summary>
    void Tint(LiquidGlassSurface g)
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        g.SurfaceColor = dark ? Color.FromArgb(70, 24, 22, 20) : Color.FromArgb(72, 255, 255, 255);
        g.Brightness = dark ? 0.0 : 0.04;
        g.ShadowColor = dark ? Color.FromArgb(90, 0, 0, 0) : Color.FromArgb(34, 60, 42, 16);
    }

    void Wrap(Control inner, double radius)
    {
        if (inner.Parent is not Panel parent) return;
        var glass = NewGlass(radius);
        // the glass takes the place of the control (its spot in the panel, its alignment and outer margin); the control sits inside
        glass.Margin = inner.Margin;
        glass.HorizontalAlignment = inner.HorizontalAlignment;
        glass.VerticalAlignment = inner.VerticalAlignment;
        DockPanel.SetDock(glass, DockPanel.GetDock(inner));
        Grid.SetColumn(glass, Grid.GetColumn(inner)); Grid.SetRow(glass, Grid.GetRow(inner));
        Grid.SetColumnSpan(glass, Grid.GetColumnSpan(inner)); Grid.SetRowSpan(glass, Grid.GetRowSpan(inner));
        var index = parent.Children.IndexOf(inner);
        var margin = inner.Margin;
        parent.Children.RemoveAt(index);
        inner.Margin = default;
        glass.Content = inner;
        parent.Children.Insert(index, glass);
        // a pill the bar hid (too narrow) takes its glass with it
        var visible = inner.GetObservable(IsVisibleProperty).Subscribe(new Avalonia.Reactive.AnonymousObserver<bool>(v => glass.IsVisible = v));
        _glassWraps.Add(new GlassWrap(glass, inner, margin, visible));
    }

    void Unwrap(GlassWrap w)
    {
        w.Visible.Dispose();
        if (w.Glass.Parent is not Panel parent) return;
        var index = parent.Children.IndexOf(w.Glass);
        parent.Children.RemoveAt(index);
        w.Glass.Content = null;
        w.Inner.Margin = w.Margin;
        parent.Children.Insert(index, w.Inner);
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
        if (_pNav is not null) _pNav.ZIndex = bottom > 0 ? 50 : 0;
        MainArea.Margin = new Thickness(0, -top, 0, -bottom);
        if (Math.Abs(top - _glassTop) < 0.5 && Math.Abs(bottom - _glassBottom) < 0.5) return;
        _glassTop = top; _glassBottom = bottom;
        FitReader();
    }
}
