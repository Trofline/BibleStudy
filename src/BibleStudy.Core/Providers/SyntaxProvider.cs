using System.Text.RegularExpressions;
using System.Xml.Linq;
using BibleStudy.Core.Storage;

namespace BibleStudy.Core.Providers;

/// <summary>A word of the original text with its grammar (MACULA: lemma, gloss, part of speech, tense, case …).</summary>
public sealed record SyntaxWord(string Text, string Lemma, string Strong, string Gloss, string Translit, string PartOfSpeech, bool Hebrew, IReadOnlyList<KeyValuePair<string, string>> Features, string? Role);

/// <summary>One line of the clause outline: depth, role in the clause (s, v, o …), the original words and their glosses.</summary>
public sealed record SyntaxLine(int Depth, string Kind, string? Role, string Text, string Gloss);

/// <summary>One word of the Greek New Testament with the grammar fields that can be searched.</summary>
/// <param name="Id">The word's own id in MACULA (without the leading letter), which <paramref name="Refers"/> and <paramref name="Subject"/> point to.</param>
/// <param name="Domains">Meaning fields, separated by spaces: Louw-Nida domain and subdomain for Greek ("033006"), SDBH lexical domains for Hebrew ("002001002008").</param>
/// <param name="Refers">For a pronoun: the id of the word it stands for ("he" → Jesus).</param>
/// <param name="Subject">For a verb: the id of the word that is its subject, also when the subject is not written out.</param>
/// <param name="Lxx">Hebrew only: the Strong number of the Greek word the Septuagint uses for it (G26).</param>
public sealed record GrammarWord(string Book, int Chapter, int Verse, string Text, string Lemma, string Strong, string Gloss, string Class,
    string? Tense, string? Voice, string? Mood, string? Person, string? Number, string? Gender, string? Case, string? Role = null, int Clause = 0,
    string? Id = null, string? Domains = null, string? Refers = null, string? Subject = null, string? Lxx = null);

