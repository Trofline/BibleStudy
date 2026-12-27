using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace BibleStudy.Core.Import;

/// <summary>
/// Readers for Bible texts in ordinary book and document formats (EPUB, Word, OpenDocument, RTF, FictionBook, PDF, web pages).
/// Each one turns the file into plain lines – headings as "#" lines, verse numbers as &lt;sup&gt; – and hands them to the Markdown reader,
/// which recognises books, chapters and verses. Files with a copy protection (DRM) are refused, never opened: BibleStudy does not
/// remove copy protection. Whether you may use a file in this way is your own responsibility.
/// </summary>
public static partial class BibleImporters
{
    /// <summary>Raised for protected files; the message is shown to the user.</summary>
    public static InvalidDataException Protected() => new(L("Diese Datei ist kopiergeschützt (DRM). BibleStudy liest keine geschützten Dateien und entfernt keinen Kopierschutz. Besorge dir die Datei ohne Kopierschutz oder frage den Verlag danach."));

    /// <summary>Kindle and similar formats: nearly always protected, and not supported.</summary>
    public static NotSupportedException ProtectedFormat(string ext) => new(L("{0}-Dateien sind in der Regel kopiergeschützt und werden nicht unterstützt. Besorge dir den Text als EPUB, Word- oder PDF-Datei ohne Kopierschutz.", ext.TrimStart('.').ToUpperInvariant()));

    // ---- web pages and EPUB -------------------------------------------------------------------------------------------

