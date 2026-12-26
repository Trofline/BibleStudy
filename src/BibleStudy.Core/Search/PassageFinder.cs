using System.Globalization;
using System.Text.RegularExpressions;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search.Meaning;

namespace BibleStudy.Core.Search;

/// <summary>A verse that fits what was typed, and the words in it that made it fit.</summary>
public sealed record FoundVerse(VerseRef Ref, string Text, IReadOnlyList<(int Start, int Len)> Spans, float Score);

/// <summary>What was found, and what the typed words were taken for when they were misspelt (null: nothing was).</summary>
public sealed record FoundPassages(IReadOnlyList<FoundVerse> Verses, string? Corrected)
{
    /// <summary>Only what is close: nothing when even the best verse has hardly anything to do with the question ("best pizza in town"), and none that falls far behind the best.</summary>
    public IEnumerable<FoundVerse> Close(bool withMeaning) =>
        Verses.Count == 0 || Verses[0].Score < (withMeaning ? 0.7f : 0.45f) ? [] : Verses.TakeWhile(v => v.Score >= Verses[0].Score * 0.55f);
}

/// <summary>
/// Finds the passage somebody has in mind but cannot quote: "the verse with the good shepherd", half a sentence from another translation, a word
/// spelt as it sounds. Three things are weighed together: which verses have (nearly) these words, what passages are called
/// (<see cref="KnownPassages"/>), and, when its file is there, which verses mean the same (<see cref="MeaningSearch"/>).
/// Made once for a translation; asking it takes a few dozen milliseconds.
/// </summary>
public sealed partial class PassageFinder
{
    readonly IReadOnlyList<CorpusVerse> _corpus;
    readonly string _language;
    readonly string[] _sounds, _stems;
    readonly int[] _wordCount;                                            // of each known word: in how many verses
    readonly Dictionary<string, int> _bySound = new(StringComparer.Ordinal);
    readonly Dictionary<string, List<int>> _byStem = new(StringComparer.Ordinal);
    readonly string[] _spelling;                                          // of each known word: as the text writes it most often
    readonly HashSet<string> _spelt;                                      // every spelling of the text, folded
    readonly int[][] _verses;                                             // of each known word: the verses with it
    readonly int[][] _words;                                              // of each verse: its words
    readonly List<Title> _titles = [];
    readonly Dictionary<string, Dictionary<string, int>> _titleWords = [];  // language → sound or stem → number of titles with it

    sealed record Title(string Language, string[] Sounds, string[] Stems, int Passage);
    readonly List<int[]> _passageVerses = [];

