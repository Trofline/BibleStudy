using System.Text;
using System.Text.RegularExpressions;

namespace BibleStudy.Core.Import;

/// <summary>Bibles in XML: OSIS, Zefania, OpenSong, Beblia, the XML files of eBible (USFX, "verse per line") and home-made ones that name books, chapters and verses in tags or attributes.</summary>
public static partial class BibleImporters
{
    /// <summary>What a file says about itself in its head.</summary>
    sealed class Header { public string? Name, Short, Language; }

    /// <summary>The Bible of a program says "eng" or "Deutsch"; the code when it is one.</summary>
    static string? LanguageOf(string? said)
    {
        if (string.IsNullOrWhiteSpace(said)) return null;
        said = said.Trim();
        if (LanguageGuess.Normalize(said) is { } code && said.Length <= 3 || said.Length > 3 && said[2] is '-' or '_') return LanguageGuess.Normalize(said);
        foreach (var c in System.Globalization.CultureInfo.GetCultures(System.Globalization.CultureTypes.NeutralCultures))
            if (c.Name.Length == 2 && (c.EnglishName.Equals(said, StringComparison.OrdinalIgnoreCase) || c.NativeName.Equals(said, StringComparison.OrdinalIgnoreCase))) return c.Name;
        return null;
    }

    // ---- OSIS ----------------------------------------------------------------------------------------------------------------

    /// <summary>Reads OSIS piece by piece: a whole file, or the entries of a SWORD module one after the other (a speech may go on from one to the next).</summary>
    sealed class OsisState(Collector c, Header head)
    {
        string? _book; int _chapter, _verse;
        readonly List<string> _pending = [];
        bool _jesus;
        /// <summary>The entry of a module: its place is known, and its markup has no verse tags of its own.</summary>
        public void At(string book, int chapter, int verse)
        {
            if (book != _book || chapter != _chapter) _jesus = false;
            _book = book; _chapter = chapter; _verse = verse;
            c.Begin(book, chapter, verse);
            if (_jesus) c.Jesus(true);
        }

