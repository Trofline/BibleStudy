using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;

namespace BibleStudy.App;

/// <summary>
/// Favourite translations: the two or three Bibles one works with are starred (in the settings or in the picker) and stand first in the
/// translation picker, as little books on a shelf; all others wait behind "All translations". Every translation is drawn as a small book
/// with its abbreviation on the cover, so that a name like "Schlachter" is seen at once to be a Bible.
/// </summary>
public partial class MainWindow
{
    StackPanel? _favSettingsList;
    TextBox? _favSettingsFilter;

    // ---- the favourites themselves ------------------------------------------------------------------------------------

    bool IsFavoriteTranslation(string id) => _settings.FavoriteTranslations.Contains(id);

    /// <summary>The starred translations that exist (an imported one may have been removed since), in the order they were starred.</summary>
    List<TranslationInfo> FavoriteTranslationList() =>
        [.. _settings.FavoriteTranslations.Select(id => _all.FirstOrDefault(t => t.Id == id)).OfType<TranslationInfo>()];

    void ToggleFavoriteTranslation(string id)
    {
        if (!_settings.FavoriteTranslations.Remove(id)) _settings.FavoriteTranslations.Add(id);
        SaveSettings();
        RefreshFavoriteSettings();
    }

    /// <summary>Opens a translation, also one of another language (the language follows).</summary>
    void OpenTranslation(TranslationInfo t) => SetTranslation(t.Id);

    // ---- the cover ----------------------------------------------------------------------------------------------------

    /// <summary>Leather colours of the covers (cover, spine); a translation always gets the same one.</summary>
    static readonly (Color Cover, Color Spine)[] CoverColors =
    [
        (Color.Parse("#7B2F32"), Color.Parse("#561E21")),   // burgundy
        (Color.Parse("#22406A"), Color.Parse("#162C4B")),   // navy
        (Color.Parse("#2F5B45"), Color.Parse("#1F3F2F")),   // forest green
        (Color.Parse("#6A4326"), Color.Parse("#4A2E18")),   // brown leather
        (Color.Parse("#433A6E"), Color.Parse("#2D274D")),   // indigo
        (Color.Parse("#2B5661"), Color.Parse("#1C3B43")),   // slate teal
        (Color.Parse("#7A5520"), Color.Parse("#563B14")),   // tan
        (Color.Parse("#57304F"), Color.Parse("#3C2037")),   // plum
    ];

    static readonly Color CoverGold = Color.Parse("#E6C67E");

    static int StableHash(string s)
    {
        unchecked
        {
            var h = 17;
            foreach (var c in s) h = h * 31 + c;
            return h & 0x7fffffff;
        }
    }

