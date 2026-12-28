using System.Text.RegularExpressions;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Providers;

/// <summary>
/// Words of Jesus for a translation that does not mark them, estimated from the KJV (which does): a verse the KJV prints all in red is red
/// here too; in a verse that is only partly red the words inside quotation marks are taken, and without quotation marks the same share
/// of the verse, moved to the nearest punctuation mark ("sprach:", "…, sagte er."). It is an estimate and can be off at the edges.
/// A translation whose own marks break off in the middle of a sentence (the BSB of the web source) is completed the same way: the KJV says which
/// verses Jesus speaks in, the own marks and the quotation marks say which part of the verse is his (see <see cref="Complete"/>).
/// </summary>
public static partial class JesusTransfer
{
    /// <summary>The translation the red letters are taken from.</summary>
    public const string ReferenceId = "eng_kjv";

    /// <summary>Books in which the KJV prints words of Jesus in red (the Gospels, Acts 1, 9, 20, 22, 26, 1 Cor 11, 2 Cor 12, Revelation).</summary>
    static readonly HashSet<string> Books = ["MAT", "MRK", "LUK", "JHN", "ACT", "1CO", "2CO", "REV"];

    /// <summary>True when the chapter could get words of Jesus from the reference: a book that has them and a chapter that marks none itself or only fragments.</summary>
    public static bool Wanted(Chapter chapter) =>
        Books.Contains(chapter.BookId) && !string.Equals(chapter.TranslationId, ReferenceId, StringComparison.OrdinalIgnoreCase)
        && (!chapter.Verses.Any(v => v.Segments.Any(s => s.WordsOfJesus)) || Broken(chapter));

    /// <summary>True when a red part of the chapter ends between two words or right after its opening quotation mark, where no speech does: "He cuts off every branch in Me, and every | branch".</summary>
    /// <remarks>Only with quotation marks “ ”: without them the words after a speech can simply be "he said", as in languages that put the verb last.</remarks>
    static bool Broken(Chapter chapter) => chapter.Verses.Any(v => v.Segments.Any(s => s.Text.Contains('“'))) && chapter.Verses.Any(v =>
    {
        var (text, red) = Letters(v);
        for (var i = 1; i < text.Length; i++)
        {
            if (red[i] == red[i - 1]) continue;
            int a = i - 1, b = i;
            while (a > 0 && char.IsWhiteSpace(text[a])) a--;
            while (b < text.Length - 1 && char.IsWhiteSpace(text[b])) b++;
            if (red[i - 1] && (char.IsLetter(text[a]) || text[a] == '“') && char.IsLetter(text[b])) return true;   // only the end: "he said Follow me" may begin without a mark
        }
        return false;
    });

    /// <summary>The text of a verse without its footnote markers and for each character whether it is marked as words of Jesus.</summary>
    static (string Text, bool[] Red) Letters(Verse v)
    {
        var parts = v.Segments.Where(s => s.NoteId is null).ToList();
        return (string.Concat(parts.Select(s => s.Text)), parts.SelectMany(s => Enumerable.Repeat(s.WordsOfJesus, s.Text.Length)).ToArray());
    }

    /// <summary>The chapter with the words of Jesus of <paramref name="reference"/> (the same chapter in the KJV) carried over verse by verse.</summary>
    public static Chapter Apply(Chapter target, Chapter reference)
    {
        var refs = reference.Verses.GroupBy(v => v.Number).ToDictionary(g => g.Key, g => g.First());
        var changed = false;
        var own = target.Verses.Any(v => v.Segments.Any(s => s.WordsOfJesus));
        var speeches = own ? Speeches(target.Verses) : [];
        var verses = target.Verses.Select((v, i) =>
        {
            if (!refs.TryGetValue(v.Number, out var r)) return v;
            var nv = own ? Complete(v, r, speeches[i]) : Transfer(v, r);
            changed |= !ReferenceEquals(nv, v);
            return nv;
        }).ToList();
        return changed ? target with { Verses = verses } : target;
    }

