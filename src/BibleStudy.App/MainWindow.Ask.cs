using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The questions of the program and the look its messages share: a card with a round sign at the left (what kind of message it is), the title, the
/// text and the buttons. A question lies over the dimmed window without a system title bar; what deletes is a red button.
/// </summary>
public partial class MainWindow
{
    const string IcoQuestion = "M2 12a10 10 0 1 0 20 0a10 10 0 1 0-20 0z M9.1 9a3 3 0 0 1 5.8 1c0 2-2.9 2.6-2.9 4 M12 17.5h.01";
    const string IcoCheck = "M20 6L9 17l-5-5";
    const string IcoBulb = "M9 18h6 M10 22h4 M12 2a7 7 0 0 0-4 12.7c.6.5 1 1.3 1 2.3h6c0-1 .4-1.8 1-2.3A7 7 0 0 0 12 2z";

    /// <summary>The round sign of a message, in a color of its own or (null) in the accent color.</summary>
    Border MessageSign(string icon, Color? color = null, double size = 32)
    {
        var glyph = new Icon { Data = Geo(icon), IconSize = Math.Round(size * 0.53), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var sign = new Border { Width = size, Height = size, CornerRadius = new(size / 2), Child = glyph, VerticalAlignment = VerticalAlignment.Top };
        if (color is { } c)
        {
            // on a dark ground the ink is lighter, so that the sign reads as well as on paper
            void Tint()
            {
                var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
                var ink = dark ? Color.FromRgb((byte)(c.R + (255 - c.R) * 0.45), (byte)(c.G + (255 - c.G) * 0.45), (byte)(c.B + (255 - c.B) * 0.45)) : c;
                sign.Background = new SolidColorBrush(ink, dark ? 0.2 : 0.13);
                glyph.SetValue(TextElement.ForegroundProperty, new SolidColorBrush(ink));
            }
            Tint();
            sign.ActualThemeVariantChanged += (_, _) => Tint();
        }
        else
        {
            sign.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccentSoft"));
            glyph.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        }
        return sign;
    }

    /// <summary>The ground every message lies on: a card with a hairline and a soft shadow.</summary>
    void MessageGround(Border card, double radius = 14)
    {
        card.CornerRadius = new(radius);
        card.BorderThickness = new(1);
        card.BoxShadow = BoxShadows.Parse("0 4 12 0 #1C000000, 0 16 40 -8 #38000000");
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
    }

    static HashSet<string>? _dangerButtons;

    /// <summary>A button of a question that takes something away for good.</summary>
    static bool IsDangerButton(string text) => (_dangerButtons ??=
        [L("Löschen"), L("Endgültig löschen"), L("Alles löschen"), L("Daten löschen"), L("Papierkorb leeren"), L("Leeren"), L("Entfernen"), L("Sicherung anlegen und löschen")]).Contains(text);

    /// <summary>A modal question with buttons; returns the index of the clicked button (-1 when closed).</summary>
    Task<int> AskAsync(string title, string text, params string[] buttons) => AskWithAsync(title, text, null, buttons);

    /// <summary>The same with something to choose between the text and the buttons.</summary>
    async Task<int> AskWithAsync(string title, string text, Control? choice, params string[] buttons)
    {
        var result = -1;
        var danger = buttons.Any(IsDangerButton);
        var win = new Window { Title = title, Width = 520, SizeToContent = SizeToContent.Height, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false };
        var row = new ButtonRow { HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 20, 0, 0) };
        for (var i = 0; i < buttons.Length; i++)
        {
            var k = i;
            var b = new Button { Content = buttons[i], MinWidth = 84, HorizontalContentAlignment = HorizontalAlignment.Center };
            if (IsDangerButton(buttons[i])) b.Classes.Add("destructive"); else if (i == 0) b.Classes.Add("primary");
            // Enter answers only a window with one button: the first of several is sometimes the far-reaching one ("delete")
            if (buttons.Length == 1) b.IsDefault = true;
            b.Click += (_, _) => { result = k; win.Close(); };
            row.Children.Add(b);
        }
        var red = Res("BsDanger") is ISolidColorBrush { Color: var d } ? d : Color.Parse("#C23A2B");
        var sign = danger ? MessageSign(TrashIcon, red, 40) : MessageSign(buttons.Length == 1 && choice is null ? IcoInfo : IcoQuestion, null, 40);
        var words = new StackPanel
        {
            Spacing = 8, Margin = new(16, 0, 0, 0),
            Children =
            {
                new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new(0, 7, 0, 0) },
                new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 21 },
            },
        };
        DockPanel.SetDock(sign, Dock.Left);
        var body = new StackPanel { Margin = new(22, 20, 22, 20), Children = { new DockPanel { Children = { sign, words } }, row } };
        if (choice is not null) { choice.Margin = new(0, 16, 0, 0); body.Children.Insert(1, choice); }
        win.Content = body;
        win.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; win.Close(); } };   // Esc: no answer, as the ✕ of the window
