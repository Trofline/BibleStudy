using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace BibleStudy.Core.Import;

/// <summary>
/// Tells from the text of a Bible which language it is in: the most frequent words of almost 1,200 languages (Data/bible_words.tsv.gz) are looked for in it.
/// Languages written without spaces are told by their letters. The same words say whether a file was decoded with the right character set (<see cref="TextDecoder"/>).
/// </summary>
public static class LanguageGuess
{
    /// <summary>A language with the share of the text's words that are among its most frequent ones (0 … 1).</summary>
    public sealed record Guess(string Code, double Score, double Margin)
    {
        /// <summary>Clear enough to be used without asking.</summary>
        public bool Sure => Score >= 0.2 && Margin >= 0.02;
    }

    sealed record Profile(string Code, HashSet<string> Words, bool Pairs, bool Letters);

    static readonly Lazy<(List<Profile> All, Dictionary<string, List<int>> ByWord)> Data = new(() =>
    {
        var all = new List<Profile>();
        var by = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var line in Lines("data/bible_words.tsv.gz"))
        {
            var tab = line.IndexOf('\t');
            var words = line[(tab + 1)..].Split(' ').Select(Bare).Where(w => w.Length > 0).ToHashSet(StringComparer.Ordinal);
            var close = words.Count(w => w.Length > 0 && IsUnspaced(w[0])) > words.Count / 2;
            var letters = close && words.All(w => new StringInfo(w).LengthInTextElements == 1 && w.Length <= 2) && words.Any(w => IsCjk(w[0]));
            all.Add(new Profile(line[..tab], words, close && !letters, letters));
            foreach (var w in words) { if (!by.TryGetValue(w, out var l)) by[w] = l = []; l.Add(all.Count - 1); }
        }
        return (all, by);
    });

    internal static IEnumerable<string> Lines(string resource)
    {
        using var s = typeof(LanguageGuess).Assembly.GetManifestResourceStream(resource)!;
        using var r = new StreamReader(new GZipStream(s, CompressionMode.Decompress), Encoding.UTF8);
        while (r.ReadLine() is { } line) if (line.Length > 0) yield return line;
    }

    /// <summary>A script that is written without spaces between the words (Chinese, Japanese, Thai, Lao, Khmer, Burmese).</summary>
    public static bool IsUnspaced(char c) => IsCjk(c) || c is >= '\u0E00' and <= '\u0EFF' or >= '\u1000' and <= '\u109F' or >= '\u1780' and <= '\u17FF';
    static bool IsCjk(char c) => c is >= '\u3040' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF';

    /// <summary>The word as it is compared: small letters, without the vowel signs of Hebrew and Arabic (one Bible writes them, another does not).</summary>
    static string Bare(string word)
    {
        var sb = new StringBuilder(word.Length);
        foreach (var c in word)
        {
            if (c is >= '\u0591' and <= '\u05C7' or >= '\u064B' and <= '\u065F' or '\u0670' or >= '\u06D6' and <= '\u06ED' or '\u0640') continue;
            sb.Append(c is >= '\u0370' and <= '\u03FF' or >= '\u1F00' and <= '\u1FFF' ? Greek(c) : c is '\u0671' or '\u0623' or '\u0625' or '\u0622' ? '\u0627' : c == '\u2019' ? '\'' : char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    /// <summary>A Greek letter without its accents and breathings: many editions leave them out.</summary>
    static char Greek(char c)
    {
        var d = c.ToString().Normalize(NormalizationForm.FormD)[0];
        return d == 'ς' ? 'σ' : char.ToLowerInvariant(d);
    }

    /// <summary>The words (or, without spaces, the letters and pairs of letters) of a text.</summary>
    internal static IEnumerable<string> Tokens(string text)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (IsUnspaced(c) && (char.IsLetter(c) || IsMark(c)))
            {
                if (sb.Length > 0) { yield return Bare(sb.ToString()); sb.Clear(); }
                yield return c.ToString();
                if (!IsCjk(c) && i + 1 < text.Length && IsUnspaced(text[i + 1])) yield return text.Substring(i, 2);
                continue;
            }
            if (char.IsLetter(c) || sb.Length > 0 && (IsMark(c) || c is '\u200C' or '\u200D')) sb.Append(c);
            else if (sb.Length > 0) { yield return Bare(sb.ToString()); sb.Clear(); }
        }
        if (sb.Length > 0) yield return Bare(sb.ToString());
    }

    static bool IsMark(char c) => char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    /// <summary>The language of a text, or null when it is too short or none of the known ones.</summary>
    public static Guess? Of(string text)
    {
        var ranked = Rank(text, 2);
        if (ranked.Count == 0) return null;
        return new Guess(ranked[0].Code, ranked[0].Score, ranked[0].Score - (ranked.Count > 1 ? ranked[1].Score : 0));
    }

    /// <summary>True when the frequent words of this language are known, so that its texts can be told.</summary>
    public static bool Knows(string code) => Codes.Value.Contains(code);
    static readonly Lazy<HashSet<string>> Codes = new(() => [.. Data.Value.All.Select(p => p.Code)]);

    /// <summary>The languages that fit best (one entry for each), the best first.</summary>
    public static List<(string Code, double Score)> Rank(string text, int take)
    {
        if (text.Length > 120_000)
        {
            // from the whole Bible, not only from its first book (names lists, letters of Paul)
            var part = 30_000; var step = (text.Length - part) / 3;
            text = string.Concat(Enumerable.Range(0, 4).Select(i => text.Substring(i * step, part) + " "));
        }
        var (all, by) = Data.Value;
        var hits = new int[all.Count];
        int words = 0, cjk = 0, pairs = 0;
        foreach (var t in Tokens(TextRepair.Composed(text)))
        {
            if (t.Length == 0) continue;
            if (IsUnspaced(t[0])) { if (IsCjk(t[0])) cjk++; else if (t.Length == 2) pairs++; } else words++;
            if (by.TryGetValue(t, out var list)) foreach (var i in list) hits[i]++;
        }
        var total = words + cjk + pairs;
        if (total < 20) return [];
        var best = new Dictionary<string, double>();
        for (var i = 0; i < all.Count; i++)
            if (hits[i] > 0) { var score = (double)hits[i] / total; if (!best.TryGetValue(all[i].Code, out var b) || score > b) best[all[i].Code] = score; }
        return [.. best.OrderByDescending(b => b.Value).ThenBy(b => b.Key.Length).Take(take).Select(b => (b.Key, b.Value))];
    }

    /// <summary>The share of the words with letters outside ASCII that are frequent words of some one language: high only when the characters were decoded rightly.</summary>
    /// <param name="lone">False: a single Latin letter counts as no word (in Arabic read as Latin every "و" is one).</param>
    internal static (double Share, int Words) ForeignFit(string text, bool lone = true)
    {
        var (all, by) = Data.Value;
        var hits = new Dictionary<int, int>();
        var n = 0;
        foreach (var t in Tokens(text))
        {
            if (t.All(c => c < 128)) continue;
            n++;
            if (!lone && t.Length == 1 && t[0] < '\u0250') continue;
            if (by.TryGetValue(TextRepair.Composed(t), out var list)) foreach (var i in list) hits[i] = hits.GetValueOrDefault(i) + 1;
        }
        return n == 0 ? (0, 0) : (hits.Count == 0 ? 0 : (double)hits.Values.Max() / n, n);
    }

    /// <summary>The language most texts in this script are in, for scripts that belong to one great language; null for all others.</summary>
    internal static string? OfScript(string text)
    {
        var count = new Dictionary<string, int>(); var all = 0;
        foreach (var c in text)
        {
            if (!char.IsLetter(c)) continue;
            all++;
            var code = c switch
            {
                >= '\u0980' and <= '\u09FF' => "bn", <= '\u0A7F' and >= '\u0A00' => "pa", <= '\u0AFF' and >= '\u0A80' => "gu", <= '\u0B7F' and >= '\u0B00' => "or", <= '\u0BFF' and >= '\u0B80' => "ta",
                <= '\u0C7F' and >= '\u0C00' => "te", <= '\u0CFF' and >= '\u0C80' => "kn", <= '\u0D7F' and >= '\u0D00' => "ml", <= '\u0DFF' and >= '\u0D80' => "si", <= '\u0E7F' and >= '\u0E00' => "th", <= '\u0EFF' and >= '\u0E80' => "lo",
                <= '\u109F' and >= '\u1000' => "my", <= '\u10FF' and >= '\u10A0' => "ka", <= '\u17FF' and >= '\u1780' => "km", <= '\u30FF' and >= '\u3040' => "ja", <= '\uD7A3' and >= '\uAC00' => "ko", <= '\u058F' and >= '\u0530' => "hy", _ => "",
            };
            if (code.Length > 0) count[code] = count.GetValueOrDefault(code) + 1;
        }
        var top = count.OrderByDescending(x => x.Value).FirstOrDefault();
        return top.Value * 2 > all ? top.Key : null;
    }

    /// <summary>True when most letters of the text belong to a script that runs from right to left (Hebrew, Arabic, Syriac, Thaana, N'Ko …).</summary>
    public static bool IsRightToLeft(string text)
    {
        int rtl = 0, all = 0;
        for (var i = 0; i < text.Length && all < 4000; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length) { var cp = char.IsLowSurrogate(text[i + 1]) ? char.ConvertToUtf32(c, text[i + 1]) : 0; i++; all++; if (cp is >= 0x10800 and <= 0x10FFF or >= 0x1E800 and <= 0x1EFFF) rtl++; continue; }
            if (!char.IsLetter(c)) continue;
            all++;
            if (c is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFF') rtl++;
        }
        return rtl * 2 > all;
    }

    /// <summary>"GER" (as old modules write it), "deu", "de-DE" → "de": the short code where there is one; null when it is no language code.</summary>
    public static string? Normalize(string? code)
    {
        code = code?.Trim().Replace('_', '-').ToLowerInvariant();
        if (string.IsNullOrEmpty(code)) return null;
        var first = code.Split('-')[0];
        if (first.Length is < 2 or > 3 || !first.All(char.IsAsciiLetterLower)) return null;
        if (first is "und" or "mul" or "zxx" or "xxx") return null;
        if (first.Length == 2) return first is "iw" ? "he" : first;
        if (Old.TryGetValue(first, out var known)) return known;
        try
        {
            var c = CultureInfo.GetCultureInfo(first);
            if (c.TwoLetterISOLanguageName is { Length: 2 } two && two != "iv") return two;
        }
        catch (CultureNotFoundException) { }
        return first;
    }

    static readonly Dictionary<string, string> Old = "ger:de fre:fr dut:nl chi:zh cmn:zh cze:cs slo:sk rum:ro gre:el alb:sq arm:hy baq:eu bur:my geo:ka ice:is mac:mk mao:mi may:ms per:fa pes:fa tib:bo wel:cy scr:hr scc:sr arb:ar als:sq ekk:et lvs:lv npi:ne ory:or pbt:ps khk:mn plt:mg swh:sw zsm:ms uzn:uz azj:az hbo:he deu:de eng:en fra:fr spa:es ita:it por:pt rus:ru nld:nl swe:sv dan:da nor:no nob:nb nno:nn fin:fi pol:pl ces:cs slk:sk hun:hu ron:ro bul:bg ukr:uk ell:el tur:tr heb:he ara:ar fas:fa urd:ur hin:hi ben:bn tam:ta tel:te kan:kn mal:ml guj:gu pan:pa mar:mr sin:si nep:ne tha:th lao:lo khm:km mya:my vie:vi ind:id msa:ms tgl:tl jpn:ja kor:ko zho:zh lat:la epo:eo hrv:hr srp:sr slv:sl lit:lt lav:lv est:et afr:af swa:sw amh:am kat:ka hye:hy sqi:sq mkd:mk bel:be isl:is cym:cy gle:ga eus:eu cat:ca glg:gl hat:ht mlt:mt esp:eo gae:ga nl:nl"
        .Split(' ').Select(p => p.Split(':')).ToDictionary(p => p[0], p => p[1]);
}
