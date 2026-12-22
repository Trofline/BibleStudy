using BibleStudy.Core.Models;

namespace BibleStudy.Core;

/// <summary>
/// Where the lines of a poetic verse begin. Hebrew poetry speaks in pairs: a thought, and its echo. A translation that knows its lines says so
/// (<see cref="Segment.Line"/>); for the others the pairs are found by the punctuation, in the books that are poetry as a whole. Nothing of the
/// text changes, only where a line starts.
/// </summary>
public static class PoetryLines
{
    /// <summary>A line begins at this offset of the plain verse text; Level 1 = a line, 2 = its echo, set in a little further.</summary>
    public readonly record struct Start(int Offset, int Level);

    /// <summary>Whether a chapter is poetry as a whole: Psalms, Proverbs, Song of Songs, Lamentations and the speeches of Job (3–41).</summary>
    public static bool IsPoetic(string book, int chapter) => book switch
    {
        "PSA" or "PRO" or "SNG" or "LAM" => true,
        "JOB" => chapter is >= 3 and <= 41,
        _ => false,
    };

    /// <summary>The lines the translation itself sets, without the first one of the verse; empty when it marks none.</summary>
    public static List<Start> Marked(IReadOnlyList<Segment> segments)
    {
        var list = new List<Start>();
        var at = 0;
        foreach (var s in segments)
        {
            if (s.Line > 0 && at > 0 && s.Text.Length > 0) list.Add(new(at, Math.Clamp(s.Line, 1, 2)));
            at += s.Text.Length;
        }
        return list;
    }

    const int Short = 14, Long = 62;

    /// <summary>The lines of a verse of poetry by its punctuation, without the first one; empty for a short verse or a script written from right to left.</summary>
    public static List<Start> Find(string text)
    {
        if (text.Any(c => c is >= '\u0590' and <= '\u08FF')) return [];
        // the thoughts: they end with . ; : ! ? (and what closes behind them)
        var ends = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is not ('.' or ';' or ':' or '!' or '?')) continue;
            var next = After(text, i);
            if (next < 0 || next - ends[^1] < Short || text[next..].Trim().Length < Short) continue;
            ends.Add(next);
        }
        ends.Add(text.Length);
        var starts = new List<Start>();
        for (var k = 0; k + 1 < ends.Count; k++)
        {
            if (k > 0) starts.Add(new(ends[k], 1));
            var length = text[ends[k]..ends[k + 1]].Trim().Length;
            // a thought too long for a line, or the only one of the verse: its echo begins at the comma nearest to the middle
            if (length > Long || ends.Count == 2 && length > 34)
                if (Comma(text, ends[k], ends[k + 1]) is int c) starts.Add(new(c, 2));
        }
        return starts;
    }

    /// <summary>Where the next word begins behind the punctuation at <paramref name="i"/>; -1 when no space follows it.</summary>
    static int After(string text, int i)
    {
        i++;
        while (i < text.Length && text[i] is '“' or '”' or '"' or '\'' or '’' or '‘' or '»' or '«' or ')' or ']') i++;
        if (i >= text.Length || !char.IsWhiteSpace(text[i])) return -1;
        while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
        return i < text.Length ? i : -1;
    }

    static int? Comma(string text, int from, int to)
    {
        int? best = null; var middle = (from + to) / 2.0;
        for (var i = from; i < to; i++)
        {
            if (text[i] is not (',' or '–' or '—')) continue;
            var next = After(text, i);
            if (next < 0 || next - from < Short || to - next < Short) continue;
            if (best is not { } b || Math.Abs(next - middle) < Math.Abs(b - middle)) best = next;
        }
        return best;
    }
}
