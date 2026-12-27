using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BibleStudy.Core.Import;
using static BibleStudy.Core.Loc;

namespace BibleStudy.Core.Materials;

/// <summary>What a block of a material is: a heading (levels 1–3), a paragraph, an item of a list, a row of a table, the start of a page or slide, a picture, or a line of the table of contents.</summary>
public enum BlockKind { Heading1, Heading2, Heading3, Paragraph, ListItem, TableRow, Page, Image, TocEntry }

/// <summary>A piece of text with its look (bold, italic).</summary>
public sealed record Span(string Text, bool Bold = false, bool Italic = false);

/// <param name="Anchors">Names of the bookmarks at this block (what a line of the table of contents jumps to).</param>
/// <param name="LinkTo">For a line of the table of contents: the bookmark it jumps to.</param>
/// <param name="Level">For a line of the table of contents: its level (1 = top).</param>
/// <param name="Page">For a PDF outline: the page it points to.</param>
/// <param name="Row">For a row of a table: its cells and the table it belongs to.</param>
public sealed record Block(BlockKind Kind, IReadOnlyList<Span> Spans, string? ImagePath = null, IReadOnlyList<string>? Anchors = null, string? LinkTo = null, int Level = 0, int Page = 0, TableRowInfo? Row = null)
{
    public bool IsHeading => Kind is BlockKind.Heading1 or BlockKind.Heading2 or BlockKind.Heading3;
    public int HeadingLevel => Kind switch { BlockKind.Heading1 => 1, BlockKind.Heading2 => 2, BlockKind.Heading3 => 3, _ => 0 };
    public string Text => string.Concat(Spans.Select(s => s.Text));
    public static Block Of(BlockKind kind, string text) => new(kind, [new Span(text)]);
}

/// <summary>A file of the materials folder as the program shows it: its blocks, or why it cannot be shown here.</summary>
/// <param name="Unread">The file could not be opened (locked, no rights): worth another try, unlike one that holds no text.</param>
public sealed record MaterialDoc(string Path, IReadOnlyList<Block> Blocks, string? Problem = null, bool Unread = false);

