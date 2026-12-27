using System.Net;
using System.Text.RegularExpressions;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Import;

/// <summary>
/// Readers for Bible files the user already owns: e-Sword modules (.bblx), Zefania XML (.xml) and an offline HTML export
/// of csv-bibel.de (.html, with Strong's numbers and footnotes). Nothing is downloaded; nothing leaves the computer.
/// </summary>
public static partial class BibleImporters
{
    /// <summary>
    /// A chapter or verse number as the file writes it: the digits of any script count (Arabic ٣, Persian ۳, wide ３ — "\d" finds them all).
    /// A number too big to be a place gives 0, and the line is left out (one odd line must not stop the whole Bible).
    /// </summary>
    public static int Num(string digits)
    {
        var n = 0;
        foreach (var c in digits)
        {
            var d = System.Globalization.CharUnicodeInfo.GetDecimalDigitValue(c);
            if (d < 0) return 0;
            n = n * 10 + d;
            if (n > 99_999) return 0;
        }
        return n;
    }

    /// <summary>
    /// A file whose inside is broken makes its reader stumble in many ways ("Object reference not set …"). The user gets a sentence that says so;
    /// the original error stays inside for the log.
    /// </summary>
    internal static bool IsDamage(Exception ex) =>
        ex is NullReferenceException or IndexOutOfRangeException or ArgumentException or FormatException or OverflowException or InvalidCastException
            or KeyNotFoundException or InvalidOperationException or NotImplementedException or System.Text.Json.JsonException
        || ex.GetType().Namespace?.StartsWith("UglyToad", StringComparison.Ordinal) == true;

    internal static InvalidDataException Damaged(Exception ex) => new(L("Die Datei ist beschädigt oder anders aufgebaut als erwartet und lässt sich nicht lesen."), ex);

    public static ParsedBible Read(string path, string languageCode, IProgress<string>? progress = null)
    {
        try { return ReadKind(path, languageCode, progress); }
        catch (Exception ex) when (IsDamage(ex)) { throw Damaged(ex); }
    }

    /// <summary>e-Sword, MySword and other databases (see <see cref="ReadDatabase"/>).</summary>
    public static ParsedBible ReadEsword(string path, string languageCode) => ReadDatabase(path, languageCode);

    /// <summary>Zefania XML and its relatives, also a file of a few verses.</summary>
    public static ParsedBible ReadZefania(string path, string languageCode)
    {
        var decoded = TextDecoder.ReadFile(path);
        var c = new Collector(); var head = new Header();
        c.Log.Take(decoded);
        ReadXml(decoded.Text, c, head, languageCode);
        return Finish(c, head, path, languageCode, 1);
    }

    // ---- csv-bibel.de offline HTML ------------------------------------------------------------------------------------

    public static ParsedBible ReadCsvOfflineHtml(string path, IProgress<string>? progress = null)
    {
        progress?.Report(L("Datei wird gelesen …"));
        return ReadCsvOffline(TextDecoder.ReadFile(path).Text, progress);
    }

