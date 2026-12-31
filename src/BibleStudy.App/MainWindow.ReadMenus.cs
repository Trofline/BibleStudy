using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// The menus of the reading bar ("Ansichten", "Anhören", "Markieren"): cards in the style of the book picker, one row per choice with a symbol,
/// a title and one line of explanation. They drop in from the button (a short spring, the rows one after the other) and the arrow of the
/// button turns while the menu is open. The single buttons behind them stay (hidden), so shortcuts, tours and the phone keep working.
/// </summary>
public partial class MainWindow
{
    /// <summary>A row of a menu. <paramref name="Switch"/> makes it a switch that stays open and shows its state on the right.</summary>
    sealed record DropItem(string Icon, string Title, string? Sub, Action Do, bool On = false, Func<bool>? Switch = null, Control? Trailing = null);

    const string IconSpeak = "M11 5L6 9H2v6h4l5 4z M15.5 8.5a5 5 0 0 1 0 7 M19 5a10 10 0 0 1 0 14";
    const string IconHeadphones = "M3 14v-4a9 9 0 0 1 18 0v4 M3 14h3a1 1 0 0 1 1 1v4a1 1 0 0 1-1 1H5a2 2 0 0 1-2-2z M21 14h-3a1 1 0 0 0-1 1v4a1 1 0 0 0 1 1h1a2 2 0 0 0 2-2z";
    const string IconPen = "m9 11-6 6v3h9l3-3 M22 12l-4.6 4.6a2 2 0 0 1-2.8 0l-5.2-5.2a2 2 0 0 1 0-2.8L14 4";
    const string IconBolt = "M13 2L3 14h9l-1 8 10-12h-9z";
    const string IconBookmark = "M19 21l-7-4-7 4V5a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2z";
    const string IconPalette = "M12 22a10 10 0 1 1 10-10c0 2.8-2.2 4-4 4h-2a2 2 0 0 0-1.5 3.3A1.6 1.6 0 0 1 12 22z M7.5 10.5h.01 M10.5 6.5h.01 M15.5 7.5h.01";

    /// <summary>The menu button a single button of the reading bar now lives in (null for the others).</summary>
    Control? ReadMenuOf(Control c) =>
        c == SpeakBtn || c == AudioBtn ? ListenBtn
        : c == MarkBtn || c == QuickMarkBtn || c == QuickColorBtn || c == BookmarkBtn ? MarkMenuBtn
        : c == GraphBtn || c == MapBtn || c == TimelineBtn || c == FamilyBtn ? ViewsBtn
        : null;

    void InitReadMenus()
    {
        ViewsBtn.Click += (_, _) => ShowViewsMenu();
        // the two menu buttons light up while something of theirs is on (reading aloud, quick marking); a click opens the menu, it does not switch
        void SyncListen() => ListenBtn.IsChecked = SpeakBtn.IsChecked == true || AudioBtn.IsChecked == true;
        void SyncMark()
        {
            var quick = QuickMarkBtn.IsChecked == true;
            MarkMenuBtn.IsChecked = quick;
            MarkMenuDot.IsVisible = quick;
            MarkMenuDot.Background = QuickDot.Background;
        }
        SpeakBtn.IsCheckedChanged += (_, _) => SyncListen();
        AudioBtn.IsCheckedChanged += (_, _) => SyncListen();
        QuickMarkBtn.IsCheckedChanged += (_, _) => SyncMark();
        QuickDot.PropertyChanged += (_, e) => { if (e.Property == Border.BackgroundProperty) SyncMark(); };
        ListenBtn.Click += (_, _) => { SyncListen(); ShowListenMenu(); };
        MarkMenuBtn.Click += (_, _) => { SyncMark(); ShowMarkMenu(); };
        SyncListen(); SyncMark();
    }