    [GeneratedRegex(@"<(script|style|head)\b.*?</\1\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase)] private static partial Regex HtmlHidden();
    [GeneratedRegex(@"<h[1-6]\b[^>]*>(.*?)</h[1-6]\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase)] private static partial Regex HtmlHeading();
    [GeneratedRegex(@"<span\b[^>]*class=""[^""]*(?:verse|vers|versenum|v-num|vnum)[^""]*""[^>]*>\s*(\d{1,3})\s*</span>", RegexOptions.Singleline | RegexOptions.IgnoreCase)] private static partial Regex HtmlVerseSpan();
    [GeneratedRegex(@"</?(?:p|div|br|li|tr|blockquote|section|article)\b[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex HtmlBreak();
    [GeneratedRegex(@"<(?!/?sup\b)[^>]+>", RegexOptions.IgnoreCase)] private static partial Regex HtmlOtherTags();

    /// <summary>HTML as lines: headings become "# …", marked verse numbers become &lt;sup&gt;n&lt;/sup&gt;, blocks become lines.</summary>
    public static IEnumerable<string> HtmlToLines(string html)
    {
        var s = MarkJesusInHtml(HtmlHidden().Replace(html, " "));   // red-letter spans (class "wj", red color) → Jesus markers
        s = HtmlHeading().Replace(s, m => "\n# " + HtmlOtherTags().Replace(m.Groups[1].Value, "").Replace("<sup>", "").Replace("</sup>", "") + "\n");
        s = HtmlVerseSpan().Replace(s, "<sup>$1</sup>");
        s = HtmlBreak().Replace(s, "\n");
        s = HtmlOtherTags().Replace(s, "");
        s = WebUtility.HtmlDecode(s);
        return s.Split('\n').Select(l => Whitespace().Replace(l, " ").Trim()).Where(l => l.Length > 0);
    }

    /// <summary>Plain lines that stand alone and name a book or a chapter ("Genesis", "Kapitel 3", "Psalm 23") become headings, so documents without heading styles can be read.</summary>
    public static IEnumerable<string> PromoteHeadings(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            if (line.StartsWith('#') || line.Length > 40 || line.Length == 0) { yield return line; continue; }
            var plain = line.Trim().TrimEnd(':');
            var isBook = BookFromName(plain) is not null && !char.IsDigit(plain[^1]) || BookFromName(plain) is not null && plain.Any(TextRepair.IsLetter);
            var bookChapter = MdBookChapter().Match(plain);
            var isBookChapter = bookChapter.Success && BookFromName(bookChapter.Groups["b"].Value) is not null && bookChapter.Groups["b"].Value.Any(TextRepair.IsLetter);
            var isChapter = MdChapter().Match(plain) is { Success: true } && plain.Any(TextRepair.IsLetter);   // "Kapitel 3", not a bare number (that is a verse)
            yield return isBook || isBookChapter || isChapter ? "# " + plain : line;
        }
    }

    public static ParsedBible ReadEpub(string path, string languageCode)
    {
        var (title, language, pages) = EpubBook(path);
        var c = new Collector();
        var lines = HtmlBibleLines(pages).ToList();
        ReadLines(c, lines, GuessOf(lines, languageCode), LineStyle.Rich);
        return Finish(c, new Header { Name = title, Language = LanguageOf(language) }, path, languageCode);
    }

    /// <summary>The title and the text pages (HTML) of an EPUB in reading order. Copy-protected books are refused.</summary>
    public static (string? Title, List<string> Pages) EpubHtml(string path)
    {
        var (title, _, pages) = EpubBook(path);
        return (title, [.. pages.Select(p => p.Html)]);
    }

    static (string? Title, string? Language, List<(string Name, string Html)> Pages) EpubBook(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        if (zip.GetEntry("META-INF/rights.xml") is not null) throw Protected();
        if (zip.GetEntry("META-INF/encryption.xml") is { } enc)
        {
            // fonts may be obfuscated (that is not a copy protection); encrypted text pages are
            using var s = enc.Open();
            var doc = XDocument.Load(s);
            if (doc.Descendants().Where(e => e.Name.LocalName == "CipherReference").Select(e => (string?)e.Attribute("URI") ?? "").Any(u => !FontExtension().IsMatch(u))) throw Protected();
        }
        var pages = EpubPages(zip);
        if (pages.Count == 0) throw new InvalidDataException(L("In der EPUB-Datei wurden keine Textseiten gefunden."));
        return (EpubAbout(zip, "title"), EpubAbout(zip, "language"), [.. pages.Select(p => (p.FullName, ReadEntry(p)))]);
    }

    /// <summary>dc:title or dc:language of the package file, if there is one.</summary>
    static string? EpubAbout(ZipArchive zip, string what)
    {
        try
        {
            var container = zip.GetEntry("META-INF/container.xml");
            var opfPath = container is null ? null : (string?)XDocument.Parse(ReadEntry(container)).Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile")?.Attribute("full-path");
            if (opfPath is null || zip.GetEntry(opfPath) is not { } opf) return null;
            return XDocument.Parse(ReadEntry(opf)).Descendants().FirstOrDefault(e => e.Name.LocalName == what)?.Value.Trim() is { Length: > 0 } t ? t : null;
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or InvalidDataException) { return null; }
    }

    [GeneratedRegex(@"\.(ttf|otf|woff2?|eot)$", RegexOptions.IgnoreCase)] private static partial Regex FontExtension();

    /// <summary>The text pages of an EPUB in reading order (the spine of the package file); without a usable spine all pages by name.</summary>
    static List<ZipArchiveEntry> EpubPages(ZipArchive zip)
    {
        var all = zip.Entries.Where(e => Regex.IsMatch(e.FullName, @"\.(x?html?)$", RegexOptions.IgnoreCase)).ToList();
        try
        {
            var container = zip.GetEntry("META-INF/container.xml");
            var opfPath = container is null ? null : (string?)XDocument.Parse(ReadEntry(container)).Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile")?.Attribute("full-path");
            if (opfPath is not null && zip.GetEntry(opfPath) is { } opfEntry)
            {
                var opf = XDocument.Parse(ReadEntry(opfEntry));
                var dir = opfPath.Contains('/') ? opfPath[..(opfPath.LastIndexOf('/') + 1)] : "";
                var manifest = new Dictionary<string, string>();   // (badly made books use an id twice: the first one counts)
                foreach (var e in opf.Descendants().Where(e => e.Name.LocalName == "item")) manifest.TryAdd((string?)e.Attribute("id") ?? "", Uri.UnescapeDataString((string?)e.Attribute("href") ?? ""));
                // a page named with other capitals or another form of "ä" than the file has was left out, and its chapters with it, without a word
                ZipArchiveEntry? Page(string name) => zip.GetEntry(name) ?? zip.Entries.FirstOrDefault(e => string.Equals(e.FullName.Normalize(), name.Normalize(), StringComparison.OrdinalIgnoreCase));
                var ordered = new List<ZipArchiveEntry>();
                foreach (var itemref in opf.Descendants().Where(e => e.Name.LocalName == "itemref"))
                    if (manifest.TryGetValue((string?)itemref.Attribute("idref") ?? "", out var href) && Page(NormalizePath(dir + href.Split('#')[0])) is { } page && !ordered.Contains(page)) ordered.Add(page);
                if (ordered.Count > 0) return ordered;
            }
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or InvalidDataException) { /* damaged package file: fall back to the file names */ }
        return all.OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static string NormalizePath(string p)
    {
        var parts = new List<string>();
        foreach (var part in p.Split('/'))
            if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); } else if (part != "." && part.Length > 0) parts.Add(part);
        return string.Join('/', parts);
    }

    static string ReadEntry(ZipArchiveEntry e)
    {
        using var s = e.Open();
        return TextDecoder.Decode(ReadAll(s)).Text;
    }

    // ---- Word (.docx) and OpenDocument (.odt) ---------------------------------------------------------------------------

    public static ParsedBible ReadDocx(string path, string languageCode)
    {
        using var zip = ZipFile.OpenRead(path);
        var main = Materials.WordXml.MainPart(zip) ?? throw new InvalidDataException(L("Das ist keine gültige Word-Datei (.docx)."));
        var doc = Materials.WordXml.Load(zip.GetEntry(main)!);
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        var lines = new List<string>();
        // footnotes and endnotes keep their text in files of their own
        var notes = Materials.WordXml.Notes(zip);
        foreach (var p in doc.Descendants(w + "p"))
        {
            var style = (string?)p.Element(w + "pPr")?.Element(w + "pStyle")?.Attribute(w + "val") ?? "";
            var heading = style.Contains("eading", StringComparison.OrdinalIgnoreCase) || style.Contains("berschrift", StringComparison.OrdinalIgnoreCase) || style.Equals("Title", StringComparison.OrdinalIgnoreCase);
            var sb = new StringBuilder();
            foreach (var r in p.Descendants(w + "r").Where(r => r.Ancestors(w + "p").First() == p))   // (a text box holds paragraphs of its own: they come by themselves)
            {
                var sup = (string?)r.Element(w + "rPr")?.Element(w + "vertAlign")?.Attribute(w + "val") == "superscript";
                foreach (var kind in new[] { "footnote", "endnote" })
                    if (r.Element(w + (kind + "Reference")) is { } to) sb.Append(PdfBibleLayout.NoteOpen).Append(MarkedSign().Replace(notes.GetValueOrDefault(kind + (string?)to.Attribute(w + "id"), ""), "")).Append(PdfBibleLayout.NoteClose);
                var text = MarkedSign().Replace(string.Concat(r.Elements().Select(e => e.Name == w + "t" ? e.Value : e.Name == w + "tab" ? " " : e.Name == w + "br" ? "\n" : "")), "");
                if (text.Length == 0) continue;
                if (sup && HtmlNumber().IsMatch(text.Trim())) { sb.Append($"<sup>{text.Trim()}</sup> "); continue; }
                // red text (a red-letter edition): words of Jesus
                var red = IsRedColor((string?)r.Element(w + "rPr")?.Element(w + "color")?.Attribute(w + "val"));
                sb.Append(red ? JesusOpen + text + JesusClose : text);
            }
            // (a line break inside a paragraph: a new line of a text that was typed so)
            foreach (var part in sb.ToString().Split('\n'))
                if (Whitespace().Replace(part, " ").Trim() is { Length: > 0 } line) lines.Add(heading ? "# " + line : line);
        }
        return FromLines(lines, path, languageCode);
    }

    /// <summary>The Bible in the lines of a document.</summary>
    static ParsedBible FromLines(List<string> lines, string path, string languageCode)
    {
        var c = new Collector();
        ReadLines(c, lines, GuessOf(lines, languageCode), LineStyle.Rich);
        return Finish(c, new Header(), path, languageCode);
    }

    public static ParsedBible ReadOdt(string path, string languageCode)
    {
        using var zip = ZipFile.OpenRead(path);
        if (zip.GetEntry("META-INF/manifest.xml") is { } mf && ReadEntry(mf).Contains("encryption-data", StringComparison.OrdinalIgnoreCase)) throw Protected();
        var entry = zip.GetEntry("content.xml") ?? throw new InvalidDataException(L("Das ist keine gültige OpenDocument-Datei (.odt)."));
        var doc = XDocument.Parse(ReadEntry(entry));
        XNamespace text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0", style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
        var superscript = doc.Descendants(style + "style")
            .Where(s => ((string?)s.Element(style + "text-properties")?.Attribute(style + "text-position") ?? "").StartsWith("super"))
            .Select(s => (string?)s.Attribute(style + "name") ?? "").ToHashSet();
        string Inline(XElement e)
        {
            var sb = new StringBuilder();
            foreach (var n in e.Nodes())
                if (n is XText t) sb.Append(t.Value);
                else if (n is XElement x)
                {
                    if (x.Name == text + "s") sb.Append(' ');
                    else if (x.Name == text + "line-break" || x.Name == text + "tab") sb.Append(' ');
                    else if (x.Name == text + "span")
                    {
                        var inner = Inline(x);
                        sb.Append(superscript.Contains((string?)x.Attribute(text + "style-name") ?? "") && inner.Trim().All(char.IsDigit) && inner.Trim().Length > 0 ? $"<sup>{inner.Trim()}</sup> " : inner);
                    }
                    else if (x.Name == text + "note") sb.Append(PdfBibleLayout.NoteOpen).Append(MarkedSign().Replace(string.Join(" ", x.Descendants(text + "note-body").Descendants(text + "p").Select(p => p.Value)), "")).Append(PdfBibleLayout.NoteClose);
                    else sb.Append(Inline(x));
                }
            return sb.ToString();
        }
        var lines = new List<string>();
        foreach (var e in doc.Descendants().Where(e => (e.Name == text + "p" || e.Name == text + "h") && !e.Ancestors(text + "note").Any()))   // footnote paragraphs are not text
        {
            var line = Whitespace().Replace(Inline(e), " ").Trim();
            if (line.Length > 0) lines.Add(e.Name == text + "h" ? "# " + line : line);
        }
        return FromLines(lines, path, languageCode);
    }

    // ---- FictionBook (.fb2) -------------------------------------------------------------------------------------------

    /// <summary>The lines of a FictionBook in the order of the book: titles as headings, notes (a body of their own) at the place that leads to them.</summary>
    public static List<string> Fb2ToLines(XDocument doc)
    {
        var lines = new List<string>();
        static string Id(XElement e) => e.Attribute("id")?.Value ?? "";
        static bool OfNotes(XElement body) => body.Attribute("name")?.Value is "notes" or "footnotes" or "comments";
        var notes = doc.Descendants().Where(e => e.Name.LocalName == "body" && OfNotes(e)).Descendants().Where(e => e.Name.LocalName == "section" && Id(e).Length > 0).GroupBy(Id)
            .ToDictionary(g => g.Key, g => Whitespace().Replace(string.Join(" ", g.First().Elements().Where(x => x.Name.LocalName != "title").Select(x => x.Value)), " ").Trim());
        void Text(XElement e, StringBuilder sb)
        {
            foreach (var node in e.Nodes())
            {
                if (node is XText t) sb.Append(MarkedSign().Replace(t.Value, ""));
                else if (node is XElement x)
                {
                    if (x.Name.LocalName == "sup") sb.Append("<sup>").Append(x.Value.Trim()).Append("</sup> ");
                    else if (x.Name.LocalName == "note" || x.Name.LocalName == "a" && (x.Attribute("type")?.Value == "note" || x.Value.Trim().Length < 6 && !x.Value.Any(TextRepair.IsLetter)))
                        sb.Append(PdfBibleLayout.NoteOpen).Append(notes.GetValueOrDefault(x.Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value.TrimStart('#') ?? "") ?? "").Append(PdfBibleLayout.NoteClose);
                    else { Text(x, sb); if (x.Name.LocalName is "p" or "v") sb.Append(' '); }
                }
            }
        }
        void Walk(XElement e)
        {
            foreach (var x in e.Elements())
            {
                var name = x.Name.LocalName;
                if (name == "body" && OfNotes(x) || name is "description" or "binary" or "stylesheet") continue;
                if (name is not ("p" or "v" or "subtitle" or "title" or "td" or "th" or "text-author")) { Walk(x); continue; }
                var sb = new StringBuilder(); Text(x, sb);
                var line = Whitespace().Replace(sb.ToString(), " ").Trim();
                if (line.Length > 0) lines.Add(name is "subtitle" or "title" ? "# " + line : line);
            }
        }
        if (doc.Root is not null) Walk(doc.Root);
        return lines;
    }

    // ---- RTF ---------------------------------------------------------------------------------------------------------------

    static readonly HashSet<string> RtfSkip = ["fonttbl", "colortbl", "stylesheet", "info", "pict", "header", "headerl", "headerr", "headerf", "footer", "footerl", "footerr", "footerf", "object", "listtable", "listoverridetable", "generator", "xmlnstbl", "themedata", "datastore", "latentstyles", "rsidtbl", "bkmkstart", "bkmkend", "fldinst", "pgdsctbl"];

    /// <summary>Text of an RTF file: paragraphs as lines, superscript digits as &lt;sup&gt;; special characters (\'e4, \u228) are decoded in the character set of their font.
    /// <paramref name="notes"/>: footnotes stay at their place, between the marks of a note.</summary>
    public static IEnumerable<string> RtfToLines(string rtf, bool notes = false)
    {
        var page = RtfAnsiPage().Match(rtf) is { Success: true } a ? Num(a.Groups[1].Value) : 1252;
        // the fonts and their character sets ("{\f1\fcharset204 …}")
        var fonts = new Dictionary<string, int>();
        foreach (Match f in RtfFont().Matches(rtf.Length > 400_000 ? rtf[..400_000] : rtf)) fonts.TryAdd(f.Groups[1].Value, RtfCharset(Num(f.Groups[2].Value), page));
        var lines = new List<string>(); var sb = new StringBuilder();
        var now = (Skip: false, Hidden: false, Super: false, Page: page, Uc: 1); var stack = new Stack<(bool Skip, bool Hidden, bool Super, int Page, int Uc)>();
        var bytes = new List<byte>(); var raised = new StringBuilder(); var depthOfNote = -1; var jump = 0;
        void Raised() { if (raised.Length == 0) return; var t = raised.ToString(); raised.Clear(); if (depthOfNote < 0 && HtmlNumber().IsMatch(t.Trim())) sb.Append("<sup>").Append(t.Trim()).Append("</sup> "); else if (t.Trim().Length > 3 || depthOfNote >= 0) sb.Append(t); }
        void Put(string t) { if (now.Skip || now.Hidden) return; if (now.Super) { raised.Append(t); return; } Raised(); sb.Append(t); }
        void Bytes() { if (bytes.Count == 0) return; var t = CodePage(now.Page).GetString([.. bytes]); bytes.Clear(); Put(t); }
        void Flush() { Raised(); var l = Whitespace().Replace(sb.ToString(), " ").Trim(); if (l.Length > 0) lines.Add(l); sb.Clear(); }
        for (var i = 0; i < rtf.Length; i++)
        {
            var ch = rtf[i];
            if (ch == '\\' && i + 3 < rtf.Length && rtf[i + 1] == '\'' && Uri.IsHexDigit(rtf[i + 2]) && Uri.IsHexDigit(rtf[i + 3]))
            { if (jump > 0) jump--; else bytes.Add(Convert.ToByte(rtf.Substring(i + 2, 2), 16)); i += 3; continue; }
            if (ch is '\r' or '\n') continue;
            // the second byte of an East Asian character may be written as a plain letter
            if (bytes.Count % 2 == 1 && now.Page is 932 or 936 or 949 or 950 && ch is not ('\\' or '{' or '}') && ch >= '@') { bytes.Add((byte)ch); continue; }
            Bytes();
            if (ch == '{') { stack.Push(now); continue; }
            if (ch == '}')
            {
                if (stack.Count == depthOfNote) { Raised(); sb.Append(PdfBibleLayout.NoteClose); depthOfNote = -1; }
                if (stack.Count > 0) now = stack.Pop();
                jump = 0;
                continue;
            }
            if (ch != '\\' || i + 1 >= rtf.Length) { if (jump > 0) jump--; else Put(ch.ToString()); continue; }
            var n = rtf[i + 1];
            if (!char.IsAsciiLetter(n))
            {
                i++;
                if (n is '\\' or '{' or '}') Put(n.ToString()); else if (n == '~') Put(" "); else if (n == '_') Put("-"); else if (n is '\r' or '\n' && !now.Skip) Flush();
                else if (n == '*' && !(notes && string.CompareOrdinal(rtf, i + 1, "\\footnote", 0, 9) == 0)) now.Skip = true;
                continue;
            }
            var m = RtfWord().Match(rtf, i); i += m.Length - 1;
            var word = m.Groups[1].Value; var arg = m.Groups[2].Value;
            if (word == "footnote" && !now.Skip) { if (notes) { Raised(); sb.Append(PdfBibleLayout.NoteOpen); depthOfNote = stack.Count; now.Super = false; } else now.Skip = true; }
            else if (RtfSkip.Contains(word)) now.Skip = true;
            else switch (word)
            {
                case "par" or "line" or "sect" or "page" or "row": if (!now.Skip) { if (depthOfNote >= 0) sb.Append(' '); else Flush(); } break;
                case "tab" or "cell": Put(" "); break;
                case "super": now.Super = arg != "0"; break;
                case "nosupersub": now.Super = false; break;
                case "plain": now.Super = now.Hidden = false; break;
                case "v": now.Hidden = arg != "0"; break;   // hidden text
                case "f": now.Page = fonts.GetValueOrDefault(arg, page); break;
                case "uc": now.Uc = Num(arg); break;
                case "u":
                {
                    // characters outside the basic plane come as two \u codes (a surrogate pair); each half is passed on as it is
                    var code = int.TryParse(arg, out var x) ? x < 0 ? x + 65536 : x : 0;
                    if (code is > 0 and <= 0xFFFF) Put(((char)code).ToString());
                    jump = now.Uc;
                    if (i + 1 < rtf.Length && (rtf[i + 1] is '{' or '}' || rtf[i + 1] == '\\' && !(i + 2 < rtf.Length && rtf[i + 2] == '\''))) jump = 0;
                    break;
                }
                case "lquote": Put("‘"); break; case "rquote": Put("’"); break; case "ldblquote": Put("“"); break; case "rdblquote": Put("”"); break;
                case "emdash": Put("—"); break; case "endash": Put("–"); break; case "bullet": Put("•"); break; case "zwj": Put("\u200D"); break; case "zwnj": Put("\u200C"); break;
            }
        }
        Bytes(); Flush();
        return lines;
    }

    static int RtfCharset(int charset, int page) => charset switch { 128 => 932, 129 => 949, 134 => 936, 136 => 950, 161 => 1253, 162 => 1254, 163 => 1258, 177 => 1255, 178 => 1256, 186 => 1257, 204 => 1251, 222 => 874, 238 => 1250, 0 => 1252, _ => page };
    [GeneratedRegex(@"\\ansicpg(\d+)")] private static partial Regex RtfAnsiPage();
    [GeneratedRegex(@"\{\\f(\d+)(?:\\(?!fcharset)[a-z*]+-?\d* ?|\{[^{}]*\})*\\fcharset(\d+)")] private static partial Regex RtfFont();

    // ---- PDF ---------------------------------------------------------------------------------------------------------------

    public static ParsedBible ReadPdf(string path, string languageCode)
    {
        var lines = new List<string>();
        try
        {
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(path);
            if (pdf.IsEncrypted) throw Protected();   // not opened even when it could be: that would be removing a protection
            // a printed Bible (columns, running heads, verse numbers in a bold small font) is read by its layout first
            // words that touch although the PDF keeps them apart ("kön nen") are one word again before the layout is read
            var layout = PdfBibleLayout.ReadFull(pdf.GetPages().Select(p => new PdfPageWords(p.Width, PdfBibleLayout.JoinTightWords(p.GetWords().Where(w => w.Letters.Count > 0).Select(w =>
            {
                var f = w.Letters[0].FontName ?? "";
                return (new PdfWord(w.Text, w.BoundingBox.Left, w.BoundingBox.Bottom, w.Letters[0].PointSize,
                    f.Contains("Semibold", StringComparison.OrdinalIgnoreCase) || f.Contains("Bold", StringComparison.OrdinalIgnoreCase),
                    f.Contains("Italic", StringComparison.OrdinalIgnoreCase) || f.Contains("Oblique", StringComparison.OrdinalIgnoreCase)),
                    w.Letters.Min(l => l.GlyphRectangle.Left), w.Letters.Max(l => l.GlyphRectangle.Right));
            }).ToList()))), BookFromName);
            if (layout is not null)
            {
                var c = new Collector();
                foreach (var (b, ch, v, t) in layout.Verses) c.Add(b, ch, v, t);
                foreach (var (b, ch, v, t) in layout.Headings) c.Heading(b, ch, v, t);
                foreach (var (b, ch, v, letter, t) in layout.Notes) c.Note(b, ch, v, letter, t);
                return Finish(c, new Header(), path, languageCode);
            }
            foreach (var page in pdf.GetPages())
                // the words of a page as lines: same baseline = same line, top to bottom, left to right
                foreach (var row in page.GetWords().GroupBy(w => Math.Round(w.BoundingBox.Bottom / 3)).OrderByDescending(g => g.Key))
                {
                    var line = string.Join(" ", row.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text)).Trim();
                    if (line.Length > 0) lines.Add(line);
                }
        }
        catch (Exception ex) when (ex.GetType().Name.Contains("Encrypt", StringComparison.OrdinalIgnoreCase)) { throw Protected(); }
        return FromLines(lines, path, languageCode);
    }
}
