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
/// On a computer the same card (with the mouse, the right click and a few keys) comes on the very first start, over the reading text,
/// before the setup: it is closed with OK, then the setup opens.
/// </summary>
public partial class MainWindow
{
    Border? _gestureCard;
    /// <summary>On a computer the card lies over the reading text on a dimmed layer (it is closed with OK); on a phone it is the card alone.</summary>
    Control? _gestureLayer;
    TaskCompletionSource? _gestureClosed;
    bool _gestureWaiting;

    sealed record Gesture(string Icon, string? Badge, string Action, string Result);

    /// <summary>A mouse (Lucide "mouse").</summary>
    const string MouseIcon = "M12 3a6 6 0 0 1 6 6v6a6 6 0 0 1-12 0V9a6 6 0 0 1 6-6z M12 7v3";
    /// <summary>The same mouse with its two buttons drawn and the right one hatched: the right click.</summary>
    const string MouseRightIcon = "M12 3a6 6 0 0 1 6 6v6a6 6 0 0 1-12 0V9a6 6 0 0 1 6-6z M12 3v7 M6 10h12 M14.5 5v3.5 M16.5 6.5v2";

    /// <summary>A finger (Lucide "pointer"), and the same with a ring (held) or an arrow (held and dragged).</summary>
    const string FingerIcon = "M22 14a8 8 0 0 1-8 8 M18 11v-1a2 2 0 0 0-2-2a2 2 0 0 0-2 2 M14 10V9a2 2 0 0 0-2-2a2 2 0 0 0-2 2v1 M10 9.5V4a2 2 0 0 0-2-2a2 2 0 0 0-2 2v10 M18 11a2 2 0 1 1 4 0v3a8 8 0 0 1-8 8h-2c-2.8 0-4.5-.86-5.99-2.34l-3.6-3.6a2 2 0 0 1 2.83-2.82L7 15";

    Gesture[] ReadGestures() => _phone ? PhoneGestures() : DesktopGestures();

    /// <summary>The same on a computer: the mouse, the right click and the keys that are good to know from the start.</summary>
    Gesture[] DesktopGestures()
    {
        var jump = _keyActions.FirstOrDefault(a => a.Id == "quickjump") is { } qj ? Pretty(GestureOf(qj)) : Pretty("Ctrl+K");
        return
        [
            new("click", null, L("Klick auf einen Vers"), L("Vers auswählen: Rechts siehst du Querverweise und deine Notiz")),
            new("click", "12", L("Klick auf die Versnummer"), L("Ganzen Vers farbig markieren")),
            new("right", null, L("Rechtsklick"), L("Menü zum Vers")),
            new("drag", null, L("Über Wörter ziehen"), L("Wörter markieren")),
            new("drag", "12", L("Versnummer gedrückt halten und ziehen"), L("Mehrere Verse auswählen")),
            new("drag", "12", L("Versnummer zur Seite ziehen"), L("Den Vers mitnehmen und in einer Notiz, einem Dokument oder einem Ordner ablegen")),
            new("key", Pretty("Ctrl"), L("{0}+Klick oder {1}+Klick", Pretty("Ctrl"), Pretty("Shift")), L("Einzelne Verse dazunehmen oder alle bis hier")),
            new("key", "← →", L("Pfeiltasten links und rechts"), L("Kapitel zurück und weiter")),
            new("key", jump, L("{0} drücken", jump), L("Gehe zu: eine Bibelstelle, ein Wort oder einen Befehl tippen")),
        ];
    }

    static Gesture[] PhoneGestures() =>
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

    /// <summary>
    /// The very first start on a computer: the card over the reading text, and only after OK the setup.
    /// Returns when it is closed.
    /// </summary>
    Task ShowDesktopIntroAsync()
    {
        if (_phone || _settings.ReadGesturesSeen) return Task.CompletedTask;
        ShowReader();
        ShowReadGestures(firstStart: true);
        return _gestureClosed?.Task ?? Task.CompletedTask;
    }

    /// <summary>Shows the card (also from the help page, even if it was seen).</summary>
    void ShowReadGestures() => ShowReadGestures(firstStart: false);

