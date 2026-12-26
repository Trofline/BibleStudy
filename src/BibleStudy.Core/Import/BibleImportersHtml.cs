using System.Text;
using System.Text.RegularExpressions;

namespace BibleStudy.Core.Import;

/// <summary>The web pages of a Bible (a single page, the pages of a site, the pages of an EPUB) as the lines <see cref="ReadLines(Collector, IEnumerable{string}, string?, LineStyle)"/> reads.</summary>
public static partial class BibleImporters
{
    static readonly HashSet<string> HtmlBlocks = [.. "p div li tr blockquote section article dd dt dl ul ol table tbody body html main pre aside center h1 h2 h3 h4 h5 h6 figure hr".Split(' ')];

    static IEnumerable<string> HtmlBibleLines(IReadOnlyList<(string Name, string Html)> pages)
    {
        var notes = HtmlNotes(pages, out var callers);
        foreach (var (name, html) in pages)
        {
            if (pages.Count > 1 && IsContents(html)) continue;
            // "GEN01.htm": the pages eBible.org gives out name the chapter
            if (PageName().Match(AnyPath.FileName(name)) is { Success: true } file && BookData.IsBook(file.Groups[1].Value.ToUpperInvariant()) && Num(file.Groups[2].Value) is > 0 and < 152 and var chapter)
                yield return $"# {ChapterMark}{file.Groups[1].Value.ToUpperInvariant()} {chapter}";
            foreach (var line in HtmlPageLines(name, html, notes, callers)) yield return line;
        }
    }

    /// <summary>A page that is nothing but links to the others.</summary>
    static bool IsContents(string html)
    {
        int all = 0, linked = 0, links = 0;
        var r = new MarkupReader(html); var inside = 0;
        while (r.Read())
        {
            if (r.Type == MarkupReader.Node.Text) { var n = r.Value.Count(char.IsLetterOrDigit); all += n; if (inside > 0) linked += n; }
            else if (r.Name is "head" or "script" or "style" && r.Type == MarkupReader.Node.Start) r.Skip();
            else if (r.Name == "a" && !r.IsEmpty) { if (r.Type == MarkupReader.Node.Start) { inside++; links++; } else inside--; }
        }
        return links >= 3 && linked > all * 0.7;
    }

    static IEnumerable<string> HtmlPageLines(string page, string html, Dictionary<string, string> notes, HashSet<string> callers)
    {
        var r = new MarkupReader(html);
        var line = new StringBuilder(); var lines = new List<string>(); var heading = false; var chapterHead = false;
        var open = new Stack<(string Name, bool Red)>();
        void Flush()
        {
            var t = Whitespace().Replace(line.ToString(), " ").Trim(); line.Clear();
            var bare = t.AsSpan().IndexOfAnyInRange('\uE000', '\uE00F') < 0 ? t : NotesAndMarks().Replace(t, "").Trim();
            if (bare.Length == 0) { if (t.Length > 0) line.Append(t); return; }   // a mark of the words of Jesus goes on into the next line
            lines.Add(heading ? (chapterHead ? "# " + ChapterMark : "# ") + bare.Replace("<sup>", "").Replace("</sup>", "") : t);
        }
        while (r.Read())
        {
            if (r.Type == MarkupReader.Node.Text) { line.Append(MarkedSign().Replace(r.Value, "")); continue; }
            var name = r.Name;
            if (r.Type == MarkupReader.Node.End)
            {
                if (HtmlBlocks.Contains(name)) { Flush(); heading = chapterHead = false; }
                if (open.Any(o => o.Name == name)) while (open.Count > 0) { var o = open.Pop(); if (o.Red) line.Append(JesusClose); if (o.Name == name) break; }
                continue;
            }
            var cls = r.Get("class") ?? ""; var id = r.Get("id") ?? r.Get("name");
            if (name is "script" or "style" or "head" or "nav" or "noscript" or "button" or "select" or "svg" || NavigationClass().IsMatch(cls)) { r.Skip(); continue; }
            if (id is not null && notes.ContainsKey(page + "#" + id)) { if (HtmlBlocks.Contains(name)) { r.Skip(); continue; } SkipNote(); continue; }
            if (name == "br") { Flush(); continue; }
            if (HtmlBlocks.Contains(name))
            {
                Flush();
                if (FootnoteClass().IsMatch(cls)) { r.Skip(); continue; }
                heading = name.Length == 2 && name[0] == 'h' && char.IsDigit(name[1]) || HeadingClass().IsMatch(cls); chapterHead = heading && ExplicitChapter().IsMatch(cls);
                if (!r.IsEmpty) open.Push((name, false));
                continue;
            }
            if (r.IsEmpty) continue;
            if (name == "a" && r.Get("href") is { } href && href.Contains('#') && callers.Contains(page + "|" + href))
            {
                r.Skip();
                line.Append(PdfBibleLayout.NoteOpen).Append(notes.GetValueOrDefault(Target(page, href), "")).Append(PdfBibleLayout.NoteClose);
                continue;
            }
            if (NoteClass().IsMatch(cls) || (r.Get("type") ?? "") is "noteref" or "footnote")
            {
                // the note itself in the text ("<span class="footnote">…"), or only its mark
                var text = Whitespace().Replace(r.Skip(), " ").Trim();
                text = NoteMark().Replace(text, "").Trim();
                line.Append(PdfBibleLayout.NoteOpen).Append(text.Length > 3 ? text : "").Append(PdfBibleLayout.NoteClose);
                continue;
            }
            if (CrossClass().IsMatch(cls)) { r.Skip(); line.Append(PdfBibleLayout.NoteOpen).Append(PdfBibleLayout.NoteClose); continue; }
            if (VerseClass().IsMatch(cls) || name == "sup" || name is "b" or "strong" or "small" or "span" or "a" && ChapterClass().IsMatch(cls))
            {
                var chapterClass = ChapterClass().IsMatch(cls) && !VerseClass().IsMatch(cls);
                var sure = VerseClass().IsMatch(cls);
                var inner = InnerIfNumber(html, r, name);
                if (inner is not null)
                {
                    var both = ChapterVerse().Match(inner + " ");
                    if (both.Success) { Flush(); line.Append(both.Groups[1].Value).Append(':').Append(both.Groups[2].Value).Append(' '); }
                    else if (chapterClass) { Flush(); lines.Add("# " + (ExplicitChapter().IsMatch(cls) ? ChapterMark : "") + inner); }
                    else line.Append("<sup>").Append(inner).Append("</sup>");
                    r.Skip();
                    continue;
                }
                if (name == "sup" && !sure)
                {
                    // the letter of a note without its text, a Strong's number: no part of the verse
                    var text = r.Skip();
                    if (text.Trim().Length > 3 && !StrongNumber().IsMatch(text)) line.Append(text); else line.Append(PdfBibleLayout.NoteOpen).Append(PdfBibleLayout.NoteClose);
                    continue;
                }
            }
            var red = name is "span" or "font" or "q" or "i" or "em" or "b" or "strong" && IsJesusTag("<" + r.Attributes + ">");
            if (red) line.Append(JesusOpen);
            open.Push((name, red));
        }
        Flush();
        return lines;

        // the text of a note that is marked only by an anchor at its beginning: up to the end of its paragraph
        void SkipNote() { while (r.Read()) if (r.Type != MarkupReader.Node.Text && HtmlBlocks.Contains(r.Name)) break; line.Clear(); }
    }

