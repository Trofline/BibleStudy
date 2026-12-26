using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace BibleStudy.Core.Import;

/// <summary>
/// The text of one verse with the codes of whatever program it was made for: MySword and TheWord ("&lt;WH7225&gt;", "&lt;RF&gt;…&lt;Rf&gt;"), MyBible ("&lt;S&gt;7225&lt;/S&gt;"),
/// e-Sword (RTF or HTML), ThML, plain HTML. Notes become footnotes, numbers go to their words, headings above the verse; words in angle brackets that are no code stay.
/// </summary>
public static partial class BibleImporters
{
    /// <summary>Writes the raw text of the open verse of <paramref name="c"/>.</summary>
    static void Inline(Collector c, string raw, string book, int chapter, int verse, bool plainOnly = false)
    {
        if (raw.Contains('\\') && RtfHint().IsMatch(raw)) raw = RtfVerse(raw);
        if (raw.Contains('{') && !plainOnly | raw.Contains("ote:")) raw = BraceNote().Replace(raw, m => m.Groups["n"].Success ? "<n>" + WebUtility.HtmlEncode(m.Groups["n"].Value) + "</n>" : " ");
        // a Hebrew module from which only the brackets of the tags were taken out: "big ב /big ראשית"
        if (raw.Contains("big ", StringComparison.Ordinal) || raw.Contains("small ", StringComparison.Ordinal)) raw = HebrewSize().Replace(raw, "$1");
        if (raw.Contains('&')) raw = EscapedTag().Replace(raw, "<$1>");
        if (raw.IndexOf('<') < 0) { c.Text(raw.Contains('&') ? WebUtility.HtmlDecode(raw) : raw); return; }
        var letter = BookData.IsOld(book) ? 'H' : 'G';
        var pos = 0; string? collect = null; var held = new StringBuilder(); var heldTag = "";
        var red = new Stack<(string Tag, bool Red)>();
        void Text(string t)
        {
            if (t.Length == 0) return;
            t = t.Contains('&') ? WebUtility.HtmlDecode(t) : t;
            if (collect is not null) held.Append(t); else c.Text(t);
        }
        void Hold(string end, string tag) { collect = end; heldTag = tag; held.Clear(); }
        void Release()
        {
            var t = held.ToString(); var kind = collect; collect = null;
            if (kind == "heading") c.Heading(book, chapter, verse, t);
            else if (kind == "number") { var numbers = Strongs(t, letter); if (numbers.Count > 0) { c.CloseWord(numbers); if (t.EndsWith(' ')) c.Gap(); } else c.LeftOut(); }
            else if (kind == "note") { if (t.Any(ch => TextRepair.IsLetter(ch) || char.IsDigit(ch))) c.Note(t); else c.LeftOut(); }
            else if (kind == "sup") { if (t.Trim().Length > 3 || t.Any(char.IsWhiteSpace) && t.Trim().Length > 2) c.Text(t); else if (Strongs(t) is { Count: > 0 } numbers) c.CloseWord(numbers); else c.LeftOut(); }
            else c.LeftOut();
        }
        foreach (Match m in AngleCode().Matches(raw))
        {
            if (m.Index < pos) continue;
            var end = m.Groups["end"].Success; var name = m.Groups["n"].Value; var lower = name.ToLowerInvariant(); var tag = m.Value;
            var known = true;
            Text(raw[pos..m.Index]);
            if (collect is not null)
            {
                // the end of what is being collected: "</n>", "<Rf>"
                if (end && lower == heldTag || !end && name == heldTag) Release();
                else if (!end && lower is "br" or "p" or "cm" or "cl") held.Append(' ');
                pos = m.Index + m.Length;
                continue;
            }
            if (IsWords(m)) { c.Text(tag); pos = m.Index + m.Length; continue; }
            // the codes of MySword and TheWord: a pair is told by its second letter ("<FR>" … "<Fr>")
            if (!end && GbfWord().Match(name) is { Success: true } w) { var numbers = Strongs(w.Groups[1].Value); if (numbers.Count > 0) c.CloseWord(numbers); }
            else if (!end && name.StartsWith("WT", StringComparison.Ordinal)) { }
            else if (!end && name == "RF") Hold("note", "Rf");
            else if (!end && name.StartsWith("TS", StringComparison.Ordinal) && name.Length <= 3) Hold("heading", "Ts");
            else if (name == "FR" && !end) c.Jesus(true);
            else if (name == "Fr" && !end) c.Jesus(false);
            else if (name is "CM" or "CL" or "CI" or "CG" or "CT") c.Gap();
            else if (GbfPair().IsMatch(name)) { if (name.StartsWith("PI", StringComparison.Ordinal) || name.StartsWith("PF", StringComparison.Ordinal)) c.Gap(); }
            else if (name.StartsWith("RX", StringComparison.Ordinal)) { c.LeftOut(); c.Log.Add(ImportLog.Kind.CrossReferences); }
            else switch (lower)
            {
                case "s" or "num" or "strong" when !end && !tag.Contains('='):
                {
                    // "<S>7225</S>" is a number; <s> around words is a style
                    var close = raw.IndexOf("</", m.Index + m.Length, StringComparison.Ordinal);
                    if (close > 0 && close - m.Index - m.Length < 40 && raw.AsSpan(m.Index + m.Length, close - m.Index - m.Length).IndexOfAnyInRange('0', '9') >= 0) Hold("number", lower);
                    break;
                }
                case "m" or "tvm" or "morph" or "script" or "head" when !end: if (!tag.EndsWith("/>", StringComparison.Ordinal)) Hold("skip", lower); break;
                case "style" when !end && !tag.Contains('='): Hold("skip", lower); break;
                case "n" or "note" or "not" or "f" or "fn" or "rf" or "footnote" when !end: if (!tag.EndsWith("/>", StringComparison.Ordinal)) Hold("note", lower); break;
                case "x" or "xref" or "scripref" or "ref" when !end: if (!tag.EndsWith("/>", StringComparison.Ordinal)) { Hold("skip", lower); c.Log.Add(ImportLog.Kind.CrossReferences); } break;
                case "sync" when !end: if (tag.Contains("trong", StringComparison.Ordinal)) c.CloseWord(Strongs(HtmlAttribute("value", tag), letter)); break;
                case "h" or "title" or "h1" or "h2" or "h3" or "h4" or "h5" when !end: Hold("heading", lower); break;
                case "j" or "red" or "wj" or "woj": c.Jesus(!end); break;
                case "sup" when !end: Hold("sup", lower); break;
                case "t" or "l" when !end && lower == "t": c.Line(1); break;
                case "br" or "p" or "pb" or "div" or "li" or "lb" or "tr" or "td" or "hr" or "table" or "ul" or "ol" or "blockquote" or "l" or "lg" or "t": c.Gap(); break;
                case "span" or "font" or "i" or "em" or "b" or "q" or "strong" or "u" or "small" or "big" or "center" or "sub" or "e" or "a" or "ins" or "cite" or "bdo" or "bdi" or "html" or "body" or "w" or "foreign" or "added" or "transchange" or "divinename" or "seg" or "hi" or "style"
                    or "s" or "num" or "m" or "n" or "f" or "x" or "h" or "sup" or "note" or "ref" or "scripref" or "sync" or "img" or "wbr" or "abbr" or "strike" or "tt" or "name" or "tvm" or "nobr":
                    if (!end)
                    {
                        if (HtmlAttribute("class", tag) is { } cls && NoteClass().IsMatch(cls) && !tag.EndsWith("/>", StringComparison.Ordinal)) { Hold("note", lower); break; }
                        if (tag.EndsWith("/>", StringComparison.Ordinal)) break;
                        var isRed = lower is "span" or "font" or "i" or "q" or "b" or "em" or "strong" && IsJesusTag(tag);
                        red.Push((lower, isRed)); if (isRed) c.Jesus(true);
                    }
                    else if (red.Any(r => r.Tag == lower)) while (red.Count > 0) { var r = red.Pop(); if (r.Red) c.Jesus(false); if (r.Tag == lower) break; }
                    break;
                default: known = false; break;
            }
            if (!known) { c.Text(tag); }
            pos = m.Index + m.Length;
        }
        Text(raw[pos..]);
        if (collect is not null) Release();   // a note that is never closed ends with its verse
        while (red.Count > 0) if (red.Pop().Red) c.Jesus(false);
    }

