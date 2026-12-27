using System.Text;
using System.Text.RegularExpressions;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Search;

/// <summary>One verse prepared for searching: folded text and word positions.</summary>
public sealed partial class CorpusVerse
{
    public VerseRef Ref { get; }
    public string Text { get; }
    public string Fold { get; }   // no diacritics, case kept
    public string Lower { get; }  // no diacritics, lower case
    string? _exactLower;
    /// <summary>Umlauts and accents kept, lower case (made on first use).</summary>
    public string ExactLower => _exactLower ??= Text.ToLowerInvariant();
    public (int Start, int Len)[] Words { get; }

    public CorpusVerse(VerseRef r, string text)
    {
        // ü stored as u + ¨ (some imported texts) becomes one letter: otherwise "über" would be the two words "u" and "ber"
        Ref = r; Text = SearchQuery.Composed(text);
        Fold = SearchQuery.Fold(Text, false);
        Lower = Fold.ToLowerInvariant();
        Words = Tokens().Matches(Text).Select(m => (m.Index, m.Length)).ToArray();
    }

    public string Word(int i, bool lower) => (lower ? Lower : Fold).Substring(Words[i].Start, Words[i].Len);

    /// <summary>The i-th word as it is compared: with or without umlauts and accents, with or without capitals.</summary>
    public string Word(int i, bool lower, bool accents) =>
        accents ? (lower ? ExactLower : Text).Substring(Words[i].Start, Words[i].Len) : Word(i, lower);

    /// <summary>
    /// True when a word fits, as it is written or as it may be written too: daß is dass, cœur is coeur, ещё is еще. Umlauts and accents count or not as in <see cref="Word(int, bool, bool)"/>.
    /// </summary>
    /// <param name="other">False when the search word has nothing of the other spelling in it: the beginning "das" is not in daß.</param>
    public bool Fits(int i, bool lower, bool accents, bool other, Func<string, bool> test)
    {
        if (test(Word(i, lower, accents))) return true;
        if (!other) return false;
        _twoWays ??= SearchQuery.HasTwoSpellings(Text);
        if (_twoWays is false) return false;
        var word = Text.AsSpan(Words[i].Start, Words[i].Len);
        return SearchQuery.HasTwoSpellings(word) && test(SearchQuery.Compare(SearchQuery.OtherSpelling(word.ToString()), lower, accents));
    }
    bool? _twoWays;

    // a letter with its marks (Hebrew points, combining accents) stays one word
    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}\p{M}]*")] private static partial Regex Tokens();
}

/// <summary>Strong's tags of a translation: Strong number → verse → the words that carry it.</summary>
public sealed class StrongIndex
{
    readonly Dictionary<string, Dictionary<VerseRef, List<string>>> _by = [];
    // how often each number is rendered with each word, and how often it is rendered at all
    readonly Dictionary<string, Dictionary<string, int>> _wordsById = [];
    readonly Dictionary<string, int> _countById = [];

    public StrongIndex(IEnumerable<StrongsOccurrence> occurrences)
    {
        foreach (var o in occurrences)
        {
            if (!SearchQuery.IsStrongId(o.Strong)) continue;
            var id = SearchQuery.NormalizeStrong(o.Strong);
            if (!_by.TryGetValue(id, out var verses)) _by[id] = verses = [];
            if (!verses.TryGetValue(o.Ref, out var words)) verses[o.Ref] = words = [];
            var folded = SearchQuery.Fold(o.Word.Trim().Trim('.', ',', ';', ':', '!', '?', '(', ')', '„', '“', '"'), true);
            words.Add(folded);
            if (folded.Length == 0) continue;
            if (!_wordsById.TryGetValue(id, out var counts)) _wordsById[id] = counts = [];
            counts[folded] = counts.GetValueOrDefault(folded) + 1;
            _countById[id] = _countById.GetValueOrDefault(id) + 1;
        }
    }

    /// <summary>
    /// The Strong numbers the translation renders with words that satisfy the test (also as part of a rendering of several words): those it renders
    /// so often enough, at least twice and one time in twenty, so that a word once tagged in "find grace in his sight" does not count for grace.
    /// </summary>
    public HashSet<string> IdsForWords(Func<string, bool> test)
    {
        var found = new HashSet<string>();
        foreach (var (id, counts) in _wordsById)
        {
            var hits = 0;
            foreach (var (word, n) in counts) if (test(word) || (word.Contains(' ') && word.Split(' ').Any(test))) hits += n;
            if (hits == 0) continue;
            if (hits >= 2 && hits * 20 >= _countById[id] || hits * 2 >= _countById[id]) found.Add(id);   // a rare word rendered so once out of one or two counts too
        }
        return found;
    }

    /// <summary>Where the translation renders a word of the original with a word that satisfies the test: the number and the verse.</summary>
    public HashSet<(string Id, VerseRef Ref)> PlacesForWords(Func<string, bool> test)
    {
        var found = new HashSet<(string, VerseRef)>();
        foreach (var (id, verses) in _by)
            foreach (var (r, words) in verses)
                if (words.Any(w => test(w) || (w.Contains(' ') && w.Split(' ').Any(test)))) found.Add((id, r));
        return found;
    }

    /// <summary>The translation carries no Strong numbers at all.</summary>
    public bool IsEmpty => _by.Count == 0;

    public bool Has(string id, VerseRef r) => _by.TryGetValue(id, out var v) && v.ContainsKey(r);
    public IReadOnlyList<string>? Words(string id, VerseRef r) => _by.TryGetValue(id, out var v) && v.TryGetValue(r, out var w) ? w : null;
}

public sealed record SearchResult(VerseRef Ref, string Text, IReadOnlyList<(int Start, int Len)> Spans)
{
    /// <summary>The verse text with hits wrapped in « ».</summary>
    public string Marked()
    {
        var sb = new StringBuilder();
        var pos = 0;
        foreach (var (s, l) in Spans)
        {
            sb.Append(Text, pos, s - pos).Append('«').Append(Text, s, l).Append('»');
            pos = s + l;
        }
        sb.Append(Text, pos, Text.Length - pos);
        return sb.ToString();
    }
}

public sealed record SearchOutcome(IReadOnlyList<SearchResult> Results, string? Error, bool NeedsStrongs, IReadOnlyCollection<string>? Strongs = null);

public enum WordMatch { Prefix, Whole, Suffix, Contains }

