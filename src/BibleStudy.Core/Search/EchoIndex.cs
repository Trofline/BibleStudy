using System.Collections.Concurrent;
using System.IO.Compression;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Search;

/// <summary>A base form of the original text: its Strong number (H1254, G26), how it is written, its most frequent English meaning, and whether it is a name.</summary>
public sealed record EchoLemma(string Strong, string Text, string Gloss, bool Name)
{
    public bool Hebrew => Strong.StartsWith('H');
}

/// <summary>One written word of a verse. <paramref name="Lemma"/> and <paramref name="Greek"/> (the word of the Septuagint for a Hebrew one) are -1 when it has none.</summary>
public readonly record struct EchoWord(string Text, int Lemma, int Greek);

/// <summary>How much two verses have in common.</summary>
public enum EchoStrength { Faint, Clear, Strong }

/// <summary>A verse that takes up the words of another one.</summary>
/// <param name="From">The verse asked about (of several: the one with the most in common).</param>
/// <param name="Place">The verse found, counted as the Hebrew Bible and the Greek New Testament count.</param>
/// <param name="Shared">The base forms both have, the rarest first.</param>
/// <param name="Phrases">How many pairs of words stand close together in both.</param>
/// <param name="ThroughGreek">Found through the Septuagint: one of the two is Hebrew, the other Greek.</param>
public sealed record Echo(VerseRef From, VerseRef Place, IReadOnlyList<EchoLemma> Shared, int Phrases, double Score, bool ThroughGreek)
{
    public EchoStrength Strength => Score >= 16 ? EchoStrength.Strong : Score >= 10.5 ? EchoStrength.Clear : EchoStrength.Faint;
}

/// <summary>
/// Echoes: which verses of the Bible use the same rare words, or the same words side by side, in the original text. Not a list somebody made, but worked
/// out here from the words themselves (MACULA Hebrew and Greek, Clear Bible, CC BY 4.0; Data/echo_words.tsv.gz, built by tools/Echoes).
/// A rare word counts more than a frequent one, and two words that stand together in both verses count extra, the more so the rarer the pair is.
/// Between the Testaments the Septuagint is the bridge: the Greek word it has for each Hebrew one is compared with the New Testament.
/// </summary>
public sealed class EchoIndex
{
    /// <summary>Below this two verses have only everyday words in common.</summary>
    public const double Least = 4.5;

    const int Near = 3;          // two words "stand together" when at most this many words apart
    const double Everyday = 2.2; // a word in every ninth verse says nothing

    sealed record Entry(VerseRef Ref, bool Greek, EchoWord[] Words);

    readonly List<EchoLemma> _lemmas = [];
    readonly List<Entry> _verses = [];
    readonly Dictionary<VerseRef, int> _byRef = [];
    readonly int[][] _hebrew, _greek;   // for each base form the verses that have it: as the word itself in the Old Testament, as a Greek word in both
    readonly int _hebrewVerses;
    readonly ConcurrentDictionary<(int, int, bool), int> _pairs = new();

    static readonly Lazy<EchoIndex> Built = new(() =>
    {
        using var raw = typeof(EchoIndex).Assembly.GetManifestResourceStream("data/echo_words.tsv.gz")!;
        using var reader = new StreamReader(new GZipStream(raw, CompressionMode.Decompress));
        return new EchoIndex(Lines(reader));
    });

    /// <summary>The words of the whole Bible. Reading them takes a moment the first time: not on the UI thread.</summary>
    public static EchoIndex Bible => Built.Value;

    static IEnumerable<string> Lines(StreamReader reader) { while (reader.ReadLine() is { } line) yield return line; }

