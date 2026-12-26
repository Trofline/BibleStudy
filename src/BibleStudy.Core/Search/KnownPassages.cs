using System.Globalization;
using System.Text.RegularExpressions;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Search;

/// <summary>Verses that belong together; <paramref name="To"/> is <see cref="int.MaxValue"/> for a whole chapter. Counted as in the KJV.</summary>
public readonly record struct PassageRange(string Book, int Chapter, int From, int To)
{
    public bool Holds(VerseRef r) => r.Book == Book && r.Chapter == Chapter && r.Verse >= From && r.Verse <= To;
}

/// <summary>Passages and the names people have for them, in one language after the other (German, English, Spanish, French, Russian).</summary>
public sealed record KnownPassage(IReadOnlyList<PassageRange> Ranges, IReadOnlyList<(string Language, string Name)> Names);

/// <summary>
/// What passages are called: the prodigal son, David and Goliath, the love chapter. The text itself mostly does not say these words, so nobody who
/// searches for them would find it. From Data/passages.txt, the titles of the synopsis and the events of the timeline. Part of the program: nothing is loaded.
/// </summary>
public static partial class KnownPassages
{
    static readonly string[] Languages = ["de", "en", "es", "fr", "ru"];
    static readonly Lazy<IReadOnlyList<KnownPassage>> Loaded = new(Load);

    public static IReadOnlyList<KnownPassage> All => Loaded.Value;

    [GeneratedRegex(@"^(\w{3}) (\d+)(?::(\d+)(?:-(\d+))?)?$")] private static partial Regex RangeRx();

    public static PassageRange Range(string text)
    {
        var m = RangeRx().Match(text.Trim());
        if (!m.Success) throw new FormatException("passage: " + text);
        int N(int g) => int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
        return !m.Groups[3].Success ? new(m.Groups[1].Value, N(2), 1, int.MaxValue) : new(m.Groups[1].Value, N(2), N(3), m.Groups[4].Success ? N(4) : N(3));
    }

    static List<KnownPassage> Load()
    {
        static List<(string, string)> Names(IEnumerable<string> fields) => [.. fields.Take(5).SelectMany((f, i) => f.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(n => (Languages[i], n)))];
        var list = NamedLists.Rows("data/passages.txt").Select(r => new KnownPassage([.. r[0].Split(';').Select(Range)], Names(r.Skip(1)))).ToList();
        foreach (var s in Synopsis.All)
            list.Add(new([.. s.Places.SelectMany(p => p.Value.SelectMany(r => Chapters(p.Key, r)))], Names(s.Titles)));
        // an event told over half a book leads nowhere in particular
        foreach (var r in NamedLists.Rows("data/timeline.txt").Where(r => r[0] == "E" && r[9].Length > 0 && r[6].Split(';').Length <= 4))
            list.Add(new([.. r[6].Split(';').Select(Range)], Names(r[9..14])));
        return list;
    }

    static IEnumerable<PassageRange> Chapters(string book, GospelRange r)
    {
        for (var c = r.Chapter; c <= r.ToChapter; c++) yield return new(book, c, c == r.Chapter ? r.From : 1, c == r.ToChapter ? r.To : int.MaxValue);
    }
}