    static string Target(string page, string href)
    {
        var hash = href.IndexOf('#');
        var file = Uri.UnescapeDataString(href[..hash]);
        return (file.Length == 0 ? page : NormalizePath((page.Contains('/') ? page[..(page.LastIndexOf('/') + 1)] : "") + file)) + href[hash..];
    }

    /// <summary>The number inside a small element ("&lt;sup&gt;3&amp;nbsp;&lt;/sup&gt;", also with tags in it); null when it holds something else. The reader stays where it is.</summary>
    static string? InnerIfNumber(string html, MarkupReader r, string name)
    {
        var part = html.AsSpan(r.Position, Math.Min(400, html.Length - r.Position));
        var close = part.IndexOf("</" + name, StringComparison.OrdinalIgnoreCase);
        if (close < 0) return null;
        var text = System.Net.WebUtility.HtmlDecode(Tags().Replace(part[..close].ToString(), "")).Trim(' ', '\u00A0', '.', ':', ')', '(', '[', ']', '\u200E', '\u200F', '\r', '\n', '\t');
        return HtmlNumber().Match(text) is { Success: true } m ? m.Groups[1].Value : null;
    }

    /// <summary>The footnotes of pages that keep them apart from the text: what a small link ("*", a raised "3") leads to, when it stands further on.</summary>
    static Dictionary<string, string> HtmlNotes(IReadOnlyList<(string Name, string Html)> pages, out HashSet<string> callers)
    {
        callers = []; var wanted = new Dictionary<string, int>(); var order = 0;
        var places = new Dictionary<string, (int Order, string Text)>();
        foreach (var (page, html) in pages)
        {
            if (!html.Contains("href", StringComparison.OrdinalIgnoreCase)) { order += 1; continue; }
            foreach (Match m in NoteLink().Matches(html))
            {
                var href = System.Net.WebUtility.HtmlDecode(m.Groups["h"].Value); if (!href.Contains('#')) continue;
                var text = System.Net.WebUtility.HtmlDecode(Tags().Replace(m.Groups["t"].Value, "")).Trim();
                if (text.Length > 5) continue;
                var tag = m.Value[..m.Value.IndexOf('>')];
                var raised = m.Groups["t"].Value.Contains("<sup", StringComparison.OrdinalIgnoreCase) || m.Groups["s"].Success || tag.Contains("note", StringComparison.OrdinalIgnoreCase) || text.Length > 0 && !text.Any(char.IsDigit);
                if (!raised || VerseClass().IsMatch(HtmlAttribute("class", tag) ?? "")) continue;
                if (wanted.TryAdd(Target(page, href), order + m.Index)) { } 
                callers.Add(page + "|" + href);
            }
            order += html.Length + 1;
        }
        if (wanted.Count == 0) return [];
        order = 0;
        foreach (var (page, html) in pages)
        {
            foreach (Match m in WithId().Matches(html))
            {
                var key = page + "#" + System.Net.WebUtility.HtmlDecode(m.Groups["id"].Value);
                if (!wanted.TryGetValue(key, out var caller) || order + m.Index < caller || places.ContainsKey(key)) continue;
                // to the end of its paragraph, or to the next note
                var r = new MarkupReader(html[m.Index..Math.Min(html.Length, m.Index + 6000)]);
                var sb = new StringBuilder();
                if (!r.Read()) continue;
                var block = HtmlBlocks.Contains(r.Name);
                if (!block && VerseClass().IsMatch(r.Get("class") ?? "")) continue;   // the way back from a note to its verse
                if (block) { var verse = VerseClass().IsMatch(html.AsSpan(m.Index, Math.Min(200, html.Length - m.Index)).ToString()); if (verse) continue; sb.Append(r.Skip(" ")); }
                else while (r.Read()) { if (r.Type == MarkupReader.Node.Text) sb.Append(r.Value); else if (HtmlBlocks.Contains(r.Name) || r.Name == "br") break; else if (r.Type == MarkupReader.Node.Start && r.Get("id", "name") is { } other && wanted.ContainsKey(page + "#" + other)) break; }
                var text = NoteMark().Replace(Whitespace().Replace(sb.ToString(), " ").Trim(), "").Trim();
                if (text.Length is > 0 and < 4000) places[key] = (order + m.Index, MarkedSign().Replace(text, ""));
            }
            order += html.Length + 1;
        }
        // a link whose target was not found, or that leads back, is an ordinary one
        var found = places.ToDictionary(p => p.Key, p => p.Value.Text);
        callers.RemoveWhere(c => { var bar = c.IndexOf('|'); return !found.ContainsKey(Target(c[..bar], c[(bar + 1)..])); });
        return found;
    }

