using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// The typeface of the reading text: good book faces that come with the program (so they look the same on every device), and those of the
/// system that are installed. Each is chosen on a small card set in it, and the beginning of the open chapter below shows the page with its size and
/// line spacing.
/// </summary>
public partial class MainWindow
{
    const string DefaultReaderFont = "Crimson Text";

    // SIL Open Font License, bundled in Assets/Fonts; Inter comes with Avalonia.Fonts.Inter
    static readonly Dictionary<string, FontFamily> BundledFonts = new()
    {
        [DefaultReaderFont] = UiSerif,
        ["Literata"] = new("avares://BibleStudy.App/Assets/Fonts#Literata, Cambria, Georgia, serif"),
        ["Source Serif 4"] = new("avares://BibleStudy.App/Assets/Fonts#Source Serif 4, Cambria, Georgia, serif"),
        ["EB Garamond"] = new("avares://BibleStudy.App/Assets/Fonts#EB Garamond, Cambria, Georgia, serif"),
        ["Lora"] = new("avares://BibleStudy.App/Assets/Fonts#Lora, Cambria, Georgia, serif"),
        ["Inter"] = new("fonts:Inter#Inter, Segoe UI, sans-serif"),
    };
    static readonly string[] SystemReaderFonts = ["Georgia", "Cambria", "Palatino Linotype", "Segoe UI", "Verdana"];

    static FontFamily FontOf(string name) => BundledFonts.TryGetValue(name, out var font) ? font : new FontFamily(name + ", Cambria, Georgia, serif");

    void InitFonts()
    {
        // built when the settings are opened: asking for the fonts of the system would only slow the start
        FontPanel.AttachedToVisualTree += (_, _) => BuildFontPanel();
        ActualThemeVariantChanged += (_, _) => { if (FontPanel.Children.Count > 0) BuildFontPanel(); };
        // posted: the handlers that take the new value into the settings may come after these
        void Later(Action show) => Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (FontPanel.Children.Count > 0) show(); });
        FontSlider.ValueChanged += (_, _) => Later(ShowFontPreview);
        LineSlider.ValueChanged += (_, _) => Later(ShowFontPreview);
        JustifyCheck.IsCheckedChanged += (_, _) => Later(ShowFontPreview);
        ReadableTextCheck.IsCheckedChanged += (_, _) => Later(BuildFontPanel);
    }

    void BuildFontPanel()
    {
        FontPanel.Children.Clear();
        var installed = FontManager.Current.SystemFonts.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var name in BundledFonts.Keys.Concat(SystemReaderFonts.Where(installed.Contains))) FontPanel.Children.Add(FontCard(name));
        ShowFontPreview();
    }

    Control FontCard(string name)
    {
        var chosen = name == _settings.ReaderFont && !_settings.ReadableText;
        var sample = new TextBlock { Text = "Aa", FontFamily = FontOf(name), FontSize = 28, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        sample.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsText"));
        var page = new Border { Width = 84, Height = 58, CornerRadius = new(12), BorderThickness = new(chosen ? 3 : 1), Child = sample };
        page.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsBackground"));
        page.Bind(Border.BorderBrushProperty, this.GetResourceObservable(chosen ? "BsAccent" : "BsBorder"));
        var label = new TextBlock { Text = name.Replace(" Linotype", ""), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, FontWeight = chosen ? FontWeight.SemiBold : FontWeight.Normal };
        label.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(chosen ? "BsText" : "BsMuted"));
        var card = new Button { Tag = name, Background = Brushes.Transparent, BorderThickness = new(0), Padding = new(0), Margin = new(0, 0, 10, 8), Cursor = new Cursor(StandardCursorType.Hand), Content = new StackPanel { Spacing = 5, Children = { page, label } } };
        Avalonia.Automation.AutomationProperties.SetName(card, name);
        card.Click += (_, _) => ChooseReaderFont(name);
        return card;
    }

    void ChooseReaderFont(string name)
    {
        _settings.ReaderFont = name;
        if (_settings.ReadableText) ReadableTextCheck.IsChecked = false;   // the plain wide face would stay in its place
        SaveSettings();
        BuildFontPanel();
        _ = RedrawChapterAsync();
    }

    /// <summary>The beginning of the open chapter, set as the page sets it.</summary>
    void ShowFontPreview()
    {
        var text = string.Join(" ", (_curChapterData?.Verses ?? []).Select(v => v.Text.Trim()).Where(t => t.Length > 0).Take(3));
        FontPreview.IsVisible = text.Length > 0;
        if (text.Length == 0) return;
        if (text.Length > 160 && text.LastIndexOf(' ', 160) is > 0 and var word) text = text[..word].TrimEnd(',', ';', ':', ' ') + " …";
        FontPreviewText.Text = text;
        FontPreviewText.FontFamily = ScriptureFont;
        FontPreviewText.FontSize = _settings.FontSize;
        FontPreviewText.LineHeight = _settings.FontSize * _settings.LineSpacing;
        FontPreviewText.TextAlignment = _settings.Justify ? TextAlignment.Justify : TextAlignment.Start;
        FontPreviewText.FlowDirection = (TranslationBox.SelectedItem as BibleStudy.Core.Models.TranslationInfo)?.TextDirection == "rtl" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }
}
