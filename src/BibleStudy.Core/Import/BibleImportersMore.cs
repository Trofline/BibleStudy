using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Import;

/// <summary>
/// More readers for Bible files the user already owns: OSIS and USX (XML), USFM (also zipped), MySword modules, and plain text / CSV / JSON
/// with one verse per line or entry. Only the verse text is taken (no notes, headings or word data).
/// </summary>
public static partial class BibleImporters
{
    /// <summary>Collects verse text in the order it appears; text of one verse may arrive in pieces.</summary>
    sealed class Collector
    {
        readonly Dictionary<(string, int, int), StringBuilder> _by = [];
        readonly List<(string, int, int)> _order = [];
        readonly List<(string Book, int Chapter, int Verse, string Text)> _headings = [];

        /// <summary>A heading of the translation that stands in front of this verse.</summary>
        public void Heading(string book, int chapter, int verse, string text)
        {
            text = Whitespace().Replace(text, " ").Trim();
            if (text.Length > 0 && chapter >= 1 && verse >= 1) _headings.Add((book, chapter, verse, text));
        }

        public void Add(string book, int chapter, int verse, string text)
        {
            text = Whitespace().Replace(text, " ").Trim();
            if (text.Length == 0 || verse < 1 || chapter < 1) return;
            var key = (book, chapter, verse);
            if (!_by.TryGetValue(key, out var sb)) { _by[key] = sb = new StringBuilder(); _order.Add(key); }
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(text);
        }

        readonly List<(string Book, int Chapter, int Verse, string Letter, string Text)> _notes = [];

        /// <summary>A footnote of the print; its letter marks the place in the verse (see <see cref="PdfBibleLayout.NoteOpen"/>).</summary>
        public void Note(string book, int chapter, int verse, string letter, string text)
        {
            text = Whitespace().Replace(text, " ").Trim();
            text = Regex.Replace(text, @"\b([HG]) (ERR|OTT)", "$1$2");   // "H ERR" in small capitals
            // a word of the note hyphenated at the end of its line ("Gefangen- schaft") is one word again; "Brand- oder Sündopfer" keeps its dash
            text = Regex.Replace(text, @"(\p{L})- (\p{Ll}+)", m => m.Groups[2].Value is "und" or "oder" or "bzw" or "sowie" ? m.Value : m.Groups[1].Value + m.Groups[2].Value);
            if (text.Length > 0 && chapter >= 1 && verse >= 1) _notes.Add((book, chapter, verse, letter, text));
        }

        public ParsedBible Done(string name, string languageCode)
        {
            if (_order.Count < 10) throw new InvalidDataException(L("In der Datei wurden kaum Verse gefunden. Ist es wirklich eine Bibelübersetzung in diesem Format?"));
            var footnotes = new List<(string Book, int Chapter, Footnote Note)>();
            var counter = new Dictionary<(string, int), int>();
            var open = _notes.GroupBy(n => (n.Book, n.Chapter, n.Verse)).ToDictionary(g => g.Key, g => g.ToList());
            int Add(string book, int chapter, int verse, string text)
            {
                var id = counter.GetValueOrDefault((book, chapter)); counter[(book, chapter)] = id + 1;
                footnotes.Add((book, chapter, new Footnote(id, verse, text)));
                return id;
            }
            // red-letter text may go on over several verses (a speech in OSIS, a red span over a paragraph), but not into the next chapter
            var jesus = false;
            (string, int)? chapterOf = null;
            var verses = new List<ParsedVerse>(_order.Count);
            foreach (var k in _order)
            {
                if (chapterOf != (k.Item1, k.Item2)) { jesus = false; chapterOf = (k.Item1, k.Item2); }
                var raw = _by[k].ToString();
                open.TryGetValue(k, out var mine);
                if (mine is null && raw.IndexOfAny([PdfBibleLayout.NoteOpen, JesusOpen, JesusClose]) < 0 && !jesus) { verses.Add(new ParsedVerse(k.Item1, k.Item2, k.Item3, [new Segment(raw)])); continue; }
                // the text with a footnote where its letter stands; a letter without its note (none printed at the page foot) is left out
                var segments = MarkedSegments(raw, ref jesus, letter =>
                {
                    var at = mine?.FindIndex(n => n.Letter == letter) ?? -1;
                    if (at < 0) return null;
                    var found = mine![at]; mine.RemoveAt(at);
                    return Add(k.Item1, k.Item2, k.Item3, found.Text);
                });
                // a note whose letter is not in the verse comes at its end
                if (mine is not null) foreach (var n in mine) segments.Add(new Segment("", NoteId: Add(k.Item1, k.Item2, k.Item3, n.Text)));
                verses.Add(new ParsedVerse(k.Item1, k.Item2, k.Item3, segments));
            }
            return new ParsedBible(name, name.Length > 12 ? name[..12].Trim() : name, languageCode, verses, footnotes, _headings.Count > 0 ? _headings : null);
        }
    }