        public void Read(string xml, bool entry = false)
        {
            var r = new MarkupReader(xml);
            var open = new Stack<(string Name, string Do)>();
            var inHeader = false; var intro = 0;
            void Close(string name)
            {
                if (!open.Any(o => o.Name == name)) return;
                while (open.Count > 0)
                {
                    var o = open.Pop();
                    if (o.Do == "jesus") { _jesus = false; c.Jesus(false); }
                    else if (o.Do == "verse") EndVerse();
                    else if (o.Do == "intro") intro--;
                    else if (o.Do.StartsWith("w:", StringComparison.Ordinal)) c.CloseWord(o.Do[2..].Split(' ', StringSplitOptions.RemoveEmptyEntries));
                    else if (o.Do.StartsWith("mark:", StringComparison.Ordinal)) c.Text(o.Do[5..]);
                    if (o.Name == name) break;
                }
            }
            while (r.Read())
            {
                if (r.Type == MarkupReader.Node.Text)
                {
                    if (inHeader || intro > 0) continue;
                    if (c.IsOpen) c.Text(open.Any(o => o.Name == "w" && o.Do.EndsWith('/')) ? r.Value.Replace("/", "") : r.Value);
                    else if (_book is not null && _chapter > 0 && _verse > 0 && r.Value.Any(TextRepair.IsLetter)) c.Log.Add(ImportLog.Kind.TextOutside, r.Value.Trim(), _book, _chapter, _verse);
                    continue;
                }
                var name = r.Name;
                if (r.Type == MarkupReader.Node.End) { if (name == "header") inHeader = false; else Close(name); continue; }
                if (inHeader)
                {
                    if (name == "title") head.Name ??= Text(r.Skip()); else if (name == "language") head.Language ??= LanguageOf(r.Skip());
                    continue;
                }
                var act = "";
                switch (name)
                {
                    case "header": inHeader = !r.IsEmpty; continue;
                    case "osistext": head.Language ??= LanguageOf(r.Get("lang")); head.Short ??= r.Get("osisIDWork"); break;
                    case "div":
                        if (r.Get("type") is "book" && (r.Get("osisID", "sID") ?? "") is { Length: > 0 } id) Book(id.Split('.', ' ')[0]);
                        else if (!r.IsEmpty && r.Get("type") is "introduction" or "preface" or "titlePage" or "glossary" or "concordance" or "map" or "front" or "back" or "index" or "colophon" && !entry) { act = "intro"; intro++; }
                        break;
                    case "chapter":
                    {
                        if (r.Get("eID") is not null) break;
                        var at = (r.Get("osisID", "sID") ?? "").Split(' ')[0].Split('.');
                        if (at.Length >= 2) { Book(at[0]); Chapter(Num(at[1])); }
                        else if (Num(r.Get("n") ?? "") is var n and > 0) Chapter(n);
                        break;
                    }
                    case "verse":
                        if (r.Get("eID") is not null && r.Get("sID") is null) { EndVerse(); break; }
                        Verse(r.Get("osisID") ?? r.Get("sID") ?? "", r.Get("n"));
                        if (!r.IsEmpty) act = "verse"; else if (r.Get("sID") is null && r.Get("osisID") is null) EndVerse();
                        break;
                    case "note":
                    {
                        var type = r.Get("type") ?? ""; var sub = r.Get("subType") ?? "";
                        var text = r.Skip();
                        if (!c.IsOpen) break;
                        if (type.Contains("crossRef", StringComparison.OrdinalIgnoreCase) || type.StartsWith("x-strong", StringComparison.OrdinalIgnoreCase) || sub.Contains("crossRef", StringComparison.OrdinalIgnoreCase))
                        { c.LeftOut(); if (type.StartsWith("cross", StringComparison.OrdinalIgnoreCase)) c.Log.Add(ImportLog.Kind.CrossReferences); }
                        else if (text.Trim().Length > 0) c.Note(text); else c.LeftOut();
                        continue;
                    }
                    case "title":
                    {
                        var type = r.Get("type") ?? ""; var shortName = r.Get("short"); var sub = r.Get("subType") ?? "";
                        var text = r.Skip(" ");
                        if (_book is null || intro > 0) continue;
                        if (type == "runningHead" || type == "x-usfm-h" || type == "main" && _chapter == 0) { c.Title(_book, shortName ?? text); continue; }
                        if (type is "chapter" or "chapterLabel" or "parallel" or "scope") continue;
                        if (_chapter == 0 && !entry) continue;
                        if (c.IsOpen) c.Heading(_book, _chapter, _verse, text); else _pending.Add(text);
                        _ = sub;
                        continue;
                    }
                    case "w":
                    {
                        if (r.IsEmpty) break;
                        var lemma = r.Get("lemma") ?? "";
                        var letter = _book is not null && BookData.IsOld(_book) ? 'H' : 'G';
                        // "strong:H0430 lemma.TR:θεος": only the numbers; bare ones ("b/7225", "1254 a") belong to the language of the testament
                        var numbers = lemma.Contains("strong", StringComparison.OrdinalIgnoreCase)
                            ? string.Join(' ', lemma.Split(' ').Where(l => l.StartsWith("strong", StringComparison.OrdinalIgnoreCase)).Select(l => l[(l.IndexOf(':') + 1)..]))
                            : lemma.All(ch => ch < 128) ? lemma : "";
                        var parts = (r.Get("morph") ?? "").Contains('/') || lemma.Contains('/');
                        act = "w:" + string.Join(' ', Strongs(numbers.Replace('/', ' '), letter)) + (parts ? " /" : "");
                        c.OpenWord();
                        break;
                    }
                    case "q":
                    {
                        var marker = r.Get("marker"); var jesus = (r.Get("who") ?? "").Contains("Jesus", StringComparison.OrdinalIgnoreCase);
                        var ends = r.Get("eID") is not null && r.Get("sID") is null;
                        if (ends) { if (jesus || _jesus && r.Get("who") is null && marker is null) { _jesus = false; c.Jesus(false); } c.Text(marker ?? ""); break; }
                        c.Text(marker ?? "");
                        if (jesus) { _jesus = true; c.Jesus(true); if (!r.IsEmpty) act = "jesus"; }
                        break;
                    }
                    case "l":
                        if (r.Get("eID") is not null) c.Gap(); else c.Line(Num(r.Get("level") ?? "1"));
                        break;
                    case "lb" or "p" or "lg" or "item" or "cell" or "row" or "list": c.Gap(); break;
                    case "figure": r.Skip(); continue;
                    case "milestone": if (r.Get("type") is "line" or "x-p") c.Gap(); break;
                }
                if (!r.IsEmpty) open.Push((name, act));
            }
            foreach (var o in open) { if (o.Do == "jesus") { _jesus = false; c.Jesus(false); } else if (o.Do.StartsWith("w:", StringComparison.Ordinal)) c.CloseWord([]); }
            if (!entry) { Finish(); if (r.Unclosed > 0) c.Log.Add(ImportLog.Kind.Truncated); }
        }