    void ShowReadGestures(bool firstStart)
    {
        CloseReadGestures(seen: false);
        if (_phone && !EnsureNoticeHost()) return;

        var title = new TextBlock { Text = L("So bedienst du den Lesetext"), FontSize = 17, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var rows = new StackPanel { Spacing = 10 };
        foreach (var g in ReadGestures()) rows.Children.Add(GestureRow(g));
        var ok = new Button { Content = firstStart ? L("OK, weiter zur Einrichtung") : L("Verstanden"), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, Height = 44 };
        ok.Click += (_, _) => CloseReadGestures(seen: true);
        var hint = new TextBlock { Text = L("Unter Hilfe kannst du dir das wieder anzeigen lassen."), FontSize = 12, TextWrapping = TextWrapping.Wrap, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center };

        var content = new StackPanel { Spacing = 14, Children = { title, rows, ok, hint } };
        var card = _gestureCard = new Border
        {
            CornerRadius = new(20), Padding = new(18, 16), BorderThickness = new(1), ZIndex = 1000,
            BoxShadow = BoxShadows.Parse("0 10 32 0 #55000000"),
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(12, 0, 12, 76),   // above the navigation bar at the bottom
            MaxWidth = 460,
            // a computer: a small window lets the card scroll instead of cutting it off
            Child = _phone ? content : new ScrollViewer { Content = content, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto },
        };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        _gestureClosed = new TaskCompletionSource();
        if (_phone) { _noticeHost!.Children.Add(card); _gestureLayer = card; }
        else
        {
            // a computer: in the middle of the reading text, which is dimmed behind it; clicks beside it do nothing, only OK closes it
            card.VerticalAlignment = VerticalAlignment.Center; card.HorizontalAlignment = HorizontalAlignment.Center;
            card.Margin = new Thickness(24); card.MaxWidth = 520; card.Padding = new(24, 20);
            title.FontSize = 19;
            ok.HorizontalAlignment = HorizontalAlignment.Right; ok.MinWidth = 160; ok.Height = 38;
            var layer = new Grid { Background = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), ZIndex = 1000, Children = { card } };
            Grid.SetRowSpan(layer, Math.Max(1, ReaderHost.RowDefinitions.Count)); Grid.SetColumnSpan(layer, Math.Max(1, ReaderHost.ColumnDefinitions.Count));
            ReaderHost.Children.Add(layer);
            _gestureLayer = layer;
            DispatcherTimer.RunOnce(() => ok.Focus(), TimeSpan.FromMilliseconds(50));   // Enter closes it, too
        }
        AnimateIn(card, 0, 60);
        Stagger(rows.Children.OfType<Control>(), 60);
    }

    /// <summary>One gesture: a small picture of the finger or the mouse (with the verse number where it acts on it), what to do and what happens. A key shows its name.</summary>
    Control GestureRow(Gesture g)
    {
        var mouse = g.Icon is "click" or "right" || (!_phone && g.Icon == "drag");
        var finger = new Icon { Data = Geometry.Parse(g.Icon == "right" ? MouseRightIcon : mouse ? MouseIcon : FingerIcon), IconSize = mouse || g.Icon == "right" ? 26 : 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        finger.Bind(Avalonia.Controls.Documents.TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        var pic = new Grid { Width = 44, Height = 44 };
        var disc = new Border { CornerRadius = new(22) };
        disc.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccentSoft"));
        pic.Children.Add(disc);
        if (g.Icon == "key")
        {
            var key = new TextBlock { Text = g.Badge, FontSize = (g.Badge?.Length ?? 0) > 4 ? 10 : 12, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            key.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
            pic.Children.Add(key);
            return Row(pic, g);
        }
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
        return Row(pic, g);
    }

    Control Row(Grid pic, Gesture g)
    {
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
        var closed = _gestureClosed; _gestureClosed = null;
        if (_gestureCard is not { } card) { closed?.TrySetResult(); return; }
        var layer = _gestureLayer ?? card;
        _gestureCard = null; _gestureLayer = null;
        layer.IsHitTestVisible = false;   // the text can be used at once, while the card still fades out
        AnimateOut(card, 0, 60, () => (layer.Parent as Panel)?.Children.Remove(layer));
        closed?.TrySetResult();
    }
}