/// <summary>How plain words are matched and where the words of one search have to stand.</summary>
/// <param name="Match">Word beginning (lieb → liebe, lieben), whole word, word ending or part of a word.</param>
/// <param name="CaseSensitive">Capitals count (Herr ≠ HERR).</param>
/// <param name="Original">Plain words are looked up as the Hebrew/Greek words behind the translated word (via Strong's tags).</param>
/// <param name="Range">0 = all words in one verse; n > 0 = within n verses of each other; -1 = within one chapter.</param>
/// <param name="Accents">Umlauts, ß and accents count (schön ≠ schon, daß ≠ das); false: they are left out when comparing.</param>
/// <param name="Language">The language of the text (deu, eng, spa …): base forms (L=) follow its grammar; null is German.</param>
public sealed record SearchOptions(WordMatch Match = WordMatch.Prefix, bool CaseSensitive = false, bool Original = false, int Range = 0, bool Accents = true, string? Language = null);

public static class SearchEngine
{
    /// <param name="exactWords">Plain words must match whole words; otherwise they match word beginnings (lieb → liebe, lieben).</param>
    public static SearchOutcome Run(IReadOnlyList<CorpusVerse> corpus, string input, StrongIndex? strongs, bool exactWords = false, IReadOnlyCollection<string>? books = null)
        => Run(corpus, input, strongs, new SearchOptions(exactWords ? WordMatch.Whole : WordMatch.Prefix), books);

    public static SearchOutcome Run(IReadOnlyList<CorpusVerse> corpus, string input, StrongIndex? strongs, SearchOptions options, IReadOnlyCollection<string>? books = null)
    {
        var node = SearchQuery.Parse(input, out var error);
        if (node is null) return new([], error, false);
        if (strongs is null && (UsesStrongs(node) || options.Original)) return new([], null, true);

        // "A WITHIN 2 VERSES B": the parts must stand in verses close together, which is what the verse range of the search does
        var range = 0;
        node = LiftVerseDistance(node, ref range);
        if (range != 0) options = options with { Range = range < 0 || options.Range < 0 ? -1 : Math.Max(range, options.Range) };

        var ctx = new Ctx(strongs, options);
        var scope = books is null ? corpus : corpus.Where(v => books.Contains(v.Ref.Book)).ToList();
        var sentence = node as NearNode ?? (node as AndNode)?.Items.OfType<NearNode>().FirstOrDefault(n => n.Unit == NearUnit.Sentence);
        var results = sentence is { Unit: NearUnit.Sentence } ? RunSentence(scope, sentence, node is AndNode all ? all.Items.Where(i => !ReferenceEquals(i, sentence)).ToList() : [], ctx)
            : options.Range != 0 && node is AndNode { Items.Count: > 1 } and ? RunNear(scope, and, ctx) : RunSingle(scope, node, ctx);
        return new(results, null, false, ctx.Used.Count > 0 ? ctx.Used.OrderBy(x => x[0]).ThenBy(x => int.Parse(x[1..])).ToList() : null);
    }

    /// <summary>
    /// For a search that found nothing: what it finds with the umlauts a keyboard does not have (Koenig: König), or without regard to accents (eternel: Éternel, corazon: corazón).
    /// The words and options that found it; null when there is nothing either.
    /// </summary>
    public static (SearchOutcome Outcome, string Query, SearchOptions Options)? WithoutAccents(IReadOnlyList<CorpusVerse> corpus, string input, StrongIndex? strongs, SearchOptions options, IReadOnlyCollection<string>? books = null)
    {
        if (!options.Accents) return null;
        if (Lang(options.Language) == "de")
        {
            var umlauts = SearchQuery.WithUmlauts(input);
            if (umlauts != input && Run(corpus, umlauts, strongs, options, books) is { Results.Count: > 0 } german) return (german, umlauts, options);
        }
        var loose = options with { Accents = false };
        return Run(corpus, input, strongs, loose, books) is { Results.Count: > 0 } found ? (found, input, loose) : null;
    }

    /// <summary>Turns the parts of a verse distance (WITHIN 2 VERSES) into plain AND parts and reports the distance: n verses, or -1 for the whole chapter.</summary>
    static SearchNode LiftVerseDistance(SearchNode n, ref int range)
    {
        switch (n)
        {
            case NearNode { Unit: NearUnit.Verses or NearUnit.Chapter, Not: false } v:
            {
                var d = v.Unit == NearUnit.Chapter ? -1 : v.Words;
                range = range < 0 || d < 0 ? -1 : Math.Max(range, d);
                var parts = new List<SearchNode>();
                foreach (var side in new[] { v.Left, v.Right }) AddFlat(LiftVerseDistance(side, ref range), parts);
                return new AndNode(parts);
            }
            case AndNode a:
            {
                var parts = new List<SearchNode>();
                foreach (var item in a.Items) AddFlat(LiftVerseDistance(item, ref range), parts);
                return parts.Count == a.Items.Count && parts.SequenceEqual(a.Items) ? a : new AndNode(parts);
            }
            default: return n;
        }
    }

    static void AddFlat(SearchNode n, List<SearchNode> into) { if (n is AndNode a) into.AddRange(a.Items); else into.Add(n); }

    /// <summary>
    /// A WITHIN 1 SENTENCE B. Sentences are found by their punctuation (. ! ?) and may run over several verses, which is common in the letters.
    /// A new chapter always starts a new sentence. A translation without punctuation is one long sentence per chapter.
    /// </summary>
    static List<SearchResult> RunSentence(IReadOnlyList<CorpusVerse> scope, NearNode near, IReadOnlyList<SearchNode> extras, Ctx ctx)
    {
        static bool Ends(char c) => c is '.' or '!' or '?';
        var lefts = new List<(int Sentence, int Verse, (int, int) Span)>();
        var rights = new Dictionary<int, List<(int Verse, int Start, (int, int) Span)>>();
        var number = 0;
        for (var i = 0; i < scope.Count; i++)
        {
            var v = scope[i];
            if (i > 0 && (scope[i - 1].Ref.Book != v.Ref.Book || scope[i - 1].Ref.Chapter != v.Ref.Chapter)) number++;
            int SentenceAt(int position) { var n = number; for (var k = 0; k < position; k++) if (Ends(v.Text[k])) n++; return n; }
            if (extras.All(x => Eval(x, v, ctx, [])))
            {
                var a = new List<(int, int)>(); var b = new List<(int, int)>();
                if (Eval(near.Left, v, ctx, a)) foreach (var s in Merge(a)) lefts.Add((SentenceAt(s.Start), i, s));
                if (Eval(near.Right, v, ctx, b))
                    foreach (var s in Merge(b))
                    {
                        var n = SentenceAt(s.Start);
                        if (!rights.TryGetValue(n, out var list)) rights[n] = list = [];
                        list.Add((i, s.Start, s));
                    }
            }
            number += v.Text.Count(Ends);
        }

        var spans = new SortedDictionary<int, List<(int, int)>>();
        void Keep(int verse, (int, int) s) { if (!spans.TryGetValue(verse, out var list)) spans[verse] = list = []; list.Add(s); }
        var reach = Math.Max(1, near.Words) - 1;   // WITHIN 1 SENTENCE: the same one
        foreach (var (sentence, verse, span) in lefts)
        {
            var close = false;
            for (var n = sentence - reach; n <= sentence + reach; n++)
            {
                if (!rights.TryGetValue(n, out var list)) continue;
                foreach (var r in list)
                {
                    if (near.Ordered && (r.Verse, r.Start).CompareTo((verse, span.Item1)) <= 0) continue;
                    close = true;
                    if (!near.Not) Keep(r.Verse, r.Span);
                }
            }
            if (close != near.Not) Keep(verse, span);
        }
        return spans.Select(kv => new SearchResult(scope[kv.Key].Ref, scope[kv.Key].Text, Merge(kv.Value))).ToList();
    }