        static string Text(string s) => Whitespace().Replace(s, " ").Trim();

        void Book(string osis)
        {
            var id = BookFromName(osis) ?? BookNames.Find(osis) ?? Collector.Unknown(osis);
            if (id == _book) return;
            Finish();
            _book = id; _chapter = _verse = 0;
        }

        void Chapter(int n) { if (n != _chapter) { EndVerse(); _chapter = n; _verse = 0; if (_jesus) _jesus = false; } }

        void EndVerse() => c.End();

        void Verse(string ids, string? n)
        {
            var all = ids.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => (x.Contains(':') ? x[(x.IndexOf(':') + 1)..] : x).Split('!')[0].Split('-')).SelectMany(x => x).Select(x => x.Split('.')).Where(x => x.Length >= 3).ToList();
            int from, to = 0;
            if (all.Count > 0)
            {
                Book(all[0][0]); Chapter(Num(all[0][1])); from = Num(Digits(all[0][2]));
                if (all.Count > 1 && all[^1][1] == all[0][1]) to = Num(Digits(all[^1][2]));
            }
            else (from, to) = VerseNumbers(n);
            if (_book is null) { c.End(); return; }
            if (from == 0) { if (ids.Length > 0 && !ids.EndsWith(".0", StringComparison.Ordinal)) c.Log.Add(ImportLog.Kind.BadNumber, ids, _book, _chapter); c.End(); return; }
            _verse = from;
            c.Begin(_book, _chapter, from, to > from ? to : 0);
            foreach (var h in _pending) c.Heading(_book, _chapter, from, h);
            _pending.Clear();
            if (_jesus) c.Jesus(true);
        }

        static string Digits(string s) { var i = 0; while (i < s.Length && char.IsDigit(s[i])) i++; return s[..i]; }

