using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace BibleStudy.Core.Import;

/// <summary>
/// The last step for every text of an imported Bible, whatever file it came from: characters that no one can see or read go, codes that were left over from another
/// format go, and each letter gets its usual form. What a script needs stays: the joiners of Persian and the Indian scripts, the invisible breaks of Khmer and Thai.
/// </summary>
public static partial class TextRepair
{
    /// <summary>Clean text; <paramref name="log"/> counts what was taken out. The marks the readers use themselves (U+E000 … U+E00F) stay when <paramref name="marked"/>.</summary>
    public static string Clean(string s, ImportLog? log = null, bool marked = false, string book = "", int chapter = 0, int verse = 0)
    {
        if (s.Length == 0) return s;
        var plain = true;
        foreach (var c in s) if (c is < ' ' or '&' or '<' or > '~' or '\\') { plain = false; break; }
        if (plain) return s;

        // entities, also ones that were written twice ("&amp;quot;")
        for (var i = 0; i < 3 && s.Contains('&') && Entity().IsMatch(s); i++) { s = WebUtility.HtmlDecode(s); if (i > 0) log?.Add(ImportLog.Kind.CodesRemoved); }
        if (s.Contains('<') && Tag().IsMatch(s)) { s = Tag().Replace(s, m => BlockTag().IsMatch(m.Value) ? " " : ""); log?.Add(ImportLog.Kind.CodesRemoved, "", book, chapter, verse); }

        StringBuilder? sb = null;   // only when something changes
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            string? put = null;
            if (c < ' ') put = c is '\t' or '\n' or '\r' or '\v' or '\f' ? " " : "";
            else if (c < 0x7F) { sb?.Append(c); continue; }
            else if (c is >= '\u007F' and <= '\u009F') { put = Windows1252(c); log?.Add(ImportLog.Kind.CodesRemoved); }
            else if (c is '\u00AD' or '\uFEFF' or '\u2060' or >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069' or >= '\u206A' and <= '\u206F' or >= '\uFFF9' and <= '\uFFFC') put = "";
            else if (c == '\u200B') put = Near(s, i) ? null : "";
            else if (c is '\u2028' or '\u2029' or '\u0085') put = " ";
            else if (c is >= '\uFB00' and <= '\uFB06' or >= '\uFB1D' and <= '\uFB4F') put = c.ToString().Normalize(NormalizationForm.FormKD);   // ligatures; Hebrew letters with their points in one
            else if (c is >= '\uFB50' and <= '\uFDFB' or >= '\uFE70' and <= '\uFEFC' && c is not ('\uFD3E' or '\uFD3F')) put = c is '\uFD3E' or '\uFD3F' ? null : c.ToString().Normalize(NormalizationForm.FormKC);   // Arabic letters in the shape of a print
            else if (c is >= '\uE000' and <= '\uF8FF')
            {
                if (marked && c <= '\uE00F') put = null;
                else if (c is >= '\uF020' and <= '\uF07E') { put = ((char)(c - 0xF000)).ToString(); log?.Add(ImportLog.Kind.CodesRemoved); }   // the Symbol fonts of Windows
                // inside a word it is a letter only the font of the text knows: it stays, and the check tells of it
                else { put = c < '\uF000' && c > '\uE00F' && (i > 0 && char.IsLetter(s[i - 1]) || i + 1 < s.Length && char.IsLetter(s[i + 1])) ? null : ""; log?.Add(ImportLog.Kind.PrivateCharacters, $"U+{(int)c:X4}", book, chapter, verse); }
            }
            else if (c == '\u00B6') put = "";   // the paragraph sign of old prints
            else if (c == '\uFFFD') { }   // the collector counts these: it may bring the letter back
            else if (char.IsSurrogate(c))
            {
                if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { sb?.Append(c).Append(s[i + 1]); i++; continue; }
                put = "\uFFFD";
            }
            if (put is null) { sb?.Append(c); continue; }
            sb ??= new StringBuilder(s.Length).Append(s, 0, i);
            sb.Append(put);
        }
        if (sb is not null) s = sb.ToString();
        return Compose(s);
    }

    /// <summary>Letters and their accents as one character (so the search finds them); Hebrew keeps the order of its points, which the usual form would change.</summary>
    static string Compose(string s)
    {
        var hebrew = false; var needed = false;
        foreach (var c in s)
        {
            if (c is >= '\u0591' and <= '\u05C7') hebrew = true;
            else if (c is >= '\u0300' and <= '\u036F' or >= '\u0F71' and <= '\u0F84' or >= '\u0900' and <= '\u0DFF' or >= '\u0653' and <= '\u0655' or '\u3099' or '\u309A' or >= '\u1100' and <= '\u11FF' or >= '\u1F00' and <= '\u1FFF' or >= '\u2126' and <= '\u212B' or >= '\uF900' and <= '\uFAFF' or >= '\u0340' and <= '\u0387') needed = true;
        }
        if (!needed || hebrew) return s;
        try { return s.Normalize(NormalizationForm.FormC); } catch (ArgumentException) { return s; }
    }