    [GeneratedRegex(@"(?<s><sup\b[^>]*>\s*(?:<[^>]+>\s*)?)?<a\b[^>]*?\bhref\s*=\s*[""'](?<h>[^""']*)[""'][^>]*>(?<t>.{0,200}?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex NoteLink();
    [GeneratedRegex(@"<[a-z][a-z0-9]*\b[^<>]*?\s(?:id|name)\s*=\s*[""'](?<id>[^""']+)[""'][^<>]*>", RegexOptions.IgnoreCase)] private static partial Regex WithId();
    [GeneratedRegex(@"^(\d{1,3}[a-z]?(?:\s*[-–]\s*\d{1,3}[a-z]?)?|\d{1,3}:\d{1,3})$")] private static partial Regex HtmlNumber();
    [GeneratedRegex(@"^\s*(?:\[?[*†‡§¶]+\]?|[\[(]?(?:\d{1,3}|[a-z]{1,2})[\])]|\d{1,3}\.|\^|↑|↩︎?)\s*")] private static partial Regex NoteMark();
    [GeneratedRegex(@"(?:^|[\s_-])(?:v|vn|vs|vers|verse|versenum|versenumber|verse-?n(?:um(?:ber)?|r|o)?|v-?num|vnumber|verset)\d*(?:$|[\s_])", RegexOptions.IgnoreCase)] private static partial Regex VerseClass();
    [GeneratedRegex(@"(?:^|[\s_-])(?:c|cn|cnum|chapter|chapternum|chapter-?num(?:ber)?|chapterlabel|psalmlabel|c-num|dropcap)(?:$|[\s_])", RegexOptions.IgnoreCase)] private static partial Regex ChapterClass();
    [GeneratedRegex(@"(?:^|\s)(?:tnav|bnav|nav\w*|toc|menu|breadcrumbs?|navigation|pagination|copyright)(?:$|\s)", RegexOptions.IgnoreCase)] private static partial Regex NavigationClass();
    [GeneratedRegex(@"(?:^|[\s_-])(?:chapterlabel|psalmlabel|chapter-?num(?:ber)?)(?:$|[\s_])", RegexOptions.IgnoreCase)] private static partial Regex ExplicitChapter();
    [GeneratedRegex(@"(?:^|\s)(?:s|s1|s2|s3|ms|ms1|mt|mt1|mt2|d|sp|heading\w*|section-?(?:head|title)\w*|subtitle|title|chapterlabel|psalmlabel|pericope)(?:$|\s)", RegexOptions.IgnoreCase)] private static partial Regex HeadingClass();
    [GeneratedRegex(@"(?:^|[\s_-])(?:foot|end)notes?(?:$|[\s_-])|^f$", RegexOptions.IgnoreCase)] private static partial Regex FootnoteClass();
    [GeneratedRegex(@"(?:^|[\s_-])(?:cross-?ref\w*|xref\w*|x|parallel|strong\w*|morph)(?:$|[\s_-])", RegexOptions.IgnoreCase)] private static partial Regex CrossClass();
    [GeneratedRegex(@"\uE000[^\uE001]*\uE001|[\uE000-\uE00F]")] private static partial Regex NotesAndMarks();
}