    // ---- book names -------------------------------------------------------------------------------------------------------

    static readonly Dictionary<string, string> BookLookup = BuildBookLookup();

    static string Key(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    static Dictionary<string, string> BuildBookLookup()
    {
        var d = new Dictionary<string, string>();
        void Put(string name, string usfm) { var k = Key(name); if (k.Length > 0) d.TryAdd(k, usfm); }
        for (var i = 0; i < 66; i++)
        {
            var id = BookData.UsfmIds[i];
            Put(id, id); Put(BookData.GermanNames[i], id); Put(BookData.EnglishNames[i], id); Put(BookData.GermanAbbreviations[i], id); Put((i + 1).ToString(), id);
        }
        // OSIS ids and common English abbreviations
        const string extra = "Gen:GEN Exod:EXO Lev:LEV Num:NUM Deut:DEU Josh:JOS Judg:JDG Ruth:RUT 1Sam:1SA 2Sam:2SA 1Kgs:1KI 2Kgs:2KI 1Chr:1CH 2Chr:2CH Ezra:EZR Neh:NEH Esth:EST Job:JOB Ps:PSA Prov:PRO Eccl:ECC Song:SNG Isa:ISA Jer:JER Lam:LAM Ezek:EZK Dan:DAN Hos:HOS Joel:JOL Amos:AMO Obad:OBA Jonah:JON Mic:MIC Nah:NAM Hab:HAB Zeph:ZEP Hag:HAG Zech:ZEC Mal:MAL " +
            "Matt:MAT Mark:MRK Luke:LUK John:JHN Acts:ACT Rom:ROM 1Cor:1CO 2Cor:2CO Gal:GAL Eph:EPH Phil:PHP Col:COL 1Thess:1TH 2Thess:2TH 1Tim:1TI 2Tim:2TI Titus:TIT Phlm:PHM Heb:HEB Jas:JAS 1Pet:1PE 2Pet:2PE 1John:1JN 2John:2JN 3John:3JN Jude:JUD Rev:REV " +
            "Ge:GEN Ex:EXO Le:LEV Nu:NUM Dt:DEU Jos:JOS Jdg:JDG 1Sa:1SA 2Sa:2SA 1Ki:1KI 2Ki:2KI 1Ch:1CH 2Ch:2CH Ne:NEH Es:EST Pr:PRO Ec:ECC So:SNG Is:ISA Eze:EZK Da:DAN Ho:HOS Jl:JOL Am:AMO Ob:OBA Jon:JON Mi:MIC Na:NAM Zep:ZEP Zec:ZEC Mt:MAT Mk:MRK Lk:LUK Jn:JHN Ro:ROM 1Co:1CO 2Co:2CO Ga:GAL Php:PHP 1Th:1TH 2Th:2TH 1Ti:1TI 2Ti:2TI Tit:TIT Phm:PHM He:HEB Jam:JAS 1Pe:1PE 2Pe:2PE 1Jn:1JN 2Jn:2JN 3Jn:3JN Re:REV Psalm:PSA Psalms:PSA " +
            // the abbreviations of Logos that are not above
            "Ru:RUT Ezr:EZR Je:JER La:LAM Joe:JOL Ac:ACT Jud:JUD Tt:TIT";
        foreach (var pair in extra.Split(' ')) { var p = pair.Split(':'); Put(p[0], p[1]); }
        // names as printed in German Bibles (running heads, titles)
        foreach (var (alias, id) in new[] { ("1. Chronik", "1CH"), ("2. Chronik", "2CH"), ("Hohelied", "SNG"), ("Das Hohelied", "SNG"), ("Das Hohelied Salomos", "SNG"), ("Klagelieder Jeremias", "LAM"), ("Die Klagelieder Jeremias", "LAM"), ("Die Klagelieder", "LAM"), ("Psalmen", "PSA"), ("Die Psalmen", "PSA"), ("Offenbarung des Johannes", "REV") }) Put(alias, id);
        return d;
    }

    /// <summary>"Gen", "1. Mose", "Joh", "John", "1John", "PSA" … → USFM id; null when unknown.</summary>
    public static string? BookFromName(string name) => BookLookup.GetValueOrDefault(Key(name));

    // ---- OSIS / USX (XML) ------------------------------------------------------------------------------------------------

    /// <summary>Reads the root element to tell Zefania, OSIS and USX apart.</summary>
    static string XmlKind(string path)
    {
        using var r = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
        while (r.Read()) if (r.NodeType == XmlNodeType.Element) return r.LocalName.ToLowerInvariant();
        return "";
    }

    public static ParsedBible ReadOsis(string path, string languageCode)
    {
        var c = new Collector();
        var name = Path.GetFileNameWithoutExtension(path);
        using var r = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
        (string Book, int Chapter, int Verse)? cur = null;
        var container = false;                       // <verse osisID>text</verse> (otherwise milestones: sID … eID)
        var text = new StringBuilder();
        // words of Jesus: <q who="Jesus">…</q>, or milestones <q who="Jesus" sID="x"/> … <q eID="x"/> that may span verses
        var quotes = new Stack<bool>();              // open <q> containers: does each mark words of Jesus?
        var milestones = new HashSet<string>();      // sIDs of open Jesus milestones
        var jesus = false;
        void SetJesus()
        {
            var now = quotes.Contains(true) || milestones.Count > 0;
            if (now != jesus && cur is not null) text.Append(now ? JesusOpen : JesusClose);
            jesus = now;
        }
        void Flush() { if (cur is { } k) c.Add(k.Book, k.Chapter, k.Verse, text.ToString() + (jesus ? JesusClose.ToString() : "")); text.Clear(); cur = null; container = false; }
        void Begin((string, int, int)? at) { cur = at; if (cur is not null && jesus) text.Append(JesusOpen); }
        (string, int, int)? Parse(string? id)
        {
            if (id is null) return null;
            var p = id.Split(' ')[0].Split('-')[0].Split('.');
            if (p.Length < 3 || BookFromName(p[0]) is not { } b || !int.TryParse(p[1], out var ch) || !int.TryParse(p[2], out var v)) return null;
            return (b, ch, v);
        }
        r.Read();
        while (!r.EOF)
        {
            switch (r.NodeType)
            {
                case XmlNodeType.Element:
                    var n = r.LocalName.ToLowerInvariant();
                    if (n == "osistext" && r.GetAttribute("osisIDWork") is { Length: > 0 } work) name = work;
                    if (cur is not null && n is "note" or "title" or "rdg") { r.Skip(); continue; }
                    if (n == "verse")
                    {
                        if (r.GetAttribute("eID") is not null && r.GetAttribute("sID") is null) Flush();
                        else if (r.GetAttribute("sID") is { } sid) { Flush(); Begin(Parse(sid)); }
                        else if (r.GetAttribute("osisID") is { } oid && !r.IsEmptyElement) { Flush(); Begin(Parse(oid)); container = cur is not null; }
                    }
                    else if (n == "lb" && cur is not null) text.Append(' ');
                    else if (n == "q")
                    {
                        var who = string.Equals(r.GetAttribute("who"), "Jesus", StringComparison.OrdinalIgnoreCase);
                        if (r.GetAttribute("eID") is { } eid) milestones.Remove(eid);
                        else if (r.GetAttribute("sID") is { } qsid) { if (who) milestones.Add(qsid); }
                        else if (!r.IsEmptyElement) quotes.Push(who);
                        SetJesus();
                    }
                    break;
                case XmlNodeType.EndElement:
                    if (r.LocalName.Equals("q", StringComparison.OrdinalIgnoreCase) && quotes.Count > 0) { quotes.Pop(); SetJesus(); }
                    if (cur is not null && r.LocalName is "l" or "lg" or "p" or "item" or "cell") text.Append(' ');   // the lines of a poem need no space in the file
                    if (container && r.LocalName.Equals("verse", StringComparison.OrdinalIgnoreCase)) Flush();
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace:
                    if (cur is not null) text.Append(r.Value);
                    break;
            }
            r.Read();
        }
        Flush();
        return c.Done(name, languageCode);
    }

    static readonly HashSet<string> UsxHeadingStyles = ["s", "s1", "s2", "s3", "r", "d", "h", "mt", "mt1", "mt2", "mt3", "ms", "ms1", "mr", "sp", "toc1", "toc2", "toc3", "ide", "rem", "cl", "is", "ip", "imt", "ie", "periph", "s4", "sd", "sr", "qa", "ms2", "ms3"];

    public static ParsedBible ReadUsx(string path, string languageCode) => ReadUsxStream(File.OpenRead(path), Path.GetFileNameWithoutExtension(path), languageCode, new Collector());

    static ParsedBible ReadUsxStream(Stream stream, string name, string languageCode, Collector c)
    {
        using (stream) ReadUsxInto(stream, c);
        return c.Done(name, languageCode);
    }

    static void ReadUsxInto(Stream stream, Collector c)
    {
        using var r = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
        string? book = null; var chapter = 0; var verse = 0;
        var chars = new Stack<bool>();   // open <char> elements: is each one "wj" (words of Jesus)?
        // the pieces of a verse are put together as they stand ("<char>Gott</char>, der"): only a new paragraph or cell separates words
        var text = new StringBuilder();
        void Flush() { if (book is not null && verse > 0) c.Add(book, chapter, verse, text.ToString()); text.Clear(); }
        r.Read();
        while (!r.EOF)
        {
            if (r.NodeType == XmlNodeType.EndElement && r.LocalName.Equals("char", StringComparison.OrdinalIgnoreCase) && chars.Count > 0) chars.Pop();
            if (r.NodeType == XmlNodeType.Element)
            {
                var skip = false;
                switch (r.LocalName.ToLowerInvariant())
                {
                    case "book": Flush(); if (r.GetAttribute("style") == "id") { book = BookFromName(r.GetAttribute("code") ?? ""); chapter = verse = 0; skip = true; } break;
                    case "chapter": Flush(); if (r.GetAttribute("number") is { } cn && int.TryParse(cn, out var ci)) { chapter = ci; verse = 0; } break;
                    case "verse": Flush(); verse = r.GetAttribute("number") is { } vn && int.TryParse(vn.Split('-')[0], out var vi) ? vi : 0; break;
                    case "note" or "figure": skip = true; break;
                    case "cell" or "optbreak": text.Append(' '); break;
                    case "para": Flush(); skip = UsxHeadingStyles.Contains(r.GetAttribute("style") ?? ""); break;
                    case "char" when r.GetAttribute("style") is "va" or "vp" or "ca" or "rq": skip = true; break;   // another numbering, a reference
                    case "char": if (!r.IsEmptyElement) chars.Push(r.GetAttribute("style") is "wj" or "+wj"); break;
                }
                if (skip) { r.Skip(); continue; }
            }
            else if (book is not null && verse > 0 && r.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace)
                text.Append(chars.Contains(true) ? JesusOpen + r.Value + JesusClose : r.Value);
            r.Read();
        }
        Flush();
    }

    // ---- USFM (single file, or a zip with one file per book) -------------------------------------------------------------

    public static ParsedBible ReadUsfm(string path, string languageCode)
    {
        var c = new Collector();
        var name = Path.GetFileNameWithoutExtension(path);
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(path);
            foreach (var e in zip.Entries.OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase))
            {
                var ext = Path.GetExtension(e.Name).ToLowerInvariant();
                if (ext is ".usfm" or ".sfm")
                {
                    using var s = e.Open(); using var bytes = new MemoryStream();
                    s.CopyTo(bytes);
                    ParseUsfm(Materials.MaterialReader.TextOf(bytes.ToArray()), c);
                }
                else if (ext == ".usx") ReadUsxInto(e.Open(), c);
            }
        }
        else ParseUsfm(Materials.MaterialReader.TextOf(path), c);
        return c.Done(name, languageCode);
    }

    static void ParseUsfm(string text, Collector c)
    {
        text = UsfmNotes().Replace(text, "");
        text = UsfmInnerPlace().Replace(text, "\n");   // "\p \v 1 … \v 2 …": a verse may begin in the middle of a line
        text = text.Replace('~', ' ');                  // the hard space of USFM
        text = UsfmWord().Replace(text, "$1");
        text = UsfmJesus().Replace(text, m => m.Value.EndsWith('*') ? JesusClose.ToString() : JesusOpen.ToString());   // \wj … \wj*: words of Jesus
        string? book = null; var chapter = 0; var verse = 0;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith('\\'))
            {
                var m = UsfmMarker().Match(line);
                var marker = m.Groups["m"].Value; var rest = m.Groups["r"].Value;
                if (marker == "id") { book = BookFromName(rest.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? ""); chapter = verse = 0; continue; }
                if (marker == "c") { chapter = int.TryParse(rest.Split(' ')[0], out var ci) ? ci : chapter; verse = 0; continue; }
                if (marker == "v")
                {
                    var vm = UsfmVerse().Match(rest);
                    if (vm.Success) { verse = Num(vm.Groups["n"].Value); if (book is not null) c.Add(book, chapter, verse, UsfmInline().Replace(vm.Groups["t"].Value, "")); }
                    continue;
                }
                if (marker is "s" or "s1" or "s2" or "s3")
                {
                    // a section heading stands before the next verse
                    var title = UsfmInline().Replace(rest, "").Trim();
                    if (book is not null && chapter > 0 && title.Length > 0) c.Heading(book, chapter, verse + 1, title);
                    continue;
                }
                if (UsxHeadingStyles.Contains(marker) || marker is "ca" or "cp" or "va" or "vp" or "restore" or "sts") continue;   // headings, parallel passages …
                line = rest;
            }
            if (book is not null && verse > 0) c.Add(book, chapter, verse, UsfmInline().Replace(line, ""));
        }
    }

    [GeneratedRegex(@"\\(f|fe|x|ef|ex|fig|rq|va|vp|ca)\s.*?\\\1\*", RegexOptions.Singleline)] private static partial Regex UsfmNotes();
    [GeneratedRegex(@"[ \t]*(?=\\[vc][ \t]+\d)")] private static partial Regex UsfmInnerPlace();
    [GeneratedRegex(@"\\\+?w\s+([^|\\]*?)(?:\|[^\\]*)?\\\+?w\*")] private static partial Regex UsfmWord();
    [GeneratedRegex(@"\\\+?wj\*|\\\+?wj\s?")] private static partial Regex UsfmJesus();
    [GeneratedRegex(@"^\\(?<m>[a-z0-9]+)\*?\s*(?<r>.*)$", RegexOptions.IgnoreCase)] private static partial Regex UsfmMarker();
    [GeneratedRegex(@"^(?<n>\d+)[a-b]?(?:[-,]\d+[a-b]?)*\s*(?<t>.*)$")] private static partial Regex UsfmVerse();
    [GeneratedRegex(@"\\\+?[a-z0-9]+\*?\s?|\|[^\\]*(?=\\)", RegexOptions.IgnoreCase)] private static partial Regex UsfmInline();

    // ---- plain text, CSV, JSON -----------------------------------------------------------------------------------------------

    [GeneratedRegex(@"^\s*(?<b>(?:\d\.?\s*)?[^\W\d_][\w.]*(?:\s[^\W\d_][\w.]*)*)\s+(?<c>\d+)[:,.](?<v>\d+)\s*[\t ;|:-]?\s*(?<t>.+)$")] private static partial Regex LineRef();

    public static ParsedBible ReadTextLines(string path, string languageCode)
    {
        var c = new Collector();
        var csv = path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);
        var lines = Lines(Materials.MaterialReader.TextOf(path));
        // a file from the own export: everything in it (Strong's numbers, footnotes, headings, words of Jesus) comes back exactly
        if (BibleTextFile.IsOwnFormat(lines)) return BibleTextFile.Read(lines, Path.GetFileNameWithoutExtension(path), languageCode);
        // the sign that gives the most lines with book, chapter and verse; the commas of the text must not win against it
        var sample = lines.Where(l => l.Trim().Length > 0).Take(50).ToList();
        var delimiter = csv ? new[] { ';', '\t', ',', '|' }.OrderByDescending(d => sample.Count(l => SplitFields(l, d) is { Count: >= 4 } f && BookFromName(f[0]) is not null && int.TryParse(f[1], out _) && int.TryParse(f[2], out _)))
            .ThenByDescending(d => sample.Sum(l => l.Count(ch => ch == d))).First() : '\t';
        // a text without quotation marks around it that has the sign in it ("GEN,1,1,Im Anfang, da …") is one text all the same
        string Rest(IEnumerable<string> fields) => string.Join(delimiter is ',' or ';' ? delimiter + " " : " ", fields.Reverse().SkipWhile(x => x.Length == 0).Reverse());
        foreach (var line in lines)
        {
            if (line.Trim().Length == 0) continue;
            if (csv || line.Contains('\t'))
            {
                var f = SplitFields(line, delimiter == '\t' || csv ? delimiter : '\t');
                if (f.Count >= 4 && BookFromName(f[0]) is { } b && int.TryParse(f[1], out var ch) && int.TryParse(f[2], out var v)) { c.Add(b, ch, v, Rest(f.Skip(3))); continue; }
                if (f.Count >= 2 && LineRef().Match(f[0] + " x") is { Success: true } rm && BookFromName(rm.Groups["b"].Value) is { } b2) { c.Add(b2, Num(rm.Groups["c"].Value), Num(rm.Groups["v"].Value), Rest(f.Skip(1))); continue; }
            }
            var m = LineRef().Match(line);
            if (m.Success && BookFromName(m.Groups["b"].Value) is { } bk) c.Add(bk, Num(m.Groups["c"].Value), Num(m.Groups["v"].Value), m.Groups["t"].Value);
        }
        return c.Done(Path.GetFileNameWithoutExtension(path), languageCode);
    }

    static string[] Lines(string text) => text.ReplaceLineEndings("\n").Split('\n');

    static List<string> SplitFields(string line, char delimiter)
    {
        var fields = new List<string>(); var sb = new StringBuilder(); var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            // a quotation mark counts as the edge of a field only at its beginning and end, everywhere else it belongs to the text ("Fürchte dich nicht!" sprach er)
            if (ch == '"' && quoted) { if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else quoted = false; }
            else if (ch == '"' && sb.ToString().Trim().Length == 0 && ClosedAt(line, i + 1, delimiter)) { quoted = true; sb.Clear(); }
            else if (ch == delimiter && !quoted) { fields.Add(sb.ToString().Trim()); sb.Clear(); }
            else sb.Append(ch);
        }
        fields.Add(sb.ToString().Trim());
        return fields;

        // the closing quotation mark ("" is one inside the field) has the end of the field behind it
        static bool ClosedAt(string line, int from, char delimiter)
        {
            for (var i = from; i < line.Length; i++)
            {
                if (line[i] != '"') continue;
                if (i + 1 < line.Length && line[i + 1] == '"') { i++; continue; }
                var next = i + 1;
                while (next < line.Length && line[next] == ' ' && delimiter != ' ') next++;
                return next == line.Length || line[next] == delimiter;
            }
            return false;
        }
    }

    public static ParsedBible ReadJson(string path, string languageCode)
    {
        var c = new Collector();
        using var doc = JsonDocument.Parse(Materials.MaterialReader.TextOf(path), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var root = doc.RootElement;
        static string? Str(JsonElement e, params string[] names) { foreach (var p in e.EnumerateObject()) if (names.Contains(p.Name, StringComparer.OrdinalIgnoreCase)) return p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : p.Value.ToString(); return null; }
        string? bookOf(string? s) => s is null ? null : BookFromName(s);

        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("books", out var books) && books.ValueKind == JsonValueKind.Array) root = books;
        else if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("verses", out var all) && all.ValueKind == JsonValueKind.Array) root = all;
        if (root.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in root.EnumerateArray())
            {
                index++;
                if (item.ValueKind != JsonValueKind.Object) continue;
                if (item.TryGetProperty("chapters", out var chapters) && chapters.ValueKind == JsonValueKind.Array)
                {
                    // { "name": "...", "chapters": [ ["verse 1", "verse 2"], ... ] } or chapters with verse objects
                    // (a name goes before a number: a file may count its books from 0)
                    var names = new[] { Str(item, "abbrev", "abbreviation", "code", "osis"), Str(item, "name", "title"), Str(item, "book"), Str(item, "id") };
                    var b = names.Where(x => x is not null && !x.All(char.IsDigit)).Select(bookOf).FirstOrDefault(x => x is not null) ?? names.Select(bookOf).FirstOrDefault(x => x is not null) ?? (index <= 66 ? BookData.UsfmIds[index - 1] : null);
                    if (b is null) continue;
                    var ch = 0;
                    foreach (var chapter in chapters.EnumerateArray())
                    {
                        ch++;
                        if (chapter.ValueKind == JsonValueKind.Object && int.TryParse(Str(chapter, "chapter", "number", "num"), out var named) && named > 0) ch = named;
                        var verses = chapter.ValueKind == JsonValueKind.Array ? chapter : chapter.TryGetProperty("verses", out var vv) ? vv : default;
                        if (verses.ValueKind != JsonValueKind.Array) continue;
                        var n = 0;
                        foreach (var v in verses.EnumerateArray())
                        {
                            n++;
                            if (v.ValueKind == JsonValueKind.String) c.Add(b, ch, n, v.GetString() ?? "");
                            else if (v.ValueKind == JsonValueKind.Object) c.Add(b, ch, int.TryParse(Str(v, "verse", "v", "number"), out var vn) ? vn : n, Str(v, "text", "t", "scripture") ?? "");
                        }
                    }
                }
                else if (bookOf(Str(item, "book", "b", "book_name", "bookname", "name")) is { } bk && int.TryParse(Str(item, "chapter", "c", "ch"), out var cn) && int.TryParse(Str(item, "verse", "v", "vers"), out var vn2))
                    c.Add(bk, cn, vn2, Str(item, "text", "t", "scripture", "content") ?? "");
            }
        }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            // { "Genesis": { "1": { "1": "In the beginning …" } } }
            foreach (var b in root.EnumerateObject())
            {
                if (bookOf(b.Name) is not { } book || b.Value.ValueKind != JsonValueKind.Object) continue;
                foreach (var ch in b.Value.EnumerateObject())
                {
                    if (!int.TryParse(ch.Name, out var cn) || ch.Value.ValueKind != JsonValueKind.Object) continue;
                    foreach (var v in ch.Value.EnumerateObject())
                        if (int.TryParse(v.Name, out var vn) && v.Value.ValueKind == JsonValueKind.String) c.Add(book, cn, vn, v.Value.GetString() ?? "");
                }
            }
        }
        return c.Done(Path.GetFileNameWithoutExtension(path), languageCode);
    }
}

