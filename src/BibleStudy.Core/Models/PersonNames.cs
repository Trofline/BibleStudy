using BibleStudy.Core.Search;

namespace BibleStudy.Core.Models;

/// <summary>
/// The persons of the family tree as the Bible of the program's language names them (Data/person_names.txt, built by tools/PersonNames): the data
/// (Theographic) has English names only, a German Bible says Isai and Rehabeam, not Jesse and Rehoboam.
/// </summary>
public static class PersonNames
{
    static readonly string[] Codes = ["de", "es", "fr", "ru"];
    static readonly Lazy<Dictionary<string, string[]>> All = new(() => NamedLists.Rows("data/person_names.txt").ToDictionary(r => r[0], r => r[1..]));

    /// <summary>The name in the language of the program, else the English one without what the data adds in brackets: Judah (patriarch) → Judah.</summary>
    public static string Of(string id, string english) => In(Loc.Code, id) is { Length: > 0 } own ? own : Bare(english);

    /// <summary>The name in one language (its code), empty when there is none.</summary>
    public static string In(string code, string id) => Array.IndexOf(Codes, code) is var i and >= 0 && All.Value.TryGetValue(id, out var names) ? names[i] : "";

    static string Bare(string name) => name.IndexOf('(') is var p and > 0 ? name[..p].Trim() : name;

    /// <summary>
    /// The persons whose name begins with what was typed, in the language of the program or in English ("Isa": Isai, Isaak, Isaiah), then those with a
    /// later word that does (Saba: Königin von Saba); among them the ones the Bible names most often first.
    /// </summary>
    public static List<LexiconItem> Find(IEnumerable<LexiconItem> items, string typed, int most = 8)
    {
        var asked = new[] { typed.Trim(), EntityNames.DataName(typed) }.Select(n => SearchQuery.Fold(n, true)).Where(n => n.Length > 0).Distinct().ToList();
        if (asked.Count == 0) return [];
        int Rank(LexiconItem i)
        {
            var names = new[] { SearchQuery.Fold(Of(i.Id, i.Name), true), SearchQuery.Fold(i.Name, true) };
            if (names.Any(n => asked.Contains(n) || asked.Contains(Bare(n)))) return 0;
            if (names.Any(n => asked.Any(q => n.StartsWith(q, StringComparison.Ordinal)))) return 1;
            return names.Any(n => asked.Any(q => n.Contains(" " + q, StringComparison.Ordinal) || n.Contains("(" + q, StringComparison.Ordinal))) ? 2 : 3;
        }
        return items.Where(i => i.Kind == "people" && Family.IsHuman(i.Id)).Select(i => (Item: i, Rank: Rank(i))).Where(x => x.Rank < 3)
            .OrderBy(x => x.Rank).ThenByDescending(x => x.Item.References).Take(most).Select(x => x.Item).ToList();
    }
}
