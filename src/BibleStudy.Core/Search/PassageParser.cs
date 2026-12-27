using System.Text.RegularExpressions;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Search;

/// <summary>A passage: a whole chapter, a verse or a verse range (also across chapters).</summary>
public sealed record PassageRef(string Book, int Chapter, int? FromVerse, int? ToVerse, int? ToChapter = null);

/// <summary>Reads "Joh 3,16", "Psalm 119", "Joh 15,11; 16,24", "Mt 14,13-21; Mk 6,30-44" – the whole input must be passages.</summary>
public static partial class PassageParser
{
    /// <summary>Null when the input is not a list of passages. <paramref name="single"/> is true for exactly one passage without a trailing semicolon.</summary>
    public static IReadOnlyList<PassageRef>? Parse(string input, out bool single)
    {
        single = false;
        var text = Plain(input);
        if (text.Length == 0) return null;
        var forceList = text.EndsWith(';');
        var result = new List<PassageRef>();
        string? book = null;
        foreach (var raw in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var m = Segment().Match(DocumentLinks.WithBookId(raw));
            if (!m.Success) return null;
            if (m.Groups["b"].Success)
            {
                var name = m.Groups["b"].Value;
                book = DocumentLinks.BookId(name) ?? (m.Groups["col"].Success || m.Groups["sep"].Success ? OtherLanguage(name) : null);
                if (book is null) return null;
            }
            else if (book is null) return null;

            var c = int.Parse(m.Groups["c"].Value);
            if (m.Groups["v1"].Success)
            {
                var v1 = int.Parse(m.Groups["v1"].Value);
                // "3,16f." is 16 and 17, "3,16ff." some more; how many is up to the writer
                var follow = v1 + m.Groups["f"].Length;
                if (m.Groups["c2"].Success) result.Add(new(book, c, v1, int.Parse(m.Groups["v2"].Value), int.Parse(m.Groups["c2"].Value)));
                else
                {
                    var v2 = m.Groups["v2"].Success ? int.Parse(m.Groups["v2"].Value) : follow;
                    result.Add(new(book, c, Math.Min(v1, v2), Math.Max(v1, v2)));   // "18-16" is 16 to 18
                }
                // "3,16.18-20": the further verses are in the chapter the reference ended in
                foreach (Capture more in m.Groups["more"].Captures)
                {
                    var ends = more.Value.Split('-', '–');
                    result.Add(new(book, result[^1].ToChapter ?? result[^1].Chapter, Number(ends[0]), Number(ends[^1])));
                }
            }
            else if (BookData.HasOneChapter(book) && m.Groups["b"].Success && (c > 1 || m.Groups["cend"].Success))
                result.Add(new(book, 1, c, m.Groups["cend"].Success ? int.Parse(m.Groups["cend"].Value) : c));   // "Jude 5", "Obadiah 3-5"
            else if (m.Groups["cend"].Success) result.Add(new(book, c, null, null, int.Parse(m.Groups["cend"].Value)));
            else if (!m.Groups["b"].Success && result.Count > 0 && result[^1].FromVerse is not null) result.Add(new(book, result[^1].Chapter, c, c)); // "Joh 3,16; 18"
            else result.Add(new(book, c, null, null));
        }
        if (result.Count == 0) return null;
        single = result.Count == 1 && !forceList;
        return result;
    }

    /// <summary>The book of a name in any other language ("João 3:16", "요한복음 3:16"); only for chapter and verse: "Hand 3" and "man 3 5" are rather words to search for.</summary>
    static string? OtherLanguage(string name)
    {
        var letters = name.Where(char.IsLetter).ToList();
        if (letters.Count < 2 || letters.Count < 4 && letters.All(char.IsAscii) && !char.IsUpper(letters[0]) || name.Trim('.', ' ').ToLowerInvariant() is "kap" or "cap" or "ch" or "chap") return null;
        return BookNames.Find(name);
    }

    /// <summary>
    /// The many ways to write a place as the one that is read: "Johannes 3 Vers 16" (as it is dictated), "John chapter 3 verse 16", "Joh 3,16 und 18", "Mt 5,1 bis 7,29",
    /// "约翰福音3：16", "요한복음 3장 16절", a dash or a space that a web page or a word processor put there, a full stop at the end.
    /// </summary>
    static string Plain(string input)
    {
        var s = Dashes().Replace(input.Replace('\u00A0', ' ').Replace('\u202F', ' ').Replace('：', ':').Replace('，', ',').Replace('；', ';'), "-").Trim();
        if (!s.Any(char.IsAsciiDigit)) return s;
        s = ChapterWord().Replace(s, " ");
        s = VerseWord().Replace(s, ":");
        s = Until().Replace(s, "-");
        s = AndPlace().Replace(s, "; ");
        s = AndVerse().Replace(s, ".");
        s = AsianSigns().Replace(s, m => m.Value.TrimStart()[0] is '章' or '장' && m.Index + m.Length < s.Length && char.IsAsciiDigit(s[m.Index + m.Length]) ? ":" : "");
        return s.Trim().TrimEnd('.', ',', ':', ' ');
    }