    static ParsedBible ReadCsvOffline(string html, IProgress<string>? progress)
    {
        var matches = VerseButton().Matches(html);
        if (matches.Count < 1000) throw new InvalidDataException(L("Das sieht nicht nach der Offline-Datei der CSV-Bibel aus (zu wenige Verse gefunden)."));
        var verses = new List<ParsedVerse>(matches.Count);
        var footnotes = new List<(string, int, Footnote)>();
        var noteCounter = new Dictionary<(string, int), int>();
        for (var i = 0; i < matches.Count; i++)
        {
            if (i % 2000 == 0) progress?.Report(L("Verse werden gelesen … {0}/{1}", i, matches.Count));
            var m = matches[i];
            var reference = Reference().Match(WebUtility.HtmlDecode(m.Groups["ref"].Value));
            if (!reference.Success) continue;
            var abbreviation = reference.Groups["b"].Value.Trim();
            var bookIndex = Array.FindIndex(BookData.GermanAbbreviations, a => string.Equals(a, abbreviation, StringComparison.OrdinalIgnoreCase));
            if (bookIndex < 0) continue;
            var book = BookData.UsfmIds[bookIndex];
            int chapter = reference.Groups["c"].Success ? Num(reference.Groups["c"].Value) : 1, verse = Num(reference.Groups["v"].Value);

            var start = html.IndexOf('>', m.Index + m.Length) + 1;                       // end of the verse number button's opening tag
            var next = i + 1 < matches.Count ? matches[i + 1].Index : Math.Min(html.Length, start + 20000);
            // a verse can go on in further paragraphs (poetry, a song, a list: "Da hob er seinen Spruch an und sprach:" and then the saying itself):
            // everything up to the next verse belongs to it, but not the footnote list and the title of the next chapter
            var end = Math.Max(start, html.LastIndexOf("<span", Math.Max(start, next - 1), Math.Max(0, next - start)));
            foreach (var stop in new[] { "<div", "<h1", "<h2", "<h3", "<h4", "<ol" })
            {
                var at = html.IndexOf(stop, start, Math.Max(0, end - start), StringComparison.Ordinal);
                if (at >= 0 && at < end) end = at;
            }
            if (end <= start) continue;
            var key = (book, chapter);
            var segments = ParseCsvVerse(html.AsSpan(start, end - start).ToString(), text =>
            {
                var id = noteCounter.GetValueOrDefault(key);
                noteCounter[key] = id + 1;
                footnotes.Add((book, chapter, new Footnote(id, verse, text)));
                return id;
            });
            if (segments.Count > 0) verses.Add(new ParsedVerse(book, chapter, verse, segments));
        }
        return new ParsedBible("Elberfelder Übersetzung (Edition CSV, eigene Offline-Datei)", "ELBCSV", "de", verses, footnotes);
    }

    /// <summary>Turns the HTML of one verse into text segments with Strong's numbers and footnote markers.</summary>
    static List<Segment> ParseCsvVerse(string fragment, Func<string, int> addFootnote)
    {
        // The verse number button is closed first; drop everything up to and including it.
        var afterButton = fragment.IndexOf("</button>", StringComparison.Ordinal);
        if (afterButton >= 0) fragment = fragment[(afterButton + 9)..];
        fragment = RemoveSpans(fragment, "strong-no", "text-variant");   // the number after a word ("G760") and the marker of the text edition ("TR", "NA", "MT") are not part of the text
        var segments = new List<Segment>();
        foreach (Match t in Token().Matches(fragment))
        {
            if (t.Groups["strong"].Success)
            {
                var word = StrongSuffix().Replace(WebUtility.HtmlDecode(Tags().Replace(t.Groups["inner"].Value, "")), "").Trim();
                var id = StrongId().Match(t.Groups["pos"].Value);
                if (word.Length > 0) segments.Add(new Segment(word, false, id.Success ? [$"{(id.Groups["l"].Value.ToUpperInvariant() is "A" ? "H" : id.Groups["l"].Value.ToUpperInvariant())}{Num(id.Groups["n"].Value):D4}"] : null));
            }
            else if (t.Groups["note"].Success)
            {
                // The note text itself contains escaped HTML (links to Strong's numbers); keep only the words.
                // Its words carry the same number spans ("G2193") and edition markers ("NA") as the verse: out with them too.
                var inner = RemoveSpans(WebUtility.HtmlDecode(t.Groups["text"].Value), "strong-no", "text-variant");
                var note = Whitespace().Replace(WebUtility.HtmlDecode(Tags().Replace(inner, "")), " ").Trim();
                segments.Add(new Segment("", false, null, addFootnote(CleanCsvNote(StrongSuffixInline().Replace(note, "")))));
            }
            else if (t.Groups["plain"].Success) { var text = WebUtility.HtmlDecode(t.Groups["plain"].Value); if (text.Length > 0) segments.Add(new Segment(text)); }
        }
        return Normalize(segments);
    }

    /// <summary>A footnote of the CSV Elberfelder without the leftovers of its markup (Strong's numbers, edition markers): see <see cref="TextLeftovers"/>.</summary>
    public static string CleanCsvNote(string note) => TextLeftovers.CleanNote(note, editionMarkers: true);

