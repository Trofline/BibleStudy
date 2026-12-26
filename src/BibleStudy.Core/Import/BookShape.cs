namespace BibleStudy.Core.Import;

/// <summary>
/// The shape of a book: how many verses each of its chapters has. It is nearly the same in every Bible of the world, so it tells which book a text is, also when the
/// file gives it a wrong number, a name no one knows, or none at all.
/// </summary>
public static class BookShape
{
    static readonly Lazy<Dictionary<string, List<int[]>>> Shapes = new(() =>
    {
        var d = new Dictionary<string, List<int[]>>();
        foreach (var name in Versifications)
            foreach (var (_, books) in SwordModule.Canon(name) ?? [])
                foreach (var (osis, counts) in books)
                {
                    if (BibleImporters.BookFromName(osis) is not { } id) continue;
                    if (!d.TryGetValue(id, out var l)) d[id] = l = [];
                    if (!l.Any(x => x.SequenceEqual(counts))) l.Add(counts);
                }
        return d;
    });

    /// <summary>The ways of counting verses that are known (those of the SWORD project).</summary>
    public static readonly string[] Versifications = ["kjv", "kjva", "nrsv", "nrsva", "german", "luther", "mt", "leningrad", "segond", "calvin", "darbyfr", "synodal", "synodalprot", "vulg", "catholic", "catholic2", "lxx", "orthodox"];

    /// <summary>How well chapters with these numbers of their last verses fit a book (0 … 1).</summary>
    public static double Fit(string book, IReadOnlyList<int> chapters)
    {
        if (!Shapes.Value.TryGetValue(book, out var shapes) || chapters.Count == 0) return 0;
        var best = 0.0;
        foreach (var s in shapes)
        {
            double same = 0;
            for (var i = 0; i < Math.Min(s.Length, chapters.Count); i++) same += Math.Abs(s[i] - chapters[i]) switch { 0 => 1, 1 => 0.8, 2 => 0.4, _ => 0 };
            best = Math.Max(best, same / Math.Max(s.Length, chapters.Count));
        }
        return best;
    }

    /// <summary>The same for a book of which only some chapters are there: how well those fit.</summary>
    public static double FitOfPart(string book, IReadOnlyList<int> chapters)
    {
        if (!Shapes.Value.TryGetValue(book, out var shapes)) return 0;
        var there = Enumerable.Range(0, chapters.Count).Where(i => chapters[i] > 0).ToList();
        return there.Count == 0 ? 0 : shapes.Max(s => there.Count(i => i < s.Length && Math.Abs(s[i] - chapters[i]) <= 1) / (double)there.Count);
    }

    /// <summary>The book whose shape these chapters have; null when none fits clearly.</summary>
    public static string? Find(IReadOnlyList<int> chapters, Func<string, bool> free, double least = 0.8, bool shortToo = false)
    {
        // one short chapter could be many things
        if (chapters.Count == 0 || !shortToo && (chapters.Count == 1 && chapters[0] < 20 || chapters.Count < 4 && chapters.Sum() < 40)) return null;
        var ranked = Shapes.Value.Keys.Select(b => (Book: b, Fit: Fit(b, chapters))).OrderByDescending(x => x.Fit).Take(8).ToList();
        if (ranked[0].Fit < least) return null;
        var fits = ranked.Where(r => r.Fit >= ranked[0].Fit - 0.2 && free(r.Book)).ToList();
        // a late book is the answer only when no book of the 66 is
        if (fits.Where(f => BookData.UsfmIds.Contains(f.Book)).ToList() is { Count: > 0 } usual) fits = usual;
        return fits.Count == 0 || fits.Count > 1 && fits[1].Fit > fits[0].Fit - 0.05 ? null : fits[0].Book;
    }

    /// <summary>The number of verses of each chapter in the way of counting that fits these chapters best (verses that no chapter has count twice); null for a book no canon has.</summary>
    /// <param name="last">The last verse of chapter 1, 2, … as the Bible has it (0 = the chapter is not there).</param>
    public static int[]? Nearest(string book, IReadOnlyList<int> last)
    {
        if (!Shapes.Value.TryGetValue(book, out var shapes)) return null;
        int[]? best = null; var least = int.MaxValue;
        foreach (var s in shapes)
        {
            var off = Math.Abs(s.Length - last.Count) * 5;
            for (var i = 0; i < Math.Min(s.Length, last.Count); i++) if (last[i] > 0) off += Math.Min(10, Math.Abs(s[i] - last[i]));
            if (off < least) { least = off; best = s; }
        }
        return best;
    }

    /// <summary>The highest number of a verse this chapter has in any way of counting; 0 for a chapter no Bible has.</summary>
    public static int MostVerses(string book, int chapter) =>
        Shapes.Value.TryGetValue(book, out var shapes) ? shapes.Max(s => chapter >= 1 && chapter <= s.Length ? s[chapter - 1] : 0) : 0;

    /// <summary>True when some way of counting has no more verses in this chapter.</summary>
    public static bool EndsWith(string book, int chapter, int verse) =>
        Shapes.Value.TryGetValue(book, out var shapes) && shapes.Any(s => chapter <= s.Length && s[chapter - 1] == verse);

    /// <summary>The most chapters a book has in any way of counting, and the fewest.</summary>
    public static (int Fewest, int Most) Chapters(string book) => Shapes.Value.TryGetValue(book, out var shapes) ? (shapes.Min(s => s.Length), shapes.Max(s => s.Length)) : (0, 0);
}
