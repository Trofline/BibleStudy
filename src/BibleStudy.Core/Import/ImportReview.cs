using System.Globalization;
using System.Text.RegularExpressions;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Import;

/// <summary>
/// The check of a Bible that was read from a file, before it is taken over: is everything there, are the letters right, was something left out? It works for every language,
/// because it looks at the numbers of the verses, the scripts of the letters and the account of the reader (<see cref="ImportLog"/>), not at words.
/// Nothing doubtful gets into the reader without the person having seen it here.
/// </summary>
public sealed partial class ImportReview
{
    /// <summary>Good: nothing to see. Look: places worth a look. Bad: the text would be wrong in the reader, it is taken over only when the person insists.</summary>
    public enum Verdict { Good, Look, Bad }

    /// <summary>One thing the check found: what it is, and some of the places ("" = none to show).</summary>
    public sealed record Point(Verdict Weight, string Title, string Detail, IReadOnlyList<Place> Places, int Count);

    public sealed record Place(string Book, int Chapter, int Verse, string Text);

    public Verdict Result { get; private init; }
    public IReadOnlyList<Point> Points { get; private init; } = [];
    public int Verses { get; private init; }
    public int Books { get; private init; }
    public int OldBooks { get; private init; }
    public int NewBooks { get; private init; }
    public int LateBooks { get; private init; }
    public int Chapters { get; private init; }
    public int Notes { get; private init; }
    public int Headings { get; private init; }
    /// <summary>The books that are there, each with the number of its verses and how many seem to be missing (whole chapters count with their verses).</summary>
    public IReadOnlyList<(string Book, int Verses, int Missing)> Shelf { get; private init; } = [];
    /// <summary>What the reader put right by itself, told in short sentences.</summary>
    public IReadOnlyList<string> Repaired { get; private init; } = [];
    /// <summary>Well-known verses as they will stand in the reader (Genesis 1:1, Psalm 23:1, John 3:16 …).</summary>
    public IReadOnlyList<ParsedVerse> Samples { get; private init; } = [];

    /// <summary>Verses many Bibles leave out, because the oldest manuscripts do not have them: a gap there is the translation, not a fault.</summary>
    static readonly HashSet<string> Omitted =
    [
        "MAT 12:47", "MAT 16:3", "MAT 17:21", "MAT 18:11", "MAT 21:44", "MAT 23:14", "MRK 7:16", "MRK 9:44", "MRK 9:46", "MRK 11:26", "MRK 15:28", "LUK 9:56", "LUK 17:36", "LUK 22:20", "LUK 22:43", "LUK 22:44", "LUK 23:17",
        "LUK 24:12", "LUK 24:40", "JHN 5:4", "JHN 7:53", "ACT 8:37", "ACT 15:34", "ACT 24:7", "ACT 28:29", "ROM 16:24", "ROM 16:25", "ROM 16:26", "ROM 16:27", "2CO 13:14", "1JN 5:8", "3JN 1:15", "REV 12:18", "NEH 7:68", "JOS 21:36", "JOS 21:37",
    ];

    const int PerPoint = 40;

