using System.Globalization;
using System.Text;
using BibleStudy.Core.Models;

namespace BibleStudy.Core;

/// <summary>An old English word: what it means in the King James Version and what a reader today would think (empty when the word has simply died out).</summary>
public sealed record OldWord(IReadOnlyList<string> Forms, string Then, string Now);

/// <summary>Where an old word stands in the text of a verse.</summary>
public sealed record OldWordPlace(int Start, int End, OldWord Word);

/// <summary>
/// Words of the King James Version that mean something else today ("prevent" = go before, "let" = hinder). The list names every single verse: in
/// others the same word is used as today and is left alone. It comes with the program (tools/OldWords), so it needs no network and no Strong's numbers.
/// </summary>
public static class OldWords
{
    static readonly Lazy<Dictionary<(string Book, int Chapter, int Verse), List<(OldWord Word, int[] Times)>>> Data = new(Load);

    /// <summary>All entries of the list.</summary>
    public static IReadOnlyList<OldWord> All => [.. Data.Value.Values.SelectMany(x => x).Select(x => x.Word).Distinct(ReferenceEqualityComparer.Instance).Cast<OldWord>()];

    /// <summary>The verses the list names.</summary>
    public static IEnumerable<(string Book, int Chapter, int Verse)> Verses => Data.Value.Keys;

    /// <summary>Whether a translation is the old King James Version (the words of the revised ones are those of today).</summary>
    public static bool Covers(TranslationInfo t)
    {
        if (t.Id is "eng_kjv" or "eng_kja" or "eng_cpb") return true;
        if (!t.Id.StartsWith("local:", StringComparison.Ordinal) || !t.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return false;
        bool Has(string s) => t.Name.Contains(s, StringComparison.OrdinalIgnoreCase) || t.EnglishName.Contains(s, StringComparison.OrdinalIgnoreCase) || t.ShortName.Contains(s, StringComparison.OrdinalIgnoreCase);
        return (Has("King James") || Has("KJV") || Has("Authorized Version") || Has("Authorised Version")) && !Has("New") && !Has("NKJV") && !Has("Modern") && !Has("21") && !Has("Updated") && !Has("Easy");
    }

    /// <summary>The old words in a verse, in their order.</summary>
    public static IReadOnlyList<OldWordPlace> In(string book, int chapter, int verse, string text)
    {
        if (!Data.Value.TryGetValue((book, chapter, verse), out var words)) return [];
        var places = new List<OldWordPlace>();
        foreach (var (word, times) in words)
        {
            var n = 0;
            foreach (var (start, end) in Find(text, word.Forms))
                if ((times.Length == 0 || times.Contains(++n)) && !places.Any(p => p.Start < end && start < p.End)) places.Add(new(start, end, word));
        }
        return places.Count < 2 ? places : [.. places.OrderBy(p => p.Start)];
    }

    /// <summary>Every place where one of the forms stands as a word of its own; the longest form wins.</summary>
    static IEnumerable<(int Start, int End)> Find(string text, IReadOnlyList<string> forms)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsLetter(text[i]) || i > 0 && (Inside(text[i - 1]) || text[i - 1] is '’' or '\'')) continue;
            var end = forms.Max(f => Match(text, i, f));
            if (end <= 0) continue;
            yield return (i, end);
            i = end - 1;
        }
    }

    static bool Inside(char c) => char.IsLetterOrDigit(c) || c is '_' or '-';

    /// <summary>Where the form ends when it stands at the place, else 0. A space of the form is any white space of the text.</summary>
    static int Match(string text, int at, string form)
    {
        foreach (var c in form)
        {
            if (at >= text.Length) return 0;
            if (c == ' ')
            {
                if (!char.IsWhiteSpace(text[at])) return 0;
                while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
            }
            else if (char.ToLowerInvariant(text[at]) == char.ToLowerInvariant(c)) at++;
            else return 0;
        }
        return at < text.Length && Inside(text[at]) ? 0 : at;
    }

    static Dictionary<(string, int, int), List<(OldWord, int[])>> Load()
    {
        var data = new Dictionary<(string, int, int), List<(OldWord, int[])>>();
        using var reader = new StreamReader(typeof(OldWords).Assembly.GetManifestResourceStream("data/old_words.txt")!, Encoding.UTF8);
        static int Int(string s) => int.Parse(s, CultureInfo.InvariantCulture);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var cols = line.Split('|');
            var word = new OldWord(cols[0].Split(','), cols[1], cols[2]);
            foreach (var book in cols[3].Split(';'))
            {
                var parts = book.Split(' ');
                foreach (var chapter in parts.Skip(1))
                {
                    var colon = chapter.IndexOf(':');
                    // "3,7#2": all of verse 3, in verse 7 only the second time
                    foreach (var verse in chapter[(colon + 1)..].Split(',').Select(v => v.Split('#')).GroupBy(v => Int(v[0]), v => v.Length > 1 ? Int(v[1]) : 0))
                    {
                        var key = (parts[0], Int(chapter[..colon]), verse.Key);
                        if (!data.TryGetValue(key, out var list)) data[key] = list = [];
                        list.Add((word, [.. verse.Where(n => n > 0)]));
                    }
                }
            }
        }
        return data;
    }
}
