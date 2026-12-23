using System.Text.Json;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Core.Storage;

/// <summary>
/// Single verses of any Bible that the person worded differently. The Bible itself is never touched: the change lies beside it and is laid over the
/// text when a chapter is read (<see cref="Apply"/>), so the original can be shown again at any time (<see cref="VerseChange.Shown"/>).
/// As in <see cref="OwnTranslationStore"/> each verse knows when it was changed last, also a change that was taken back (an empty row): between
/// the own devices the later one wins.
/// </summary>
public sealed class VerseEditStore : SqliteDb
{
    /// <summary>The note of a change is a footnote of the verse; its number lies above those of any Bible.</summary>
    const int NoteBase = 300_000;

    readonly object _lock = new();
    HashSet<(string, string, int)>? _chapters;   // where there are changes: every chapter that is read asks

    public VerseEditStore(string dbPath) : base(dbPath) => Exec("""
        CREATE TABLE IF NOT EXISTS edits(translation TEXT, book TEXT, chapter INT, verse INT, original TEXT NOT NULL, text TEXT NOT NULL, note TEXT NOT NULL, shown INT NOT NULL, changed INT NOT NULL, PRIMARY KEY(translation,book,chapter,verse));
        """);

    /// <summary>What travels between the devices of a change (short names). O = original, S = shown, C = changed (UTC ticks); an empty T: taken back.</summary>
    sealed record Row(string O, string T, string N, bool S, long C);

    // ---- writing ------------------------------------------------------------------------------------------------------------

    /// <summary>Stores the change of a verse; the same words as the original without a note take it back. False when nothing changed.</summary>
    public bool Save(string translation, VerseChange change)
    {
        var text = OwnTranslationStore.Clean(change.Text, OwnTranslationStore.MaxText);
        var note = OwnTranslationStore.Clean(change.Note, OwnTranslationStore.MaxNote);
        if (text.Length == 0 || (text == change.Original && note.Length == 0)) return Remove(translation, change.Ref);
        lock (_lock)
        {
            var had = RowOf(translation, change.Ref);
            if (had is not null && had.T == text && had.N == note && had.S == change.Shown) return false;
            Write(translation, change.Ref, new Row(change.Original, text, note, change.Shown, Later(had)));
            return true;
        }
    }

    /// <summary>Takes the change back: the verse reads as in the Bible again.</summary>
    public bool Remove(string translation, VerseRef r)
    {
        lock (_lock)
        {
            if (RowOf(translation, r) is not { T.Length: > 0 } had) return false;
            Write(translation, r, had with { T = "", N = "", S = false, C = Later(had) });
            return true;
        }
    }

    /// <summary>Never older than what it replaces, also when the clock of this device is behind.</summary>
    static long Later(Row? had) => Math.Max(DateTime.UtcNow.Ticks, (had?.C ?? 0) + 1);

    Row? RowOf(string translation, VerseRef r) => Query("SELECT original,text,note,shown,changed FROM edits WHERE translation=$t AND book=$b AND chapter=$c AND verse=$v", c => Bind(c, translation, r),
        x => new Row(x.GetString(0), x.GetString(1), x.GetString(2), x.GetInt32(3) != 0, x.GetInt64(4))).FirstOrDefault();

    static void Bind(SqliteCommand c, string translation, VerseRef r)
    {
        c.Parameters.AddWithValue("$t", translation); c.Parameters.AddWithValue("$b", r.Book); c.Parameters.AddWithValue("$c", r.Chapter); c.Parameters.AddWithValue("$v", r.Verse);
    }

    void Write(string translation, VerseRef r, Row row)
    {
        Exec("INSERT OR REPLACE INTO edits VALUES($t,$b,$c,$v,$o,$x,$n,$s,$z)", c =>
        {
            Bind(c, translation, r);
            c.Parameters.AddWithValue("$o", row.O); c.Parameters.AddWithValue("$x", row.T); c.Parameters.AddWithValue("$n", row.N);
            c.Parameters.AddWithValue("$s", row.S ? 1 : 0); c.Parameters.AddWithValue("$z", row.C);
        });
        _chapters = null;
    }

    // ---- reading ------------------------------------------------------------------------------------------------------------

    public VerseChange? Get(string translation, VerseRef r) => RowOf(translation, r) is { T.Length: > 0 } x ? new VerseChange(r, x.O, x.T, x.N, x.S) : null;

