using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The very first start, before anything is asked: four short pages with moving pictures that show what the program is for. "Skip" ends it at any
/// time, and the help page (and the command field) shows it again. After it come the card on using the reading text and the setup.
/// </summary>
public partial class MainWindow
{
    Control? _introLayer;
    TaskCompletionSource? _introClosed;
    Action<Key>? _introKey;

    /// <summary>The first start, once; returns when it is closed.</summary>
    async Task FirstIntroAsync()
    {
        if (_settings.IntroSeen) return;
        await ShowIntroAsync();
        if (_exiting) return;
        _settings.IntroSeen = true; SaveSettings();
        // the setup offers the translations: skipped at once, they may still be on their way
        for (var i = 0; i < 50 && _all.Count == 0 && !_exiting; i++) await Task.Delay(200);
    }

    Task ShowIntroAsync()
    {
        if (_introLayer is not null) return _introClosed?.Task ?? Task.CompletedTask;
        if (!EnsureNoticeHost()) return Task.CompletedTask;
        (string Title, string Text, Func<Control> Picture)[] pages =
        [
            (L("Willkommen bei BibleStudy"), L("Die Bibel lesen, verstehen und behalten: alles an einem Ort, kostenlos und ohne Konto."), () => new StartScene(7.25, Motion.Enabled() ? Motion.Strength : 0)),
            (L("Lesen und markieren"), L("Färbe Wörter und Verse ein und schreib deine Gedanken gleich dazu. Alles bleibt an seinem Vers."), () => new IntroPicture(IntroPicture.Kind.Mark)),
            (L("Zusammenhänge entdecken"), L("Querverweise, Wortstudien und Grundtext zeigen dir, wie die Bücher der Bibel miteinander sprechen."), () => new IntroPicture(IntroPicture.Kind.Links)),
            (L("Am PC und am Handy"), L("Deine Arbeit gehört dir und liegt auf deinem Gerät. Wenn du möchtest, gleichst du sie zwischen PC und Handy ab."), () => new IntroPicture(IntroPicture.Kind.Devices)),
        ];

        var stage = new Border { ClipToBounds = true };
        stage.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsBackground"));
        var title = new TextBlock { FontSize = 23, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        var text = new TextBlock { FontSize = 15, LineHeight = 22, Opacity = 0.82, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        var words = new StackPanel { Spacing = 8, Children = { title, text }, MaxWidth = 430 };
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var _ in pages)
        {
            var dot = new Border { Width = 7, Height = 7, CornerRadius = new(3.5) };
            dot.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccent"));
            dot.Transitions = Motion.Enabled() ? [new Avalonia.Animation.DoubleTransition { Property = WidthProperty, Duration = Motion.D(260), Easing = Motion.EaseOut }, new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = Motion.D(200) }] : null;
            dots.Children.Add(dot);
        }
        var skip = new Button { Content = L("Überspringen"), Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var next = new Button { Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, MinWidth = _phone ? 112 : 120, Height = _phone ? 44 : 38 };
        // the dots stay in the middle, however long the words on the buttons are
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*"), Children = { skip, dots, next } };
        Grid.SetColumn(dots, 1); Grid.SetColumn(next, 2);

        var body = new DockPanel();
        var card = new Border { ClipToBounds = true, Child = body };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        DockPanel.SetDock(bar, Dock.Bottom);
        body.Children.Add(bar);
        if (_phone)
        {
            // the whole screen: the picture above, the words below it
            bar.Margin = new(20, 12, 20, 20); words.Margin = new(24, 26, 24, 8); words.MinHeight = 170;
            DockPanel.SetDock(words, Dock.Bottom);
            body.Children.Add(words); body.Children.Add(stage);
        }
        else
        {
            card.Width = 580; card.MaxHeight = 560; card.CornerRadius = new(22); card.Margin = new(24); card.BorderThickness = new(1);
            card.HorizontalAlignment = HorizontalAlignment.Center; card.VerticalAlignment = VerticalAlignment.Center;
            card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
            card.BoxShadow = BoxShadows.Parse("0 14 44 0 #66000000");
            bar.Margin = new(24, 8, 24, 22); words.Margin = new(24, 24, 24, 14); words.MinHeight = 98; stage.Height = 270;
            DockPanel.SetDock(stage, Dock.Top);
            body.Children.Add(stage); body.Children.Add(new ScrollViewer { Content = words });
        }
        // a dimmed layer over the whole window: nothing behind it can be clicked
        var layer = new Grid { Background = new SolidColorBrush(Color.FromArgb(0x8C, 0, 0, 0)), ZIndex = 2500, Children = { card } };

        var page = -1;
        void Go(int to)
        {
            if (to < 0) return;
            if (to >= pages.Length) { CloseIntro(); return; }
            var first = page < 0; var way = to > page ? 1 : -1; page = to;
            (title.Text, text.Text) = (pages[page].Title, pages[page].Text);
            stage.Child = pages[page].Picture();
            for (var i = 0; i < dots.Children.Count; i++) { dots.Children[i].Width = i == page ? 22 : 7; dots.Children[i].Opacity = i == page ? 1 : 0.3; }
            next.Content = page == pages.Length - 1 ? L("Los geht’s") : L("Weiter");
            skip.IsVisible = page < pages.Length - 1;
            if (first) return;
            AnimateIn(stage.Child, way * 46, 0); AnimateIn(title, way * 26, 0, 30); AnimateIn(text, way * 26, 0, 70);
        }
        next.Click += (_, _) => Go(page + 1);
        skip.Click += (_, _) => CloseIntro();
        _introKey = key => { if (key == Key.Escape) CloseIntro(); else if (key is Key.Right or Key.Enter or Key.Space) Go(page + 1); else if (key == Key.Left) Go(page - 1); };
        AddHandler(KeyDownEvent, IntroKeys, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        if (_phone) WireIntroSwipe(card, by => Go(Math.Min(page + by, pages.Length - 1)));

        _introClosed = new TaskCompletionSource();
        _introLayer = layer;
        _noticeHost!.Children.Add(layer);
        Go(0);
        AnimateIn(card, 0, 26);
        DispatcherTimer.RunOnce(() => next.Focus(), TimeSpan.FromMilliseconds(60));
        return _introClosed.Task;
    }

    /// <summary>While the introduction lies over the window every key belongs to it (the arrows would turn the chapter behind it).</summary>
    void IntroKeys(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F4 && e.KeyModifiers.HasFlag(KeyModifiers.Alt)) return;
        e.Handled = true;
        _introKey?.Invoke(e.Key);
    }

    /// <summary>A phone: a swipe to the side turns the page.</summary>
    static void WireIntroSwipe(Control card, Action<int> turn)
    {
        Point? from = null;
        card.AddHandler(PointerPressedEvent, (_, e) => from = e.GetPosition(card), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        card.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (from is not { } start) return;
            from = null;
            var d = e.GetPosition(card) - start;
            if (Math.Abs(d.X) > 50 && Math.Abs(d.X) > 1.5 * Math.Abs(d.Y)) turn(d.X < 0 ? 1 : -1);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    void CloseIntro()
    {
        if (_introLayer is not { } layer) return;
        _introLayer = null; _introKey = null;
        RemoveHandler(KeyDownEvent, IntroKeys);
        layer.IsHitTestVisible = false;
        AnimateOut(layer, 0, 0, () => (layer.Parent as Panel)?.Children.Remove(layer));
        var closed = _introClosed; _introClosed = null;
        closed?.TrySetResult();
    }
}
