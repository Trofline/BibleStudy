using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace BibleStudy.Core.Import;

/// <summary>USFM, the format translators work in, and USX, the same in XML: text, footnotes, headings, titles of the psalms, lines of poetry, words of Jesus, Strong's numbers.</summary>
public static partial class BibleImporters
{
    /// <summary>What the markers of USFM and USX mean; both readers hand it one marker after the other.</summary>
    sealed class UsfmState(Collector c)
    {
        enum Mode { Text, Heading, Skip, Name }

        static readonly HashSet<string> Text1 = [.. "p m po pr cls pmo pm pmc pmr pi mi nb pc ph b li lim lh lf tr th thr tc tcr thc tcc qd qr qc q qm pb psi phi sig lit".Split(' ')];
        static readonly HashSet<string> Headings = [.. "s ms sp sd qa d mte iex".Split(' ')];
        static readonly HashSet<string> Silent = [.. "id usfm ide sts rem h toc toca mt imt is ip ipi im imi ipq imq ipr iq ib ili iot io ie r mr sr cl cd restore periph lin img gloss cat".Split(' ')];
        // character markers whose content is no text of the verse
        static readonly HashSet<string> Hidden = [.. "va vp ca cp fig cat pro rq fm xop fr xo fv ndx wg wh wa jmp".Split(' ')];
        static readonly HashSet<string> NoText = [.. "FRT INT BAK CNC GLO TDX NDX OTH XXA XXB XXC XXD XXE XXF XXG".Split(' ')];

        string? _book; string _code = ""; int _chapter, _verse;
        Mode _mode = Mode.Skip;
        string _marker = "";
        readonly StringBuilder _heading = new();
        readonly List<string> _pending = [];
        StringBuilder? _note; bool _noteIsReference;
        int _hidden;
        bool _jesus;

        public void Book(string code)
        {
            Finish();
            code = code.Trim();
            _code = code.Length >= 3 ? code[..3].ToUpperInvariant() : code;
            _book = BookData.IsBook(_code) ? _code : NoText.Contains(_code) ? null : BookFromName(code) ?? Collector.Unknown(_code);
            _chapter = _verse = 0; _mode = Mode.Skip;
        }

        /// <summary>The end of a book or of the file.</summary>
        public void Finish()
        {
            EndNote(); EndHeading();
            if (_book is not null) foreach (var h in _pending) c.Heading(_book, Math.Max(1, _chapter), _verse + 1, h);
            _pending.Clear();
            _hidden = 0; _jesus = false;
            c.End();
        }

        public void Chapter(int number)
        {
            EndNote(); EndHeading(); c.End();
            if (number > 0) _chapter = number; else c.Log.Add(ImportLog.Kind.BadNumber, "\\c", _book ?? "");
            _verse = 0; _mode = Mode.Text; _jesus = false; _hidden = 0;
        }

        public void Verse(string number)
        {
            EndNote(); EndHeading();
            var (from, to) = VerseNumbers(number);
            _hidden = 0;
            if (_book is null) { c.End(); return; }
            if (from == 0) { if (!number.TrimStart().StartsWith('0')) c.Log.Add(ImportLog.Kind.BadNumber, "\\v " + number.Trim(), _book, _chapter, _verse); c.End(); return; }
            if (_chapter == 0) _chapter = 1;   // a book of one chapter without \c
            _verse = from; _mode = Mode.Text;
            c.Begin(_book, _chapter, from, to);
            foreach (var h in _pending) c.Heading(_book, _chapter, from, h);
            _pending.Clear();
            if (_jesus) c.Jesus(true);
        }

        /// <summary>A marker that begins a paragraph ("p", "q2", "s1"); false when it is none.</summary>
        public bool Paragraph(string marker, bool sure = false)
        {
            var name = marker.TrimEnd('1', '2', '3', '4', '5', '6', '7', '8', '9');
            var isText = Text1.Contains(name); var isHeading = Headings.Contains(name); var isSilent = Silent.Contains(name);
            if (!sure && !isText && !isHeading && !isSilent) return false;
            if (marker is "sig" or "lit" && !sure) return false;
            EndNote();
            if (name is "th" or "thr" or "tc" or "tcr" or "thc" or "tcc") { c.Gap(); return true; }
            EndHeading();
            _hidden = 0;
            if (_jesus) { c.Jesus(false); _jesus = false; }
            _marker = marker;
            _mode = isHeading ? Mode.Heading : isSilent ? name is "h" or "toc" ? Mode.Name : Mode.Skip : Mode.Text;
            if (_mode != Mode.Text) return true;
            if (name is "q" or "qm") c.Line(marker[^1] is >= '1' and <= '4' ? marker[^1] - '0' : 1); else c.Gap();
            return true;
        }