    /// <param name="english">Which verse of this translation a verse counted as in the KJV is, where they differ (from <see cref="MeaningSearch.English"/>); null: they are taken as they are.</param>
    public PassageFinder(IReadOnlyList<CorpusVerse> corpus, string? language, IReadOnlyDictionary<VerseRef, VerseRef>? english = null)
    {
        _corpus = corpus; _language = SearchEngine.Lang(language);
        var sounds = new List<string>(); var spelling = new List<Dictionary<string, int>>(); var verses = new List<List<int>>();
        var known = new Dictionary<string, int>(StringComparer.Ordinal);   // a spelling is worked out only once
        _words = new int[corpus.Count][];
        for (var v = 0; v < corpus.Count; v++)
        {
            var c = corpus[v];
            var ids = _words[v] = new int[c.Words.Length];
            for (var w = 0; w < ids.Length; w++)
            {
                var spelt = c.Word(w, true);
                if (!known.TryGetValue(spelt, out var id))
                {
                    var sound = WordKeys.Sound(spelt, _language);
                    if (!_bySound.TryGetValue(sound, out id)) { _bySound[sound] = id = sounds.Count; sounds.Add(sound); spelling.Add([]); verses.Add([]); }
                    known[spelt] = id;
                }
                ids[w] = id;
                var written = c.Text.Substring(c.Words[w].Start, c.Words[w].Len);
                spelling[id][written] = spelling[id].GetValueOrDefault(written) + 1;
                if (verses[id].Count == 0 || verses[id][^1] != v) verses[id].Add(v);
            }
        }
        _sounds = [.. sounds]; _spelling = [.. spelling.Select(l => l.MaxBy(x => x.Value).Key)]; _spelt = [.. known.Keys]; _verses = [.. verses.Select(l => l.ToArray())];
        _wordCount = [.. _verses.Select(l => l.Length)];
        _stems = [.. _sounds.Select(s => WordKeys.Stem(s, _language))];
        for (var i = 0; i < _stems.Length; i++) { if (!_byStem.TryGetValue(_stems[i], out var l)) _byStem[_stems[i]] = l = []; l.Add(i); }

        var chapters = new Dictionary<(string, int), List<int>>();
        for (var v = 0; v < corpus.Count; v++) { var key = (corpus[v].Ref.Book, corpus[v].Ref.Chapter); if (!chapters.TryGetValue(key, out var l)) chapters[key] = l = []; l.Add(v); }
        var at = new Dictionary<VerseRef, int>(corpus.Count);
        for (var v = 0; v < corpus.Count; v++) at.TryAdd(corpus[v].Ref, v);
        // the Greek way of counting the psalms joins the 9th and the 10th: most are one lower
        var greek = english is null && chapters.TryGetValue(("PSA", 9), out var ninth) && ninth.Count > 30;
        foreach (var p in KnownPassages.All)
        {
            var inside = new List<int>();
            foreach (var r in p.Ranges)
            {
                if (english is not null)
                {
                    for (var n = r.From; n <= Math.Min(r.To, 200); n++) if (english.TryGetValue(new(r.Book, r.Chapter, n), out var own) && at.TryGetValue(own, out var v)) inside.Add(v); else if (r.To == int.MaxValue) break;
                }
                else if (chapters.TryGetValue((r.Book, greek && r.Book == "PSA" && r.Chapter is > 10 and < 148 ? r.Chapter - 1 : r.Chapter), out var all)) inside.AddRange(all.Where(v => corpus[v].Ref.Verse >= r.From && corpus[v].Ref.Verse <= r.To));
            }
            if (inside.Count == 0) continue;
            _passageVerses.Add([.. inside.Distinct()]);
            foreach (var (lang, name) in p.Names)
            {
                var words = TextWords(name).Select(w => WordKeys.Sound(w, lang)).Where(w => !IsFrame(w, lang)).ToArray();
                if (words.Length == 0) continue;
                var stems = words.Select(w => WordKeys.Stem(w, lang)).ToArray();
                _titles.Add(new(lang, words, stems, _passageVerses.Count - 1));
                if (!_titleWords.TryGetValue(lang, out var count)) _titleWords[lang] = count = new(StringComparer.Ordinal);
                foreach (var s in stems.Concat(words).Distinct()) count[s] = count.GetValueOrDefault(s) + 1;
            }
        }
    }

    // ---- the question ---------------------------------------------------------------------------------------------------------------