    [GeneratedRegex(DocumentLinks.Dash)] private static partial Regex Dashes();
    [GeneratedRegex(@"[\s,]+(?:kapitel|kap\.?|chapter|chap\.?|ch\.|cap[ií]tulo|cap\.|chapitre|глава|гл\.)\s*(?=[0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex ChapterWord();
    [GeneratedRegex(@"(?<=[0-9])[\s,:]*(?:verse[ns]?|vers|vv?\.?|vers[ií]culos?|versets?|стихи?|ст\.)\s*(?=[0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex VerseWord();
    [GeneratedRegex(@"(?<=[0-9])\s+(?:bis|to|through|hasta|до)\s+(?=[0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Until();
    // "Röm 3,23 und 6,23", "Joh 3,16 und Röm 5,8"; the number of a book ("und 1. Joh 4,8") begins a new place too
    [GeneratedRegex(@"(?<=[0-9][a-e]?)\s*(?:(?<=\s)(?:und|and|y|et|и)(?=\s)|&|\+)\s*(?=(?:[1-5]\s?\.?\s?)?\p{L}|[0-9]{1,3}\s*[,:])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex AndPlace();
    [GeneratedRegex(@"(?<=[0-9][a-e]?)\s*(?:(?<=\s)(?:und|and|y|et|и)(?=\s)|&|\+)\s*(?=[0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex AndVerse();
    [GeneratedRegex(@"(?<=[0-9])\s*[章장편篇节節절]\s*")] private static partial Regex AsianSigns();

    static int Number(string verse) => int.Parse(verse.Trim().TrimEnd('a', 'b', 'c', 'd', 'e'));

    // (after "3:16" a "," goes on with the verses: "3:16-18,20" does not lead into chapter 18)
    // The whole input has to be a passage and the name a book, so this may be generous: names of several words, "3.16" and "3 16" (a phone's number pad), "16a", "16ff.", "16.18"
    [GeneratedRegex(@"^(?<b>(?:[1-5]\s?\.?\s?)?\p{L}[\p{L}\p{M}\s.'’-]{0,60}?\.?)?\s*(?<c>[0-9]{1,3})(?:(?:\s*(?:(?<col>:)|(?<sep>[,.]))\s*|\s+)(?<v1>[0-9]{1,3})(?:[a-e]|\s?(?<f>ff?)\.?)?(?:\s*[-–—]\s*(?:(?<c2>[0-9]{1,3})\s*(?(col):|[,:])\s*)?(?<v2>[0-9]{1,3})[a-e]?)?(?:\s*[.,]\s*(?<more>[0-9]{1,3}[a-e]?(?:\s*[-–]\s*[0-9]{1,3}[a-e]?)?))*|\s*[-–—]\s*(?<cend>[0-9]{1,3}))?$")]
    private static partial Regex Segment();

    /// <summary>
    /// Reads passages out of a pasted text, as it comes from a web page or an e-mail: one passage per line or separated by semicolons, with bullets or numbers in front,
    /// in brackets, or followed by the text of the verse ("Joh 3,16 – Denn so sehr …"). <paramref name="unknown"/> gets the lines in which no passage was found.
    /// </summary>
    public static List<PassageRef> Extract(string text, out List<string> unknown)
    {
        unknown = [];
        var found = new List<PassageRef>();
        foreach (var line in text.Replace(' ', ' ').Split(['\r', '\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var piece = line.Trim().Trim('(', ')', '[', ']', '„', '“', '"', '*').Trim();
            if (piece.Length == 0) continue;
            var stripped = Bullet().Replace(piece, "").Trim().Trim('(', ')', '[', ']').Trim();
            IReadOnlyList<PassageRef>? parsed = Parse(piece, out _) ?? (stripped.Length > 0 ? Parse(stripped, out _) : null);
            if (parsed is null)
            {
                // places with a verse are read as the links in a text are ("Song of Solomon 2:1", "I John 4:8", "3,16.18"); between them whole chapters and short forms ("Ps 23", "Is 53:5")
                var spans = DocumentLinks.Spans(piece);
                var list = spans.Select(s => (s.Index, Places: PlacesOf(s))).ToList();
                foreach (Match m in Inline().Matches(piece))
                    if (!spans.Any(s => m.Index < s.Index + s.Length && m.Index + m.Length > s.Index) && Parse(m.Value, out _) is { Count: > 0 } one) list.Add((m.Index, one.ToList()));
                parsed = list.Count > 0 ? list.OrderBy(l => l.Index).SelectMany(l => l.Places).ToList() : null;
            }
            if (parsed is null) { unknown.Add(piece.Length > 40 ? piece[..40] + "…" : piece); continue; }
            foreach (var p in parsed) if (!found.Contains(p)) found.Add(p);
        }
        return found;
    }

    static List<PassageRef> PlacesOf(DocumentLinks.VerseSpan s) =>
    [
        new(s.Ref.Book, s.Ref.Chapter, s.Ref.Verse, s.EndVerse, s.EndChapter > s.Ref.Chapter ? s.EndChapter : null),
        .. s.MoreParts.Select(p => new PassageRef(s.Ref.Book, Math.Max(s.Ref.Chapter, s.EndChapter), p.Verse, Math.Max(p.Verse, p.End))),
    ];

    [GeneratedRegex(@"^\s*(?:[-–—•*·▪●○]|\d{1,3}[.)])\s+")]
    private static partial Regex Bullet();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:[1-5]\s?\.?\s?)?\p{L}{2,20}\.?\s*[0-9]{1,3}(?:\s*[,:]\s*[0-9]{1,3}(?:\s*[-–]\s*(?:[0-9]{1,3}\s*[,:]\s*)?[0-9]{1,3})?|\s*[-–]\s*[0-9]{1,3})?")]
    private static partial Regex Inline();
}