        public void Note(string kind) { EndNote(); _note = new StringBuilder(); _noteIsReference = kind is "x" or "ex"; }

        public void EndNote()
        {
            if (_note is null) return;
            _hidden = 0;
            var text = _note.ToString(); _note = null;
            if (_mode != Mode.Text || !c.IsOpen) return;
            if (_noteIsReference) { c.LeftOut(); c.Log.Add(ImportLog.Kind.CrossReferences); }
            else c.Note(text);
        }

        /// <summary>A character marker opens ("wj", "add", "nd").</summary>
        public void Open(string marker)
        {
            if (Hidden.Contains(marker)) { _hidden = 1; if (marker is "fig" or "fm") c.LeftOut(); }
            else if (_note is not null) _hidden = 0;   // the next part of the note
            else if (marker == "wj" && _mode == Mode.Text) { _jesus = true; c.Jesus(true); }
            else if (marker == "qs") c.Gap();
        }

        public void Close(string marker)
        {
            if (Hidden.Contains(marker)) _hidden = 0;
            else if (marker == "wj" && _jesus) { _jesus = false; c.Jesus(false); }
        }

        public bool InNote => _note is not null;
        public bool IsHidden => _hidden > 0;

        public void Text(string text, IReadOnlyCollection<string>? strongs = null)
        {
            if (_hidden > 0 || text.Length == 0) return;
            if (_note is not null) { _note.Append(text); return; }
            switch (_mode)
            {
                case Mode.Heading: _heading.Append(text); break;
                case Mode.Name: _heading.Append(text); break;
                case Mode.Text:
                    if (c.IsOpen) { if (strongs is { Count: > 0 }) c.Word(text, strongs); else c.Text(text); }
                    else if (_book is not null && _chapter > 0 && text.Any(TextRepair.IsLetter)) c.Log.Add(ImportLog.Kind.TextOutside, text.Trim(), _book, _chapter, _verse);
                    break;
            }
        }

        void EndHeading()
        {
            if (_heading.Length == 0) return;
            var text = Whitespace().Replace(_heading.ToString().Replace("//", " ").Replace('~', ' '), " ").Trim();
            _heading.Clear();
            if (text.Length == 0) return;
            if (_mode == Mode.Name) { if (_book is not null && _marker is "h" or "h1" or "toc2") c.Title(_book!, text); }
            else if (_mode == Mode.Heading) _pending.Add(text);
        }
    }