#if !MOBILE
        FloatQuestion(win, body);
        var dim = DimForQuestion();
        try { await ShowModalAsync(win); }
        finally { dim?.Invoke(); }
#else
        await ShowModalAsync(win);
#endif
        return result;
    }

#if !MOBILE
    /// <summary>The question as a card of its own: no system title bar, round corners and a shadow; it can be pulled aside by its ground.</summary>
    void FloatQuestion(Window win, Control body)
    {
        const double Air = 28;   // room for the shadow
        win.WindowDecorations = WindowDecorations.None;
        win.TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        win.Background = Brushes.Transparent;
        win.ShowInTaskbar = false;
        win.Content = null;
        var close = new Button { Classes = { "ghost" }, Content = new Icon { Data = Geo(IcoClose), IconSize = 14 }, Padding = new(7), Margin = new(0, 8, 8, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsTabStop = false };
        ToolTip.SetTip(close, L("Schließen"));
        Avalonia.Automation.AutomationProperties.SetName(close, L("Schließen"));
        close.Click += (_, _) => win.Close();
        body.Margin = new(22, 20, 22, 20);
        var card = new Border { Margin = new(Air), Child = new Panel { Children = { body, close } } };
        MessageGround(card, 18);
        if (body is StackPanel { Children: [DockPanel head, ..] }) head.Margin = new(0, 0, 26, 0);   // the title ends before the ✕
        win.Width = 500 + 2 * Air;
        win.Content = card;
        card.PointerPressed += (_, e) => { if (e.Source is Border or Panel or TextBlock && e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) win.BeginMoveDrag(e); };
        win.Opened += (_, _) =>
        {
            if (win.ActualTransparencyLevel != WindowTransparencyLevel.None) return;
            // a system that cannot show what lies behind a window: the card fills it, without the room for the shadow
            card.Margin = default; card.CornerRadius = default; card.BoxShadow = default; win.Width = 500;
            win.Background = Res("BsSurface");
        };
    }

    /// <summary>The window behind a question steps back; the result takes the veil away again.</summary>
    Action? DimForQuestion()
    {
        if (!EnsureNoticeHost() || _noticeHost is not { } host) return null;
        var veil = new Border { Background = Brushes.Black, Opacity = 0, IsHitTestVisible = false, ZIndex = 2000 };
        LiquidGlassAvaloniaUI.LiquidGlassBackdrop.SetIsExcludedFromCapture(veil, true);
        host.Children.Add(veil);
        var full = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? 0.45 : 0.28;
        if (!_settings.Animations) { veil.Opacity = full; return () => host.Children.Remove(veil); }
        veil.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = Motion.D(200) }];
        Dispatcher.UIThread.Post(() => veil.Opacity = full, DispatcherPriority.Background);
        return () => { veil.Opacity = 0; DispatcherTimer.RunOnce(() => host.Children.Remove(veil), Motion.Ms(220)); };
    }
#endif
}
