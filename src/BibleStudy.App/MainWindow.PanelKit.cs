using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Controls.Presenters;

namespace BibleStudy.App;

/// <summary>
/// The building blocks of the side panels, after the iOS design rules: grouped sections on soft cards that fold away, a large title, round
/// action buttons with a label under the symbol, rows with a chevron. One look for every panel, so the eye finds its way at once, and
/// what is empty or rarely needed takes one line instead of a paragraph.
/// </summary>
public partial class MainWindow
{
    // a handful of symbols the panels share (24 x 24, drawn as lines like the rest of the program)
    internal const string IcoNote = "M12 20h9 M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z";
    internal const string IcoDoc = "M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z M14 2v6h6 M8 13h8 M8 17h8";
    internal const string IcoCopy = "M9 9h11v11H9z M5 15H4a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1h10a1 1 0 0 1 1 1v1";
    internal const string IcoHash = "M4 9h16 M4 15h16 M10 3L8 21 M16 3l-2 18";
    internal const string IcoLink = "M10 13a5 5 0 0 0 7.54.54l3-3a5 5 0 0 0-7.07-7.07l-1.72 1.71 M14 11a5 5 0 0 0-7.54-.54l-3 3a5 5 0 0 0 7.07 7.07l1.71-1.71";
    internal const string IcoList = "M10 12h11 M10 18h11 M10 6h11 M4 10h2 M4 6h1v4 M6 18H4c0-1 2-2 2-3s-1-1.5-2-1";
    internal const string IcoBookmark = "M19 21l-7-5-7 5V5a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2z";
    internal const string IcoMark = "M9 11l-6 6v3h9l3-3 M22 12l-4.6 4.6a2 2 0 0 1-2.8 0l-5.2-5.2a2 2 0 0 1 0-2.8L14 4";
    internal const string IcoBook = "M2 3h6a4 4 0 0 1 4 4v14a3 3 0 0 0-3-3H2z M22 3h-6a4 4 0 0 0-4 4v14a3 3 0 0 1 3-3h7z";
    internal const string IcoLanguages = "M5 8l6 6 M4 14l6-6 2-3 M2 5h12 M7 2h1 M22 22l-5-10-5 10 M14 18h6";
    internal const string IcoUsers = "M17 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2 M9 11a4 4 0 1 0 0-8a4 4 0 0 0 0 8z M23 21v-2a4 4 0 0 0-3-3.87 M16 3.13a4 4 0 0 1 0 7.75";
    internal const string IcoPin = "M12 2a7 7 0 0 0-7 7c0 5 7 13 7 13s7-8 7-13a7 7 0 0 0-7-7z M12 9h.01";
    internal const string IcoKey = "M12 3l1.9 5.1L19 10l-5.1 1.9L12 17l-1.9-5.1L5 10l5.1-1.9z";
    internal const string IcoStar = "M12 2l3.1 6.3 6.9 1-5 4.9 1.2 6.8L12 17.8 5.8 21l1.2-6.8-5-4.9 6.9-1z";
    internal const string IcoFolder = "M2 7a2 2 0 0 1 2-2h5l2 2h9a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2z";
    internal const string IcoChat = "M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z";
    internal const string IcoShield = "M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z M9 12l2 2 4-4";
    internal const string IcoWifi = "M5 12.55a11 11 0 0 1 14.08 0 M1.42 9a16 16 0 0 1 21.16 0 M8.53 16.11a6 6 0 0 1 6.95 0 M12 20h.01";
    internal const string IcoGlobe = "M2 12a10 10 0 1 0 20 0a10 10 0 1 0-20 0z M2 12h20 M12 2a15.3 15.3 0 0 1 4 10 15.3 15.3 0 0 1-4 10 15.3 15.3 0 0 1-4-10 15.3 15.3 0 0 1 4-10z";
    internal const string IcoPlus = "M12 5v14 M5 12h14";
    internal const string IcoClose = "M18 6L6 18 M6 6l12 12";
    internal const string IcoEnter = "M15 3h4a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2h-4 M10 17l5-5-5-5 M15 12H3";
    internal const string IcoSend = "M22 2L11 13 M22 2l-7 20-4-9-9-4z";
    internal const string IcoFile = "M13 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V9z M13 2v7h7";
    internal const string IcoSmile = "M2 12a10 10 0 1 0 20 0a10 10 0 1 0-20 0z M8 14s1.5 2 4 2 4-2 4-2 M9 9h.01 M15 9h.01";
    internal const string IcoArrow = "M5 12h14 M12 5l7 7-7 7";
    internal const string IcoVault = "M3 7a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M12 13a2 2 0 1 0 0-.01 M3 10h3 M18 10h3";
    internal const string IcoSave = "M19 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11l5 5v11a2 2 0 0 1-2 2z M17 21v-8H7v8 M7 3v5h8";
    internal const string IcoPath = "M6 3v12 M18 9a3 3 0 1 0 0-.01 M6 21a3 3 0 1 0 0-.01 M18 12a9 9 0 0 1-9 9";
    internal const string IcoCrown = "M2 18h20 M3 8l4 5 5-8 5 8 4-5-2 10H5z";
    internal const string IcoEye = "M1 12s4-8 11-8 11 8 11 8-4 8-11 8S1 12 1 12z M12 15a3 3 0 1 0 0-6a3 3 0 0 0 0 6z";
    internal const string IcoPointer = "M3 3l7.07 16.97 2.51-7.39 7.39-2.51z";
    internal const string IcoFollow = "M17 1l4 4-4 4 M3 11V9a4 4 0 0 1 4-4h14 M7 23l-4-4 4-4 M21 13v2a4 4 0 0 1-4 4H3";
    internal const string IcoChevron = "M9 6l6 6-6 6";
    internal const string IcoSettings = "M21 4h-7 M10 4H3 M21 12h-9 M8 12H3 M21 20h-5 M12 20H3 M14 2v4 M8 10v4 M16 18v4";
    internal const string IcoMic = "M12 2a3 3 0 0 0-3 3v7a3 3 0 0 0 6 0V5a3 3 0 0 0-3-3z M19 10v2a7 7 0 0 1-14 0v-2 M12 19v3";
    internal const string IcoHeading = "M6 4v16 M18 4v16 M6 12h12";
    internal const string IcoMerge = "M18 21a3 3 0 1 0 0-.01 M6 9a3 3 0 1 0 0-.01 M6 21V9 M6 9a9 9 0 0 0 9 9h3";
    internal const string IcoComment = "M4 19.5A2.5 2.5 0 0 1 6.5 17H20 M6.5 2H20v20H6.5A2.5 2.5 0 0 1 4 19.5v-15A2.5 2.5 0 0 1 6.5 2z";
    internal const string IcoGrid = "M3 3h7v7H3z M14 3h7v7h-7z M14 14h7v7h-7z M3 14h7v7H3z";
    internal const string IcoSchool = "M22 10L12 5 2 10l10 5 10-5z M6 12v5c3 3 9 3 12 0v-5";
    internal const string IcoInfo = "M2 12a10 10 0 1 0 20 0a10 10 0 1 0-20 0z M12 16v-4 M12 8h.01";