    public static ImportReview Of(ParsedBible bible)
    {
        var points = new List<Point>();
        var log = bible.Log ?? new ImportLog();
        var verses = bible.Verses;
        var there = verses.Where(v => v.Verse > 0).GroupBy(v => v.Book).ToDictionary(g => g.Key, g => g.GroupBy(v => v.Chapter).ToDictionary(c => c.Key, c => c.ToList()));

        // ---- what is missing
        var sizes = verses.Select(v => v.Segments.Sum(s => s.Text.Length)).Order().ToList(); var middle = sizes.Count > 0 ? Math.Max(40, sizes[sizes.Count / 2]) : 40;
        var chaptersGone = new List<Place>(); var gone = new List<Place>(); var swallowed = new List<Place>(); var tooMany = new List<Place>();
        foreach (var (book, chapters) in there.OrderBy(b => BookData.Position(b.Key)))
        {
            var top = chapters.Keys.Max();
            var last = Enumerable.Range(1, Math.Min(top, 200)).Select(c => chapters.TryGetValue(c, out var l) ? l.Max(v => Math.Max(v.Verse, v.EndVerse)) : 0).ToList();
            var shape = BookShape.Nearest(book, last);
            var (fewest, _) = BookShape.Chapters(book);
            for (var c = 1; c <= Math.Max(top, shape is null ? 0 : fewest); c++)
            {
                if (!chapters.TryGetValue(c, out var list)) { chaptersGone.Add(new Place(book, c, 0, "")); continue; }
                var numbers = new HashSet<int>(); var end = 0;
                foreach (var v in list) for (var n = v.Verse; n <= Math.Max(v.Verse, Math.Min(v.EndVerse, v.Verse + 60)); n++) { numbers.Add(n); end = Math.Max(end, n); }
                var due = shape is not null && c <= shape.Length ? shape[c - 1] : end;
                // the end of a chapter differs by a verse or two between the ways of counting; more than that is a piece that is not there
                var until = due > end && (due - end <= 2 && !Cut(list, c, due) || BookShape.EndsWith(book, c, end)) ? end : Math.Max(end, due);
                for (var n = 1; n <= until; n++)
                {
                    if (numbers.Contains(n)) continue;
                    if (Omitted.Contains($"{book} {c}:{n}")) continue;
                    var before = list.Where(v => v.Verse < n).MaxBy(v => v.Verse);
                    // its number stands in the text of the verse before it: it was not cut off there
                    if (before is not null && StandsIn(Plain(before), n) is { } where) swallowed.Add(new Place(book, c, n, where));
                    else gone.Add(new Place(book, c, n, before is not null && Plain(before).Length > middle * 2 ? L("vermutlich in Vers {0} enthalten", before.Verse) : ""));
                }
                if (due > 0 && end > due + 3 && !BookShape.EndsWith(book, c, end)) tooMany.Add(new Place(book, c, end, ""));
            }
        }
        var missing = gone.Concat(swallowed).GroupBy(p => p.Book).ToDictionary(g => g.Key, g => g.Count());
        foreach (var p in chaptersGone) missing[p.Book] = missing.GetValueOrDefault(p.Book) + 20;
        // (a Bible that is still being translated has whole passages open: many gaps in few books are its own)
        var share = (gone.Count + swallowed.Count) / (double)Math.Max(1, verses.Count);
        Add(points, chaptersGone, Verdict.Look, L("Kapitel fehlen"), L("Diese Kapitel stehen nicht in der Datei oder wurden nicht erkannt."));
        Add(points, gone, share > 0.05 && log.Count(ImportLog.Kind.TextOutside) > 0 ? Verdict.Bad : Verdict.Look, L("Verse fehlen"), L("Diese Versnummern kommen in ihrem Kapitel nicht vor. Oft fehlen sie schon in der Datei oder sind mit dem Nachbarvers zusammengefasst."));
        Add(points, swallowed, share > 0.02 ? Verdict.Bad : Verdict.Look, L("Verse kleben am Vers davor"), L("Die Nummer des nächsten Verses steht mitten im Text."));
        Add(points, tooMany, Verdict.Look, L("Kapitel mit zu vielen Versen"), L("Die Kapitel zählen weiter als in jeder bekannten Bibel, vielleicht hängt ein anderes Kapitel daran."));

        // ---- the letters
        var odd = new List<Place>(); var mixed = new List<(char Letter, Place Place)>(); var codes = new List<Place>(); var huge = new List<Place>(); var twice = new List<Place>(); var noWords = new List<Place>();
        var scripts = Scripts(verses);
        string? previous = null;
        foreach (var v in verses)
        {
            var text = Plain(v);
            var at = OddAt(text);
            if (at >= 0) odd.Add(At(v, text, at));
            else if (scripts is { } s && MixedAt(text, s) is var m and >= 0) mixed.Add((Script(text[m]) == s ? text[m - 1] : text[m], At(v, text, m)));
            if (CodeAt(text) is var k and >= 0) codes.Add(At(v, text, k));
            if (text.Length > middle * 14 && text.Length > 900 && v.EndVerse <= v.Verse) huge.Add(At(v, text, 0));
            if (text.Length > 45 && text == previous) twice.Add(At(v, text, 0));
            if (!HasWord(text) && !Omitted.Contains($"{v.Book} {v.Chapter}:{v.Verse}")) noWords.Add(At(v, text, 0));
            previous = text;
        }
        // a letter that a language borrows from another script stands everywhere in it
        foreach (var own in mixed.GroupBy(p => p.Letter).Where(g => g.Count() > verses.Count / 25).Select(g => g.Key).ToList()) mixed.RemoveAll(p => p.Letter == own);
        var many = Math.Max(5, verses.Count / 200);
        Add(points, odd, odd.Count > many ? Verdict.Bad : Verdict.Look, L("Unlesbare Zeichen"), L("In diesen Versen stehen Zeichen, die kein Buchstabe sind (�, Kästchen, Buchstabensalat)."));
        Add(points, [.. mixed.Select(m => m.Place)], mixed.Count > many * 4 ? Verdict.Bad : Verdict.Look, L("Buchstaben verschiedener Schriften in einem Wort"), L("Zum Beispiel ein kyrillischer Buchstabe in einem lateinischen Wort: meist ein Fehler der Datei."));
        Add(points, codes, codes.Count > many * 2 ? Verdict.Bad : Verdict.Look, L("Reste von Formatcodes"), L("In diesen Versen steht noch etwas, das kein Bibeltext ist."));
        Add(points, huge, Verdict.Look, L("Auffällig lange Verse"), L("Hier könnten mehrere Verse zusammengelaufen sein."));
        Add(points, twice, Verdict.Look, L("Derselbe Text zweimal hintereinander"), L("Zwei Verse nacheinander haben genau denselben Text."));
        Add(points, noWords, Verdict.Look, L("Verse ohne Wörter"), L("Diese Verse bestehen nur aus Zeichen oder Zahlen."));

        // ---- what the reader could not place
        var lost = log.Entries.Where(e => e.Kind == ImportLog.Kind.UnknownBook).Select(e => new Place("", 0, 0, e.Text)).DistinctBy(p => p.Text).ToList();
        if (log.Count(ImportLog.Kind.UnknownBook) is > 0 and var lostVerses) points.Add(new Point(lostVerses > verses.Count / 50 ? Verdict.Bad : Verdict.Look, L("Unbekannte Bücher ausgelassen"), L("Zu diesen Namen kennt BibleStudy kein Buch der Bibel ({0} Verse).", lostVerses), lost, Math.Max(1, lost.Count)));
        FromLog(ImportLog.Kind.UnsureCharset, Verdict.Bad, L("Zeichensatz unsicher"), L("Die Datei sagt nicht, wie ihre Buchstaben gespeichert sind, und der Text verrät es nicht klar. Lies die Beispielverse: Sind alle Buchstaben richtig?"));
        FromLog(ImportLog.Kind.RepeatedVerse, Verdict.Look, L("Versnummern doppelt vergeben"), L("Der Text beider Stellen steht hintereinander in einem Vers."));
        FromLog(ImportLog.Kind.PrivateCharacters, Verdict.Look, L("Zeichen einer Sonderschrift"), L("Die Datei benutzt Zeichen, die nur mit ihrer eigenen Schriftart lesbar sind."));
        FromLog(ImportLog.Kind.Truncated, Verdict.Look, L("Die Datei bricht ab"), L("Am Ende fehlt etwas, vielleicht wurde sie nicht ganz heruntergeladen."));
        FromLog(ImportLog.Kind.BadNumber, Verdict.Look, L("Stellen mit unmöglicher Nummer ausgelassen"), "");

        void FromLog(ImportLog.Kind kind, Verdict weight, string title, string detail)
        {
            if (log.Count(kind) is not (> 0 and var n)) return;
            points.Add(new Point(weight, title, detail, [.. log.Entries.Where(e => e.Kind == kind).Take(PerPoint).Select(e => new Place(e.Book.StartsWith('?') ? "" : e.Book, e.Chapter, e.Verse, e.Text))], n));
        }

        // ---- what is put right already
        var repaired = new List<string>();
        void Say(ImportLog.Kind kind, Func<int, string> text) { if (log.Count(kind) is > 0 and var n) repaired.Add(text(n)); }
        Say(ImportLog.Kind.CharsetRead, _ => L("Alter Zeichensatz erkannt und umgewandelt: {0}", log.Entries.FirstOrDefault(e => e.Kind == ImportLog.Kind.CharsetRead)?.Text ?? "?"));
        Say(ImportLog.Kind.TextRepaired, _ => L("Falsch gespeicherte Umlaute und Sonderzeichen zurückverwandelt"));
        Say(ImportLog.Kind.WordsRestored, n => L("Wörter mit verlorenen Buchstaben wiederhergestellt: {0}", n));
        foreach (var e in log.Entries.Where(e => e.Kind == ImportLog.Kind.BookFound).DistinctBy(e => (e.Text, e.Book)).Take(12)) repaired.Add(L("„{0}“ an der Verszahl erkannt als {1}", e.Text, BookData.NameOf(e.Book, Loc.Code)));
        Say(ImportLog.Kind.CodesRemoved, n => L("Formatcodes entfernt: {0}", n));
        Say(ImportLog.Kind.SpacesFixed, n => L("Leerzeichen vor Satzzeichen entfernt: {0}", n));
        Say(ImportLog.Kind.CrossReferences, n => L("Querverweise der Datei ausgelassen: {0}", n));

        var ids = there.Keys.ToList();
        return new ImportReview
        {
            Points = [.. points.OrderByDescending(p => p.Weight).ThenByDescending(p => p.Count)],
            Result = points.Count == 0 ? Verdict.Good : points.Max(p => p.Weight),
            Verses = verses.Count, Books = ids.Count, LateBooks = ids.Count(b => !BookData.UsfmIds.Contains(b)),
            OldBooks = ids.Count(b => Array.IndexOf(BookData.UsfmIds, b) is >= 0 and < 39), NewBooks = ids.Count(b => Array.IndexOf(BookData.UsfmIds, b) >= 39),
            Chapters = there.Sum(b => b.Value.Count), Notes = bible.Footnotes.Count, Headings = bible.Headings?.Count ?? 0,
            Shelf = [.. there.OrderBy(b => BookData.Position(b.Key)).Select(b => (b.Key, b.Value.Sum(c => c.Value.Count), missing.GetValueOrDefault(b.Key)))],
            Repaired = repaired, Samples = SamplesOf(there, verses),
        };
    }