        void Finish() { c.End(); _pending.Clear(); }
    }

    // ---- USFX: USFM as XML -----------------------------------------------------------------------------------------------------

    static void ReadUsfx(string xml, Collector c, Header head)
    {
        var r = new MarkupReader(xml);
        var s = new UsfmState(c);
        var paragraph = new Stack<string>();
        while (r.Read())
        {
            if (r.Type == MarkupReader.Node.Text) { if (!string.IsNullOrWhiteSpace(r.Value) || r.Value.IndexOf('\n') < 0) s.Text(r.Value); continue; }
            var name = r.Name;
            if (r.Type == MarkupReader.Node.End) { if (name is "f" or "x" or "ef" or "fe") s.EndNote(); else if (name is "wj") s.Close("wj"); else if (Array.IndexOf(CharNames, name) >= 0) s.Close(name); continue; }
            switch (name)
            {
                case "languagecode": head.Language ??= LanguageOf(r.Skip()); break;
                case "book": s.Book(r.Get("id", "code") ?? ""); break;
                case "id" or "ide" or "rem" or "cl" or "cp" or "generated" or "fig" or "ref" when name != "ref": r.Skip(); break;
                case "h" or "toc": { var level = r.Get("level"); s.Paragraph(name == "h" ? "h" : "toc" + (level ?? "1"), true); break; }
                case "c": s.Chapter(Num(r.Get("id") ?? "")); if (!r.IsEmpty) r.Skip(); break;
                case "v": s.Verse(r.Get("id") ?? r.Get("bcv")?.Split('.')[^1] ?? ""); break;
                case "ve": break;
                case "f" or "x" or "ef" or "fe": s.Note(name); if (r.IsEmpty) s.EndNote(); break;
                case "w": { var strong = r.Get("s", "strong"); var text = r.Skip(); s.Text(text, Strongs(strong)); break; }
                case "p" or "q" or "s" or "d" or "b" or "mt" or "sp" or "ms" or "tr" or "r" or "mr" or "tc" or "th" or "li":
                {
                    var style = r.Get("style", "sfm") ?? name;
                    var level = r.Get("level");
                    if (style is "q" or "s" && level is { Length: 1 }) style += level;
                    s.Paragraph(style.ToLowerInvariant(), true);
                    break;
                }
                default: if (!r.IsEmpty && Array.IndexOf(CharNames, name) >= 0) s.Open(name); break;
            }
        }
        s.Finish();
        if (r.Unclosed > 0) c.Log.Add(ImportLog.Kind.Truncated);
    }

    // ---- Zefania, OpenSong, Beblia and everything that is built like them --------------------------------------------------------

    // the numbers Zefania modules give the late books
    static string? LateBook(int number) => number switch { 67 => "JDT", 68 => "WIS", 69 => "TOB", 70 => "SIR", 71 => "BAR", 72 => "1MA", 73 => "2MA", 74 => "DAG", 75 => "ESG", 76 => "MAN", 77 => "ESG", _ => null };

    static readonly HashSet<string> XmlBooks = ["biblebook", "book", "b", "buch", "livre", "libro", "div0"], XmlChapters = ["chapter", "c", "chap", "kapitel", "capitulo", "chapitre"],
        XmlVerses = ["vers", "verse", "v", "ver", "versiculo", "verset"];

    static void ReadBookXml(string xml, Collector c, Header head, string? language)
    {
        var r = new MarkupReader(xml);
        string? book = null; var bookName = ""; int bookIndex = 0, chapter = 0, verse = 0; var seen = new HashSet<string>();
        var names = XmlBookName().Matches(xml).Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value));
        var resolver = new BookResolver(language, names);
        var pending = new List<string>();
        var styles = new Stack<bool>();
        var numbers = new Stack<List<string>>();   // of the open words
        var milestone = false; bool? milestones = null;
        while (r.Read())
        {
            var name = r.Name;
            if (r.Type == MarkupReader.Node.Text)
            {
                if (c.IsOpen) Inline(c, r.Value, book!, chapter, verse, plainOnly: true);
                else if (book is not null && chapter > 0 && verse > 0 && r.Value.Any(TextRepair.IsLetter)) c.Log.Add(ImportLog.Kind.TextOutside, r.Value.Trim(), book, chapter, verse);
                continue;
            }
            if (r.Type == MarkupReader.Node.End)
            {
                if (XmlVerses.Contains(name) && !milestone) c.End();
                else if (XmlChapters.Contains(name)) c.End();
                else if (name == "style" && styles.Count > 0) { if (styles.Pop() && !styles.Contains(true)) c.Jesus(false); }
                else if (name is "gr" or "w" && c.IsOpen) c.CloseWord(numbers.Count > 0 ? numbers.Pop() : []);
                continue;
            }
            if (!c.IsOpen && XmlBooks.Contains(name) && !(name == "b" && r.Attributes.IndexOf('=') < 0))
            {
                bookIndex++; chapter = verse = 0; pending.Clear(); styles.Clear();
                var number = Num(r.Get("bnumber", "number", "num", "nr", "bookid", "n") ?? "");
                var named = new[] { r.Get("osisID"), r.Get("code"), r.Get("bname"), r.Get("name"), r.Get("title"), r.Get("n"), r.Get("id"), r.Get("bsname"), r.Get("abbr", "abbreviation", "shortname", "short") }
                    .Where(x => !string.IsNullOrWhiteSpace(x) && x.Any(TextRepair.IsLetter) && x.Trim().ToLowerInvariant() is not ("n.a" or "n.a." or "n/a" or "unknown" or "none" or "null")).Select(x => x!).ToList();
                bookName = named.FirstOrDefault() ?? number.ToString();
                book = number is >= 1 and <= 66 ? BookData.UsfmIds[number - 1] : null;
                // a number outside the 66 says little: the name counts, then the list Zefania uses; without a number the name
                foreach (var x in named) book ??= resolver.Find(x);
                book ??= LateBook(number);
                if (book is null && named.Count == 0 && r.Get("bnumber", "number", "num", "nr", "bookid", "bname", "name") is null) book = bookIndex <= 66 ? BookData.UsfmIds[bookIndex - 1] : null;
                // a number that was there before: the file counts wrongly, its name or its shape tells the book
                if (book is not null && !seen.Add(book)) book = named.Select(resolver.Find).FirstOrDefault(x => x is not null && seen.Add(x));
                book ??= Collector.Unknown(bookName + "\u0001" + bookIndex);
                if (book[0] != '?' && (r.Get("bname") ?? r.Get("name") ?? (r.Get("n") is { } n0 && n0.Any(TextRepair.IsLetter) ? n0 : null)) is { } title) c.Title(book, title);
                continue;
            }
            if (!c.IsOpen && XmlChapters.Contains(name)) { chapter = PlaceNumber(r.Get("cnumber", "number", "num", "nr", "n", "id", "name", "osisID")) is var n and > 0 ? n : chapter + 1; verse = 0; continue; }
            if (XmlVerses.Contains(name) && (r.Attributes.Contains('=') || !c.IsOpen) && r.Get("eid") is null)
            {
                // "verse per line": <v b="GEN" c="1" v="1">
                if (r.Get("b", "book") is { } b && r.Get("c", "chapter") is { } ch) { book = (Num(b) > 0 ? NumberedBook(Num(b)) : resolver.Find(b)) ?? Collector.Unknown(b); chapter = Num(ch); }
                var said = r.Get("vnumber", "number", "num", "nr", "n", "v", "id", "name", "osisID");
                var (from, to) = VerseNumbers(said);
                if (from == 0 && said is not null) { var place = PlaceOf().Match(said); if (place.Success) { from = Num(place.Groups["v"].Value); if (chapter == 0) chapter = Num(place.Groups["c"].Value); book ??= resolver.Find(place.Groups["b"].Value); } }
                if (from == 0 && said is null) from = verse + 1;
                if (to == 0) to = Num(r.Get("e", "end", "t") ?? "");
                milestone = r.IsEmpty;
                book ??= Collector.Unknown("");
                if (chapter == 0) chapter = 1;
                if (from == 0) { c.Log.Add(ImportLog.Kind.BadNumber, said ?? "", book, chapter); c.End(); continue; }
                // an empty verse with an end tag right behind it and one without text look the same; only a file made of milestones has its text behind them
                if (milestone && !(milestones ??= MilestoneFile(xml))) { verse = from; continue; }
                verse = from; styles.Clear(); numbers.Clear();
                c.Begin(book, chapter, from, to > from ? to : 0, row: true);
                foreach (var h in pending) c.Heading(book, chapter, from, h);
                pending.Clear();
                continue;
            }
            switch (name)
            {
                case "xmlbible" or "bible" or "osis" or "xml" or "bibel": head.Name ??= r.Get("biblename", "translation", "title", "name", "version"); head.Language ??= LanguageOf(r.Get("language", "lang")); head.Short ??= r.Get("abbreviation", "abbrev", "short"); break;
                case "title" when book is null: head.Name = Unless(head.Name, r.Skip()); break;
                case "identifier" when book is null: head.Short ??= r.Skip(); break;
                case "language" when book is null: head.Language ??= LanguageOf(r.Skip()); break;
                case "information" or "metadata" or "header" or "bible-info": break;
                case "description" or "creator" or "publisher" or "subject" or "contributors" or "rights" or "source" or "date" or "coverage" or "format" or "type" or "relation" when book is null: r.Skip(); break;
                case "note" or "fn" or "footnote" or "f" or "rf":
                {
                    var type = r.Get("type") ?? ""; var text = r.Skip();
                    if (!c.IsOpen) break;
                    if (type.StartsWith("x-strong", StringComparison.OrdinalIgnoreCase) || type.Contains("cross", StringComparison.OrdinalIgnoreCase)) { c.LeftOut(); c.Log.Add(ImportLog.Kind.CrossReferences); }
                    else c.Note(text);
                    break;
                }
                case "xref" or "x" or "ref" or "crossref" or "reflink": r.Skip(); if (c.IsOpen) c.LeftOut(); c.Log.Add(ImportLog.Kind.CrossReferences); break;
                case "caption" or "prolog" or "heading" or "title" or "s" or "h1" or "h2" or "h3" or "subtitle":
                {
                    if (name is "s" && c.IsOpen) { c.CloseWord(Strongs(r.Skip(), Letter(book))); break; }
                    var at = Num(r.Get("vref") ?? ""); var text = r.Skip(" ");
                    if (book is null || chapter == 0) break;
                    if (at > 0) c.Heading(book, chapter, at, text); else if (c.IsOpen) c.Heading(book, chapter, verse, text); else pending.Add(text);
                    break;
                }
                case "remark" or "media" or "figure" or "audio": r.Skip(); break;
                case "gr" or "w":
                    if (r.IsEmpty || !c.IsOpen) break;
                    c.OpenWord();
                    numbers.Push(Strongs(r.Get("str", "s", "strong", "strongs", "lemma"), Letter(book)));
                    break;
                case "style":
                {
                    if (r.IsEmpty) break;
                    var red = IsRedColor(CssColor(r.Get("css", "style"))) || r.Get("fs", "class") is { } fs && JesusClass().IsMatch(fs);
                    if (red && !styles.Contains(true)) c.Jesus(true);
                    styles.Push(red);
                    break;
                }
                case "wj" or "j" or "red": if (!r.IsEmpty) { c.Jesus(true); c.Text(r.Skip()); c.Jesus(false); } break;
                case "br" or "p" or "pb" or "lb" or "div" or "l" or "q" or "row" or "cell": if (c.IsOpen) c.Gap(); break;
                case "sup" or "super": { var t = r.Skip(); if (c.IsOpen && t.Trim().Length > 3) c.Text(t); else if (c.IsOpen) c.LeftOut(); break; }
            }
        }
        c.End();
        if (r.Unclosed > 0) c.Log.Add(ImportLog.Kind.Truncated);

        static string? Unless(string? old, string found) => string.IsNullOrWhiteSpace(found) ? old : old is null || old.Length < 4 ? found : old;
        static char Letter(string? book) => book is not null && BookData.IsOld(book) ? 'H' : 'G';
    }

    static int PlaceNumber(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0;
        var m = LastNumber().Match(s);
        return m.Success ? Num(m.Groups[1].Value) : 0;
    }

    /// <summary>True when verses in this file are only marked where they begin (&lt;v n="1"/&gt;text).</summary>
    static bool MilestoneFile(string xml)
    {
        var part = xml.AsSpan(0, Math.Min(xml.Length, 400_000));
        int empty = 0, whole = 0;
        foreach (var m in VerseTag().EnumerateMatches(part)) if (part[m.Index + m.Length - 2] == '/') empty++; else whole++;
        return empty > whole;
    }

    [GeneratedRegex(@"<v(?:ers|erse|er)?\s[^<>]*>", RegexOptions.IgnoreCase)] private static partial Regex VerseTag();
    [GeneratedRegex(@"(\d{1,3})\D*$")] private static partial Regex LastNumber();
    [GeneratedRegex(@"^\s*(?:b\.)?(?<b>.{2,40}?)[\s._]+(?<c>\d{1,3})[:.,_\s](?<v>\d{1,3})")] private static partial Regex PlaceOf();
    [GeneratedRegex(@"\s(?:bname|name|n)\s*=\s*[""']([^""'\d]{0,3}\d?[^""'<>]*[\p{L}\p{Cs}][^""'<>]*)[""']", RegexOptions.IgnoreCase)] private static partial Regex XmlBookName();
}
