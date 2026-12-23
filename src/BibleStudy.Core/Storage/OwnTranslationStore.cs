using System.Globalization;
using System.Text.Json;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Core.Storage;

/// <summary>A verse the person translated: the text, why it is translated so (shown as a footnote), and whether it is finished.</summary>
public sealed record OwnVerse(VerseRef Ref, string Text, string Note, bool Done);

/// <summary>
/// "Meine Übersetzung": the Bible the person translates from the original text, verse by verse, in a file of its own. For the rest of the program it is
/// a Bible like the others (<see cref="Id"/>), as soon as it has a first verse.
/// Each verse knows when it was changed last, also a deleted one (it stays as an empty row): between the own devices the newer one wins, verse by
/// verse, so no comparison with an earlier state is needed and a device that starts empty never deletes anything.
/// </summary>
public sealed class OwnTranslationStore : SqliteDb, IBibleProvider
{
    public const string Id = "own:translation";
    public const int MaxText = 4000, MaxNote = 4000;
    static readonly string[] RightToLeft = ["ar", "he", "fa", "ur", "yi"];

    readonly object _lock = new();

    /// <summary>The name and the language the person gave it.</summary>
    public Func<(string Name, string Language)> Head { get; set; } = () => ("", "");

    public static bool Owns(string translationId) => translationId == Id;
    public string Name => L("Meine Übersetzung");

    public OwnTranslationStore(string dbPath) : base(dbPath) => Exec("""
        CREATE TABLE IF NOT EXISTS verses(book TEXT, chapter INT, verse INT, text TEXT NOT NULL, note TEXT NOT NULL, done INT NOT NULL, strongs TEXT NOT NULL, changed INT NOT NULL, PRIMARY KEY(book,chapter,verse));
        CREATE TABLE IF NOT EXISTS state(key TEXT PRIMARY KEY, value TEXT);
        """);

    // ---- writing ------------------------------------------------------------------------------------------------------------

    /// <summary>One line of plain text: a verse has no line breaks, and nothing invisible that a paste brought along.</summary>
    public static string Clean(string? text, int max)
    {
        var s = System.Text.RegularExpressions.Regex.Replace(new string([.. (text ?? "").Where(c => !char.IsControl(c) || char.IsWhiteSpace(c))]), @"\s+", " ").Trim();
        return s.Length <= max ? s : s[..max];
    }

    /// <summary>Stores a verse; without text and note it is taken away. False when nothing changed.</summary>
    public bool Save(VerseRef r, string text, string note, bool done, IEnumerable<string>? strongs = null)
    {
        lock (_lock)
        {
            text = Clean(text, MaxText); note = Clean(note, MaxNote); done &= text.Length > 0;
            var had = RowOf(r);
            if (had is null ? text.Length == 0 && note.Length == 0 : had.T == text && had.N == note && had.D == done) return false;
            var words = text.Length == 0 ? "" : strongs is null ? had?.S ?? "" : string.Join(' ', strongs.Where(IsStrong).Distinct());
            // never older than what it replaces, also when the clock of this device is behind
            Write(r, new Row(text, note, done, words, Math.Max(DateTime.UtcNow.Ticks, (had?.C ?? 0) + 1)));
            SetStale(true);
            return true;
        }
    }

    static bool IsStrong(string s) => s.Length is > 1 and < 8 && s[0] is 'G' or 'H' && s.Skip(1).All(char.IsAsciiLetterOrDigit);

    /// <summary>What travels between the devices of a verse (short names: it is one line per verse). S = Strong's numbers, C = changed (UTC ticks).</summary>
    sealed record Row(string T, string N, bool D, string S, long C);

    Row? RowOf(VerseRef r) => Query("SELECT text,note,done,strongs,changed FROM verses WHERE book=$b AND chapter=$c AND verse=$v", c => Bind(c, r),
        x => new Row(x.GetString(0), x.GetString(1), x.GetInt32(2) != 0, x.GetString(3), x.GetInt64(4))).FirstOrDefault();

    static void Bind(SqliteCommand c, VerseRef r)
    {
        c.Parameters.AddWithValue("$b", r.Book); c.Parameters.AddWithValue("$c", r.Chapter); c.Parameters.AddWithValue("$v", r.Verse);
    }

