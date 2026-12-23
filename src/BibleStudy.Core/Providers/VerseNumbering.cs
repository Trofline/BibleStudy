using BibleStudy.Core.Import;

namespace BibleStudy.Core.Providers;

/// <summary>
/// Where a verse of one Bible stands in the numbering of the original text data (the Berean interlinear counts as the English Bibles do). Many Bibles
/// count the title of a psalm as verse 1 or let a chapter of the Old Testament begin a verse earlier or later; without this the Hebrew words of the
/// verse before or after would stand there. The verse counts are those of the SWORD project (Data/sword_versifications.txt).
/// </summary>
public static class VerseNumbering
{
    static readonly Dictionary<string, string[]> ByLanguage = new()
    {
        ["de"] = ["german", "luther", "mt"], ["fr"] = ["segond", "darbyfr", "mt"], ["ru"] = ["synodalprot"],
    };

    static readonly Lazy<Dictionary<string, string>> Osis = new(() =>
    {
        var kjv = SwordModule.Canon("kjv")!;
        return kjv["ot"].Concat(kjv["nt"]).Select((b, i) => (b.Osis, i)).ToDictionary(x => BookData.UsfmIds[x.i], x => x.Osis);
    });

    /// <summary>How many verses each chapter of a book has in a system ("kjv", "german" …); empty when it does not have the book.</summary>
    public static int[] Counts(string system, string book)
    {
        if (!Osis.Value.TryGetValue(book, out var osis) || SwordModule.Canon(system) is not { } canon) return [];
        return canon.Values.SelectMany(t => t).FirstOrDefault(b => b.Osis == osis).Counts ?? [];
    }

    /// <summary>
    /// The place of a verse in the numbering of the original text. <paramref name="verses"/> = how many verses the chapter has in the Bible the verse
    /// was chosen in, <paramref name="language"/> its language ("de", "de-DE"). Where the numbering is not known the place stays as it is.
    /// </summary>
    public static (int Chapter, int Verse) ToOriginal(string book, int chapter, int verse, int verses, string language)
    {
        var same = (chapter, verse);
        var i = Array.IndexOf(BookData.UsfmIds, book);
        if (i is < 0 or >= 39 || chapter < 1) return same;   // the New Testament is counted alike but for single verses
        var english = Counts("kjv", book);
        var code = language.Split('-')[0].ToLowerInvariant();
        var systems = ByLanguage.GetValueOrDefault(code) ?? (code == "en" ? [] : ["mt"]);
        // a Bible that counts this chapter as the English ones do: only the systems of its own language can still begin it elsewhere
        var system = systems.Select(s => Counts(s, book)).FirstOrDefault(c => chapter <= c.Length && c[chapter - 1] == verses);
        if (system is null || (chapter <= english.Length && verses == english[chapter - 1] && system.Length == english.Length && Before(system) == Before(english))) return same;
        if (book == "PSA")
        {
            if (system.Length != english.Length) return same;   // the psalms themselves are numbered in another way
            var title = verses - english[chapter - 1];
            return title is 1 or 2 ? (chapter, Math.Max(1, verse - title)) : same;
        }
        if (system.Sum() != english.Sum()) return same;
        var at = Before(system) + verse;
        for (var c = 0; c < english.Length; c++)
        {
            if (at <= english[c]) return (c + 1, at);
            at -= english[c];
        }
        return same;

        int Before(int[] counts) => counts.Take(chapter - 1).Sum();
    }
}