    /// <summary>Sections that the user folded or opened keep that state while the program runs (per title).</summary>
    static readonly Dictionary<string, bool> _sectionOpen = [];

    /// <summary>A symbol on a small tinted square (like the icons of the iOS settings): marks what a section or row is about.</summary>
    Border IconBadge(string icon, double size = 28, string tint = "BsAccentSoft", string ink = "BsAccent")
    {
        var glyph = new Icon { Data = Geo(icon), IconSize = Math.Round(size * 0.56), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        glyph.Bind(TextElement.ForegroundProperty, this.GetResourceObservable(ink));
        var b = new Border { Width = size, Height = size, CornerRadius = new(size * 0.3), Child = glyph, VerticalAlignment = VerticalAlignment.Center };
        b.Bind(Border.BackgroundProperty, this.GetResourceObservable(tint));
        return b;
    }

    /// <summary>A panel section: a soft card whose header (symbol, title, count, an optional tool at the right, chevron) folds the content in and out.</summary>
    sealed class KitSection
    {
        public required Border Root { get; init; }
        public required Border Body { get; init; }
        public required TextBlock Count { get; init; }
        public required TextBlock Title { get; init; }
        public required Action<bool, bool> SetOpen { get; init; }
        public required Func<bool> IsOpen { get; init; }

        /// <summary>Shows the number in the header; 0 dims the header (nothing in it) and hides the number.</summary>
        public void SetCount(int n)
        {
            Count.Text = n.ToString();
            Count.IsVisible = n > 0;
            if (Count.Parent is Border pill) pill.IsVisible = n > 0;
            Root.Opacity = n > 0 ? 1 : 0.72;
        }
    }

    KitSection Section(string title, string icon, Control content, bool open = true, Control? accessory = null, string? key = null)
    {
        key ??= title;
        if (_sectionOpen.TryGetValue(key, out var remembered)) open = remembered;
        var chevron = new Icon { Data = Geo(IcoChevron), IconSize = 14, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.55, RenderTransformOrigin = RelativePoint.Center };
        chevron.Transitions = [new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Motion.D(260), Easing = new SpringEase() }];
        var count = new TextBlock { FontSize = 11, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        count.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        var countPill = new Border { Padding = new(7, 1), CornerRadius = new(9), Child = count, VerticalAlignment = VerticalAlignment.Center, IsVisible = false, Margin = new(6, 0, 0, 0) };
        countPill.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsHover"));
        var head = new Grid { ColumnDefinitions = new("Auto,*,Auto,Auto,Auto") };
        var name = new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new(10, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Children = { name, countPill } };
        Grid.SetColumn(nameRow, 1);
        head.Children.Add(IconBadge(icon));
        head.Children.Add(nameRow);
        if (accessory is not null) { Grid.SetColumn(accessory, 3); accessory.Margin = new(6, 0, 6, 0); head.Children.Add(accessory); }
        Grid.SetColumn(chevron, 4);
        head.Children.Add(chevron);
        head.AddHandler(Button.ClickEvent, (_, e) => e.Handled = true);   // the button of the accessory does its own job: its click must not fold the section too
        var headBtn = new Button { Classes = { "sectionhead" }, Content = head };
        var body = new Border { Padding = new(14, 2, 14, 14), Child = content };
        var root = new Border { Classes = { "section" }, Child = new StackPanel { Children = { headBtn, body } } };
        var isOpen = open;
        void SetOpen(bool o, bool animate)
        {
            isOpen = o;
            body.IsVisible = o;
            chevron.RenderTransform = TransformOperations.Parse(o ? "rotate(90deg)" : "rotate(0deg)");
            Avalonia.Automation.AutomationProperties.SetName(headBtn, title + (o ? "" : " …"));
            if (o && animate) AnimateIn(body, 0, -8);
        }
        SetOpen(open, false);
        headBtn.Click += (_, _) => { _sectionOpen[key] = !isOpen; SetOpen(!isOpen, true); };
        return new KitSection { Root = root, Body = body, Count = count, Title = name, SetOpen = SetOpen, IsOpen = () => isOpen };
    }

    /// <summary>A round action with its name under it (as on the card of a contact in iOS): the few things done most often with what the panel shows.</summary>
    Button ActionTile(string label, string icon, Action act, bool primary = false, string? tip = null)
    {
        var glyph = new Icon { Data = Geo(icon), IconSize = 20, HorizontalAlignment = HorizontalAlignment.Center };
        var text = new TextBlock { Text = label, FontSize = 11, FontWeight = FontWeight.Medium, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 };
        // two words get two lines ("Liste de lecture" was "Liste d…")
        if (label.Contains(' ')) { text.MaxLines = 2; text.TextWrapping = TextWrapping.Wrap; text.TextAlignment = TextAlignment.Center; }
        var b = new Button { Classes = { "actiontile" }, Content = new StackPanel { Spacing = 5, Children = { glyph, Fitted(text) } } };
        if (primary) b.Classes.Add("primarytile");
        ToolTip.SetTip(b, tip ?? label);
        Avalonia.Automation.AutomationProperties.SetName(b, label);
        b.Click += (_, _) => act();
        return b;
    }

    /// <summary>A short label that gets a little smaller where its word is too long for its place ("Herramientas", "Копировать"), instead of ending in "…".</summary>
    internal static Control Fitted(TextBlock label) =>
        label.TextWrapping != TextWrapping.NoWrap ? label : new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center, Child = label };