    static void Press(Control c) => Dispatcher.UIThread.Post(() => c.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), DispatcherPriority.Background);

    // ---- the three menus ------------------------------------------------------------------------------------------------

    void ShowViewsMenu() => ShowDropMenu(Anchor(ViewsBtn), L("Ansichten"),
    [
        new DropItem("M5 12a2 2 0 1 0 4 0a2 2 0 1 0-4 0z M15 5a2 2 0 1 0 4 0a2 2 0 1 0-4 0z M15 19a2 2 0 1 0 4 0a2 2 0 1 0-4 0z M8.7 11l6.6-4.9 M8.7 13l6.6 4.9",
            L("Graph"), L("Querverweise als Netz, Bogen und Kreis"), () => Press(GraphBtn)),
        new DropItem("M20 10c0 6-8 12-8 12s-8-6-8-12a8 8 0 0 1 16 0z M9 10a3 3 0 1 0 6 0a3 3 0 1 0-6 0z",
            L("Karte"), L("Die Orte des Kapitels oder Buches"), () => Press(MapBtn)),
        new DropItem("M3 12h18 M6 8v8 M12 5v14 M18 9v6", L("Zeitleiste"), L("Die Geschichte der Bibel mit Karte"), () => Press(TimelineBtn)),
        new DropItem("M12 3v6 M5 21v-6a3 3 0 0 1 3-3h8a3 3 0 0 1 3 3v6 M12 9v3 M9 3h6v4H9z M2 21h6v-3H2z M16 21h6v-3h-6z",
            L("Stammbaum"), L("Die Familie einer Person"), () => Press(FamilyBtn)),
        new DropItem(IcoScreen, L("Präsentation"), L("Den gewählten Vers groß auf Beamer oder Fernseher"), () => _ = ProjectChosenVersesAsync()),
        new DropItem(IcoTranslate, L("Meine Übersetzung"), L("Die Bibel selbst aus dem Grundtext übersetzen"), () => _ = ShowTranslateAsync()),
        new DropItem(CanvasView.IcoCanvas, L("Canvas"), L("Verse, Notizen und Bilder auf einer freien Fläche verbinden"), () => _ = ShowWonderAsync(Wonder.Canvas)),
        new DropItem(ThoughtView.IcoThought, L("Gedankengang"), L("Einen Abschnitt in Zeilen zerlegen und die Argumentation sehen"), () => _ = ShowWonderAsync(Wonder.Thoughts)),
        L("Entdecken"),
        new DropItem("M3 12a9 9 0 1 0 18 0a9 9 0 1 0-18 0z M3 12h18 M12 3c2.5 2.5 4 5.5 4 9s-1.5 6.5-4 9c-2.5-2.5-4-5.5-4-9s1.5-6.5 4-9z",
            L("Bibel-Globus"), L("Die Reisen von Abraham, Mose und Paulus"), () => _ = ShowWonderAsync(Wonder.Globe)),
        new DropItem("M12 3v4 M12 7c0 4-6 3-6 7 M12 7c0 4 6 3 6 7 M6 14c0 4 6 3 6 7 M18 14c0 4-6 3-6 7",
            L("Von Adam bis Jesus"), L("Der Stammbaum zum Antippen"), () => _ = ShowWonderAsync(Wonder.Lineage)),
        new DropItem("M3 12a9 9 0 1 0 18 0a9 9 0 1 0-18 0z M9 12a3 3 0 1 0 6 0a3 3 0 1 0-6 0z M12 3v6 M12 15v6 M3 12h6 M15 12h6 M5.6 5.6l4.3 4.3 M14.1 14.1l4.3 4.3 M18.4 5.6l-4.3 4.3 M9.9 14.1l-4.3 4.3",
            L("Mein Kunstwerk"), L("Ein Bild aus allem, was du gelesen und markiert hast"), () => _ = ShowWonderAsync(Wonder.Art)),
        new DropItem("M3 20h18 M5 20v-9 M10 20v-9 M14 20v-9 M19 20v-9 M3 11h18 M12 4l9 5v2H3V9z",
            L("Orte in 3D (Beta)"), L("Durch Stiftshütte, Tempel und Arche gehen"), () => _ = ShowWonderAsync(Wonder.Rooms)),
    ], PlacementMode.BottomEdgeAlignedLeft, ViewsChevron);

    void ShowListenMenu()
    {
        var speaking = SpeakBtn.IsChecked == true;
        var hearing = AudioBtn.IsChecked == true;
        ShowDropMenu(Anchor(ListenBtn), L("Anhören"),
        [
            new DropItem(IconSpeak, speaking ? L("Vorlesen beenden") : L("Vorlesen"),
                L("Eine Computerstimme liest in deiner Sprache, ab dem angeklickten Vers"), () => Press(SpeakBtn), speaking),
            new DropItem(IconHeadphones, hearing ? L("Hören beenden") : L("Hören"),
                L("Hörbibel: ein Sprecher liest das Kapitel (englisch)"), () => Press(AudioBtn), hearing),
        ], PlacementMode.BottomEdgeAlignedRight, ListenChevron);
    }

    void ShowMarkMenu()
    {
        Flyout? menu = null;
        var what = _sel is { Parts.Count: > 0 } ? L("Auswahl: „{0}“", Shorten(SelectedText())) : _selVerses.Count > 1 ? L("{0} Verse gewählt", _selVerses.Count)
            : _selected is int v ? L("Ganzer Vers {0}", v) : L("Erst Text auswählen oder einen Vers anklicken");
        var parts = new List<object> { Caption(what) };
        if (InsideMarkedVerse())
            parts.Add(new DropItem(IconPen, L("Untermarkierung …"), L("Ein Teil eines markierten Verses, in seiner eigenen Farbe"), ShowColorFlyout));
        else
        {
            // the colours right here: one click colours the selection, as before with the pen
            var swatches = new WrapPanel { Margin = new(8, 4, 0, 2) };
            foreach (var hex in PresetColors.Concat(_settings.CustomColors).Distinct())
                swatches.Children.Add(Swatch(hex, h => { menu?.Hide(); _ = ApplyColorAsync(h); }, false, 30));
            parts.Add(swatches);
            parts.Add(new DropItem(IconPalette, L("Weitere Farben …"), L("Eigene Farbe, Bedeutung, Markierung entfernen"), ShowColorFlyout));
        }
        var dot = new Border { Width = 16, Height = 16, CornerRadius = new(8), Background = new SolidColorBrush(MarkColor(QuickColor())), VerticalAlignment = VerticalAlignment.Center };
        parts.Add(L("Schnell markieren"));
        parts.Add(new DropItem(IconBolt, L("Schnell markieren"), L("Was du auswählst, wird sofort eingefärbt (mittlere Maustaste)"),
            () => QuickMarkBtn.IsChecked = QuickMarkBtn.IsChecked != true, Switch: () => QuickMarkBtn.IsChecked == true));
        parts.Add(new DropItem(IconPalette, L("Farbe fürs Schnellmarkieren"), ColorName(QuickColor()) is { Length: > 0 } n ? n : null, ShowQuickColorFlyout, Trailing: dot));
        if (!Easy)
        {
            parts.Add(L("Schlüsselwörter mit Zeichen"));
            parts.Add(new DropItem(IcoKeyword, L("Schlüsselwörter …"), L("Ein Wort bekommt überall im Buch dein Zeichen und deine Farbe"), ShowKeywordList));
        }
        parts.Add(L("Merken"));
        parts.Add(new DropItem(IconBookmark, L("Merken"), L("Lesezeichen auf den Vers, ohne Notiz (Strg+D)"), ToggleBookmark));
        parts.Add(new DropItem(IconBookmark, _vault.IsChapterBookmarked(_curBook, _curChapter) ? L("Kapitel nicht mehr merken") : L("Ganzes Kapitel merken"),
            L("Das ganze Kapitel als ein Lesezeichen, um es später zu lesen"), ToggleChapterBookmark));
        menu = ShowDropMenu(Anchor(MarkMenuBtn), L("Markieren"), parts, PlacementMode.BottomEdgeAlignedRight, MarkChevron);
    }

    static TextBlock Caption(string text) => new() { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(8, 0, 8, 4) };

    // ---- the card ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Opens a menu card under <paramref name="anchor"/>. A part is a <see cref="DropItem"/> (a row), a string (a small section title) or any control.
    /// </summary>
    Flyout ShowDropMenu(Control anchor, string? title, IEnumerable<object> parts, PlacementMode placement = PlacementMode.BottomEdgeAlignedRight, Control? chevron = null, double width = 340)
    {
        Flyout? flyout = null;
        var list = new StackPanel { Spacing = 2, Width = PW(width) };
        if (title is not null) list.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = 15, Margin = new(8, 2, 8, 8) });
        foreach (var part in parts)
            list.Children.Add(part switch
            {
                DropItem d => new Border { Child = DropRow(d, () => flyout?.Hide()) },
                string s => new TextBlock { Text = s.ToUpper(Loc.Culture), FontSize = 11, FontWeight = FontWeight.SemiBold, LetterSpacing = 0.6, Foreground = Res("BsMuted"), Margin = new(8, 12, 8, 4) },
                Control c => c,
                _ => new Border(),
            });
        flyout = new Flyout { Content = list, Placement = placement };
        flyout.FlyoutPresenterClasses.Add("drop");
        Dropping(flyout, list);
        if (chevron is not null) Spin(flyout, chevron);
        flyout.ShowAt(anchor);
        return flyout;
    }

    Button DropRow(DropItem d, Action close)
    {
        var on = d.Switch?.Invoke() ?? d.On;
        var glyph = new Icon { Data = Geo(d.Icon), IconSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var badge = new Border { Width = 36, Height = 36, CornerRadius = new(11), Child = glyph, VerticalAlignment = VerticalAlignment.Center };
        void Paint(bool lit)
        {
            badge.Background = lit ? Res("BsAccent") : Res("BsSurface2");
            glyph.SetValue(Avalonia.Controls.Documents.TextElement.ForegroundProperty, lit ? Res("BsAccentFg") : Res("BsText"));
        }
        Paint(on);
        var texts = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new(12, 0, 10, 0) };
        texts.Children.Add(new TextBlock { Text = d.Title, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Res("BsText"), TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrEmpty(d.Sub)) texts.Children.Add(new TextBlock { Text = d.Sub, FontSize = 12, Foreground = Res("BsMuted"), TextWrapping = TextWrapping.Wrap });
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        grid.Children.Add(badge);
        Grid.SetColumn(texts, 1); grid.Children.Add(texts);
        Action<bool>? flip = null;
        Control? trailing = d.Trailing;
        if (d.Switch is not null) { var (sw, set) = MiniSwitch(on); trailing = sw; flip = set; }
        else if (trailing is null && d.On)
        {
            trailing = new Icon { Data = Geo("M20 6L9 17l-5-5"), IconSize = 18 };
            trailing.SetValue(Avalonia.Controls.Documents.TextElement.ForegroundProperty, Res("BsAccent"));
        }
        if (trailing is not null) { Grid.SetColumn(trailing, 2); trailing.VerticalAlignment = VerticalAlignment.Center; grid.Children.Add(trailing); }
        var row = new Button
        {
            Classes = { "ghost", "droprow" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new(8, 7), CornerRadius = new(12), Content = grid,
        };
        Avalonia.Automation.AutomationProperties.SetName(row, d.Title);
        row.Click += (_, _) =>
        {
            if (d.Switch is { } state) { d.Do(); var now = state(); flip?.Invoke(now); Paint(now); return; }   // a switch: the menu stays, the knob moves
            close();
            Dispatcher.UIThread.Post(d.Do, DispatcherPriority.Background);
        };
        return row;
    }

    /// <summary>A small switch as on iOS: the knob springs to the other side (with a little overshoot), the track fades to the accent colour.</summary>
    (Control View, Action<bool> Set) MiniSwitch(bool on)
    {
        var knob = new Border
        {
            Width = 22, Height = 22, CornerRadius = new(11), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(2),
            BoxShadow = BoxShadows.Parse("0 1 3 0 #40000000"),
        };
        var track = new Border { Width = 44, Height = 26, CornerRadius = new(13), Child = knob, IsHitTestVisible = false };
        void Set(bool lit, bool animate)
        {
            if (animate && _settings.Animations)
            {
                knob.Transitions = [new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(420), Easing = new SpringEase() }];
                track.Transitions = [new BrushTransition { Property = Border.BackgroundProperty, Duration = TimeSpan.FromMilliseconds(200), Easing = new CubicEaseOut() }];
            }
            knob.RenderTransform = TransformOperations.Parse(lit ? "translateX(18px)" : "translateX(0px)");
            track.Background = lit ? Res("BsAccent") : Res("BsBorder");
        }
        Set(on, false);
        return (track, lit => Set(lit, true));
    }

    // ---- motion ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The card of a menu or picker opens as every menu does: it grows from its top edge and fades in, its text with it (InstallMenuMotion).
    /// Kept as a hook for the pickers; <paramref name="rows"/> no longer builds up on its own.
    /// </summary>
    Flyout Dropping(Flyout flyout, Panel? rows = null)
    {
        // the motion itself is the one of every menu (see InstallMenuMotion): one animation, started before the first frame.
        // A second one here (on "Opened", after the first frame) made the card flash up, vanish and fade in again, and the rows built up on their own.
        _ = rows;
        return flyout;
    }

    /// <summary>The little arrow of a menu button turns up while its menu is open and back when it closes.</summary>
    void Spin(Flyout flyout, Control chevron)
    {
        void Turn(double deg)
        {
            chevron.Transitions = _settings.Animations
                ? [new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(260), Easing = new CubicEaseOut() }]
                : null;
            chevron.RenderTransform = TransformOperations.Parse(FormattableString.Invariant($"rotate({deg}deg)"));
        }
        flyout.Opened += (_, _) => Turn(180);
        flyout.Closed += (_, _) => Turn(0);
    }
}