    void Write(VerseRef r, Row row) => Exec("INSERT OR REPLACE INTO verses VALUES($b,$c,$v,$t,$n,$d,$s,$z)", c =>
    {
        Bind(c, r);
        c.Parameters.AddWithValue("$t", row.T); c.Parameters.AddWithValue("$n", row.N); c.Parameters.AddWithValue("$d", row.D ? 1 : 0);
        c.Parameters.AddWithValue("$s", row.S); c.Parameters.AddWithValue("$z", row.C);
    });

    /// <summary>The text changed since the search index was last thrown away (kept in the file: the program may end in between).</summary>
    public bool Stale => Query("SELECT 1 FROM state WHERE key='stale'", _ => { }, _ => 1).Count > 0;
    public void SetStale(bool on) => Exec(on ? "INSERT OR REPLACE INTO state VALUES('stale','1')" : "DELETE FROM state WHERE key='stale'");

    // ---- reading ------------------------------------------------------------------------------------------------------------

    public bool IsEmpty => Query("SELECT 1 FROM verses WHERE text<>'' LIMIT 1", _ => { }, _ => 1).Count == 0;

    /// <summary>The verses of a chapter that have a text or a note.</summary>
    public Dictionary<int, OwnVerse> GetVerses(string book, int chapter) =>
        Query("SELECT verse,text,note,done FROM verses WHERE book=$b AND chapter=$c AND (text<>'' OR note<>'')", c => { c.Parameters.AddWithValue("$b", book); c.Parameters.AddWithValue("$c", chapter); },
            r => new OwnVerse(new VerseRef(book, chapter, r.GetInt32(0)), r.GetString(1), r.GetString(2), r.GetInt32(3) != 0)).ToDictionary(v => v.Ref.Verse);

    /// <summary>How many verses of each chapter are translated.</summary>
    public Dictionary<(string Book, int Chapter), int> GetProgress() =>
        Query("SELECT book,chapter,COUNT(*) FROM verses WHERE text<>'' GROUP BY book,chapter", _ => { }, r => (Key: (r.GetString(0), r.GetInt32(1)), N: r.GetInt32(2))).ToDictionary(x => x.Key, x => x.N);

    /// <summary>Verses translated before in which the same word of the original stands (the newest first), to translate it alike.</summary>
    public List<OwnVerse> WithWord(string strong, VerseRef except, int limit = 3) => !IsStrong(strong) ? [] :
        Query("SELECT book,chapter,verse,text,note,done FROM verses WHERE text<>'' AND ' '||strongs||' ' LIKE '% '||$s||' %' ORDER BY changed DESC LIMIT $n",
            c => { c.Parameters.AddWithValue("$s", strong); c.Parameters.AddWithValue("$n", limit + 1); },
            r => new OwnVerse(new VerseRef(r.GetString(0), r.GetInt32(1), r.GetInt32(2)), r.GetString(3), r.GetString(4), r.GetInt32(5) != 0)).Where(v => v.Ref != except).Take(limit).ToList();

    // ---- between the own devices ---------------------------------------------------------------------------------------------

    /// <summary>All verses for the other devices, also the deleted ones.</summary>
    public Dictionary<string, string> Export() =>
        Query("SELECT book,chapter,verse,text,note,done,strongs,changed FROM verses", _ => { }, r => (Key: $"{r.GetString(0)} {r.GetInt32(1)} {r.GetInt32(2)}",
            Value: JsonSerializer.Serialize(new Row(r.GetString(3), r.GetString(4), r.GetInt32(5) != 0, r.GetString(6), r.GetInt64(7))))).ToDictionary(x => x.Key, x => x.Value);

    /// <summary>Takes over every verse that was changed later on the other device; returns how many.</summary>
    public int Merge(IReadOnlyDictionary<string, string> theirs)
    {
        lock (_lock)
        {
            var mine = Export();
            var taken = 0;
            foreach (var (key, json) in theirs)
            {
                var had = mine.GetValueOrDefault(key);
                if (had == json) continue;
                var p = key.Split(' ');
                if (p.Length != 3 || !BookData.UsfmIds.Contains(p[0]) || !int.TryParse(p[1], out var chapter) || !int.TryParse(p[2], out var verse) || chapter is < 1 or > 150 || verse is < 0 or > 200) continue;
                Row? row;
                try { row = JsonSerializer.Deserialize<Row>(json); } catch (JsonException) { continue; }
                if (row is not { T: not null, N: not null, S: not null }) continue;
                if (had is not null && JsonSerializer.Deserialize<Row>(had) is { } own && (own.C > row.C || (own.C == row.C && string.CompareOrdinal(had, json) > 0))) continue;
                Write(new VerseRef(p[0], chapter, verse), row with { T = Clean(row.T, MaxText), N = Clean(row.N, MaxNote), S = string.Join(' ', row.S.Split(' ').Where(IsStrong)) });
                taken++;
            }
            if (taken > 0) SetStale(true);
            return taken;
        }
    }