    public EchoIndex(IEnumerable<string> lines)
    {
        var texts = new Dictionary<string, string>();   // most written forms occur many times: kept once
        foreach (var line in lines)
        {
            var f = line.Split('\t');
            if (f[0] == "L") _lemmas.Add(new EchoLemma(f[1], f[2], f[3], f[4] == "1"));
            else if (f[0] == "V")
            {
                var r = new VerseRef(f[1], int.Parse(f[2]), int.Parse(f[3]));
                var words = f[4].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w =>
                {
                    var p = w.Split('|');
                    if (!texts.TryGetValue(p[0], out var text)) texts[p[0]] = text = p[0];
                    return new EchoWord(text, p.Length > 1 ? Base36(p[1]) : -1, p.Length > 2 ? Base36(p[2]) : -1);
                }).ToArray();
                _byRef[r] = _verses.Count;
                _verses.Add(new Entry(r, !BookCategories.IsOldTestament(BookCategories.Of(r.Book)), words));
            }
        }
        _hebrewVerses = _verses.Count(v => !v.Greek);
        _hebrew = Places(false); _greek = Places(true);
    }

    int[][] Places(bool greek)
    {
        var lists = new List<int>?[_lemmas.Count];
        for (var i = 0; i < _verses.Count; i++)
        {
            if (!greek && _verses[i].Greek) continue;
            foreach (var w in _verses[i].Words)
                if (Key(_verses[i], w, greek) is >= 0 and var k && (lists[k] ??= []) is var list && (list.Count == 0 || list[^1] != i)) list.Add(i);
        }
        return [.. lists.Select(l => l?.ToArray() ?? [])];
    }

    static int Base36(string s)
    {
        if (s.Length == 0) return -1;
        var n = 0;
        foreach (var c in s) n = n * 36 + (c <= '9' ? c - '0' : c - 'a' + 10);
        return n;
    }

    /// <summary>The base form a word is compared by: among Greek words the one of the Septuagint stands for the Hebrew one.</summary>
    static int Key(Entry v, EchoWord w, bool greek) => greek && !v.Greek ? w.Greek : w.Lemma;

    public int Verses => _verses.Count;

    public EchoLemma Lemma(int index) => _lemmas[index];

    /// <summary>The words of a verse as written, empty when the verse is not there.</summary>
    public IReadOnlyList<EchoWord> WordsOf(VerseRef r) => _byRef.TryGetValue(r, out var i) ? _verses[i].Words : [];

    /// <summary>The Strong number a word is compared by in an echo ("" for a word that carries none).</summary>
    public string StrongOf(EchoWord w, bool throughGreek)
    {
        var k = throughGreek && w.Lemma >= 0 && _lemmas[w.Lemma].Hebrew ? w.Greek : w.Lemma;
        return k >= 0 ? _lemmas[k].Strong : "";
    }

    double Weight(int k, bool greek) =>
        Math.Max(0, Math.Log((double)(greek ? _verses.Count : _hebrewVerses) / Math.Max(1, (greek ? _greek : _hebrew)[k].Length)) - Everyday) * NameWeight(k);

    /// <summary>The same name in two verses says little: they tell of the same person.</summary>
    double NameWeight(int k) => _lemmas[k].Name ? 0.4 : 1;

    /// <summary>The pairs of different words that stand close together, each with the smallest distance.</summary>
    static Dictionary<(int, int), int> PairsOf(Entry v, bool greek)
    {
        var pairs = new Dictionary<(int, int), int>();
        for (var i = 0; i < v.Words.Length; i++)
        {
            var a = Key(v, v.Words[i], greek);
            if (a < 0) continue;
            for (var j = i + 1; j <= Math.Min(i + Near, v.Words.Length - 1); j++)
            {
                var b = Key(v, v.Words[j], greek);
                if (b < 0 || a == b) continue;
                var pair = a < b ? (a, b) : (b, a);
                if (!pairs.TryGetValue(pair, out var d) || j - i < d) pairs[pair] = j - i;
            }
        }
        return pairs;
    }

    /// <summary>How many verses have the pair close together.</summary>
    int VersesWith((int A, int B) pair, bool greek) => _pairs.GetOrAdd((pair.A, pair.B, greek), _ =>
    {
        var lists = greek ? _greek : _hebrew;
        var (few, other) = lists[pair.A].Length <= lists[pair.B].Length ? (pair.A, pair.B) : (pair.B, pair.A);
        var n = 0;
        foreach (var i in lists[few])
            if (Array.BinarySearch(lists[other], i) >= 0 && PairsOf(_verses[i], greek).ContainsKey(pair)) n++;
        return n;
    });

    /// <summary>The echoes of a verse, the strongest first. Its neighbours are left out: they go on with the same subject anyway.</summary>
    public List<Echo> Of(VerseRef r, int max = 40, double least = Least, CancellationToken ct = default) =>
        [.. Raw(r, least, ct).OrderByDescending(e => e.Score).Take(max)];

    /// <summary>
    /// The strongest echoes of a passage in the rest of the Bible: every verse found once, with the verse of the passage it is closest to.
    /// The chapters the passage stands in are left out.
    /// </summary>
    public List<Echo> OfPassage(IReadOnlyCollection<VerseRef> passage, int max = 40, double least = Least, CancellationToken ct = default)
    {
        var chapters = passage.Select(r => (r.Book, r.Chapter)).ToHashSet();
        return [.. passage.SelectMany(r => Raw(r, least, ct)).Where(e => !chapters.Contains((e.Place.Book, e.Place.Chapter)))
            .GroupBy(e => e.Place).Select(g => g.MaxBy(e => e.Score)!).OrderByDescending(e => e.Score).Take(max)];
    }

    IEnumerable<Echo> Raw(VerseRef r, double least, CancellationToken ct)
    {
        if (!_byRef.TryGetValue(r, out var at)) return [];
        var found = new List<Echo>();
        if (!_verses[at].Greek) Compare(at, false, least, found, ct);
        Compare(at, true, least, found, ct);
        return found;
    }

    /// <summary>The shared words worth naming, the rarest first: "all" and "said" are left out unless too few would remain.</summary>
    List<EchoLemma> Named(List<int> common, Dictionary<int, double> weights)
    {
        var sorted = common.OrderByDescending(k => weights[k]).ToList();
        return [.. sorted.Where((k, i) => i < 2 || weights[k] >= 0.25).Select(k => _lemmas[k])];
    }

    void Compare(int at, bool greek, double least, List<Echo> found, CancellationToken ct)
    {
        var verse = _verses[at];
        var lists = greek ? _greek : _hebrew;
        var keys = verse.Words.Select(w => Key(verse, w, greek)).Where(k => k >= 0).Distinct().ToList();
        if (keys.Count < 2) return;
        var shared = new Dictionary<int, List<int>>();
        foreach (var k in keys)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var i in lists[k])
            {
                var other = _verses[i];
                // two Hebrew verses are compared in Hebrew, not once more by way of the Greek
                if (i == at || (greek && !verse.Greek && !other.Greek)) continue;
                if (other.Ref.Book == verse.Ref.Book && other.Ref.Chapter == verse.Ref.Chapter && Math.Abs(other.Ref.Verse - verse.Ref.Verse) <= 2) continue;
                if (!shared.TryGetValue(i, out var list)) shared[i] = list = [];
                list.Add(k);
            }
        }

        var weights = keys.ToDictionary(k => k, k => Weight(k, greek));
        var pairs = PairsOf(verse, greek);
        var all = greek ? _verses.Count : _hebrewVerses;
        foreach (var (i, common) in shared)
        {
            if (common.Count < 2) continue;
            ct.ThrowIfCancellationRequested();
            var other = _verses[i];
            var score = common.Sum(k => weights[k]);
            var phrases = 0;
            foreach (var (pair, d) in PairsOf(other, greek))
            {
                if (!pairs.TryGetValue(pair, out var here)) continue;
                if (_lemmas[pair.Item1].Name || _lemmas[pair.Item2].Name) continue;   // "a psalm of David" is no expression
                phrases++;
                var rare = Math.Max(0, Math.Log((double)all / VersesWith(pair, greek)) - 4.5);
                // side by side in both: a fixed expression ("a worthy woman", "without form and void")
                score += (d == 1 && here == 1 ? 1.0 : 0.6) * rare;
            }
            score /= 1 + 0.02 * other.Words.Select(w => Key(other, w, greek)).Where(k => k >= 0).Distinct().Count();   // a long verse has many words by chance
            if (score < least) continue;
            found.Add(new Echo(verse.Ref, other.Ref, Named(common, weights), phrases, score, verse.Greek != other.Greek));
        }
    }
}