    static List<SearchResult> RunSingle(IEnumerable<CorpusVerse> scope, SearchNode node, Ctx ctx)
    {
        var results = new List<SearchResult>();
        foreach (var v in scope)
        {
            var spans = new List<(int, int)>();
            if (!Eval(node, v, ctx, spans)) continue;
            results.Add(new(v.Ref, v.Text, Merge(spans)));
        }
        return results;
    }

    /// <summary>All parts of an AND search must occur close together (a few verses, or one chapter) instead of in the same verse.</summary>
    static List<SearchResult> RunNear(IReadOnlyList<CorpusVerse> scope, AndNode and, Ctx ctx)
    {
        var positive = and.Items.Where(i => i is not NotNode).ToList();
        var negative = and.Items.OfType<NotNode>().Select(n => n.Inner).ToList();
        var own = positive.Select(_ => new List<(int, int)>?[scope.Count]).ToArray();
        var banned = new bool[scope.Count];
        for (var i = 0; i < scope.Count; i++)
        {
            for (var k = 0; k < positive.Count; k++)
            {
                var spans = new List<(int, int)>();
                if (Eval(positive[k], scope[i], ctx, spans)) own[k][i] = spans;
            }
            banned[i] = negative.Any(n => Eval(n, scope[i], ctx, []));
        }

        bool SameChapter(int a, int b) => scope[a].Ref.Book == scope[b].Ref.Book && scope[a].Ref.Chapter == scope[b].Ref.Chapter;
        var chapterHas = new Dictionary<(string, int), bool[]>();
        var chapterBanned = new HashSet<(string, int)>();
        if (ctx.Options.Range < 0)
            for (var i = 0; i < scope.Count; i++)
            {
                var key = (scope[i].Ref.Book, scope[i].Ref.Chapter);
                if (!chapterHas.TryGetValue(key, out var has)) chapterHas[key] = has = new bool[positive.Count];
                for (var k = 0; k < positive.Count; k++) if (own[k][i] is not null) has[k] = true;
                if (banned[i]) chapterBanned.Add(key);
            }

        var results = new List<SearchResult>();
        for (var i = 0; i < scope.Count; i++)
        {
            if (positive.Select((_, k) => own[k][i]).All(x => x is null)) continue;   // the verse itself carries at least one part
            bool ok;
            if (ctx.Options.Range < 0)
            {
                var key = (scope[i].Ref.Book, scope[i].Ref.Chapter);
                ok = chapterHas[key].All(x => x) && !chapterBanned.Contains(key);
            }
            else
            {
                var have = new bool[positive.Count]; var bad = false;
                void Collect(int j) { for (var k = 0; k < positive.Count; k++) if (own[k][j] is not null) have[k] = true; if (banned[j]) bad = true; }
                for (var j = i; j >= 0 && SameChapter(i, j) && scope[i].Ref.Verse - scope[j].Ref.Verse <= ctx.Options.Range; j--) Collect(j);
                for (var j = i + 1; j < scope.Count && SameChapter(i, j) && scope[j].Ref.Verse - scope[i].Ref.Verse <= ctx.Options.Range; j++) Collect(j);
                ok = have.All(x => x) && !bad;
            }
            if (!ok) continue;
            var spans = new List<(int, int)>();
            for (var k = 0; k < positive.Count; k++) if (own[k][i] is { } s) spans.AddRange(s);
            results.Add(new(scope[i].Ref, scope[i].Text, Merge(spans)));
        }
        return results;
    }

    public static bool UsesStrongs(SearchNode n) => n switch
    {
        StrongNode or StrongWordNode or OriginalNode => true,
        NotNode x => UsesStrongs(x.Inner),
        NearNode nn => UsesStrongs(nn.Left) || UsesStrongs(nn.Right),
        AndNode a => a.Items.Any(UsesStrongs),
        OrNode o => o.Items.Any(UsesStrongs),
        _ => false,
    };

    sealed class Ctx(StrongIndex? strongs, SearchOptions options)
    {
        public StrongIndex? Strongs { get; } = strongs;
        public SearchOptions Options { get; } = options;
        public HashSet<string> Used { get; } = [];
        public Dictionary<string, HashSet<string>> IdsByTerm { get; } = [];
        // prepared once per search, not once per verse (wildcards and word forms are costly to build)
        public Dictionary<string, Func<string, bool>> Matchers { get; } = [];
        public Dictionary<LemmaNode, Func<string, bool>> Lemmas { get; } = [];
        public Dictionary<PhraseNode, Func<string, bool>[]> Phrases { get; } = new(ReferenceEqualityComparer.Instance);
    }