    /// <summary>A row of action tiles, evenly spread over the width (they wrap into a second row when the panel is narrow).</summary>
    static Control ActionRow(IEnumerable<Button> tiles, int columns = 5)
    {
        var list = tiles.ToList();
        var grid = new UniformGrid { Columns = Math.Min(columns, Math.Max(1, list.Count)) };
        foreach (var t in list) grid.Children.Add(t);
        return grid;
    }

    /// <summary>A row of a list that leads somewhere (symbol, title, a line under it, chevron), as in iOS: the whole row is the button.</summary>
    Button DisclosureRow(string title, string? subtitle, string icon, Action act)
    {
        var texts = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new(10, 0, 8, 0) };
        texts.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap });
        if (subtitle is { Length: > 0 }) texts.Children.Add(new TextBlock { Text = subtitle, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
        var chevron = new Icon { Data = Geo(IcoChevron), IconSize = 14, Opacity = 0.5, VerticalAlignment = VerticalAlignment.Center };
        var grid = new Grid { ColumnDefinitions = new("Auto,*,Auto") };
        grid.Children.Add(IconBadge(icon));
        Grid.SetColumn(texts, 1); grid.Children.Add(texts);
        Grid.SetColumn(chevron, 2); grid.Children.Add(chevron);
        var b = new Button { Classes = { "listrow" }, Content = grid };
        b.Click += (_, _) => act();
        return b;
    }

    /// <summary>The large title of a panel with a symbol and one quiet sentence under it.</summary>
    Control PanelHero(string title, string subtitle, string icon, Control? beside = null)
    {
        var glyph = new Icon { Data = Geo(icon), IconSize = 26, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        glyph.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsAccentFg"));
        var badge = new Border { Width = 52, Height = 52, CornerRadius = new(16), Child = glyph, VerticalAlignment = VerticalAlignment.Top };
        badge.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccent"));
        var texts = new StackPanel { Spacing = 3, Margin = new(14, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var head = new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
        if (beside is null) texts.Children.Add(head);
        else
        {
            // a short label beside the title (as "Verschlüsselt" beside "Zusammen studieren"), not as a row below;
            // the line under the title keeps the whole width
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            beside.VerticalAlignment = VerticalAlignment.Top;
            beside.Margin = new(10, 5, 0, 0);
            Grid.SetColumn(beside, 1);
            line.Children.Add(head); line.Children.Add(beside);
            texts.Children.Add(line);
        }
        texts.Children.Add(new TextBlock { Text = subtitle, Classes = { "caption" }, FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
        var row = new DockPanel { Margin = new(0, 4, 0, 6) };
        DockPanel.SetDock(badge, Dock.Left);
        row.Children.Add(badge); row.Children.Add(texts);
        return row;
    }

    /// <summary>Small rounded labels in a row ("Verschlüsselt · Ohne Konto · Kostenlos"), each with a symbol.</summary>
    Control FeatureChips(params (string Icon, string Text)[] items)
    {
        var wrap = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
        foreach (var (icon, text) in items)
        {
            var glyph = new Icon { Data = Geo(icon), IconSize = 13, VerticalAlignment = VerticalAlignment.Center };
            glyph.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
            var chip = new Border
            {
                Padding = new(9, 4), CornerRadius = new(11),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { glyph, new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center } } },
            };
            chip.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccentSoft"));
            wrap.Children.Add(chip);
        }
        return wrap;
    }

    /// <summary>A grouped card of rows with thin lines between them (the "inset grouped" list of iOS).</summary>
    Border Grouped(params Control[] rows)
    {
        var stack = new StackPanel();
        for (var i = 0; i < rows.Length; i++)
        {
            if (i > 0)
            {
                var line = new Border { Height = 1, Margin = new(12, 0) };
                line.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsBorder"));
                stack.Children.Add(line);
            }
            stack.Children.Add(rows[i]);
        }
        return new Border { Classes = { "section" }, Child = stack };
    }

    /// <summary>A row with a symbol, a title, a line under it and a switch at the right (a setting that is on or off).</summary>
    Control SwitchRow(string icon, string title, string? subtitle, bool on, Action<bool> changed)
    {
        var toggle = new ToggleSwitch { IsChecked = on, OnContent = null, OffContent = null, MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        toggle.IsCheckedChanged += (_, _) => changed(toggle.IsChecked == true);
        Avalonia.Automation.AutomationProperties.SetName(toggle, title);
        var texts = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new(10, 0, 8, 0) };
        texts.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap });
        if (subtitle is { Length: > 0 }) texts.Children.Add(new TextBlock { Text = subtitle, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
        var grid = new Grid { ColumnDefinitions = new("Auto,*,Auto"), Margin = new(12, 9) };
        grid.Children.Add(IconBadge(icon, 26));
        Grid.SetColumn(texts, 1); grid.Children.Add(texts);
        Grid.SetColumn(toggle, 2); grid.Children.Add(toggle);
        if (subtitle is { Length: > 0 }) ToolTip.SetTip(grid, subtitle);
        return grid;
    }

    // ---- menus that build up from the top --------------------------------------------------------------------------------

    static Func<bool> _menuMotion = () => true;
    static bool _menuMotionInstalled;

    /// <summary>
    /// Every menu (right click, "…", a flyout, a drop-down list) opens in one motion: the card grows from 94 % at its top edge and fades in,
    /// and the text inside fades in softly with it, a little behind, on the same curve. Off with the setting "Animationen".
    /// The start values are set the moment the popup opens, before its first frame is drawn (the "Loaded" event came only after that
    /// frame: the menu flashed up and vanished before the motion began), and before the transitions are given (else going to the start
    /// values was itself animated: the menu faded out and then in again).
    /// </summary>
    void InstallMenuMotion()
    {
        _menuMotion = () => _settings.Animations;
        if (_menuMotionInstalled) return;
        _menuMotionInstalled = true;
        Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((popup, e) =>
        {
            // (a menu of the Glassy Look sits in glass: its card is the content of the glass)
            var child = popup.Child is LiquidGlassAvaloniaUI.LiquidGlassSurface { Content: Control inGlass } ? inGlass : popup.Child;
            if (e.NewValue is not true || child is not Control card) return;
            if (card is MenuFlyoutPresenter or FlyoutPresenter or Avalonia.Controls.ContextMenu || popup.TemplatedParent is ComboBox or MenuItem) UnfoldMenu(card);
        });
        // every other window (a question, a dialog) comes up as an iOS alert does: it fades in and grows softly from 96 %
        // (on a phone MainWindow is no Window at all, so the test goes through object: a direct pattern does not compile there)
        Control.LoadedEvent.AddClassHandler<Window>((w, _) => { if ((object)w is not MainWindow && w.Content is Control c) Motion.Present(c); });
    }

    static int _menuMotionRun;

    static void UnfoldMenu(Control card)
    {
        if (!_menuMotion()) return;
        var run = ++_menuMotionRun;
        var curve = Motion.EaseOut;
        // the text: the presenter of the items (a menu, a list) or of the content (a flyout)
        if (card is TemplatedControl tc) tc.ApplyTemplate();
        Control? text = card.GetVisualDescendants().OfType<ItemsPresenter>().FirstOrDefault() as Control
               ?? card.GetVisualDescendants().OfType<ContentPresenter>().FirstOrDefault(p => p.Name == "PART_ContentPresenter");
        // 1. the start, without any transition (nothing animates towards it)
        card.Transitions = null;
        card.RenderTransformOrigin = new RelativePoint(0.5, 0, RelativeUnit.Relative);
        card.Opacity = 0;
        card.RenderTransform = TransformOperations.Parse(FormattableString.Invariant($"scale({Motion.S(0.94)})"));
        if (text is not null) { text.Transitions = null; text.Opacity = 0; }
        // 2. then the motion, one curve for all of it
        card.Transitions =
        [
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = Motion.D(180), Easing = curve },
            new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Motion.D(300), Easing = curve },
        ];
        if (text is not null)
            text.Transitions = [new DoubleTransition { Property = Visual.OpacityProperty, Duration = Motion.D(300), Delay = Motion.Ms(60), Easing = curve }];
        Dispatcher.UIThread.Post(() =>
        {
            if (run != _menuMotionRun && !card.IsVisible) return;
            card.Opacity = 1;
            card.RenderTransform = TransformOperations.Parse("scale(1)");
            if (text is not null) text.Opacity = 1;
        }, DispatcherPriority.Background);
        // 3. afterwards everything goes back to the styles (first the transitions, so clearing is not animated)
        DispatcherTimer.RunOnce(() =>
        {
            card.Transitions = null; card.ClearValue(Visual.RenderTransformProperty); card.ClearValue(Visual.OpacityProperty);
            if (text is not null) { text.Transitions = null; text.ClearValue(Visual.OpacityProperty); }
        }, Motion.Ms(420));
    }
}
