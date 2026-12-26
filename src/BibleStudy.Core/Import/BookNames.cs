using System.Globalization;
using System.Text;

namespace BibleStudy.Core.Import;

/// <summary>
/// The names of the books of the Bible in almost 1,200 languages (Data/bible_names.tsv.gz, from the freely licensed translations of helloao.org), to recognise the books of an
/// imported file and to name them in its own language.
/// </summary>
public static class BookNames
{
    static readonly Lazy<(Dictionary<string, string> One, Dictionary<string, List<(string Id, string[] Langs)>> Many, Dictionary<string, string> Lists)> Data = new(() =>
    {
        var one = new Dictionary<string, string>(StringComparer.Ordinal);
        var many = new Dictionary<string, List<(string, string[])>>(StringComparer.Ordinal);
        var lists = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in LanguageGuess.Lines("data/bible_names.tsv.gz"))
        {
            var p = line[1..].Split('\t');
            if (line[0] == '=') foreach (var k in p[1].Split('|')) one[Dotted(k)] = p[0];
            else if (line[0] == '?') many[Dotted(p[0])] = [.. p.Skip(1).Select(x => { var c = x.IndexOf(':'); return (x[..c], x[(c + 1)..].Split(',')); })];
            else if (line[0] == '@') lists[p[0]] = p[1];
        }
        return (one, many, lists);
        static string Dotted(string k) => k.Replace("i\u0307", "i", StringComparison.Ordinal);
    });

    /// <summary>The name as it is compared: letters, their marks and digits only, small, in the plain form of each letter; digits of any script as 0–9.</summary>
    public static string Key(string s)
    {
        var sb = new StringBuilder(s.Length);
        string n;
        try { n = s.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Normalize(NormalizationForm.FormC); } catch (ArgumentException) { n = s.ToLowerInvariant(); }   // half a surrogate pair
        for (var i = 0; i < n.Length; i++)
        {
            var c = n[i];
            // the scripts whose letters take two characters each (Hanifi Rohingya, Adlam, Chakma)
            if (char.IsHighSurrogate(c) && i + 1 < n.Length && char.IsLowSurrogate(n[i + 1]))
            {
                if (CharUnicodeInfo.GetDecimalDigitValue(n, i) is >= 0 and var far) sb.Append((char)('0' + far));
                else if (char.IsLetter(n, i) || CharUnicodeInfo.GetUnicodeCategory(n, i) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark) sb.Append(c).Append(n[i + 1]);
                i++;
                continue;
            }
            var d = CharUnicodeInfo.GetDecimalDigitValue(c);
            if (d >= 0) sb.Append((char)('0' + d));
            else if (c == 'ς') sb.Append('σ');
            else if (c == 'İ') sb.Append('i');
            else if (c == '\u0307' && sb.Length > 0 && sb[^1] == 'i') { }   // what is left of a large İ
            else if (char.IsLetter(c) || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.OtherNumber) sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>The book of a name in any language; the names of <paramref name="language"/> ("ta") win where one name means different books. Null when it is no name of a book.</summary>
    public static string? Find(string name, string? language = null)
    {
        var key = Key(name);
        if (key.Length < 2 && !(key.Length == 1 && LanguageGuess.IsUnspaced(key[0]))) return null;
        var (one, many, _) = Data.Value;
        if (Lookup(key) is { } id) return id;
        // "I Samuel", "II. Könige", "1st Kings", "Erstes Buch …" are written in many ways: the number as a digit in front
        if (Numbered(key) is { } n && Lookup(n) is { } numbered) return numbered;
        // without accents, as in capitals ("ΚΑΤΑ ΙΩΑΝΝΗΝ", "ESAIE")
        return key.Length > 3 && Bare.Value.GetValueOrDefault(WithoutAccents(key)) is { Length: > 0 } bare ? bare : null;

        string? Lookup(string k)
        {
            if (one.TryGetValue(k, out var found)) return found;
            if (!many.TryGetValue(k, out var list)) return null;
            if (language is not null && list.FirstOrDefault(x => x.Langs.Contains(language)) is { Id: { } mine }) return mine;
            return list[0].Id;   // what it means in most languages
        }
    }

    static readonly Lazy<Dictionary<string, string>> Bare = new(() =>
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        void Put(string k, string id) { var b = WithoutAccents(k); if (b.Length > 3) d[b] = d.TryGetValue(b, out var other) && other != id ? "" : id; }
        foreach (var (k, id) in Data.Value.One) Put(k, id);
        foreach (var (k, list) in Data.Value.Many) Put(k, list[0].Id);
        return d;
    });

    static string WithoutAccents(string key)
    {
        var plain = true;
        foreach (var c in key) if (c > '~') { plain = false; break; }
        if (plain) return key;
        var sb = new StringBuilder(key.Length);
        foreach (var c in key.Normalize(NormalizationForm.FormD)) if (c is not (>= '\u0300' and <= '\u036F')) sb.Append(c == 'ı' ? 'i' : c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>The book a name means in this language; null when the language has no book of that name.</summary>
    public static string? FindIn(string name, string language)
    {
        var key = Key(name);
        if (key.Length == 0) return null;
        var (_, many, _) = Data.Value;
        foreach (var k in Numbered(key) is { } n ? new[] { key, n } : [key])
            if (many.TryGetValue(k, out var list) && list.FirstOrDefault(x => x.Langs.Contains(language)) is { Id: { } id }) return FirstOf(language, k) ?? id;
        // a name only one language has: is it this one's?
        return Find(name) is { } any && In(language, any) is { } own && Key(own) == key ? any : null;
    }

    /// <summary>Some Bibles call two books the same ("2 Juan" for the second and the third letter): the first one is meant, the next comes after it.</summary>
    static string? FirstOf(string language, string key) =>
        Data.Value.Lists.TryGetValue(language, out var list) ? list.Split('|').Select(x => x.Split(':', 2)).Where(x => x.Length == 2 && Key(x[1]) == key).Select(x => x[0]).FirstOrDefault() : null;

    static string? Numbered(string key)
    {
        foreach (var (roman, digit) in new[] { ("iii", "3"), ("ii", "2"), ("iv", "4"), ("i", "1") })
            if (key.Length > roman.Length + 2 && key.StartsWith(roman, StringComparison.Ordinal)) return digit + key[roman.Length..];
        foreach (var ordinal in new[] { "1st", "2nd", "3rd", "4th" })
            if (key.StartsWith(ordinal, StringComparison.Ordinal)) return key[0] + key[3..];
        return null;
    }

    /// <summary>The name of a book in a language ("GEN", "ta" → "ஆதியாகமம்"); null when it is not known.</summary>
    public static string? In(string language, string id)
    {
        if (!Data.Value.Lists.TryGetValue(LanguageGuess.Normalize(language) ?? language, out var list)) return null;
        var at = list.StartsWith(id + ":", StringComparison.Ordinal) ? 0 : list.IndexOf("|" + id + ":", StringComparison.Ordinal) + 1;
        if (at == 0 && !list.StartsWith(id + ":", StringComparison.Ordinal)) return null;
        var from = at + id.Length + 1; var end = list.IndexOf('|', from);
        return end < 0 ? list[from..] : list[from..end];
    }
}