    /// <summary>The words of the verse as they are read now; null when it was never changed here.</summary>
    public string? TextNow(string translation, VerseRef r) => RowOf(translation, r) is { } x ? x is { S: true, T.Length: > 0 } ? x.T : x.O : null;

    /// <summary>All changes of a Bible in Bible order.</summary>
    public List<VerseChange> Of(string translation) => [.. Query("SELECT book,chapter,verse,original,text,note,shown FROM edits WHERE translation=$t AND text<>''", c => c.Parameters.AddWithValue("$t", translation),
        r => new VerseChange(new VerseRef(r.GetString(0), r.GetInt32(1), r.GetInt32(2)), r.GetString(3), r.GetString(4), r.GetString(5), r.GetInt32(6) != 0))
        .OrderBy(c => Array.IndexOf(BookData.UsfmIds, c.Ref.Book)).ThenBy(c => c.Ref.Chapter).ThenBy(c => c.Ref.Verse)];

    bool Any(string translation, string book, int chapter)
    {
        var all = _chapters;
        if (all is null)
            lock (_lock) all = _chapters = [.. Query("SELECT DISTINCT translation,book,chapter FROM edits WHERE text<>''", _ => { }, r => (r.GetString(0), r.GetString(1), r.GetInt32(2)))];
        return all.Contains((translation, book, chapter));
    }

    /// <summary>The chapter with its changes laid over it: each changed verse carries its <see cref="Verse.Change"/>, also while the original is shown.</summary>
    public Chapter Apply(Chapter chapter)
    {
        if (!Any(chapter.TranslationId, chapter.BookId, chapter.Number)) return chapter;
        var mine = Of(chapter.TranslationId).Where(c => c.Ref.Book == chapter.BookId && c.Ref.Chapter == chapter.Number).ToDictionary(c => c.Ref.Verse);
        var notes = new List<Footnote>(chapter.Footnotes ?? []);
        var verses = chapter.Verses.Select(v =>
        {
            if (!mine.TryGetValue(v.Number, out var change)) return v;
            change = change with { Original = v.Text };   // as the Bible reads today
            if (!change.Shown) return v with { Change = change };
            var segments = Reworded(v.Segments, change.Text);
            if (change.Note.Length > 0) { segments.Add(new Segment("", NoteId: NoteBase + v.Number)); notes.Add(new Footnote(NoteBase + v.Number, v.Number, change.Note)); }
            return v with { Segments = segments, Change = change };
        }).ToList();
        return chapter with { Verses = verses, Footnotes = notes.Count > 0 ? notes : chapter.Footnotes };
    }

    /// <summary>All verses of a Bible as they are read now (for the search).</summary>
    public IReadOnlyList<VerseText> Apply(string translation, IReadOnlyList<VerseText> verses)
    {
        var shown = Of(translation).Where(c => c.Shown).ToDictionary(c => c.Ref, c => c.Text);
        return shown.Count == 0 ? verses : [.. verses.Select(v => shown.TryGetValue(new VerseRef(v.BookId, v.Chapter, v.Number), out var text) ? v with { Text = text } : v)];
    }

