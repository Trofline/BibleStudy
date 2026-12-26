using System.Text;
using BibleStudy.Core.Search;

namespace BibleStudy.Core.Providers;

/// <summary>
/// The text of a verse comes in parts: before and after a footnote, the words of Jesus, a name. Many translations leave out the space where one part ends and
/// the next begins ("said Jesus," + "“and"). This tells from the two characters that meet whether a space belongs there.
/// </summary>
public static class PartGap
{
    public static bool Needed(string before, string after)
    {
        if (before.Length == 0 || after.Length == 0) return false;
        if (SearchQuery.HasNoSpaces(Tail(before)) || SearchQuery.HasNoSpaces(Head(after))) return false;   // Chinese, Japanese, Thai … write without spaces
        // a straight quotation mark opens where a comma or a colon stands before it
        if (after.Length > 1 && (after[0] is '"' or '<') && (before[^1] is ',' or ':')) return char.IsLetter(after[1]) || after[1] is '<';
        return Ends(before) && Begins(after);
    }

    static string Tail(string s) => s[Math.Max(0, s.Length - 3)..];
    static string Head(string s) => s[..Math.Min(3, s.Length)];

    /// <summary>The next part begins with a word, or with an opening mark right before one.</summary>
    static bool Begins(string s)
    {
        if (IsLetter(s, 0)) return true;
        if (s[0] is '(' && s.Length > 1 && char.IsDigit(s[1])) return true;   // (2 Sam …
        return (s[0] is '“' or '‘' or '«' or '»' or '„' or '‚' or '‹' or '(' or '[' or '¿' or '¡' or '⸂' or '⸀' or '⸤')
            && (IsLetter(s, 1) || s.Length > 1 && (s[1] is '‘' or '“' or '‚' or '‹' or '¿' or '¡') && IsLetter(s, 2));
    }

    /// <summary>The part before ends with a word, or with a mark that closes one.</summary>
    static bool Ends(string s)
    {
        var last = s[^1];
        if (IsWordEnd(s)) return true;
        if (last is ',' or '.' or ';' or ':' or '!' or '?' or ')' or ']' or '”' or '…' or '·' or '\u0387' or '⸥' or '⸃' or '،' or '؛' or '؟' or '۔' or '।' or '॥' or '።' or '፤' or '፣' or '፥' or '፦' or '၊') return true;
        // these open in one language and close in the next: they close where they stand right behind a word or a full stop
        if (last is '“' or '‘' or '«' or '»' or '›' or '>') return s.Length > 1 && !char.IsWhiteSpace(s[^2]) && !(s[^2] is '(' or '[' or '„' or '“' or '«' or '»' or '‘' or ':' or ',');
        // an apostrophe inside a word ("l’" + "homme") is none; behind a full stop it closes a quotation
        return last is '’' && s.Length > 1 && (s[^2] is '.' or ',' or '!' or '?' or '”');
    }

    static bool IsLetter(string s, int at) => at < s.Length && Rune.TryGetRuneAt(s, at, out var r) && Rune.IsLetter(r);

    static bool IsWordEnd(string s)
    {
        if (Rune.DecodeLastFromUtf16(s, out var r, out _) != System.Buffers.OperationStatus.Done) return false;
        return Rune.IsLetterOrDigit(r) || Rune.GetUnicodeCategory(r) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark;
    }
}
