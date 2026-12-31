using System.Globalization;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.Core.Search;

/// <summary>A key word found in a verse: from <paramref name="Start"/> up to <paramref name="End"/> of its plain text.</summary>
public sealed record KeywordHit(Keyword Word, int Start, int End);

/// <summary>
/// Finds the key words of the user (see <see cref="Keyword"/>) in the text of a verse. A form is found as a whole word, upper and lower case are the same;
/// it can be several words ("Heiliger Geist"). A key word with Strong's numbers is found in every translation that has those numbers as well.
/// </summary>
public sealed class KeywordFinder
{
    readonly record struct Token(int Start, int End, string Text);
    readonly Dictionary<string, List<(Keyword Word, string[] Form)>> _byFirst = [];
    readonly Dictionary<string, Keyword> _byStrong = new(StringComparer.OrdinalIgnoreCase);
    readonly List<(Keyword Word, string Form)> _unspaced = [];   // Chinese, Japanese, Thai …: no spaces between the words, so a form is looked for as it stands

    public bool IsEmpty => _byFirst.Count == 0 && _byStrong.Count == 0 && _unspaced.Count == 0;

    /// <param name="book">The book that is read: a key word of another book is left out; the word of this book comes before the same word of the whole Bible.</param>
    public KeywordFinder(IEnumerable<Keyword> words, string book)
    {
        foreach (var w in words.Where(w => w.Book.Length == 0 || w.Book == book).OrderBy(w => w.Book.Length == 0 ? 1 : 0).ThenBy(w => w.Id))
        {
            foreach (var id in w.Strongs) _byStrong.TryAdd(id, w);
            foreach (var form in w.Forms)
            {
                var composed = SearchQuery.Exact(form, true);
                if (composed.Any(IsUnspaced)) { _unspaced.Add((w, composed.Trim())); continue; }
                var parts = Tokens(composed).Select(t => t.Text).ToArray();
                if (parts.Length == 0) continue;
                if (!_byFirst.TryGetValue(parts[0], out var list)) _byFirst[parts[0]] = list = [];
                list.Add((w, parts));
            }
        }
        foreach (var list in _byFirst.Values) list.Sort((a, b) => b.Form.Length.CompareTo(a.Form.Length));   // the longer one first: "Heiliger Geist" before "Geist"
    }

    /// <summary>The key words of a verse from left to right; none lies over another.</summary>
    public List<KeywordHit> Find(IReadOnlyList<Segment> segments, string raw)
    {
        var hits = new List<KeywordHit>();
        if (IsEmpty || raw.Length == 0) return hits;
        FindForms(raw, hits);
        if (_byStrong.Count > 0)
        {
            var at = 0;
            foreach (var s in segments)
            {
                if (s.NoteId is not null) continue;
                var (from, to) = (at, at + s.Text.Length);
                at = to;
                if (s.Strongs is not { Count: > 0 } ids || ids.Select(id => _byStrong.GetValueOrDefault(id)).FirstOrDefault(w => w is not null) is not { } word) continue;
                while (from < to && !IsLetter(raw[from])) from++;
                while (to > from && !IsLetter(raw[to - 1])) to--;
                // the word itself is there already ("my covenant" has the number, "covenant" is the word): that one is enough
                if (from < to && !hits.Any(h => h.Start < to && h.End > from)) hits.Add(new KeywordHit(word, from, to));
            }
        }
        hits.Sort((a, b) => a.Start.CompareTo(b.Start));
        return hits;
    }

    /// <summary>The same in a plain text (a verse of the search index, which has no Strong's numbers).</summary>
    public List<KeywordHit> Find(string raw)
    {
        var hits = new List<KeywordHit>();
        FindForms(raw, hits);
        hits.Sort((a, b) => a.Start.CompareTo(b.Start));
        return hits;
    }

