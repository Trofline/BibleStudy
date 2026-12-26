using System.Text;
using System.Text.RegularExpressions;

namespace BibleStudy.Core.Import;

/// <summary>
/// Bibles as running text: plain text files, Markdown, and every document or web page that was turned into lines before (headings as "#" lines, raised verse numbers as
/// &lt;sup&gt;). Books and chapters are told by their headings in any language, verses by their numbers; a number counts only when it fits the count.
/// </summary>
public static partial class BibleImporters
{
    enum LineStyle { Plain, Rich, Markdown }

    static void ReadPlain(string text, string name, Collector c, Header head, string? language)
    {
        text = MarkedSign().Replace(text, "").Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = text.Split('\n');
        var books = new BookResolver(language, lines.Take(200_000).Select(l => FullPlace().Match(l)).Where(m => m.Success).Select(m => m.Groups["b"].Value));
        if (ReadCsv(text, c, books, name.EndsWith(".tsv", StringComparison.OrdinalIgnoreCase) ? '\t' : null) && c.Count >= 3) return;
        // "1001001 In the beginning …"
        if (lines.Count(l => NumberedPlace().IsMatch(l)) > Math.Max(5, lines.Length / 2))
        {
            ReadRows(lines.Select(l => NumberedPlace().Match(l)).Where(m => m.Success).Select(m => new string?[] { m.Groups[1].Value, m.Groups[2].Value }), new Columns(-1, -1, -1, 1, -1, 0), c, books.Find);
            return;
        }
        ReadLines(c, lines, language, LineStyle.Plain);
    }