    // ---- as a Bible like the others -------------------------------------------------------------------------------------------

    public TranslationInfo Info
    {
        get
        {
            var (name, language) = Head();
            if (name.Length == 0) name = Name;
            if (language.Length == 0) language = Loc.Code;
            var culture = "";
            try { culture = CultureInfo.GetCultureInfo(language).EnglishName; } catch (CultureNotFoundException) { }
            var initials = new string([.. name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0])).Where(char.IsLetterOrDigit).Take(4)]);
            var shortName = initials.Length > 1 ? initials : name.Length <= 8 ? name : name[..8].Trim();
            return new TranslationInfo(Id, name, name, shortName, language, culture.Length > 0 ? culture : language, RightToLeft.Contains(language.Split('-')[0]) ? "rtl" : "ltr",
                L("deine eigene Übersetzung"), null, new LicenseInfo("-", "-", "-", false, false), 66);
        }
    }

    public Task<IReadOnlyList<TranslationInfo>> GetTranslationsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TranslationInfo>>(IsEmpty ? [] : [Info]);

    /// <summary>All 66 books, also those without a verse yet: one can go everywhere in it and begin there.</summary>
    public Task<IReadOnlyList<BookInfo>> GetBooksAsync(string translationId, CancellationToken ct = default)
    {
        var language = Info.Language;
        var last = GetProgress().Keys.GroupBy(k => k.Book).ToDictionary(g => g.Key, g => g.Max(k => k.Chapter));
        return Task.FromResult<IReadOnlyList<BookInfo>>([.. BookData.UsfmIds.Select((id, i) =>
        {
            var name = BookData.NameOf(id, language);
            return new BookInfo(id, name, name, i + 1, Math.Max(VerseNumbering.Counts("kjv", id).Length, last.GetValueOrDefault(id)));
        })]);
    }

    static List<Segment> Segments(OwnVerse v) => v.Note.Length > 0 ? [new Segment(v.Text), new Segment("", NoteId: v.Ref.Verse)] : [new Segment(v.Text)];

    public Task<Chapter> GetChapterAsync(string translationId, string bookId, int chapter, CancellationToken ct = default)
    {
        var verses = GetVerses(bookId, chapter).Values.Where(v => v.Text.Length > 0).OrderBy(v => v.Ref.Verse).ToList();
        return Task.FromResult(new Chapter(Id, bookId, chapter, [.. verses.Select(v => new Verse(v.Ref.Verse, Segments(v)))],
            [.. verses.Where(v => v.Note.Length > 0).Select(v => new Footnote(v.Ref.Verse, v.Ref.Verse, v.Note))]));
    }

    List<OwnVerse> All()
    {
        var order = BookData.UsfmIds.Select((b, i) => (b, i)).ToDictionary(x => x.b, x => x.i);
        return [.. Query("SELECT book,chapter,verse,text,note,done FROM verses WHERE text<>''", _ => { },
            r => new OwnVerse(new VerseRef(r.GetString(0), r.GetInt32(1), r.GetInt32(2)), r.GetString(3), r.GetString(4), r.GetInt32(5) != 0))
            .OrderBy(v => order.GetValueOrDefault(v.Ref.Book, 99)).ThenBy(v => v.Ref.Chapter).ThenBy(v => v.Ref.Verse)];
    }

    public Task<IReadOnlyList<VerseText>> GetAllVersesAsync(string translationId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<VerseText>>([.. All().Select(v => new VerseText(v.Ref.Book, v.Ref.Chapter, v.Ref.Verse, v.Text))]);

    /// <summary>The whole translation, to be saved as a file or sent.</summary>
    public ParsedBible ToBible()
    {
        var all = All(); var info = Info;
        return new ParsedBible(info.Name, info.ShortName, info.Language, [.. all.Select(v => new ParsedVerse(v.Ref.Book, v.Ref.Chapter, v.Ref.Verse, Segments(v)))],
            [.. all.Where(v => v.Note.Length > 0).Select(v => (v.Ref.Book, v.Ref.Chapter, new Footnote(v.Ref.Verse, v.Ref.Verse, v.Note)))]);
    }
}