public static partial class BibleImporters
{
    [GeneratedRegex(@"<sup>\s*(\d+)\s*</sup>|\^(\d+)\^|\*\*\s*(\d+)\s*\*\*|<b>\s*(\d+)\s*</b>")] private static partial Regex MdVerseMark();
    [GeneratedRegex(@"\[\^[^\]]*\]|\[([^\]]*)\]\([^)]*\)|<[^>]+>|[*_`~]+")] private static partial Regex MdInline();
    [GeneratedRegex(@"^(?<b>.+?)\s+(?<c>\d+)$")] private static partial Regex MdBookChapter();
    [GeneratedRegex(@"^(?:Kapitel|Chapter|Capítulo|Chapitre|Глава|Kap\.?|Ch\.?)?\s*(?<c>\d+)\.?$", RegexOptions.IgnoreCase)] private static partial Regex MdChapter();
    [GeneratedRegex(@"^\W*(?<v>\d{1,3})(?:[\s.:)\]-]+)(?<t>\S.*)$")] private static partial Regex MdVerseLine();
    [GeneratedRegex(@"^(?<c>\d{1,3})[:,](?<v>\d{1,3})\s+(?<t>\D.*)$")] private static partial Regex MdChapterVerseLine();

    /// <summary>
    /// Markdown: headings name the book ("# Genesis", "# 1. Mose") and the chapter ("## 1", "## Kapitel 1", "## Psalm 23");
    /// a verse is a line that starts with its number (also **1**, &lt;sup&gt;1&lt;/sup&gt;, "1." or "1 "). Lines with a full reference ("Joh 3,16 …") work too.
    /// </summary>
    public static ParsedBible ReadMarkdown(string path, string languageCode) => ReadMarkdownLines(Lines(Materials.MaterialReader.TextOf(path)), Path.GetFileNameWithoutExtension(path), languageCode);

