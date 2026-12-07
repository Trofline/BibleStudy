using System.Text.Json;
using BibleStudy.Core;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using Microsoft.Data.Sqlite;

// Searches every Bible for leftovers of the markup it came in (TextLeftovers.Find): the imported ones in local.db and the built-in ones of
// bible.helloao.org (complete.json each). Footnotes are counted as stored and after TextLeftovers.CleanNote, which the app runs when it reads them.
//   dotnet run --project tools/BibleStudy.TextAudit -- [path of local.db] [--online deu,eng | --online all | --online none] [--examples 3]
var localDb = args.FirstOrDefault(a => a.EndsWith(".db", StringComparison.OrdinalIgnoreCase)) ?? Path.Combine(AppPaths.Root, "local.db");
var online = Arg("--online") ?? "deu,eng";
var examples = int.TryParse(Arg("--examples"), out var e) ? e : 3;
string? Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

var report = new List<string>();
void Out(string line) { Console.WriteLine(line); report.Add(line); }

void Count(Tally t, string where, string text, bool isNote, bool csv, Dictionary<TextLeftovers.Kind, int> into)
{
    foreach (var k in TextLeftovers.Find(text, csv))
    {
        into[k] = into.GetValueOrDefault(k) + 1;
        if (into == t.InNotesAfter) continue;
        var list = t.Examples.TryGetValue(k, out var l) ? l : t.Examples[k] = [];
        if (list.Count < examples) list.Add($"{where}{(isNote ? " (Fußnote)" : "")}: {(text.Length > 160 ? text[..160] + " …" : text)}" + (isNote ? $"  →  {TextLeftovers.CleanNote(text, csv)}" : ""));
    }
}