    static bool Eval(SearchNode n, CorpusVerse v, Ctx c, List<(int, int)> spans)
    {
        switch (n)
        {
            case WordNode w: return c.Options.Original ? Original(w.Text, v, c, spans) : Word(w.Text, v, c, spans);
            case OriginalNode o: return Original(o.Text, v, c, spans);
            case PhraseNode p: return Phrase(p, v, c, spans);
            case FuzzyNode f: return Fuzzy(f.Text, v, c, spans);
            case LemmaNode l: return Lemma(l, v, c, spans);
            case StrongNode s:
            {
                var words = c.Strongs?.Words(s.Id, v.Ref);
                if (words is null) return false;
                foreach (var w in words) AddWord(w, v, spans);
                return true;
            }
            case StrongWordNode sw:
            {
                var words = c.Strongs?.Words(sw.Id, v.Ref);
                if (words is null) return false;
                var want = SearchQuery.Fold(sw.Word, true);
                var hit = false;
                foreach (var w in words)
                    if (w == want || w.Split(' ').Contains(want) || w.StartsWith(want + " ") || w.Contains(" " + want + " "))
                    { hit = true; AddWord(w, v, spans); }
                return hit;
            }
            case NotNode x: return !Eval(x.Inner, v, c, []);
            case NearNode nn: return Near(nn, v, c, spans);
            case AndNode a:
            {
                var tmp = new List<(int, int)>();
                foreach (var item in a.Items) if (!Eval(item, v, c, tmp)) return false;
                spans.AddRange(tmp);
                return true;
            }
            case OrNode o:
            {
                var any = false;
                foreach (var item in o.Items) if (Eval(item, v, c, spans)) any = true;
                return any;
            }
            default: return false;
        }
    }

    /// <summary>The first and last word (by position in the verse) that a character span touches.</summary>
    internal static (int First, int Last) WordRange(CorpusVerse v, (int Start, int Len) s)
    {
        int first = -1, last = -1;
        for (var i = 0; i < v.Words.Length; i++)
        {
            if (v.Words[i].Start + v.Words[i].Len <= s.Start) continue;
            if (v.Words[i].Start >= s.Start + s.Len) break;
            if (first < 0) first = i;
            last = i;
        }
        return (first, last);
    }

    /// <summary>Both sides occur in the verse and at least one pair stands within the given number of words (adjacent words are 1 apart).</summary>
    static bool Near(NearNode n, CorpusVerse v, Ctx c, List<(int, int)> spans)
    {
        var a = new List<(int, int)>(); var b = new List<(int, int)>();
        if (!Eval(n.Left, v, c, a)) return false;
        var rightFound = Eval(n.Right, v, c, b);
        if (!rightFound && !n.Not) return false;
        var limit = n.Unit == NearUnit.Words ? n.Words : 999;   // a distance in verses is checked by the verse range of the search; in the verse itself anything goes
        var keep = new List<(int, int)>();
        foreach (var sa in Merge(a))
        {
            var (aFirst, aLast) = WordRange(v, sa);
            if (aFirst < 0) continue;
            var close = false;
            foreach (var sb in Merge(b))
            {
                var (bFirst, bLast) = WordRange(v, sb);
                if (bFirst < 0) continue;
                int distance;
                if (bFirst > aLast) distance = bFirst - aLast;
                else if (!n.Ordered && aFirst > bLast) distance = aFirst - bLast;
                else continue;   // overlapping, or in the wrong order for DANN
                if (distance > limit) continue;
                close = true;
                if (!n.Not) { keep.Add(sa); keep.Add(sb); }
            }
            if (n.Not && !close) keep.Add(sa);   // NOT WITHIN: the left word without the right one close to it
        }
        if (keep.Count == 0) return false;
        spans.AddRange(keep);
        return true;
    }

    /// <summary>Tests one word of the text against a search word: wildcards (*) or the chosen match mode. A search word with ß, œ or ё finds the other spelling too (daß: dass).</summary>
    static Func<string, bool> Matcher(string text, SearchOptions o)
    {
        if (!SearchQuery.HasTwoSpellings(text)) return OneMatcher(text, o);
        var (own, other) = (OneMatcher(text, o), OneMatcher(SearchQuery.OtherSpelling(text), o));
        return t => own(t) || other(t);
    }

    static Func<string, bool> OneMatcher(string text, SearchOptions o)
    {
        var q = SearchQuery.Compare(text, !o.CaseSensitive, o.Accents);
        if (SearchQuery.HasWildcard(q)) return SearchQuery.WildcardRegex(q).IsMatch;
        return o.Match switch
        {
            WordMatch.Whole => t => t == q,
            WordMatch.Suffix => t => t.EndsWith(q, StringComparison.Ordinal),
            WordMatch.Contains => t => t.Contains(q, StringComparison.Ordinal),
            _ => t => t.StartsWith(q, StringComparison.Ordinal),
        };
    }

    static bool Word(string text, CorpusVerse v, Ctx c, List<(int, int)> spans)
    {
        if (SearchQuery.HasNoSpaces(text) && !SearchQuery.HasWildcard(text.Trim('*'))) return Inside(text.Trim('*'), v, c, spans);
        if (!c.Matchers.TryGetValue(text, out var test)) c.Matchers[text] = test = Matcher(text, c.Options);
        var other = SearchQuery.MayBeOtherSpelling(text);
        var hit = false;
        for (var i = 0; i < v.Words.Length; i++)
        {
            if (!v.Fits(i, !c.Options.CaseSensitive, c.Options.Accents, other, test)) continue;
            hit = true; spans.Add(v.Words[i]);
        }
        return hit;
    }

    /// <summary>Writing without spaces: nothing says where a word begins, so it is found wherever it stands (耶稣 in 于是耶稣说), whatever way of matching is chosen.</summary>
    static bool Inside(string text, CorpusVerse v, Ctx c, List<(int, int)> spans)
    {
        var q = SearchQuery.Compare(text, !c.Options.CaseSensitive, c.Options.Accents);
        var all = c.Options.Accents ? (c.Options.CaseSensitive ? v.Text : v.ExactLower) : c.Options.CaseSensitive ? v.Fold : v.Lower;
        var hit = false;
        for (var at = all.IndexOf(q, StringComparison.Ordinal); at >= 0; at = all.IndexOf(q, at + q.Length, StringComparison.Ordinal)) { hit = true; spans.Add((at, q.Length)); }
        return hit;
    }

    /// <summary>Words that differ from the search word by a few letters (one up to six letters long, two beyond that).</summary>
    static bool Fuzzy(string text, CorpusVerse v, Ctx c, List<(int, int)> spans)
    {
        var q = SearchQuery.Compare(text, !c.Options.CaseSensitive, false);   // a similar spelling: Gnade and Gnäde differ by nothing here
        var max = q.Length <= 6 ? 1 : 2;
        var hit = false;
        for (var i = 0; i < v.Words.Length; i++)
        {
            if (Math.Abs(v.Words[i].Len - q.Length) > max) continue;
            if (Distance(v.Word(i, !c.Options.CaseSensitive, false), q, max) > max) continue;
            hit = true; spans.Add(v.Words[i]);
        }
        return hit;
    }

