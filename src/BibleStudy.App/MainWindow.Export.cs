using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Print / PDF and slides. Everything is written as a self-contained HTML page into Documents\BibleStudy\Export and opened in the
/// browser; the print page opens the print dialog right away (choose "Save as PDF" there), the slides are a full-screen show.
/// </summary>
public partial class MainWindow
{
    static string H(string s) => WebUtility.HtmlEncode(s);

    static string ExportFolder
    {
        get
        {
            var dir = Environment.GetEnvironmentVariable("BIBLESTUDY_EXPORTDIR") is { Length: > 0 } custom ? custom : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "BibleStudy", "Export");   // the variable is for automated tests
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    static string SafeName(string s, string fallback)
    {
        var name = string.Concat((s.Trim().Length > 0 ? s.Trim() : fallback).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        return name.Length <= 120 ? name : name[..(char.IsHighSurrogate(name[119]) ? 119 : 120)].TrimEnd(' ', '.');   // a file name may have 255 bytes: a long title or search could not be saved at all
    }

    const string PrintCss = "body{font-family:Georgia,'Times New Roman',serif;max-width:760px;margin:36px auto;padding:0 20px;line-height:1.55;color:#222}"
        + "h1{margin-bottom:2px}h2{border-bottom:1px solid #ccc;padding-bottom:3px;margin-top:26px}h3{margin-bottom:4px}"
        + ".meta{color:#666;margin-top:0}blockquote{border-left:4px solid #c9a227;margin:12px 0;padding:2px 14px;background:#faf6e8}"
        + "li{margin:3px 0}.done{color:#666}.small{color:#888;font-size:.85em}footer{margin-top:40px;color:#999;font-size:.8em;border-top:1px solid #ddd;padding-top:6px}"
        + "@media print{body{margin:0;max-width:none}h2,h3{break-after:avoid}blockquote,li{break-inside:avoid}}";

    /// <summary>Writes a print page and opens it; the browser's print dialog appears at once.</summary>
    void ExportPrint(string title, string bodyHtml, string fileName)
    {
        var html = "<!doctype html><html lang=\"" + Loc.Code + "\"><meta charset=\"utf-8\"><title>" + H(title) + "</title><style>" + PrintCss + MarkdownCss + "</style>"
                 + bodyHtml + "<footer>BibleStudy · " + DateTime.Now.ToString("d") + "</footer>"
                 + "<script>addEventListener('load',()=>setTimeout(()=>print(),400))</script></html>";
        OpenExported(fileName + ".html", html, L("Zum Drucken gespeichert: {0}", ""));
    }

    void OpenExported(string fileName, string html, string statusPrefix)
    {
        string path;
        try
        {
            path = Path.Combine(ExportFolder, fileName);
            File.WriteAllText(path, html, new UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { StatusText.Text = L("Speichern nicht möglich: ") + NetError.Describe(ex); return; }   // still open in another program, or a full disk
        StatusText.Text = statusPrefix + path;
        try { Shell.Open(path); } catch { /* no default browser: the path is in the status line */ }
    }

    /// <summary>The little Markdown the editor uses: headings, quotes, lists, bold, italic; [[links]] become plain titles.</summary>
    /// <summary>Set by the window: the data address of a picture of the open vault (for the pages of exports and handouts).</summary>
    static Func<string, string?>? ImageUri;

    static string MarkdownToHtml(string md, Func<long?, string, string?>? hrefOf = null, Func<string, string?>? verseHref = null)
    {
        md = Regex.Replace(md, "<!--.*?-->", "", RegexOptions.Singleline);
        string Inline(string s)
        {
            // code, signs kept as they are and web links become stand-ins first, so nothing below changes them
            var kept = new List<string>();
            string Keep(string html) { kept.Add(html); return $"{kept.Count - 1}"; }
            s = Regex.Replace(s, @"\\([\\`*_{}\[\]()#+\-.!|~=>])|`([^`]+)`", m => Keep(m.Groups[1].Success ? H(m.Groups[1].Value) : "<code>" + H(m.Groups[2].Value) + "</code>"));
            s = Regex.Replace(s, @"!\[([^\]]*)\]\(([^)\s]+)(?:\s+""[^""]*"")?\)", m => Keep(SafeHref(m.Groups[2].Value) is { } u ? $"<img src=\"{H(u)}\" alt=\"{H(m.Groups[1].Value)}\" style=\"max-width:100%;height:auto\">" : H(m.Groups[1].Value)));
            s = Regex.Replace(s, @"(?<!\[)\[([^\]\[^][^\]]*)\]\(([^)\s]+)(?:\s+""[^""]*"")?\)", m => SafeHref(m.Groups[2].Value) is { } u ? Keep($"<a class=\"web\" href=\"{H(u)}\">") + m.Groups[1].Value + Keep("</a>") : m.Groups[1].Value);
            s = Regex.Replace(s, @"<((?:https?://|mailto:)[^>\s]+)>|(https?://[^\s<>()\[\]]*[^\s<>()\[\].,;:!?'""])", m =>
            {
                var u = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                return Keep($"<a class=\"web\" href=\"{H(u)}\">{H(u.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? u[7..] : u)}</a>");
            });
            s = Regex.Replace(s, @"\[\^([^\]\s]+)\]", m => Keep($"<sup class=\"fn\"><a href=\"#fn-{H(m.Groups[1].Value)}\">{H(m.Groups[1].Value)}</a></sup>"));
            // verse references become stand-ins too, so the steps below (encoding, bold, italic) leave the finished link alone
            var verseLinks = new List<string>();
            if (verseHref is not null)
                s = DocumentLinks.ReplaceVerses(s, span =>
                {
                    if (verseHref(span) is not { } href) return null;
                    verseLinks.Add($"<a href=\"{H(href)}\">{H(span)}</a>");
                    return $"{verseLinks.Count - 1}";
                });
            s = Inline2(s);
            for (var i = 0; i < verseLinks.Count; i++) s = s.Replace($"{i}", verseLinks[i]);
            for (var i = kept.Count - 1; i >= 0; i--) s = s.Replace($"{i}", kept[i]);
            return s;
        }
        string Inline2(string s)
        {
            s = H(s);
            // [[Title|text]]: the text (or the title) shown, as a link when the document is part of the page
            s = Regex.Replace(s, @"\[\[(?:#(?<id>\d+):)?(?<t>[^\]|#]+)(?:[|#](?<a>[^\]]*))?\]\]", m =>
            {
                var shown = m.Groups["a"].Success && m.Groups["a"].Value.Trim().Length > 0 ? m.Groups["a"].Value.Trim() : m.Groups["t"].Value.Trim();
                long? number = long.TryParse(m.Groups["id"].Value, out var n) ? n : null;
                return hrefOf?.Invoke(number, WebUtility.HtmlDecode(m.Groups["t"].Value).Trim()) is { } href ? $"<a href=\"{H(href)}\">{shown}</a>" : shown;
            });
            s = Regex.Replace(s, @"\*\*\*(.+?)\*\*\*", "<b><i>$1</i></b>");
            s = Regex.Replace(s, @"\*\*(.+?)\*\*|(?<![\w_])__(.+?)__(?![\w_])", "<b>$1$2</b>");
            s = Regex.Replace(s, @"(?<![\*\w])\*(?!\s)(.+?)(?<!\s)\*(?![\*\w])|(?<![\w_])_(?!\s)([^_]+?)(?<!\s)_(?![\w_])", "<i>$1$2</i>");
            s = Regex.Replace(s, @"~~(.+?)~~", "<del>$1</del>");
            s = Regex.Replace(s, @"==([^=\s](?:.*?[^=\s])?)==", "<mark>$1</mark>");
            return s;
        }
        var sb = new StringBuilder();
        var lists = new Stack<(string Kind, int Indent)>();
        void CloseList(int toIndent = -1) { while (lists.Count > 0 && lists.Peek().Indent > toIndent) sb.Append("</" + lists.Pop().Kind + ">"); }
        var para = new List<string>();
        void FlushPara() { if (para.Count > 0) { sb.Append("<p>" + string.Join("<br>", para.Select(Inline)) + "</p>"); para.Clear(); } }
        var quote = new List<string>();
        void FlushQuote() { if (quote.Count > 0) { sb.Append("<blockquote>" + string.Join("<br>", quote.Select(Inline)) + "</blockquote>"); quote.Clear(); } }
        void FlushAll() { FlushPara(); FlushQuote(); CloseList(); }
        var notes = new List<(string Name, string Text)>();
        var lines = md.ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            if (line.Length == 0) { FlushAll(); continue; }
            if (DocFence().Match(line) is { Success: true } fence)
            {
                FlushAll();
                var code = new List<string>();
                for (i++; i < lines.Length && !lines[i].TrimStart().StartsWith(fence.Groups[1].Value, StringComparison.Ordinal); i++) code.Add(lines[i]);
                sb.Append("<pre><code>" + H(string.Join("\n", code)) + "</code></pre>");
                continue;
            }
            if (DocImageLine().Match(line) is { Success: true } pic)
            {
                FlushAll();
                if (ImageUri?.Invoke(pic.Groups["id"].Value) is { } uri) sb.Append($"<p><img src=\"{uri}\" alt=\"{H(pic.Groups["n"].Value)}\" style=\"max-width:100%;height:auto\"></p>");
                continue;
            }
            if (Regex.IsMatch(line, @"^\s*([-*_])\s*(\1\s*){2,}$")) { FlushAll(); sb.Append("<hr>"); continue; }
            if (i + 1 < lines.Length && line.Contains('|') && TableRule().IsMatch(lines[i + 1].Trim()))
            {
                FlushAll();
                var align = TableCells(lines[i + 1]).Select(c => c.StartsWith(':') && c.EndsWith(':') ? "center" : c.EndsWith(':') ? "right" : "").ToArray();
                string Row(string row, string tag) => "<tr>" + string.Concat(TableCells(row).Select((c, k) =>
                    $"<{tag}{(k < align.Length && align[k].Length > 0 ? $" style=\"text-align:{align[k]}\"" : "")}>{Inline(c)}</{tag}>")) + "</tr>";
                sb.Append("<table><thead>" + Row(line, "th") + "</thead><tbody>");
                for (i += 2; i < lines.Length && lines[i].Trim().Length > 0 && lines[i].Contains('|'); i++) sb.Append(Row(lines[i], "td"));
                i--;
                sb.Append("</tbody></table>");
                continue;
            }
            if (FootnoteDef().Match(line) is { Success: true } def)
            {
                FlushAll();
                var text = def.Groups["t"].Value;
                for (; i + 1 < lines.Length && lines[i + 1].StartsWith("    ", StringComparison.Ordinal); i++) text += " " + lines[i + 1].Trim();
                notes.Add((def.Groups["n"].Value, text));
                continue;
            }
            var h = Regex.Match(line, @"^(#{1,6})\s+(.*)$");
            if (h.Success) { FlushAll(); var n = h.Groups[1].Length; sb.Append($"<h{n}>{Inline(h.Groups[2].Value)}</h{n}>"); continue; }
            if (line.TrimStart().StartsWith('>')) { FlushPara(); CloseList(); quote.Add(Regex.Replace(line.TrimStart(), @"^(>\s?)+", "")); continue; }
            FlushQuote();
            var li = Regex.Match(line, @"^(?<ind>\s*)(?<m>[-*+•]|\d+[.)])\s+(?<task>\[[ xX]\]\s+)?(?<t>.*)$");
            if (li.Success && !DocumentLinks.StartsWithNumberedBook(line))
            {
                FlushPara();
                var indent = li.Groups["ind"].Value.Replace("\t", "    ").Length;
                var kind = char.IsDigit(li.Groups["m"].Value[0]) ? "ol" : "ul";
                CloseList(indent);
                // a list goes on with the number it was given: with a blank line or a sentence between its points every point became number 1
                var open = kind == "ol" && int.TryParse(li.Groups["m"].Value[..^1], out var number) && number != 1 ? $"<ol start=\"{number}\">" : "<" + kind + ">";
                if (lists.Count == 0 || lists.Peek().Indent < indent) { lists.Push((kind, indent)); sb.Append(open); }
                else if (lists.Peek().Kind != kind) { sb.Append("</" + lists.Pop().Kind + ">" + open); lists.Push((kind, indent)); }
                var task = li.Groups["task"].Value.Trim();
                sb.Append(task.Length > 0 ? $"<li class=\"task\"><span class=\"box\">{(task is "[ ]" ? "☐" : "☑")}</span> {Inline(li.Groups["t"].Value)}</li>" : "<li>" + Inline(li.Groups["t"].Value) + "</li>");
                continue;
            }
            CloseList(); para.Add(line);
        }
        FlushAll();
        if (notes.Count > 0)
            sb.Append("<section class=\"footnotes\"><hr>" + string.Concat(notes.Select(x => $"<p id=\"fn-{H(x.Name)}\"><sup>{H(x.Name)}</sup> {Inline(x.Text)}</p>")) + "</section>");
        return sb.ToString();
    }

    /// <summary>A link of a document that may go into an exported page: a web page or an e-mail address, nothing that runs a script.</summary>
    static string? SafeHref(string url)
    {
        if (Regex.IsMatch(url, @"^(https?:|mailto:|#)", RegexOptions.IgnoreCase)) return url;
        if (Regex.IsMatch(url, @"^[\w-]+(\.[\w-]+)+(/\S*)?$")) return "https://" + url;
        return null;
    }

    /// <summary>What the pages of exports need for tables, code, task lists and footnotes.</summary>
    const string MarkdownCss = "table{border-collapse:collapse;margin:.8em 0;width:100%;break-inside:avoid}th,td{border:1px solid #ccc;padding:5px 9px;text-align:left;vertical-align:top}"
        + "th{background:#f1efe9}pre{background:#f4f4f4;border-radius:6px;padding:9px 12px;white-space:pre-wrap;font-size:.88em}code{font-family:Consolas,Menlo,monospace;background:#f1f1f1;border-radius:3px;padding:0 3px}"
        + "pre code{background:none;padding:0}mark{background:#fbe97a}li.task{list-style:none;margin-left:-1.2em}li.task .box{font-family:sans-serif}a.web{text-decoration:underline}"
        + ".footnotes{font-size:.88em;margin-top:2em}.footnotes hr{width:30%;margin-left:0}hr{border:0;border-top:1px solid #ccc;margin:1.2em 0}";

    // ---- what can be printed -------------------------------------------------------------------------------------------

    void PrintPrayers()
    {
        var all = _vault.GetPrayers();
        var sb = new StringBuilder($"<h1>{H(L("Gebetsliste"))}</h1>");
        string Item(Prayer p) =>
            $"<li>{(p.Answered is not null ? "<span class=\"done\">" : "<span>")}{H(p.Text)}" + (p.Ref is { } r ? $" <i>({H(Label(r))})</i>" : "")
            + $" <span class=\"small\">{p.Created.ToString("d", Loc.Culture)}" + (p.Answered is { } answered ? $" → {answered.ToString("d", Loc.Culture)}" : "") + "</span>"
            + (p.Answered is not null && p.Note.Length > 0 ? $"<br><span class=\"small\">{H(p.Note)}</span>" : "") + "</span></li>";
        var open = all.Where(p => p.Answered is null).ToList();
        var done = all.Where(p => p.Answered is not null).ToList();
        sb.Append($"<h2>{H(L("OFFEN ({0})", open.Count))}</h2><ul>" + string.Concat(open.Select(Item)) + "</ul>");
        if (done.Count > 0) sb.Append($"<h2>{H(L("ERHÖRT UND ERLEDIGT ({0})", done.Count))}</h2><ul>" + string.Concat(done.Select(Item)) + "</ul>");
        ExportPrint(L("Gebetsliste"), sb.ToString(), SafeName(L("Gebetsliste"), "prayers"));
    }

    void PrintPlan()
    {
        var plan = Plans.FirstOrDefault(p => p.Id == _settings.PlanId);
        if (plan is null || !DateTime.TryParse(_settings.PlanStart, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var start)) return;
        var sb = new StringBuilder($"<h1>{H(plan.Name)}</h1><p class=\"meta\">{H(plan.About)} · {H(L("{0} Tage", plan.Days))}</p><ul style=\"list-style:none;padding:0\">");
        for (var d = 1; d <= plan.Days; d++)
        {
            var chapters = PlanDay(plan, d);
            var done = chapters.Count > 0 && chapters.All(c => _read.Contains(c));
            var refs = string.Join(", ", chapters.GroupBy(c => c.Book).Select(g => g.Count() == 1 ? $"{BookName(g.Key)} {g.First().Chapter}" : $"{BookName(g.Key)} {g.First().Chapter}–{g.Last().Chapter}"));
            sb.Append($"<li>{(done ? "☑" : "☐")} <b>{H(L("Tag {0}", d))}</b> <span class=\"small\">{start.AddDays(d - 1).ToString("d", Loc.Culture)}</span> · {H(refs)}</li>");
        }
        sb.Append("</ul>");
        ExportPrint(plan.Name, sb.ToString(), SafeName(plan.Name, "plan"));
    }

    void PrintSermon()
    {
        var sb = new StringBuilder($"<h1>{H(_sermon.Title)}</h1><p class=\"meta\">{H(_sermon.Passage)} · {_sermon.Minutes} min</p>");
        if (_sermon.Message.Length > 0) sb.Append($"<blockquote>{H(_sermon.Message)}</blockquote>");
        foreach (var s in _sermon.Sections)
        {
            sb.Append($"<h2>{H(s.Heading)} <span class=\"small\">({s.Minutes} min)</span></h2>");
            if (s.Verses.Count > 0) sb.Append($"<p><i>{H(string.Join(" · ", s.Verses.Select(VerseLabel)))}</i></p>");
            foreach (var para in s.Notes.Split("\n\n", StringSplitOptions.RemoveEmptyEntries)) sb.Append($"<p>{H(para).Replace("\n", "<br>")}</p>");
        }
        ExportPrint(_sermon.Title, sb.ToString(), SafeName(_sermon.Title, L("Predigt")));
    }

    /// <summary>A handout for the listeners: key message, the outline with the Bible verses written out, and ruled space for their own notes.
    /// The speaker's notes stay out of it. Opens the print dialog like the other print pages (choose "Save as PDF").</summary>
    async Task PrintListenerHandoutAsync()
    {
        var t = TranslationBox.SelectedItem as TranslationInfo;
        var cache = new Dictionary<(string, int), Chapter?>();
        var sb = new StringBuilder("<style>.lines{height:" + "84px;background:repeating-linear-gradient(to bottom,transparent 0,transparent 27px,#bbb 27px,#bbb 28px);margin:6px 0 4px}"
            + ".verse{margin:6px 0 2px;font-style:italic}.ref{color:#666;font-size:.85em;margin:0 0 8px}h2{break-before:auto}</style>");
        sb.Append($"<h1>{H(_sermon.Title.Length > 0 ? _sermon.Title : L("Predigt"))}</h1><p class=\"meta\">{H(_sermon.Passage)}</p>");
        if (_sermon.Message.Length > 0) sb.Append($"<blockquote>{H(_sermon.Message)}</blockquote>");
        var n = 0;
        foreach (var s in _sermon.Sections)
        {
            sb.Append($"<h2>{++n}. {H(s.Heading)}</h2>");
            foreach (var key in s.Verses)
            {
                var p = key.Split('|');
                var text = "";
                if (t is not null && p.Length == 3 && int.TryParse(p[1], out var ch) && int.TryParse(p[2], out var vs))
                {
                    if (!cache.TryGetValue((p[0], ch), out var chapter))
                        try { cache[(p[0], ch)] = chapter = await _provider.GetChapterAsync(t.Id, p[0], ch); } catch { cache[(p[0], ch)] = chapter = null; }
                    text = chapter?.Verses.FirstOrDefault(v => v.Number == vs) is { } verse ? string.Concat(verse.Segments.Where(x => x.NoteId is null).Select(x => x.Text)).Trim() : "";
                }
                if (text.Length > 0) sb.Append($"<p class=\"verse\">{H(text)}</p>");
                sb.Append($"<p class=\"ref\">{H(VerseLabel(key))}{(t is not null && text.Length > 0 ? " · " + H(t.ShortName) : "")}</p>");
            }
            sb.Append("<div class=\"lines\"></div>");
        }
        var myNotes = L("Meine Notizen");
        sb.Append($"<h2>{H(myNotes)}</h2><div class=\"lines\" style=\"height:168px\"></div>");
        ExportPrint(_sermon.Title, sb.ToString(), SafeName(_sermon.Title, L("Predigt")) + "-" + L("Handout"));
    }

    // ---- slides --------------------------------------------------------------------------------------------------------

    async Task ExportSlidesAsync()
    {
        var t = TranslationBox.SelectedItem as TranslationInfo;
        var slides = new List<string>();
        string Slide(string inner, string cls = "") => $"<section class=\"{cls}\">{inner}</section>";
        slides.Add(Slide($"<h1>{H(_sermon.Title.Length > 0 ? _sermon.Title : L("Predigt"))}</h1><p class=\"ref\">{H(_sermon.Passage)}</p>", "title"));
        if (_sermon.Message.Length > 0) slides.Add(Slide($"<p class=\"big\">{H(_sermon.Message)}</p>", "message"));
        var cache = new Dictionary<(string, int), Chapter?>();
        foreach (var s in _sermon.Sections)
        {
            slides.Add(Slide($"<h2>{H(s.Heading)}</h2>", "heading"));
            foreach (var key in s.Verses)
            {
                var p = key.Split('|');
                string text = "";
                if (t is not null && p.Length == 3 && int.TryParse(p[1], out var ch) && int.TryParse(p[2], out var vs))
                {
                    if (!cache.TryGetValue((p[0], ch), out var chapter))
                        try { cache[(p[0], ch)] = chapter = await _provider.GetChapterAsync(t.Id, p[0], ch); } catch { cache[(p[0], ch)] = chapter = null; }
                    text = chapter?.Verses.FirstOrDefault(v => v.Number == vs) is { } verse ? string.Concat(verse.Segments.Where(x => x.NoteId is null).Select(x => x.Text)).Trim() : "";
                }
                slides.Add(Slide($"<p class=\"verse\">{H(text)}</p><p class=\"ref\">{H(VerseLabel(key))}{(t is not null ? " · " + H(t.ShortName) : "")}</p>", "bible"));
            }
        }
        var html = "<!doctype html><html lang=\"" + Loc.Code + "\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>" + H(_sermon.Title) + "</title><style>"
            + "html,body{margin:0;height:100%;background:#111;color:#f3efe6;font-family:Georgia,'Times New Roman',serif;overflow:hidden}"
            + "section{display:none;position:absolute;inset:0;padding:7vh 9vw;box-sizing:border-box;flex-direction:column;justify-content:center}"
            + "section.on{display:flex}h1{font-size:6vw;margin:0 0 2vh;line-height:1.1}h2{font-size:5.5vw;margin:0;color:#e3b65f}"
            + ".ref{font-size:2.4vw;color:#b9b2a2;margin:2vh 0 0}.verse{font-size:3.6vw;line-height:1.35;margin:0}.big{font-size:4.4vw;line-height:1.3;margin:0;color:#e3b65f}"
            + ".heading{align-items:flex-start}.title{text-align:left}.bible{border-left:.8vw solid #e3b65f}"
            + "#n{position:fixed;right:2vw;bottom:2vh;font:14px sans-serif;color:#777}#h{position:fixed;left:2vw;bottom:2vh;font:14px sans-serif;color:#555}"
            + "</style><body>" + string.Concat(slides) + "<div id=\"h\">← → / Space · F</div><div id=\"n\"></div>"
            + "<script>const s=[...document.querySelectorAll('section')];let i=0;function go(k){i=Math.max(0,Math.min(s.length-1,k));s.forEach((e,j)=>e.classList.toggle('on',j==i));document.getElementById('n').textContent=(i+1)+' / '+s.length;location.hash=i+1}"
            + "addEventListener('keydown',e=>{if(['ArrowRight','ArrowDown','PageDown',' ','Enter'].includes(e.key)){go(i+1);e.preventDefault()}else if(['ArrowLeft','ArrowUp','PageUp','Backspace'].includes(e.key)){go(i-1);e.preventDefault()}else if(e.key=='f'||e.key=='F'){document.fullscreenElement?document.exitFullscreen():document.documentElement.requestFullscreen()}else if(e.key=='Home')go(0);else if(e.key=='End')go(s.length-1)});"
            + "addEventListener('click',e=>go(e.clientX<innerWidth/3?i-1:i+1));go((parseInt(location.hash.slice(1))||1)-1)</script></html>";
        OpenExported(SafeName(_sermon.Title, L("Predigt")) + "-slides.html", html, L("Folien gespeichert: {0}", ""));
    }
}