/// <summary>
/// Reads the documents of a Bible study (Word, OpenDocument, RTF, PDF, PowerPoint, web pages, Markdown, text and pictures) into simple blocks,
/// so they can be read inside the program without opening Word. Only the text and its rough form are kept; for the exact layout the file can
/// still be opened with its own program.
/// </summary>
public static partial class MaterialReader
{
    public static readonly HashSet<string> Pictures = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };
    public static readonly HashSet<string> Readable = new(StringComparer.OrdinalIgnoreCase) { ".docx", ".doc", ".odt", ".rtf", ".pdf", ".pptx", ".txt", ".md", ".markdown", ".html", ".htm", ".csv", ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };
    /// <summary>Files listed in the materials (also those that only open in their own program, such as old .doc files).</summary>
    public static readonly HashSet<string> Listed = new(Readable.Concat([".doc", ".ppt", ".xls", ".xlsx", ".ods", ".odp", ".epub", ".mp3", ".mp4", ".m4a", ".wav"]), StringComparer.OrdinalIgnoreCase);

    public static bool CanShow(string path) => Readable.Contains(System.IO.Path.GetExtension(path));

    /// <summary>The files of a folder that belong in the list (hidden and temporary files of Office, such as ~$Datei.docx, are left out).</summary>
    public static List<string> Scan(string folder, bool subfolders, int max = 5000)
    {
        var list = new List<string>();
        if (!Directory.Exists(folder)) return list;
        var options = new EnumerationOptions { RecurseSubdirectories = subfolders, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        foreach (var f in Directory.EnumerateFiles(folder, "*", options))
        {
            var name = System.IO.Path.GetFileName(f);
            if (name.StartsWith("~$") || name.StartsWith('.') || !Listed.Contains(System.IO.Path.GetExtension(f))) continue;
            list.Add(f);
            if (list.Count >= max) break;
        }
        return list;
    }

    public static MaterialDoc Read(string path, string? mediaDir = null)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        try
        {
            if (Pictures.Contains(ext)) return new(path, [new Block(BlockKind.Image, [], path)]);
            var blocks = RealKind(path, ext) switch
            {
                ".docx" => ReadDocx(path, mediaDir),
                ".doc" => WordBinary.Read(path),
                ".odt" => ReadOdt(path, mediaDir),
                ".rtf" => BibleImporters.RtfToLines(Encoding.Latin1.GetString(Bytes(path))).Select(l => Block.Of(BlockKind.Paragraph, Clean(l))).ToList(),
                ".pdf" => ReadPdf(path),
                ".pptx" => ReadPptx(path, mediaDir),
                ".md" or ".markdown" => ReadMarkdown(TextOf(path)),
                ".html" or ".htm" => ReadHtml(TextOf(path)),
                ".txt" or ".csv" => ReadText(TextOf(path)),
                _ => null,
            };
            if (blocks is null) return new(path, [], L("Diese Datei kann nur mit ihrem eigenen Programm geöffnet werden."));
            if (blocks.Count == 0) return new(path, [], L("In dieser Datei steht kein Text, der sich hier zeigen lässt (vielleicht nur Bilder oder ein eingescanntes Dokument)."));
            return new(path, blocks);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Xml.XmlException or NotSupportedException)
        {
            return new(path, [], L("Die Datei lässt sich nicht lesen: {0}", ex.Message), Unread: ex is IOException or UnauthorizedAccessException);
        }
        catch (Exception ex) when (BibleImporters.IsDamage(ex))
        {
            return new(path, [], BibleImporters.Damaged(ex).Message);
        }
    }

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();

    /// <summary>Opens a file for reading also while Word or another program has it open for writing.</summary>
    static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    /// <summary>
    /// What a document really is. Many a ".doc" is a web page, an RTF or a newer Word file with the old ending; Word opens them all without a word.
    /// A Word file with a password is a container of the old kind around the locked text.
    /// </summary>
    static string RealKind(string path, string ext)
    {
        if (ext is not (".doc" or ".docx" or ".odt" or ".rtf")) return ext;
        var head = new byte[512]; int n;
        using (var s = Open(path)) n = s.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        if (n > 4 && head.AsSpan(0, 4).SequenceEqual("PK\u0003\u0004"u8))
        {
            using var zip = new ZipArchive(Open(path), ZipArchiveMode.Read);
            return WordXml.MainPart(zip) is not null ? ".docx" : zip.GetEntry("content.xml") is not null ? ".odt" : ext;
        }
        if (n > 8 && head.AsSpan(0, 8).SequenceEqual((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]))
        {
            if (Bytes(path).AsSpan().IndexOf(Encoding.Unicode.GetBytes("EncryptedPackage")) >= 0) throw new InvalidDataException(L("Die Datei ist mit einem Kennwort geschützt."));
            return ".doc";
        }
        var start = Encoding.Latin1.GetString(head, 0, n).Replace("\0", "").TrimStart('\u00EF', '\u00BB', '\u00BF', '\u00FF', '\u00FE', ' ', '\r', '\n', '\t');
        if (start.StartsWith("{\\rtf", StringComparison.Ordinal)) return ".rtf";
        return Regex.IsMatch(start, @"^(?:<!--.*?-->\s*|<\?xml[^>]*>\s*)*<(?:!doctype\s+html|html|head|body|meta)\b", RegexOptions.IgnoreCase | RegexOptions.Singleline) ? ".html" : ext;
    }

    static byte[] Bytes(string path)
    {
        using var file = Open(path);
        using var all = new MemoryStream();
        file.CopyTo(all);
        return all.ToArray();
    }

    /// <summary>The text of a plain file: by its byte order mark, else UTF-8; a file that is not UTF-8 comes from an old Windows program and is read as Windows-1252 (its umlauts became "�").</summary>
    public static string TextOf(string path) => TextOf(Bytes(path));

    /// <summary>UTF-8 or UTF-16 with its mark; else the encoding a web page names, else the one of Western Windows.</summary>
    public static string TextOf(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: true);
        try { return reader.ReadToEnd(); }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var named = Regex.Match(Encoding.Latin1.GetString(bytes, 0, Math.Min(bytes.Length, 2048)), @"(?:charset|encoding)\s*=\s*[""']?\s*(?<n>[\w-]+)", RegexOptions.IgnoreCase);
            if (named.Success && !named.Groups["n"].Value.StartsWith("utf", StringComparison.OrdinalIgnoreCase))
                try { return Encoding.GetEncoding(named.Groups["n"].Value).GetString(bytes); } catch (ArgumentException) { /* no such encoding */ }
            return Encoding.GetEncoding(1252).GetString(bytes);
        }
    }

    static readonly XNamespace Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>Office writes a text box or drawing twice, the second time for old programs: that one goes, or its words and pictures would stand here twice.</summary>
    internal static XDocument WithoutFallbacks(XDocument doc)
    {
        foreach (var second in doc.Descendants(Mc + "Fallback").ToList())
            if (second.Parent?.Elements(Mc + "Choice").Any(c => c.Descendants().Any(x => x.Name.LocalName is "txbxContent" or "blip" or "t")) == true) second.Remove();
        return doc;
    }

    /// <summary>Verse numbers that the Bible reader marks as &lt;sup&gt; are plain numbers here.</summary>
    static string Clean(string s) => Spaces().Replace(s.Replace("<sup>", "").Replace("</sup>", ""), " ").Trim();

    static List<Span> Merge(List<Span> spans)
    {
        var merged = new List<Span>();
        foreach (var s in spans)
        {
            if (s.Text.Length == 0) continue;
            if (merged.Count > 0 && merged[^1].Bold == s.Bold && merged[^1].Italic == s.Italic) merged[^1] = merged[^1] with { Text = merged[^1].Text + s.Text };
            else merged.Add(s);
        }
        if (merged.Count > 0) { merged[0] = merged[0] with { Text = merged[0].Text.TrimStart() }; merged[^1] = merged[^1] with { Text = merged[^1].Text.TrimEnd() }; }
        return merged.Where(s => s.Text.Length > 0).ToList();
    }

    static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    static readonly XNamespace PkgRel = "http://schemas.openxmlformats.org/package/2006/relationships";
    static readonly HashSet<string> ShowablePictures = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };

    /// <summary>The targets of the relations of a part (id → path in the package), e.g. "rId5" → "word/media/image1.png".</summary>
    static Dictionary<string, string> Relations(ZipArchive zip, string part)
    {
        var dir = part.Contains('/') ? part[..part.LastIndexOf('/')] : "";
        var rels = zip.GetEntry($"{dir}/_rels/{part[(dir.Length + 1)..]}.rels");
        var map = new Dictionary<string, string>();
        if (rels is null) return map;
        XDocument doc;
        using (var s = rels.Open()) doc = XDocument.Load(s);
        foreach (var r in doc.Descendants(PkgRel + "Relationship"))
        {
            var id = (string?)r.Attribute("Id"); var target = (string?)r.Attribute("Target");
            if (id is null || target is null || (string?)r.Attribute("TargetMode") == "External") continue;
            map[id] = Normalize(target.StartsWith('/') ? target[1..] : dir + "/" + target);
        }
        return map;
    }

    /// <summary>"word/../media/x.png" → "media/x.png".</summary>
    static string Normalize(string path)
    {
        var parts = new List<string>();
        foreach (var p in path.Split('/'))
            if (p == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else if (p is not ("" or ".")) parts.Add(p);
        return string.Join('/', parts);
    }

    /// <summary>Copies a picture out of the package into the folder for pictures; null when there is no folder or the format cannot be shown (EMF, WMF …).</summary>
    static Block? Picture(ZipArchive zip, string entryPath, string? mediaDir)
    {
        if (mediaDir is null || !ShowablePictures.Contains(System.IO.Path.GetExtension(entryPath)) || zip.GetEntry(entryPath) is not { } entry) return null;
        Directory.CreateDirectory(mediaDir);
        // one plain file name inside the folder: a name in the package like "..\..\x.png" or "C:\x.png" must not lead out of it
        var name = string.Concat(entryPath.Select(c => c is '/' or '\\' or ':' || System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var file = System.IO.Path.Combine(mediaDir, name);
        var inside = System.IO.Path.GetFullPath(mediaDir).TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
        if (!System.IO.Path.GetFullPath(file).StartsWith(inside, StringComparison.OrdinalIgnoreCase)) return null;
        if (!File.Exists(file)) entry.ExtractToFile(file, true);
        return new Block(BlockKind.Image, [], file);
    }

    // ---- Word -------------------------------------------------------------------------------------------------------------

    static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    public static List<Block> ReadDocx(string path, string? mediaDir = null)
    {
        using var zip = new ZipArchive(Open(path), ZipArchiveMode.Read);
        var part = WordXml.MainPart(zip) ?? throw new InvalidDataException(L("Das ist keine gültige Word-Datei (.docx)."));
        var doc = WordXml.Load(zip.GetEntry(part)!);
        var rels = Relations(zip, part);
        // a footnote stands in brackets where its number was, as in an OpenDocument file
        var notes = WordXml.Notes(zip);
        foreach (var to in doc.Descendants().Where(e => e.Name == W + "footnoteReference" || e.Name == W + "endnoteReference").ToList())
            if (notes.GetValueOrDefault(to.Name.LocalName[..^"Reference".Length] + (string?)to.Attribute(W + "id")) is { Length: > 0 } note) to.ReplaceWith(new XElement(W + "t", " (" + note + ")"));
        var body = doc.Root?.Element(W + "body");
        var blocks = new List<Block>();
        if (body is null) return blocks;
        void Pictures(XElement e)
        {
            // pictures of a paragraph (new drawings and old VML ones) follow its text
            foreach (var id in e.Descendants(A + "blip").Select(b => (string?)b.Attribute(R + "embed"))
                         .Concat(e.Descendants().Where(x => x.Name.LocalName == "imagedata").Select(x => (string?)x.Attribute(R + "id"))))
                if (id is not null && rels.TryGetValue(id, out var target) && Picture(zip, target, mediaDir) is { } pic) blocks.Add(pic);
        }
        var inToc = 0;   // inside the field of a table of contents (it may span many paragraphs)
        // the pages: Word notes where each page began when it last laid the file out (w:lastRenderedPageBreak); a file never laid out by Word
        // has only its manual page breaks. Each new page gets a line "Seite n", so one can jump to a page as in a PDF.
        var rendered = body.Descendants(W + "lastRenderedPageBreak").Any();
        var page = 1;
        var seen = false;   // a paragraph came before: a "page break before" on the very first one makes no new page
        // one line "Seite n" for every page that begins, also for an empty page between two breaks (so the n-th line is page n)
        void AddPages(int count) { for (var i = 0; i < count; i++) blocks.Add(Block.Of(BlockKind.Page, L("Seite {0}", ++page))); }
        // the pages that begin before the text of a paragraph, and those that begin after it (a manual break at its end)
        (int Before, int After) PageBreaks(XElement e)
        {
            if (rendered) return (e.Descendants(W + "lastRenderedPageBreak").Count(), 0);
            var before = seen && e.Element(W + "pPr")?.Element(W + "pageBreakBefore") is { } pb && (string?)pb.Attribute(W + "val") is not ("0" or "false" or "off") ? 1 : 0;
            var after = 0; var textAfter = false;
            foreach (var x in e.Descendants().Reverse())
            {
                if (x.Name == W + "t" && x.Value.Length > 0) textAfter = true;
                else if (x.Name == W + "br" && (string?)x.Attribute(W + "type") == "page") { if (textAfter) before++; else after++; }
            }
            return (before, after);
        }
        void Walk(XElement parent)
        {
            foreach (var e in parent.Elements())
            {
                if (e.Name == W + "p")
                {
                    var (before, after) = PageBreaks(e);
                    AddPages(before);
                    if (DocxParagraph(e, ref inToc) is { } b) blocks.Add(b);
                    Pictures(e);
                    AddPages(after);
                    seen = true;
                }
                else if (e.Name == W + "tbl")
                {
                    foreach (var (row, block) in DocxTable(e))
                    {
                        // a row that goes over a page boundary has the break in each of its cells: it is one new page
                        var (before, after) = Wrapped(row, "tc").Select(PageBreaks).DefaultIfEmpty().MaxBy(x => x.Before + x.After);
                        AddPages(before);
                        seen = true;
                        if (block is not null) blocks.Add(block);
                        AddPages(after);
                    }
                    Pictures(e);
                }
                // a table of contents usually sits in a content control (w:sdt); other wrappers hold paragraphs as well
                else if (e.Name == W + "sdt") { if (e.Element(W + "sdtContent") is { } content) Walk(content); }
                else if (e.Name.LocalName is "customXml" or "smartTag" or "ins") Walk(e);
            }
        }
        Walk(body);
        if (page > 1) blocks.Insert(0, Block.Of(BlockKind.Page, L("Seite {0}", 1)));
        return blocks;
    }

    /// <summary>The rows of a table or the cells of a row, also those inside a content control or another wrapper.</summary>
    static IEnumerable<XElement> Wrapped(XElement parent, string name) => parent.Elements().SelectMany(e =>
        e.Name == W + name ? [e]
        : e.Name == W + "sdt" ? e.Element(W + "sdtContent") is { } content ? Wrapped(content, name) : []
        : e.Name.LocalName is "customXml" or "smartTag" or "ins" ? Wrapped(e, name) : []);

    static bool IsOn(XElement? e) => e is not null && (string?)e.Attribute(W + "val") is not ("0" or "false" or "off");

    /// <summary>The rows of a Word table with their blocks; a table without any words (only pictures, say) has no blocks.</summary>
    static List<(XElement Row, Block? Block)> DocxTable(XElement table)
    {
        static int Number(XElement? e) => int.TryParse((string?)e?.Attribute(W + "val"), out var n) ? Math.Clamp(n, 0, 63) : 0;   // Word has at most 63 columns
        var rows = new List<(XElement Row, List<RawCell> Cells, int Before, List<string> Anchors)>();
        foreach (var row in Wrapped(table, "tr"))
        {
            var anchors = new List<string>();
            var cells = new List<RawCell>();
            foreach (var cell in Wrapped(row, "tc"))
            {
                var props = cell.Element(W + "tcPr");
                var spans = new List<Span>();
                string? align = null;
                // the paragraphs of the cell, each on its own line (a table inside the cell comes as its paragraphs)
                foreach (var p in cell.Descendants(W + "p").Where(p => !p.Ancestors().TakeWhile(a => a != cell).Any(a => a.Name == W + "p")))
                {
                    var toc = 0;
                    if (DocxParagraph(p, ref toc) is not { } b) continue;
                    if (b.Anchors is { } names) anchors.AddRange(names);
                    align ??= (string?)p.Element(W + "pPr")?.Element(W + "jc")?.Attribute(W + "val") ?? "";
                    if (spans.Count > 0) spans.Add(new Span("\n"));
                    if (b.Kind == BlockKind.ListItem) spans.Add(new Span("• "));
                    spans.AddRange(b.Spans);
                }
                var merge = props?.Element(W + "vMerge");
                cells.Add(new RawCell(Merge(spans), Math.Max(1, Number(props?.Element(W + "gridSpan"))), merge is not null && (string?)merge.Attribute(W + "val") != "restart",
                    align switch { "center" => CellAlign.Center, "right" or "end" => CellAlign.Right, _ => CellAlign.Left }));
            }
            rows.Add((row, cells, Number(row.Element(W + "trPr")?.Element(W + "gridBefore")), anchors));
        }
        if (rows.All(r => r.Cells.All(c => c.Empty))) return rows.Select(r => (r.Row, (Block?)null)).ToList();
        var columns = rows.Max(r => r.Before + r.Cells.Sum(c => c.Across));
        var shape = MaterialTables.Shape(columns, table.Element(W + "tblGrid")?.Elements(W + "gridCol").Select(g => double.TryParse((string?)g.Attribute(W + "w"), System.Globalization.CultureInfo.InvariantCulture, out var w) ? w : 0).ToList());
        // the first row is a heading if Word repeats it on every page, if the look of the table sets it off, or if all of it is bold
        var look = table.Element(W + "tblPr")?.Element(W + "tblLook");
        var setOff = (string?)look?.Attribute(W + "firstRow") is { } on ? on is "1" or "true" or "on"
            : int.TryParse((string?)look?.Attribute(W + "val"), System.Globalization.NumberStyles.HexNumber, null, out var bits) && (bits & 0x20) != 0;
        var first = rows[0];
        var header = rows.Count > 1 && first.Cells.Any(c => !c.Empty)
            && (setOff || IsOn(first.Row.Element(W + "trPr")?.Element(W + "tblHeader")) || first.Cells.SelectMany(c => c.Spans).Where(s => !string.IsNullOrWhiteSpace(s.Text)).All(s => s.Bold));
        return rows.Select((r, i) => (r.Row, r.Cells.Count == 0 ? null : (Block?)MaterialTables.Row(shape, r.Cells, header && i == 0, r.Before, r.Anchors))).ToList();
    }

    static readonly Regex TocStyle = new(@"^(?:TOC|toc|Verzeichnis|Inhaltsverzeichnis|Contents)\s*([0-9])", RegexOptions.IgnoreCase);
    static readonly Regex InnerLink = new(@"^\s*(?:HYPERLINK\s.*\\l\s*""?([^""\s]+)|PAGEREF\s+(\S+))", RegexOptions.IgnoreCase);

    static Block? DocxParagraph(XElement p, ref int inToc)
    {
        var props = p.Element(W + "pPr");
        var style = (string?)props?.Element(W + "pStyle")?.Attribute(W + "val") ?? "";
        var spans = new List<Span>();
        string? link = null;
        var code = new System.Text.StringBuilder();
        var inCode = false;
        foreach (var x in p.Descendants())
        {
            // fields: begin, code (instrText), separate, result, end; the code of a TOC field opens the table of contents,
            // HYPERLINK \l "_Toc…" and PAGEREF _Toc… in a line tell where it jumps to
            if (x.Name == W + "fldChar")
            {
                var type = (string?)x.Attribute(W + "fldCharType");
                if (type == "begin") { inCode = true; code.Clear(); }
                else if (type == "separate")
                {
                    inCode = false;
                    var c = code.ToString();
                    if (c.TrimStart().StartsWith("TOC", StringComparison.OrdinalIgnoreCase)) inToc++;
                    if (InnerLink.Match(c) is { Success: true } m) link ??= m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                }
                else if (type == "end") inCode = false;
            }
            else if (x.Name == W + "instrText" && inCode) code.Append(x.Value);
            else if (x.Name == W + "hyperlink" && (string?)x.Attribute(W + "anchor") is { } anchor) link ??= anchor;
            else if (x.Name == W + "fldSimple" && InnerLink.Match((string?)x.Attribute(W + "instr") ?? "") is { Success: true } sm) link ??= sm.Groups[1].Success ? sm.Groups[1].Value : sm.Groups[2].Value;
            else if (x.Name == W + "r" && !inCode)
            {
                var rp = x.Element(W + "rPr");
                bool On(string name) => rp?.Element(W + name) is { } y && (string?)y.Attribute(W + "val") is not ("0" or "false");
                var text = string.Concat(x.Elements().Select(y => y.Name == W + "t" ? y.Value : y.Name == W + "tab" ? "\t" : y.Name == W + "br" ? "\n" : ""));
                spans.Add(new Span(text, On("b"), On("i")));
            }
        }
        // the end of the table of contents: the last "end" of the TOC field (a field that closes in this paragraph without opening)
        var ends = p.Descendants(W + "fldChar").Count(f => (string?)f.Attribute(W + "fldCharType") == "end");
        var begins = p.Descendants(W + "fldChar").Count(f => (string?)f.Attribute(W + "fldCharType") == "begin");
        var anchors = p.Descendants(W + "bookmarkStart").Select(b => (string?)b.Attribute(W + "name")).OfType<string>().Where(n => n != "_GoBack").ToList();
        var merged = Merge(spans);
        var tocLevel = TocStyle.Match(style) is { Success: true } tm ? int.Parse(tm.Groups[1].Value) : 0;
        Block? block = null;
        if (merged.Count > 0)
        {
            if (tocLevel > 0 || (inToc > 0 && link is not null))
            {
                var line = string.Concat(merged.Select(s => s.Text));
                var cut = line.LastIndexOf('\t');
                var page = cut >= 0 ? line[(cut + 1)..].Trim() : "";
                var title = Spaces().Replace((cut >= 0 && Regex.IsMatch(page, @"^[\divxlcIVXLC]+$") ? line[..cut] : line).Replace('\t', ' '), " ").Trim();
                if (cut < 0 || !Regex.IsMatch(page, @"^[\divxlcIVXLC]+$")) page = "";
                block = new Block(BlockKind.TocEntry, [new Span(title), new Span(page)], LinkTo: link, Level: Math.Max(1, tocLevel));
            }
            else
            {
                var kind = HeadingLevel(style) switch { 1 => BlockKind.Heading1, 2 => BlockKind.Heading2, 3 or 4 or 5 or 6 => BlockKind.Heading3, _ => props?.Element(W + "numPr") is not null || style.Contains("List", StringComparison.OrdinalIgnoreCase) || style.Contains("Liste", StringComparison.OrdinalIgnoreCase) ? BlockKind.ListItem : BlockKind.Paragraph };
                block = new Block(kind, merged.Select(s => s with { Text = s.Text.Replace('\t', ' ') }).ToList());
            }
            if (anchors.Count > 0) block = block with { Anchors = anchors };
        }
        if (inToc > 0 && ends > begins) inToc = Math.Max(0, inToc - (ends - begins));
        return block;
    }

    /// <summary>The heading level of a Word style ("Heading2", "Überschrift2", "berschrift2" in older files, "Title"); 0 for a paragraph.</summary>
    public static int HeadingLevel(string style)
    {
        if (style.Equals("Title", StringComparison.OrdinalIgnoreCase) || style.Equals("Titel", StringComparison.OrdinalIgnoreCase)) return 1;
        var m = Regex.Match(style, @"(?:eading|berschrift)\s*([0-9])", RegexOptions.IgnoreCase);
        return m.Success ? int.Parse(m.Groups[1].Value) : 0;
    }

    // ---- OpenDocument ---------------------------------------------------------------------------------------------------------

    public static List<Block> ReadOdt(string path, string? mediaDir = null)
    {
        using var zip = new ZipArchive(Open(path), ZipArchiveMode.Read);
        var entry = zip.GetEntry("content.xml") ?? throw new InvalidDataException(L("Das ist keine gültige OpenDocument-Datei (.odt)."));
        XDocument doc;
        using (var s = entry.Open()) doc = XDocument.Load(s);
        XNamespace text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0", draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0", xlink = "http://www.w3.org/1999/xlink";
        XNamespace office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
        // what is not part of the text: deleted passages that are still kept (tracked changes) and comments
        doc.Descendants().Where(e => e.Name == text + "tracked-changes" || e.Name == office + "annotation").ToList().ForEach(e => { if (e.Parent is not null) e.Remove(); });
        // the words of a paragraph: tabs, line breaks and further spaces are elements of their own (without them two words ran together); a footnote stands in brackets
        string Words(XElement p) => Spaces().Replace(string.Concat(p.DescendantNodes().Where(n => !n.Ancestors(draw + "frame").Any() && !n.Ancestors().Any(a => a.Name == text + "note-citation" || a.Name == text + "note-body")).Select(n => n switch
        {
            XText t => t.Value,
            XElement x when x.Name == text + "tab" || x.Name == text + "s" || x.Name == text + "line-break" => " ",
            XElement x when x.Name == text + "note-body" => " (" + Spaces().Replace(string.Join(" ", x.Descendants(text + "p").Select(p => p.Value)), " ").Trim() + ") ",
            _ => "",
        })), " ").Trim();
        var blocks = new List<Block>();
        var page = 1;
        var seen = false;   // a paragraph came before (no page begins before the first one)
        void OdtTable(XElement e)
        {
            int Across(XElement c, string name) => int.TryParse((string?)c.Attribute(e.Name.Namespace + name), out var n) ? Math.Clamp(n, 1, 100) : 1;
            var ns = e.Name.Namespace;
            var rows = e.Descendants(ns + "table-row").Where(r => r.Ancestors(ns + "table").First() == e).Select(r =>
            {
                var cells = new List<RawCell>();
                var covered = 0;   // the cells after a wide one stand in the file as covered: they are part of it
                foreach (var c in r.Elements().Where(c => c.Name == ns + "table-cell" || c.Name == ns + "covered-table-cell"))
                {
                    var times = Across(c, "number-columns-repeated");
                    if (c.Name == ns + "covered-table-cell")
                    {
                        for (var i = 0; i < times; i++) if (covered > 0) covered--; else cells.Add(new RawCell([], Continued: true));
                        continue;
                    }
                    var words = string.Join("\n", c.Descendants().Where(p => (p.Name == text + "p" || p.Name == text + "h") && !p.Ancestors(text + "note").Any()).Select(p => (p.Ancestors(text + "list-item").Any() ? "• " : "") + Words(p)).Where(l => l is not ("" or "• ")));
                    var across = Across(c, "number-columns-spanned");
                    for (var i = 0; i < times; i++) cells.Add(new RawCell(words.Length > 0 ? [new Span(words)] : [], across));
                    covered = across - 1;
                }
                return (Row: r, Cells: cells);
            }).ToList();
            var any = rows.Any(r => r.Cells.Any(c => !c.Empty));
            var shape = MaterialTables.Shape(rows.Select(r => r.Cells.Sum(c => c.Across)).DefaultIfEmpty(1).Max());
            foreach (var (row, cells) in rows)
            {
                // a page can begin between two rows or inside one; one line "Seite n" for each
                var breaks = (row.ElementsBeforeSelf().LastOrDefault()?.Name == text + "soft-page-break" ? 1 : 0) + row.Descendants(text + "soft-page-break").Count();
                for (var i = 0; i < breaks; i++) blocks.Add(Block.Of(BlockKind.Page, L("Seite {0}", ++page)));
                if (any && cells.Count > 0) blocks.Add(MaterialTables.Row(shape, cells, row.Parent?.Name == ns + "table-header-rows" && row == rows[0].Row));
            }
            foreach (var img in e.Descendants(draw + "image"))
                if ((string?)img.Attribute(xlink + "href") is { } href && Picture(zip, Normalize(href), mediaDir) is { } pic) blocks.Add(pic);
        }
        XNamespace table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
        bool Outer(XElement e) => !e.Ancestors(table + "table").Any();
        foreach (var e in doc.Descendants().Where(e => (e.Name == text + "p" || e.Name == text + "h" || e.Name == table + "table") && Outer(e) && !e.Ancestors(text + "note").Any()))
        {
            // where LibreOffice last saw a page begin: a soft page break just before this paragraph (or its list) or inside it;
            // one line "Seite n" for each, so the n-th line is page n
            var before = e.ElementsBeforeSelf().LastOrDefault() ?? e.Ancestors().TakeWhile(a => a.Name != text + "p" && a.Name != text + "h").Select(a => a.ElementsBeforeSelf().LastOrDefault()).FirstOrDefault(x => x is not null);
            var breaks = (before?.Name == text + "soft-page-break" ? 1 : 0) + (e.Name == table + "table" ? 0 : e.Elements(text + "soft-page-break").Count());   // those inside a table come between its rows
            if (seen) for (var i = 0; i < breaks; i++) blocks.Add(Block.Of(BlockKind.Page, L("Seite {0}", ++page)));
            seen = true;
            if (e.Name == table + "table") { OdtTable(e); continue; }
            var line = Words(e);
            if (line.Length > 0)
            {
                var level = int.TryParse((string?)e.Attribute(text + "outline-level"), out var outline) ? outline : 1;
                var kind = e.Name == text + "h" ? (level <= 1 ? BlockKind.Heading1 : level == 2 ? BlockKind.Heading2 : BlockKind.Heading3) : e.Ancestors(text + "list-item").Any() ? BlockKind.ListItem : BlockKind.Paragraph;
                blocks.Add(Block.Of(kind, line));
            }
            // the pictures that stand in this paragraph (not in a paragraph inside it)
            foreach (var img in e.Descendants(draw + "image").Where(i => i.Ancestors().First(x => x.Name == text + "p" || x.Name == text + "h") == e))
                if ((string?)img.Attribute(xlink + "href") is { } href && Picture(zip, Normalize(href), mediaDir) is { } pic) blocks.Add(pic);
        }
        if (page > 1) blocks.Insert(0, Block.Of(BlockKind.Page, L("Seite {0}", 1)));
        return blocks;
    }

    // ---- PowerPoint -------------------------------------------------------------------------------------------------------

    public static List<Block> ReadPptx(string path, string? mediaDir = null)
    {
        using var zip = new ZipArchive(Open(path), ZipArchiveMode.Read);
        var slides = zip.Entries.Where(e => Regex.IsMatch(e.FullName, @"^ppt/slides/slide[0-9]{1,6}\.xml$"))
            .OrderBy(e => int.Parse(Regex.Match(e.FullName, @"[0-9]+").Value)).ToList();
        // the order of the talk: a slide that was moved keeps its file name, so the names alone tell nothing
        if (zip.GetEntry("ppt/presentation.xml") is { } show)
        {
            XDocument order;
            using (var s = show.Open()) order = XDocument.Load(s);
            var targets = Relations(zip, "ppt/presentation.xml");
            var places = order.Descendants().Where(e => e.Name.LocalName == "sldId").Select(e => (string?)e.Attribute(R + "id")).Select(id => id is not null && targets.TryGetValue(id, out var t) ? t : "").ToList();
            slides = slides.OrderBy(e => places.IndexOf(e.FullName) is >= 0 and var at ? at : int.MaxValue).ToList();
        }
        var blocks = new List<Block>();
        var n = 0;
        foreach (var slide in slides)
        {
            n++;
            XDocument doc;
            using (var s = slide.Open()) doc = WithoutFallbacks(XDocument.Load(s));
            blocks.Add(Block.Of(BlockKind.Page, L("Folie {0}", n)));
            var first = true;
            foreach (var p in doc.Descendants(A + "p"))
            {
                var line = Spaces().Replace(string.Concat(p.Descendants().Select(t => t.Name == A + "t" ? t.Value : t.Name == A + "br" ? " " : "")), " ").Trim();
                if (line.Length == 0) continue;
                blocks.Add(Block.Of(first ? BlockKind.Heading2 : BlockKind.ListItem, line));   // the first text of a slide is its title
                first = false;
            }
            var rels = Relations(zip, slide.FullName);
            foreach (var id in doc.Descendants(A + "blip").Select(b => (string?)b.Attribute(R + "embed")).Distinct())
                if (id is not null && rels.TryGetValue(id, out var target) && Picture(zip, target, mediaDir) is { } pic) blocks.Add(pic);
        }
        return blocks;
    }

    // ---- PDF ---------------------------------------------------------------------------------------------------------------

    /// <summary>The outline of a PDF (its bookmarks) as lines of a table of contents that point to pages; empty when it has none.</summary>
    public static List<Block> PdfOutline(string path)
    {
        var list = new List<Block>();
        try
        {
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(path);
            if (!pdf.TryGetBookmarks(out var bookmarks)) return list;
            void Add(UglyToad.PdfPig.Outline.BookmarkNode node)
            {
                var page = node is UglyToad.PdfPig.Outline.DocumentBookmarkNode d ? d.PageNumber : 0;
                if (node.Title.Trim().Length > 0 && page > 0) list.Add(new Block(BlockKind.TocEntry, [new Span(node.Title.Trim()), new Span(page.ToString())], Level: node.Level + 1, Page: page));
                foreach (var c in node.Children) Add(c);
            }
            foreach (var root in bookmarks.Roots) Add(root);
        }
        catch (Exception) { }   // a PDF without a readable outline simply has none
        return list;
    }

    public static List<Block> ReadPdf(string path)
    {
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(path);
        var blocks = new List<Block>();
        var anyText = false;
        foreach (var page in pdf.GetPages())
        {
            blocks.Add(Block.Of(BlockKind.Page, L("Seite {0}", page.Number)));
            // the words as lines: words whose baselines are close belong together, from top to bottom and left to right
            var lines = new List<(double Y, List<(double X, string T)> Words)>();
            foreach (var w in page.GetWords())
            {
                var y = w.BoundingBox.Bottom;
                var line = lines.FirstOrDefault(l => Math.Abs(l.Y - y) < Math.Max(2, w.BoundingBox.Height * 0.4));
                if (line.Words is null) lines.Add((y, [(w.BoundingBox.Left, w.Text)]));
                else line.Words.Add((w.BoundingBox.Left, w.Text));
            }
            foreach (var (_, words) in lines.OrderByDescending(l => l.Y))
            {
                var text = string.Join(" ", words.OrderBy(x => x.X).Select(x => x.T)).Trim();
                if (text.Length == 0) continue;
                anyText = true;
                blocks.Add(Block.Of(BlockKind.Paragraph, text));
            }
        }
        return anyText ? blocks : [];
    }

    // ---- Markdown, web pages, text ---------------------------------------------------------------------------------------

    public static List<Block> ReadMarkdown(string md)
    {
        var blocks = new List<Block>();
        var para = new StringBuilder();
        void Flush() { if (para.Length > 0) { blocks.Add(new Block(BlockKind.Paragraph, MarkdownSpans(para.ToString().Trim()))); para.Clear(); } }
        var lines = md.Replace("\r", "").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            if (line.Contains('|') && i + 1 < lines.Length && lines[i + 1].Contains('-') && MarkdownRule().IsMatch(lines[i + 1].Trim()))
            {
                // a table: the heading, the line of dashes (with colons for the alignment), then rows until a line without "|"
                Flush();
                var align = MarkdownCells(lines[i + 1]).Select(c => c.EndsWith(':') ? c.StartsWith(':') ? CellAlign.Center : CellAlign.Right : CellAlign.Left).ToList();
                var rows = new List<List<string>> { MarkdownCells(line) };
                for (i += 2; i < lines.Length && lines[i].Contains('|'); i++) rows.Add(MarkdownCells(lines[i]));
                i--;
                var shape = MaterialTables.Shape(rows.Max(r => r.Count));
                for (var n = 0; n < rows.Count; n++)
                    blocks.Add(MaterialTables.Row(shape, rows[n].Select((c, k) => new RawCell(MarkdownSpans(c), Align: k < align.Count ? align[k] : CellAlign.Left)).ToList(), n == 0));
                continue;
            }
            var h = Regex.Match(line, @"^(#{1,6})\s+(.*)$");
            var li = Regex.Match(line, @"^\s*(?:[-*+]|\d+[.)])\s+(.*)$");
            if (line.Trim().Length == 0) Flush();
            else if (h.Success) { Flush(); blocks.Add(new Block(h.Groups[1].Length == 1 ? BlockKind.Heading1 : h.Groups[1].Length == 2 ? BlockKind.Heading2 : BlockKind.Heading3, MarkdownSpans(h.Groups[2].Value))); }
            else if (li.Success && BibleStudy.Core.Models.DocumentLinks.StartsWithNumberedBook(line)) { Flush(); blocks.Add(new Block(BlockKind.Paragraph, MarkdownSpans(line.Trim()))); }
            else if (li.Success) { Flush(); blocks.Add(new Block(BlockKind.ListItem, MarkdownSpans(li.Groups[1].Value))); }
            else para.Append(line.Trim()).Append(' ');
        }
        Flush();
        return blocks;
    }

    [GeneratedRegex(@"^\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?$")] private static partial Regex MarkdownRule();

    /// <summary>The cells of a row; a "\|" stays a sign inside its cell.</summary>
    static List<string> MarkdownCells(string row)
    {
        row = row.Trim();
        if (row.StartsWith('|')) row = row[1..];
        if (row.EndsWith('|') && !row.EndsWith("\\|", StringComparison.Ordinal)) row = row[..^1];
        return Regex.Split(row, @"(?<!\\)\|").Select(c => c.Trim().Replace("\\|", "|")).ToList();
    }

    /// <summary>**bold** and *italic* (also with underscores) as spans.</summary>
    public static List<Span> MarkdownSpans(string s)
    {
        var spans = new List<Span>();
        var pos = 0;
        foreach (Match m in Regex.Matches(s, @"(\*\*|__)(.+?)\1|(\*(?=\S)|(?<!\w)_(?=\S))(.+?)(?<=\S)\3(?!\w)"))
        {
            if (m.Index > pos) spans.Add(new Span(s[pos..m.Index]));
            spans.Add(m.Groups[2].Success ? new Span(m.Groups[2].Value, Bold: true) : new Span(m.Groups[4].Value, Italic: true));
            pos = m.Index + m.Length;
        }
        if (pos < s.Length) spans.Add(new Span(s[pos..]));
        return spans;
    }

    [GeneratedRegex(@"<!--.*?-->|<(?<end>/?)(?<name>[a-zA-Z][a-zA-Z0-9]*)(?:""[^""]*""|'[^']*'|[^'"">])*>", RegexOptions.Singleline)] private static partial Regex HtmlTag();

    static readonly HashSet<string> HtmlBlocks = new(StringComparer.OrdinalIgnoreCase)
    {
        "h1", "h2", "h3", "h4", "h5", "h6", "p", "li", "td", "th", "tr", "div", "blockquote", "pre", "ul", "ol", "table", "section", "article", "header", "footer", "main", "nav", "aside",
        "dl", "dt", "dd", "figure", "figcaption", "hr", "body", "html", "address", "caption", "fieldset", "form", "details", "summary",
    };

    /// <summary>A web page: every tag that begins or ends a block ends the text before it, so nothing between nested containers is lost.</summary>
    public static List<Block> ReadHtml(string html)
    {
        html = Regex.Replace(html, @"<(script|style|head)\b[^>]*>.*?</\1\s*>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        var blocks = new List<Block>();
        var words = new StringBuilder();
        var heading = 0; var item = false;
        void Flush()
        {
            var text = Spaces().Replace(WebUtility.HtmlDecode(words.ToString()), " ").Trim();
            words.Clear();
            if (text.Length == 0) return;
            blocks.Add(Block.Of(heading switch { 1 => BlockKind.Heading1, 2 => BlockKind.Heading2, > 2 => BlockKind.Heading3, _ => item ? BlockKind.ListItem : BlockKind.Paragraph }, text));
            item = false;
        }
        var at = 0;
        foreach (Match m in HtmlTag().Matches(html))
        {
            words.Append(html, at, m.Index - at);
            at = m.Index + m.Length;
            var name = m.Groups["name"].Value.ToLowerInvariant();
            if (name == "br") { words.Append(' '); continue; }
            if (!HtmlBlocks.Contains(name)) continue;
            Flush();
            var opens = m.Groups["end"].Length == 0;
            if (name.Length == 2 && name[0] == 'h' && char.IsAsciiDigit(name[1])) heading = opens ? name[1] - '0' : 0;
            else if (name == "li") item = opens;
        }
        words.Append(html, at, html.Length - at);
        Flush();
        return blocks;
    }

    /// <summary>Plain text: an empty line ends a paragraph; single lines stay lines.</summary>
    public static List<Block> ReadText(string text) =>
        Regex.Split(text.Replace("\r", ""), @"\n\s*\n").Select(p => p.Trim('\n', ' ', '\t')).Where(p => p.Length > 0).Select(p => Block.Of(BlockKind.Paragraph, p)).ToList();
}
