using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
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
    /// A small Bible drawn as a real book (<see cref="BookCover"/>): leather with grain, gilt page edges, the abbreviation of the translation
    /// stamped in gold, a ribbon marker. Below 40 px wide only the first letters fit.
    /// </summary>
    Control TranslationCover(TranslationInfo t, double width, bool selected = false)
    {
        var (cover, spine) = CoverColors[StableHash(t.Id) % CoverColors.Length];
        var label = width < 40 ? new string(t.ShortName.Where(char.IsLetterOrDigit).Take(width < 30 ? 2 : 3).ToArray()) : t.ShortName;
        if (label.Length == 0) label = "✝";
        var book = new BookCover(cover, spine, label, t.Language.ToUpperInvariant(), selected, UiSerif, width);
        ToolTip.SetTip(book, t.Name);
        return book;
    }

    // ---- the shelf at the top of the translation picker ---------------------------------------------------------------

    /// <summary>The width one book takes on the shelf, with its name below (wide enough that "Schlachter 2000" is not broken inside a word).</summary>
    const double ShelfSlot = 112;

    /// <summary>A favourite as a book on the shelf: tap opens it, the menu (right click or holding the finger) takes it off the shelf.</summary>
    Control ShelfBook(TranslationInfo t, string? current, Action close, Action changed, Action<TranslationInfo>? open = null)
    {
        var selected = t.Id == current;
        var name = new TextBlock
        {
            Text = t.Name, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center, Width = ShelfSlot - 16, HorizontalAlignment = HorizontalAlignment.Center,
            FontWeight = selected ? FontWeight.SemiBold : FontWeight.Normal,
        };
        name.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(selected ? "BsAccent" : "BsText"));
        var cover = TranslationCover(t, 72, selected);
        var b = new Button
        {
            Content = new StackPanel { Spacing = 6, Children = { cover, name } },
            Padding = new(4, 6), Margin = new(0, 0, 8, 8), Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        b.Classes.Add("ghost");
        ToolTip.SetTip(b, $"{t.Name} ({t.ShortName}, {LangLabel(t.LanguageName)})");
        b.Click += (_, _) => { close(); if (!selected) (open ?? OpenTranslation)(t); };
        var menu = new MenuFlyout();
        var off = new MenuItem { Header = L("Aus den Lieblingsübersetzungen nehmen") };
        off.Click += (_, _) => { ToggleFavoriteTranslation(t.Id); changed(); };
        menu.Items.Add(off);
        b.ContextFlyout = menu;
        // the book rises off its shadow while the mouse is on it or on its name
        if (cover is BookCover book && _settings.Animations) book.RiseOnHover(b);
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