    /// <summary>"&lt;n words in brackets&gt;" are words of the translation, no code.</summary>
    static bool IsWords(Match m) => !m.Groups["end"].Success && m.Groups["rest"].Value is { Length: > 0 } rest && rest[0] is ' ' && !rest.Contains('=') && rest.Trim() != "/" && m.Groups["n"].Value is not ("RX" or "RF" or "TS");

    // ("<<No!>>" is a quotation)
    [GeneratedRegex(@"(?:(?<!<)|(?=<(?:C[MLI]|F[rRiI]|R[fF]|Ts|W[HGT][^<>]{1,20})>))<(?<end>/)?(?<n>[A-Za-z][A-Za-z0-9]{0,11}(?:\([a-z0-9]+\))?)(?<rest>[\s./:][^<>]{0,400})?>")] private static partial Regex AngleCode();
    [GeneratedRegex(@"^W([HG]\d{1,5})[a-z]?(?:\([a-z0-9]+\))?$")] private static partial Regex GbfWord();
    [GeneratedRegex(@"^(?:F[BIOUSVNLPCTKDE]|F[biousvnlpctkde]|P[IF]\d?|P[if]|Rf|Ts|H[IBR]|D[DTNSO]|D[dtnso]|J[LRCF]|C[A]|Z[ABGHJOPR]\w?)$")] private static partial Regex GbfPair();
    [GeneratedRegex(@"\b(?:big|small) ([\u05D0-\u05EA][\u0591-\u05C7]*) /(?:big|small)\s*")] private static partial Regex HebrewSize();
    [GeneratedRegex(@"(?<!&lt;)&lt;(/?[a-zA-Z][a-zA-Z0-9]{0,8}(?:\s[^&<>]{0,200})?/?)&gt;")] private static partial Regex EscapedTag();
    [GeneratedRegex(@"\{\s*(?:[Nn]ote|[Ff]n|[Ff]ootnote)\s*:\s*(?<n>[^{}]*)\}|\{[\u05E4\u05E1]\}")] private static partial Regex BraceNote();
    [GeneratedRegex(@"(?:^|[\s_-])(?:foot)?note(?:s|mark|text|ref)?(?:$|[\s_-])|^fn\d*$|^popup$", RegexOptions.IgnoreCase)] private static partial Regex NoteClass();
    [GeneratedRegex(@"\\(?:cf\d|par\b|'[0-9a-fA-F]{2}|u-?\d{2,5}|i\b|b\b|super|plain|pard|f\d|fs\d|ul\b|rtf|line\b|tab\b|nosupersub|viewkind|lang\d|ltrch|rtlch|qc|ql|uc\d)")] private static partial Regex RtfHint();