    static void Add(List<Point> points, List<Place> places, Verdict weight, string title, string detail)
    {
        if (places.Count > 0) points.Add(new Point(weight, title, detail, [.. places.Take(PerPoint)], places.Count));
    }

    static readonly (string Book, int Chapter, int Verse)[] Known = [("GEN", 1, 1), ("PSA", 23, 1), ("ISA", 53, 5), ("MAT", 5, 3), ("JHN", 3, 16), ("ROM", 8, 28), ("REV", 22, 21)];

    static List<ParsedVerse> SamplesOf(Dictionary<string, Dictionary<int, List<ParsedVerse>>> there, IReadOnlyList<ParsedVerse> verses)
    {
        var list = new List<ParsedVerse>();
        foreach (var (book, chapter, verse) in Known)
            if (there.TryGetValue(book, out var b) && b.TryGetValue(chapter, out var c) && c.FirstOrDefault(v => v.Verse <= verse && Math.Max(v.Verse, v.EndVerse) >= verse) is { } found) list.Add(found);
        for (var i = 0; list.Count < 4 && i < 4 && verses.Count > 0; i++) if (verses[verses.Count * i / 4] is var v && !list.Contains(v)) list.Add(v);
        return [.. list.Take(5)];
    }

    static string Plain(ParsedVerse v) => v.Segments.Count == 1 && v.Segments[0].NoteId is null ? v.Segments[0].Text : string.Concat(v.Segments.Where(s => s.NoteId is null).Select(s => s.Text));

