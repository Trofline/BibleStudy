using System.Globalization;

namespace BibleStudy.Core.Search;

/// <summary>
/// How well a command fits what was typed into the command palette. The words may come in any order and need not be complete ("des hell" finds
/// "Design wechseln (hell/dunkel)"), accents and capital letters do not matter, and the first letters of the words are enough ("gaa": "Geteilte
/// Ansicht an/aus").
/// </summary>
public static class PaletteRank
{
    static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;
    const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    /// <summary>0 = does not fit; the larger the better.</summary>
    public static int Score(string title, string typed)
    {
        typed = typed.Trim();
        if (typed.Length == 0 || title.Length == 0) return 0;
        if (Compare.IsPrefix(title, typed, Loose)) return typed.Length >= title.Length ? 1000 : 900;
        if (WordStart(title, typed) >= 0) return 800;
        var words = typed.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length > 1 && words.All(w => WordStart(title, w) >= 0)) return 700;
        if (words.All(w => Compare.IndexOf(title, w, Loose) >= 0)) return 500;
        return typed.Length >= 2 && !typed.Contains(' ') && Compare.IsPrefix(Initials(title), typed, Loose) ? 300 : 0;
    }

    /// <summary>The parts of the title that fit (to show them bold), in order and without overlaps.</summary>
    public static List<(int Start, int Length)> Hits(string title, string typed)
    {
        var hits = new List<(int Start, int Length)>();
        foreach (var w in typed.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var at = WordStart(title, w); var length = w.Length;
            if (at < 0) at = Compare.IndexOf(title, w, Loose, out length);
            if (at < 0) continue;
            length = Math.Min(length, title.Length - at);
            if (length > 0 && !hits.Any(h => at < h.Start + h.Length && h.Start < at + length)) hits.Add((at, length));
        }
        return [.. hits.OrderBy(h => h.Start)];
    }

    static int WordStart(string title, string word)
    {
        for (var i = 0; i < title.Length; i++)
            if (char.IsLetterOrDigit(title[i]) && (i == 0 || !char.IsLetterOrDigit(title[i - 1])) && Compare.IsPrefix(title.AsSpan(i), word, Loose)) return i;
        return -1;
    }

    static string Initials(string title) =>
        string.Concat(title.Where((c, i) => char.IsLetterOrDigit(c) && (i == 0 || !char.IsLetterOrDigit(title[i - 1]))));
}
