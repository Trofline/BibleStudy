using BibleStudy.Core.Search;

namespace BibleStudy.Core.Models;

/// <summary>Verses from one verse to another of the same chapter.</summary>
public readonly record struct VerseSpan(VerseRef First, int Last)
{
    public VerseSpan(VerseRef one) : this(one, one.Verse) { }
    public bool Overlaps(PassageRef p)
    {
        if (p.Book != First.Book) return false;
        if (p.ToChapter is { } to && to > p.Chapter)
            return (First.Chapter > p.Chapter || First.Chapter == p.Chapter && Last >= (p.FromVerse ?? 1)) && (First.Chapter < to || First.Chapter == to && First.Verse <= (p.ToVerse ?? int.MaxValue));
        return First.Chapter == p.Chapter && Last >= (p.FromVerse ?? 1) && First.Verse <= (p.ToVerse ?? int.MaxValue);
    }
}

/// <summary>One thing to study: two passages that point to each other, or (words, people, topics) a single verse without a second side.</summary>
public sealed record StudyPair(VerseSpan A, VerseSpan? B, int Votes);

/// <summary>What was chosen in a picture of the cross references: whole books, or one chapter.</summary>
public sealed record LinkScope(IReadOnlyList<string> Books, int Chapter = 0)
{
    public static LinkScope Of(string book, int chapter = 0) => new([book], chapter);
    public bool Holds(ChapterId c) => Books.Contains(c.Book) && (Chapter == 0 || c.Chapter == Chapter);
}

/// <summary>The verses behind the lines of the graphs.</summary>
public static class LinkStudy
{
    /// <summary>
    /// All cross references between <paramref name="a"/> and <paramref name="b"/> (null: everything outside of <paramref name="a"/>), the most
    /// voted first. The side of <paramref name="a"/> always stands first, whichever way the reference points, and two verses that point to each
    /// other are one pair.
    /// </summary>
    public static List<StudyPair> Find(CrossRefGraph graph, LinkScope a, LinkScope? b)
    {
        if (graph.Links is not { } links) return [];
        bool[] inA = new bool[links.VerseCount], inB = new bool[links.VerseCount];
        for (var n = 0; n < graph.NodeCount; n++)
        {
            var c = graph.At(n);
            var first = a.Holds(c);
            Array.Fill(inA, first, links.ChapterStart(n), links.ChapterVerseCount(n));
            Array.Fill(inB, b?.Holds(c) ?? !first, links.ChapterStart(n), links.ChapterVerseCount(n));
        }
        var found = new List<StudyPair>();
        var seen = new HashSet<long>();
        VerseSpan Span(int start, int end)
        {
            var node = links.NodeOfVerse(start); var c = graph.At(node); var zero = links.ChapterStart(node) - 1;
            return new(new VerseRef(c.Book, c.Chapter, start - zero), Math.Max(start, end) - zero);
        }
        foreach (var i in links.ByVotes)   // the best voted comes first, so that it is the one of a pair that stays
        {
            int from = links.Src[i], to = links.TgtStart[i];
            if (from == to) continue;
            var along = inA[from] && inB[to];
            if (!along && !(inA[to] && inB[from])) continue;
            if (!seen.Add((long)Math.Min(from, to) * links.VerseCount + Math.Max(from, to))) continue;
            var source = Span(from, from); var target = Span(to, links.TgtEnd[i]);
            found.Add(along ? new(source, target, links.Votes[i]) : new(target, source, links.Votes[i]));
        }
        return found;
    }

    /// <summary>The books on the other side and how many pairs lead there, the most first.</summary>
    public static List<(string Book, int Count)> Partners(IEnumerable<StudyPair> pairs) =>
        pairs.Where(p => p.B is not null).GroupBy(p => p.B!.Value.First.Book).Select(g => (g.Key, g.Count())).OrderByDescending(g => g.Item2).ToList();

    /// <summary>In the order of the Bible, by the first side and then by the second.</summary>
    public static List<StudyPair> InBibleOrder(IEnumerable<StudyPair> pairs)
    {
        var order = Import.BookData.UsfmIds.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        (int, int, int) Key(VerseSpan s) => (order.GetValueOrDefault(s.First.Book, 999), s.First.Chapter, s.First.Verse);
        return pairs.OrderBy(p => Key(p.A)).ThenBy(p => p.B is { } b ? Key(b) : default).ToList();
    }

    /// <summary>
    /// Is this pair what was typed? A passage ("Jes 53") finds the pairs that touch it, anything else is looked for in the words: every word
    /// typed has to stand in one of the two texts (or in the name of a book).
    /// </summary>
    public static bool Matches(StudyPair pair, IReadOnlyList<PassageRef>? passages, IReadOnlyList<string> words, Func<VerseSpan, string> text)
    {
        if (passages is { Count: > 0 }) return passages.Any(p => pair.A.Overlaps(p) || pair.B is { } b && b.Overlaps(p));
        if (words.Count == 0) return true;
        var all = text(pair.A) + "\n" + (pair.B is { } other ? text(other) : "");
        return words.All(w => all.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }
}
