using BibleStudy.Core.Search;
using static BibleStudy.Core.Loc;

namespace BibleStudy.Core.Features;

/// <summary>Where a feature exists: most of them everywhere, some only on a computer or a phone.</summary>
public enum FeatureOn { Everywhere, Computer, Windows, Linux, Phone, IPhone }

/// <summary>
/// One feature in the collection of the help page. <paramref name="Title"/> and <paramref name="Text"/> are German keys (shown through
/// <see cref="Loc.L(string)"/>), <paramref name="Where"/> is the way there: names of buttons and pages, parted by " › ".
/// </summary>
public sealed record Feature(string Id, string Title, string Where, string Text)
{
    public string Category { get; init; } = "";

    /// <summary>What "open" does: "tab:…", "set:control", "set:area:…", "cmd:…" or "url:…" (see MainWindow.Features.cs); empty: nothing to open.</summary>
    public string Go { get; init; } = "";

    /// <summary>Shortcuts, parted by spaces: "@id" is an action of the shortcut table (the user may have changed its keys), anything else a gesture.</summary>
    public string Keys { get; init; } = "";

    public FeatureOn On { get; init; }

    /// <summary>The way there on a phone, where it is not the same way with other bars.</summary>
    public string? PhoneWhere { get; init; }

    /// <summary>More German words the search finds it by.</summary>
    public string Words { get; init; } = "";

    /// <summary>Whether this device has the feature.</summary>
    public bool Here(bool phone, bool windows, bool ios) => On switch
    {
        FeatureOn.Computer => !phone,
        FeatureOn.Windows => !phone && windows,
        FeatureOn.Linux => !phone && OperatingSystem.IsLinux(),
        FeatureOn.Phone => phone,
        FeatureOn.IPhone => phone && ios,
        _ => true,
    };
}

/// <summary>The collection of all features on the help page: what each one does, how to use it and where it is.</summary>
public static partial class FeatureGuide
{
    /// <summary>What the first step of a way belongs to: the groups of the bar on the right, the tools above the text, the bar at the top.</summary>
    static readonly HashSet<string>
        Rail = ["Suchen", "Vers", "Notizen", "Explorer", "Dokumente", "Material", "Planen", "Zusammen", "KI", "Studium", "Lernen", "Hilfe"],
        ReadingBar = ["Gelesen", "Querverweise", "Ansichten", "Parallel", "Wortstudie", "Anhören", "Markieren", "Bericht"],
        TopBar = ["Startseite", "Gehe zu", "Vault", "Geteilte Ansicht", "Tastenkürzel", "Buch", "Kapitel", "Übersetzung", "Sprache", "Zurück", "Markierungen aller Vaults", "Seitenleiste ein/aus"];

    static readonly string RightBar = K("Leiste rechts"), AboveText = K("Leiste über dem Text"), Top = K("Leiste oben");

    /// <summary>Places that are no button of the program, so nothing else names them.</summary>
    public static readonly IReadOnlyList<string> Places = [K("Titel oben"), K("Im Bibeltext"), K("Reiterleiste ＋"), K("Startbildschirm des Handys")];

    static IEnumerable<Feature> In(string category, params Feature[] features) => features.Select(f => f with { Category = category });

    /// <summary>The way to a feature, step by step (German keys), with the bar where it begins. A phone has other bars: "Mehr" and "Werkzeuge".</summary>
    public static IReadOnlyList<string> Way(Feature f, bool phone)
    {
        var steps = (phone && f.PhoneWhere is { } own ? own : f.Where).Split(" › ");
        var first = steps[0];
        if (!phone)
            return Rail.Contains(first) ? [RightBar, .. steps] : ReadingBar.Contains(first) ? [AboveText, .. steps] : TopBar.Contains(first) ? [Top, .. steps] : steps;
        if (f.PhoneWhere is not null) return steps;
        return first switch
        {
            "Suchen" => ["Suche", .. steps[1..]],
            "Notizen" => steps,
            "Explorer" => steps is [_, "Quick Editor"] ? ["Notizen", "Quick Editor"] : ["Notizen", .. steps],
            "Gehe zu" => ["Mehr", "Gehe zu und Befehle", .. steps[1..]],
            _ when ReadingBar.Contains(first) => ["Werkzeuge", .. steps],
            _ when Rail.Contains(first) || TopBar.Contains(first) || first == "Einstellungen" => ["Mehr", .. steps],
            _ => steps,
        };
    }

    /// <summary>What the search looks through: the words as they stand on the page, and the extra ones.</summary>
    static (string Title, string All) Haystack(Feature f, bool phone)
    {
        static string Fold(string s) => SearchQuery.Fold(s, true);
        return (Fold(L(f.Title)), Fold(string.Join(' ', [L(f.Title), L(f.Text), L(f.Category), .. Way(f, phone).Select(L), f.Words])));
    }

    /// <summary>The features in which all words occur, those with the words in their title first; nothing typed: all, in the order of the page.</summary>
    public static IReadOnlyList<Feature> Find(string? query, bool phone)
    {
        var words = SearchQuery.Fold(query?.Trim() ?? "", true).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return All;
        return All.Select(f => (Feature: f, Text: Haystack(f, phone)))
            .Where(x => words.All(w => x.Text.All.Contains(w, StringComparison.Ordinal)))
            .OrderBy(x => x.Text.Title.StartsWith(words[0], StringComparison.Ordinal) && words.All(w => x.Text.Title.Contains(w, StringComparison.Ordinal)) ? 0
                : words.All(w => x.Text.Title.Contains(w, StringComparison.Ordinal)) ? 1 : 2)
            .Select(x => x.Feature).ToList();
    }
}