    /// <summary>
    /// One verse of a translation that marks the words of Jesus only in fragments. A verse the KJV prints without red keeps what it has; one that is
    /// all red there is red here too, but for a narrator's words between the quotation marks; in a partly red one each speech that has a red
    /// fragment is red as a whole. <paramref name="speeches"/> are the parts of the verse inside quotation marks (see <see cref="Speeches"/>).
    /// </summary>
    static Verse Complete(Verse target, Verse reference, List<Speech> speeches)
    {
        var refRed = RedWords(reference);
        if (!refRed.Contains(true)) return target;
        var (text, red) = Letters(target);
        if (text.Length == 0) return target;
        var whole = !refRed.Contains(false);

        List<(int Start, int End)> ranges;
        if (whole) ranges = speeches.Count > 0 && text.Any(c => c is '“' or '”') ? speeches.Select(s => (s.Start, s.End)).ToList() : [(0, text.Length)];
        else if (red.Contains(true)) ranges = Spoken(text, red, speeches, (double)refRed.Count(r => r) / refRed.Count);
        else if (speeches.Count > 0) return Transfer(target, reference);
        else return target;   // the KJV has words here that this translation leaves out (Luke 9:55)

        // what is marked outside of quotation marks stays marked
        for (var i = 0; i < red.Length; i++)
            if (red[i] && !speeches.Any(s => i >= s.Start - 1 && i <= s.End)) ranges.Add((i, i + 1));
        return target with { Segments = Split(target.Segments, ranges) };
    }

    /// <summary>
    /// The words of Jesus in a verse with other words: the speeches with a red fragment. When that is far more than the red share of the KJV
    /// (<paramref name="share"/>), only the red quotations inside them (Paul tells what he heard, Acts 22:7); when it is far less, also the speeches
    /// without a fragment (“Were not all ten cleansed?” Jesus asked. “Where then are the other nine?”). Both only if it comes closer to that share.
    /// </summary>
    static List<(int Start, int End)> Spoken(string text, bool[] red, List<Speech> speeches, double share)
    {
        // the opening mark counts too: sometimes nothing but it is red
        bool Marked(int from, int to) => Enumerable.Range(Math.Max(0, from - 1), to - Math.Max(0, from - 1)).Any(i => red[i]);
        var words = Word().Matches(text).Select(m => m.Index).ToList();
        double Off(List<(int Start, int End)> ranges) => words.Count == 0 ? 0 : (double)words.Count(w => ranges.Any(r => w >= r.Start && w < r.End)) / words.Count - share;

        var spoken = speeches.Where(s => Marked(s.Start, s.End)).ToList();
        var result = spoken.Select(s => (s.Start, s.End)).ToList();
        var other = Off(result) switch
        {
            > FarOff => spoken.SelectMany(s => s.Inner).Where(q => Marked(q.Start, q.End)).ToList(),
            < -FarOff => speeches.Select(s => (s.Start, s.End)).ToList(),
            _ => result,
        };
        return other.Count > 0 && Math.Abs(Off(other)) < Math.Abs(Off(result)) ? other : result;
    }

    const double FarOff = 0.2;

    /// <summary>The part of one verse that lies inside “ ”, and the quotations ‘ ’ inside that part.</summary>
    record Speech(int Start, int End, List<(int Start, int End)> Inner);

    /// <summary>The speeches of each verse of a chapter. A speech that is not closed goes on in the next verse; one that opens each paragraph anew with “ stays the same one.</summary>
    static List<List<Speech>> Speeches(IReadOnlyList<Verse> verses)
    {
        var result = new List<List<Speech>>();
        bool open = false, innerOpen = false;
        foreach (var verse in verses)
        {
            var (text, _) = Letters(verse);
            var list = new List<Speech>();
            var inner = new List<(int, int)>();
            int start = 0, innerStart = 0;
            void CloseInner(int at) { if (innerOpen && at > innerStart) inner.Add((innerStart, at)); }
            void Close(int at) { CloseInner(at); if (at > start) list.Add(new Speech(start, at, inner)); inner = []; }
            for (var i = 0; i < text.Length; i++)
                switch (text[i])
                {
                    case '“' when !open: open = true; innerOpen = false; start = i + 1; break;
                    case '”' when open: Close(i); open = innerOpen = false; break;
                    case '‘' when open: CloseInner(i); innerOpen = true; innerStart = i + 1; break;
                    case '’' when innerOpen && !(i + 1 < text.Length && char.IsLetter(text[i + 1])): CloseInner(i); innerOpen = false; break;   // not the one in "don’t"
                }
            if (open) Close(text.Length);
            result.Add(list);
        }
        return result;
    }

    /// <summary>The words of a verse, each with "is it red?".</summary>
    static List<bool> RedWords(Verse verse)
    {
        var red = new List<bool>();
        foreach (var s in verse.Segments.Where(s => s.NoteId is null))
            red.AddRange(Enumerable.Repeat(s.WordsOfJesus, Word().Matches(s.Text).Count));
        return red;
    }