    static Place At(ParsedVerse v, string text, int at)
    {
        var from = Math.Max(0, at - 30); if (from > 0 && char.IsLowSurrogate(text[from])) from--;
        var to = Math.Min(text.Length, from + 90); if (to < text.Length && char.IsLowSurrogate(text[to])) to++;
        return new Place(v.Book, v.Chapter, v.Verse, (from > 0 ? "…" : "") + text[from..to].Trim() + (to < text.Length ? "…" : ""));
    }

    // (a chapter that stops two verses early in the middle of a sentence)
    static bool Cut(List<ParsedVerse> list, int chapter, int due) => Plain(list.MaxBy(v => v.Verse)!).TrimEnd() is { Length: > 0 } t && t[^1] is ',' or '،' or '-' or '，' or '、';

    /// <summary>The number of a verse in the text of the one before it, with some text around; null when it is not there.</summary>
    static string? StandsIn(string text, int n)
    {
        foreach (Match m in Regex.Matches(text, $@"(?<![\p{{N}}.,:])(?<!\p{{N}} ){n}(?![\p{{N}}%.,:]\p{{N}}|\p{{N}})"))
            // between two sentences, or right in front of a word
            if (m.Index > 8 && m.Index + m.Length < text.Length - 4 && (char.IsLetter(text[m.Index + m.Length]) || text[..m.Index].TrimEnd() is { Length: > 0 } b && b[^1] is '.' or '!' or '?' or '”' or '“' or '»' or ';' or '।' or '؟' or '。' or '።'))
                return "…" + text[Math.Max(0, m.Index - 25)..Math.Min(text.Length, m.Index + 40)].Trim() + "…";
        return null;
    }

