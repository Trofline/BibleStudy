namespace BibleStudy.Core.Import;

/// <summary>
/// What a reader did to a file beyond copying its text, and what it could not place: nothing is left out or repaired without a line here, so the check
/// before a Bible is taken over (<see cref="ImportReview"/>) can tell the person about it.
/// </summary>
public sealed class ImportLog
{
    public enum Kind
    {
        // worth a look
        UnknownBook, TextOutside, RepeatedVerse, BadCharacters, PrivateCharacters, Truncated, UnsureCharset, BadNumber,
        // done, for information
        CharsetRead, BookFound, TextRepaired, CodesRemoved, SpacesFixed, WordsRestored, CrossReferences, Skipped,
    }

    public sealed record Entry(Kind Kind, string Book, int Chapter, int Verse, string Text);

    const int PerKind = 100;
    readonly Dictionary<Kind, int> _counts = [];
    readonly List<Entry> _entries = [];

    public IReadOnlyDictionary<Kind, int> Counts => _counts;
    public IReadOnlyList<Entry> Entries => _entries;
    public int Count(Kind kind) => _counts.GetValueOrDefault(kind);

    public void Add(Kind kind, string text = "", string book = "", int chapter = 0, int verse = 0, int count = 1)
    {
        if (count <= 0) return;
        var before = _counts.GetValueOrDefault(kind);
        _counts[kind] = before + count;
        if (before < PerKind && (text.Length > 0 || book.Length > 0)) _entries.Add(new Entry(kind, book, chapter, verse, text.Length > 160 ? text[..160] + " …" : text));
    }

    /// <summary>The account of another file of the same Bible.</summary>
    public void Take(ImportLog o)
    {
        foreach (var e in o._entries) if (_entries.Count(x => x.Kind == e.Kind) < PerKind) _entries.Add(e);
        foreach (var (k, n) in o._counts) _counts[k] = _counts.GetValueOrDefault(k) + n;
    }

    public void Take(TextDecoder.Result r)
    {
        if (r.Charset is not ("utf-8" or "us-ascii") && Count(Kind.CharsetRead) == 0) Add(Kind.CharsetRead, r.Charset);
        if (r.Repaired) Add(Kind.TextRepaired);
        if (r.Unsure) Add(Kind.UnsureCharset, r.Charset);
    }
}
