using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The first time the reading text is open on a phone, a small card says how it is used: what a tap, a long press and dragging do, on the
/// words and on the verse number. On a phone none of this can be seen (there is no right click and no pointer), so without it a newcomer
/// finds the verse menu only by chance. It comes once; the help page brings it back with the tab tours.
/// </summary>
public partial class MainWindow
{
    Border? _gestureCard;
    bool _gestureWaiting;

    sealed record Gesture(string Icon, string? Badge, string Action, string Result);

    /// <summary>A finger (Lucide "pointer"), and the same with a ring (held) or an arrow (held and dragged).</summary>
    const string FingerIcon = "M22 14a8 8 0 0 1-8 8 M18 11v-1a2 2 0 0 0-2-2a2 2 0 0 0-2 2 M14 10V9a2 2 0 0 0-2-2a2 2 0 0 0-2 2v1 M10 9.5V4a2 2 0 0 0-2-2a2 2 0 0 0-2 2v10 M18 11a2 2 0 1 1 4 0v3a8 8 0 0 1-8 8h-2c-2.8 0-4.5-.86-5.99-2.34l-3.6-3.6a2 2 0 0 1 2.83-2.82L7 15";

    static Gesture[] ReadGestures() =>
    [
        new("tap", null, L("Tippen"), L("Vers auswählen")),
        new("tap", "12", L("Versnummer tippen"), L("Ganzen Vers farbig markieren")),
        new("hold", null, L("Gedrückt halten"), L("Menü zum Vers")),
        new("drag", null, L("Halten und ziehen"), L("Wörter markieren")),
        new("drag", "12", L("Versnummer halten und ziehen"), L("Mehrere Verse auswählen")),
    ];

    /// <summary>After a chapter was drawn: on a phone, the first time, the card comes (when no tour or other card is in the way).</summary>
    void MaybeShowReadGestures()
    {
        if (!_phone || _settings.ReadGesturesSeen || _gestureCard is not null) return;
        // right after the start the welcome and the question about the tours come first: the card waits for them
        if (!_tabToursReady) { if (!_gestureWaiting) { _gestureWaiting = true; DispatcherTimer.RunOnce(() => { _gestureWaiting = false; MaybeShowReadGestures(); }, TimeSpan.FromSeconds(13)); } return; }
        DispatcherTimer.RunOnce(() =>
        {
            if (!_phone || _settings.ReadGesturesSeen || _gestureCard is not null) return;
            if (_touring || DeepTouring || _tabTourCard is not null || !ReaderHost.IsVisible || Home.IsVisible || SidePanel.IsVisible || _sheetLayer is { IsVisible: true }) return;
            // shown once is seen: before, only "OK" counted, and a card left by another way (back key, closing the app) came on every start
            _settings.ReadGesturesSeen = true; SaveSettings();
            ShowReadGestures();
        }, TimeSpan.FromMilliseconds(900));
    }

    /// <summary>Shows the card (also from the help page, even if it was seen).</summary>
    void ShowReadGestures()
    {
        if (!EnsureNoticeHost()) return;
        CloseReadGestures(seen: false);

        var title = new TextBlock { Text = L("So bedienst du den Lesetext"), FontSize = 17, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var rows = new StackPanel { Spacing = 10 };
        foreach (var g in ReadGestures()) rows.Children.Add(GestureRow(g));
        var ok = new Button { Content = L("Verstanden"), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, Height = 44 };
        ok.Click += (_, _) => CloseReadGestures(seen: true);
        var hint = new TextBlock { Text = L("Unter Hilfe kannst du dir das wieder anzeigen lassen."), FontSize = 12, TextWrapping = TextWrapping.Wrap, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center };

        var card = _gestureCard = new Border
        {
            CornerRadius = new(20), Padding = new(18, 16), BorderThickness = new(1), ZIndex = 1000,
            BoxShadow = BoxShadows.Parse("0 10 32 0 #55000000"),
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(12, 0, 12, 76),   // above the navigation bar at the bottom
            MaxWidth = 460,
            Child = new StackPanel { Spacing = 14, Children = { title, rows, ok, hint } },
        };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        _noticeHost!.Children.Add(card);
        AnimateIn(card, 0, 60);
        Stagger(rows.Children.OfType<Control>(), 60);
    }

    /// <summary>One gesture: a small picture of the finger (with the verse number where it acts on it), what to do and what happens.</summary>
    Control GestureRow(Gesture g)
    {
        var finger = new Icon { Data = Geometry.Parse(FingerIcon), IconSize = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        finger.Bind(Avalonia.Controls.Documents.TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        var pic = new Grid { Width = 44, Height = 44 };
        var disc = new Border { CornerRadius = new(22) };
        disc.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccentSoft"));
        pic.Children.Add(disc);
        if (g.Icon == "hold")
        {
            var ring = new Border { Width = 40, Height = 40, CornerRadius = new(20), BorderThickness = new(2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            ring.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsAccent"));
            pic.Children.Add(ring);
            Pulse(ring);
        }
        pic.Children.Add(finger);
        if (g.Icon == "drag")
        {
            var arrow = new Icon { Data = Geometry.Parse("M12 5v14 M19 12l-7 7-7-7"), IconSize = 14, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
            arrow.Bind(Avalonia.Controls.Documents.TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
            pic.Children.Add(arrow);
        }
        if (g.Badge is { } badge)
        {
            var num = new Border
            {
                CornerRadius = new(7), Padding = new(4, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(-4, -2, 0, 0),
                Child = new TextBlock { Text = badge, FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Brushes.White },
            };
            num.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccent"));
            pic.Children.Add(num);
        }
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Spacing = 1,
            Children =
            {
                new TextBlock { Text = g.Action, FontWeight = FontWeight.SemiBold, FontSize = 15, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = g.Result, FontSize = 14, Opacity = 0.75, TextWrapping = TextWrapping.Wrap },
            },
        };
        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(pic, Dock.Left);
        pic.Margin = new(0, 0, 12, 0);
        row.Children.Add(pic);
        row.Children.Add(text);
        return row;
    }

    /// <summary>The ring of "hold" grows and fades now and then, like a finger that rests.</summary>
    void Pulse(Border ring)
    {
        if (!_settings.Animations) return;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) =>
        {
            if (TopLevel.GetTopLevel(ring) is null && clock.ElapsedMilliseconds > 2000) { timer.Stop(); return; }   // the card is gone
            var t = clock.ElapsedMilliseconds % 1600 / 1600.0;
            var e = 1 - Math.Pow(1 - t, 3);
            ring.Opacity = t < 0.7 ? 1 - e : 0;
            var s = Motion.S(0.6) + Motion.A(0.5) * e;
            ring.RenderTransform = new ScaleTransform(s, s);
        };
        timer.Start();
    }

    void CloseReadGestures(bool seen)
    {
        if (seen && !_settings.ReadGesturesSeen) { _settings.ReadGesturesSeen = true; SaveSettings(); }
        if (_gestureCard is not { } card) return;
        _gestureCard = null;
        AnimateOut(card, 0, 60, () => (card.Parent as Panel)?.Children.Remove(card));
    }
}