    /// <summary>The same reader for text that another format was turned into (headings as "#" lines, verse numbers as &lt;sup&gt;).</summary>
    static ParsedBible ReadMarkdownLines(IEnumerable<string> lines, string name, string languageCode)
    {
        var c = new Collector();
        string? book = null; var chapter = 0; var lastVerse = 0;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("---") || line.StartsWith("```")) continue;
            if (line.StartsWith('#'))
            {
                var h = MdInline().Replace(line.TrimStart('#'), "$1").Trim();
                // "## 1" is a chapter, not the first book (book numbers are only for other formats)
                var ch = MdChapter().Match(h);
                if (ch.Success && book is not null) { chapter = Num(ch.Groups["c"].Value); lastVerse = 0; continue; }
                if (!h.All(char.IsDigit) && BookFromName(h) is { } onlyBook) { book = onlyBook; chapter = 0; lastVerse = 0; continue; }
                var bc = MdBookChapter().Match(h);
                if (bc.Success && BookFromName(bc.Groups["b"].Value) is { } b2) { book = b2; chapter = Num(bc.Groups["c"].Value); lastVerse = 0; }
                continue;
            }
            line = line.TrimStart('>', ' ');
            // marked verse numbers (<sup>1</sup>, **1**, ^1^): a paragraph may hold several verses
            var marks = MdVerseMark().Matches(line);
            // a paragraph of a Logos export that begins a chapter: "3 Und die Schlange … <sup>2</sup> …"
            if (marks.Count > 0 && book is not null && marks[0].Index > 0
                && LogosChapterStart(line, chapter, Num(marks[0].Groups.Cast<Group>().Skip(1).First(g => g.Success).Value)) is { } started)
            {
                if (chapter == 0) { chapter = 1; lastVerse = 0; }
                line = started;
                marks = MdVerseMark().Matches(line);
            }
            if (marks.Count > 0 && book is not null && chapter > 0)
            {
                var before = Clean(line[..marks[0].Index]);
                if (before.Length > 0 && lastVerse > 0) c.Add(book, chapter, lastVerse, before);
                for (var i = 0; i < marks.Count; i++)
                {
                    var end = i + 1 < marks.Count ? marks[i + 1].Index : line.Length;
                    NextVerse(Num(marks[i].Groups.Cast<Group>().Skip(1).First(g => g.Success).Value));
                    c.Add(book, chapter, lastVerse, Clean(line[(marks[i].Index + marks[i].Length)..end]));
                }
                continue;
            }
            line = Clean(MdVerseMark().Replace(line, m => " " + m.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value + " "));
            if (line.Length == 0) continue;
            var full = LineRef().Match(line);
            if (full.Success && BookFromName(full.Groups["b"].Value) is { } bk)
            {
                book = bk; chapter = Num(full.Groups["c"].Value); lastVerse = Num(full.Groups["v"].Value);
                c.Add(bk, chapter, lastVerse, full.Groups["t"].Value);
                continue;
            }
            // "3:16 Denn also …" after a heading with the book (verses copied from Logos and other programs without the book name)
            var cv = MdChapterVerseLine().Match(line);
            if (cv.Success && book is not null)
            {
                chapter = Num(cv.Groups["c"].Value); lastVerse = Num(cv.Groups["v"].Value);
                c.Add(book, chapter, lastVerse, cv.Groups["t"].Value);
                continue;
            }
            // a line that starts with a number is a new verse only when the number fits the count ("12 Stämme …" inside a verse is text)
            var vm = MdVerseLine().Match(line);
            if (vm.Success && book is not null && chapter > 0 && Num(vm.Groups["v"].Value) is var n && (lastVerse == 0 || n == 1 || (n > lastVerse && n <= lastVerse + 3)))
            { NextVerse(n); c.Add(book, chapter, lastVerse, vm.Groups["t"].Value); }
            else if (book is not null && chapter > 0 && lastVerse > 0) c.Add(book, chapter, lastVerse, line);   // a verse that continues in the next line
        }
        return c.Done(name, languageCode);

        // verse 1 after higher verses without a heading in between: the next chapter has begun
        void NextVerse(int n) { if (n == 1 && lastVerse > 1) chapter++; lastVerse = n; }
        static string Clean(string s) => MdInline().Replace(s, "$1").Trim();
    }
}
