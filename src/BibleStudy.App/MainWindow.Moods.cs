using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// The moods for reading: paper, parchment, sepia, night blue and true black, each chosen with one click on a small page that shows it. A mood is a
/// light or dark design with its background; the finer choices (own dark color, accent) stay where they are, below.
/// </summary>
public partial class MainWindow
{
    /// <summary>A light paper: page, cards, raised parts, hover, lines and the ink on it.</summary>
    sealed record LightPalette(string Key, string Background, string Surface, string Surface2, string Hover, string Border, string Text, string Muted, string Card, string CardInner);

    static readonly LightPalette[] LightPalettes =
    [
        new("Papier", "#F6F1E6", "#FFFCF6", "#EFE8D8", "#E8DFCB", "#E2D9C5", "#24201A", "#6B6354", "#FFFDF8", "#F3EDE0"),
        new("Pergament", "#EFE1C2", "#F8EED6", "#E7D7B2", "#DECB9F", "#D4C096", "#2E2413", "#65573A", "#F9F0DA", "#ECDDBB"),
        new("Sepia", "#E3CDAF", "#EFDDC4", "#D9C09E", "#CEB38E", "#C3A781", "#3B2413", "#684A31", "#F0DFC7", "#DFC8A8"),
    ];

    LightPalette CurrentLight => LightPalettes.FirstOrDefault(p => p.Key == _settings.LightBackground) ?? LightPalettes[0];

    /// <summary>The accent on the light paper: on the darker papers deepened as far as text in it needs to be read.</summary>
    string LightAccent(string hex) => CurrentLight == LightPalettes[0] ? hex : HexOf(Readable(Color.Parse(hex), Color.Parse(CurrentLight.Background), Colors.Black));

    void ApplyLightBackground() => ResourceBatch.Run(() =>
    {
        if (!Application.Current!.Resources.ThemeDictionaries.TryGetValue(ThemeVariant.Light, out var provider) || provider is not ResourceDictionary d) return;
        var p = CurrentLight;
        IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));
        var surface = Color.Parse(p.Surface);
        d["BsBackground"] = B(p.Background); d["BsSurface"] = B(p.Surface); d["BsSurface2"] = B(p.Surface2); d["BsHover"] = B(p.Hover);
        d["BsCard"] = B(p.Card); d["BsCardInner"] = B(p.CardInner); d["BsAccentFg"] = B(p.Surface);
        d["BsChipGlass"] = new SolidColorBrush(Color.FromArgb(0xB8, surface.R, surface.G, surface.B));
        d["ComboBoxBackgroundPointerOver"] = B(p.Hover); d["ComboBoxBackgroundPressed"] = B(p.Hover);
        d["TabItemHeaderBackgroundUnselectedPointerOver"] = B(p.Hover);
        d["MenuFlyoutPresenterBackground"] = B(p.Surface); d["MenuFlyoutPresenterBorderBrush"] = B(p.Border);
        d["MenuFlyoutItemBackgroundPointerOver"] = B(p.Surface2); d["MenuFlyoutItemBackgroundPressed"] = B(p.Hover);
        SetTextColors(d, ThemeVariant.Light, p.Text, p.Muted, p.Border);
    });

    /// <summary>The ink of a palette; with "high contrast" on it is kept for later and the stronger one stays.</summary>
    void SetTextColors(ResourceDictionary d, ThemeVariant variant, string text, string muted, string border)
    {
        foreach (var (key, hex) in new[] { ("BsText", text), ("BsMuted", muted), ("BsBorder", border) }) { var b = new SolidColorBrush(Color.Parse(hex)); _plainColors[(variant, key)] = b; d[key] = b; }
        foreach (var key in new[] { "MenuFlyoutItemForeground", "MenuFlyoutItemForegroundPointerOver", "MenuFlyoutItemForegroundPressed", "TabItemHeaderForegroundUnselectedPointerOver", "MenuFlyoutSubItemChevronPointerOver", "MenuFlyoutSubItemChevronSubMenuOpened" }) d[key] = new SolidColorBrush(Color.Parse(text));
        foreach (var key in new[] { "TabItemHeaderForegroundUnselected", "MenuFlyoutItemKeyboardAcceleratorTextForeground", "MenuFlyoutItemKeyboardAcceleratorTextForegroundPointerOver", "MenuFlyoutSubItemChevron" }) d[key] = new SolidColorBrush(Color.Parse(muted));
        if (_settings.HighContrast) ApplyContrastCore();
    }

    void BuildMoodPanel()
    {
        MoodPanel.Children.Clear();
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        foreach (var p in LightPalettes) MoodPanel.Children.Add(MoodCard(p.Key switch { "Pergament" => L("Pergament"), "Sepia" => L("Sepia"), _ => L("Papier") }, p.Background, p.Text, p.Muted, !dark && CurrentLight == p, () => ChooseMood(p.Key, null)));
        foreach (var key in new[] { "Nachtblau", "Schwarz" })
        {
            var p = DarkPalettes.First(x => x.Key == key);
            MoodPanel.Children.Add(MoodCard(key == "Schwarz" ? L("Nachtschwarz") : L("Nachtblau"), p.Background, p.Text, p.Muted, dark && CurrentDark == p, () => ChooseMood(null, key)));
        }
    }

    /// <summary>A small page in the colors of a mood, with its name below.</summary>
    Control MoodCard(string name, string paper, string ink, string muted, bool chosen, Action choose)
    {
        IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));
        Border Line(double width) => new() { Height = 2, Width = width, CornerRadius = new(1), Background = B(muted), Opacity = 0.55, HorizontalAlignment = HorizontalAlignment.Left };
        var page = new Border
        {
            Width = 84, Height = 62, CornerRadius = new(12), Background = B(paper), BorderThickness = new(chosen ? 3 : 1), BorderBrush = chosen ? Res("BsAccent") : Res("BsBorder"), Padding = new(chosen ? 8 : 10, chosen ? 2 : 4),
            Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 4, Children = { new TextBlock { Text = "Aa", FontFamily = UiSerif, FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = B(ink), LineHeight = 24 }, Line(56), Line(38) } },
        };
        var label = new TextBlock { Text = name, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, FontWeight = chosen ? FontWeight.SemiBold : FontWeight.Normal };
        label.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(chosen ? "BsText" : "BsMuted"));
        var card = new Button { Background = Brushes.Transparent, BorderThickness = new(0), Padding = new(0), Margin = new(0, 0, 10, 8), Cursor = new Cursor(StandardCursorType.Hand), Content = new StackPanel { Spacing = 5, Children = { page, label } } };
        Avalonia.Automation.AutomationProperties.SetName(card, name);
        card.Click += (_, _) => choose();
        return card;
    }

    void ChooseMood(string? light, string? dark) => FadeLook(() => TakeMood(light, dark));

    void TakeMood(string? light, string? dark)
    {
        if (light is not null) { _settings.LightBackground = light; ApplyLightBackground(); }
        if (dark is not null) DarkBackgroundBox.SelectedIndex = Array.FindIndex(DarkPalettes, p => p.Key == dark);   // its own handler applies it
        ApplyAccent(_settings.Accent);
        var theme = light is not null ? 1 : 2;
        if (ThemeBox.SelectedIndex != theme) ThemeBox.SelectedIndex = theme;   // redraws the chapter
        else _ = RedrawChapterAsync();   // the landscape and the marks are mixed with the page
        SaveSettings();
        BuildMoodPanel();
    }
}
