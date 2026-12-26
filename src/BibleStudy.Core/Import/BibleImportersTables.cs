using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Core.Import;

/// <summary>Bibles in tables: CSV, databases of many programs (e-Sword, MySword, MyBible, OpenLP, scrollmapper …) and JSON. The columns are found by their names or by what is in them.</summary>
public static partial class BibleImporters
{
    /// <summary>Which column holds what; -1 when there is none.</summary>
    sealed record Columns(int Book, int Chapter, int Verse, int Text, int End = -1, int Reference = -1, int Heading = -1);

    static readonly string[] BookNamesOfColumn = ["book", "b", "bookname", "booknumber", "bookid", "bookid", "bnum", "bnumber", "booknr", "bookno", "buch", "livre", "libro", "livro", "книга", "osis", "osisbook", "bookcode", "bookabbr", "bookshortname", "nbook", "n_book", "kitab", "书", "書卷", "卷", "کتاب", "كتاب", "ספר", "knyga", "boek", "bok", "kniha", "księga"],
        ChapterNamesOfColumn = ["chapter", "c", "ch", "chap", "chapternumber", "chapternum", "chapternr", "chapterid", "chapterno", "startchapter", "kapitel", "kap", "chapitre", "capitulo", "capítulo", "capitolo", "глава", "hoofdstuk", "kapitola", "rozdział", "章", "פרק", "باب", "cnumber", "nchapter"],
        VerseNamesOfColumn = ["verse", "v", "vs", "vers", "versenumber", "versenum", "versenr", "verseno", "versecount", "startverse", "verset", "versiculo", "versículo", "verso", "стих", "vnumber", "versus", "wiersz", "節", "节", "פסוק", "nverse", "versestart"],
        TextNamesOfColumn = ["text", "t", "scripture", "content", "versetext", "words", "unformatted", "body", "txt", "wording", "texte", "texto", "testo", "tekst", "текст", "經文", "经文", "نص", "versecontent", "verse", "bibletext", "btext", "scr", "vtext", "data", "contenu"],
        EndNamesOfColumn = ["endverse", "verseend", "ve", "lastverse", "toverse"], ReferenceNamesOfColumn = ["reference", "ref", "osisid", "verseid", "citation", "id", "bcv", "vref", "passage", "stelle", "bibelstelle", "verseref"];

    static string ColumnKey(string s) => new([.. s.ToLowerInvariant().Where(char.IsLetterOrDigit)]);

    /// <summary>The columns of a table from its names and the first rows; null when these are no verses.</summary>
    static Columns? FindColumns(IReadOnlyList<string>? names, List<string?[]> rows, Func<string, string?> bookOf)
    {
        if (rows.Count == 0) return null;
        var width = rows.Max(r => r.Length);
        var filled = new int[width]; var whole = new int[width]; var length = new long[width]; var max = new int[width];
        foreach (var r in rows)
            for (var i = 0; i < r.Length; i++)
            {
                var v = r[i]?.Trim(); if (string.IsNullOrEmpty(v)) continue;
                filled[i]++; length[i] += v.Length;
                if (v.Length <= 8 && v.All(char.IsDigit)) { whole[i]++; max[i] = Math.Max(max[i], v.TrimStart('0').Length > 4 ? 99_999 : Num(v)); }
            }
        bool Number(int i) => i >= 0 && filled[i] > 0 && whole[i] >= filled[i] * 0.95;
        // the text is the longest column that is no number
        var text = -1;
        var keys = names?.Select(ColumnKey).ToList() ?? [];
        foreach (var n in TextNamesOfColumn) { var i = keys.IndexOf(n); if (i >= 0 && i < width && !Number(i) && filled[i] > 0 && length[i] > filled[i] * 8L) { text = i; break; } }
        if (text < 0) { long best = 0; for (var i = 0; i < width; i++) if (!Number(i) && filled[i] >= rows.Count / 2 && length[i] / Math.Max(1, filled[i]) > best) { best = length[i] / filled[i]; text = i; } }
        if (text < 0) return null;
        int By(string[] list, Func<int, bool> fits) { foreach (var n in list) { var i = keys.IndexOf(ColumnKey(n)); if (i >= 0 && i < width && i != text && fits(i)) return i; } return -1; }
        bool Books(int i) => filled[i] > 0 && (Number(i) ? max[i] <= 1000 : rows.Count(r => i < r.Length && r[i] is { } b && bookOf(b.Trim()) is not null) >= filled[i] * 0.5);
        var chapter = By(ChapterNamesOfColumn, i => filled[i] > 0 && whole[i] >= filled[i] * 0.5 && max[i] <= 200);   // (the name says it: a few impossible rows do no harm)
        var verse = By(VerseNamesOfColumn, i => filled[i] > 0 && rows.Count(r => i < r.Length && r[i] is { } v && VerseNumbers(v).From > 0) >= filled[i] * 0.9 && max[i] <= 400);
        var book = By(BookNamesOfColumn, Books);
        var end = By(EndNamesOfColumn, Number);
        if (chapter >= 0 && verse >= 0 && book >= 0) return new Columns(book, chapter, verse, text, end, -1);
        // by what is in them: a book, a chapter and a verse next to each other in this order, the verse counting up
        Columns? found = null; var share = 0.6;
        for (var b = 0; b < width; b++)
        {
            if (b == text || !Books(b)) continue;
            for (var ch = b + 1; ch < width; ch++)
            {
                if (ch == text || !Number(ch) || max[ch] > 200) continue;
                for (var v = ch + 1; v < width; v++)
                {
                    if (v == text || !Number(v) || max[v] > 400) continue;
                    var good = 0;
                    for (var i = 1; i < rows.Count; i++)
                    {
                        string? At(int row, int col) => col < rows[row].Length ? rows[row][col]?.Trim() : null;
                        int now = Num(At(i, v) ?? ""), before = Num(At(i - 1, v) ?? "");
                        if (At(i, b) == At(i - 1, b) && At(i, ch) == At(i - 1, ch) ? now == before + 1 : now == 1) good++;
                    }
                    var s = rows.Count == 1 ? 1 : (double)good / (rows.Count - 1);
                    if (s > share + 0.01) { share = s; found = new Columns(b, ch, v, text, end); }
                }
            }
        }
        if (found is not null) return found;
        // one column with the whole place: "Gen 1:1", "GEN.1.1", 1001001
        for (var i = 0; i < width; i++)
            if (i != text && filled[i] > 0 && rows.Count(r => i < r.Length && r[i] is { } p && Place(p, bookOf) is not null) >= filled[i] * 0.7) return new Columns(-1, -1, -1, text, end, i);
        return null;
    }