    /// <summary>Words that only wrap the question ("where does it say …", "the verse about …"), and the little words of the language.</summary>
    static readonly Dictionary<string, HashSet<string>> Frames = new()
    {
        ["de"] = Set("de", "vers verse bibelvers bibelstelle bibelstellen stelle stellen bibel kapitel geschichte steht stehen stand wo was wie wer wann welche welcher welches sagt sagte sagen gesagt spruch spruche text thema gab gibt "
            + "der die das des dem den ein eine einen einem einer eines und oder aber als auch am an auf aus bei bis da dass denn dir dich du durch er es euch fur hat habe haben ich ihm ihn ihr ihre im in ins ist ja man mein meine mich mir mit nach nicht noch nur ob "
            + "seid sein seine seinen seiner sich sie sind so uber um uns unser unsere vom von vor war waren wenn werden wir wird wurde zu zum zur gegen jemand jemandem jemanden etwas irgendwas irgendwo mal nochmal bitte suche finde finden kann konnen konnte soll will wollte"),
        ["en"] = Set("en", "verse verses scripture bible passage passages chapter story where what which who when how does do did say says said saying talk talks talking tell tells about find quote text topic list guy "
            + "the a an and or but as at by for from had has have he her him his i if in into is it its me my not of off on one our out she so than that their them then there they this those to up us was we were will with you your are be been am can could should would someone something somewhere please"),
        ["es"] = Set("es", "versiculo versiculos biblia pasaje capitulo historia donde que quien cuando como dice dicen habla sobre texto tema el la los las un una unos unas y o pero a al de del en con por para se su sus mi me te tu lo le les es son era no"),
        ["fr"] = Set("fr", "verset versets bible passage chapitre histoire ou que qui quand comment dit disent parle sur texte sujet le la les l un une des du de d et ou mais a au aux en dans avec par pour se s son sa ses mon ma mes me m te t tu il elle est sont c ce ne n pas je j"),
        ["ru"] = Set("ru", "стих стихи библия библии место глава история где что кто когда как говорит говорится сказано про о об текст тема и или но а в во на с со к ко по из за от до не ни же бы он она они я мы вы это тот"),
    };
    static HashSet<string> Set(string language, string words) => [.. words.Split(' ').Select(w => WordKeys.Sound(w, language))];
    static bool IsFrame(string sound, string language) => Frames.TryGetValue(language, out var set) && set.Contains(sound);

    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}\p{M}]*")] private static partial Regex WordRx();
    static IEnumerable<string> TextWords(string text) => WordRx().Matches(SearchQuery.Composed(text)).Select(m => m.Value);

    /// <summary>True for plain words, without the signs and commands of the search: only these may mean something else than they say.</summary>
    public static bool IsPlain(string text) => text.Any(char.IsLetter) && !SearchQuery.HasNoSpaces(text)
        && text.All(c => char.IsLetterOrDigit(c) || char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c is ',' or '.' or '!' or '?' or '\'' or '’' or '…' or '-')
        && !text.TrimStart().StartsWith('-') && !text.Contains(" -") && !text.TrimEnd('?', ' ').Contains('?')
        && !text.Split(' ').Any(w => SearchQuery.IsStrongId(w) || w is "AND" or "OR" or "ODER" or "NOT" or "ANDNOT" or "NEAR" or "WITHIN" or "BEFORE" or "AFTER")
        && SearchQuery.Parse(text, out _) is WordNode or PhraseNode or AndNode;

    /// <summary>True when the text has at least two words that say something, the wrapping ("the verse about …") aside.</summary>
    public static bool SaysMoreThanAWord(string text)
    {
        var words = TextWords(text).ToList();
        return words.Count > 1 && Frames.Keys.All(l => words.Count(w => !IsFrame(WordKeys.Sound(w, l), l)) > 1);
    }

    /// <summary>One word of the question: what it may be in the text (known word → how surely), and how much it says.</summary>
    sealed record Asked(string Typed, string Sound, string Stem, Dictionary<int, float> Words, float Weight, string? Meant);

    Asked Understand(string typed, Func<string, bool>? isWord)
    {
        var sound = WordKeys.Sound(typed, _language); var stem = WordKeys.Stem(sound, _language);
        var words = new Dictionary<int, float>();
        void Take(int id, float sure) { if (words.GetValueOrDefault(id) < sure) words[id] = sure; }
        string? meant = null;
        if (_bySound.TryGetValue(sound, out var same))
        {
            Take(same, 1);
            if (!_spelt.Contains(SearchQuery.Fold(SearchQuery.Composed(typed), true))) meant = _spelling[same];   // sounds like it, is written otherwise: babilon
        }
        if (stem.Length >= 3 && _byStem.TryGetValue(stem, out var family)) 
            foreach (var id in family) if (IsFrame(sound, _language) || !IsFrame(_sounds[id], _language)) Take(id, 0.85f);   // Wasser without its ending looks like was
        if (words.Count == 0 && WordKeys.Slips(sound.Length) is > 0 and var slips)
        {
            // nothing in this translation is written like it: the nearest words, the common ones first. A proper word that merely does not occur is only a weak hint
            var near = new List<(int Id, int Distance)>();
            for (var i = 0; i < _sounds.Length; i++) if (WordKeys.Distance(sound, _sounds[i], slips) is var d && d <= slips) near.Add((i, d));
            if (near.Count > 0)
            {
                var proper = isWord?.Invoke(typed) == true || IsFrame(sound, _language) || _titleWords.TryGetValue(_language, out var named) && (named.ContainsKey(sound) || named.ContainsKey(stem));
                var best = near.Min(n => n.Distance);
                var chosen = near.Where(n => n.Distance == best).OrderByDescending(n => _sounds[n.Id][0] == sound[0]).ThenByDescending(n => _wordCount[n.Id]).Take(4).ToList();
                foreach (var (id, _) in chosen) Take(id, proper ? 0.3f : id == chosen[0].Id ? 0.9f : 0.6f);
                if (!proper)
                {
                    meant = _spelling[chosen[0].Id];
                    var root = _stems[chosen[0].Id];
                    if (root.Length >= 3) foreach (var id in _byStem[root]) Take(id, 0.8f);
                }
            }
        }
        // the beginning of a longer word, or a compound whose first half is in the text (Friedensstifter: Frieden)
        if (stem.Length >= 4) for (var i = 0; i < _sounds.Length; i++) if (_sounds[i].Length > stem.Length && _sounds[i].StartsWith(stem, StringComparison.Ordinal)) Take(i, 0.5f);
        if (words.Count == 0 && stem.Length >= 8) for (var i = 0; i < _stems.Length; i++) if (_stems[i].Length >= 5 && stem.StartsWith(_stems[i], StringComparison.Ordinal)) Take(i, 0.4f);
        var verses = words.Where(w => w.Value > 0.5f).Sum(w => _wordCount[w.Key]);
        var weight = MathF.Log(1 + _corpus.Count / (verses + 5f));
        return new(typed, sound, stem, words, IsFrame(sound, _language) ? weight * 0.15f : weight, meant);
    }

    /// <param name="Words">Weight of the words a verse shares with the question.</param>
    /// <param name="Titles">Weight of the names of passages.</param>
    /// <param name="Meaning">Weight of the likeness of meaning.</param>
    public sealed record Weights(float Words = 1, float Titles = 1, float Meaning = 1.5f);

    /// <summary>The verses that fit best, the best first; <paramref name="allowed"/>: only these.</summary>
    public FoundPassages Find(string question, int max, MeaningSearch? meaning = null, IReadOnlyDictionary<VerseRef, int>? rows = null, Func<VerseRef, bool>? allowed = null, Weights? weights = null)
    {
        weights ??= new();
        var typed = TextWords(question).Take(40).ToList();
        if (typed.Count == 0) return new([], null);
        var asked = typed.Select(w => Understand(w, meaning is null ? null : meaning.IsWord)).ToList();
        string? corrected = null;
        if (asked.Any(a => a.Meant is not null)) corrected = string.Join(" ", asked.Select(a => a.Meant ?? a.Typed));

        var score = new float[_corpus.Count];
        AddWords(asked, score, weights.Words);
        AddTitles(typed, asked, score, weights.Titles);
        if (meaning is not null && rows is not null) AddMeaning(question, corrected, meaning, rows, score, weights.Meaning);

        var order = Enumerable.Range(0, score.Length).Where(v => score[v] > 0 && (allowed is null || allowed(_corpus[v].Ref)));
        var best = new PriorityQueue<int, float>();
        foreach (var v in order) { best.Enqueue(v, score[v]); if (best.Count > Math.Max(400, max * 4)) best.Dequeue(); }
        var candidates = new List<int>();
        while (best.TryDequeue(out var v, out _)) candidates.Add(v);
        candidates.Reverse();

        // several verses of one passage say the same thing: each further one steps back a little, so that other passages are seen too
        var taken = new Dictionary<(string, int), int>(); var result = new List<FoundVerse>();
        var left = candidates.Select(v => (Verse: v, Score: score[v])).ToList();
        while (result.Count < max && left.Count > 0)
        {
            var (at, top) = (0, float.MinValue);
            for (var i = 0; i < left.Count; i++)
            {
                var r = _corpus[left[i].Verse].Ref;
                var s = left[i].Score * MathF.Pow(0.93f, taken.GetValueOrDefault((r.Book, r.Chapter)));
                if (s > top) (at, top) = (i, s);
            }
            var index = left[at].Verse; var c = _corpus[index]; left.RemoveAt(at);
            taken[(c.Ref.Book, c.Ref.Chapter)] = taken.GetValueOrDefault((c.Ref.Book, c.Ref.Chapter)) + 1;
            result.Add(new(c.Ref, c.Text, Spans(index), top));
        }
        return new(result, corrected);

        // the words that fit, for the eye; the little ones would only make the text restless
        IReadOnlyList<(int, int)> Spans(int verse) => [.. Enumerable.Range(0, _words[verse].Length)
            .Where(w => asked.Any(a => !IsFrame(a.Sound, _language) && a.Words.GetValueOrDefault(_words[verse][w]) >= 0.5f)).Select(w => _corpus[verse].Words[w])];
    }

    /// <summary>How much of the question stands in a verse, a little for its neighbours, more when the words follow each other as they were typed.</summary>
    void AddWords(List<Asked> asked, float[] score, float weight)
    {
        var total = asked.Sum(a => a.Weight);
        if (total <= 0) return;
        var here = new float[_corpus.Count]; var beside = new float[_corpus.Count];
        foreach (var group in asked.GroupBy(a => a.Sound))
        {
            var a = group.First(); var share = a.Weight * group.Count() / total;
            var match = new Dictionary<int, float>();
            foreach (var (id, sure) in a.Words) foreach (var v in _verses[id]) if (match.GetValueOrDefault(v) < sure) match[v] = sure;
            foreach (var (v, sure) in match)
            {
                here[v] += sure * share;
                foreach (var n in new[] { v - 1, v + 1 })
                    if (n >= 0 && n < _corpus.Count && _corpus[n].Ref.Chapter == _corpus[v].Ref.Chapter && !match.ContainsKey(n)) beside[n] += sure * share;
            }
        }
        for (var v = 0; v < score.Length; v++)
        {
            if (here[v] <= 0) continue;
            var sum = here[v] + 0.3f * Math.Min(beside[v], 1 - here[v]);
            if (asked.Count > 1 && here[v] > 0.25f) sum += 0.35f * InOrder(asked, _words[v], total);
            score[v] += weight * sum / (1 + 0.004f * _words[v].Length);
        }
    }

    /// <summary>The share of the question that follows itself in the verse: pairs of typed words with at most two others between them.</summary>
    static float InOrder(List<Asked> asked, int[] verse, float total)
    {
        var sum = 0f;
        for (var i = 1; i < asked.Count; i++)
        {
            var found = false;
            for (var w = 0; w < verse.Length && !found; w++)
            {
                if (asked[i].Words.GetValueOrDefault(verse[w]) < 0.5f) continue;
                for (var b = Math.Max(0, w - 3); b < w && !found; b++) found = asked[i - 1].Words.GetValueOrDefault(verse[b]) >= 0.5f;
            }
            if (found) sum += (asked[i].Weight + asked[i - 1].Weight) / 2;
        }
        return sum / total;
    }

    /// <summary>The names of passages: in all languages, since somebody may read an English Bible and think of "der verlorene Sohn".</summary>
    void AddTitles(List<string> typed, List<Asked> asked, float[] score, float weight)
    {
        var best = new Dictionary<int, float>();
        foreach (var (language, count) in _titleWords)
        {
            var words = typed.Select((w, i) => language == _language ? asked[i].Sound : WordKeys.Sound(w, language)).ToList();
            var asks = words.Where(w => !IsFrame(w, language)).Distinct().ToList();
            if (asks.Count == 0) continue;
            float Says(string stem) => MathF.Log(1 + _titles.Count / 5f / (count.GetValueOrDefault(stem) + 1f));
            var mine = new List<(string Sound, string Stem, float Weight)>();
            foreach (var w in asks)
            {
                var stem = WordKeys.Stem(w, language);
                if (!count.ContainsKey(stem) && !count.ContainsKey(w) && WordKeys.Slips(w.Length) is > 0 and var slips)
                {
                    var near = count.Keys.Select(k => (Key: k, D: WordKeys.Distance(w, k, slips))).Where(k => k.D <= slips).OrderBy(k => k.D).ThenByDescending(k => count[k.Key]).FirstOrDefault();
                    if (near.Key is not null) { mine.Add((near.Key, WordKeys.Stem(near.Key, language), Says(near.Key))); continue; }
                }
                mine.Add((w, stem, Says(stem)));
            }
            var total = mine.Sum(m => m.Weight);
            foreach (var t in _titles.Where(t => t.Language == language))
            {
                float hit = 0, all = 0;
                for (var i = 0; i < t.Stems.Length; i++) all += Says(t.Stems[i]);
                foreach (var m in mine) if (Array.IndexOf(t.Stems, m.Stem) >= 0 || Array.IndexOf(t.Sounds, m.Sound) >= 0) hit += m.Weight;
                if (hit <= 0) continue;
                // all of the question counts more than all of the name: "the giant" is enough for David and Goliath
                var fit = hit / total * (0.6f + 0.4f * Math.Min(1, hit / all));
                if (fit > best.GetValueOrDefault(t.Passage)) best[t.Passage] = fit;
            }
        }
        var add = new float[score.Length];
        foreach (var (passage, fit) in best)
        {
            if (fit < 0.3f) continue;
            var inside = _passageVerses[passage];
            for (var i = 0; i < inside.Length; i++)
                // the first of several passages is the best known one, and a story begins at its beginning
                add[inside[i]] = Math.Max(add[inside[i]], fit * fit * (1 - 0.1f * Math.Min(i, 20) / 20));
        }
        for (var v = 0; v < score.Length; v++) score[v] += weight * add[v];
    }

    void AddMeaning(string question, string? corrected, MeaningSearch meaning, IReadOnlyDictionary<VerseRef, int> rows, float[] score, float weight)
    {
        var like = meaning.Likeness(question);
        if (corrected is not null) { var other = meaning.Likeness(corrected); for (var i = 0; i < like.Length; i++) like[i] = Math.Max(like[i], other[i]); }
        for (var v = 0; v < score.Length; v++) if (rows.TryGetValue(_corpus[v].Ref, out var row)) score[v] += weight * Math.Max(0, like[row]);
    }
}
