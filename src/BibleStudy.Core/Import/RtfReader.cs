using System.Globalization;
using System.Text;

namespace BibleStudy.Core.Import;

/// <summary>
/// The text of an RTF document (Word, WordPad, LibreOffice, TextEdit, the notes of e-Sword). Paragraphs and table rows end with a line break. Letters outside
/// ASCII come as \'hh in the code page of their font (Cyrillic, Greek, Central European …) or as \uN with a stand-in for old programs behind it, which is left out.
/// Fonts, colors, pictures, headers, hidden and deleted text are no text of the document.
/// </summary>
public static class RtfReader
{
    static readonly HashSet<string> NoText =
        ["fonttbl", "colortbl", "stylesheet", "info", "pict", "header", "headerl", "headerr", "headerf", "footer", "footerl", "footerr", "footerf", "footnote", "object",
            "listtable", "listoverridetable", "rsidtbl", "generator", "xmlnstbl"];

    struct State
    {
        public bool Skip, Super, Hidden, Deleted;
        public int Fallback, Page;
    }

    /// <summary>The Windows code page of a font's \fcharset; 0 for the ordinary one of the document.</summary>
    static int PageOf(int charset) => charset switch
    {
        128 => 932, 129 => 949, 134 => 936, 136 => 950, 161 => 1253, 162 => 1254, 163 => 1258, 177 => 1255, 178 => 1256, 186 => 1257, 204 => 1251, 222 => 874, 238 => 1250, _ => 0,
    };

    static bool IsDouble(int page) => page is 932 or 936 or 949 or 950;

    /// <param name="superscript">Superscript digits (verse numbers) are written as &lt;sup&gt;n&lt;/sup&gt;.</param>
    /// <param name="bytes">Each character of <paramref name="rtf"/> is a byte of the file (read as Latin-1): the ones above 127 belong to the code page as well.</param>
    public static string Read(string rtf, bool superscript = false, bool bytes = false)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var sb = new StringBuilder();
        var number = new StringBuilder();              // superscript digits still coming in
        var pages = new Dictionary<int, Encoding>();
        var fonts = new Dictionary<int, int>();        // font number → code page
        var states = new Stack<State>();
        var now = new State { Fallback = 1, Page = 1252 };
        int ansi = 1252, font = -1, fontsAt = 0, standIn = 0, lead = -1;

        Encoding Page(int page)
        {
            if (pages.TryGetValue(page, out var e)) return e;
            try { e = Encoding.GetEncoding(page); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { e = Encoding.GetEncoding(1252); }
            return pages[page] = e;
        }
        void EndNumber() { if (number.Length > 0) { sb.Append("<sup>").Append(number).Append("</sup> "); number.Clear(); } }
        void Emit(string t)
        {
            if (now.Skip || now.Hidden || now.Deleted) return;
            if (superscript && now.Super && t.All(char.IsDigit)) { number.Append(t); return; }
            EndNumber();
            sb.Append(t);
        }
        void Byte(byte b)
        {
            if (standIn > 0) { standIn--; return; }
            if (lead >= 0) { var both = new[] { (byte)lead, b }; lead = -1; Emit(Page(now.Page).GetString(both)); return; }
            if (IsDouble(now.Page) && b >= 0x81 && !(now.Page == 932 && b is >= 0xA1 and <= 0xDF)) { lead = b; return; }
            Emit(Page(now.Page).GetString([b]));
        }

        for (var i = 0; i < rtf.Length; i++)
        {
            var c = rtf[i];
            if (c == '{') { states.Push(now); standIn = 0; continue; }
            if (c == '}')
            {
                if (states.Count > 0) now = states.Pop();
                if (states.Count < fontsAt) fontsAt = 0;
                standIn = 0;
                continue;
            }
            if (c is '\r' or '\n') continue;
            if (c != '\\')
            {
                if (bytes && (c is >= '\u0080' and <= '\u00FF' || lead >= 0 && c < '\u0080')) Byte((byte)c);
                else if (standIn > 0) standIn--;
                else { lead = -1; Emit(c.ToString()); }
                continue;
            }
            if (i + 1 >= rtf.Length) break;
            var n = rtf[i + 1];
            if (n == '\'')
            {
                if (i + 3 < rtf.Length && int.TryParse(rtf.AsSpan(i + 2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex)) Byte((byte)hex);
                i = Math.Min(i + 3, rtf.Length - 1);
                continue;
            }
            if (!char.IsAsciiLetter(n))
            {
                i++;
                if (n == '*') { now.Skip = true; continue; }
                if (standIn > 0) { standIn--; continue; }
                switch (n)
                {
                    case '\\' or '{' or '}': Emit(n.ToString()); break;
                    case '~': Emit(" "); break;
                    case '_': Emit("-"); break;
                    case '\r' or '\n': Emit("\n"); break;   // a backslash at the end of the line is a paragraph (TextEdit)
                }
                continue;
            }
            // a control word: letters, then perhaps a number, then perhaps one space
            var j = i + 1;
            while (j < rtf.Length && char.IsAsciiLetter(rtf[j])) j++;
            var word = rtf[(i + 1)..j];
            var k = j;
            if (k + 1 < rtf.Length && rtf[k] == '-' && char.IsAsciiDigit(rtf[k + 1])) k++;
            while (k < rtf.Length && char.IsAsciiDigit(rtf[k])) k++;
            int? arg = int.TryParse(rtf.AsSpan(j, k - j), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var a) ? a : null;
            if (k < rtf.Length && rtf[k] == ' ') k++;
            i = k - 1;
            standIn = 0; lead = -1;
            if (NoText.Contains(word))
            {
                now.Skip = true;
                if (word == "fonttbl") fontsAt = states.Count;
                continue;
            }
            switch (word)
            {
                case "par" or "line" or "sect" or "page" or "row" or "nestrow": Emit("\n"); break;
                case "tab" or "cell" or "nestcell": Emit("\t"); break;
                case "emspace" or "enspace" or "qmspace": Emit(" "); break;
                case "emdash": Emit("—"); break;
                case "endash": Emit("–"); break;
                case "bullet": Emit("•"); break;
                case "lquote": Emit("‘"); break;
                case "rquote": Emit("’"); break;
                case "ldblquote": Emit("“"); break;
                case "rdblquote": Emit("”"); break;
                case "super": now.Super = arg != 0; break;
                case "nosupersub" or "sub": now.Super = false; break;
                case "v": now.Hidden = arg != 0; break;
                case "deleted": now.Deleted = arg != 0; break;
                case "plain": now.Super = now.Hidden = now.Deleted = false; now.Page = ansi; break;
                case "ansicpg": if (arg is > 0) now.Page = ansi = arg.Value; break;
                case "f":
                    if (fontsAt > 0) font = arg ?? 0;
                    else now.Page = fonts.GetValueOrDefault(arg ?? 0, ansi);
                    break;
                case "fcharset": if (fontsAt > 0 && PageOf(arg ?? 0) is > 0 and var page) fonts[font] = page; break;
                case "uc": now.Fallback = Math.Max(0, arg ?? 1); break;
                case "u":
                    // characters outside the basic plane come as two \u codes (a surrogate pair); each half is passed on as it is
                    if (arg is { } code && (code < 0 ? code + 65536 : code) is >= 0 and <= 0xFFFF and var unit) Emit(((char)unit).ToString());
                    standIn = now.Fallback;
                    break;
                case "bin": if (arg is > 0) i = (int)Math.Min(rtf.Length - 1, (long)i + arg.Value); break;
            }
        }
        EndNumber();
        return sb.ToString();
    }
}