void Print(string name, Tally t)
{
    string Fmt(Dictionary<TextLeftovers.Kind, int> d) => d.Count == 0 ? "nichts" : string.Join(", ", d.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {x.Value}"));
    var clean = t.InVerses.Count == 0 && t.InNotes.Count == 0;
    Out($"{(clean ? "OK  " : "FUND")} {name}: {t.Verses} Verse, {t.Notes} Fußnoten | Verse: {Fmt(t.InVerses)} | Fußnoten: {Fmt(t.InNotes)} | Fußnoten nach Bereinigung: {Fmt(t.InNotesAfter)}");
    foreach (var (k, list) in t.Examples) foreach (var x in list) Out($"      [{k}] {x}");
}

// ---- imported Bibles -------------------------------------------------------------------------------------------------------
if (File.Exists(localDb))
{
    Out($"# Importierte Bibeln ({localDb})");
    using var db = new SqliteConnection($"Data Source={localDb};Mode=ReadOnly");
    db.Open();
    var ids = new List<(string Id, string Name)>();
    using (var c = db.CreateCommand()) { c.CommandText = "SELECT id,name FROM translations ORDER BY name"; using var r = c.ExecuteReader(); while (r.Read()) ids.Add((r.GetString(0), r.GetString(1))); }
    var store = new LocalBibleStore(localDb);
    foreach (var (id, name) in ids)
    {
        var t = new Tally(); var csv = id == "local:elbcsv";
        using (var c = db.CreateCommand())
        {
            c.CommandText = "SELECT book,chapter,verse FROM verses WHERE translation=$t ORDER BY rowid"; c.Parameters.AddWithValue("$t", id);
            var chapters = new HashSet<(string, int)>();
            using (var r = c.ExecuteReader()) while (r.Read()) chapters.Add((r.GetString(0), r.GetInt32(1)));
            foreach (var (book, ch) in chapters)
            {
                var chapter = store.GetChapterAsync(id, book, ch).Result;
                foreach (var v in chapter.Verses) { t.Verses++; Count(t, $"{book} {ch},{v.Number}", v.Text, false, csv, t.InVerses); }
            }
        }
        using (var c = db.CreateCommand())
        {
            c.CommandText = "SELECT book,chapter,verse,text FROM notes WHERE translation=$t"; c.Parameters.AddWithValue("$t", id);
            using var r = c.ExecuteReader();
            while (r.Read())
            {
                var raw = r.IsDBNull(3) ? "" : r.GetString(3); t.Notes++;
                Count(t, $"{r.GetString(0)} {r.GetInt32(1)},{r.GetInt32(2)}", raw, true, csv, t.InNotes);
                Count(t, "", TextLeftovers.CleanNote(raw, csv), true, csv, t.InNotesAfter);
            }
        }
        Print($"{name} ({id})", t);
    }
}
else Out($"# Keine importierten Bibeln ({localDb} fehlt)");

// ---- built-in Bibles (bible.helloao.org) ------------------------------------------------------------------------------------
if (online != "none")
{
    using var http = new HttpClient { BaseAddress = new Uri("https://bible.helloao.org"), Timeout = TimeSpan.FromMinutes(3) };
    using var list = JsonDocument.Parse(await http.GetStringAsync("/api/available_translations.json"));
    var langs = online == "all" ? null : online.Split(',').ToHashSet();
    var wanted = list.RootElement.GetProperty("translations").EnumerateArray()
        .Select(x => (Id: x.GetProperty("id").GetString()!, Name: x.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "", Lang: x.TryGetProperty("language", out var l) ? l.GetString() ?? "" : ""))
        .Where(x => langs is null || langs.Contains(x.Lang) || langs.Contains(x.Id)).ToList();
    Out($"# Eingebaute Bibeln (bible.helloao.org, {wanted.Count})");
    foreach (var (id, name, _) in wanted)
    {
        var t = new Tally();
        try
        {
            using var doc = JsonDocument.Parse(await http.GetStringAsync($"/api/{id}/complete.json"));
            foreach (var book in doc.RootElement.GetProperty("books").EnumerateArray())
                foreach (var chWrap in book.GetProperty("chapters").EnumerateArray())
                {
                    var ch = chWrap.GetProperty("chapter"); var b = book.GetProperty("id").GetString(); var n = ch.GetProperty("number").GetInt32();
                    foreach (var item in ch.GetProperty("content").EnumerateArray())
                    {
                        if (item.GetProperty("type").GetString() != "verse") continue;
                        t.Verses++;
                        var text = string.Concat(Strings(item.GetProperty("content")));
                        Count(t, $"{b} {n},{item.GetProperty("number").GetInt32()}", text, false, false, t.InVerses);
                    }
                    if (ch.TryGetProperty("footnotes", out var fns) && fns.ValueKind == JsonValueKind.Array)
                        foreach (var f in fns.EnumerateArray())
                        {
                            var raw = f.TryGetProperty("text", out var tx) ? tx.GetString() ?? "" : ""; t.Notes++;
                            Count(t, $"{b} {n}", raw, true, false, t.InNotes);
                            Count(t, "", TextLeftovers.CleanNote(raw, false), true, false, t.InNotesAfter);
                        }
                }
        }
        catch (Exception ex) { Out($"FEHL {name} ({id}): {ex.Message}"); continue; }
        Print($"{name} ({id})", t);
    }
}

var file = Path.Combine(Path.GetTempPath(), "bibelstudy-textaudit.txt");
File.WriteAllLines(file, report);
Console.WriteLine($"\nBericht: {file}");

// the words of a verse: strings, and the "text" of objects (words with Strong's numbers, words of Jesus); not the note markers
static IEnumerable<string> Strings(JsonElement e)
{
    switch (e.ValueKind)
    {
        case JsonValueKind.String: yield return e.GetString() + " "; break;
        case JsonValueKind.Array: foreach (var x in e.EnumerateArray()) foreach (var s in Strings(x)) yield return s; break;
        case JsonValueKind.Object:
            if (e.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String) yield return t.GetString() + " ";
            break;
    }
}

sealed class Tally
{
    public int Verses, Notes;
    public Dictionary<TextLeftovers.Kind, int> InVerses = [], InNotes = [], InNotesAfter = [];
    public Dictionary<TextLeftovers.Kind, List<string>> Examples = [];
}