    /// <summary>A letter, also half of one from the scripts that need two characters for each (Hanifi Rohingya, Adlam, Chakma).</summary>
    internal static bool IsLetter(char c) => char.IsLetter(c) || char.IsSurrogate(c);

    /// <summary>The usual form with letters and accents as one character; half a character (a text cut in the middle of one) becomes a space.</summary>
    internal static string Composed(string s)
    {
        try { return s.Normalize(NormalizationForm.FormC); }
        catch (ArgumentException)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var rune in s.EnumerateRunes()) if (rune.Value == 0xFFFD) sb.Append(' '); else sb.Append(rune);
            try { return sb.ToString().Normalize(NormalizationForm.FormC); } catch (ArgumentException) { return sb.ToString(); }
        }
    }

    static bool Near(string s, int i)
    {
        for (var k = i - 1; k >= Math.Max(0, i - 3); k--) if (LanguageGuess.IsUnspaced(s[k])) return true;
        for (var k = i + 1; k < Math.Min(s.Length, i + 4); k++) if (LanguageGuess.IsUnspaced(s[k])) return true;
        return false;
    }

    const string C1 = "€\0‚ƒ„…†‡ˆ‰Š‹Œ\0Ž\0\0‘’“”•–—˜™š›œ\0žŸ";
    static string Windows1252(char c) => c >= '\u0080' && C1[c - 0x80] is var x and not '\0' ? x.ToString() : "";

    // ---- the whole Bible -------------------------------------------------------------------------------------------------------

    /// <summary>Signs that some files write with a space before them; French does it on purpose, elsewhere it is left over from a code that stood there.</summary>
    internal static HashSet<char> SpacedSigns(IEnumerable<string> texts)
    {
        int[] with = new int[128], without = new int[128];
        foreach (var t in texts)
            for (var i = 1; i < t.Length; i++)
                if (t[i] is ';' or ':' or '!' or '?') { if (t[i - 1] == ' ') with[t[i]]++; else without[t[i]]++; }
        return [.. ";:!?".Where(c => with[c] > without[c])];
    }

    /// <summary>No space before a comma or full stop, and before the other signs only where the whole Bible writes one.</summary>
    internal static string JoinSigns(string t, HashSet<char> spaced, ref int count)
    {
        if (t.IndexOf(' ') < 0) return t;
        StringBuilder? sb = null;
        for (var i = 0; i < t.Length; i++)
        {
            if (t[i] == ' ' && i + 1 < t.Length && i > 0 && Joins(t, i, spaced)) { sb ??= new StringBuilder(t.Length).Append(t, 0, i); count++; continue; }
            sb?.Append(t[i]);
        }
        return sb?.ToString() ?? t;
    }

    static bool Joins(string t, int i, HashSet<char> spaced)
    {
        var next = t[i + 1];
        if (next is not (',' or '.' or ';' or ':' or '!' or '?') || spaced.Contains(next)) return false;
        if (i + 2 < t.Length && (t[i + 2] == next || char.IsLetterOrDigit(t[i + 2]))) return false;   // "…", ".5", a word that begins with a sign (some languages write clicks so)
        return char.IsLetterOrDigit(t[i - 1]) || IsMark(t[i - 1]) || t[i - 1] is ')' or ']' or '”' or '“' or '"' or '»' or '’' or '\'' or '?' or '!';
    }

    static bool IsMark(char c) => char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    [GeneratedRegex(@"&(?:[a-zA-Z][a-zA-Z0-9]{1,30}|#[0-9]{1,7}|#[xX][0-9a-fA-F]{1,6});")] private static partial Regex Entity();
    // only real tags of the formats Bibles come in: some translations write words in angle brackets ("particles of <dust/dirt>")
    [GeneratedRegex(@"(?<!<)</?(?:a|b|i|u|s|em|strong|span|div|p|pb|br|hr|sup|sub|small|big|font|center|li|ul|ol|h[1-6]|q|cite|note|vers|style|gr|xref|wj|w|x|f|rf|fi|ts|td|tr|table|tbody|img|t|j|n|e|cm|cl|fr|fo|fb|fu)(?:\s[^<>=]{0,60}=[^<>]{0,300}|\s*)/?>", RegexOptions.IgnoreCase)] private static partial Regex Tag();
    [GeneratedRegex(@"^</?(?:div|p|pb|br|hr|li|h[1-6]|td|tr|table|cm|cl|t)\b", RegexOptions.IgnoreCase)] private static partial Regex BlockTag();
}