    /// <summary>
    /// The new words of a verse with what the old ones had: a word that stayed keeps its Strong's number, the words of Jesus stay marked, and the
    /// footnotes stand behind the last word before them that is still there.
    /// </summary>
    public static List<Segment> Reworded(IReadOnlyList<Segment> old, string text)
    {
        var before = MarkLogic.RawText(old);
        var a = WordDiff.Words(before); var b = WordDiff.Words(text);
        var pair = WordDiff.Pair(a, b);

        // which piece of the old verse each of its words lies in, and where its footnotes stand
        var starts = new List<(int At, Segment Piece)>(); var notes = new List<(int At, Segment Piece)>();
        var at = 0;
        foreach (var s in old)
        {
            if (s.NoteId is not null) { notes.Add((at, s)); continue; }
            starts.Add((at, s)); at += s.Text.Length;
        }
        int PieceOf(int offset) => starts.FindLastIndex(p => p.At <= offset && offset < p.At + p.Piece.Text.Length);
        var from = pair.Select(i => i < 0 ? -1 : PieceOf(a[i].Start)).ToArray();

        // a new word is a word of Jesus when the word before it is (at the start of the verse: the first one that stayed)
        var jesus = from.Where(p => p >= 0).Select(p => starts[p].Piece.WordsOfJesus).DefaultIfEmpty(old.All(s => s.WordsOfJesus)).First();
        var pieces = new List<(int Start, int End, Segment Segment)>();
        var begun = new HashSet<int>();
        var pos = 0;
        void Plain(int to) { if (to > pos) { pieces.Add((pos, to, new Segment(text[pos..to], jesus))); pos = to; } }
        for (var j = 0; j < b.Count; j++)
        {
            if (from[j] < 0) continue;
            var source = starts[from[j]].Piece;
            if (source.WordsOfJesus != jesus) { Plain(b[j].Start); jesus = source.WordsOfJesus; }
            if (source.Strongs is not { Count: > 0 }) continue;
            // words that stood in one piece and still follow each other stay one
            var end = j;
            while (end + 1 < b.Count && from[end + 1] == from[j] && pair[end + 1] == pair[end] + 1) end++;
            Plain(b[j].Start);
            pieces.Add((pos, b[end].End, source with { Text = text[pos..b[end].End], Line = begun.Add(from[j]) ? source.Line : 0 }));
            pos = b[end].End; j = end;
        }
        Plain(text.Length);

        var marks = notes.Select(n =>
        {
            if (n.At == 0) return (At: 0, n.Piece);
            var j = Enumerable.Range(0, b.Count).LastOrDefault(j => pair[j] >= 0 && a[pair[j]].End <= n.At, -1);
            if (j < 0) return (At: text.Length, n.Piece);
            var to = b[j].End;
            if (n.At > a[pair[j]].End) while (to < text.Length && !char.IsWhiteSpace(text[to]) && !char.IsLetterOrDigit(text[to])) to++;   // it stood behind the full stop
            return (At: to, n.Piece);
        }).ToList();
        var result = new List<Segment>();
        foreach (var (start, end, segment) in pieces)
        {
            var cut = start;
            foreach (var m in marks.Where(m => m.At >= start && (m.At < end || (m.At == end && end == text.Length))).OrderBy(m => m.At))
            {
                if (m.At > cut) { result.Add(segment with { Text = text[cut..m.At] }); cut = m.At; }
                result.Add(m.Piece);
            }
            if (cut < end) result.Add(segment with { Text = text[cut..end] });
        }
        return result;
    }

    // ---- between the own devices ---------------------------------------------------------------------------------------------

    /// <summary>All changes for the other devices, also those taken back.</summary>
    public Dictionary<string, string> Export() =>
        Query("SELECT translation,book,chapter,verse,original,text,note,shown,changed FROM edits", _ => { }, r => (Key: $"{r.GetString(0)}\t{r.GetString(1)}\t{r.GetInt32(2)}\t{r.GetInt32(3)}",
            Value: JsonSerializer.Serialize(new Row(r.GetString(4), r.GetString(5), r.GetString(6), r.GetInt32(7) != 0, r.GetInt64(8))))).ToDictionary(x => x.Key, x => x.Value);

    /// <summary>Takes over every change made later on the other device; returns the verses.</summary>
    public List<(string Translation, VerseRef Ref)> Merge(IReadOnlyDictionary<string, string> theirs)
    {
        lock (_lock)
        {
            var mine = Export();
            var taken = new List<(string, VerseRef)>();
            foreach (var (key, json) in theirs)
            {
                var had = mine.GetValueOrDefault(key);
                if (had == json) continue;
                var p = key.Split('\t');
                if (p.Length != 4 || p[0].Length is 0 or > 200 || p[1].Length != 3 || !p[1].All(char.IsAsciiLetterOrDigit) || !int.TryParse(p[2], out var chapter) || !int.TryParse(p[3], out var verse) || chapter is < 0 or > 200 || verse is < 0 or > 200) continue;
                Row? row;
                try { row = JsonSerializer.Deserialize<Row>(json); } catch (JsonException) { continue; }
                if (row is not { O: not null, T: not null, N: not null }) continue;
                if (had is not null && JsonSerializer.Deserialize<Row>(had) is { } own && (own.C > row.C || (own.C == row.C && string.CompareOrdinal(had, json) > 0))) continue;
                var r = new VerseRef(p[1], chapter, verse);
                Write(p[0], r, row with { O = OwnTranslationStore.Clean(row.O, OwnTranslationStore.MaxText), T = OwnTranslationStore.Clean(row.T, OwnTranslationStore.MaxText), N = OwnTranslationStore.Clean(row.N, OwnTranslationStore.MaxNote) });
                taken.Add((p[0], r));
            }
            return taken;
        }
    }
}
