using System.Net;
using System.Text.RegularExpressions;

namespace BibleStudy.Core.Import;

/// <summary>
/// Leftovers of the markup a Bible came in, found in its text or notes: Strong's numbers after a word ("bisherigen G2193+G737"), the markers of
/// a text edition ("Sidon NA", only the CSV Elberfelder writes them), HTML tags and entities, RTF and USFM codes, Zefania/OSIS tags.
/// <see cref="CleanNote"/> takes them out of a footnote (every translation, also ones imported before); <see cref="Find"/> names what is there
/// (the text audit, tools/BibleStudy.TextAudit). Elias found "A. l. infolge der bisherigen G2193+G737 NA Gewöhnung NA an das NA Götzenbild."
/// (1 Cor 8:7) and "A. f. h. durch NA Sidon NA." (Mark 7:31).
/// </summary>
public static partial class TextLeftovers
{
    public enum Kind { Strong, EditionMarker, HtmlTag, HtmlEntity, RtfCode, UsfmCode, Brace }

    /// <summary>What kinds of leftovers the text holds (empty: none). <paramref name="editionMarkers"/>: look for "NA"/"TR"/"MT" after words too.</summary>
    public static List<Kind> Find(string? text, bool editionMarkers)
    {
        var found = new List<Kind>();
        if (string.IsNullOrEmpty(text)) return found;
        if (StrongsAfterWord().IsMatch(text)) found.Add(Kind.Strong);
        if (editionMarkers && EditionMarker().IsMatch(StrongsAfterWord().Replace(text, ""))) found.Add(Kind.EditionMarker);
        if (HtmlTag().IsMatch(text)) found.Add(Kind.HtmlTag);
        if (HtmlEntity().IsMatch(text)) found.Add(Kind.HtmlEntity);
        if (RtfCode().IsMatch(text)) found.Add(Kind.RtfCode);
        if (UsfmCode().IsMatch(text)) found.Add(Kind.UsfmCode);
        if (Brace().IsMatch(text)) found.Add(Kind.Brace);
        return found;
    }

    /// <summary>
    /// A footnote as words only. <paramref name="editionMarkers"/> for the CSV Elberfelder: "NA", "TR", "MT" right after a word are its markers
    /// of the text edition; a marker that the note names on purpose ("TR: …", "nach NA", "und TR") stays.
    /// </summary>
    public static string CleanNote(string? note, bool editionMarkers)
    {
        if (string.IsNullOrEmpty(note)) return note ?? "";
        var clean = note;
        if (clean.Contains('&'))
        {
            // the corners that mark words of a text edition: HTML knows them by name, .NET does not decode them (Acts 1:4 in the CSV Elberfelder)
            clean = clean.Replace("&ulcorner;", "⌜").Replace("&urcorner;", "⌝").Replace("&llcorner;", "⌞").Replace("&lrcorner;", "⌟");
            clean = WebUtility.HtmlDecode(clean);
        }
        if (clean.Contains('<')) clean = HtmlTag().Replace(clean, " ");
        if (clean.Contains('\\')) { clean = RtfCode().Replace(clean, " "); clean = UsfmCode().Replace(clean, " "); }
        clean = StrongsAfterWord().Replace(clean, "");
        if (editionMarkers) clean = EditionMarker().Replace(clean, "");
        clean = Whitespace().Replace(clean, " ").Trim();
        return SpaceBeforePunctuation().Replace(clean, "$1");
    }

    // a Strong's number standing after a word (not one the note names at its start: "G26 heißt Liebe"), also joined ones ("G2193+G737")
    [GeneratedRegex(@"(?<=\p{L}[\p{L}.,;:]?)\s+[~(]*[GHA]\d{1,5}[a-z]?(?:\s*\+\s*[GHA]?\d{1,5}[a-z]?)*\)?(?=\s|$|[.,;:!?)])")] private static partial Regex StrongsAfterWord();
    // after a word or a full stop (not after "nach", "und", "oder" …, where the edition is named), not before ":"
    [GeneratedRegex(@"(?<=\p{L}\p{L}|[.)])(?<!\b(?:nach|und|oder|laut|im|der|des|die|den|dem|vom|mit|in|wie|so|from|and|or|the|in|of))\s+(?:NA|TR|MT)\b(?!\s*:)")] private static partial Regex EditionMarker();
    // only real tags: some translations write words in angle brackets ("particles of <dust/dirt>", "<Written to the Romans …>")
    [GeneratedRegex(@"</?(?:a|b|i|u|s|em|strong|span|div|p|br|hr|sup|sub|small|big|font|center|li|ul|ol|h[1-6]|q|cite|note|vers|style|gr|xref|wj|w|x|f|rf|fi|ts)\b[^<>]{0,200}>", RegexOptions.IgnoreCase)] private static partial Regex HtmlTag();
    [GeneratedRegex(@"&(?:[a-zA-Z]{2,8}|#\d{2,5}|#x[0-9a-fA-F]{2,4});")] private static partial Regex HtmlEntity();
    [GeneratedRegex(@"\\(?:par|cf\d+|f[0-9]+|fs\d+|b0?|i0?|line|tab|u-?\d+\??)(?![a-zA-Z])")] private static partial Regex RtfCode();
    [GeneratedRegex(@"\\\+?(?:f|fr|ft|fq|fqa|fk|fl|fv|x|xo|xt|w|wj|add|nd|qt|sc|bk|k|v|c|p|q\d?|s\d?)\*?(?=\s|$|\\|\|)")] private static partial Regex UsfmCode();
    [GeneratedRegex(@"\{\\|\\\}|\{[a-z]+:[^}]*\}")] private static partial Regex Brace();
    [GeneratedRegex(@"\s+")] private static partial Regex Whitespace();
    [GeneratedRegex(@"\s+([.,;:!?)])")] private static partial Regex SpaceBeforePunctuation();
}