    static void ReadLines(Collector c, IEnumerable<string> source, string? language, LineStyle style)
    {
        var lines = source.Select(l => l.Trim().TrimStart('\uFEFF')).ToList();
        var places = new Match?[lines.Count];
        for (var i = 0; i < lines.Count; i++) if (lines[i].Length > 4 && FullPlace().Match(lines[i]) is { Success: true } m && Num(m.Groups["v"].Value) is > 0 and <= 176 && Num(m.Groups["c"].Value) is > 0 and <= 151 && (m.Groups["b"].Value.Any(TextRepair.IsLetter) || m.Groups["b"].Value.StartsWith("??", StringComparison.Ordinal))) places[i] = m;
        var books = new BookResolver(language, lines.Where(l => l.Length is > 2 and < 60).Take(60_000).Select(l => l.TrimStart('#', ' ')).Concat(places.Where(p => p is not null).Take(60_000).Select(p => p!.Groups["b"].Value)));
        var known = places.Count(p => p is not null && books.Find(p.Groups["b"].Value) is not null);
        var filled = lines.Count(l => l.Length > 0);
        var byPlace = known >= 10 && known >= filled * 0.15;   // each verse has its whole place in front
        // names no one knows count as books only when they come again and again
        var strangers = byPlace ? places.Where(p => p is not null && books.Find(p.Groups["b"].Value) is null).GroupBy(p => p!.Groups["b"].Value).Where(g => g.Count() >= 5 && g.Any(p => Num(p!.Groups["c"].Value) == 1 && Num(p.Groups["v"].Value) == 1)).Select(g => g.Key).ToHashSet() : [];
        // "Gen 1:1 - In the beginning": a dash behind every place is no part of the text
        var dashed = places.Count(p => p is not null && Dash().IsMatch(p.Groups["t"].Value)) > Math.Max(5, known * 0.8);
        var words = ChapterWords(lines, books);
        // several verses with plain numbers in one paragraph: only believed when the whole text is written so
        var running = 0; var numbered = 0; var behindDash = 0;
        foreach (var l in lines) if (MdVerseLine().Match(l) is { Success: true } vm) { numbered++; if (vm.Groups["d"].Success) behindDash++; if (CountsOn(l, Num(vm.Groups["v"].Value))) running++; }
        var split = running >= 3 && running >= numbered * 0.1;
        var perLine = !split && numbered > 20 && numbered > filled * 0.75;   // each line is a verse: its number may leave out as many as it likes
        var dashedVerse = behindDash > numbered * 0.8;   // "1 – In the beginning"; else the dash is one of the text (it opens a speech in many languages)

        string? book = null; var seen = new HashSet<string>(); var had = new HashSet<int>(); (string?, int) hadIn = default; int chapter = 0, last = 0; var blank = true;
        var pending = new List<string>();
        var bare = false; var byName = false; (string?, int) headed = default;   // the chapters have headings like "Genesis 3"
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Length == 0) { blank = true; continue; }
            if (style == LineStyle.Markdown && (line.StartsWith("---", StringComparison.Ordinal) || line.StartsWith("```", StringComparison.Ordinal))) continue;
            var wasBlank = blank; blank = false;
            if (line[0] == '#' && line.TrimStart('#') is { Length: > 0 } title) { if (!Heading(Clean(title), true, i) && book is not null && chapter > 0) pending.Add(Clean(title)); continue; }
            if (style == LineStyle.Markdown) line = line.TrimStart('>', ' ');
            // "[Numeri 3:50]" stands on a line of its own: the next one is its text, whatever stands in it
            if (chapter > 0 && last == 0) headed = (book, chapter);
            if (bare && places[i] is { } odd && books.Find(odd.Groups["b"].Value) is { } oddBook && (oddBook != book || Num(odd.Groups["v"].Value) != last + 1) && odd.Groups["t"].Value is not ("]" or ")")) places[i] = null;
            bare = false;
            if (places[i] is { } place && (byPlace || books.FindTitle(place.Groups["b"].Value) is not null))
            {
                var named = books.Find(place.Groups["b"].Value);
                if (named is null && strangers.Contains(place.Groups["b"].Value)) named = Collector.Unknown(place.Groups["b"].Value);
                if (named is not null)
                {
                    book = named; chapter = Num(place.Groups["c"].Value); last = Num(place.Groups["v"].Value);
                    bare = place.Groups["t"].Value is "]" or ")";
                    Put(place.Groups["t"].Value is "]" or ")" ? "" : dashed ? Dash().Replace(TextOf(line, place), "") : TextOf(line, place), EndOf(place), byPlace);
                    continue;
                }
            }
            // "3:16 Denn also …" after a heading with the book (verses copied from Logos and other programs without the book name)
            var cv = MdChapterVerseLine().Match(line);
            if (cv.Success && book is not null && !byPlace && Num(cv.Groups["v"].Value) is > 0 and <= 176)
            {
                Places(line);
                continue;
            }
            if (!byPlace && line.Length <= 90 && line.IndexOf('<') < 0 && Heading(Clean(line), false, i)) continue;
            // marked verse numbers (<sup>1</sup>, **1**, ^1^): a paragraph may hold several verses
            if (style != LineStyle.Plain)
            {
                var marks = MdVerseMark().Matches(line).Where(m => style == LineStyle.Markdown || m.Value[0] == '<').ToList();
                static string Said(Match m) => m.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value;
                // a paragraph of a Logos export that begins a chapter: "3 Und die Schlange … <sup>2</sup> …"
                if (marks.Count > 0 && book is not null && marks[0].Index > 0 && LogosChapterStart(line, chapter, VerseNumbers(Said(marks[0])).From) is { } started)
                {
                    if (chapter == 0) { chapter = 1; last = 0; }
                    line = started;
                    marks = [.. MdVerseMark().Matches(line).Cast<Match>()];
                }
                if (marks.Count > 0 && book is not null && chapter > 0)
                {
                    var from = 0; var end = 0; var text = new StringBuilder();
                    foreach (Match m in marks)
                    {
                        var (n, to) = VerseNumbers(Said(m));
                        text.Append(line, from, m.Index - from); from = m.Index + m.Length;
                        // a raised number that goes back in the count belongs to a note, not to a verse
                        // (a few Bibles print verses in another order: a number that was not there yet is one)
                        if (n == 0 || last > 0 && n <= last && n != 1 && Seen(n, true) || n == 1 && last == 1 || n > last + 3 && last > 0 && marks.Any(x => x.Index > m.Index && VerseNumbers(Said(x)).From == last + 1) && !Moved(n, i, m.Index)) { if (text.Length > 0) text.Append(Anchor); c.Log.Add(ImportLog.Kind.CodesRemoved); continue; }
                        if (Clean(text.ToString()) is { Length: > 0 } before && last > 0) Put(before, end);
                        text.Clear();
                        Next(n); end = to;
                    }
                    text.Append(line, from, line.Length - from);
                    if (last > 0) Put(Clean(text.ToString()), end);
                    continue;
                }
                if (style == LineStyle.Markdown) line = Clean(MdVerseMark().Replace(line, m => " " + Said(m) + " "));
                else line = MdVerseMark().Replace(line, m => " " + Said(m) + " ").Trim();
                if (line.Length == 0) continue;
            }
            // a line that starts with a number is a new verse only when the number fits the count ("12 Stämme …" inside a verse is text)
            var vm = MdVerseLine().Match(line);
            if (vm.Success && book is not null && !byPlace && Num(vm.Groups["v"].Value) is var number && number > 0 && (chapter > 0 || number == 1) && (last == 0 || number == 1 && last > 1 || number > last && (perLine && number <= 176 || number <= last + 3 || number <= last + 20 && StartOfNext(i) == number + 1) || number < last && !Seen(number, true) && (StartOfNext(i) == number + 1 || number == last - 1)))
            {
                if (chapter == 0) chapter = 1;
                var t = vm.Groups["d"].Success && !dashedVerse ? vm.Groups["d"].Value + vm.Groups["t"].Value : TextOf(line, vm); Next(number);
                var end = EndOf(vm);
                while (split && NextNumber(t, last, StartOfNext(i)) is { } at) { Put(t[..at.Start], end); end = 0; Next(at.Number); t = t[at.End..]; }
                Put(t, end);
            }
            else if (book is not null && chapter > 0 && last > 0)
            {
                // a verse that continues in the next line; after an empty line it is something between the verses
                if (byPlace && wasBlank) { if (line.Any(TextRepair.IsLetter)) c.Log.Add(ImportLog.Kind.TextOutside, line, book, chapter, last); continue; }
                while (split && NextNumber(line, last, StartOfNext(i)) is { } at) { Put(line[..at.Start]); Next(at.Number); line = line[at.End..]; }
                Put(line);
            }
        }

        // Isaiah 38 with its verses 21 and 22 behind verse 6: the chapter has that many verses, and the number does not come again where it belongs
        bool Moved(int n, int at, int behind)
        {
            if (n > BookShape.MostVerses(book!, chapter)) return false;
            for (var k = at; k < Math.Min(lines.Count, at + 400); k++)
            {
                if (k > at && lines[k].StartsWith('#') && (ChapterOf(lines[k].TrimStart('#', ' ', ChapterMark)) > 0 || MdBookChapter().IsMatch(lines[k]))) break;
                foreach (Match x in MdVerseMark().Matches(lines[k])) if ((k > at || x.Index > behind) && VerseNumbers(x.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value).From == n) return false;
            }
            return true;
        }

        int NextAt(int i) { for (var k = i + 1; k < Math.Min(lines.Count, i + 4); k++) if (lines[k].Length > 0) return k; return 0; }

        string? LineBefore(int i) { for (var k = i - 1; k >= Math.Max(0, i - 3); k--) if (lines[k].Length > 0) return lines[k].Trim('#', ' ', '*'); return null; }

        string? NextLine(int i) { for (var k = i + 1; k < Math.Min(lines.Count, i + 4); k++) if (lines[k].Length > 0) return lines[k]; return null; }

        int StartOfNext(int i)
        {
            for (var k = i + 1; k < Math.Min(lines.Count, i + 4); k++) if (lines[k].Length > 0) return MdVerseLine().Match(lines[k]) is { Success: true } m ? Num(m.Groups["v"].Value) : 0;
            return 0;
        }

        // verse 1 after higher verses without a heading in between: the next chapter has begun
        // (a few Bibles put verses in another order, "3 4 1 2": verse 1 of a chapter that has a heading and no verse 1 yet is its own)
        void Next(int n) { if (n == 1 && last > 1 && (headed != (book, chapter) || Seen(1, true))) chapter++; last = n; Seen(n); }

        bool Seen(int n, bool only = false) { if (hadIn != (book, chapter)) { hadIn = (book, chapter); had.Clear(); } return only ? had.Contains(n) : !had.Add(n); }

        void Put(string text, int end = 0, bool row = false)
        {
            if (book is null) return;
            foreach (var h in pending) c.Heading(book, chapter, last, h);
            pending.Clear();
            if (text.Contains(PdfBibleLayout.NoteOpen))
                text = InlineNote().Replace(text, m =>
                {
                    if (!m.Groups[1].Value.Any(ch => TextRepair.IsLetter(ch) || char.IsDigit(ch))) return Anchor.ToString();
                    var letter = c.NextLetter(); c.Note(book, chapter, last, letter, m.Groups[1].Value);
                    return PdfBibleLayout.NoteOpen + letter + PdfBibleLayout.NoteClose;
                });
            if (row && end > last || end > last) c.Add(book, chapter, last, text, row, end); else c.Add(book, chapter, last, text, row);
        }

        // "1:1 In the beginning … 1:2 And the earth …": places without the book, several in one paragraph
        void Places(string line)
        {
            var from = 0; var started = false;
            foreach (Match m in ChapterVerse().Matches(line))
            {
                int ch = Num(m.Groups[1].Value), v = Num(m.Groups[2].Value);
                if (started && !(ch == chapter && v == last + 1 || ch == chapter + 1 && v == 1)) continue;
                if (!started && m.Index > 0) break;
                if (started) Put(line[from..m.Index].Trim());
                chapter = ch; last = v; from = m.Index + m.Length; started = true;
            }
            Put(line[from..].Trim());
        }

        // a heading that names a book, a book with a chapter, or a chapter; false when it is something else
        bool Heading(string text, bool sure, int at)
        {
            text = text.Trim().Trim('*', '_', '=', '-', '~', ' ').TrimEnd(':').Trim();
            if (text.Length is 0 or > 120 || !sure && text.Any(ch => ch is >= '\uE000' and <= '\uE00F')) return false;
            // the file itself says that this is the number of a chapter: nothing has to be guessed, also where only parts of a book are there
            if (text[0] == ChapterMark)
            {
                text = text.TrimStart(ChapterMark, ' ');
                if (text.Length == 0) return true;
                if (text.Length is > 4 and < 8 && text[3] == ' ' && BookData.IsBook(text[..3]) && Num(text[4..]) is > 0 and var page) { book = text[..3]; seen.Add(book); chapter = page; last = 0; byName = false; pending.Clear(); return true; }
                if (book is not null && ChapterOf(text) is var told && told > chapter && chapter > 0) { chapter = told; last = 0; byName = false; pending.Clear(); return true; }
            }
            // (a heading between the number of the chapter and its first verse is one of the text: "A Prayer of Moses", "A Song of loves")
            // "## 1" is a chapter, not the first book (book numbers are only for other formats)
            if (ChapterOf(text) is var n and > 0 && (sure ? chapter == 0 || !(last == 0 && n != 1 && n != chapter && n != chapter + 1) && (last < 2 || FirstNumber(at) is not { } on || on <= last) && (text.Any(TextRepair.IsLetter) || n == chapter + 1) || last > 0 && (FirstNumber(at) is not { } f || f == 1 || f <= last)
                // "Day 2" inside the first chapter of Genesis: the verses count on
                : text.Any(TextRepair.IsLetter) ? MdChapter().IsMatch(text) || StartsBook(at) : BareChapter(n, at)))
            {
                if (book is null && !text.Any(TextRepair.IsLetter)) return true;
                chapter = n; last = 0; pending.Clear();
                return true;
            }
            if (!text.Any(TextRepair.IsLetter)) return sure;
            // the next verse, though the name of a book may be in it ("18 … and he begat Enoch")
            var isVerse = !sure && chapter > 0 && MdVerseLine().Match(text) is { Success: true } next && Num(next.Groups["v"].Value) == last + 1;
            // "John 2" after "John 1" is a chapter of John, not another name of his second letter
            var bc = MdBookChapter().Match(text);
            var withChapter = bc.Success ? books.FindTitle(bc.Groups["b"].Value) ?? (books.Find(bc.Groups["b"].Value) is { } loose && (loose == book || Num(bc.Groups["c"].Value) == 1 && !seen.Contains(loose)) ? loose : null) : null;
            // or the chapter has begun already ("The letter to Ephesus" in chapter 2 of the Revelation)
            var goesOn = withChapter is not null && withChapter == book && Num(bc.Groups["c"].Value) > chapter || book is not null && last == 0 && (chapter > 1 || chapter == 1 && Array.IndexOf(OneChapter, book) < 0);
            // the page of chapter 1 has the name of the book on it once more
            if (!isVerse && book is not null && withChapter != book && chapter == 1 && last == 0 && pending.Count == 0 && (books.FindTitle(text) ?? books.Find(text)) == book) { c.Title(book!, text); return true; }
            var before = !goesOn && text.Length <= 110 && NextLine(at)?.TrimStart('#', ' ') is { } following && following.Length <= text.Length + 4 && following.StartsWith(text, StringComparison.Ordinal) && MdBookChapter().Match(following) is { Success: true } first && first.Groups["b"].Value == text && (Num(first.Groups["c"].Value) == 1 || (books.FindTitle(text) ?? books.Find(text)) is { } begins && !seen.Contains(begins));
            if (before) { book = books.FindTitle(text) ?? ((books.Find(text) ?? LongTitle(text, books)) is { } near && !seen.Contains(near) ? near : null) ?? Collector.Unknown(text); seen.Add(book); c.Title(book, text); chapter = last = 0; pending.Clear(); return true; }
            // whatever the line says: behind it stand chapter 1 and verse 1, so a book begins ("Levitska", "1", "1 …")
            if (!sure && !isVerse && text.Length <= 80 && (book is null || last > 0) && (IsPartOfWord(text[^1])) | text[^1] is ')' or ']' or '»' or '”' or '"' && NextAt(at) is var one and > 0 && lines[one].Trim('*', ' ', '.') is { Length: < 24 } start && (start == "1" || ChapterOf(start) == 1) && FirstNumber(one) == 1)
            {
                book = books.FindTitle(text) ?? books.Find(text) ?? LongTitle(text, books) ?? Collector.Unknown(text); seen.Add(book);
                c.Title(book, text); chapter = last = 0; pending.Clear();
                return true;
            }
            if (bc.Success && withChapter is null && book is { Length: > 1 } && book[0] == '?' && book[1..] == bc.Groups["b"].Value) withChapter = book;
            var found = goesOn ? null : sure ? books.FindTitle(text) ?? (withChapter is null && !(book is not null && chapter > 0 && last == 0) && StartsBook(at) && (books.Find(text) ?? LongTitle(text, books)) is { } any && !seen.Contains(any) ? any : null) : text.Length <= 60 ? books.FindTitle(text) ?? (!isVerse && text.Length >= 4 && (IsPartOfWord(text[^1])) && FirstNumber(at) == 1 && StartsBook(at) && books.Find(text) is { } other && !seen.Contains(other) ? other : null) : null;
            if (!sure && !goesOn && !isVerse && found is null && text.Length > 12 && !char.IsPunctuation(text[^1])) found = LongTitle(text, books);
            if (found is not null)
            {
                if (!StartsBook(at)) return false;
                if (found != book) { book = found; seen.Add(found); chapter = 0; last = 0; if (LongTitle(text, books) is null) c.Title(found, text); }
                else if (last > 0) { chapter = 0; last = 0; }
                pending.Clear();
                // a book of one chapter has no heading for it
                if (Array.IndexOf(OneChapter, book) >= 0) chapter = 1;
                return true;
            }
            if (bc.Success && (withChapter ?? (sure ? books.Find(bc.Groups["b"].Value) : null)) is { } b2)
            {
                var ch = Num(bc.Groups["c"].Value);
                if (!sure && !(b2 == book && (ch == chapter + 1 || byName && ch > chapter) || ch == 1 || StartsBook(at) || LineBefore(at) == bc.Groups["b"].Value)) return false;
                // "HE 5" over verse 33 of Psalm 119 is the fifth letter, not Hebrews
                if (sure && b2 != book && ch != 1 && last > 1 && bc.Groups["b"].Value.Length <= 4 && !StartsBook(at) && LineBefore(at) != bc.Groups["b"].Value) return false;
                if (b2 != book) c.Title(b2, bc.Groups["b"].Value);
                book = b2; seen.Add(b2); chapter = ch; last = 0; byName = true; pending.Clear();
                return true;
            }
            return false;
        }

        int ChapterOf(string text)
        {
            if (MdChapter().Match(text) is { Success: true } m) return Num(m.Groups["c"].Value);
            if (WordNumber().Match(text) is { Success: true } w && words.Contains(w.Groups[1].Success ? w.Groups[1].Value.ToLowerInvariant() : w.Groups[4].Value.ToLowerInvariant())) return Num((w.Groups[2].Success ? w.Groups[2] : w.Groups[3]).Value);
            return HanChapter().Match(text) is { Success: true } h ? HanNumber(h.Groups[1].Value) : 0;
        }

        // a line that is only a number: the next chapter when it counts on and verse 1 (or a text without a number) follows
        bool BareChapter(int n, int at)
        {
            if (book is null) return false;
            // readings from here and there ("Matthew", "13", "24 …"): the number stands alone and the next line begins with a verse this chapter has
            if (n > chapter && n != last + 1 && n != chapter + 1 && StartOfNext(at) is > 0 and var first && first != last + 1 && first != n + 1 && first <= BookShape.MostVerses(book, n)) return true;
            if (n != chapter + 1 || last == 1 && chapter > 0) return false;
            return FirstNumber(at) is 1 or 2;
        }

        // an ordinary line that is a name of a book: only when the count of the verses begins anew after it
        bool StartsBook(int at) => last == 0 || FirstNumber(at) is not { } n || n == 1 || n <= last || n > last + 4;

        int? FirstNumber(int at)
        {
            var title = lines[at].Trim('#', ' ', '*'); int? other = null;
            for (var k = at + 1; k < Math.Min(lines.Count, at + 14); k++)
            {
                var l = lines[k];
                if (l.Length == 0) continue;
                if (l[0] == '#')
                {
                    // a heading of a section says nothing; the one of a chapter does, but "-5-" under "HE" is a letter of Psalm 119
                    if (l.Contains(ChapterMark) || l.TrimStart('#', ' ') is var head && (head.StartsWith(title, StringComparison.Ordinal) || ChapterOf(head) == 1)) return 1;
                    if (l.Any(char.IsDigit) || ChapterOf(head) > 0) other = 1;
                    continue;
                }
                if (MdVerseMark().Match(l) is { Success: true } m && (style == LineStyle.Markdown || m.Value[0] == '<')) return VerseNumbers(m.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value).From is var marked && other is not null && marked != last + 1 ? other : marked;
                if (MdVerseLine().Match(l) is { Success: true } v) return Num(v.Groups["v"].Value) is var plain && other is not null && plain != last + 1 ? other : plain;
                if (l.Length < 30 && ChapterOf(l) > 0) return 1;
            }
            return other;
        }

        string Clean(string s) => style == LineStyle.Markdown ? MdPlain(s) : style == LineStyle.Rich ? s.Replace("<sup>", "").Replace("</sup>", "").Trim() : s.Trim();
    }

    /// <summary>The last verse of a span ("4-6"); 0 when there is none, also for "4 – 3 000 talents", where the text begins with a dash and a number.</summary>
    static int EndOf(Match m) => m.Groups["e"].Success && Num(m.Groups["e"].Value) is var e && e > Num(m.Groups["v"].Value) ? e : 0;

    static string TextOf(string line, Match m) => m.Groups["e"].Success && EndOf(m) == 0 && Num(m.Groups["e"].Value) != Num(m.Groups["v"].Value) ? line[(m.Groups["v"].Index + m.Groups["v"].Length)..].Trim() : m.Groups["t"].Value;

    /// <summary>A line of Markdown without its signs; what only looks like one stays (some languages write tones and clicks with * _ or `).</summary>
    static string MdPlain(string s)
    {
        if (s.AsSpan().IndexOfAny("*_~`[<\\") < 0) return s.Trim();
        s = MdEscape().Replace(s, m => ((char)('\uE010' + m.Value[1])).ToString());
        for (var i = 0; i < 3 && s.Contains('*') && MdStars().IsMatch(s); i++) s = MdStars().Replace(s, "$2");
        s = MdInline().Replace(s, "$1$2");
        return MdEscaped().Replace(s, m => ((char)(m.Value[0] - '\uE010')).ToString()).Trim();
    }

    static readonly string[] OneChapter = ["OBA", "PHM", "2JN", "3JN", "JUD"];

    /// <summary>The words this text writes beside the number of a chapter ("Kapitel 3", "Capitolul 3", "3. fejezet"), found because they come again and again with other numbers.</summary>
    static HashSet<string> ChapterWords(List<string> lines, BookResolver books)
    {
        // the file marks its chapters itself: "Day 1", "Day 2" are headings of the text
        if (lines.Count(l => l.Contains(ChapterMark)) > 2) return [];
        var count = new Dictionary<string, HashSet<int>>();
        foreach (var l in lines)
        {
            if (l.Length > 40) continue;
            if (WordNumber().Match(l.TrimStart('#', ' ', ChapterMark)) is not { Success: true } m) continue;
            var w = (m.Groups[1].Success ? m.Groups[1] : m.Groups[4]).Value.ToLowerInvariant();
            if (!count.TryGetValue(w, out var set)) count[w] = set = [];
            set.Add(Num((m.Groups[2].Success ? m.Groups[2] : m.Groups[3]).Value));
        }
        // the name of a book comes with many numbers too ("Genesis 1", "Genesis 2")
        return [.. count.Where(x => x.Value.Count >= 3 && x.Value.Contains(1) && x.Value.Contains(2) && books.FindTitle(x.Key) is null
            // "1 Mojžíšova", "2 Mojžíšova", … are books
            && !(books.Find("1 " + x.Key) is { } one && books.Find("2 " + x.Key) is { } two && one != two)).Select(x => x.Key)];
    }

    /// <summary>True when the line goes on counting: "1 … 2 … 3 …".</summary>
    static bool CountsOn(string line, int from)
    {
        var steps = 0;
        while (steps < 2 && NextNumber(line, from) is { } at) { steps++; from = at.Number; line = line[at.End..]; }
        return steps == 2;
    }

    static (int Number, int Start, int End)? NextNumber(string text, int last, int next = 0)
    {
        var found = RunningNumber().Matches(text).Cast<Match>().Where(m => m.Index > 0).Select(m => (N: Num(m.Groups[1].Value), M: m)).ToList();
        // "his 20 brothers" in verse 19 is no verse when a better 20 comes, after the end of a sentence or at the beginning of the next line
        bool Ends(Match m) => text[..m.Index].TrimEnd() is { Length: > 0 } b && !IsPartOfWord(b[^1]) && b[^1] is not (',' or '(');
        var fits = found.Where(f => f.N == last + 1).ToList();
        if (fits.Count > 0 && (fits.FirstOrDefault(f => Ends(f.M)) is { M: not null } good ? good : next == last + 1 ? default : fits[0]) is { M: not null } at) return (at.N, at.M.Index, at.M.Index + at.M.Length);
        if (next == last + 1) return null;
        // several gaps one after the other ("9 … 12 … 15 …", verses the Bible puts together): a number behind the end of a sentence, and the count goes on after it
        for (var i = 0; i < found.Count; i++)
            if (found[i].N > last + 1 && found[i].N <= last + 6 && text[..found[i].M.Index].TrimEnd(' ', '”', '“', '"', '»', '›', '’', '‘', ')', ']', '\u00A0') is { Length: > 0 } sentence && ".!?:;…।॥։۔؟።၊။።".Contains(sentence[^1])
                && (next > found[i].N && next <= found[i].N + 4 || next == 0 && i == found.Count - 1 || found.Skip(i + 1).Any(f => f.N > found[i].N && f.N <= found[i].N + 4))) return (found[i].N, found[i].M.Index, found[i].M.Index + found[i].M.Length);
        // a verse this Bible does not have: the count goes on after it ("… 6 … 8 … 9 …")
        for (var i = 0; i < found.Count; i++)
            if (found[i].N > last + 1 && (found[i].N <= last + 4 || found[i].N <= last + 20 && (next == found[i].N + 1 && i == found.Count - 1 || found.Skip(i + 1).Any(f => f.N == found[i].N + 1) && (next == found[i].N + 2 || found.Skip(i + 2).Any(f => f.N == found[i].N + 2)))) && text[..found[i].M.Index].TrimEnd() is { Length: > 0 } before && (!IsPartOfWord(before[^1]) || i == found.Count - 1 && next == found[i].N + 1)
                && (i == found.Count - 1 || found.Skip(i + 1).Any(f => f.N == found[i].N + 1))) return (found[i].N, found[i].M.Index, found[i].M.Index + found[i].M.Length);
        return null;
    }

    static bool IsPartOfWord(char c) => char.IsLetterOrDigit(c) || char.IsSurrogate(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark;

    static int HanNumber(string s)
    {
        if (s.All(char.IsDigit)) return Num(s);
        int total = 0, digit = 0;
        foreach (var ch in s)
        {
            var d = "〇一二三四五六七八九".IndexOf(ch);
            if (ch == '零') continue;
            if (d >= 0) { digit = s.Length > 1 && !s.Contains('十') && !s.Contains('百') ? digit * 10 + d : d; continue; }
            if (ch == '十') { total += (digit == 0 ? 1 : digit) * 10; digit = 0; }
            else if (ch == '百') { total += (digit == 0 ? 1 : digit) * 100; digit = 0; }
            else return 0;
        }
        return total + digit;
    }

    /// <summary>The full titles of printed Bibles: "Das erste Buch Mose (Genesis)", "The Epistle of Paul the Apostle to the Romans", "Der zweite Brief des Petrus".</summary>
    static string? LongTitle(string title, BookResolver books)
    {
        if (title.Length > 120) return null;
        var inside = InBrackets().Match(title);
        if (inside.Success) { if (books.FindTitle(inside.Groups[1].Value) is { } a) return a; if (books.FindTitle(InBrackets().Replace(title, "")) is { } b) return b; }
        var words = title.ToLowerInvariant().Split([' ', ',', ':', '.', ';', '-', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        if (!words.Any(TitleWords.Contains)) return null;
        var n = 0;
        foreach (var w in words) for (var i = 0; i < Ordinals.Length; i++) if (n == 0 && Ordinals[i].Contains(w)) n = i + 1;
        var gospel = words.Any(w => w is "evangelium" or "gospel" or "evangelio" or "évangile" or "evangelho" or "vangelo");
        var letter = words.Any(w => w.StartsWith("brief", StringComparison.Ordinal) || w is "epistle" or "letter" or "epistola" or "epístola" or "épître" or "carta" or "lettera");
        foreach (var w in words)
        {
            if (w.Length < 3 || TitleWords.Contains(w)) continue;
            if (w is "mose" or "moses" or "moisés" or "moïse" && n is >= 1 and <= 5) return BookData.UsfmIds[n - 1];
            if (w is "johannes" or "john" or "juan" or "jean" or "joão" or "giovanni") { if (gospel) return "JHN"; if (letter) return n switch { 2 => "2JN", 3 => "3JN", _ => "1JN" }; if (words.Any(x => x.StartsWith("offenbarung", StringComparison.Ordinal) || x is "revelation" or "apocalypse")) return "REV"; continue; }
            if (w is "paulus" or "paul" or "apostel" or "apostle" or "apostels" or "könig" or "salomo" or "salomos" or "solomon" && words.Length > 3) continue;
            var numbered = n > 0 ? books.FindTitle($"{n} {w}") ?? books.FindTitle($"{n}. {w}") : null;
            if (numbered is not null) return numbered;
            if (books.FindTitle(w) is { } plain && (n == 0 || !char.IsDigit(plain[0]))) return plain;
        }
        return null;
    }

    static readonly HashSet<string> TitleWords = [.. "book buch bücher evangelium gospel epistle epistles brief letter prophet prophecy prophets apostel acts offenbarung revelation libro livre livro evangelio évangile evangelho vangelo epístola epistola épître carta lettera klagelieder sprüche prediger the das der die nach according saint st called genannt general des an to of".Split(' ')];
    static readonly HashSet<string>[] Ordinals =
    [
        [.. "first 1st erste erster erstes i primer primero primera premier première primo prima primeiro primeira 1".Split(' ')], [.. "second 2nd zweite zweiter zweites ii segundo segunda deuxième secondo seconda 2".Split(' ')],
        [.. "third 3rd dritte dritter drittes iii tercer tercero tercera troisième terzo terza terceiro terceira 3".Split(' ')], [.. "fourth 4th vierte viertes iv cuarto quatrième quarto 4".Split(' ')], [.. "fifth 5th fünfte fünftes v quinto cinquième 5".Split(' ')],
    ];

    [GeneratedRegex(@"[\uE000-\uE00F]")] private static partial Regex MarkedSign();
    [GeneratedRegex(@"\\[!-/:-@\[-`{-~]")] private static partial Regex MdEscape();
    [GeneratedRegex(@"[\uE031-\uE08E]")] private static partial Regex MdEscaped();
    [GeneratedRegex(@"(\*{1,3})(?=[^\s*])([^*]*(?:\*{1,2}[^*]+\*{1,2}[^*]*)?(?<=[^\s*]))\1(?!\*)")] private static partial Regex MdStars();
    [GeneratedRegex(@"^[-–—]\s+")] private static partial Regex Dash();
    [GeneratedRegex(@"\uE000([^\uE000\uE001]*)\uE001")] private static partial Regex InlineNote();
    [GeneratedRegex(@"^\s*(\d{7,8})[\s,;|:]+(\S.*)$")] private static partial Regex NumberedPlace();
    [GeneratedRegex(@"^[\[(""']?(?<b>(?=.{0,30}[^\W\d_]|.{0,30}\p{Cs}|\?\?).{1,110}?)[\s._]*(?<!\d)(?<c>\d{1,3})\s?[:.,：．፥]\s?(?<v>\d{1,3})(?:\s?[-–]\s?(?<e>\d{1,3}))?(?!\d|:\d)(?:[a-z](?!\p{L}))?(?:\s*\[\d{1,3}\])?[\])""']?[\s;|:]*(?<t>\S.*)$")] private static partial Regex FullPlace();
    [GeneratedRegex(@"(?<!\S)(\d{1,3})[:,](\d{1,3})(?!\d)[.:]?\s+")] private static partial Regex ChapterVerse();
    [GeneratedRegex(@"(?<=[\s\p{P}])(?<!\d[:.,\-\u2011–])(\d{1,3})(?:[.)]\s|\s+|(?=[^\d\s.,:;)%\-–]))")] private static partial Regex RunningNumber();
    [GeneratedRegex(@"^(?:([^\W\d_][\p{L}\p{M}]{0,19})\.?\s*(\d{1,3})\.?|(\d{1,3})\s*[.\-]?\s*([^\W\d_][\p{L}\p{M}]{0,19}))$")] private static partial Regex WordNumber();
    [GeneratedRegex(@"^第\s*([〇零一二三四五六七八九十百]{1,6}|\d{1,3})\s*[章篇編]$")] private static partial Regex HanChapter();
    [GeneratedRegex(@"\(([^()]{2,40})\)")] private static partial Regex InBrackets();
}