    /// <summary>A whole place in one field: "Gen 1:1", "GEN.1.1", "1 Mose 1,1-3", 1001001 (book, chapter and verse in one number).</summary>
    static (string Book, int Chapter, int Verse, int End)? Place(string s, Func<string, string?> bookOf)
    {
        s = s.Trim();
        if (s.Length is 7 or 8 && s.All(char.IsAsciiDigit))
        {
            var n = int.Parse(s, CultureInfo.InvariantCulture);
            int b = n / 1_000_000, ch = n / 1000 % 1000, v = n % 1000;
            return b is >= 1 and <= 66 && ch is >= 1 and <= 150 && v is >= 1 and <= 176 ? (BookData.UsfmIds[b - 1], ch, v, 0) : null;
        }
        var m = WholePlace().Match(s);
        if (!m.Success || bookOf(m.Groups["b"].Value) is not { } book) return null;
        return (book, Num(m.Groups["c"].Value), Num(m.Groups["v"].Value), m.Groups["e"].Success ? Num(m.Groups["e"].Value) : 0);
    }

    [GeneratedRegex(@"^(?:b\.)?(?<b>.{1,60}?)[\s._]*(?<!\d)(?<c>\d{1,3})\s*[:.,_]\s*(?<v>\d{1,3})(?:\s*[-–]\s*(?<e>\d{1,3}))?[a-z]?$")] private static partial Regex WholePlace();

    /// <summary>Reads the rows of a table whose columns are known. A book is a name, an id or a number (<paramref name="byNumber"/> knows the numbers of this file).</summary>
    static void ReadRows(IEnumerable<string?[]> rows, Columns at, Collector c, Func<string, string?> bookOf, Func<int, string?>? byNumber = null)
    {
        foreach (var r in rows)
        {
            string? F(int i) => i >= 0 && i < r.Length ? r[i] : null;
            string? book; int chapter, verse, end;
            if (at.Reference >= 0)
            {
                if (F(at.Reference) is not { } p || Place(p, bookOf) is not { } place) { if (F(at.Reference) is { Length: > 0 } odd && !string.IsNullOrWhiteSpace(F(at.Text))) c.Log.Add(ImportLog.Kind.BadNumber, odd); continue; }
                (book, chapter, verse, end) = place;
            }
            else
            {
                var name = F(at.Book)?.Trim() ?? "";
                book = name.Length > 0 && name.All(char.IsDigit) ? byNumber is null ? NumberedBook(Num(name)) : byNumber(Num(name)) : bookOf(name);
                chapter = Num(F(at.Chapter)?.Trim() ?? "");
                (verse, end) = VerseNumbers(F(at.Verse));
                if (at.End >= 0) end = Num(F(at.End)?.Trim() ?? "");
                if (book is null) { if (name.Length == 0 || string.IsNullOrWhiteSpace(F(at.Text))) continue; book = Collector.Unknown(name); }
            }
            var text = F(at.Text) ?? "";
            if (chapter < 1 || verse < 1) { if (text.Length > 0 && verse != 0) c.Log.Add(ImportLog.Kind.BadNumber, $"{F(at.Chapter)}:{F(at.Verse)}", book); continue; }
            c.Begin(book, chapter, verse, end > verse ? end : 0, row: true);
            Inline(c, text, book, chapter, verse);
            c.End();
        }
    }

    static string? NumberedBook(int n) => n is >= 1 and <= 66 ? BookData.UsfmIds[n - 1] : LateBook(n);

    // ---- CSV -----------------------------------------------------------------------------------------------------------------------

    /// <summary>The rows of a CSV file. A quoted field may go on over several lines; a quotation mark that never closes counts as a sign of the text.</summary>
    static List<string[]> CsvRows(string text, char delimiter)
    {
        var rows = new List<string[]>(); var row = new List<string>(); var field = new StringBuilder();
        var i = 0;
        while (i < text.Length)
        {
            // a field
            if (text[i] == '"' && QuotedEnd(text, i, delimiter) is var end and > 0)
            {
                field.Append(text, i + 1, end - i - 1).Replace("\"\"", "\"");
                i = end + 1;
                while (i < text.Length && text[i] is ' ') i++;
            }
            else { var stop = text.AsSpan(i).IndexOfAny(delimiter, '\n'); if (stop < 0) stop = text.Length - i; field.Append(text, i, stop); i += stop; }
            row.Add(field.ToString().Trim('\r', ' ', '\t')); field.Clear();
            if (i < text.Length && text[i] == delimiter) { i++; if (i < text.Length) continue; row.Add(""); }
            if (i < text.Length && text[i] == '\r') i++;
            if (i < text.Length && text[i] == '\n') i++;
            if (row.Count > 1 || row[0].Length > 0) rows.Add([.. row]);
            row.Clear();
        }
        return rows;
    }

    /// <summary>The quotation mark that ends a quoted field: the first single one with a delimiter or the end of the line behind it; -1 when there is none near.</summary>
    static int QuotedEnd(string text, int from, char delimiter)
    {
        var limit = Math.Min(text.Length, from + 20_000);
        for (var i = from + 1; i < limit; i++)
        {
            if (text[i] == '\n' && delimiter == '\t') return -1;   // a sign of the text: rows with tabs have no line breaks in their fields
            if (text[i] != '"') continue;
            if (i + 1 < text.Length && text[i + 1] == '"') { i++; continue; }
            var j = i + 1; while (j < text.Length && text[j] is ' ' or '\r') j++;
            return j >= text.Length || text[j] == delimiter || text[j] == '\n' ? i : -1;
        }
        return -1;
    }

