using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using BibleStudy.Core.Import;
using BibleStudy.Core.Search;

namespace BibleStudy.Core.Models;

/// <summary>Finds links inside document text: [[Title]] links to other documents and verse references like "Joh 3,16" or "1. Kor 13:4-7".</summary>
public static partial class DocumentLinks
{
    static readonly Lazy<Dictionary<string, string>> Names = new(Build);

    /// <summary>
    /// One link in a text. Links carry the number of the document: [[#12:Title]] or [[#12:Title|own text]]. The number decides where a link leads, so a new
    /// title cannot break it; the title in it is only there to be readable in the text. [[Title]] without a number (typed by hand, or from older versions) leads by its title.
    /// </summary>
    public sealed record DocLink(long? Id, string Title, string Text, int Index, int Length)
    {
        /// <summary>What the link shows when it has no text of its own: <paramref name="currentTitle"/>, the title of the document now.</summary>
        public string Shown(string? currentTitle = null) => Text.Length > 0 ? Text : currentTitle ?? Title;
    }

    public static IReadOnlyList<DocLink> Links(string body) =>
        Wiki().Matches(body).Select(ToLink).Where(l => l.Title.Length > 0 || l.Id is not null).ToList();

    static DocLink ToLink(Match m) => new(
        m.Groups["id"].Success && long.TryParse(m.Groups["id"].Value, out var id) ? id : null,
        m.Groups["t"].Value.Trim(), m.Groups["a"].Value.Trim(), m.Index, m.Length);

    /// <summary>The link as it is written into a text.</summary>
    public static string LinkText(long id, string title, string shown = "")
    {
        var clean = title.Replace("[", "").Replace("]", "").Replace("|", "").Replace("#", "").Trim();
        var own = shown.Replace("[", "").Replace("]", "").Replace("|", "").Trim();
        return $"[[#{id}:{clean}{(own.Length > 0 && own != title.Trim() ? "|" + own : "")}]]";
    }

