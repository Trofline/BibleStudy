using BibleStudy.Core.Models;

namespace BibleStudy.Core.Providers;

/// <summary>Which words of a Bible with Strong's numbers stand for the words of the original in the same verse.</summary>
public static class WordRenderings
{
    /// <summary>
    /// For each word of the original the words of the verse with its Strong's number ("" = none). A number that comes several times is given out in the
    /// order of the verse; when it stands at fewer words there, the later ones stay empty.
    /// </summary>
    public static string[] Match(IReadOnlyList<InterlinearWord> words, Verse verse)
    {
        var byStrong = new Dictionary<string, Queue<string>>();
        var before = "";
        foreach (var s in verse.Segments)
        {
            var last = before;
            if (s.NoteId is null) before = s.Text;
            if (s.NoteId is not null || s.Strongs is not { Count: > 0 }) continue;
            var text = s.Text.Trim().Trim('.', ',', ';', ':', '!', '?', '(', ')', '[', ']', '„', '“', '”', '"', '»', '«', '–').Trim();
            if (text.Length == 0) continue;
            if (text == "s" && (last.EndsWith('\'') || last.EndsWith('’'))) text = last[(last.LastIndexOf(' ') + 1)..] + text;   // "Juda's": in the Luther Bible only the "s" has the number
            foreach (var id in s.Strongs.Select(WordAnalyzer.Normalize).OfType<string>().Distinct())
            {
                if (!byStrong.TryGetValue(id, out var queue)) byStrong[id] = queue = [];
                queue.Enqueue(text);
            }
        }
        return [.. words.Select(w => WordAnalyzer.Normalize(w.Strongs) is { } id && byStrong.TryGetValue(id, out var q) && q.Count > 0 ? q.Dequeue() : "")];
    }
}