    /// <summary>Edit distance between two words (letters added, removed or changed); stops counting once it is above <paramref name="max"/>.</summary>
    internal static int Distance(string a, string b, int max)
    {
        var prev = new int[b.Length + 1]; var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i; var best = cur[0];
            for (var j = 1; j <= b.Length; j++)
            {
                cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                best = Math.Min(best, cur[j]);
            }
            if (best > max) return max + 1;
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }

    /// <summary>The word as it stands in the Hebrew/Greek text: every Strong number the translation tags on a matching word, wherever it occurs.</summary>
    static bool Original(string text, CorpusVerse v, Ctx c, List<(int, int)> spans)
    {
        if (c.Strongs is null) return false;
        if (!c.IdsByTerm.TryGetValue(text, out var ids))
        {
            // the numbers are found without regard to capitals; the options only decide how the word has to match
            c.IdsByTerm[text] = ids = c.Strongs.IdsForWords(Matcher(text, c.Options with { CaseSensitive = false, Accents = false }));   // the index keeps its words folded
            c.Used.UnionWith(ids);
        }
        var hit = false;
        foreach (var id in ids)
        {
            var words = c.Strongs.Words(id, v.Ref);
            if (words is null) continue;
            hit = true;
            foreach (var w in words) AddWord(w, v, spans);
        }
        return hit;
    }

    /// <summary>The words of a phrase must stand directly behind each other; a word with * or ? in it ("Engel * Herrn") matches by pattern.</summary>
    static bool Phrase(PhraseNode node, CorpusVerse v, Ctx c, List<(int, int)> spans)
    {
        var cs = c.Options.CaseSensitive;
        if (!c.Phrases.TryGetValue(node, out var q))
        {
            Func<string, bool> Test(string word, int i)
            {
                var f = SearchQuery.Compare(word, !cs, c.Options.Accents);
                return SearchQuery.HasWildcard(f) ? SearchQuery.WildcardRegex(f).IsMatch
                    // (without spaces a "word" is a clause: the phrase may begin in the middle of the first and end in the middle of the last)
                    : SearchQuery.HasNoSpaces(f) && i == 0 ? t => t.EndsWith(f, StringComparison.Ordinal)
                    : SearchQuery.HasNoSpaces(f) && i == node.Words.Count - 1 ? t => t.StartsWith(f, StringComparison.Ordinal)
                    : t => t == f;
            }
            c.Phrases[node] = q = node.Words.Select((w, i) =>
            {
                var own = Test(w, i);
                if (!SearchQuery.HasTwoSpellings(w)) return own;
                var other = Test(SearchQuery.OtherSpelling(w), i);
                return t => own(t) || other(t);
            }).ToArray();
        }
        var hit = false;
        for (var i = 0; i + q.Length <= v.Words.Length; i++)
        {
            var ok = true;
            for (var k = 0; k < q.Length && ok; k++) ok = v.Fits(i + k, !cs, c.Options.Accents, true, q[k]);
            if (!ok) continue;
            hit = true;
            var last = v.Words[i + q.Length - 1];
            spans.Add((v.Words[i].Start, last.Start + last.Len - v.Words[i].Start));
        }
        return hit;
    }

    static void AddWord(string folded, CorpusVerse v, List<(int, int)> spans)
    {
        if (folded.Length == 0) return;
        var from = 0;
        while ((from = v.Lower.IndexOf(folded, from, StringComparison.Ordinal)) >= 0)
        {
            var end = from + folded.Length;
            var startOk = from == 0 || !char.IsLetterOrDigit(v.Lower[from - 1]);
            var endOk = end >= v.Lower.Length || !char.IsLetterOrDigit(v.Lower[end]);
            if (startOk && endOk) spans.Add((from, folded.Length));
            from = end;
        }
    }

    // ---- lemma (base form) search -------------------------------------------------------------------------------------
    // German has no free lemma data, so regular inflection is recognised by stem + ending, plus a table of common irregular verbs.