    static char? CsvDelimiter(string text)
    {
        var lines = text.Split('\n', 60).Where(l => l.Trim().Length > 0 && l[0] != '#').Take(50).ToList();
        if (lines.Count == 0) return null;
        // the sign that stands at least twice in nearly every line, nearest to the front
        return new[] { '\t', '|', ';', ',' }.Select(d => (d, n: lines.Count(l => l.Count(ch => ch == d) >= 2), first: lines.Average(l => l.IndexOf(d) is var x && x < 0 ? 999 : x)))
            .Where(x => x.n >= lines.Count * 0.7).OrderByDescending(x => x.n * 10 / lines.Count).ThenBy(x => x.first).Select(x => (char?)x.d).FirstOrDefault();
    }

    /// <summary>True when the text was a table of verses.</summary>
    static bool ReadCsv(string text, Collector c, BookResolver books, char? delimiter = null)
    {
        delimiter ??= CsvDelimiter(text);
        if (delimiter is not { } d) return false;
        var rows = CsvRows(text, d);
        string[]? names = null;
        // "#columns	orig_book_index …" (Unbound Bible) names the columns in a comment
        var comments = rows.TakeWhile(r => r[0].StartsWith('#')).ToList();
        foreach (var r in comments) if (r.Length >= 4) names = [.. r.Skip(1)];
        rows.RemoveRange(0, comments.Count);
        if (rows.Count == 0) return false;
        // the first row is a heading when it has no number where all the others have one
        var sample = rows.Skip(1).Take(400).ToList();
        if (names is null && sample.Count > 0 && Enumerable.Range(0, rows[0].Length).Any(i => rows[0][i].Any(TextRepair.IsLetter) && !rows[0][i].Any(char.IsDigit) && sample.Count(r => i < r.Length && VerseNumbers(r[i]).From > 0 && r[i].Length < 9) > sample.Count * 0.8))
        { names = rows[0]; rows.RemoveAt(0); }
        else if (names is null && sample.Count > 0 && rows[0].Any(f => ReferenceNamesOfColumn.Contains(ColumnKey(f))) && rows[0].Any(f => TextNamesOfColumn.Contains(ColumnKey(f)))) { names = rows[0]; rows.RemoveAt(0); }
        if (names is not null && names.Any(n => n.StartsWith("orig_", StringComparison.Ordinal))) names = [.. names.Select(n => n switch { "orig_book_index" => "book", "orig_chapter" => "chapter", "orig_verse" => "verse", _ => n })];
        // a text with the delimiter in it that was not quoted: what is left over belongs to the text, which comes last
        var width = names?.Length ?? rows.Take(400).GroupBy(r => r.Length).MaxBy(g => g.Count())!.Key;
        if (names is null && d == ',' && rows.Take(400).Min(r => r.Length) is var least and >= 2 && rows.Take(400).Any(r => r.Length != least)) width = Math.Max(least, 4) is var w && rows.Take(400).Count(r => r.Length >= w) > rows.Take(400).Count() * 0.9 ? w : least;
        List<string?[]> Fit(IEnumerable<string[]> list) => [.. list.Select(r => r.Length <= width ? r : [.. r.Take(width - 1), string.Join(d == ',' ? ", " : d.ToString(), r.Skip(width - 1))])];
        var fit = Fit(rows);
        var probe = fit.Count <= 800 ? fit : [.. fit.Take(400), .. fit.Skip(fit.Count / 2).Take(200)];
        if (FindColumns(names, probe, books.Find) is not { } at) return false;
        ReadRows(fit, at, c, books.Find);
        return true;
    }

    // ---- databases -------------------------------------------------------------------------------------------------------------------

    static Dictionary<int, string>? _myBible;
    /// <summary>The numbers of the books in modules of MyBible (mybible.zone).</summary>
    static Dictionary<int, string> MyBible => _myBible ??= ("10:GEN 20:EXO 30:LEV 40:NUM 50:DEU 60:JOS 70:JDG 80:RUT 90:1SA 100:2SA 110:1KI 120:2KI 130:1CH 140:2CH 145:MAN 150:EZR 160:NEH 165:1ES 170:TOB 180:JDT 190:EST 192:ESG 220:JOB 230:PSA 232:PS2 240:PRO " +
        "250:ECC 260:SNG 270:WIS 280:SIR 290:ISA 300:JER 305:S3Y 310:LAM 315:LJE 320:BAR 325:SUS 330:EZK 340:DAN 345:BEL 350:HOS 360:JOL 370:AMO 380:OBA 390:JON 400:MIC 410:NAM 420:HAB 430:ZEP 440:HAG 450:ZEC 460:MAL 462:1MA 464:2MA 466:3MA 467:4MA 468:2ES " +
        "470:MAT 480:MRK 490:LUK 500:JHN 510:ACT 520:ROM 530:1CO 540:2CO 550:GAL 560:EPH 570:PHP 580:COL 590:1TH 600:2TH 610:1TI 620:2TI 630:TIT 640:PHM 650:HEB 660:JAS 670:1PE 680:2PE 690:1JN 700:2JN 710:3JN 720:JUD 730:REV 780:LAO 790:MAN").Split(' ')
        .ToDictionary(x => int.Parse(x.Split(':')[0], CultureInfo.InvariantCulture), x => x.Split(':')[1]);

