using System.Text.Json;
using System.Text.RegularExpressions;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;
using BibleStudy.Core.Search.Meaning;

// Measures how often the search finds a half remembered passage, with the questions of queries.txt.
//   dotnet run -c Release --project tools/BibleStudy.SearchCheck -- <folder> <meaning-1.bsm> <language>=<translation> … [--held] [--all] [--show]
// The folder holds <translation>.json from https://bible.helloao.org/api/<translation>/complete.json.
// Without --held only the questions meant for tuning are counted, with it only the held back ones, with --all both; --show lists the misses.

if (args.Length < 3) { Console.Error.WriteLine("SearchCheck <folder> <meaning-1.bsm> de=deu_elbbk en=BSB … [--held|--all] [--show]"); return 1; }
var (show, held, all) = (args.Contains("--show"), args.Contains("--held"), args.Contains("--all"));
var meaning = new MeaningSearch(MeaningPack.Load(args[1]));
var questions = Questions().ToList();

foreach (var pair in args.Skip(2).Where(a => a.Contains('=')).Select(a => a.Split('=')))
{
    var corpus = Verses(Path.Combine(args[0], pair[1] + ".json"));
    var rows = meaning.Match(corpus.Select(c => c.Ref));
    var mine = questions.Where(q => q.Language == pair[0] && (all || q.Held == held)).ToList();
    Console.WriteLine($"\n{pair[1]}: {mine.Count} questions, {corpus.Count} verses");
    var text = corpus.ToDictionary(c => c.Ref, c => c.Text);
    Measure("words", q => [.. SearchEngine.Run(corpus, q, null, new SearchOptions(Language: pair[0])).Results.Take(10).Select(r => r.Ref)]);
    Measure("meaning", q => [.. meaning.Find(q, rows, 10).Select(h => h.Ref)]);

    var finder = new PassageFinder(corpus, pair[0], meaning.English(rows));
    Measure("finder", q => [.. finder.Find(q, 10, meaning, rows).Verses.Select(h => h.Ref)]);
    var alone = new PassageFinder(corpus, pair[0]);
    Measure("no file", q => [.. alone.Find(q, 10).Verses.Select(h => h.Ref)]);

    void Measure(string name, Func<string, List<VerseRef>> search)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew(); var slowest = 0L;
        var ranks = mine.Select(q => { var at = watch.ElapsedMilliseconds; var found = search(q.Text); slowest = Math.Max(slowest, watch.ElapsedMilliseconds - at); return (q, found, Rank: found.FindIndex(r => q.Fits(r, text[r]))); }).ToList();
        string Line(IEnumerable<int> r) { var l = r.ToList(); return $"first {l.Count(x => x == 0) * 100 / l.Count,3} %   in 3 {l.Count(x => x is >= 0 and < 3) * 100 / l.Count,3} %   in 10 {l.Count(x => x >= 0) * 100 / l.Count,3} %"; }
        Console.WriteLine($"  {name,-8} all    {Line(ranks.Select(r => r.Rank))}   ({watch.ElapsedMilliseconds / mine.Count} ms each, slowest {slowest} ms)");
        foreach (var kind in ranks.GroupBy(r => r.q.Kind)) Console.WriteLine($"           {kind.Key,-6} {Line(kind.Select(r => r.Rank))}   of {kind.Count()}");
        if (show) foreach (var (q, found, rank) in ranks.Where(r => r.Rank != 0)) Console.WriteLine($"      {(rank < 0 ? "–" : rank + 1),3}  {q.Text}  →  {string.Join(", ", found.Take(5).Select(r => $"{r.Book} {r.Chapter}:{r.Verse}"))}");
    }
}
return 0;

static IEnumerable<Question> Questions()
{
    var seen = new Dictionary<(string, string), int>();
    foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "queries.txt")).Where(l => l.Length > 0 && l[0] != '#'))
    {
        var f = line.Split('|'); var n = seen[(f[0], f[1])] = seen.GetValueOrDefault((f[0], f[1])) + 1;
        yield return new(f[0], f[1], f[2], f[3].Split(';', StringSplitOptions.TrimEntries), n % 2 == 0);
    }
}

static List<CorpusVerse> Verses(string path)
{
    var list = new List<CorpusVerse>();
    using var json = JsonDocument.Parse(File.ReadAllBytes(path));
    foreach (var book in json.RootElement.GetProperty("books").EnumerateArray())
        foreach (var chapter in book.GetProperty("chapters").EnumerateArray().Select(c => c.GetProperty("chapter")))
            foreach (var item in chapter.GetProperty("content").EnumerateArray().Where(i => i.GetProperty("type").GetString() == "verse"))
            {
                var parts = item.GetProperty("content").EnumerateArray().Select(p => p.ValueKind == JsonValueKind.String ? p.GetString() : p.TryGetProperty("text", out var t) ? t.GetString() : "");
                var text = Regex.Replace(string.Join(" ", parts), @"\s+", " ").Trim();
                if (text.Length > 0) list.Add(new(new(book.GetProperty("id").GetString()!, chapter.GetProperty("number").GetInt32(), item.GetProperty("number").GetInt32()), text));
            }
    return list;
}

/// <summary>A question and what counts as an answer: "JHN 10:1-18", "PSA 23", or *word*: a verse with this word.</summary>
sealed record Question(string Language, string Kind, string Text, string[] Answers, bool Held)
{
    public bool Fits(VerseRef r, string verse) => Answers.Any(a =>
    {
        if (a[0] == '*') return verse.Contains(a.Trim('*'), StringComparison.OrdinalIgnoreCase);
        var m = Regex.Match(a, @"^(\w{3}) (\d+)(?::(\d+)(?:-(\d+))?)?$");
        if (!m.Success) throw new FormatException(a);
        if (r.Book != m.Groups[1].Value || r.Chapter != int.Parse(m.Groups[2].Value)) return false;
        if (!m.Groups[3].Success) return true;
        var from = int.Parse(m.Groups[3].Value);
        return r.Verse >= from && r.Verse <= (m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : from);
    });
}
