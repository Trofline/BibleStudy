using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>Reader appearance settings, accent colors, quick jump, keyboard shortcuts and other comfort features.</summary>
public partial class MainWindow
{
    static readonly string[] HeadingModes = ["All", "Smart", "Mine", "Translation", "None"];
    static readonly string[] VerseNumberModes = ["Small", "Normal", "Hidden"];
    static readonly string[] CommentaryInTextModes = ["", "Verse", "End"];

    // name, accent in light theme, accent in dark theme
    static readonly (string Name, string Light, string Dark)[] Accents =
    [
        (K("Saphir"), "#2457A6", "#7DB2F2"), (K("Schiefer"), "#58616E", "#808690"), (K("Messing"), "#8A4F0F", "#E3B65F"), (K("Smaragd"), "#1B7A57", "#5BCB9C"),
        (K("Granat"), "#A02F44", "#F0889A"), (K("Amethyst"), "#6A47B8", "#B69CF6"), (K("Graphit"), "#3E4A59", "#B3BDCB"),
    ];

    bool _qolReady;

    void InitQol()
    {
        // appearance
        InitFonts();
        LineSlider.Value = _settings.LineSpacing; WidthSlider.Value = _settings.ReaderWidth; SpeakSlider.Value = _settings.SpeakRate;
        VerseNumberBox.SelectedIndex = Math.Max(0, Array.IndexOf(VerseNumberModes, _settings.VerseNumbers));
        HeadingModeBox.SelectedIndex = Math.Max(0, Array.IndexOf(HeadingModes, _settings.HeadingMode));
        TranslateMeaningsCheck.IsChecked = _settings.TranslateMeanings;
        TranslateMeaningsCheck.IsCheckedChanged += (_, _) => { _settings.TranslateMeanings = TranslateMeaningsCheck.IsChecked == true; SaveSettings(); };
        CommentariesCheck.IsChecked = _settings.ShowCommentaries;
        CommentariesCheck.IsCheckedChanged += (_, _) => { _settings.ShowCommentaries = CommentariesCheck.IsChecked == true; SaveSettings(); ApplyCommentariesSetting(_settings.ShowCommentaries); };
        JesusRedCheck.IsChecked = _settings.JesusRed; JustifyCheck.IsChecked = _settings.Justify;
        if (!_settings.MotionDefaulted) { _settings.Animations = true; _settings.MotionDefaulted = true; SaveSettings(); }
        AnimationsCheck.IsChecked = _settings.Animations; AnimationsCheck.IsCheckedChanged += (_, _) => { _settings.Animations = AnimationsCheck.IsChecked == true; SaveSettings(); Classes.Set("noanim", !_settings.Animations); GlassJelly.Enabled = _settings.Animations; GlassMagnet.On = _glassOn && _settings.Animations; };
        Classes.Set("noanim", !_settings.Animations); GlassJelly.Enabled = _settings.Animations;
        InitGlassLook();
        if (_settings.AnimationLevel is { } level) { if (level == 0) _settings.ReducedMotion = true; _settings.AnimationLevel = null; SaveSettings(); }   // "Dezent" of old
        ReducedMotionCheck.IsChecked = _settings.ReducedMotion;
        ReducedMotionCheck.IsCheckedChanged += (_, _) => { _settings.ReducedMotion = ReducedMotionCheck.IsChecked == true; SaveSettings(); ApplyMotionStrength(); };
        ApplyMotionStrength();
        // not saved: a check for a moment (how smooth it runs on this device), off at the next start
        FrameMeterCheck.IsCheckedChanged += (_, _) => { if (TopLevel.GetTopLevel(this) is { } top) FrameMeter.Set(top, FrameMeterCheck.IsChecked == true); };
        AttachedToVisualTree += (_, _) => { if (FrameMeterCheck.IsChecked == true && TopLevel.GetTopLevel(this) is { } top) FrameMeter.Set(top, true); };
        CloseAnimBox.ItemsSource = new[] { L("Weich (wegzoomen)"), L("Unscharf (verschwimmen)"), L("Dezent (nur ausblenden)"), L("Röhrenfernseher"), L("Keine") };
        CloseAnimBox.SelectedIndex = Math.Max(0, Array.IndexOf(CloseStyles, CloseStyle));
        CloseAnimBox.SelectionChanged += (_, _) => { if (CloseAnimBox.SelectedIndex >= 0) { _settings.CloseAnimation = CloseStyles[CloseAnimBox.SelectedIndex]; SaveSettings(); } };
        HeadingCheck.IsChecked = _settings.ChapterHeading; SceneCheck.IsChecked = _settings.BookScenes; InitPageBeauty(); ScrollReadCheck.IsChecked = _settings.ScrollMarksRead;
        LineLabel.Text = L("Zeilenabstand: {0:0.0}", _settings.LineSpacing); WidthLabel.Text = WidthText();
        SpeakLabel.Text = L("Vorlesen: Geschwindigkeit {0:+0;-0;normal}", _settings.SpeakRate);
        BuildAccentPanel();
        ApplyAccent(_settings.Accent);

        string WidthText() => _settings.ReaderWidth >= AppSettings.ReaderWidthFull ? L("Textbreite: ganze Breite") : L("Textbreite: {0}", _settings.ReaderWidth);
        async void Redraw() { if (_qolReady) { SaveSettings(); await RedrawChapterAsync(); } }
        LineSlider.ValueChanged += (_, e) => { _settings.LineSpacing = Math.Round(e.NewValue, 1); LineLabel.Text = L("Zeilenabstand: {0:0.0}", _settings.LineSpacing); Redraw(); };
        WidthSlider.ValueChanged += (_, e) => { _settings.ReaderWidth = (int)e.NewValue; WidthLabel.Text = WidthText(); if (_qolReady) { FitReader(); SaveSettings(); } };
        HeadingModeBox.SelectionChanged += (_, _) => { _settings.HeadingMode = HeadingModes[Math.Max(0, HeadingModeBox.SelectedIndex)]; Redraw(); };
        HeadingSizeSlider.Value = Math.Clamp(_settings.HeadingScale, 0.8, 2.0);
        HeadingSizeLabel.Text = L("Größe der Überschriften: {0} %", Math.Round(HeadingSizeSlider.Value * 100));
        HeadingSizeSlider.ValueChanged += (_, e) => { _settings.HeadingScale = Math.Round(e.NewValue, 2); HeadingSizeLabel.Text = L("Größe der Überschriften: {0} %", Math.Round(_settings.HeadingScale * 100)); Redraw(); };
        // "under the verse" is the default (also for installations made before, as long as no one chose; the notes show only with commentaries on)
        if (!_settings.CommentaryInTextDefaulted)
        {
            if (_settings.CommentaryInText == "") _settings.CommentaryInText = "Verse";
            _settings.CommentaryInTextDefaulted = true; SaveSettings();
        }
        CommentaryInTextBox.SelectedIndex = Math.Max(0, Array.IndexOf(CommentaryInTextModes, _settings.CommentaryInText));
        CommentaryInTextBox.SelectionChanged += (_, _) =>
        {
            _settings.CommentaryInText = CommentaryInTextModes[Math.Max(0, CommentaryInTextBox.SelectedIndex)];
            // in the text means wanting to see them
            if (_qolReady && _settings.CommentaryInText != "" && CommentariesCheck.IsChecked != true) CommentariesCheck.IsChecked = true;
            Redraw();
        };
        CommentaryTranslateBox.SelectedIndex = Math.Max(0, Array.IndexOf(CommentaryTranslateModes, _settings.CommentaryTranslate));
        ShowCommentaryTranslateStats();
        CommentaryTranslateBox.SelectionChanged += (_, _) =>
        {
            _settings.CommentaryTranslate = CommentaryTranslateModes[Math.Max(0, CommentaryTranslateBox.SelectedIndex)];
            _ctFailed.Clear();
            ShowCommentaryTranslateStats();
            if (_settings.CommentaryTranslate == "ollama") _ = CheckTranslateModelAsync();
            Redraw();
        };
        VerseNumberBox.SelectionChanged += (_, _) => { _settings.VerseNumbers = VerseNumberModes[Math.Max(0, VerseNumberBox.SelectedIndex)]; Redraw(); };
        JesusRedCheck.IsCheckedChanged += (_, _) => { _settings.JesusRed = JesusRedCheck.IsChecked == true; JesusFromKjvCheck.IsEnabled = _settings.JesusRed; Redraw(); };
        JesusFromKjvCheck.IsChecked = _settings.JesusFromKjv; JesusFromKjvCheck.IsEnabled = _settings.JesusRed;
        JesusFromKjvCheck.IsCheckedChanged += (_, _) => { _settings.JesusFromKjv = JesusFromKjvCheck.IsChecked == true; Redraw(); };
        OldWordsCheck.IsChecked = _settings.ExplainOldWords;
        OldWordsCheck.IsCheckedChanged += (_, _) => { _settings.ExplainOldWords = OldWordsCheck.IsChecked == true; Redraw(); };
        // own color for the words of Jesus: fixed choices, the first one ("" ) is the program default that follows the theme
        void BuildJesusColors()
        {
            JesusColorPanel.Children.Clear();
            var fixedColors = new[] { "", "#C62828", "#8B1A1A", "#D9480F", "#B8860B", "#2E7D32", "#1565C0", "#6A1B9A", "#6D4C41" };
            foreach (var hex in fixedColors.Concat(_settings.CustomJesusColors))
            {
                var chosen = hex == _settings.JesusColor;
                var dot = new PressCard
                {
                    Width = 26, Height = 26, CornerRadius = new(13), Margin = new(0, 4, 8, 4), Cursor = new Cursor(StandardCursorType.Hand),
                    BorderThickness = new(chosen ? 3 : 1), BorderBrush = chosen ? Res("BsText") : Res("BsBorder"),
                };
                if (hex.Length == 0) dot.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsJesus")); else dot.Background = new SolidColorBrush(Color.Parse(hex));
                var captured = hex;
                ToolTip.SetTip(dot, hex.Length == 0 ? L("Standard") : ColorName(hex) is { Length: > 0 } known ? known : hex);
                dot.Act = () => { _settings.JesusColor = captured; BuildJesusColors(); Redraw(); };
                dot.OnPress((_, _) => { _settings.JesusColor = captured; BuildJesusColors(); Redraw(); });
                JesusColorPanel.Children.Add(dot);
            }
            var add = new Border
            {
                Width = 26, Height = 26, CornerRadius = new(13), Margin = new(0, 4, 8, 4), Cursor = new Cursor(StandardCursorType.Hand), BorderThickness = new(1), BorderBrush = Res("BsBorder"),
                Child = new TextBlock { Text = "+", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, FontSize = 16 },
            };
            ToolTip.SetTip(add, L("Eigene Farbe wählen"));
            add.PointerPressed += (_, _) => ShowCustomColor(Color.TryParse(_settings.JesusColor, out var cur) ? cur : Color.Parse("#C62828"), hex =>
            {
                if (!fixedColors.Contains(hex, StringComparer.OrdinalIgnoreCase) && !_settings.CustomJesusColors.Contains(hex, StringComparer.OrdinalIgnoreCase))
                {
                    _settings.CustomJesusColors.Add(hex);
                    if (_settings.CustomJesusColors.Count > 6) _settings.CustomJesusColors.RemoveAt(0);
                }
                _settings.JesusColor = hex; BuildJesusColors(); Redraw();
            });
            JesusColorPanel.Children.Add(add);
        }
        BuildJesusColors();
        JustifyCheck.IsCheckedChanged += (_, _) => { _settings.Justify = JustifyCheck.IsChecked == true; Redraw(); };
        HeadingCheck.IsCheckedChanged += (_, _) => { _settings.ChapterHeading = HeadingCheck.IsChecked == true; Redraw(); };
        SceneCheck.IsCheckedChanged += (_, _) => { _settings.BookScenes = SceneCheck.IsChecked == true; EnableSceneChecks(); Redraw(); };
        SceneDaylightCheck.IsCheckedChanged += (_, _) => { _settings.SceneDaylight = SceneDaylightCheck.IsChecked == true; Redraw(); };
        SceneLifeCheck.IsCheckedChanged += (_, _) => { _settings.SceneLife = SceneLifeCheck.IsChecked == true; EnableSceneChecks(); Redraw(); };
        LargeInitialCheck.IsCheckedChanged += (_, _) => { _settings.LargeInitial = LargeInitialCheck.IsChecked == true; Redraw(); };
        PoetryCheck.IsCheckedChanged += (_, _) => { _settings.PoetryInLines = PoetryCheck.IsChecked == true; Redraw(); };
        ScrollReadCheck.IsCheckedChanged += (_, _) => { _settings.ScrollMarksRead = ScrollReadCheck.IsChecked == true; SaveSettings(); };
        SpeakSlider.ValueChanged += (_, e) => { _settings.SpeakRate = (int)e.NewValue; SpeakLabel.Text = L("Vorlesen: Geschwindigkeit {0:+0;-0;normal}", _settings.SpeakRate); SaveSettings(); };
        ClearHistoryBtn.Click += (_, _) => { _settings.SearchHistory.Clear(); SaveSettings(); if (_searchStart) FillSearchStart(); };
        ResetSettingsBtn.Click += (_, _) =>
        {
            FontSlider.Value = 22; LineSlider.Value = 1.7; WidthSlider.Value = 760; ChooseReaderFont(DefaultReaderFont); VerseNumberBox.SelectedIndex = 0; HeadingModeBox.SelectedIndex = 0; HeadingSizeSlider.Value = 1.1;
            JesusRedCheck.IsChecked = true; _settings.JesusColor = ""; BuildJesusColors(); JustifyCheck.IsChecked = false; HeadingCheck.IsChecked = true; SceneCheck.IsChecked = true; SceneDaylightCheck.IsChecked = SceneLifeCheck.IsChecked = SceneSeasonsCheck.IsChecked = SceneWeatherCheck.IsChecked = LargeInitialCheck.IsChecked = PoetryCheck.IsChecked = OldWordsCheck.IsChecked = true; ApplyAccent(AppSettings.DefaultAccent); BuildAccentPanel();
        };

        ReaderScroll.ScrollChanged += (_, _) => MoveReaderScene();
        InitReadingProgress();

        // reading: mark as read at the end of the chapter
        ReaderScroll.ScrollChanged += (_, _) =>
        {
            if (!_settings.ScrollMarksRead || _curBook == "" || _read.Contains((_curBook, _curChapter))) return;
            if (ReaderScroll.Extent.Height > ReaderScroll.Viewport.Height + 40 && ReaderScroll.Offset.Y + ReaderScroll.Viewport.Height >= ReaderScroll.Extent.Height - 24)
                SetRead(_curBook, [_curChapter], true);
        };

        // focus mode belongs to one session: a program closed in it starts normal, and the reading bar must not stay hidden then
        _settings.FocusMode = false;

        // side panel remembers its tab
        if (_settings.SideTab >= 0 && _settings.SideTab < SideTabs.ItemCount) SideTabs.SelectedIndex = _settings.SideTab;
        SideTabs.SelectionChanged += (_, e) => { if (e.Source == SideTabs) { _settings.SideTab = SideTabs.SelectedIndex; } };

        // quick jump and shortcuts
        InitPalette();
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnChapterKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);
        ReaderHost.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) UpdateReadBar(); };
        ActualThemeVariantChanged += (_, _) => ApplyAccent(_settings.Accent);
        _qolReady = true;
    }

    // ---- accent color -------------------------------------------------------------------------------------------------

    /// <summary>The colours of a ready-made accent, or of an own one ("#RRGGBB": made readable on paper and on the dark background).</summary>
    static (string Name, string Light, string Dark) AccentOf(string name)
    {
        var known = Accents.FirstOrDefault(a => a.Name == name);
        if (known.Name is not null) return known;
        if (name.StartsWith('#') && Color.TryParse(name, out var c))
            return (name, HexOf(Readable(c, Color.Parse("#FFFCF6"), Colors.Black)), HexOf(Readable(c, Color.Parse("#161A20"), Colors.White)));
        return Accents[0];
    }

    static double Luminance(Color c)
    {
        static double F(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * F(c.R) + 0.7152 * F(c.G) + 0.0722 * F(c.B);
    }

    /// <summary>The colour, moved towards <paramref name="toward"/> just far enough that text in it can be read on <paramref name="background"/> (contrast 4.5).</summary>
    static Color Readable(Color c, Color background, Color toward)
    {
        for (var t = 0.0; t <= 1.0001; t += 0.04)
        {
            var m = Mix(c, toward, t);
            var l1 = Luminance(m) + 0.05; var l2 = Luminance(background) + 0.05;
            if ((Math.Max(l1, l2) / Math.Min(l1, l2)) >= 4.5) return m;
        }
        return toward;
    }

    void BuildAccentPanel()
    {
        AccentPanel.Children.Clear();
        foreach (var (name, light, dark) in Accents.Concat(_settings.CustomAccents.Where(h => Color.TryParse(h, out _)).Select(AccentOf)))
        {
            var custom = name.StartsWith('#');
            var dot = new PressCard
            {
                Width = 26, Height = 26, CornerRadius = new(13), Margin = new(0, 0, 8, 0), Cursor = new Cursor(StandardCursorType.Hand),
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops = { new GradientStop(Color.Parse(light), 0.5), new GradientStop(Color.Parse(dark), 0.5) },
                },
                BorderThickness = new(name == _settings.Accent ? 3 : 1), BorderBrush = name == _settings.Accent ? Res("BsText") : Res("BsBorder"),
            };
            ToolTip.SetTip(dot, custom ? name : L(name));
            var captured = name;
            dot.Act = () => { ApplyAccent(captured); BuildAccentPanel(); };
            dot.OnPress((_, e) =>
            {
                if (e.GetCurrentPoint(dot).Properties.IsRightButtonPressed) return;
                ApplyAccent(captured); BuildAccentPanel();
            });
            if (custom)
            {
                var remove = new MenuItem { Header = L("Entfernen") };
                remove.Click += (_, _) =>
                {
                    _settings.CustomAccents.Remove(captured);
                    if (_settings.Accent == captured) ApplyAccent(AppSettings.DefaultAccent);
                    SaveSettings(); BuildAccentPanel();
                };
                dot.ContextMenu = new ContextMenu { ItemsSource = new[] { remove } };
            }
            AccentPanel.Children.Add(dot);
        }
        var add = new PressCard
        {
            Width = 26, Height = 26, CornerRadius = new(13), Margin = new(0, 0, 8, 0), Cursor = new Cursor(StandardCursorType.Hand),
            BorderThickness = new(1), BorderBrush = Res("BsBorder"),
            Child = new TextBlock { Text = "+", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, FontSize = 16 },
        };
        ToolTip.SetTip(add, L("Eigene Akzentfarbe wählen"));
        add.Act = () => ShowCustomAccent();
        add.OnPress((_, _) => ShowCustomAccent());
        AccentPanel.Children.Add(add);
    }

    /// <summary>A window with a colour picker; the program shows the colour at once and keeps the old one when the user cancels.</summary>
    void ShowCustomAccent()
    {
        var before = _settings.Accent;
        var start = Color.TryParse(before, out var cur) ? cur : Color.Parse(AccentOf(before).Light);
        var picker = new ColorView { Color = start, IsAlphaVisible = false };
        var save = new Button { Content = L("Speichern"), Classes = { "primary" }, Margin = new(8, 0, 0, 0) };
        var cancel = new Button { Content = L("Abbrechen") };
        var hint = new TextBlock { Text = L("Die Farbe wird für Hell und Dunkel so angepasst, dass Schrift darauf lesbar bleibt."), Classes = { "caption" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var stack = new StackPanel
        {
            Spacing = 10, Margin = new(20),
            Children =
            {
                new TextBlock { Text = L("Eigene Akzentfarbe wählen"), Classes = { "h2" } }, picker, hint,
                new ButtonRow { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, Children = { cancel, save } },
            },
        };
        var win = new Window { Title = L("Eigene Akzentfarbe wählen"), Width = 420, SizeToContent = SizeToContent.Height, CanResize = false, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = stack };
        var saved = false;
        var chosen = start;
        picker.ColorChanged += (_, e) => { chosen = e.NewColor; ApplyAccent(HexOf(chosen), persist: false); };
        save.Click += (_, _) =>
        {
            saved = true;
            var hex = HexOf(chosen);
            if (!_settings.CustomAccents.Contains(hex)) _settings.CustomAccents.Add(hex);
            if (_settings.CustomAccents.Count > 8) _settings.CustomAccents.RemoveAt(0);
            ApplyAccent(hex); BuildAccentPanel(); win.Close();
        };
        cancel.Click += (_, _) => win.Close();
        win.Closed += (_, _) => { if (!saved) { ApplyAccent(before); BuildAccentPanel(); } };
        win.Show(this);
    }

    static string HexOf(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>Sets the accent colour; with <paramref name="persist"/> false it is only shown (while the picker is open).</summary>
    void ApplyAccent(string name, bool persist = true) => ResourceBatch.Run(() => ApplyAccentCore(name, persist));

    void ApplyAccentCore(string name, bool persist = true)
    {
        var accent = AccentOf(name);
        if (persist) _settings.Accent = accent.Name;
        var res = Application.Current!.Resources;
        // Fluent derives sliders, check boxes and focus rings from the system accent
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var baseColor = Color.Parse(dark ? accent.Dark : LightAccent(accent.Light));
        res["SystemAccentColor"] = baseColor;
        res["SystemAccentColorLight1"] = Mix(baseColor, Colors.White, 0.15); res["SystemAccentColorLight2"] = Mix(baseColor, Colors.White, 0.3); res["SystemAccentColorLight3"] = Mix(baseColor, Colors.White, 0.45);
        res["SystemAccentColorDark1"] = Mix(baseColor, Colors.Black, 0.15); res["SystemAccentColorDark2"] = Mix(baseColor, Colors.Black, 0.3); res["SystemAccentColorDark3"] = Mix(baseColor, Colors.Black, 0.45);
        foreach (var (variant, hex, paper) in new[] { (ThemeVariant.Light, LightAccent(accent.Light), CurrentLight.Surface), (ThemeVariant.Dark, accent.Dark, CurrentDark.Surface) })
        {
            if (!res.ThemeDictionaries.TryGetValue(variant, out var provider) || provider is not ResourceDictionary d) continue;
            var c = Color.Parse(hex);
            var soft = Mix(Color.Parse(paper), c, variant == ThemeVariant.Dark ? 0.24 : 0.2);
            var solid = new SolidColorBrush(c); var softBrush = new SolidColorBrush(soft);
            d["BsAccent"] = solid; d["BsVerseNumber"] = solid; d["BsAccentSoft"] = softBrush;
            // the pointer over a filled button: a solid shade of it (see Button.primary:pointerover in App.axaml)
            var dark2 = variant == ThemeVariant.Dark;
            d["BsAccentHover"] = new SolidColorBrush(Mix(c, dark2 ? Colors.White : Colors.Black, dark2 ? 0.12 : 0.1));
            d["BsAccentSoftHover"] = new SolidColorBrush(Mix(soft, dark2 ? Colors.White : Colors.Black, 0.05));
            d["BsAccentGlass"] = new SolidColorBrush(Color.FromArgb(0x2E, c.R, c.G, c.B));   // the chosen place on glass (it was always brass)
            d["TabItemHeaderForegroundSelected"] = solid; d["TabItemHeaderForegroundSelectedPointerOver"] = solid;
            d["TabItemHeaderBackgroundSelected"] = softBrush; d["TabItemHeaderBackgroundSelectedPointerOver"] = softBrush;
        }
        // the glass grounds (page wash, side panel) are mixed from the accent: mix them again
        if (_glassOn) ApplyGlassCardStyle();
        if (persist) SaveSettings();
    }

    static Color Mix(Color a, Color b, double t) =>
        Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    // ---- quick jump ---------------------------------------------------------------------------------------------------

    async Task QuickJumpAsync(string text)
    {
        if (text.Length == 0) return;
        if (PassageParser.Parse(text, out var single) is { } p && single) { await GoToPassageAsync(p[0]); Focus(); return; }
        if (DocumentLinks.BookId(text) is { } book && _books.Any(b => b.Id == book)) { await GoToAsync(book, 1); Focus(); return; }
        SetPanelOpen(true);
        SideTabs.SelectedIndex = 0;
        SearchBox.Text = text;
        await SearchAsync();
    }

    // ---- shortcuts ----------------------------------------------------------------------------------------------------

    /// <summary>Ctrl+C on a chosen verse: only the place ("Genesis 15,2"; several verses as "Genesis 15,2–4, 7"), without the text. Ctrl+Shift+C copies the verse with its place.</summary>
    async Task CopyPlaceAsync()
    {
        if (ForeignChosen is { } f) { await CopyForeignPlaceAsync(f.At); return; }
        var verses = ChosenVerses();
        if (verses.Count == 0 || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) { StatusText.Text = L("Erst einen Vers anklicken."); return; }
        var place = PlaceOf(verses);
        await clipboard.SetTextAsync(place);
        StatusText.Text = L("Stelle kopiert: {0}", place);
    }

    /// <summary>The chosen verses with their place and translation; several verses carry their small numbers ("¹⁶ … ¹⁷ …" – Joh 3,16–17).</summary>
    async Task CopyVerseAsync()
    {
        if (ForeignChosen is { } f) { await CopyForeignVerseAsync(f.Col, f.At); return; }
        var verses = ChosenVerses();
        if (verses.Count == 0 || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) { StatusText.Text = L("Erst einen Vers anklicken."); return; }
        var place = PlaceOf(verses);
        var info = TranslationBox.SelectedItem as TranslationInfo;
        var tr = info?.ShortName ?? "";
        if (verses.Any(n => _curChapterData?.Verses.FirstOrDefault(v => v.Number == n)?.Change is { Shown: true })) tr += ", " + L("von mir geändert");   // never as if the Bible read so
        // source with the license: the address of the license text unless the translation is public domain
        var license = info is { License.PublicDomain: false, LicenseUrl: { Length: > 0 } url } ? "\n" + url : "";
        await clipboard.SetTextAsync($"{Loc.Quote(PassageQuote(verses))} – {place} ({tr}){license}");
        StatusText.Text = L("{0} kopiert.", place);
    }

    void ToggleFocusMode()
    {
        _settings.FocusMode = !_settings.FocusMode;
        var focus = _settings.FocusMode;
        TopBar.IsVisible = !focus; TabBar.IsVisible = !focus; StatusBar.IsVisible = !focus; FocusBar.IsVisible = focus; UpdateReadBar();
        if (focus)
        {
            _preFocus = (WindowState, SidePanel.IsVisible);
            SidePanel.IsVisible = SideSplitter.IsVisible = false; WindowState = WindowState.FullScreen;
        }
        else
        {
            var (state, sideOpen) = _preFocus ?? (WindowState.Normal, _settings.SideOpen);
            _preFocus = null;
            WindowState = state;
            SetPanelOpen(sideOpen);
        }
    }

    void UpdateTitle(string book, int chapter, string translation) => Title = L("{0} {1} · {2} – BibleStudy", book, chapter, translation);

    /// <summary>The setting "Reduced motion": every movement of the program half as strong (Motion.Strength for code, the window class
    /// "lessmotion" for the styles in Design/ReducedMotion.axaml).</summary>
    void ApplyMotionStrength()
    {
        Motion.Strength = _settings.ReducedMotion ? Motion.Reduced : 1;
        Classes.Set("lessmotion", _settings.ReducedMotion);
    }
}