/// <summary>Which grammar a word must have; empty fields do not matter.</summary>
public sealed record GrammarQuery(string? Class = null, string? Tense = null, string? Voice = null, string? Mood = null, string? Person = null,
    string? Number = null, string? Gender = null, string? Case = null, string? Word = null)
{
    public bool Matches(GrammarWord w) =>
        (Class is null || w.Class == Class) && (Tense is null || w.Tense == Tense) && (Voice is null || w.Voice == Voice) && (Mood is null || w.Mood == Mood)
        && (Person is null || w.Person == Person) && (Number is null || w.Number == Number) && (Gender is null || w.Gender == Gender) && (Case is null || w.Case == Case)
        && (string.IsNullOrWhiteSpace(Word) || w.Strong.Equals(Word.Trim(), StringComparison.OrdinalIgnoreCase) || Fold(w.Lemma) == Fold(Word));

    static string Fold(string s)
    {
        var d = s.Unaccented();
        return new string(d.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();
    }
}

public sealed record SyntaxVerse(IReadOnlyList<SyntaxWord> Words, IReadOnlyList<SyntaxLine> Outline);

/// <summary>
/// Syntax trees of the New Testament (MACULA Greek, Nestle 1904) and the Old Testament (MACULA Hebrew, WLC) from the Clear Bible
/// project (https://github.com/Clear-Bible, CC BY 4.0). Downloaded per book (Greek) or chapter (Hebrew) on first use and cached.
/// </summary>
public sealed class SyntaxProvider(HttpClient http, string cacheDir)
{
    public static string Attribution => L("Syntax und Morphologie: MACULA Greek / Hebrew © Biblica, Clear Bible, CC BY 4.0 (github.com/Clear-Bible)");

    const string GreekBase = "https://raw.githubusercontent.com/Clear-Bible/macula-greek/main/Nestle1904/lowfat/";
    const string HebrewBase = "https://raw.githubusercontent.com/Clear-Bible/macula-hebrew/main/WLC/lowfat/";

    static readonly string[] GreekBooks =
    [
        "MAT:01-matthew", "MRK:02-mark", "LUK:03-luke", "JHN:04-john", "ACT:05-acts", "ROM:06-romans", "1CO:07-1corinthians", "2CO:08-2corinthians",
        "GAL:09-galatians", "EPH:10-ephesians", "PHP:11-philippians", "COL:12-colossians", "1TH:13-1thessalonians", "2TH:14-2thessalonians",
        "1TI:15-1timothy", "2TI:16-2timothy", "TIT:17-titus", "PHM:18-philemon", "HEB:19-hebrews", "JAS:20-james", "1PE:21-1peter", "2PE:22-2peter",
        "1JN:23-1john", "2JN:24-2john", "3JN:25-3john", "JUD:26-jude", "REV:27-revelation",
    ];

    static readonly string[] HebrewBooks =
    [
        "GEN:01-Gen", "EXO:02-Exo", "LEV:03-Lev", "NUM:04-Num", "DEU:05-Deu", "JOS:06-Jos", "JDG:07-Jdg", "RUT:08-Rut", "1SA:09-1Sa", "2SA:10-2Sa",
        "1KI:11-1Ki", "2KI:12-2Ki", "1CH:13-1Ch", "2CH:14-2Ch", "EZR:15-Ezr", "NEH:16-Neh", "EST:17-Est", "JOB:18-Job", "PSA:19-Psa", "PRO:20-Pro",
        "ECC:21-Ecc", "SNG:22-Sng", "ISA:23-Isa", "JER:24-Jer", "LAM:25-Lam", "EZK:26-Ezk", "DAN:27-Dan", "HOS:28-HOS", "JOL:29-Jol", "AMO:30-Amo",
        "OBA:31-Oba", "JON:32-Jon", "MIC:33-Mic", "NAM:34-Nam", "HAB:35-Hab", "ZEP:36-Zep", "HAG:37-Hag", "ZEC:38-Zec", "MAL:39-Mal",
    ];

    static string? Find(string[] table, string book) =>
        table.FirstOrDefault(x => x.StartsWith(book + ":", StringComparison.Ordinal))?[(book.Length + 1)..];

    public static bool IsAvailable(string book) => Find(GreekBooks, book) is not null || Find(HebrewBooks, book) is not null;

    /// <summary>A MACULA file from the cache, or downloaded once and kept there.</summary>
    async Task<string> XmlAsync(string file, string url, CancellationToken ct)
    {
        var path = Path.Combine(cacheDir, "macula", file);
        if (File.Exists(path)) return await File.ReadAllTextAsync(path, ct);
        var xml = await http.GetStringAsync(url, ct);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await SafeFile.WriteAllTextAsync(path, xml);
        return xml;
    }

    /// <summary>Fetches all books of the Greek New Testament that are not here yet, without reading them (that takes time and memory and is only needed by the search).</summary>
    public Task DownloadGreekAsync(IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default) =>
        DownloadFilesAsync(GreekBooks.Select(b => b.Split(':')[1] + ".xml").ToList(), GreekBase, 4, progress, ct);

    /// <summary>The same for the 929 chapters of the Hebrew Old Testament.</summary>
    public Task DownloadHebrewAsync(IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default) =>
        DownloadFilesAsync(HebrewChapters.SelectMany(b => Enumerable.Range(1, b.Chapters).Select(c => $"{Find(HebrewBooks, b.Id)}-{c:D3}-lowfat.xml")).ToList(), HebrewBase, 8, progress, ct);

    async Task DownloadFilesAsync(List<string> files, string from, int atOnce, IProgress<(int Done, int Total)>? progress, CancellationToken ct)
    {
        var done = 0;
        await Parallel.ForEachAsync(files, new ParallelOptions { MaxDegreeOfParallelism = atOnce, CancellationToken = ct }, async (file, c) =>
        {
            var path = Path.Combine(cacheDir, "macula", file);
            try { if (!File.Exists(path)) await SafeFile.WriteAllBytesAsync(path, await http.GetByteArrayAsync(from + file, c)); }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { }   // a chapter the source does not have
            progress?.Report((Interlocked.Increment(ref done), files.Count));
        });
    }

    public async Task<SyntaxVerse?> GetVerseAsync(string book, int chapter, int verse, CancellationToken ct = default)
    {
        string url, file;
        if (Find(GreekBooks, book) is { } g) { file = g + ".xml"; url = GreekBase + file; }
        else if (Find(HebrewBooks, book) is { } h) { file = $"{h}-{chapter:D3}-lowfat.xml"; url = HebrewBase + file; }
        else return null;

        var xml = await XmlAsync(file, url, ct);
        return await Task.Run(() => Parse(xml, chapter, verse), ct);
    }

    /// <summary>All words of the Greek New Testament with their grammar (downloads the 27 books once, then reads them from the cache).</summary>
    public async Task<List<GrammarWord>> LoadGreekWordsAsync(IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var all = new List<GrammarWord>(145_000);
        for (var i = 0; i < GreekBooks.Length; i++)
        {
            progress?.Report((i, GreekBooks.Length));
            var parts = GreekBooks[i].Split(':');
            var file = parts[1] + ".xml";
            var xml = await XmlAsync(file, GreekBase + file, ct);
            var book = parts[0];
            all.AddRange(await Task.Run(() => ParseWords(xml, book), ct));
        }
        progress?.Report((GreekBooks.Length, GreekBooks.Length));
        return all;
    }

    /// <summary>
    /// The words of one MACULA file. For Hebrew the fields are used like this: Tense = verb form (qatal, yiqtol, wayyiqtol, imperative, participle active …),
    /// Voice = stem (qal, niphal, piel …), Case = state (absolute, construct).
    /// </summary>
    public static List<GrammarWord> ParseWords(string xml, string book, bool hebrew = false)
    {
        var result = new List<GrammarWord>();
        var clauseIds = new Dictionary<XElement, int>();
        foreach (var w in XDocument.Parse(xml).Descendants("w"))
        {
            if (w.Attribute("ref")?.Value is not { } r || RefPattern.Match(r) is not { Success: true } m) continue;
            var cls = (string?)w.Attribute("class") ?? "";
            result.Add(new GrammarWord(book, int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), w.Value.Trim(), (string?)w.Attribute("lemma") ?? "", Strong(w, hebrew),
                Gloss(w, hebrew), cls,
                hebrew ? (cls == "verb" ? (string?)w.Attribute("type") : null) : (string?)w.Attribute("tense"),
                hebrew ? (string?)w.Attribute("stem") : (string?)w.Attribute("voice"),
                hebrew ? null : (string?)w.Attribute("mood"),
                (string?)w.Attribute("person"), (string?)w.Attribute("number"), (string?)w.Attribute("gender"),
                hebrew ? (string?)w.Attribute("state") : (string?)w.Attribute("case"),
                RoleOf(w), ClauseOf(w, clauseIds),
                IdOf((string?)w.Attribute(XNamespace.Xml + "id")),
                Blank(hebrew ? (string?)w.Attribute("lexdomain") : (string?)w.Attribute("domain")),
                IdOf((string?)w.Attribute("referent") ?? (string?)w.Attribute("participantref")),
                IdOf((string?)w.Attribute("subjref")),
                hebrew && (string?)w.Attribute("greekstrong") is { Length: > 0 } gs && int.TryParse(gs, out var gn) ? "G" + gn : null));
        }
        return result;
    }

    static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Ids as the references write them: "n43001001017" and "o010010010012" lose their letter, "010010050021" stays. Several ids ("they"): separated by spaces.</summary>
    static string? IdOf(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        return string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => char.IsLetter(x[0]) ? x[1..] : x));
    }

    /// <summary>The words of one chapter with their grammar (Greek: the book file is read, Hebrew: the chapter file); empty when there is no data for the book.</summary>
    public async Task<List<GrammarWord>> LoadChapterWordsAsync(string book, int chapter, CancellationToken ct = default)
    {
        bool hebrew;
        string file, url;
        if (Find(GreekBooks, book) is { } g) { hebrew = false; file = g + ".xml"; url = GreekBase + file; }
        else if (Find(HebrewBooks, book) is { } h) { hebrew = true; file = $"{h}-{chapter:D3}-lowfat.xml"; url = HebrewBase + file; }
        else return [];
        var xml = await XmlAsync(file, url, ct);
        return await Task.Run(() => ParseWords(xml, book, hebrew).Where(w => w.Chapter == chapter).ToList(), ct);
    }

    /// <summary>The sentences of one chapter as drawn in the sentence diagram; empty when there is no syntax data for the book.</summary>
    public async Task<List<Diagram.DSentence>> GetSentencesAsync(string book, int chapter, CancellationToken ct = default)
    {
        string file, url;
        if (Find(GreekBooks, book) is { } g) { file = g + ".xml"; url = GreekBase + file; }
        else if (Find(HebrewBooks, book) is { } h) { file = $"{h}-{chapter:D3}-lowfat.xml"; url = HebrewBase + file; }
        else return [];
        var xml = await XmlAsync(file, url, ct);
        return await Task.Run(() => Diagram.SentenceModel.ParseChapter(xml, chapter), ct);
    }

    /// <summary>Hebrew chapter counts as MACULA (Leningrad Codex numbering) has them; a chapter that does not exist is skipped.</summary>
    static readonly (string Id, int Chapters)[] HebrewChapters =
    [
        ("GEN", 50), ("EXO", 40), ("LEV", 27), ("NUM", 36), ("DEU", 34), ("JOS", 24), ("JDG", 21), ("RUT", 4), ("1SA", 31), ("2SA", 24), ("1KI", 22), ("2KI", 25),
        ("1CH", 29), ("2CH", 36), ("EZR", 10), ("NEH", 13), ("EST", 10), ("JOB", 42), ("PSA", 150), ("PRO", 31), ("ECC", 12), ("SNG", 8), ("ISA", 66), ("JER", 52),
        ("LAM", 5), ("EZK", 48), ("DAN", 12), ("HOS", 14), ("JOL", 4), ("AMO", 9), ("OBA", 1), ("JON", 4), ("MIC", 7), ("NAM", 3), ("HAB", 3), ("ZEP", 3),
        ("HAG", 2), ("ZEC", 14), ("MAL", 3),
    ];

    /// <summary>All words of the Hebrew Old Testament with their grammar (about 930 chapter files, downloaded once and then read from the cache).</summary>
    public async Task<List<GrammarWord>> LoadHebrewWordsAsync(IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var jobs = HebrewChapters.SelectMany(b => Enumerable.Range(1, b.Chapters).Select(c => (b.Id, Chapter: c))).ToList();
        var parts = new List<GrammarWord>?[jobs.Count];
        var done = 0;
        using var gate = new SemaphoreSlim(8);
        await Task.WhenAll(jobs.Select(async (job, i) =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var name = Find(HebrewBooks, job.Id)!;
                var file = $"{name}-{job.Chapter:D3}-lowfat.xml";
                string xml;
                // only "not there" means the chapter does not exist; no network or a server error must not leave a silently incomplete search
                try { xml = await XmlAsync(file, HebrewBase + file, ct); }
                catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { return; }
                parts[i] = await Task.Run(() => ParseWords(xml, job.Id, true), ct);
            }
            finally { gate.Release(); progress?.Report((Interlocked.Increment(ref done), jobs.Count)); }
        }));

        // clause numbers are only unique inside one file: shift them so they are unique inside the book
        var all = new List<GrammarWord>(300_000);
        var offset = 0; string? current = null;
        foreach (var part in parts)
        {
            if (part is null || part.Count == 0) continue;
            if (part[0].Book != current) { current = part[0].Book; offset = 0; }
            var max = 0;
            foreach (var w in part)
            {
                max = Math.Max(max, w.Clause);
                all.Add(w.Clause > 0 ? w with { Clause = w.Clause + offset } : w);
            }
            offset += max;
        }
        return all;
    }

    /// <summary>The syntactic role (s subject, o object, io indirect object, v verb, p predicate, adv adverbial …) of the word or of the closest phrase around it.</summary>
    static string? RoleOf(XElement w) => w.AncestorsAndSelf().Select(e => (string?)e.Attribute("role")).FirstOrDefault(r => !string.IsNullOrEmpty(r));

    /// <summary>A number for the closest clause around the word (unique within one book), 0 when there is none.</summary>
    static int ClauseOf(XElement w, Dictionary<XElement, int> ids)
    {
        var clause = w.Ancestors("wg").FirstOrDefault(e => (string?)e.Attribute("class") == "cl");
        if (clause is null) return 0;
        if (!ids.TryGetValue(clause, out var id)) ids[clause] = id = ids.Count + 1;
        return id;
    }

    static readonly Regex RefPattern = new(@"(\d+):(\d+)!\d+$", RegexOptions.Compiled);

    static bool InVerse(XElement w, int chapter, int verse) =>
        w.Attribute("ref")?.Value is { } r && RefPattern.Match(r) is { Success: true } m && int.Parse(m.Groups[1].Value) == chapter && int.Parse(m.Groups[2].Value) == verse;

    static readonly string[] FeatureNames = ["tense", "voice", "mood", "person", "number", "gender", "case", "degree", "stem", "type", "state"];

    public static SyntaxVerse Parse(string xml, int chapter, int verse)
    {
        var doc = XDocument.Parse(xml);
        var words = new List<SyntaxWord>();
        var lines = new List<SyntaxLine>();

        foreach (var w in doc.Descendants("w").Where(x => InVerse(x, chapter, verse)))
        {
            var hebrew = (string?)w.Attribute("lang") == "H";
            var strong = Strong(w, hebrew);
            var features = FeatureNames.Select(n => (n, v: (string?)w.Attribute(n))).Where(f => !string.IsNullOrEmpty(f.v)).Select(f => new KeyValuePair<string, string>(f.n, f.v!)).ToList();
            words.Add(new SyntaxWord(w.Value.Trim(), (string?)w.Attribute("lemma") ?? "", strong, Gloss(w, hebrew), (string?)w.Attribute("transliteration") ?? "",
                (string?)w.Attribute("class") ?? (string?)w.Attribute("pos") ?? "", hebrew, features, (string?)w.Attribute("role")));
        }

        // outline: sentences that contain words of the verse, clauses nested, phrases collapsed into one line
        foreach (var sentence in doc.Descendants("sentence").Where(s => s.Descendants("w").Any(w => InVerse(w, chapter, verse))))
            Walk(sentence, 0);

        void Walk(XElement node, int depth)
        {
            foreach (var child in node.Elements())
            {
                if (child.Name == "w")
                {
                    if (InVerse(child, chapter, verse) && (string?)child.Attribute("role") is { } wordRole)
                        lines.Add(new SyntaxLine(depth, "word", wordRole, child.Value.Trim(), Gloss(child, (string?)child.Attribute("lang") == "H")));
                    continue;
                }
                if (child.Name != "wg") continue;
                var inside = child.Descendants("w").Where(w => InVerse(w, chapter, verse)).ToList();
                if (inside.Count == 0) continue;
                var cls = (string?)child.Attribute("class");
                var role = (string?)child.Attribute("role");
                var hasClause = child.Elements("wg").Any(c => (string?)c.Attribute("class") == "cl" || c.Descendants("wg").Any(d => (string?)d.Attribute("class") == "cl"));
                if (cls is null) { Walk(child, depth); continue; }   // grouping without a class: transparent
                var text = string.Join(" ", inside.Select(w => w.Value.Trim()));
                var gloss = string.Join(" ", inside.Select(w => Gloss(w, (string?)w.Attribute("lang") == "H")));
                if (cls == "cl") { lines.Add(new SyntaxLine(depth, "clause", role, text, gloss)); Walk(child, depth + 1); }
                else if (hasClause) { lines.Add(new SyntaxLine(depth, "phrase", role, "", "")); Walk(child, depth + 1); }
                else lines.Add(new SyntaxLine(depth, "phrase", role, text, gloss));
            }
        }
        return new SyntaxVerse(words, lines);
    }

    static string Strong(XElement w, bool hebrew)
    {
        if (hebrew) return (string?)w.Attribute("strongnumberx") is { Length: > 0 } sx && Regex.Match(sx, @"^\d+") is { Success: true } m ? "H" + int.Parse(m.Value) : "";
        return (string?)w.Attribute("strong") is { Length: > 0 } s && int.TryParse(s, out var n) ? "G" + n : "";
    }

    static string Gloss(XElement w, bool hebrew) =>
        ((string?)w.Attribute("gloss") ?? (string?)w.Attribute("english") ?? "").Replace('.', ' ').Trim();
}