    /// <summary>Strong's numbers as files write them ("H7225", "strong:H0430", "G25", "b:H7225", "7225" with a known letter, the five digits of unfoldingWord) as "H7225".</summary>
    internal static List<string> Strongs(string? raw, char? letter = null, bool fiveDigits = false)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(raw)) return list;
        foreach (Match m in StrongNumber().Matches(raw))
        {
            var l = m.Groups["l"].Success ? char.ToUpperInvariant(m.Groups["l"].Value[0]) : letter;
            if (l is null) continue;
            if (l == 'A') l = 'H';
            var digits = m.Groups["n"].Value;
            if (fiveDigits && digits.Length == 5) digits = digits[..4];   // the last one tells apart meanings of the same number
            var n = Num(digits);
            if (n < 1 || n > (l == 'H' ? 9100 : 21_500)) continue;
            var id = $"{l}{n:D4}";
            if (!list.Contains(id)) list.Add(id);
        }
        return list;
    }

    [GeneratedRegex(@"(?<![A-Za-z0-9.])(?<l>[GgHhAa])?(?<n>\d{1,5})(?![\d.])")] private static partial Regex StrongNumber();

    static readonly string[] CharNames = [.. "add bk dc em bd bdit it no sc sup k nd ord pn png addpn qt qs qac rb ref sls tl w wj wit xt xta xot xnt xdc xk xq xt lik liv litl f fk fq fqa fl fw fp ft fdc fig fm fr fv xo xop va vp ca cp cat pro rq ndx wg wh wa jmp ior iqt rt efm sig lit".Split(' ')];

    static void ParseUsfm(string text, Collector c)
    {
        var s = new UsfmState(c);
        // a second kind of note: \f … \f* and its relatives
        var i = 0;
        string? word = null; var wordText = new StringBuilder(); var ruby = false;   // \w word|strong="H1"\w*
        void EndWord(string attributes)
        {
            if (word is null) return;
            var strongs = StrongAttribute().Match(attributes) is { Success: true } m ? Strongs(m.Groups[1].Value, fiveDigits: true) : null;
            var t = wordText.ToString(); word = null; wordText.Clear();
            s.Text(t, strongs);
        }
        void Text(string t)
        {
            if (t.Length == 0) return;
            if (word is not null) wordText.Append(t); else s.Text(t);
        }
        while (i < text.Length)
        {
            if (text[i] != '\\')
            {
                var stop = text.IndexOf('\\', i); if (stop < 0) stop = text.Length;
                var t = text[i..stop];
                i = stop;
                // "|" begins the attributes of the marker that closes next (\w … |lemma="x"\w*, \rb …|…\rb*, \fig …|…\fig*)
                var bar = t.IndexOf('|');
                if (bar >= 0 && (word is not null || ruby || ClosesNext().IsMatch(text.AsSpan(stop, Math.Min(12, text.Length - stop)))))
                {
                    Text(Plain(t[..bar]));
                    EndWord(t[bar..]);
                    continue;
                }
                Text(Plain(t));
                continue;
            }
            var m = UsfmMarker().Match(text, i);
            if (!m.Success) { if (i + 1 < text.Length && text[i + 1] == '*') { i += 2; continue; } i++; continue; }
            i = m.Index + m.Length;
            var name = m.Groups["m"].Value.ToLowerInvariant();
            if (m.Groups["ms"].Success)
            {
                // a milestone (\qt-s |who="Pilate"\*, \zaln-s | …\*): no text of its own
                var end = text.IndexOf(@"\*", i, StringComparison.Ordinal);
                if (end >= 0 && end - i < 600 && text.IndexOf('\n', i) is var nl && (nl < 0 || nl > end)) i = end + 2;
                continue;
            }
            if (m.Groups["end"].Success)
            {
                if (name is "w") { EndWord(""); continue; }
                EndWord("");
                if (name == "rb") ruby = false;
                if (name is "f" or "fe" or "ef" or "x" or "ex") s.EndNote(); else s.Close(name);
                continue;
            }
            if (word is not null && name is not "w" && !CharNames.Contains(name)) EndWord("");
            switch (name)
            {
                case "id": { var line = Line(); s.Book(line.TrimStart().Split([' ', '\t', '-'], 2)[0]); break; }
                case "c": { var n = LeadingNumber().Match(text, i); if (n.Success) i = n.Index + n.Length; s.Chapter(n.Success ? Num(n.Groups[1].Value) : 0); break; }
                case "v":
                {
                    var n = VerseMark().Match(text, i);
                    // "\v 4 – 3 000 talents": what does not go up is no span of verses but the text
                    if (n.Success && VerseNumbers(n.Groups[1].Value).To == 0 && LeadingNumber().Match(text, i) is { Success: true } first) { i = first.Index + first.Length; if (i < text.Length && char.IsAsciiLetterLower(text[i]) && n.Index + n.Length > i) i++; if (i < text.Length && text[i] is ' ' or '\t') i++; s.Verse(first.Groups[1].Value); break; }
                    if (n.Success) i = n.Index + n.Length;
                    s.Verse(n.Success ? n.Groups[1].Value : text.Substring(i, Math.Min(8, text.Length - i)));
                    break;
                }
                case "f" or "fe" or "ef" or "x" or "ex":
                {
                    EndWord("");
                    var caller = NoteCaller().Match(text, i); if (caller.Success) i = caller.Index + caller.Length;
                    s.Note(name);
                    break;
                }
                case "w" or "+w": EndWord(""); word = "w"; break;
                default:
                    if (s.Paragraph(name)) break;
                    if (name == "rb") ruby = true;
                    if (CharNames.Contains(name)) { s.Open(name); break; }
                    // an unknown marker at the start of a line is a paragraph of the translators' own; its text is kept
                    if (name[0] == 'z' || i < 0) break;
                    c.Log.Add(ImportLog.Kind.CodesRemoved, "\\" + name);
                    if (m.Index == 0 || text[m.Index - 1] is '\n' or '\r') s.Paragraph(name, sure: true);
                    break;
            }
        }
        EndWord("");
        s.Finish();

        string Line() { var end = text.IndexOf('\n', i); if (end < 0) end = text.Length; var t = text[i..end]; i = end; return t; }
        static string Plain(string t) => t.Contains('~') || t.Contains("//") ? t.Replace("//", " ").Replace('~', ' ') : t;
    }

    // the marker with the one space or line end behind it; "+" of a nested one, "-s"/"-e" of a milestone
    [GeneratedRegex(@"\G\\(?<n>\+)?(?<m>[A-Za-z]+\d*)(?:(?<ms>-[se])|(?<end>\*)|(?:[ \t]|\r?\n)?)")] private static partial Regex UsfmMarker();
    [GeneratedRegex(@"\G\s*(\d{1,3})")] private static partial Regex LeadingNumber();
    [GeneratedRegex(@"\G\s*((?:\d{1,3})\p{L}?(?![\p{L}\p{M}])(?:[\u200E\u200F]?\s?[-–—,][\u200E\u200F]?\s?\d{1,3}(?!\d)(?:[a-z](?!\p{L})|(?![A-Za-z])))*)[\u200E\u200F]?[ \t]?")] private static partial Regex VerseMark();
    [GeneratedRegex(@"\G\s*(?:[+\-*†‡§]|[\p{L}\d]{1,3})(?=\s|\\)\s?")] private static partial Regex NoteCaller();
    [GeneratedRegex(@"\G?^\\\+?[A-Za-z]+\d*\*")] private static partial Regex ClosesNext();
    [GeneratedRegex(@"strong\s*=\s*""([^""]*)""", RegexOptions.IgnoreCase)] private static partial Regex StrongAttribute();

    /// <summary>One USX file (a whole Bible has one for each book).</summary>
    static void ReadUsxInto(string xml, Collector c)
    {
        var r = new MarkupReader(xml);
        var s = new UsfmState(c);
        var stack = new Stack<string>();
        while (r.Read())
        {
            if (r.Type == MarkupReader.Node.Text) { s.Text(r.Value.Contains('\n') ? r.Value.Trim('\r', '\n') is var t && string.IsNullOrWhiteSpace(t) ? "" : r.Value : r.Value); continue; }
            var name = r.Name;
            if (r.Type == MarkupReader.Node.End)
            {
                if (name == "note") s.EndNote();
                else if (name == "char" && stack.Count > 0) s.Close(stack.Pop());
                continue;
            }
            var style = (r.Get("style") ?? "").TrimStart('+').ToLowerInvariant();
            switch (name)
            {
                case "book": s.Book(r.Get("code", "id") ?? ""); r.Skip(); break;
                case "chapter": if (r.Get("eid") is null || r.Get("number") is not null) s.Chapter(Num(r.Get("number") ?? "")); break;
                case "verse": if (r.Get("number") is { } number) s.Verse(number); break;   // (<verse eid="…"/> only ends one)
                case "note": s.Note(style); if (r.IsEmpty) s.EndNote(); break;
                case "para" or "cell" or "row": if (name == "cell") s.Paragraph("tc"); else if (style.Length > 0) s.Paragraph(style, sure: true); break;
                case "optbreak": s.Text(" "); break;
                case "figure": r.Skip(); break;
                case "char":
                    if (r.IsEmpty) break;
                    if (style == "w" && !s.InNote && r.Get("strong") is { Length: > 0 } strong) { s.Text(r.Skip(), Strongs(strong, fiveDigits: true)); break; }
                    stack.Push(style); s.Open(style);
                    break;
            }
        }
        s.Finish();
        if (r.Unclosed > 0) c.Log.Add(ImportLog.Kind.Truncated);
    }
}