    void FindForms(string raw, List<KeywordHit> hits)
    {
        if (_byFirst.Count > 0)
        {
            var tokens = Tokens(raw);
            for (var i = 0; i < tokens.Count; i++)
            {
                if (!_byFirst.TryGetValue(tokens[i].Text, out var forms)) continue;
                foreach (var (word, form) in forms)
                {
                    if (i + form.Length > tokens.Count) continue;
                    var same = true;
                    for (var k = 1; same && k < form.Length; k++) same = tokens[i + k].Text == form[k] && Joined(raw, tokens[i + k - 1].End, tokens[i + k].Start);
                    if (!same) continue;
                    hits.Add(new KeywordHit(word, tokens[i].Start, tokens[i + form.Length - 1].End));
                    i += form.Length - 1;
                    break;
                }
            }
        }
        if (_unspaced.Count == 0) return;
        var lower = raw.ToLowerInvariant();
        foreach (var (word, form) in _unspaced.OrderByDescending(u => u.Form.Length))
            for (var at = lower.IndexOf(form, StringComparison.Ordinal); at >= 0; at = lower.IndexOf(form, at + form.Length, StringComparison.Ordinal))
                if (!hits.Any(h => h.Start < at + form.Length && h.End > at)) hits.Add(new KeywordHit(word, at, at + form.Length));
    }

    /// <summary>Two words of one form belong together across a space, a hyphen or an apostrophe, not across a comma or the end of a sentence.</summary>
    static bool Joined(string raw, int from, int to)
    {
        for (var i = from; i < to; i++) if (!char.IsWhiteSpace(raw[i]) && raw[i] is not ('-' or '\u2010' or '\u2011' or '\u05BE' or '\'' or '’')) return false;
        return true;
    }

    static bool IsLetter(char c) => char.IsLetterOrDigit(c) || char.IsSurrogate(c) || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    static bool IsUnspaced(char c) => c is >= '\u0E00' and <= '\u0EFF' or >= '\u1000' and <= '\u109F' or >= '\u1780' and <= '\u17FF' or >= '\u3040' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF';

    /// <summary>The words of a text. An apostrophe ends a word ("l'alliance", "God's"), so the word behind or before it is found.</summary>
    static List<Token> Tokens(string raw)
    {
        var list = new List<Token>();
        for (var i = 0; i < raw.Length;)
        {
            if (!IsLetter(raw[i])) { i++; continue; }
            var start = i;
            while (i < raw.Length && IsLetter(raw[i])) i++;
            list.Add(new Token(start, i, SearchQuery.Exact(raw[start..i], true)));
        }
        return list;
    }

    // ---- which forms belong to a word --------------------------------------------------------------------------------------

    /// <summary>A form of a word as it stands in the text, how often, and whether it is most likely the same word (Bund → Bundes, not Bündel).</summary>
    public sealed record Form(string Text, int Count, bool Likely);

    /// <summary>The words of the texts that begin like <paramref name="word"/>, the likely forms first, then by how often they occur.</summary>
    public static List<Form> FormsOf(string word, IEnumerable<string> texts, int most = 14)
    {
        var parts = Tokens(word);
        if (parts.Count != 1 || word.Any(IsUnspaced)) return [];
        var own = parts[0].Text;
        var stem = own[..Math.Max(Math.Min(3, own.Length), own.Length - 2)];
        var found = new Dictionary<string, Dictionary<string, int>>();   // the word in lower case → its spellings and their counts
        foreach (var text in texts)
        {
            if (!text.Contains(stem[0], StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var t in Tokens(text))
            {
                if (!t.Text.StartsWith(stem, StringComparison.Ordinal)) continue;
                if (!found.TryGetValue(t.Text, out var spellings)) found[t.Text] = spellings = [];
                var written = text[t.Start..t.End];
                spellings[written] = spellings.GetValueOrDefault(written) + 1;
            }
        }
        return [.. found.Select(f => new Form(f.Value.MaxBy(s => s.Value).Key, f.Value.Values.Sum(), IsForm(own, f.Key)))
            .OrderByDescending(f => f.Likely).ThenByDescending(f => f.Count).ThenBy(f => f.Text, StringComparer.Ordinal).Take(most)];
    }

    /// <summary>An ending of at most two letters more or less makes a form of the word; a word of up to three letters has too many neighbours (in, ins; Rat, Rats is found by hand).</summary>
    static bool IsForm(string word, string other)
    {
        if (word == other) return true;
        if (word.Length < 4) return false;
        return other.Length > word.Length ? other.Length - word.Length <= 2 && other.StartsWith(word, StringComparison.Ordinal)
            : word.Length - other.Length <= 2 && other.Length >= 4 && word.StartsWith(other, StringComparison.Ordinal);
    }
}
