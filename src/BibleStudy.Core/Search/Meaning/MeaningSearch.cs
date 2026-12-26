using BibleStudy.Core.Models;

namespace BibleStudy.Core.Search.Meaning;

/// <summary>A verse and how close its meaning is to the question (1 = the same).</summary>
public readonly record struct MeaningHit(VerseRef Ref, float Score);

/// <summary>
/// The search in one's own words: finds the verses whose meaning is closest to a sentence, even when they share no word with it. The verses were
/// turned into numbers beforehand from free translations in several languages, so it works with every translation the user reads and in every
/// language the model knows; only the question itself is computed on the device.
/// </summary>
public sealed class MeaningSearch
{
    readonly MeaningPack _pack;
    readonly MeaningTokenizer _tokenizer;
    readonly MeaningEncoder _encoder;
    readonly float[] _scale;
    readonly int[] _rows;
    /// <summary>For each way of counting: where the verses of a chapter begin in <see cref="_rows"/>.</summary>
    readonly List<Dictionary<(string Book, int Chapter), (int At, int Count)>> _chapters = [];

    public MeaningSearch(MeaningPack pack)
    {
        _pack = pack;
        var h = pack.Info;
        var (pieces, scores) = pack.Vocabulary();
        _tokenizer = new(pieces, scores, h.Bos, h.Eos, h.Unk, h.MaxTokens);
        _encoder = new(pack);
        _scale = pack.Floats("vec.s"); _rows = pack.Ints("rows");
        var at = 0;
        foreach (var numbering in h.Numberings)
        {
            var chapters = new Dictionary<(string, int), (int, int)>();
            foreach (var book in numbering.Books.Keys.Order(StringComparer.Ordinal))
                for (var c = 0; c < numbering.Books[book].Length; c++) { chapters[(book, c + 1)] = (at, numbering.Books[book][c]); at += numbering.Books[book][c]; }
            _chapters.Add(chapters);
        }
        if (at != _rows.Length) throw new InvalidDataException("meaning pack: verse table");
    }

    /// <summary>
    /// Which verse of a translation is which row. Bibles count differently (the heading of a psalm is verse 1 in German ones, Malachi has three or
    /// four chapters): for each book the way of counting is taken that fits its chapters best. Verses no numbering knows are left out.
    /// </summary>
    public Dictionary<VerseRef, int> Match(IEnumerable<VerseRef> verses)
    {
        var map = new Dictionary<VerseRef, int>();
        foreach (var book in verses.GroupBy(v => v.Book))
        {
            var last = book.GroupBy(v => v.Chapter).ToDictionary(g => g.Key, g => g.Max(v => v.Verse));
            var chapters = _chapters.MaxBy(n => last.Count(c => n.TryGetValue((book.Key, c.Key), out var x) && x.Count == c.Value))!;
            foreach (var v in book)
                if (chapters.TryGetValue((v.Book, v.Chapter), out var at) && v.Verse >= 1 && v.Verse <= at.Count && _rows[at.At + v.Verse - 1] is >= 0 and var row) map[v] = row;
        }
        return map;
    }

    /// <summary>The question as numbers, to be compared with the verses.</summary>
    public float[] Understand(string question) => _encoder.Encode(_tokenizer.Encode(question));

    /// <summary>How close every verse of the file is to the question, by its row.</summary>
    public float[] Likeness(string question)
    {
        var q = Understand(question);
        var vectors = _pack.SBytes("vec");
        var like = new float[_scale.Length];
        for (var row = 0; row < like.Length; row++) like[row] = MeaningEncoder.Dot(q, vectors.Slice(row * q.Length, q.Length)) * _scale[row];
        return like;
    }

    /// <summary>True for a word the model knows as a whole: a proper word, not a misspelt one.</summary>
    public bool IsWord(string word) => _tokenizer.IsWord(word) || _tokenizer.IsWord(word.ToLowerInvariant());

    /// <summary>Which verse of a translation is meant by a verse counted as in the KJV, out of what <see cref="Match"/> says of it.</summary>
    public Dictionary<VerseRef, VerseRef> English(IReadOnlyDictionary<VerseRef, int> matched)
    {
        var own = new Dictionary<int, VerseRef>();
        foreach (var (r, row) in matched) own.TryAdd(row, r);
        var map = new Dictionary<VerseRef, VerseRef>();
        foreach (var ((book, chapter), (at, count)) in _chapters[0])
            for (var v = 1; v <= count; v++) if (own.TryGetValue(_rows[at + v - 1], out var r)) map[new(book, chapter, v)] = r;
        return map;
    }

    /// <summary>The verses closest to the question, the closest first.</summary>
    public List<MeaningHit> Find(string question, IReadOnlyDictionary<VerseRef, int> verses, int max)
    {
        var q = Understand(question);
        var dim = q.Length;
        var vectors = _pack.SBytes("vec");
        var hits = new List<MeaningHit>(verses.Count);
        foreach (var (r, row) in verses) hits.Add(new(r, MeaningEncoder.Dot(q, vectors.Slice(row * dim, dim)) * _scale[row]));
        return [.. hits.OrderByDescending(h => h.Score).Take(max)];
    }
}