    /// <summary>A database: the table with the verses is found by its columns, whatever program made it.</summary>
    static ParsedBible ReadDatabase(string path, string languageCode)
    {
        // no pooling: otherwise the user's file stays locked (cannot be moved or deleted) until the program ends
        using var con = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        con.Open();
        List<string?[]> Rows(string sql, int take = int.MaxValue)
        {
            using var cmd = con.CreateCommand(); cmd.CommandText = sql;
            var list = new List<string?[]>();
            using var r = cmd.ExecuteReader();
            while (list.Count < take && r.Read())
            {
                var row = new string?[r.FieldCount];
                for (var i = 0; i < row.Length; i++) row[i] = r.IsDBNull(i) ? null : r.GetValue(i) switch { string s => s, long l => l.ToString(CultureInfo.InvariantCulture), double x => x.ToString(CultureInfo.InvariantCulture), byte[] b => TextDecoder.Decode(b).Text, var o => o.ToString() };
                list.Add(row);
            }
            return list;
        }
        static string Q(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";
        List<string?[]> tables;
        try { tables = Rows("SELECT name FROM sqlite_master WHERE type IN ('table','view') AND name NOT LIKE 'sqlite_%'"); }
        catch (SqliteException ex) { throw Damaged(ex); }
        var columns = tables.ToDictionary(t => t[0]!, t => Rows($"PRAGMA table_info({Q(t[0]!)})").Select(r => r[1] ?? "").ToList());
        var head = new Header();
        // name and language: Details (e-Sword, MySword), info (MyBible), metadata (OpenLP)
        var details = columns.FirstOrDefault(t => t.Key.Equals("Details", StringComparison.OrdinalIgnoreCase)).Key;
        if (details is not null && Rows($"SELECT * FROM {Q(details)} LIMIT 1").FirstOrDefault() is { } d)
        {
            string? Field(params string[] names) { foreach (var n in names) { var i = columns[details].FindIndex(x => x.Equals(n, StringComparison.OrdinalIgnoreCase)); if (i >= 0 && !string.IsNullOrWhiteSpace(d[i])) return d[i]; } return null; }
            head.Name = Field("Title", "Description"); head.Short = Field("Abbreviation"); head.Language = LanguageOf(Field("Language"));
        }
        foreach (var (table, cols) in columns.Where(t => t.Key.ToLowerInvariant() is "info" or "metadata" or "meta" or "translations" or "bible_info"))
        {
            var rows = Rows($"SELECT * FROM {Q(table)}", 60);
            string? Value(params string[] keys) => rows.FirstOrDefault(r => r.Length >= 2 && keys.Contains(r[^2]?.ToLowerInvariant()) || r.Length >= 2 && keys.Contains(r[0]?.ToLowerInvariant()))?[^1];
            head.Name ??= Value("description", "name", "title", "version"); head.Language ??= LanguageOf(Value("language", "lang"));
        }
        // the names of the books, by their number in this file
        var named = new Dictionary<int, (string Name, string? Short, string? Id)>();
        var bookTable = columns.Where(t => t.Key.Contains("book", StringComparison.OrdinalIgnoreCase) || t.Key.Contains("key_", StringComparison.OrdinalIgnoreCase)).OrderBy(t => t.Key.Equals("books_all", StringComparison.OrdinalIgnoreCase) ? 0 : t.Key.StartsWith("key_abb", StringComparison.OrdinalIgnoreCase) ? 2 : 1).ToList();
        foreach (var (table, cols) in bookTable)
        {
            var id = cols.FindIndex(x => ColumnKey(x) is "booknumber" or "bookid" or "number" or "b"); if (id < 0) id = cols.FindIndex(x => ColumnKey(x) == "id");
            var name = cols.FindIndex(x => ColumnKey(x) is "longname" or "name" or "n" or "bookname" or "title" or "long"); var shortName = cols.FindIndex(x => ColumnKey(x) is "shortname" or "abbreviation" or "short" or "abbrev" or "osis" or "code");
            if (id < 0 || name < 0) continue;
            var reference = cols.FindIndex(x => ColumnKey(x) == "bookreferenceid");
            foreach (var r in Rows($"SELECT * FROM {Q(table)}", 400))
                if (int.TryParse(r[id], out var n) && !string.IsNullOrWhiteSpace(r[name])) named.TryAdd(n, (r[name]!, shortName >= 0 ? r[shortName] : null, reference >= 0 && int.TryParse(r[reference], out var x) && x is >= 1 and <= 66 ? BookData.UsfmIds[x - 1] : null));
            if (named.Count > 0) break;
        }
        // the tables with verses, the largest first
        var probe = new BookResolver(head.Language ?? languageCode);
        var found = new List<(string Table, Columns At, long Count)>();
        foreach (var (table, cols) in columns)
        {
            if (cols.Count < 2) continue;
            var sample = Rows($"SELECT * FROM {Q(table)}", 400);
            if (sample.Count < 5 && cols.Count < 4) continue;
            if (FindColumns(cols, sample, probe.Find) is not { } at) continue;
            if (at.Book < 0 && cols.Count > 8) continue;
            found.Add((table, at, long.Parse(Rows($"SELECT COUNT(*) FROM {Q(table)}")[0][0]!, CultureInfo.InvariantCulture)));
        }
        if (found.Count == 0) throw new InvalidDataException(L("In der Datei wurden kaum Verse gefunden. Ist es wirklich eine Bibelübersetzung in diesem Format?"));
        found = [.. found.OrderByDescending(f => f.Table.Equals("Bible", StringComparison.OrdinalIgnoreCase) || f.Table.Equals("verses", StringComparison.OrdinalIgnoreCase)).ThenByDescending(f => f.Count)];
        var c = new Collector();
        var (main, mainAt, _) = found[0];
        foreach (var other in found.Skip(1).Where(f => f.Count > 1000)) c.Log.Add(ImportLog.Kind.Skipped, other.Table);
        var all = Rows($"SELECT * FROM {Q(main)}");
        var myBible = columns.ContainsKey("info") && all.Take(3000).Any(r => mainAt.Book >= 0 && int.TryParse(r[mainAt.Book], out var n) && n > 100) || named.Count > 0 && named.Keys.All(k => k % 10 == 0 || k > 100) && named.Count > 20;
        var language = head.Language ?? GuessOf(all.Select(r => r[mainAt.Text]), languageCode);
        var books = new BookResolver(language, named.Values.Select(n => n.Name));
        // a number stands for a book of the 66 only when the names in the file say so too (a New Testament may count from 1)
        var told = named.Select(x => (x.Key, Id: x.Value.Id ?? books.Find(x.Value.Name))).Where(x => x.Id is not null).ToList();
        var usual = told.Count < 3 || told.Count(x => NumberedBook(x.Key) == x.Id) * 2 > told.Count;
        string? ByNumber(int n)
        {
            if (myBible) return MyBible.GetValueOrDefault(n) ?? (named.TryGetValue(n, out var y) ? books.Find(y.Name) ?? (y.Short is { } ys ? books.Find(ys) : null) : null);
            if (named.TryGetValue(n, out var x)) return x.Id ?? books.Find(x.Name) ?? (x.Short is { } s ? books.Find(s) : null) ?? (usual ? NumberedBook(n) : null) ?? Collector.Unknown(x.Name.Length > 0 ? x.Name : n.ToString(CultureInfo.InvariantCulture));
            return NumberedBook(n);
        }
        _rtfCodePage = RtfCodePage(all.Select(r => r[mainAt.Text]), language);
        ReadRows(all, mainAt, c, books.Find, ByNumber);
        foreach (var (n, x) in named) if (ByNumber(n) is { } id) c.Title(id, x.Name);
        // headings of MyBible stand in a table of their own
        if (columns.FirstOrDefault(t => t.Key.Equals("stories", StringComparison.OrdinalIgnoreCase)) is { Key: { } stories, Value: var sc })
        {
            int Col(string n) => sc.FindIndex(x => x.Equals(n, StringComparison.OrdinalIgnoreCase));
            if (Col("book_number") is var sb and >= 0 && Col("chapter") is var sch and >= 0 && Col("verse") is var sv and >= 0 && Col("title") is var st and >= 0)
                foreach (var r in Rows($"SELECT * FROM {Q(stories)}")) if (ByNumber(Num(r[sb] ?? "")) is { } id && r[st] is { } title) c.Heading(id, Num(r[sch] ?? ""), Math.Max(1, Num(r[sv] ?? "")), title);
        }
        return Finish(c, head, path, languageCode, 1);
    }

    /// <summary>The language of a text, looked at in pieces from all over it; the one the caller named when it is not clear.</summary>
    static string? GuessOf(IEnumerable<string?> texts, string? fallback)
    {
        var list = texts.Where(t => !string.IsNullOrEmpty(t)).ToList();
        var step = Math.Max(1, list.Count / 400);
        var sb = new StringBuilder();
        for (var i = 0; i < list.Count && sb.Length < 100_000; i += step) sb.Append(TextRepair.Clean(list[i]!)).Append('\n');
        return LanguageGuess.Of(sb.ToString()) is { Score: > 0.2 } g ? g.Code : fallback;
    }

    /// <summary>e-Sword keeps the letters of its RTF in the character set of the language of Windows it was made on; the module does not say which.</summary>
    static int RtfCodePage(IEnumerable<string?> texts, string? language)
    {
        var bytes = new List<byte>();
        foreach (var t in texts)
        {
            if (t is null || !t.Contains(@"\'", StringComparison.Ordinal)) continue;
            foreach (var run in RtfPlain().Replace(t, " ").Split(' '))
            {
                if (!run.Contains(@"\'", StringComparison.Ordinal)) continue;
                for (var i = 0; i < run.Length; i++)
                    if (run[i] == '\\' && i + 3 < run.Length && run[i + 1] == '\'' && byte.TryParse(run.AsSpan(i + 2, 2), NumberStyles.HexNumber, null, out var b)) { bytes.Add(b); i += 3; }
                    else if (run[i] < 128) bytes.Add((byte)run[i]);
                bytes.Add(32);
            }
            if (bytes.Count > 60_000) break;
        }
        if (bytes.Count < 200) return 1252;
        var set = TextDecoder.Decode([.. bytes]).Charset;
        return Encoding.GetEncoding(set) is { CodePage: >= 874 and <= 1258 } e ? e.CodePage : 1252;
    }

    [GeneratedRegex(@"\\[a-zA-Z]+-?\d* ?|[{}\r\n]")] private static partial Regex RtfPlain();

    // ---- JSON --------------------------------------------------------------------------------------------------------------------------

    static readonly HashSet<string> JsonBook = ["book", "b", "bookname", "book_name", "bookid", "book_id", "booknumber", "book_nr", "booknr", "bookusfm", "book_usfm", "book_abbrev"], JsonChapter = ["chapter", "c", "ch", "chapternumber", "chapter_nr", "chapternr", "chapterid", "chapter_id", "chapter_number"],
        JsonVerse = ["verse", "v", "vers", "versenumber", "verse_nr", "versenr", "number", "verse_number", "verseid", "verse_id", "nr", "versestart", "verse_start"], JsonText = ["text", "t", "scripture", "content", "verse_text", "versetext", "words", "verse", "body", "txt"];

    static void ReadJsonText(string text, Collector c, Header head, string? language)
    {
        var options = new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 256 };
        // "var kjv = {…};" of a web page
        text = text.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        if (text.Length > 0 && text[0] is not ('{' or '[')) { var at = text.AsSpan().IndexOfAny('{', '['); if (at is > 0 and < 200) text = text[at..].TrimEnd().TrimEnd(';'); }
        JsonDocument doc;
        try { doc = JsonDocument.Parse(text, options); }
        catch (JsonException)
        {
            // one entry in each line (JSON Lines)
            var lines = text.Split('\n').Where(l => l.Trim().Length > 0).ToList();
            if (lines.Count < 2 || !lines[0].TrimEnd().EndsWith('}') && !lines[0].TrimEnd().EndsWith(']')) throw;
            var sb = new StringBuilder("["); foreach (var l in lines) sb.Append(l.Trim().TrimEnd(',')).Append(','); sb.Append(']');
            doc = JsonDocument.Parse(sb.ToString(), options);
        }
        using (doc)
        {
            var names = new List<string>(); Names(doc.RootElement, names, 0);
            var walker = new JsonWalker(c, head, new BookResolver(language, names));
            // "jon" is Jonah where all the books have such codes, though a language may call John so
            var codes = JsonCode().Matches(text).Select(m => m.Groups[1].Value.ToUpperInvariant()).Take(40_000).Distinct().ToList();
            walker.Codes = codes.Count >= 5 && codes.Count(BookData.IsBook) >= codes.Count * 0.95;
            walker.Walk(doc.RootElement, null, 0, 0, 0);
        }

        static void Names(JsonElement e, List<string> names, int depth)
        {
            if (depth > 4 || names.Count > 4000) return;
            if (e.ValueKind == JsonValueKind.Object)
                foreach (var p in e.EnumerateObject()) { if (p.Name.Length < 60) names.Add(p.Name); if (p.Value.ValueKind == JsonValueKind.String) { if (p.Name.Contains("name", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("book", StringComparison.OrdinalIgnoreCase)) names.Add(p.Value.GetString()!); } else Names(p.Value, names, depth + 1); }
            else if (e.ValueKind == JsonValueKind.Array) foreach (var x in e.EnumerateArray()) { if (names.Count > 4000) return; Names(x, names, depth + 1); }
        }
    }

    /// <summary>Goes through a JSON file of any build and takes a verse wherever a book, a chapter, a number and a text come together.</summary>
    sealed class JsonWalker(Collector c, Header head, BookResolver books)
    {
        List<(int Id, string Text)>? _notes;   // the footnotes of the open chapter (helloao.org)
        string _lostName = "";

        static string? Str(JsonElement e) => e.ValueKind switch { JsonValueKind.String => e.GetString(), JsonValueKind.Number => e.ToString(), _ => null };

        static JsonElement? Get(JsonElement o, HashSet<string> names) { foreach (var p in o.EnumerateObject()) if (names.Contains(p.Name.ToLowerInvariant()) && p.Value.ValueKind != JsonValueKind.Null) return p.Value; return null; }
        static JsonElement? Get(JsonElement o, params ReadOnlySpan<string> names) { foreach (var n in names) foreach (var p in o.EnumerateObject()) if (p.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind != JsonValueKind.Null) return p.Value; return null; }

        /// <summary>The short names are the usual codes of three letters.</summary>
        public bool Codes;

        string? BookOf(JsonElement o, string? now)
        {
            if (Codes) foreach (var name in new[] { "id", "usfm", "code", "abbrev", "abbreviation", "shortname", "short_name", "book", "b" }) if (Get(o, name) is { ValueKind: JsonValueKind.String } v && v.GetString()!.ToUpperInvariant() is { Length: 3 } code && BookData.IsBook(code)) return code;
            string? said = null;
            foreach (var name in new[] { "id", "usfm", "osis", "code", "abbrev", "abbreviation", "shortname", "short_name", "name", "commonname", "bookname", "book_name", "book", "title", "b", "book_usfm", "englishname", "longname" })
                if (Get(o, name) is { ValueKind: JsonValueKind.String } v && v.GetString() is { Length: > 0 } s) { if (books.Find(s) is { } id && !(s.All(char.IsDigit))) return id; if (s.Any(TextRepair.IsLetter) && name != "id") said ??= s; }
            foreach (var name in new[] { "nr", "number", "book_nr", "booknumber", "book_id", "bookid", "book", "id", "b", "order" })
                if (Get(o, name) is { } v && int.TryParse(Str(v), out var n) && NumberedBook(n) is { } id && said is null) return id;
            if (said is not null) _lostName = said;
            return said is null ? now : null;
        }

        public void Walk(JsonElement e, string? book, int chapter, int verse, int depth)
        {
            if (depth > 60) return;
            if (e.ValueKind == JsonValueKind.Array) { Array(e, book, chapter, depth); return; }
            if (e.ValueKind == JsonValueKind.String) { if (chapter > 0 && verse > 0) Verse(book, chapter, verse, 0, e); return; }
            if (e.ValueKind != JsonValueKind.Object) return;
            // the head of the file
            if (book is null && depth < 3)
            {
                var about = Get(e, "translation", "metadata", "info", "bible", "version") is { ValueKind: JsonValueKind.Object } t ? t : e;
                if (Get(e, "books", "book", "verses", "translation", "metadata") is not null)
                {
                    if (Get(about, "name", "translation", "title", "description", "distribution_name") is { ValueKind: JsonValueKind.String } n) head.Name ??= n.GetString();
                    if (Get(about, "shortName", "abbreviation", "shortname", "abbrev", "module") is { ValueKind: JsonValueKind.String } s) head.Short ??= s.GetString();
                    if (Get(about, "language", "lang", "languagecode", "language_code", "lang_short") is { ValueKind: JsonValueKind.String } l) head.Language ??= LanguageOf(l.GetString());
                }
            }
            // a verse
            var textAt = Get(e, "text", "t", "scripture", "verse_text", "versetext", "content", "words", "body", "txt");
            var number = Get(e, "verse", "v", "verse_nr", "versenumber", "verse_number", "vers", "number", "nr", "verseid", "verse_id", "versestart", "id");
            if (Get(e, "verse") is { ValueKind: JsonValueKind.String } said && VerseNumbers(said.GetString()).From == 0 && Get(e, "verse_nr", "number", "nr", "v") is { } own) { textAt = said; number = own; }
            var type = Get(e, "type") is { ValueKind: JsonValueKind.String } ty ? ty.GetString() : null;
            if (type is "heading" or "hebrew_subtitle" or "line_break" && chapter > 0)
            {
                if (type != "line_break" && book is not null && Get(e, "content") is { } h) _pending.Add(Flat(h));
                return;
            }
            var reference = Get(e, "reference", "ref", "osisid", "osis_id", "verseid", "verse_id", "id") is { } rv ? Str(rv) : null;
            if (textAt is { ValueKind: JsonValueKind.String } or { ValueKind: JsonValueKind.Array } && (type is null || type is "verse"))
            {
                var chapterHere = Get(e, JsonChapter) is { ValueKind: JsonValueKind.Number or JsonValueKind.String } cv && Num(Str(cv)!) is > 0 and var cn ? cn : chapter;
                if (number is { } nv && Str(nv) is { } ns && VerseNumbers(ns) is { From: > 0 } vn && ns.Length < 12 && chapterHere > 0)
                {
                    var b = Get(e, JsonBook) is not null ? BookOf(e, book) : book;
                    if (Get(e, "endverse", "verse_end", "verseend") is { } ev && Num(Str(ev) ?? "") is > 0 and var last) vn.To = last;
                    Verse(b, chapterHere, vn.From, vn.To, textAt.Value);
                    return;
                }
                if (reference is not null && Place(reference, books.Find) is { } p) { Verse(p.Book, p.Chapter, p.Verse, p.End, textAt.Value); return; }
            }
            // the container of a chapter with its footnotes (helloao.org)
            if (Get(e, "footnotes") is { ValueKind: JsonValueKind.Array } notes) _notes = [.. notes.EnumerateArray().Where(n => n.ValueKind == JsonValueKind.Object).Select(n => (Num(Str(Get(n, "noteId") ?? default) ?? ""), Str(Get(n, "text") ?? default) ?? ""))];
            var isBook = Get(e, "chapters") is not null || Get(e, "chapter") is { ValueKind: JsonValueKind.Object or JsonValueKind.Array } && book is null && Get(e, "books") is null;
            if (isBook)
            {
                var id = BookOf(e, null);
                if (id is null && _lostName.Length == 0 && _index is > 0 and <= 66) id = BookData.UsfmIds[_index - 1];
                if (id is null && !NameOnly(e)) id = book;
                if (id is not null) { foreach (var n in new[] { "commonName", "name", "longname", "title", "bookname", "book" }) if (Get(e, n) is { ValueKind: JsonValueKind.String } t && books.Find(t.GetString()!) == id) { c.Title(id, t.GetString()); break; } }
                book = id; chapter = 0;
                foreach (var p in e.EnumerateObject()) if (p.Value.ValueKind is JsonValueKind.Array or JsonValueKind.Object && p.Name.ToLowerInvariant() is "chapters" or "chapter") { _lostName = id is null && _lostName.Length == 0 ? "?" : _lostName; Walk(p.Value, book ?? "?", 0, 0, depth + 1); }
                _lostName = "";
                return;
            }
            if (book is not null && chapter == 0 || Get(e, "verses", "vers") is not null || Get(e, "number") is not null && Get(e, "content") is { ValueKind: JsonValueKind.Array })
            {
                var n = Get(e, "chapter", "number", "nr", "chapter_nr", "chapternumber", "id") is { } cv ? PlaceNumber(Str(cv)) : 0;
                if (n > 0) chapter = n;
                if (Get(e, "verses") is not null && book is null && Get(e, JsonBook) is not null) book = BookOf(e, null);
            }
            foreach (var p in e.EnumerateObject())
            {
                if (p.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False) continue;
                var key = p.Name.Trim();
                if (key.ToLowerInvariant() is "footnotes" or "translation" or "metadata" or "info" or "numberofverses" or "thischapteraudiolinks") continue;
                if (key.Length > 0 && key.Length <= 9 && key.All(char.IsDigit) && Num(key) is > 0 and var k)
                {
                    if (key.Length >= 7) { if (Place(key, books.Find) is { } pl) Verse(pl.Book, pl.Chapter, pl.Verse, 0, p.Value); }
                    else if (book is null) Walk(p.Value, BookOf(p.Value.ValueKind == JsonValueKind.Object ? p.Value : e, NumberedBook(k)) ?? NumberedBook(k), 0, 0, depth + 1);
                    else if (chapter == 0) Walk(p.Value, book, k, 0, depth + 1);
                    else if (p.Value.ValueKind == JsonValueKind.String) Verse(book, chapter, k, 0, p.Value);
                    else Walk(p.Value, book, chapter, k, depth + 1);
                }
                else if (book is not null && chapter > 0 && VerseNumbers(key) is { From: > 0 } span && key.Length < 9) Verse(book, chapter, span.From, span.To, p.Value);
                else if (p.Value.ValueKind == JsonValueKind.String)
                {
                    if (key.Length < 60 && Place(key, books.Find) is { } pl) Verse(pl.Book, pl.Chapter, pl.Verse, pl.End, p.Value);
                }
                else if (book is null && !HasChapters(p.Value) && Whole(key) is { } bc) Walk(p.Value, bc.Book, bc.Chapter, 0, depth + 1);
                else if (book is null && key.ToLowerInvariant() is not ("books" or "book" or "verses" or "chapters" or "data" or "bible" or "version" or "results" or "row" or "resultset" or "field") && books.Find(key) is { } named) { c.Title(named, key); Walk(p.Value, named, 0, 0, depth + 1); }
                else if (book is null && depth <= 1 && p.Value.ValueKind == JsonValueKind.Object && p.Value.EnumerateObject().FirstOrDefault() is { Value.ValueKind: JsonValueKind.Object } first && first.Name.All(char.IsDigit) && first.Name.Length > 0) { _lostName = key; Walk(p.Value, "?", 0, 0, depth + 1); _lostName = ""; }
                else Walk(p.Value, book, chapter, verse, depth + 1);
            }
        }

        readonly List<string> _pending = [];
        int _index;

        /// <summary>{"1": {"1": "…"}}: under this name stand chapters with verses, so it is a book, even when it ends with a number ("Yohana 1").</summary>
        static bool HasChapters(JsonElement e) => First(e) is { } chapter && First(chapter) is not null;
        static JsonElement? First(JsonElement e) => e.ValueKind == JsonValueKind.Object && e.EnumerateObject().FirstOrDefault() is { Name: { Length: > 0 } name } first && name.All(char.IsDigit) ? first.Value : null;

        static bool NameOnly(JsonElement e) => Get(e, "name", "book", "abbrev") is not null;

        (string Book, int Chapter)? Whole(string key) { var m = BookChapterKey().Match(key); return m.Success && books.Find(m.Groups[1].Value) is { } b ? (b, Num(m.Groups[2].Value)) : null; }

        void Array(JsonElement e, string? book, int chapter, int depth)
        {
            var items = e.GetArrayLength(); if (items == 0) return;
            // rows of a table: [1001001, 1, 1, 1, "In the beginning …"]
            var first = e.EnumerateArray().First();
            var inner = first.ValueKind == JsonValueKind.Object && first.EnumerateObject().Count() == 1 && first.EnumerateObject().First().Value.ValueKind == JsonValueKind.Array ? first.EnumerateObject().First().Name : null;
            JsonElement Row(JsonElement x) => inner is not null && x.ValueKind == JsonValueKind.Object && x.TryGetProperty(inner, out var y) ? y : x;
            if (book is null && Row(first) is { ValueKind: JsonValueKind.Array } r0 && r0.GetArrayLength() is >= 2 and <= 12 && r0.EnumerateArray().All(x => x.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.Null) && r0.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.Number || Place(Str(x) ?? "", books.Find) is not null))
            {
                var rows = e.EnumerateArray().Select(Row).Where(x => x.ValueKind == JsonValueKind.Array).Select(x => x.EnumerateArray().Select(Str).ToArray()).ToList();
                if (FindColumns(null, [.. rows.Take(400)], books.Find) is { } at) { ReadRows(rows, at, c, books.Find); return; }
            }
            var i = 0;
            // chapters as lists of lists of verses, or verses as a list of texts; some lists begin with an empty entry for "0"
            var empty = first.ValueKind == JsonValueKind.Null || first.ValueKind == JsonValueKind.String && string.IsNullOrEmpty(first.GetString());
            var zero = empty && items > 1 && book is not null ? 0 : 1;
            foreach (var x in e.EnumerateArray())
            {
                var n = i++ + zero;
                if (n == 0) continue;
                if (x.ValueKind == JsonValueKind.String) { if (book is not null && chapter > 0) Verse(book, chapter, n, 0, x); }
                else if (x.ValueKind == JsonValueKind.Array) Walk(x, book ?? (depth <= 2 && items is >= 27 and <= 90 ? NumberedBook(n) : null), book is null ? 0 : chapter == 0 ? n : chapter, 0, depth + 1);
                else if (x.ValueKind == JsonValueKind.Object)
                {
                    if (book is null) _index = n;
                    // a chapter that does not say its number: its place in the list
                    var number = book is not null && chapter == 0 && Get(x, JsonChapter) is null && Get(x, "number", "nr", "id") is null ? n : chapter;
                    Walk(x, book, number, 0, depth + 1);
                }
            }
        }

        void Verse(string? book, int chapter, int verse, int end, JsonElement text)
        {
            if (book is null or "?" || !BookData.IsBook(book)) book = Collector.Unknown(_lostName.Length > 0 ? _lostName : _index.ToString(CultureInfo.InvariantCulture));
            c.Begin(book, chapter, verse, end, row: true);
            foreach (var h in _pending) c.Heading(book, chapter, verse, h);
            _pending.Clear();
            Put(text, book, chapter, verse);
            c.End();
        }

        void Put(JsonElement e, string book, int chapter, int verse)
        {
            if (e.ValueKind == JsonValueKind.String) Inline(c, e.GetString()!, book, chapter, verse);
            else if (e.ValueKind == JsonValueKind.Array)
            {
                var first = true;
                foreach (var x in e.EnumerateArray()) { if (!first && x.ValueKind != JsonValueKind.Object || !first && Get(x, "text") is not null) c.Gap(); Put(x, book, chapter, verse); first = false; }
            }
            else if (e.ValueKind == JsonValueKind.Object)
            {
                if (Get(e, "noteId") is { } id) { var n = Num(Str(id) ?? ""); if (_notes?.FirstOrDefault(x => x.Id == n) is { Text: { Length: > 0 } t }) c.Note(t); else c.LeftOut(); return; }
                if (Get(e, "lineBreak") is not null) { c.Gap(); return; }
                if (Get(e, "heading") is { ValueKind: JsonValueKind.String } h) { c.Heading(book, chapter, verse, h.GetString()!); return; }
                if (Get(e, "poem") is { ValueKind: JsonValueKind.Number } poem) c.Line(poem.GetInt32());
                var jesus = Get(e, "wordsOfJesus") is { ValueKind: JsonValueKind.True };
                if (jesus) c.Jesus(true);
                if (Get(e, "text", "content", "t", "word", "verse") is { } t2) Put(t2, book, chapter, verse);
                if (jesus) c.Jesus(false);
                if (Get(e, "strong", "strongs", "s") is { } st && Strongs(Str(st)) is { Count: > 0 } numbers) c.CloseWord(numbers);
            }
        }

        static string Flat(JsonElement e) => e.ValueKind switch
        {
            JsonValueKind.String => e.GetString()!,
            JsonValueKind.Array => string.Join(" ", e.EnumerateArray().Select(Flat)),
            JsonValueKind.Object => Get(e, "text", "content") is { } t ? Flat(t) : "",
            _ => "",
        };
    }

    [GeneratedRegex(@"^(.{2,50}?)[\s._]+(\d{1,3})$")] private static partial Regex BookChapterKey();

    [GeneratedRegex(@"""(?:id|usfm|code|abbrev|abbreviation|short_?name|book|b)""\s*:\s*""([1-4A-Za-z][A-Za-z0-9]{1,2})""", RegexOptions.IgnoreCase)] private static partial Regex JsonCode();
}
