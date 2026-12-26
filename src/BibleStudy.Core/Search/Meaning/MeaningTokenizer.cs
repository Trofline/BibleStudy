using System.Text;

namespace BibleStudy.Core.Search.Meaning;

/// <summary>
/// Cuts a text into the word pieces the model knows, the way SentencePiece does it (unigram: of all ways to cut, the most likely one).
/// A character that is in no piece counts as "unknown".
/// </summary>
public sealed class MeaningTokenizer
{
    readonly Dictionary<string, int> _ids;
    readonly float[] _scores;
    readonly int _bos, _eos, _unk, _longest, _maxTokens;
    readonly float _unkScore;

    public MeaningTokenizer(IReadOnlyList<string> pieces, float[] scores, int bos, int eos, int unk, int maxTokens)
    {
        _ids = new(pieces.Count, StringComparer.Ordinal);
        (_scores, _bos, _eos, _unk, _maxTokens) = (scores, bos, eos, unk, maxTokens);
        var lowest = 0f;
        for (var i = 0; i < pieces.Count; i++)
        {
            if (i == bos || i == eos || i == unk) continue;   // names such as <s> are no text
            _ids[pieces[i]] = i;
            _longest = Math.Max(_longest, pieces[i].Length);
            lowest = Math.Min(lowest, scores[i]);
        }
        _unkScore = lowest - 10;
    }

    /// <summary>True when the word is one single piece.</summary>
    public bool IsWord(string word) => _ids.ContainsKey(Normalize(word));

    /// <summary>One space between words, ▁ (U+2581) in its place and at the front, compatibility forms made plain (ﬁ → fi).</summary>
    static string Normalize(string text)
    {
        var sb = new StringBuilder(text.Length + 1);
        var gap = true;
        foreach (var c in text.Normalize(NormalizationForm.FormKC))
        {
            if (char.IsWhiteSpace(c)) { gap = true; continue; }
            if (char.IsControl(c)) continue;
            if (gap) { sb.Append('\u2581'); gap = false; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>The numbers of the pieces, with the marks for beginning and end; cut off when the text is too long for the model.</summary>
    public int[] Encode(string text)
    {
        var s = Normalize(text);
        var ids = _ids.GetAlternateLookup<ReadOnlySpan<char>>();
        // best[i]: the likeliest way to cut the first i characters; from/piece: its last piece
        var best = new float[s.Length + 1]; var from = new int[s.Length + 1]; var piece = new int[s.Length + 1];
        Array.Fill(best, float.NegativeInfinity, 1, s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            if (float.IsNegativeInfinity(best[i])) continue;   // the middle of a surrogate pair
            var one = char.IsHighSurrogate(s[i]) && i + 1 < s.Length ? 2 : 1;
            var known = false;
            for (var n = 1; n <= _longest && i + n <= s.Length; n++)
            {
                if (!ids.TryGetValue(s.AsSpan(i, n), out var id)) continue;
                if (n == one) known = true;
                if (best[i] + _scores[id] > best[i + n]) (best[i + n], from[i + n], piece[i + n]) = (best[i] + _scores[id], i, id);
            }
            if (!known && best[i] + _unkScore > best[i + one]) (best[i + one], from[i + one], piece[i + one]) = (best[i] + _unkScore, i, _unk);
        }
        var list = new List<int>();
        for (var i = s.Length; i > 0; i = from[i])
            if (piece[i] != _unk || list.Count == 0 || list[^1] != _unk) list.Add(piece[i]);   // several unknown characters in a row are one unknown piece
        list.Reverse();
        if (list.Count > _maxTokens - 2) list.RemoveRange(_maxTokens - 2, list.Count - (_maxTokens - 2));
        return [_bos, .. list, _eos];
    }
}