    /// <summary>One verse: <paramref name="target"/> with red parts where <paramref name="reference"/> has them; the same object when nothing is red.</summary>
    public static Verse Transfer(Verse target, Verse reference)
    {
        var refWords = RedWords(reference);
        if (!refWords.Contains(true)) return target;

        var text = string.Concat(target.Segments.Select(s => s.NoteId is null ? s.Text : ""));
        var words = Word().Matches(text).Select(m => (Start: m.Index, End: m.Index + m.Length)).ToList();
        if (words.Count == 0) return target;

        List<(int Start, int End)> ranges;
        if (!refWords.Contains(false)) ranges = [(0, text.Length)];
        else ranges = FromQuotes(text, refWords[0], refWords[^1]) ?? Proportional(text, words, refWords);
        if (ranges.Count == 0) return target;
        return target with { Segments = Split(target.Segments, ranges) };
    }

    /// <summary>The parts of the text inside quotation marks; null when the verse has none. A lone mark closes a speech begun earlier or opens one that goes on.</summary>
    static List<(int, int)>? FromQuotes(string text, bool redAtStart, bool redAtEnd)
    {
        var marks = new List<int>();
        for (var i = 0; i < text.Length; i++) if (Quotes.Contains(text[i])) marks.Add(i);
        if (marks.Count == 0) return null;
        var ranges = new List<(int, int)>();
        var at = 0;
        if (marks.Count % 2 == 1)
        {
            if (redAtStart && !redAtEnd) { ranges.Add((0, marks[0])); at = 1; }        // „… (speech from the verse before) …“ ends here
            else if (redAtEnd) { ranges.Add((marks[^1] + 1, text.Length)); marks.RemoveAt(marks.Count - 1); }   // a speech that goes on
            else return null;
        }
        for (; at + 1 < marks.Count; at += 2) ranges.Add((marks[at] + 1, marks[at + 1]));
        return ranges.Where(r => r.Item2 > r.Item1).ToList();
    }

    const string Quotes = "„“”\"«»";

    /// <summary>The red share of the reference verse placed on the same share of the words here, with each edge moved to a punctuation mark nearby.</summary>
    static List<(int, int)> Proportional(string text, List<(int Start, int End)> words, List<bool> refWords)
    {
        var n = refWords.Count; var m = words.Count;
        var ranges = new List<(int, int)>();
        for (var i = 0; i < n;)
        {
            if (!refWords[i]) { i++; continue; }
            var j = i;
            while (j < n && refWords[j]) j++;
            var from = i == 0 ? 0 : Snap(text, words, (int)Math.Round((double)i * m / n));
            var to = j == n ? m : Snap(text, words, (int)Math.Round((double)j * m / n));
            if (to > from)
            {
                var start = from == 0 ? 0 : words[from].Start;
                var end = to == m ? text.Length : words[to - 1].End;
                while (end < text.Length && Punctuation.Contains(text[end])) end++;   // "Folget mir!" keeps its "!"
                ranges.Add((start, end));
            }
            i = j;
        }
        return ranges;
    }

    const string Punctuation = ".,;:!?";

    /// <summary>A word border near <paramref name="index"/> (0..words) that follows a punctuation mark; the index itself when there is none within three words.</summary>
    static int Snap(string text, List<(int Start, int End)> words, int index)
    {
        index = Math.Clamp(index, 0, words.Count);
        bool AfterMark(int k) => k > 0 && k < words.Count && text[words[k - 1].End..words[k].Start].Any(c => Punctuation.Contains(c));
        for (var d = 0; d <= 3; d++)
        {
            if (AfterMark(index - d)) return index - d;
            if (AfterMark(index + d)) return index + d;
        }
        return index;
    }

    /// <summary>The segments cut at the edges of the ranges, the parts inside them marked as words of Jesus (footnote markers stay as they are).</summary>
    static List<Segment> Split(IReadOnlyList<Segment> segments, List<(int Start, int End)> ranges)
    {
        bool Red(int pos) => ranges.Any(r => pos >= r.Start && pos < r.End);
        var result = new List<Segment>();
        var offset = 0;
        foreach (var s in segments)
        {
            if (s.NoteId is not null || s.Text.Length == 0) { result.Add(s); continue; }
            var from = 0;
            for (var i = 1; i <= s.Text.Length; i++)
            {
                if (i < s.Text.Length && Red(offset + i) == Red(offset + from)) continue;
                result.Add(s with { Text = s.Text[from..i], WordsOfJesus = Red(offset + from) });
                from = i;
            }
            offset += s.Text.Length;
        }
        return result;
    }

    [GeneratedRegex(@"[\p{L}\p{M}\p{N}][\p{L}\p{M}\p{N}'’\-]*")] private static partial Regex Word();
}