    // ---- RTF inside a verse (e-Sword) ----------------------------------------------------------------------------------------------

    /// <summary>The RTF of one e-Sword verse as the tags <see cref="Inline"/> reads: raised Strong's numbers, green raised note marks, red words of Jesus.</summary>
    static string RtfVerse(string rtf)
    {
        var sb = new StringBuilder(rtf.Length);
        var state = (Super: false, Red: false, Skip: false, Hidden: false); var stack = new Stack<(bool Super, bool Red, bool Skip, bool Hidden)>();
        var written = (Super: false, Red: false);
        var bytes = new List<byte>(); var skipAfter = 1; var toSkip = 0;
        void Bytes() { if (bytes.Count == 0) return; var t = CodePage(_rtfCodePage).GetString([.. bytes]); bytes.Clear(); Put(t); }
        void Put(string t)
        {
            if (state.Skip || state.Hidden || t.Length == 0) return;
            if (written.Super != state.Super) { sb.Append(state.Super ? "<sup>" : "</sup>"); written.Super = state.Super; }
            if (written.Red != state.Red) { sb.Append(state.Red ? "<J>" : "</J>"); written.Red = state.Red; }
            sb.Append(WebUtility.HtmlEncode(t));
        }
        for (var i = 0; i < rtf.Length; i++)
        {
            var ch = rtf[i];
            if (ch == '\\' && i + 3 < rtf.Length && rtf[i + 1] == '\'' && Uri.IsHexDigit(rtf[i + 2]) && Uri.IsHexDigit(rtf[i + 3]))
            { if (toSkip > 0) toSkip--; else bytes.Add(Convert.ToByte(rtf.Substring(i + 2, 2), 16)); i += 3; continue; }
            Bytes();
            if (ch == '{') { stack.Push(state); continue; }
            if (ch == '}') { if (stack.Count > 0) state = stack.Pop(); continue; }
            if (ch is '\r' or '\n') continue;
            if (ch != '\\' || i + 1 >= rtf.Length) { if (toSkip > 0) { toSkip--; continue; } if (ch == '<') { var close = AngleCode().Match(rtf, i); if (close.Success && close.Index == i && !IsWords(close) && !close.Value.Contains('\\')) { sb.Append(close.Value); i += close.Length - 1; continue; } } Put(ch.ToString()); continue; }
            var n = rtf[i + 1];
            if (!char.IsAsciiLetter(n)) { i++; if (n is '\\' or '{' or '}') Put(n.ToString()); else if (n == '~') Put(" "); else if (n == '*') state.Skip = true; else if (n == '_') Put("-"); continue; }
            var m = RtfWord().Match(rtf, i); i += m.Length - 1;
            var word = m.Groups[1].Value; var arg = m.Groups[2].Value;
            switch (word)
            {
                case "super": state.Super = arg != "0"; break;
                case "nosupersub": state.Super = false; break;
                case "plain": state.Super = state.Red = state.Hidden = false; break;
                case "v": state.Hidden = arg != "0"; break;
                case "cf": state.Red = arg is "15"; break;
                case "par" or "line" or "tab" or "sect": Put(" "); break;
                case "uc": skipAfter = Num(arg); break;
                case "u": { var code = int.TryParse(arg, out var x) ? x < 0 ? x + 65536 : x : 0; if (code is > 0 and <= 0xFFFF) Put(((char)code).ToString()); toSkip = skipAfter; if (toSkip > 0 && i + 1 < rtf.Length && rtf[i + 1] is '\\' && !(i + 2 < rtf.Length && rtf[i + 2] == '\'')) toSkip = 0; break; }
                case "lquote": Put("‘"); break; case "rquote": Put("’"); break; case "ldblquote": Put("“"); break; case "rdblquote": Put("”"); break;
                case "emdash": Put("—"); break; case "endash": Put("–"); break; case "bullet": Put("•"); break;
                case "fonttbl" or "colortbl" or "stylesheet" or "info" or "pict": state.Skip = true; break;
            }
        }
        Bytes();
        if (written.Super) sb.Append("</sup>");
        if (written.Red) sb.Append("</J>");
        return sb.ToString();
    }

    /// <summary>The Windows character set of the RTF being read ("\'e4"): e-Sword modules name it once for the whole module.</summary>
    [ThreadStatic] static int _rtfCodePage;

    static Encoding CodePage(int n)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try { return Encoding.GetEncoding(n == 0 ? 1252 : n); } catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { return Encoding.GetEncoding(1252); }
    }

    [GeneratedRegex(@"\G?\\([a-zA-Z]+)(-?\d+)? ?")] private static partial Regex RtfWord();
}
