using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace BibleStudy.Core.Import;

/// <summary>
/// Finds out what a file is from its content (its name is only a hint: many Bibles come as ".txt" that are USFM, or as a .zip of anything) and calls the right reader.
/// </summary>
public static partial class BibleImporters
{
    static ParsedBible ReadKind(string path, string languageCode, IProgress<string>? progress)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        switch (ext)
        {
            case ".lbxlls" or ".logos4" or ".lbslcr" or ".lbspbb": throw LogosProtected();
            case ".azw" or ".azw3" or ".mobi" or ".prc" or ".kfx": throw ProtectedFormat(ext);
            case ".conf": return ReadSword(path, languageCode);
        }
        var head = new byte[4096]; int n;
        using (var s = File.OpenRead(path)) n = s.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        var start = Encoding.Latin1.GetString(head, 0, n);
        if (start.StartsWith("SQLite format 3", StringComparison.Ordinal)) return ReadDatabase(path, languageCode);
        if (start.StartsWith("PK\x03\x04", StringComparison.Ordinal) || start.StartsWith("PK\x05\x06", StringComparison.Ordinal)) return ReadZip(path, languageCode, progress);
        if (start.StartsWith("%PDF", StringComparison.Ordinal) || start.AsSpan(0, Math.Min(n, 1024)).Contains("%PDF-", StringComparison.Ordinal)) return ReadPdf(path, languageCode);
        if (start.Length > 68 && start.AsSpan(60, 8) is "BOOKMOBI") throw ProtectedFormat(".mobi");
        if (start.StartsWith("Rar!", StringComparison.Ordinal) || start.StartsWith("7z\xBC\xAF", StringComparison.Ordinal) || start.StartsWith("MZ", StringComparison.Ordinal))
            throw new NotSupportedException(L("Diese Datei ist ein Archiv, das BibleStudy nicht öffnen kann ({0}). Entpacke es zuerst und wähle dann die Datei mit der Bibel, oder packe den Ordner als ZIP.", ext.TrimStart('.').ToUpperInvariant()));
        if (start.StartsWith("\xD0\xCF\x11\xE0", StringComparison.Ordinal))
            throw new NotSupportedException(L("Das ist eine alte Office-Datei. Öffne sie in Word oder LibreOffice, speichere sie als .docx und wähle dann diese Datei."));
        if (n > 20 && head.AsSpan(4, 15).SequenceEqual("Standard Jet DB"u8) || start.StartsWith("\0\x01\0\0Standard ACE", StringComparison.Ordinal))
            throw new NotSupportedException(L("Das ist ein Modul aus einer alten Version von e-Sword (Access-Datenbank). BibleStudy liest die neueren Module mit der Endung .bblx und .bbli."));
        if (n > 2 && head[0] == 0x1F && head[1] == 0x8B)
        {
            using var gz = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
            return ReadText(path[..^Math.Min(ext.Length, path.Length)], ReadAll(gz), languageCode, progress);
        }
        if (Path.GetFileName(path).Equals("bibleqt.ini", StringComparison.OrdinalIgnoreCase) || ext == ".ini")
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
            return ReadBibleQuote(new FileInfo(path).Name, Directory.EnumerateFiles(dir).ToDictionary(f => Path.GetFileName(f), f => (Func<byte[]>)(() => File.ReadAllBytes(f)), StringComparer.OrdinalIgnoreCase), languageCode);
        }
        if (n > 200 && head.AsSpan(0, n).Count((byte)0) > n / 3 && TextDecoder.Decode(head[..(n & ~3)]).Charset is not ("utf-16" or "utf-16BE" or "utf-32" or "utf-32BE")) throw Unsupported();
        return ReadText(path, File.ReadAllBytes(path), languageCode, progress);
    }

    static NotSupportedException Unsupported() => new(L("Dieses Dateiformat wird nicht unterstützt. Unterstützt sind: e-Sword, MySword und MyBible, SWORD (Xiphos, BibleTime, AndBible), theWord, BibleQuote, Zefania, OpenSong, OSIS, USX, USFM, EPUB, Word, OpenDocument, RTF, FictionBook, PDF, Markdown, Text, CSV, JSON, Webseiten (HTML) und ZIP-Dateien damit."));

    static byte[] ReadAll(Stream s) { using var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray(); }

    static string NameOfFile(string path)
    {
        var name = AnyPath.FileName(path);
        for (var i = 0; i < 2 && FileEnding().IsMatch(name); i++) name = FileEnding().Replace(name, "");
        return name.Replace('_', ' ').Trim() is { Length: > 0 } t ? t : name;
    }

    [GeneratedRegex(@"\.(?:txt|csv|tsv|json|jsonl|xml|osis|usx|usfm|sfm|zip|md|markdown|html?|xhtml|epub|docx|odt|rtf|fb2|pdf|sqlite3?|db|mybible|bbl|bblx|bbli|ont|ot|nt|ontx|gz)$", RegexOptions.IgnoreCase)] private static partial Regex FileEnding();

    enum TextKind { Lines, Usfm, Usx, Osis, Usfx, BookXml, Html, Fb2, Rtf, Json, TheWord, Own, Markdown }

    static TextKind KindOf(string text, string name)
    {
        var t = text.AsSpan().TrimStart(['\uFEFF', ' ', '\r', '\n', '\t']);
        if (t.StartsWith(@"{\rtf")) return TextKind.Rtf;
        if (TheWordEnding().IsMatch(name)) return TextKind.TheWord;
        if (t.StartsWith(BibleTextFile.Magic, StringComparison.OrdinalIgnoreCase)) return TextKind.Own;
        if (t.StartsWith("<"))
        {
            var r = new MarkupReader(text.Length > 200_000 ? text[..200_000] : text);
            for (var i = 0; i < 60 && r.Read(); i++)
            {
                if (r.Type != MarkupReader.Node.Start) continue;
                switch (r.Name)
                {
                    case "osis" or "osistext": return TextKind.Osis;
                    case "usx" or "usfm": return TextKind.Usx;
                    case "usfx": return TextKind.Usfx;
                    case "html" or "head" or "body" or "h1" or "h2" or "h3" or "p" or "meta": return TextKind.Html;
                    case "fictionbook": return TextKind.Fb2;
                    case "xmlbible" or "bible" or "biblebook": return TextKind.BookXml;
                }
            }
            if (UsfmLine().Count(text.Length > 200_000 ? text[..200_000] : text) < 5) return name.EndsWith("html", StringComparison.OrdinalIgnoreCase) || name.EndsWith("htm", StringComparison.OrdinalIgnoreCase) ? TextKind.Html : text.Contains("</", StringComparison.Ordinal) ? TextKind.BookXml : TextKind.Lines;
        }
        if (UsfmHead().IsMatch(text)) return TextKind.Usfm;
        if (t.StartsWith("{") || t.StartsWith("[") && (t[1..].TrimStart() is { Length: > 0 } inner && inner[0] is '{' or '[' or '"' or ']') || JsonVariable().IsMatch(text.Length > 300 ? text[..300] : text)) return TextKind.Json;
        if (name.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase)) return TextKind.Markdown;
        return TextKind.Lines;
    }

    [GeneratedRegex(@"^[\uFEFF\s]*\\id\s|^\s*\\(?:c\s+\d|v\s+\d)", RegexOptions.Multiline)] private static partial Regex UsfmHead();
    [GeneratedRegex(@"^\s*\\[a-z]", RegexOptions.Multiline)] private static partial Regex UsfmLine();
    [GeneratedRegex(@"^\s*(?:var|let|const|window\.|module\.exports|export)\b[^=]{0,60}=?\s*[\[{]")] private static partial Regex JsonVariable();
    [GeneratedRegex(@"\.(?:ont|ot|nt)$", RegexOptions.IgnoreCase)] private static partial Regex TheWordEnding();

    /// <summary>A file that is text: decoded, looked at, read.</summary>
    static ParsedBible ReadText(string name, byte[] bytes, string languageCode, IProgress<string>? progress = null)
    {
        var decoded = TextDecoder.Decode(bytes);
        var text = decoded.Text;
        if (KindOf(text, name) == TextKind.Own) return BibleTextFile.Read(text.Replace("\r", "").Split('\n'), NameOfFile(name), languageCode);
        if (VerseButton().Count(text) >= 1000) return ReadCsvOffline(text, progress);   // the offline page of the CSV Bible keeps its own, richer reader
        var c = new Collector(); var head = new Header();
        c.Log.Take(decoded);
        ReadInto(c, head, name, text, bytes, languageCode);
        return Finish(c, head, name, languageCode);
    }

    static ParsedBible Finish(Collector c, Header head, string name, string languageCode, int least = 10)
    {
        var title = string.IsNullOrWhiteSpace(head.Name) ? NameOfFile(name) : head.Name!;
        return c.Done(title, languageCode, head.Short ?? (title.Length > 12 && NameOfFile(name) is { Length: <= 12 } file ? file : null), head.Language, least);
    }

    /// <summary>One file of a Bible (or all of it) into the collector.</summary>
    static void ReadInto(Collector c, Header head, string name, string text, byte[] bytes, string? language)
    {
        switch (KindOf(text, name))
        {
            case TextKind.Usfm: ParseUsfm(text, c); break;
            case TextKind.Usx: ReadUsxInto(text, c); break;
            case TextKind.Osis: new OsisState(c, head).Read(text); break;
            case TextKind.Usfx: ReadUsfx(text, c, head); break;
            case TextKind.BookXml: ReadXml(text, c, head, language); break;
            case TextKind.Html: ReadLines(c, HtmlBibleLines([(name, text)]), GuessOf(text, language), LineStyle.Rich); break;
            case TextKind.Fb2: ReadLines(c, PromoteHeadings(Fb2ToLines(System.Xml.Linq.XDocument.Parse(text))), GuessOf(text, language), LineStyle.Rich); break;
            case TextKind.Rtf: { var lines = RtfToLines(Encoding.Latin1.GetString(bytes), notes: true).ToList(); ReadLines(c, lines, GuessOf(lines, language), LineStyle.Rich); break; }
            case TextKind.Json: ReadJsonText(text, c, head, GuessOf(text, language)); break;
            case TextKind.TheWord: ReadTheWord(text, c, head, name); break;
            case TextKind.Markdown: ReadLines(c, text.Replace("\r\n", "\n").Split('\n', '\r'), GuessOf(text, language), LineStyle.Markdown); break;
            default: ReadPlain(text, name, c, head, GuessOf(text, language)); break;
        }
    }

    static string? GuessOf(string text, string? fallback)
    {
        var part = text.Length <= 160_000 ? text : string.Concat(Enumerable.Range(0, 4).Select(i => text.Substring((int)((long)(text.Length - 40_000) * i / 3), 40_000) + "\n"));
        return LanguageGuess.Of(AnyTag().Replace(part, " ")) is { Score: > 0.2 } g ? g.Code : fallback;
    }
    [GeneratedRegex(@"<[^<>]{1,300}>|\\[a-z]+\d*\*?|""[a-zA-Z_]+""\s*:")] private static partial Regex AnyTag();

    static void ReadXml(string text, Collector c, Header head, string? language)
    {
        ReadBookXml(text, c, head, GuessOf(text, language));
        if (c.Count >= 5) return;
        // no books and verses in its tags: a table written as XML (<row><field name="b">1</field> …, <verse><book>1</book><chapter>1</chapter> …)
        var rows = XmlTable(text, out var names);
        var books = new BookResolver(GuessOf(text, language));
        if (rows.Count > 0 && FindColumns(names, [.. rows.Take(400)], books.Find) is { } at) ReadRows(rows, at, c, books.Find);
    }

    static List<string?[]> XmlTable(string text, out List<string> names)
    {
        // the element that comes most often and has other elements inside, with those as its columns
        var r = new MarkupReader(text); var stack = new List<(string Name, Dictionary<string, string> Fields)>(); var by = new Dictionary<string, List<Dictionary<string, string>>>();
        var sb = new StringBuilder(); string field = "";
        while (r.Read())
        {
            if (r.Type == MarkupReader.Node.Text) sb.Append(r.Value);
            else if (r.Type == MarkupReader.Node.Start)
            {
                sb.Clear(); field = r.Get("name") ?? r.Name;
                if (r.IsEmpty) continue;
                stack.Add((r.Name, []));
            }
            else if (stack.FindLastIndex(x => x.Name == r.Name) is var at and >= 0)
            {
                var (name, fields) = stack[at]; stack.RemoveRange(at, stack.Count - at);
                if (fields.Count >= 3) { if (!by.TryGetValue(name, out var l)) by[name] = l = []; l.Add(fields); }
                else if (stack.Count > 0) { var f = stack[^1].Fields; f[f.ContainsKey(field) ? field + f.Count : field] = sb.ToString(); }
                sb.Clear();
            }
        }
        var best = by.Values.OrderByDescending(l => l.Count).FirstOrDefault() ?? [];
        var all = names = [.. best.Take(200).SelectMany(f => f.Keys).Distinct()];
        return [.. best.Select(f => all.Select(n => f.GetValueOrDefault(n)).ToArray())];
    }

    // ---- zip files -----------------------------------------------------------------------------------------------------------------------

    const long MostText = 1_200_000_000;   // a packed file that unpacks to more than any Bible is not opened

    static ParsedBible ReadZip(string path, string languageCode, IProgress<string>? progress)
    {
        using var zip = ZipFile.OpenRead(path);
        if (zip.GetEntry("META-INF/container.xml") is not null || path.EndsWith(".epub", StringComparison.OrdinalIgnoreCase)) return ReadEpub(path, languageCode);
        if (zip.GetEntry("word/document.xml") is not null || path.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)) return ReadDocx(path, languageCode);
        if (zip.GetEntry("content.xml") is not null && zip.GetEntry("META-INF/manifest.xml") is not null || path.EndsWith(".odt", StringComparison.OrdinalIgnoreCase)) return ReadOdt(path, languageCode);
        if (SwordModule.IsSwordZip(path)) return ReadSword(path, languageCode);
        var entries = zip.Entries.Where(e => e.Length > 0 && !e.FullName.Contains("__MACOSX", StringComparison.Ordinal) && !AnyPath.FileName(e.FullName).StartsWith('.')).ToList();
        if (entries.Sum(e => e.Length) > MostText) throw Unsupported();
        if (entries.FirstOrDefault(e => AnyPath.FileName(e.FullName).Equals("bibleqt.ini", StringComparison.OrdinalIgnoreCase)) is { } ini)
        {
            var dir = ini.FullName[..^AnyPath.FileName(ini.FullName).Length];
            var files = new Dictionary<string, Func<byte[]>>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in entries.Where(e => e.FullName.StartsWith(dir, StringComparison.Ordinal))) files.TryAdd(e.FullName[dir.Length..], () => Bytes(e));
            return ReadBibleQuote(AnyPath.FileName(ini.FullName), files, languageCode);
        }
        // a module, book or document inside the zip: read like the file itself
        if (entries.Where(e => PackedFile().IsMatch(e.FullName)).MaxBy(e => e.Length) is { } packed && entries.Where(e => !PackedFile().IsMatch(e.FullName) && IsTextName(e.FullName)).Sum(e => e.Length) < packed.Length)
        {
            var temp = Path.Combine(Path.GetTempPath(), "bs-import-" + Guid.NewGuid().ToString("N") + Path.GetExtension(packed.Name));
            try
            {
                packed.ExtractToFile(temp);
                var inner = ReadKind(temp, languageCode, progress);
                foreach (var o in entries.Where(e => e != packed && PackedFile().IsMatch(e.FullName))) inner.Log?.Add(ImportLog.Kind.Skipped, o.FullName);
                return Renamed(inner, temp, packed.Name);
            }
            finally { try { File.Delete(temp); } catch (IOException) { } }
        }
        return ReadMany([.. entries.Where(e => IsTextName(e.FullName)).OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase).Select(e => (e.FullName, (Func<byte[]>)(() => Bytes(e))))], path, languageCode, progress);

        static byte[] Bytes(ZipArchiveEntry e) { lock (e.Archive) { using var s = e.Open(); return ReadAll(s); } }
    }

    /// <summary>A Bible read from a copy with a made-up name gets the name of the real file.</summary>
    static ParsedBible Renamed(ParsedBible b, string temp, string real)
    {
        var made = NameOfFile(temp);
        if (b.Name != made && !b.Name.StartsWith("bs-import-", StringComparison.Ordinal)) return b.ShortName.StartsWith("bs-import-", StringComparison.Ordinal) ? b with { ShortName = ShortOf(NameOfFile(real)) } : b;
        return b with { Name = NameOfFile(real), ShortName = ShortOf(NameOfFile(real)) };
    }

    static bool IsTextName(string name) => !OtherFile().IsMatch(name);
    [GeneratedRegex(@"\.(?:zip|bblx|bbli|mybible|sqlite3?|db3?|epub|docx|odt|pdf|gz)$", RegexOptions.IgnoreCase)] private static partial Regex PackedFile();
    [GeneratedRegex(@"\.(?:zip|bblx|bbli|mybible|sqlite3?|db3?|epub|docx|odt|pdf|gz|png|jpe?g|gif|svg|ico|css|js|ttf|otf|woff2?|eot|mp3|ogg|exe|dll|webp|bmp|tiff?|xsl|xslt|xsd|dtd|py|sh|bat|gitignore|lic|sig|asc)$|(?:^|/)(?:readme|licen[cs]e|copyright|copr|keys|changelog)[^/]*$", RegexOptions.IgnoreCase)] private static partial Regex OtherFile();

    /// <summary>Several files the user chose together: the books of one Bible.</summary>
    /// <param name="charset">The character set the user chose, when the program had found a wrong one; null = the program finds it.</param>
    public static ParsedBible Read(IReadOnlyList<string> paths, string languageCode, IProgress<string>? progress, string? charset) => TextDecoder.With(charset, () => Read(paths, languageCode, progress));

    public static ParsedBible Read(IReadOnlyList<string> paths, string languageCode, IProgress<string>? progress = null)
    {
        if (paths.Count == 1) return Read(paths[0], languageCode, progress);
        try { return ReadMany([.. paths.Order(StringComparer.OrdinalIgnoreCase).Select(p => (AnyPath.FileName(p), (Func<byte[]>)(() => File.ReadAllBytes(p))))], AnyPath.FileName(Path.GetDirectoryName(Path.GetFullPath(paths[0])) ?? paths[0]), languageCode, progress); }
        catch (Exception ex) when (IsDamage(ex)) { throw Damaged(ex); }
    }

    /// <summary>The files of a folder or a zip: books or chapters of one Bible are put together; of several whole Bibles the largest is taken, and the others are named in the log.</summary>
    static ParsedBible ReadMany(List<(string Name, Func<byte[]> Bytes)> files, string name, string languageCode, IProgress<string>? progress)
    {
        progress?.Report(L("Datei wird gelesen …"));
        // web pages and texts of single chapters say only together what they are
        var decoded = new (string Name, TextDecoder.Result Text, byte[] Bytes, TextKind Kind)?[files.Count];
        var bytes = files.Select(f => f.Bytes()).ToList();
        var (known, sure) = TextDecoder.Common(bytes);
        for (var i = 0; i < files.Count; i++)
        {
            var b = bytes[i];
            var d = TextDecoder.Decode(b, known, sure);
            // the set of the largest file is likely the one of the small ones too
            if (d.Charset is not ("utf-8" or "us-ascii") && b.Length > 20_000) known = d.Charset;
            if (d.Text.AsSpan().Count('\0') > 8 || !d.Text.AsSpan().ContainsAnyInRange('0', '9') && !d.Text.Any(char.IsDigit)) continue;
            decoded[i] = (files[i].Name, d, b, KindOf(d.Text, files[i].Name));
        }
        var use = decoded.Where(d => d is not null).Select(d => d!.Value).ToList();
        if (use.Count == 0) throw new InvalidDataException(L("In der Datei wurden kaum Verse gefunden. Ist es wirklich eine Bibelübersetzung in diesem Format?"));
        if (use.Count == 1) { using var _ = new MemoryStream(); return ReadText(use[0].Name, use[0].Bytes, languageCode, progress); }
        var parts = new List<(Collector C, Header Head, string Name)>();
        var html = use.Where(u => u.Kind == TextKind.Html).ToList();
        if (html.Count > 0)
        {
            var c = new Collector(); foreach (var h in html.Take(1)) c.Log.Take(h.Text);
            var lines = HtmlBibleLines([.. html.OrderBy(h => PageOrder(h.Name), StringComparer.OrdinalIgnoreCase).Select(h => (h.Name, h.Text.Text))]).ToList();
            ReadLines(c, lines, GuessOf(lines, languageCode), LineStyle.Rich);
            if (c.Count > 0) parts.Add((c, new Header(), name));
        }
        var rest = use.Where(u => u.Kind != TextKind.Html).ToList();
        var read = new (Collector, Header, string)?[rest.Count];
        Parallel.For(0, rest.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 1, 4) }, i =>
        {
            var c = new Collector(); var head = new Header();
            c.Log.Take(rest[i].Text);
            try { ReadInto(c, head, rest[i].Name, rest[i].Text.Text, rest[i].Bytes, languageCode); }
            catch (Exception ex) when (IsDamage(ex) || ex is System.Text.Json.JsonException or System.Xml.XmlException) { c.Log.Add(ImportLog.Kind.Skipped, rest[i].Name); }
            if (c.Count > 0) read[i] = (c, head, rest[i].Name);
        });
        parts.AddRange(read.Where(r => r is not null).Select(r => r!.Value));
        if (parts.Count == 0) throw new InvalidDataException(L("In der Datei wurden kaum Verse gefunden. Ist es wirklich eine Bibelübersetzung in diesem Format?"));
        // files that hold the same chapters are different Bibles (or the same one in two formats)
        var bibles = new List<(Collector C, Header Head, string Name, HashSet<(string, int)> Chapters, int Files)>();
        foreach (var (c, head, file) in parts)
        {
            var mine = c.Chapters();
            var at = bibles.FindIndex(b => mine.Count == 0 || b.Chapters.Count(mine.Contains) <= mine.Count * 0.2);
            if (at < 0) { bibles.Add((c, head, file, mine, 1)); continue; }
            var into = bibles[at];
            into.C.Take(c); into.Chapters.UnionWith(mine);
            into.Head.Name ??= null; into.Head.Language ??= head.Language;
            if (into.Head.Name != head.Name) into.Head.Name = into.Head.Short = null;   // the heads of single books name the book, not the Bible
            bibles[at] = into with { Files = into.Files + 1 };
        }
        var best = bibles.MaxBy(b => b.C.Count);
        foreach (var o in bibles) if (o.C != best.C) best.C.Log.Add(ImportLog.Kind.Skipped, o.Name);
        return Finish(best.C, best.Head, best.Files == 1 && bibles.Count > 1 ? best.Name : name, languageCode);
    }

    /// <summary>"GEN01.htm" before "GEN02.htm", books in Bible order where the names have ids.</summary>
    static string PageOrder(string name) => PageName().Match(AnyPath.FileName(name)) is { Success: true } m && BookData.IsBook(m.Groups[1].Value.ToUpperInvariant())
        ? $"0{BookData.Position(m.Groups[1].Value.ToUpperInvariant()):D4}{Num(m.Groups[2].Value.Length == 0 ? "0" : m.Groups[2].Value):D4}" : "1" + DigitRun().Replace(name, m2 => m2.Value.PadLeft(5, '0'));
    [GeneratedRegex(@"^(?:\d+[-_ ])?([1-4A-Za-z][A-Za-z]{2}|[1-3A-Z][A-Z0-9]{2})[-_ ]?(\d{0,3})\.x?html?$", RegexOptions.IgnoreCase)] private static partial Regex PageName();
    [GeneratedRegex(@"\d+")] private static partial Regex DigitRun();

    // ---- theWord -------------------------------------------------------------------------------------------------------------------------

    /// <summary>theWord: one verse in each line, in the order of the King James Bible (.ont the whole Bible, .ot, .nt), then lines about the module.</summary>
    static void ReadTheWord(string text, Collector c, Header head, string name)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var canon = SwordModule.Canon("KJV")!;
        var ext = Path.GetExtension(name).ToLowerInvariant();
        var places = (ext == ".nt" ? canon["nt"] : ext == ".ot" ? canon["ot"] : canon["ot"].Concat(canon["nt"]))
            .SelectMany(b => b.Counts.SelectMany((n, ch) => Enumerable.Range(1, n).Select(v => (Book: BookFromName(b.Osis)!, Chapter: ch + 1, Verse: v)))).ToList();
        for (var i = 0; i < Math.Min(lines.Length, places.Count); i++)
        {
            var (book, chapter, verse) = places[i];
            if (lines[i].Trim().Length == 0) continue;
            c.Begin(book, chapter, verse, row: true);
            Inline(c, lines[i], book, chapter, verse);
            c.End();
        }
        if (lines.Length < places.Count) c.Log.Add(ImportLog.Kind.Truncated);
        foreach (var l in lines.Skip(places.Count))
        {
            var eq = l.IndexOf('='); if (eq <= 0) continue;
            var value = l[(eq + 1)..].Trim();
            switch (l[..eq].Trim().ToLowerInvariant())
            {
                case "description" or "title": if (value.Length is > 0 and < 200) head.Name ??= value; break;
                case "short.title" or "id": if (value.Length > 0) head.Short ??= value; break;
                case "lang" or "language": head.Language ??= LanguageOf(value); break;
            }
        }
    }

    // ---- BibleQuote ----------------------------------------------------------------------------------------------------------------------

    /// <summary>BibleQuote ("Zitat aus der Bibel"): bibleqt.ini names the books and how chapters and verses are marked in their HTML files.</summary>
    static ParsedBible ReadBibleQuote(string iniName, Dictionary<string, Func<byte[]>> files, string languageCode)
    {
        if (!files.TryGetValue(iniName, out var iniBytes)) throw Unsupported();
        var iniText = TextDecoder.Decode(iniBytes());
        var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); var books = new List<Dictionary<string, string>>();
        foreach (var raw in iniText.Text.Split('\n'))
        {
            var line = raw.Trim(); if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith(';')) continue;
            var eq = line.IndexOf('='); if (eq <= 0) continue;
            var key = line[..eq].Trim(); var value = line[(eq + 1)..].Trim();
            if (key.Equals("PathName", StringComparison.OrdinalIgnoreCase)) books.Add(new(StringComparer.OrdinalIgnoreCase));
            (books.Count > 0 ? books[^1] : settings).TryAdd(key, value);
        }
        if (books.Count == 0) throw Unsupported();
        var c = new Collector(); c.Log.Take(iniText);
        var head = new Header { Name = settings.GetValueOrDefault("BibleName"), Short = settings.GetValueOrDefault("BibleShortName"), Language = LanguageOf(settings.GetValueOrDefault("Language")) };
        string chapterSign = settings.GetValueOrDefault("ChapterSign", "<h4>"), verseSign = settings.GetValueOrDefault("VerseSign", "<p>");
        var strong = settings.GetValueOrDefault("StrongNumbers", "N").StartsWith("Y", StringComparison.OrdinalIgnoreCase);
        var resolver = new BookResolver(null, books.Select(b => b.GetValueOrDefault("FullName", "")));
        string? known = iniText.Charset is "utf-8" or "us-ascii" ? null : iniText.Charset;
        foreach (var b in books)
        {
            var file = b["PathName"].Replace('\\', '/');
            var full = b.GetValueOrDefault("FullName", "");
            var id = resolver.Find(full) ?? b.GetValueOrDefault("ShortName", "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(resolver.Find).FirstOrDefault(x => x is not null);
            if (!files.TryGetValue(file, out var get)) { if (id is not null) c.Log.Add(ImportLog.Kind.Skipped, file); continue; }
            id ??= Collector.Unknown(full);
            var text = TextDecoder.Decode(get(), known);
            c.Log.Take(text); c.Title(id, full);
            var chapters = text.Text.Split(chapterSign, StringSplitOptions.None);
            var ch = 0;
            foreach (var chapter in chapters.Skip(1))
            {
                // the number of the chapter behind its sign, where there is one (a book may not have all of them)
                ch = ChapterBehindSign().Match(chapter) is { Success: true } said && Num(said.Groups[1].Value) is > 0 and < 200 and var number && number > ch ? number : ch + 1;
                var parts = chapter.Split(verseSign, StringSplitOptions.None);
                var last = 0;
                foreach (var part in parts.Skip(1))
                {
                    var m = QuoteVerse().Match(part);
                    if (!m.Success) { if (last > 0 && part.Trim().Length > 0) { c.Begin(id, ch, last); c.Gap(); Inline(c, part, id, ch, last); } continue; }
                    var (from, to) = VerseNumbers(m.Groups[1].Value);
                    if (from == 0) continue;
                    c.Begin(id, ch, from, to, row: from != last); last = from;
                    var lead = LeadingNumber().Match(part, m.Groups[1].Index);
                    // "4 – 3 000 talents" is no span
                    var rest = part[(to == 0 && lead.Success && m.Groups[1].Length > lead.Length && lead.Groups[1].Value != m.Groups[1].Value ? lead.Index + lead.Length : m.Length)..];
                    if (strong) rest = QuoteStrong().Replace(rest, x => $"<S>{x.Groups[1].Value}</S>");
                    Inline(c, rest, id, ch, from);
                }
                c.End();
            }
        }
        return Finish(c, head, iniName, languageCode);
    }

    [GeneratedRegex(@"^\s*(?:<[^<>]+>\s*)*(\d{1,3}(?:\s*[-–]\s*\d{1,3})?)[.:)]?(?:\s*</[^<>]+>)*")] private static partial Regex QuoteVerse();
    [GeneratedRegex(@"^(?:[^\d<>]{0,40}|<[^<>]*>)*?(\d{1,3})\s*[.:]?\s*<")] private static partial Regex ChapterBehindSign();
    [GeneratedRegex(@"(?<=\s|>)(\d{2,5})(?=[\s.,;:!?<)]|$)")] private static partial Regex QuoteStrong();
}