    static bool HasWord(string text) { foreach (var c in text) if (char.IsLetter(c) || char.IsSurrogate(c)) return true; return false; }

    /// <summary>Where a character stands that belongs in no text, or the letters that a wrongly decoded one leaves ("Ã¤", "â€œ", "ï¿½"); -1 = nowhere.</summary>
    static int OddAt(string t)
    {
        for (var i = 0; i < t.Length; i++)
        {
            var c = t[i];
            if (c < '\u0080') { if (c < ' ') return i; continue; }
            if (c is '\uFFFD' or >= '\u0080' and <= '\u009F' or >= '\uE000' and <= '\uF8FF' or '□' or '▯' or '\uFFFC') return i;
            if (c is 'Ã' or 'Â' or 'â' or 'ï' or 'Ð' or 'Ñ' or 'Î' or 'Ï' or 'Ø' or 'Ù' or 'à' or 'ã' && i + 1 < t.Length)
            {
                var n = t[i + 1];
                if (c is 'Ã' or 'Â' && n is >= '\u00A0' and <= '\u00BF' && n is not ('»' or '\u00A0' or '¡' or '¿')) return i;
                if (c == 'â' && n is '€' or '„' || c == 'ï' && n == '¿') return i;
                if (c is 'Ð' or 'Ñ' or 'Î' or 'Ï' or 'Ø' or 'Ù' && n is >= '\u00A1' and <= '\u00BF' && n is not ('»' or '«' or '·')) return i;
                if (c is 'à' or 'ã' && i + 2 < t.Length && n is '¤' or '¥' or '¦' or '§' or '¨' or '©' or '¬' or '®' or '¯' or '°' or '±' or '²' or '³' or '¸' or '¹') return i;
            }
        }
        return -1;
    }

    /// <summary>The script nearly the whole text is written in; null when it is a mixture (an interlinear Bible).</summary>
    static string? Scripts(IReadOnlyList<ParsedVerse> verses)
    {
        var count = new Dictionary<string, int>();
        for (var i = 0; i < verses.Count; i += Math.Max(1, verses.Count / 400))
            foreach (var c in Plain(verses[i])) if (Script(c) is { } s) count[s] = count.GetValueOrDefault(s) + 1;
        if (count.Count == 0) return null;
        var top = count.MaxBy(c => c.Value);
        return top.Value > count.Values.Sum() * 0.9 ? top.Key : null;
    }

    static string? Script(char c) => c switch
    {
        >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '\u00C0' and <= '\u024F' and not ('×' or '÷') => "Latin",
        >= '\u0370' and <= '\u03FF' or >= '\u1F00' and <= '\u1FFF' => "Greek",
        >= '\u0400' and <= '\u052F' => "Cyrillic",
        >= '\u05D0' and <= '\u05EA' => "Hebrew",
        >= '\u0620' and <= '\u064A' or >= '\u0671' and <= '\u06D3' => "Arabic",
        >= '\u0900' and <= '\u0DFF' => "Indic" + (c - 0x0900) / 0x80,
        _ => null,
    };

    /// <summary>Two scripts inside one word where the text has one ("Вoг" with a Latin o). Some languages borrow a letter: then it is everywhere, and the check counts those apart.</summary>
    static int MixedAt(string t, string main)
    {
        for (var i = 1; i < t.Length; i++)
        {
            if (Script(t[i]) is not { } b || Script(t[i - 1]) is not { } a || a == b || a != main && b != main) continue;
            return i;
        }
        return -1;
    }

    static int CodeAt(string t)
    {
        if (t.AsSpan().IndexOfAny("\\<{&[") < 0 && t.IndexOf('H') < 0 && t.IndexOf('G') < 0) return -1;
        var m = Code().Match(t);
        return m.Success ? m.Index : -1;
    }

    // Strong's numbers, tags, entities, USFM and RTF codes; words in angle brackets are text of some translations
    [GeneratedRegex(@"\b[GH]\d{3,5}\b|\{[GH(]?\d{2,5}\)?\}|</?(?:[a-z]{1,3}|span|font|div|note|verse|strong|em|sup|sub)(?:\s[^<>]*=[^<>]*)?/?>|&(?:[a-z]{2,8}|#x?[0-9a-fA-F]{2,6});|\\(?:[a-z]{1,4}\d{0,3}\*?)(?=\s|\\|$)|\{\\")] private static partial Regex Code();
}