    /// <summary>Titles linked in the text, without duplicates. Links with a number name the title too; the store keeps it up to date.</summary>
    public static IReadOnlyList<string> WikiLinks(string body) =>
        Links(body).Select(l => l.Title).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>True when the text links to this document: by its number, or by title for a link without one.</summary>
    public static bool LinksTo(string body, long id, string title) =>
        Links(body).Any(l => l.Id is long n ? n == id : string.Equals(l.Title, title.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Every link gets the number of its document and that document's current title. <paramref name="titleOf"/> gives the title of a number; <paramref name="idOf"/> the number
    /// of a title (null when there is no such document or several). A link that finds nothing stays as it is. Text in HTML comments is left alone.
    /// </summary>
    public static string NumberLinks(string body, Func<long, string?> titleOf, Func<string, long?> idOf)
    {
        if (!body.Contains("[[", StringComparison.Ordinal)) return body;
        var comments = Comment().Matches(body);
        return Wiki().Replace(body, m =>
        {
            if (comments.Any(c => m.Index >= c.Index && m.Index < c.Index + c.Length)) return m.Value;
            var l = ToLink(m);
            if (l.Id is long id && titleOf(id) is { } title) return LinkText(id, title, l.Text);
            return idOf(l.Title) is long found && titleOf(found) is { } t ? LinkText(found, t, l.Text) : m.Value;
        });
    }

    /// <summary>The text with plain [[Title|text]] links, for places where the numbers mean nothing: another person's vault, another program.</summary>
    public static string WithoutNumbers(string body) => Wiki().Replace(body, m =>
    {
        var l = ToLink(m);
        return l.Id is null ? m.Value : $"[[{l.Title}{(l.Text.Length > 0 ? "|" + l.Text : "")}]]";
    });

    /// <summary>The text with links as what they show, for short previews.</summary>
    public static string WithLinkTexts(string body) => Wiki().Replace(body, m => ToLink(m).Shown());

    /// <summary>The text with [[Old]], [[Old|text]] and [[Old#part]] (links without a number) pointing to the new title.</summary>
    public static string RenameLink(string body, string oldTitle, string newTitle) =>
        Wiki().Replace(body, m => !m.Groups["id"].Success && string.Equals(m.Groups["t"].Value.Trim(), oldTitle.Trim(), StringComparison.OrdinalIgnoreCase)
            ? "[[" + newTitle.Trim() + m.Value[(m.Groups["t"].Index - m.Index + m.Groups["t"].Length)..]
            : m.Value);

    /// <summary>Each verse reference outside of a [[link]] goes through <paramref name="replace"/> (null keeps it as it is).</summary>
    public static string ReplaceVerses(string text, Func<string, string?> replace)
    {
        var links = Wiki().Matches(text);
        var result = text;
        foreach (var (index, length, _) in VerseSpans(text).Reverse())
        {
            if (links.Any(l => index < l.Index + l.Length && index + length > l.Index)) continue;
            if (replace(text.Substring(index, length)) is { } instead) result = result[..index] + instead + result[(index + length)..];
        }
        return result;
    }

    /// <summary>
    /// The text for other Markdown programs: a link becomes [text](file) when <paramref name="target"/> knows the file of its document (with the document's current title),
    /// otherwise only its text; verse references become links when <paramref name="verseHref"/> knows a place for them. In an export names no longer change, so files are named after titles.
    /// </summary>
    public static string ToMarkdownLinks(string body, Func<DocLink, (string Title, string File)?> target, Func<string, string?>? verseHref = null)
    {
        var text = verseHref is null ? body : ReplaceVerses(body, span => verseHref(span) is { } href ? $"[{span}]({href})" : null);
        return Wiki().Replace(text, m =>
        {
            var l = ToLink(m);
            return target(l) is { } t ? $"[{l.Shown(t.Title)}]({Uri.EscapeDataString(t.File)})" : l.Shown();
        });
    }

    /// <summary>The text without a first heading that only repeats the title (the export writes the title itself).</summary>
    public static string WithoutTitleHeading(string body, string title)
    {
        var text = body.TrimStart();
        var end = text.IndexOf('\n');
        var first = (end < 0 ? text : text[..end]).Trim();
        return first.StartsWith('#') && string.Equals(first.TrimStart('#').Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase)
            ? (end < 0 ? "" : text[(end + 1)..].TrimStart('\r', '\n'))
            : body;
    }

    /// <summary>Verse references in the text, first verse of a range, in order of appearance without duplicates (each verse of a list "4,13.20" counts).</summary>
    public static IReadOnlyList<VerseRef> VerseRefs(string body)
    {
        var result = new List<VerseRef>();
        foreach (var s in Spans(body))
        {
            if (!result.Contains(s.Ref)) result.Add(s.Ref);
            foreach (var v in s.MoreVerses) if (new VerseRef(s.Ref.Book, s.Ref.Chapter, v) is var r && !result.Contains(r)) result.Add(r);
        }
        return result;
    }

    /// <summary>Where verse references stand in the text: position, length and the (first) verse, for making them clickable.</summary>
    public static IReadOnlyList<(int Index, int Length, VerseRef Ref)> VerseSpans(string text) => Spans(text).Select(s => (s.Index, s.Length, s.Ref)).ToList();

    /// <summary>
    /// The links of a text: each reference is one, with all its verses ("2,9.16" → 9 and 16), so a click can choose them together.
    /// Only a list that goes on in a later chapter ("44,27–45,3.7") is a second link, because one click opens one chapter.
    /// </summary>
    public static IReadOnlyList<LinkPiece> LinkPieces(string text) => Spans(text).SelectMany(s => s.Pieces()).ToList();

    /// <summary>
    /// A clickable reference: where it stands, its first verse, the last verse of the range that begins there (999: to the end of the chapter)
    /// and the further verses or ranges of a list in the same chapter ("7,2–3.8" → 2 to 3, and 8).
    /// </summary>
    public sealed record LinkPiece(int Index, int Length, VerseRef Ref, int EndInChapter, IReadOnlyList<(int From, int To)> More);

    /// <summary>A reference in a text: where it stands, its first verse, where it ends (chapter and verse) and the further verses of a list ("4,13.20.22" → 20, 22).</summary>
    public sealed record VerseSpan(int Index, int Length, VerseRef Ref, int EndChapter, int EndVerse, IReadOnlyList<int> MoreVerses)
    {
        /// <summary>Where the further verses of a list stand in the text (".16" in "2,9.16" → the "16"), with the last verse of each (".2-3" → 3).</summary>
        public IReadOnlyList<(int Index, int Length, int Verse, int End)> MoreParts { get; init; } = [];

        /// <summary>The reference as links, one for each chapter it names verses of: "1. Mose 2,9.16" is one (verses 9 and 16, not 9 to 16), "44,27–45,3.7" two.</summary>
        public IReadOnlyList<LinkPiece> Pieces()
        {
            var parts = MoreParts.Select(p => (From: p.Verse, To: Math.Max(p.Verse, p.End))).ToList();
            if (parts.Count == 0 || EndChapter <= Ref.Chapter) return [new(Index, Length, Ref, EndInChapter, parts)];
            var list = MoreParts[0].Index;   // the list belongs to the later chapter
            return
            [
                new(Index, FirstPart, Ref, EndInChapter, []),
                new(list, Index + Length - list, new VerseRef(Ref.Book, EndChapter, parts[0].From), parts[0].To, parts.Skip(1).ToList()),
            ];
        }

        /// <summary>How long the reference is without its list (and without the "." or ", " before it).</summary>
        public int FirstPart { get; init; } = Length;

        /// <summary>The last verse in the first chapter (999: the range goes on into a later chapter).</summary>
        public int EndInChapter => EndChapter > Ref.Chapter ? 999 : Math.Max(Ref.Verse, EndVerse);

        /// <summary>True when the reference takes in this verse: in its range (also one into a later chapter) or in its list.</summary>
        public bool Covers(VerseRef verse)
        {
            if (verse.Book != Ref.Book || verse.Chapter < Ref.Chapter || verse.Chapter > Math.Max(Ref.Chapter, EndChapter)) return false;
            if (verse.Chapter == Ref.Chapter) return verse.Verse >= Ref.Verse && verse.Verse <= EndInChapter || MoreVerses.Contains(verse.Verse);
            return verse.Chapter < EndChapter || verse.Verse <= EndVerse;
        }
    }

    /// <summary>
    /// All the references of a text, in the ways they are written: "Joh 3,16", "1Kö 8,44–48", "Jes 44,27–45,3", "Dan 2,4b–7,28", "Dan 4,13.20.22",
    /// and those that leave out the book because it was just named: "Jer 50,38; 51,30–32" and "(4,13.20)" after "Dan 4,10" in the same line.
    /// A number in front that does not belong to the book ("Seite 4 Joh 3,16") is left out.
    /// </summary>
    public static IReadOnlyList<VerseSpan> Spans(string text)
    {
        var result = new List<VerseSpan>();
        // names of several words first ("Первое послание Иоанна 3:16"): their last word alone may be another book
        if (_own is { Long: { } several })
            foreach (Match m in several.Matches(text))
                if (BookId(m.Groups["b"].Value) is { } named && !NoPlace(m)) result.Add(SpanOf(m, m.Index, m.Length, named));
        var first = result.Count;
        for (var m = Verse().Match(text); m.Success; m = Verse().Match(text, Backwards(m) is { } cut ? cut.Next : m.Index + m.Length))
        {
            if (first > 0 && result.Take(first).Any(r => m.Index < r.Index + r.Length && m.Index + m.Length > r.Index)) continue;
            var lead = 0;
            if (!TryName(m.Groups["b"].Value, out var book))
            {
                if (LeadingNumber().Match(m.Groups["b"].Value) is { Success: true, Length: > 0 } l && TryName(m.Groups["b"].Value[l.Length..], out book)) lead = l.Length;
                else continue;
            }
            if (NoPlace(m)) continue;   // "Joh 0,0": there is no chapter or verse 0
            result.Add(SpanOf(m, m.Index + lead, m.Length - lead, book));
        }
        // places without a book take the book of the reference just before them in the same line
        foreach (Match m in BareVerse().Matches(text))
        {
            var start = m.Index + m.Groups["sep"].Length;
            var end = m.Index + m.Length;
            if (result.Any(r => start < r.Index + r.Length && end > r.Index)) continue;
            // the reference nearest before it (the list is not in order of the text here: places found by this loop come after all named ones)
            if (result.Where(r => r.Index + r.Length <= start).MaxBy(r => r.Index) is not { } before || text.AsSpan(before.Index, start - before.Index).IndexOfAny('\n', '\r') >= 0) continue;
            // "(3,5 Millionen)" is no reference: one in brackets has to end there (or go on with ";" or ","); after ";" or "vgl." anything goes
            var next = end < text.Length ? text[end] : ')';
            var closed = next is ')' or ';' or ',' or ']' or '\n' or '\r' || (next is '.' or ':' && (end + 1 >= text.Length || !char.IsDigit(text[end + 1])));
            if (!closed && m.Groups["sep"].Value.TrimStart().StartsWith('(')) continue;
            if (NoPlace(m)) continue;
            result.Add(SpanOf(m, start, end - start, before.Ref.Book));
        }
        result.Sort((a, b) => a.Index.CompareTo(b.Index));
        return result;
    }

    /// <summary>True for a line like "2. Chronik 31,4–12: …": its number belongs to the book and is not that of a numbered list.</summary>
    public static bool StartsWithNumberedBook(string line)
    {
        var start = line.Length - line.TrimStart().Length;
        return start < line.Length && line[start] is >= '1' and <= '5' && Spans(line) is { Count: > 0 } spans && spans[0].Index == start;
    }

    static bool NoPlace(Match m) => int.Parse(m.Groups["c"].Value) == 0 || int.Parse(m.Groups["v"].Value) == 0;

    /// <summary>
    /// "1 Sam 17:4-1 Sam 18:2": a range does not run backwards, so the number after the dash belongs to what follows. Where the reference ends then, and where to read on.
    /// </summary>
    static (int End, int Next)? Backwards(Match m)
    {
        var (v, e) = (m.Groups["v"], m.Groups["e"]);
        if (!e.Success || m.Groups["ec"].Success || int.Parse(e.Value) >= int.Parse(v.Value)) return null;
        var end = v.Index + v.Length;
        if (m.Value[end - m.Index] is >= 'a' and <= 'e') end++;   // "17,4b"
        return (end, e.Index);
    }

    static VerseSpan SpanOf(Match m, int index, int length, string book)
    {
        var c = int.Parse(m.Groups["c"].Value); var v = int.Parse(m.Groups["v"].Value);
        if (Backwards(m) is { } cut) return new VerseSpan(index, cut.End - index, new VerseRef(book, c, v), c, v, []);
        var endChapter = m.Groups["ec"].Success ? Math.Max(c, int.Parse(m.Groups["ec"].Value)) : c;
        var endVerse = m.Groups["e"].Success ? int.Parse(m.Groups["e"].Value) : v + (m.Groups["more"].Success ? 0 : m.Groups["f"].Length);   // "3,16f." is 16 and 17, "ff." some more
        var more = m.Groups["more"].Captures;
        var ends = m.Groups["moreEnd"].Captures;
        var parts = new List<(int, int, int, int)>();
        for (var i = 0; i < more.Count; i++)
        {
            var next = i + 1 < more.Count ? more[i + 1].Index - 1 : int.MaxValue;   // the "." before the next one
            var end = ends.FirstOrDefault(e => e.Index > more[i].Index && e.Index < next);
            var stop = end is null ? more[i].Index + more[i].Length : end.Index + end.Length;
            parts.Add((more[i].Index, stop - more[i].Index, int.Parse(more[i].Value), end is null ? int.Parse(more[i].Value) : int.Parse(end.Value)));
        }
        return new VerseSpan(index, length, new VerseRef(book, c, v), endChapter, endVerse, more.Select(x => int.Parse(x.Value)).ToList())
        {
            MoreParts = parts,
            FirstPart = m.Groups["list"] is { Success: true } list ? list.Captures[0].Index - index : length,
        };
    }

    static bool TryName(string raw, out string book)
    {
        var name = raw.Trim();
        book = "";
        if (name.Length == 0) return false;
        book = Known(Normalize(name)) ?? NumberedBook(name) ?? "";
        if (book == "") return false;
        return !(char.IsLower(name[0]) && EverydayWords.Contains(Normalize(name)));
    }

    static readonly HashSet<string> EverydayWords = ["mal", "hab", "am", "ex", "job", "mark", "mi", "hi", "bar", "oden", "weisheit", "wisdom", "odes",
        "numeros", "nombres", "hechos", "actes", "jueces", "juges", "cantar", "sal", "ef", "fil", "числа", "исход", "суд", "судеи", "плач", "марка", "мар", "лук", "луки", "дан", "ис", "соф", "рим"];

    /// <summary>USFM id for a book name or abbreviation (the languages of the program and the open Bible's own names), or null.</summary>
    public static string? BookId(string name)
    {
        var key = Normalize(name);
        if ((Known(key) ?? Typed.Value.GetValueOrDefault(key)) is { } id) return id;
        return NumberedBook(name);
    }

    /// <summary>"II Samuel", "1st John", "Second Timothy", "Erster Korinther": the number of the book written otherwise than as a digit.</summary>
    static string? NumberedBook(string name)
    {
        if (Numbered().Match(name) is not { Success: true } m) return null;
        var number = m.Groups["n"].Value.ToUpperInvariant() switch
        {
            "I" or "1ST" or "FIRST" => 1, "II" or "2ND" or "SECOND" => 2, "III" or "3RD" or "THIRD" => 3, "IV" => 4, "V" => 5,
            var word => word[0] switch { 'E' => 1, 'Z' => 2, 'D' => 3, 'V' => 4, _ => 5 },   // Erster, Zweiter, Dritter, Viertes, Fünftes
        };
        return Known(number + Normalize(m.Groups["rest"].Value));
    }

    // the numbers of books other than digits, as they stand in a text: with a capital letter ("he read first John 3:16" is the gospel)
    const string WrittenNumber = @"(?:I{1,3}|IV|V)(?:\.\s?|\s)|(?:1st|2nd|3rd|First|Second|Third|(?:Erst|Zweit|Dritt|Viert|Fünft)e[rs]?)\s";

    [GeneratedRegex(@"^\s*(?<n>I{1,3}|IV|V|1st|2nd|3rd|first|second|third|(?:erst|zweit|dritt|viert|fünft)e[rsn]?)(?:\.\s*|\s+)(?<rest>\p{L}.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Numbered();

    [GeneratedRegex(@"^(?:[1-5]\s?\.?\s?|" + WrittenNumber + ")")]
    private static partial Regex LeadingNumber();

    static readonly Lazy<Dictionary<string, string>> Typed = new(() => BookData.TypedNames.Split(' ').Select(p => p.Split(':')).ToDictionary(p => Normalize(p[0]), p => p[1]));

    static string? Known(string normalized) =>
        normalized.Length == 0 ? null : _own is { } own && own.Ids.TryGetValue(normalized, out var mine) ? mine : Names.Value.GetValueOrDefault(normalized);

    sealed record OwnNames(Dictionary<string, string> Ids, Regex? Long, Regex? Start);
    static volatile OwnNames? _own;

    /// <summary>
    /// The names the open Bible gives its books: the program writes places with them ("Yohana 3:16"), so they have to be read back, in whatever
    /// language the Bible is. They go before the names built in.
    /// </summary>
    public static void UseBookNames(IEnumerable<(string Id, string Name)> books)
    {
        var ids = new Dictionary<string, string>();
        var several = new List<string>(); var glued = new List<string>();
        var late = new List<string>();
        foreach (var (id, name) in books)
        {
            var key = Normalize(name);
            if (key.Length < 2 || !name.Any(char.IsLetter) || !ids.TryAdd(key, id)) continue;
            if (Array.IndexOf(BookData.ExtraIds, id) >= 0) late.Add(id);
            // one word with a number at most is found by the usual pattern; without spaces between the words nothing says where the name begins (请看约翰福音3:16)
            var pattern = string.Join(@"\s+", name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape));
            if (SearchQuery.HasNoSpaces(name)) glued.Add(pattern);
            else if (!OneWord().IsMatch(name)) several.Add(pattern);
        }
        // the usual names of the late books ("Sir 24,3", "1 Makk 2,1") only where the Bible has these books: a link could not open them otherwise
        foreach (var id in late) foreach (var name in BookData.ExtraNames(id)) ids.TryAdd(Normalize(name), id);
        static string Any(List<string> names) => string.Join('|', names.OrderByDescending(n => n.Length));
        const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        var places = new[] { several.Count > 0 ? @"(?<![\p{L}\p{M}\d])(?:" + Any(several) + ")" : "", glued.Count > 0 ? "(?:" + Any(glued) + ")" : "" }.Where(p => p.Length > 0).ToList();
        _own = ids.Count == 0 ? null : new(ids,
            places.Count == 0 ? null : new Regex("(?<b>" + string.Join('|', places) + @")\s*" + Place, Loose),
            places.Count == 0 ? null : new Regex("^(?:" + Any([.. several, .. glued]) + @")(?=\s*[0-9])", Loose));
    }

    /// <summary>A typed place that begins with a name of the open Bible in several words or with signs in it ("Korinto 2 3:16", "Mo꞉mo꞉do꞉ 1:1"): with the id of the book instead.</summary>
    internal static string WithBookId(string typed) =>
        _own?.Start?.Match(typed) is { Success: true } m && Known(Normalize(m.Value)) is { } id ? id + " " + typed[m.Length..].TrimStart() : typed;

    [GeneratedRegex(@"^(?:[1-5]\s?\.?\s?)?\p{L}{1,20}$")]
    private static partial Regex OneWord();

    static string Normalize(string name)
    {
        var folded = name.Unaccented();
        var sb = new StringBuilder();
        foreach (var c in folded)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    static Dictionary<string, string> Build()
    {
        var map = new Dictionary<string, string>();
        for (var i = 0; i < BookData.UsfmIds.Length; i++)
        {
            var id = BookData.UsfmIds[i];
            foreach (var name in new[] { id, BookData.GermanNames[i], BookData.EnglishNames[i], BookData.GermanAbbreviations[i] }) map.TryAdd(Normalize(name), id);
        }
        // common alternative spellings
        foreach (var (alt, id) in new (string, string)[]
        {
            ("Gen", "GEN"), ("Ex", "EXO"), ("Lev", "LEV"), ("Num", "NUM"), ("Dtn", "DEU"), ("Deut", "DEU"), ("Jos", "JOS"), ("Ri", "JDG"), ("Rut", "RUT"), ("1Sam", "1SA"), ("2Sam", "2SA"),
            ("1Kön", "1KI"), ("2Kön", "2KI"), ("1Chr", "1CH"), ("2Chr", "2CH"), ("Ps", "PSA"), ("Spr", "PRO"), ("Pred", "ECC"), ("Hld", "SNG"), ("Jes", "ISA"), ("Jer", "JER"), ("Hes", "EZK"),
            ("Mt", "MAT"), ("Matt", "MAT"), ("Mk", "MRK"), ("Mar", "MRK"), ("Lk", "LUK"), ("Joh", "JHN"), ("Jn", "JHN"), ("Apg", "ACT"), ("Röm", "ROM"), ("Rom", "ROM"), ("1Kor", "1CO"), ("2Kor", "2CO"),
            ("Gal", "GAL"), ("Eph", "EPH"), ("Phil", "PHP"), ("Kol", "COL"), ("1Thess", "1TH"), ("2Thess", "2TH"), ("1Tim", "1TI"), ("2Tim", "2TI"), ("Tit", "TIT"), ("Heb", "HEB"),
            ("Jak", "JAS"), ("1Petr", "1PE"), ("2Petr", "2PE"), ("1Joh", "1JN"), ("2Joh", "2JN"), ("3Joh", "3JN"), ("Offb", "REV"), ("Apk", "REV"), ("Rev", "REV"),
            ("Hebr", "HEB"), ("Koh", "ECC"), ("Hi", "JOB"), ("Esr", "EZR"), ("Obd", "OBA"), ("Zef", "ZEP"), ("Am", "AMO"), ("Mi", "MIC"),   // more of the usual German short forms (Loccum list)
            // and the other ways people write them: "1Kö", "1Kg", "1Mo", "1Chron", English short forms …
            ("1Kö", "1KI"), ("2Kö", "2KI"), ("1Kg", "1KI"), ("2Kg", "2KI"), ("1Kgs", "1KI"), ("2Kgs", "2KI"), ("1Ki", "1KI"), ("2Ki", "2KI"), ("1Kon", "1KI"), ("2Kon", "2KI"),
            ("1Mo", "GEN"), ("2Mo", "EXO"), ("3Mo", "LEV"), ("4Mo", "NUM"), ("5Mo", "DEU"), ("1Mos", "GEN"), ("2Mos", "EXO"), ("3Mos", "LEV"), ("4Mos", "NUM"), ("5Mos", "DEU"),
            ("1Sa", "1SA"), ("2Sa", "2SA"), ("1Ch", "1CH"), ("2Ch", "2CH"), ("1Chron", "1CH"), ("2Chron", "2CH"), ("Esth", "EST"), ("Ijob", "JOB"),
            ("Psa", "PSA"), ("Psalmen", "PSA"), ("Prov", "PRO"), ("Ecc", "ECC"), ("Eccl", "ECC"), ("Song", "SNG"), ("Isa", "ISA"), ("Lam", "LAM"), ("Ez", "EZK"), ("Ezek", "EZK"),
            ("Jon", "JON"), ("Mich", "MIC"), ("Zeph", "ZEP"), ("Sach", "ZEC"), ("Zech", "ZEC"), ("Mat", "MAT"), ("Mrk", "MRK"), ("Luk", "LUK"),
            ("Act", "ACT"), ("Rö", "ROM"), ("1Ko", "1CO"), ("2Ko", "2CO"), ("1Cor", "1CO"), ("2Cor", "2CO"), ("Phl", "PHP"), ("Php", "PHP"), ("Col", "COL"),
            ("1Th", "1TH"), ("2Th", "2TH"), ("1Thes", "1TH"), ("2Thes", "2TH"), ("1Ti", "1TI"), ("2Ti", "2TI"), ("Phm", "PHM"), ("Philem", "PHM"), ("Jas", "JAS"),
            ("1Pe", "1PE"), ("2Pe", "2PE"), ("1Pet", "1PE"), ("2Pet", "2PE"), ("1Jo", "1JN"), ("2Jo", "2JN"), ("3Jo", "3JN"), ("1Jn", "1JN"), ("2Jn", "2JN"), ("3Jn", "3JN"),
            // full names other than the ones this program shows: "2. Chronik" (Luther, Elberfelder), Catholic and ecumenical Bibles
            ("1Chronik", "1CH"), ("2Chronik", "2CH"), ("1Chroniken", "1CH"), ("2Chroniken", "2CH"), ("Levitikus", "LEV"), ("Numeri", "NUM"), ("Deuteronomium", "DEU"),
            ("Ester", "EST"), ("Sprichwörter", "PRO"), ("Kohelet", "ECC"), ("Hohelied", "SNG"), ("Ezechiel", "EZK"), ("Zefanja", "ZEP"), ("Apokalypse", "REV"),
            ("Jude", "JUD"), ("Offbg", "REV"), ("Offenb", "REV"), ("Song of Songs", "SNG"), ("Hohes Lied", "SNG"), ("Prediger Salomo", "ECC"), ("Ruth", "RUT"), ("Qoh", "ECC"), ("Qohelet", "ECC"),
            ("Zach", "ZEC"), ("Zacharias", "ZEC"), ("Hoheslied Salomos", "SNG"), ("Lied der Lieder", "SNG"),
            // as they are spoken of: "das Johannesevangelium 3,16", "im Römerbrief 8,28", "1. Korintherbrief 13"
            ("Matthäusevangelium", "MAT"), ("Markusevangelium", "MRK"), ("Lukasevangelium", "LUK"), ("Johannesevangelium", "JHN"),
            ("Römerbrief", "ROM"), ("1Korintherbrief", "1CO"), ("2Korintherbrief", "2CO"), ("Galaterbrief", "GAL"), ("Epheserbrief", "EPH"), ("Philipperbrief", "PHP"), ("Kolosserbrief", "COL"),
            ("1Thessalonicherbrief", "1TH"), ("2Thessalonicherbrief", "2TH"), ("1Timotheusbrief", "1TI"), ("2Timotheusbrief", "2TI"), ("Titusbrief", "TIT"), ("Philemonbrief", "PHM"),
            ("Hebräerbrief", "HEB"), ("Jakobusbrief", "JAS"), ("1Petrusbrief", "1PE"), ("2Petrusbrief", "2PE"), ("1Johannesbrief", "1JN"), ("2Johannesbrief", "2JN"), ("3Johannesbrief", "3JN"), ("Judasbrief", "JUD"),
        }) map.TryAdd(Normalize(alt), id);
        for (var i = 0; i < BookData.UsfmIds.Length; i++) map.TryAdd(Normalize(BookData.EnglishAbbreviations[i]), BookData.UsfmIds[i]);
        // Spanish, French and Russian: names and the usual short forms, in the order of the books, several for one book with "|"
        foreach (var list in new[] { BookData.SpanishNames, BookData.FrenchNames, BookData.RussianNames })
        {
            var books = list.Split(',');
            for (var i = 0; i < books.Length; i++)
                foreach (var name in books[i].Split('|')) map.TryAdd(Normalize(name), BookData.UsfmIds[i]);
        }
        return map;
    }

    [GeneratedRegex(@"\[\[(?:#(?<id>\d+):)?(?<t>[^\]|#]*)(?:[|#](?<a>[^\]]*))?\]\]")] private static partial Regex Wiki();
    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)] private static partial Regex Comment();

    // chapter,verse (digits 0-9 only: \d takes the digits of other scripts too, which int.Parse cannot read) with an optional letter (4b), a range in the chapter or into another
    // one (44,27–45,3), a list of more verses (.20.22-23; a ":" after one ends the sentence: "2,9.16: Die …", only ":5" would be a new chapter) and "f."/"ff.".
    // Written with ":" (or 章/장), a "," goes on with the list ("3:16,18-20", "3:16, 18") and never stands between chapter and verse; but the number after it
    // must not be that of the next book ("3:16, 2 Tim 1:7") nor count something ("3:16, 18 people")
    internal const string Dash = "[-\u2010\u2011–—\u2212]";
    const string Colon = "[:：章장]", ColonOrComma = "[,:]", Letter = @"(?:[a-e](?!\p{L}))?";
    const string Place = "(?<c>[0-9]{1,3})(?![0-9])\\s*(?:(?<col>" + Colon + ")|,)\\s*(?<v>[0-9]{1,3})(?![0-9])" + Letter
        + "(?:\\s*" + Dash + "\\s*(?:(?<ec>[0-9]{1,3})\\s*(?(col)" + Colon + "|" + ColonOrComma + ")\\s*)?(?<e>[0-9]{1,3})(?![0-9])" + Letter + "(?!(?(col)" + Colon + "|" + ColonOrComma + ")\\s*[0-9]))?"
        + "(?<list>(?:\\.|(?(col),(?![1-5]\\s?\\.?\\s?\\p{L}{2})|(?!))|(?(col),\\s(?=[0-9]{1,3}" + Letter + "(?:" + Dash + "[0-9]{1,3})?\\s*(?:$|[;,)\\]\\r\\n]|\\.(?!\\s?[0-9\\p{L}])))|(?!)))"
        + "(?<more>[0-9]{1,3})(?![0-9])" + Letter + "(?:" + Dash + "(?<moreEnd>[0-9]{1,3})(?![0-9]))?(?!(?(col)" + Colon + "|" + ColonOrComma + ")\\s*[0-9]))*"
        + "(?:\\s?(?<f>ff?)(?:\\.(?!\\p{L})|(?![\\p{L}\\p{N}.])))?(?:\\s?[节節절])?";

    // a number before the book name goes up to 5: "4. Mose" and "5. Mose" are books of their own
    [GeneratedRegex(@"(?<![\p{L}\d])(?<b>(?i:song\s+of\s+(?:songs|solomon)|hohes\s+lied|hoheslied\s+salomos|prediger\s+salomo|cantar\s+de\s+los\s+cantares|cantique\s+des\s+cantiques|песн[ьи]\s+песней|иисус\s+навин)|(?:[1-5]\s?\.?\s?|" + WrittenNumber + @")?\p{L}{1,20}\.?)\s*" + Place)]
    private static partial Regex Verse();

    // a place without a book right after "(", ";", "vgl.", "und" … (its book is that of the reference before it)
    [GeneratedRegex(@"(?<sep>(?:[(;]|(?<![\p{L}])(?:vgl|siehe|s|und|sowie|bzw|auch|cf|see|and)\.?)\s*)(?<![\d,.:])" + Place)]
    private static partial Regex BareVerse();
}