    /// <summary>
    /// A small book: spine, leather cover with a gold frame and the abbreviation of the translation embossed on it, the pages showing at the edge.
    /// Below 40 px wide only the first letters fit.
    /// </summary>
    Control TranslationCover(TranslationInfo t, double width, bool selected = false)
    {
        var height = Math.Round(width * 1.36);
        var (cover, spine) = CoverColors[StableHash(t.Id) % CoverColors.Length];
        var tiny = width < 40;
        var gold = new SolidColorBrush(CoverGold);
        var label = tiny ? new string(t.ShortName.Where(char.IsLetterOrDigit).Take(width < 30 ? 2 : 3).ToArray()) : t.ShortName;
        if (label.Length == 0) label = "✝";
        var fontSize = tiny ? Math.Max(8, width * 0.3) : Math.Clamp(width * 0.84 / Math.Max(3, label.Length), 9, width * 0.24);

        var title = new TextBlock
        {
            Text = label, FontFamily = UiSerif, FontWeight = FontWeight.Bold, FontSize = fontSize, Foreground = gold,
            TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, LetterSpacing = tiny ? 0 : 0.6,
        };
        Control face;
        if (tiny) face = title;
        else
        {
            // a frame of gold lines with a small cross above the title, as on the cover of a Bible
            Control Rule() => new Border { Height = 1, Width = width * 0.34, Background = gold, Opacity = 0.75, HorizontalAlignment = HorizontalAlignment.Center };
            var cross = new TextBlock { Text = "✝", FontSize = Math.Max(8, width * 0.13), Foreground = gold, Opacity = 0.85, HorizontalAlignment = HorizontalAlignment.Center };
            var lang = new TextBlock { Text = t.Language.ToUpperInvariant(), FontSize = Math.Max(7, width * 0.09), Foreground = gold, Opacity = 0.7, LetterSpacing = 1.2, HorizontalAlignment = HorizontalAlignment.Center };
            face = new Border
            {
                BorderBrush = gold, BorderThickness = new(1), CornerRadius = new(2), Margin = new(width * 0.06), Opacity = 0.95,
                Child = new Grid
                {
                    RowDefinitions = new("*,Auto,*"),
                    Children =
                    {
                        new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 4), Children = { cross, Rule() } },
                        Row(title, 1),
                        Row(new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 4, 0, 0), Children = { Rule(), lang } }, 2),
                    },
                },
            };
        }
        static Control Row(Control c, int row) { Grid.SetRow(c, row); return c; }

        var spineWidth = Math.Max(3, width * 0.11);
        var coverBorder = new Border
        {
            CornerRadius = new(2, 5, 5, 2), Margin = new(0, 0, Math.Max(2, width * 0.05), 0),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Lighten(cover, 0.12), 0), new GradientStop(cover, 0.55), new GradientStop(spine, 1) },
            },
            BoxShadow = selected ? BoxShadows.Parse($"0 0 0 2 {ToHex(CoverGold)}") : BoxShadows.Parse("0 2 6 0 #50000000"),
            Child = new Grid
            {
                ColumnDefinitions = new($"{spineWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)},*"),
                Children =
                {
                    // the spine with a light crease where the cover bends
                    new Border { CornerRadius = new(2, 0, 0, 2), Background = new SolidColorBrush(spine), BorderBrush = new SolidColorBrush(Lighten(spine, 0.25)), BorderThickness = new(0, 0, 1, 0) },
                    Col(face, 1),
                },
            },
        };
        static Control Col(Control c, int col) { Grid.SetColumn(c, col); return c; }
        // the block of pages: a cream edge behind the cover with thin lines
        var pages = new Border
        {
            CornerRadius = new(0, 3, 3, 0), Margin = new(spineWidth, Math.Max(2, height * 0.03), 0, Math.Max(2, height * 0.03)),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#D9CCB0"), 0), new GradientStop(Color.Parse("#F3EBD8"), 0.6), new GradientStop(Color.Parse("#CDBF9F"), 1) },
            },
        };
        var book = new Grid { Width = width, Height = height, Children = { pages, coverBorder } };
        ToolTip.SetTip(book, t.Name);
        return book;
    }

    static Color Lighten(Color c, double k) =>
        Color.FromRgb((byte)(c.R + (255 - c.R) * k), (byte)(c.G + (255 - c.G) * k), (byte)(c.B + (255 - c.B) * k));

    static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>A book lifts a little under the mouse and gives way under the finger.</summary>
    void LiftOnHover(Control c)
    {
        if (!_settings.Animations) return;
        c.Transitions = [new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(160), Easing = new CubicEaseOut() }];
        c.RenderTransform = TransformOperations.Parse("translateY(0px)");
        c.PointerEntered += (_, _) => c.RenderTransform = TransformOperations.Parse("translateY(-4px)");
        c.PointerExited += (_, _) => c.RenderTransform = TransformOperations.Parse("translateY(0px)");
        c.PointerPressed += (_, _) => c.RenderTransform = TransformOperations.Parse("scale(0.95)");
        c.PointerCaptureLost += (_, _) => c.RenderTransform = TransformOperations.Parse("translateY(0px)");
    }

    // ---- the shelf at the top of the translation picker ---------------------------------------------------------------

    /// <summary>A favourite as a book on the shelf: tap opens it, the menu (right click or holding the finger) takes it off the shelf.</summary>
    Control ShelfBook(TranslationInfo t, string? current, Action close, Action changed)
    {
        var selected = t.Id == current;
        var name = new TextBlock
        {
            Text = t.Name, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center, Width = 88, HorizontalAlignment = HorizontalAlignment.Center,
            FontWeight = selected ? FontWeight.SemiBold : FontWeight.Normal,
        };
        name.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(selected ? "BsAccent" : "BsText"));
        var cover = TranslationCover(t, 64, selected);
        var b = new Button
        {
            Content = new StackPanel { Spacing = 6, Children = { cover, name } },
            Padding = new(4, 6), Margin = new(0, 0, 8, 8), Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        b.Classes.Add("ghost");
        ToolTip.SetTip(b, $"{t.Name} ({t.ShortName}, {LangLabel(t.LanguageName)})");
        b.Click += (_, _) => { close(); if (!selected) OpenTranslation(t); };
        var menu = new MenuFlyout();
        var off = new MenuItem { Header = L("Aus den Lieblingsübersetzungen nehmen") };
        off.Click += (_, _) => { ToggleFavoriteTranslation(t.Id); changed(); };
        menu.Items.Add(off);
        b.ContextFlyout = menu;
        LiftOnHover(cover);
        return b;
    }

    // ---- the card in the settings -------------------------------------------------------------------------------------

    /// <summary>The card "Favourite translations", placed with the import of translations (it is found under "Translations and sources").</summary>
    void InitTranslationFavorites()
    {
        _favSettingsList = new StackPanel { Spacing = 4 };
        _favSettingsFilter = new TextBox { PlaceholderText = L("Übersetzung suchen …"), IsVisible = false };
        TapToType(_favSettingsFilter);
        _favSettingsFilter.TextChanged += (_, _) => RefreshFavoriteSettings();
        var card = new Border
        {
            Classes = { "card" },
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock { Classes = { "eyebrow" }, Text = L("LIEBLINGSÜBERSETZUNGEN") },
                    new TextBlock
                    {
                        Classes = { "caption" }, TextWrapping = TextWrapping.Wrap,
                        Text = L("Tippe auf den Stern bei den Übersetzungen, mit denen du arbeitest. Beim Wechseln der Übersetzung stehen sie ganz oben als Bücher im Regal, auch aus anderen Sprachen; alle anderen findest du dort unter „Alle Übersetzungen“."),
                    },
                    _favSettingsFilter,
                    _favSettingsList,
                },
            },
        };
        SettingsStack.Children.Add(card);   // last of the cards: its number in the areas of the settings is the next free one
        LanguageBox.SelectionChanged += (_, _) => RefreshFavoriteSettings();
        RefreshFavoriteSettings();
    }

    void RefreshFavoriteSettings()
    {
        if (_favSettingsList is not { } list || _favSettingsFilter is not { } filter) return;
        list.Children.Clear();
        var favs = FavoriteTranslationList();
        var language = LanguageBox.SelectedItem as string;
        var others = _all.Where(t => t.LanguageName == language && !IsFavoriteTranslation(t.Id)).OrderBy(t => t.Name).ToList();
        filter.IsVisible = others.Count > 12;
        var q = filter.IsVisible ? SearchQuery.Fold(filter.Text?.Trim() ?? "", true) : "";
        bool Match(TranslationInfo t) => q.Length == 0 || SearchQuery.Fold($"{t.Name} {t.ShortName} {t.EnglishName}", true).Contains(q, StringComparison.Ordinal);

        if (favs.Count == 0)
            list.Children.Add(new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Text = L("Noch keine Lieblingsübersetzung: Alle Übersetzungen stehen gleichberechtigt in der Liste.") });
        else
        {
            list.Children.Add(new TextBlock { Text = L("Im Regal"), FontWeight = FontWeight.SemiBold, Margin = new(0, 2, 0, 0) });
            foreach (var t in favs) list.Children.Add(FavoriteRow(t));
        }
        if (language is null || others.Count == 0) return;
        list.Children.Add(new TextBlock { Text = L("Weitere Übersetzungen in {0}", LangLabel(language)), FontWeight = FontWeight.SemiBold, Margin = new(0, 8, 0, 0) });
        var shown = others.Where(Match).ToList();
        foreach (var t in shown.Take(40)) list.Children.Add(FavoriteRow(t));
        if (shown.Count > 40)
            list.Children.Add(new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Text = L("… und {0} weitere. Tippe oben einen Namen, um sie zu finden.", shown.Count - 40) });
        if (shown.Count == 0) list.Children.Add(new TextBlock { Classes = { "caption" }, Text = L("Nichts gefunden.") });
        list.Children.Add(new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(0, 4, 0, 0), Text = L("Übersetzungen anderer Sprachen: oben im Lesen die Sprache wechseln, dann erscheinen sie hier.") });
    }

    Control FavoriteRow(TranslationInfo t)
    {
        var fav = IsFavoriteTranslation(t.Id);
        var star = new Button
        {
            Content = fav ? "★" : "☆", FontSize = 20, Width = 44, Height = 44, Padding = new(0), Classes = { "tool" },
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        star.Bind(Button.ForegroundProperty, this.GetResourceObservable(fav ? "BsAccent" : "BsMuted"));
        ToolTip.SetTip(star, fav ? L("Aus den Lieblingsübersetzungen nehmen") : L("Zu den Lieblingsübersetzungen"));
        star.Click += (_, _) => ToggleFavoriteTranslation(t.Id);
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Spacing = 1,
            Children =
            {
                new TextBlock { Text = t.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = $"{t.ShortName} · {LangLabel(t.LanguageName)}", Classes = { "caption" }, TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };
        var row = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 12, Children = { TranslationCover(t, 30) } };
        Grid.SetColumn(text, 1); Grid.SetColumn(star, 2);
        row.Children.Add(text); row.Children.Add(star);
        return row;
    }
}