    /// <summary>Takes out every &lt;span&gt; whose class list contains one of the given classes, with what is inside it (also nested spans).</summary>
    public static string RemoveSpans(string html, params string[] classes)
    {
        if (!html.Contains("<span", StringComparison.Ordinal)) return html;
        var sb = new System.Text.StringBuilder(html.Length);
        var pos = 0;
        while (pos < html.Length)
        {
            var open = html.IndexOf("<span", pos, StringComparison.Ordinal);
            if (open < 0) break;
            var end = html.IndexOf('>', open);
            if (end < 0) break;
            var tag = html.AsSpan(open, end - open);
            var wanted = false;
            foreach (var c in classes) if (tag.IndexOf("class=\"", StringComparison.Ordinal) >= 0 && ClassIn(tag.ToString(), c)) { wanted = true; break; }
            if (!wanted) { sb.Append(html, pos, end + 1 - pos); pos = end + 1; continue; }
            sb.Append(html, pos, open - pos);
            // to the </span> that closes this one: spans inside it open and close again
            var depth = 1; var at = end + 1;
            while (depth > 0 && at < html.Length)
            {
                var nextOpen = html.IndexOf("<span", at, StringComparison.Ordinal); var nextClose = html.IndexOf("</span>", at, StringComparison.Ordinal);
                if (nextClose < 0) { at = html.Length; break; }
                if (nextOpen >= 0 && nextOpen < nextClose) { depth++; at = nextOpen + 5; } else { depth--; at = nextClose + 7; }
            }
            pos = at;
        }
        sb.Append(html, Math.Min(pos, html.Length), Math.Max(0, html.Length - pos));
        return sb.ToString();

        static bool ClassIn(string tag, string name)
        {
            var i = tag.IndexOf("class=\"", StringComparison.Ordinal) + 7;
            var close = tag.IndexOf('"', i);
            return close > i && tag[i..close].Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(name);
        }
    }

    /// <summary>Collapses repeated spaces across segment borders and trims the verse.</summary>
    static List<Segment> Normalize(List<Segment> segments)
    {
        var result = new List<Segment>();
        var lastEndedWithSpace = true;
        foreach (var s in segments)
        {
            if (s.NoteId is not null) { result.Add(s); continue; }
            var text = Whitespace().Replace(s.Text, " ");
            if (lastEndedWithSpace) text = text.TrimStart();
            if (text.Length == 0) continue;
            lastEndedWithSpace = text.EndsWith(' ');
            result.Add(s with { Text = text });
        }
        for (var i = result.Count - 1; i >= 0; i--)
        {
            if (result[i].NoteId is not null) continue;
            result[i] = result[i] with { Text = result[i].Text.TrimEnd() };
            if (result[i].Text.Length == 0) result.RemoveAt(i); else break;
        }
        return result;
    }

    [GeneratedRegex("""data-reference="(?<ref>[^"]+)""")] private static partial Regex VerseButton();
    [GeneratedRegex(@"^(?<b>.+?)\s+(?:(?<c>\d+),)?(?<v>\d+)$")] private static partial Regex Reference();   // one-chapter books have no chapter: "Jud 3"
    [GeneratedRegex("""
        (?<strong><a\b[^>]*data-position="(?<pos>[^"]*)"[^>]*>(?<inner>.*?)</a>)|(?<note><sup\b[^>]*data-footnote="(?<text>[^"]*)"[^>]*>.*?</sup>)|(?:<[^>]+>)|(?<plain>[^<]+)
        """, RegexOptions.Singleline)] private static partial Regex Token();
    // A = Aramaic words (Daniel 2-7, Esra, Jeremia 10,11); they use the Hebrew Strong's numbers
    [GeneratedRegex(@"(?<l>[GgHhAa])0*(?<n>\d+)")] private static partial Regex StrongId();
    [GeneratedRegex(@"\s*[~(]*[GHA]\d+\S*\s*$")] private static partial Regex StrongSuffix();
    [GeneratedRegex(@"\s[~(]*[GHA]\d{1,4}(:\d+)?\)?(?=\s|$|[.,;:!?])")] private static partial Regex StrongSuffixInline();
    [GeneratedRegex("<[^>]+>")] private static partial Regex Tags();
    [GeneratedRegex(@"\s+")] private static partial Regex Whitespace();
}