    internal static readonly Dictionary<string, string[]> Irregular = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gehen"] = ["ging", "gingen", "gingst", "gegangen"], ["kommen"] = ["kam", "kamen", "kamst", "kamt", "gekommen"],
        ["sein"] = ["bin", "bist", "ist", "sind", "seid", "war", "warst", "waren", "wart", "gewesen", "sei", "seien", "wäre", "wären"],
        ["haben"] = ["hat", "hast", "hatte", "hatten", "hattest", "gehabt", "habe", "habt"], ["sehen"] = ["sieht", "siehst", "sah", "sahen", "gesehen"],
        ["geben"] = ["gibt", "gibst", "gab", "gaben", "gegeben"], ["nehmen"] = ["nimmt", "nimmst", "nahm", "nahmen", "genommen"],
        ["stehen"] = ["stand", "standen", "gestanden"], ["finden"] = ["fand", "fanden", "gefunden"], ["wissen"] = ["weiß", "weißt", "wusste", "wussten", "gewusst"],
        ["lassen"] = ["lässt", "ließ", "ließen", "gelassen"], ["tun"] = ["tut", "tat", "taten", "getan", "tust"], ["werden"] = ["wird", "wirst", "wurde", "wurden", "geworden", "worden"],
        ["schreiben"] = ["schrieb", "schrieben", "geschrieben"], ["sprechen"] = ["spricht", "sprichst", "sprach", "sprachen", "gesprochen"],
        ["rufen"] = ["rief", "riefen", "gerufen"], ["bringen"] = ["brachte", "brachten", "gebracht"], ["denken"] = ["dachte", "dachten", "gedacht"],
        ["essen"] = ["isst", "aß", "aßen", "gegessen"], ["trinken"] = ["trank", "tranken", "getrunken"], ["nennen"] = ["nannte", "nannten", "genannt"],
        ["halten"] = ["hält", "hielt", "hielten", "gehalten"], ["fallen"] = ["fällt", "fiel", "fielen", "gefallen"], ["laufen"] = ["läuft", "lief", "liefen", "gelaufen"],
        ["bleiben"] = ["blieb", "blieben", "geblieben"], ["liegen"] = ["lag", "lagen", "gelegen"], ["sitzen"] = ["saß", "saßen", "gesessen"],
        ["tragen"] = ["trägt", "trug", "trugen", "getragen"], ["schlagen"] = ["schlägt", "schlug", "schlugen", "geschlagen"], ["schlafen"] = ["schläft", "schlief", "schliefen", "geschlafen"],
        ["fahren"] = ["fährt", "fuhr", "fuhren", "gefahren"], ["heißen"] = ["hieß", "hießen", "geheißen"], ["ziehen"] = ["zog", "zogen", "gezogen"],
        ["stehlen"] = ["stiehlt", "stahl", "gestohlen"], ["sterben"] = ["stirbt", "starb", "starben", "gestorben"], ["helfen"] = ["hilft", "half", "halfen", "geholfen"],
        ["lesen"] = ["liest", "las", "lasen", "gelesen"], ["treten"] = ["tritt", "trat", "traten", "getreten"], ["gelten"] = ["gilt", "galt", "galten", "gegolten"],
        ["fliehen"] = ["floh", "flohen", "geflohen"], ["steigen"] = ["stieg", "stiegen", "gestiegen"], ["senden"] = ["sandte", "sandten", "gesandt"],
        ["kennen"] = ["kannte", "kannten", "gekannt"], ["bitten"] = ["bat", "baten", "gebeten"], ["binden"] = ["band", "banden", "gebunden"],
    };

    static bool Lemma(LemmaNode l, CorpusVerse v, Ctx c, List<(int, int)> spans)
    {
        var german = Lang(c.Options.Language) == "de";
        var lower = l.IgnoreCase || !german;   // capitals tell nouns in German only: elsewhere "Love" at the start of a sentence is love
        if (!c.Lemmas.TryGetValue(l, out var test))
        {
            Func<string, bool> For(string pattern) => german ? LemmaMatcher(l with { Pattern = pattern }, c.Options.Accents) : OtherLemma(pattern, Lang(c.Options.Language), c.Options.Accents);
            test = For(l.Pattern);
            if (SearchQuery.HasTwoSpellings(l.Pattern)) { var (own, other) = (test, For(SearchQuery.OtherSpelling(l.Pattern))); test = t => own(t) || other(t); }
            c.Lemmas[l] = test;
        }
        var hit = false;
        for (var i = 0; i < v.Words.Length; i++)
        {
            if (!v.Fits(i, lower, c.Options.Accents, true, test)) continue;
            hit = true; spans.Add(v.Words[i]);
        }
        return hit;
    }

    /// <summary>The language of a translation as two letters (deu, ger → de); null or unknown: German, the language the base forms were made for first.</summary>
    internal static string Lang(string? code) => code?.ToLowerInvariant() switch
    {
        null or "" or "deu" or "ger" or "de" => "de",
        "eng" or "en" => "en", "spa" or "es" => "es", "fra" or "fre" or "fr" => "fr", "rus" or "ru" => "ru", "por" or "pt" => "pt", "ita" or "it" => "it", "nld" or "dut" or "nl" => "nl",
        var other => other,
    };

    // English: the regular endings (with the old ones of the King James Bible: loveth, lovest), a final e dropped (loving), y as i (carried),
    // a doubled consonant (stopped), and the irregular forms of the common verbs and nouns
    // which endings each kind of stem takes: "d", "th", "st" only after an e (loved, loveth, lovest; not go+d = god), a stem without its e or with a
    // doubled consonant only endings that start with a vowel (lov-ing, stopp-ed; not di+d = did, mann+er = manner); a word made of it (lover, giver) is another word
    static readonly string[] EnglishEndings = ["", "s", "es", "ed", "ing", "est", "eth", "'s", "s'"];
    static readonly string[] EnglishAfterE = ["", "s", "d", "th", "st", "'s", "s'"];
    static readonly string[] EnglishVowelEndings = ["ed", "ing", "est", "eth", "es"];
    internal static readonly Dictionary<string, string[]> EnglishIrregular = new(StringComparer.Ordinal)
    {
        ["be"] = ["am", "is", "are", "was", "were", "been", "being", "art", "wast", "wert"], ["have"] = ["has", "had", "having", "hath", "hast", "hadst"],
        ["do"] = ["does", "did", "done", "doing", "doth", "dost", "didst", "doeth"], ["say"] = ["says", "said", "saying", "saith", "sayest", "saidst"],
        ["go"] = ["goes", "went", "gone", "going", "goeth", "goest", "wentest"], ["come"] = ["came", "coming", "comes", "cometh", "comest"],
        ["see"] = ["saw", "seen", "seeth", "seest", "sawest"], ["give"] = ["gave", "given", "giveth", "givest", "gavest"], ["take"] = ["took", "taken", "taketh", "tookest"],
        ["know"] = ["knew", "known", "knoweth", "knowest", "knewest"], ["speak"] = ["spoke", "spake", "spoken", "speaketh", "speakest"], ["make"] = ["made", "maketh", "makest", "madest"],
        ["bring"] = ["brought", "bringeth", "broughtest"], ["think"] = ["thought", "thinketh"], ["eat"] = ["ate", "eaten", "eateth", "eatest"], ["drink"] = ["drank", "drunk", "drinketh"],
        ["stand"] = ["stood", "standeth"], ["understand"] = ["understood"], ["find"] = ["found", "findeth"], ["fall"] = ["fell", "fallen", "falleth"], ["rise"] = ["rose", "risen", "riseth"],
        ["arise"] = ["arose", "arisen", "ariseth"], ["lie"] = ["lay", "lain", "lying", "lieth", "lied"], ["sit"] = ["sat", "sitteth", "sittest"], ["write"] = ["wrote", "written", "writeth"],
        ["smite"] = ["smote", "smitten", "smiteth"], ["slay"] = ["slew", "slain", "slayeth"], ["beget"] = ["begat", "begot", "begotten", "begetteth"], ["bear"] = ["bore", "bare", "born", "borne", "beareth"],
        ["flee"] = ["fled", "fleeth"], ["hear"] = ["heard", "heareth", "hearest"], ["tell"] = ["told", "telleth"], ["sell"] = ["sold", "selleth"], ["buy"] = ["bought", "buyeth"],
        ["teach"] = ["taught", "teacheth"], ["seek"] = ["sought", "seeketh", "seekest"], ["lead"] = ["led", "leadeth"], ["feed"] = ["fed", "feedeth"], ["build"] = ["built", "buildeth"],
        ["send"] = ["sent", "sendeth"], ["keep"] = ["kept", "keepeth", "keepest"], ["sleep"] = ["slept", "sleepeth"], ["leave"] = ["left", "leaveth"], ["hold"] = ["held", "holdeth"],
        ["run"] = ["ran", "runneth", "running"], ["begin"] = ["began", "begun", "beginneth"], ["sing"] = ["sang", "sung", "singeth"], ["swear"] = ["swore", "sware", "sworn", "sweareth"],
        ["break"] = ["broke", "brake", "broken", "breaketh"], ["choose"] = ["chose", "chosen", "chooseth"], ["forgive"] = ["forgave", "forgiven", "forgiveth"], ["forget"] = ["forgot", "forgotten", "forgetteth"],
        ["get"] = ["got", "gotten", "getteth"], ["become"] = ["became", "becometh"], ["overcome"] = ["overcame", "overcometh"], ["shake"] = ["shook", "shaken"], ["win"] = ["won"],
        ["fight"] = ["fought", "fighteth"], ["catch"] = ["caught"], ["cast"] = ["casteth", "castest"], ["put"] = ["putteth"], ["shut"] = ["shutteth"], ["let"] = ["letteth"], ["set"] = ["setteth"],
        ["dwell"] = ["dwelt", "dwelleth"], ["spread"] = ["spreadeth"], ["weep"] = ["wept", "weepeth"], ["draw"] = ["drew", "drawn", "draweth"], ["grow"] = ["grew", "grown", "groweth"],
        ["throw"] = ["threw", "thrown"], ["blow"] = ["blew", "blown"], ["fly"] = ["flew", "flown", "flieth"], ["hide"] = ["hid", "hidden", "hideth"], ["ride"] = ["rode", "ridden", "rideth"],
        ["strive"] = ["strove", "striven"], ["drive"] = ["drove", "driven", "driveth"], ["wake"] = ["woke", "woken", "waketh"], ["wear"] = ["wore", "worn"], ["tear"] = ["tore", "torn"],
        ["die"] = ["died", "dieth", "dying", "diest"], ["pay"] = ["paid"], ["lay"] = ["laid", "layeth"], ["mean"] = ["meant"], ["feel"] = ["felt"], ["meet"] = ["met"], ["lose"] = ["lost", "loseth"],
        ["man"] = ["men", "man's", "men's"], ["woman"] = ["women"], ["child"] = ["children"], ["brother"] = ["brethren"], ["foot"] = ["feet"], ["tooth"] = ["teeth"], ["sheep"] = [], ["ox"] = ["oxen"],
        ["mouse"] = ["mice"], ["goose"] = ["geese"], ["life"] = ["lives"], ["wife"] = ["wives"], ["knife"] = ["knives"], ["leaf"] = ["leaves"], ["thief"] = ["thieves"], ["wolf"] = ["wolves"],
    };

    // in the other languages only the ending of the base form is taken off and a few letters may follow (amar → amo, amaba; aimer → aime, aimons)
    static readonly Dictionary<string, string[]> BaseEndings = new()
    {
        ["es"] = ["ar", "er", "ir", "se"], ["pt"] = ["ar", "er", "ir"], ["it"] = ["are", "ere", "ire"], ["fr"] = ["er", "ir", "re", "oir"],
        ["nl"] = ["en"], ["ru"] = ["ться", "тись", "ть", "ти", "чь"],
    };

    static Func<string, bool> OtherLemma(string word, string lang, bool accents)
    {
        var pattern = SearchQuery.Compare(word.Trim(), true, accents);
        if (SearchQuery.HasWildcard(pattern)) return SearchQuery.WildcardRegex(pattern).IsMatch;
        if (pattern.Length == 0) return _ => false;
        if (lang == "en")
        {
            var forms = new HashSet<string>(StringComparer.Ordinal) { pattern };
            if (EnglishIrregular.TryGetValue(pattern, out var irregular)) forms.UnionWith(irregular);
            var stems = new List<(string Stem, string[] Endings)> { (pattern, pattern.EndsWith('e') ? EnglishAfterE : EnglishEndings) };
            if (pattern.Length > 2 && pattern.EndsWith('e')) stems.Add((pattern[..^1], EnglishVowelEndings));                                    // love → lov(ing), lov(eth)
            if (pattern.Length > 2 && pattern.EndsWith('y') && !"aeiou".Contains(pattern[^2])) stems.Add((pattern[..^1] + "i", ["es", "ed", "est", "eth"]));   // carry → carri(ed)
            if (pattern.Length > 2 && !"aeiouwxy".Contains(pattern[^1]) && "aeiou".Contains(pattern[^2]) && !"aeiou".Contains(pattern[^3]))
                stems.Add((pattern + pattern[^1], ["ed", "ing", "est", "eth"]));                                                                     // stop → stopp(ed), sin → sinn(eth)
            if (pattern.Length > 2 && (pattern.EndsWith('f') || pattern.EndsWith("fe", StringComparison.Ordinal))) stems.Add((pattern.TrimEnd('e')[..^1] + "v", ["es"]));   // life → liv(es)
            return tok =>
            {
                if (forms.Contains(tok)) return true;
                foreach (var (s, endings) in stems)
                    if (tok.Length >= s.Length && tok.StartsWith(s, StringComparison.Ordinal))
                    {
                        var rest = tok.AsSpan(s.Length);
                        foreach (var e in endings) if (rest.SequenceEqual(e)) return true;
                    }
                return false;
            };
        }
        // a few letters after the stem: the conjugation and plural of most words; the stem has to be long enough not to be the start of everything
        var stem = pattern;
        if (BaseEndings.TryGetValue(lang, out var cut))
            foreach (var e in cut) if (pattern.Length - e.Length >= 2 && pattern.EndsWith(e, StringComparison.Ordinal)) { stem = pattern[..^e.Length]; break; }
        // Spanish: the endings of its three conjugations, so that amar finds amó and amaremos but not amigo
        if (lang == "es" && stem != pattern)
        {
            var endings = SpanishEndings(pattern[^2..]);
            return tok => tok == pattern || (tok.StartsWith(stem, StringComparison.Ordinal) && endings.Contains(tok[stem.Length..]));
        }
        if (stem.Length < 3) return tok => tok == pattern;   // too short to say which words belong to it
        return tok => tok == pattern || (tok.Length - stem.Length is >= 0 and <= 5 && tok.StartsWith(stem, StringComparison.Ordinal));
    }

    static HashSet<string> SpanishEndings(string infinitive)
    {
        var all = new HashSet<string>(StringComparer.Ordinal) { "o", "é", "e", "es", "en", "emos", "éis", "a", "as", "an", "amos", "áis" };
        string[] mine = infinitive switch
        {
            "ar" => ["ar", "aste", "ó", "asteis", "aron", "aba", "abas", "ábamos", "abais", "aban", "aré", "arás", "ará", "aremos", "aréis", "arán", "aría", "arías", "aríamos", "aríais", "arían",
                     "ara", "aras", "áramos", "arais", "aran", "ase", "ases", "ásemos", "aseis", "asen", "ando", "ado", "ada", "ados", "adas", "ad", "ándo", "arte", "arle", "arlo", "arla", "arse", "aos"],
            _ => ["er", "ir", "í", "iste", "ió", "imos", "isteis", "ieron", "ía", "ías", "íamos", "íais", "ían", "eré", "erás", "erá", "eremos", "eréis", "erán", "iré", "irás", "irá", "iremos",
                  "iréis", "irán", "ería", "erían", "iría", "irían", "iera", "ieras", "iéramos", "ierais", "ieran", "iese", "iendo", "ido", "ida", "idos", "idas", "ed", "id", "ís"],
        };
        all.UnionWith(mine);
        return all;
    }

    // the endings German puts on a stem: only these count, so L=gehen finds geht and gingen but not geheim, L=Haus finds Häuser but not Haushalter
    static readonly string[] VerbEndings = ["", "e", "st", "est", "t", "et", "en", "n", "end", "ende", "enden", "ender", "endes", "endem", "te", "ten", "test", "tet", "ete", "eten", "etest", "etet"];
    static readonly string[] ParticipleEndings = ["t", "et", "en", "te", "ten", "ter", "tes", "tem", "ete", "eten", "eter", "etes", "etem", "ene", "enen", "ener", "enes", "enem"];
    static readonly string[] NounEndings = ["", "e", "en", "n", "s", "es", "er", "ern", "ens", "ns", "se", "sen", "ses"];
    static readonly string[] AdjectiveEndings = ["", "e", "en", "er", "es", "em", "ere", "eren", "erer", "eres", "erem", "ste", "sten", "ster", "stes", "stem", "este", "esten", "ester", "estes", "estem"];

    static Func<string, bool> LemmaMatcher(LemmaNode l, bool accents = true)
    {
        var pattern = SearchQuery.Compare(l.Pattern.Trim(), l.IgnoreCase, accents);
        if (SearchQuery.HasWildcard(pattern)) return SearchQuery.WildcardRegex(pattern).IsMatch;
        if (pattern.Length == 0) return _ => false;
        var lowerStart = char.IsLower(pattern[0]);
        var shortStem = pattern.EndsWith("ern", StringComparison.Ordinal) || pattern.EndsWith("eln", StringComparison.Ordinal);   // wandern, handeln
        var isVerb = lowerStart && pattern.Length > 4 && (pattern.EndsWith("en", StringComparison.Ordinal) || shortStem);
        var stem = isVerb ? (shortStem ? pattern[..^1] : pattern[..^2]) : pattern;
        var irregular = Irregular.FirstOrDefault(kv => SearchQuery.Compare(kv.Key, l.IgnoreCase, accents) == pattern).Value;
        var forms = irregular?.SelectMany(f => new[] { f, SearchQuery.OtherSpelling(f) }).Select(f => SearchQuery.Compare(f, l.IgnoreCase, accents)).ToHashSet() ?? [];   // (aß, in Switzerland ass)

        // the stems with their endings; a noun also with umlaut (Haus → Häuser, Vater → Väter)
        var stems = new List<(string Stem, string[] Endings)>();
        if (isVerb) stems.Add((stem, VerbEndings));
        else if (irregular is null)   // sein, tun: all their forms are in the table (seine is not a form of sein)
        {
            var endings = lowerStart && !l.IgnoreCase ? AdjectiveEndings : NounEndings.Concat(AdjectiveEndings).Distinct().ToArray();
            stems.Add((stem, endings));
            if (Umlauted(stem, accents) is { } umlaut) stems.Add((umlaut, NounEndings));
        }
        bool WithEnding(string tok, string s, string[] endings, int from)
        {
            if (tok.Length < from + s.Length || string.CompareOrdinal(tok, from, s, 0, s.Length) != 0) return false;
            var rest = tok.Length - from - s.Length;
            foreach (var e in endings) if (e.Length == rest && tok.EndsWith(e, StringComparison.Ordinal)) return true;
            return false;
        }
        return tok => tok == pattern || forms.Contains(tok)
            || stems.Any(s => WithEnding(tok, s.Stem, s.Endings, 0))
            || (isVerb && tok.StartsWith("ge", StringComparison.Ordinal) && WithEnding(tok, stem, ParticipleEndings, 2));   // gesagt, geliebte, gegebenen
    }

    /// <summary>The stem with its last a, o, u (or au) as umlaut, as German plurals have it; null when there is none or umlauts do not count.</summary>
    static string? Umlauted(string stem, bool accents)
    {
        if (!accents) return null;   // without umlauts Haus and Häus are the same anyway
        var end = stem.Length;
        if (end > 4 && (stem.EndsWith("er", StringComparison.Ordinal) || stem.EndsWith("el", StringComparison.Ordinal) || stem.EndsWith("en", StringComparison.Ordinal))) end -= 2;   // Vater → Väter, Apfel → Äpfel
        for (var i = end - 1; i >= 0; i--)
        {
            var c = stem[i];
            var u = c switch { 'a' => 'ä', 'o' => 'ö', 'u' => 'ü', 'A' => 'Ä', 'O' => 'Ö', 'U' => 'Ü', _ => '\0' };
            if (u == '\0') { if ("eiyäöüEIÄÖÜ".Contains(c)) return null; continue; }
            if (c is 'u' && i > 0 && stem[i - 1] is 'a' or 'A') return stem[..(i - 1)] + (stem[i - 1] == 'A' ? 'Ä' : 'ä') + stem[i..];   // Haus → Häus(er)
            if (c is 'u' && i > 0 && stem[i - 1] is 'e' or 'E') return null;   // Heu, Freund: no umlaut
            return stem[..i] + u + stem[(i + 1)..];
        }
        return null;
    }

    static IReadOnlyList<(int Start, int Len)> Merge(List<(int, int)> spans)
    {
        if (spans.Count == 0) return [];
        var sorted = spans.OrderBy(s => s.Item1).ThenByDescending(s => s.Item2).ToList();
        var merged = new List<(int, int)> { sorted[0] };
        foreach (var (s, l) in sorted.Skip(1))
        {
            var (ps, pl) = merged[^1];
            if (s < ps + pl) merged[^1] = (ps, Math.Max(pl, s + l - ps));
            else merged.Add((s, l));
        }
        return merged;
    }
}
