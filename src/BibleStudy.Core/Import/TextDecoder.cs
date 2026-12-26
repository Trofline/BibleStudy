using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace BibleStudy.Core.Import;

/// <summary>
/// The text of a file, whatever character set it was written in: Unicode in all its forms, and the old national sets (Windows, ISO, DOS, Mac, KOI8, Big5, GB, Shift-JIS …).
/// The byte order mark and valid UTF-8 decide first; after that the file is read in every set that comes into question, and the one whose words are those of a real language counts.
/// Text that was decoded wrongly before it was saved ("GÃ¶ttlich") is put right too. Nothing is swallowed: what could not be read is counted.
/// </summary>
public static partial class TextDecoder
{
    /// <param name="Charset">Name of the character set ("utf-8", "windows-1251").</param>
    /// <param name="Repaired">The text itself had been saved in a wrongly decoded form and was put right.</param>
    /// <param name="BadBytes">Bytes that belong to no character.</param>
    /// <param name="Unsure">The set was guessed and the text did not confirm it.</param>
    public sealed record Result(string Text, string Charset, bool Repaired = false, int BadBytes = 0, bool Unsure = false);

    static TextDecoder() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    // in the order that decides a tie
    static readonly int[] Candidates = [1252, 1250, 1251, 1253, 1254, 1257, 1258, 1255, 1256, 874, 20866, 21866, 866, 855, 28592, 28595, 28597, 28599, 28605, 850, 852, 857, 737, 862, 864, 10000, 10007, 10006, 10029, 932, 51932, 936, 54936, 950, 949, 51949];

    /// <summary>The set a person chose for the file in their hands, because the letters of the preview were wrong; it counts for every file that names no Unicode form itself.</summary>
    static readonly AsyncLocal<string?> Chosen = new();

    /// <summary>Reads with this character set (null = finds it out).</summary>
    public static T With<T>(string? charset, Func<T> read)
    {
        var before = Chosen.Value;
        Chosen.Value = charset;
        try { return read(); } finally { Chosen.Value = before; }
    }

    /// <summary>The sets a person can choose from, each with languages written in it.</summary>
    public static readonly (string Name, string Languages)[] Sets =
    [
        ("utf-8", "Unicode"), ("windows-1252", "Deutsch, English, Français, Español"), ("windows-1250", "Polski, Čeština, Magyar, Hrvatski, Română"), ("windows-1251", "Русский, Українська, Български, Српски"),
        ("windows-1253", "Ελληνικά"), ("windows-1254", "Türkçe"), ("windows-1257", "Lietuvių, Latviešu, Eesti"), ("windows-1258", "Tiếng Việt"), ("windows-1255", "עברית"), ("windows-1256", "العربية, فارسی, اردو"),
        ("windows-874", "ไทย"), ("koi8-r", "Русский"), ("koi8-u", "Українська"), ("ibm866", "Русский (DOS)"), ("ibm850", "Deutsch, Français (DOS)"), ("ibm852", "Polski, Čeština (DOS)"), ("macintosh", "Mac"),
        ("shift_jis", "日本語"), ("euc-jp", "日本語"), ("gb18030", "简体中文"), ("big5", "繁體中文"), ("ks_c_5601-1987", "한국어"),
    ];

    public static Result ReadFile(string path) => Decode(File.ReadAllBytes(path));

    /// <param name="known">The set a sibling file was found to be in (books of one Bible); short files alone say too little.</param>
    /// <param name="sure"><paramref name="known"/> was told from all the files together: it is not asked again.</param>
    public static Result Decode(byte[] b, string? known = null, bool sure = false)
    {
        if (b.Length == 0) return new Result("", "utf-8");
        if (Starts(b, 0xEF, 0xBB, 0xBF)) return Utf8(b.AsSpan(3), known, sure);
        if (Starts(b, 0xFF, 0xFE, 0, 0)) return Plain(Encoding.UTF32, b, 4);
        if (Starts(b, 0, 0, 0xFE, 0xFF)) return Plain(new UTF32Encoding(true, true), b, 4);
        if (Starts(b, 0xFF, 0xFE)) return Plain(Encoding.Unicode, b, 2);
        if (Starts(b, 0xFE, 0xFF)) return Plain(Encoding.BigEndianUnicode, b, 2);
        if (Chosen.Value is { } chosen && Get(chosen) is { } said) return Plain(said, b, 0);
        if (Utf16(b) is { } wide) return Plain(wide, b, 0);
        return Utf8(b, known, sure);
    }

    /// <summary>The set of files that belong together, told from a piece of each; null when they are Unicode.</summary>
    /// <returns>The set, and whether it is certain: then every file is read in it, otherwise it only counts for it.</returns>
    public static (string? Set, bool Sure) Common(IReadOnlyList<byte[]> files)
    {
        using var ms = new MemoryStream();
        foreach (var b in files)
        {
            if (Starts(b, 0xEF, 0xBB, 0xBF) || Starts(b, 0xFF, 0xFE) || Starts(b, 0xFE, 0xFF) || CheckUtf8(b.AsSpan(0, Math.Min(b.Length, 60_000))) is var (bad, multi) && (bad == 0 || multi > bad)) continue;
            var from = Math.Max(0, b.AsSpan().IndexOfAnyExceptInRange((byte)0, (byte)127) - 40);
            ms.Write(b, from, Math.Min(b.Length - from, 12_000)); ms.WriteByte(0x0A);
        }
        return ms.Length > 2_000 && Decode(ms.ToArray()) is { Charset: not "utf-8" } r ? (r.Charset, !r.Unsure) : (null, false);
    }

    static bool Starts(byte[] b, params byte[] head) => b.Length >= head.Length && b.AsSpan(0, head.Length).SequenceEqual(head);

    static Result Plain(Encoding e, byte[] b, int skip)
    {
        var text = Fix(e.GetString(b, skip, b.Length - skip), out var fixedUp);
        return new Result(text, e.WebName, fixedUp, text.Count(c => c == '\uFFFD'));
    }

    /// <summary>UTF-16 without a mark: every second byte of the spaces, digits and line ends is zero.</summary>
    static Encoding? Utf16(byte[] b)
    {
        var n = Math.Min(b.Length & ~1, 20_000);
        int low = 0, high = 0;
        for (var i = 0; i < n; i += 2)
        {
            if (b[i] is 0x20 or 0x0A or 0x0D or >= 0x30 and <= 0x39 && b[i + 1] == 0) low++;
            if (b[i + 1] is 0x20 or 0x0A or 0x0D or >= 0x30 and <= 0x39 && b[i] == 0) high++;
        }
        if (Math.Max(low, high) < Math.Max(2, n / 100)) return null;
        return low > high * 4 ? Encoding.Unicode : high > low * 4 ? Encoding.BigEndianUnicode : null;
    }

    static Result Utf8(ReadOnlySpan<byte> b, string? known, bool sure = false)
    {
        var (bad, multi) = CheckUtf8(b);
        if (bad == 0)
        {
            var text = Encoding.UTF8.GetString(b);
            if (multi == 0 && Iso2022().IsMatch(text)) return new Result(Encoding.GetEncoding(50220).GetString(b), "iso-2022-jp");
            text = Fix(text, out var fixedUp);
            return new Result(text, "utf-8", fixedUp, text.Count(c => c == '\uFFFD'));
        }
        // almost all of it is UTF-8: single letters that slipped in from another set are read in that set, the rest stays
        if (multi > bad * 10) return new Result(Fix(MixedUtf8(b, out var lost), out var again), "utf-8", again, lost);
        return Legacy(b.ToArray(), known, sure);
    }

    /// <summary>How many bytes are no UTF-8, and how many whole characters of more than one byte there are.</summary>
    static (int Bad, int Multi) CheckUtf8(ReadOnlySpan<byte> b)
    {
        int bad = 0, multi = 0;
        while (b.Length > 0)
        {
            var status = Rune.DecodeFromUtf8(b, out _, out var used);
            if (status != System.Buffers.OperationStatus.Done) bad++; else if (used > 1) multi++;
            b = b[Math.Max(1, used)..];
        }
        return (bad, multi);
    }

    static string MixedUtf8(ReadOnlySpan<byte> b, out int lost)
    {
        var sb = new StringBuilder(b.Length);
        lost = 0;
        var fallback = Encoding.GetEncoding(1252);
        while (b.Length > 0)
        {
            var status = Rune.DecodeFromUtf8(b, out var rune, out var used);
            used = Math.Max(1, used);
            if (status == System.Buffers.OperationStatus.Done) sb.Append(rune);
            else
            {
                lost++;
                sb.Append(fallback.GetString(b[..used]));
            }
            b = b[used..];
        }
        return sb.ToString();
    }

    static Result Legacy(byte[] b, string? known, bool sure = false)
    {
        // a file that names its set: believed when the text agrees (many XML and HTML files name a wrong one)
        var head = Encoding.Latin1.GetString(b, 0, Math.Min(b.Length, 2048));
        var named = DeclaredCharset().Match(head) is { Success: true } m ? Get(m.Groups[1].Value) : null;
        var sample = Sample(b);
        if (sure && known is not null && Get(known) is { } same) { var t = Fix(same.GetString(b), out var mended); return new Result(t, same.WebName, mended, t.Count(c => c is '\uFFFD' or >= '\u0080' and <= '\u009F')); }
        if (IsFourByteGb(b)) { var gb = Fix(Encoding.GetEncoding(54936).GetString(b), out var twice); return new Result(gb, "gb18030", twice, gb.Count(c => c == '\uFFFD')); }
        var list = Candidates.Select(c => (Encoding?)Encoding.GetEncoding(c)).ToList();
        if (known is not null && Get(known) is { } k) list.Insert(0, k);
        if (named is not null) list.Insert(0, named);
        // English has no accents: what is not ASCII in it are quotation marks and dashes
        var english = LanguageGuess.Of(Encoding.ASCII.GetString(sample).Replace('?', ' '))?.Code == "en";
        Encoding? best = null; double bestScore = double.MinValue; double bestFit = 0;
        foreach (var e in list.OfType<Encoding>().DistinctBy(e => e.CodePage))
        {
            if (e.CodePage is 65001 or 1200 or 1201) continue;
            var (score, fit) = Score(sample, e, english);
            if (e == named) score += 0.05;
            if (e.WebName == known) score += 0.15;
            if (score > bestScore + 0.004) { best = e; bestScore = score; bestFit = fit; }
        }
        best ??= Encoding.GetEncoding(1252);
        var text = Fix(best.GetString(b), out var fixedUp);
        return new Result(text, best.WebName, fixedUp, text.Count(c => c is '\uFFFD' or >= '\u0080' and <= '\u009F'), bestFit < 0.08 && known is null);
    }

    /// <summary>GB 18030 writes the letters that are not Chinese as four bytes in a pattern no other set has.</summary>
    static bool IsFourByteGb(byte[] b)
    {
        int four = 0, other = 0;
        for (var i = 0; i < b.Length && four + other < 5000; i++)
        {
            if (b[i] < 0x80) continue;
            if (i + 3 < b.Length && b[i] is >= 0x81 and <= 0xFE && b[i + 1] is >= 0x30 and <= 0x39 && b[i + 2] is >= 0x81 and <= 0xFE && b[i + 3] is >= 0x30 and <= 0x39) { four++; i += 3; }
            else if (i + 1 < b.Length && b[i] is >= 0x81 and <= 0xFE && b[i + 1] is >= 0x40 and <= 0xFE) { other++; i++; }
            else return false;
        }
        return four > 20 && four > other;
    }

    static Encoding? Get(string name)
    {
        try { return Encoding.GetEncoding(name.Trim() is "x-sjis" ? "shift_jis" : name.Trim()); } catch (ArgumentException) { return null; }
    }

    /// <summary>Pieces from the whole file, cut at line ends or spaces, where there are letters outside ASCII.</summary>
    static byte[] Sample(byte[] b)
    {
        if (b.Length <= 90_000) return b;
        using var ms = new MemoryStream();
        for (var i = 0; i < 6; i++)
        {
            var from = (int)((long)(b.Length - 15_000) * i / 5);
            while (from > 0 && from < b.Length && b[from - 1] is not (0x0A or 0x20)) from++;
            var to = Math.Min(b.Length, from + 15_000);
            while (to > from && to < b.Length && b[to] is not (0x0A or 0x20)) to--;
            ms.Write(b, from, Math.Max(0, to - from)); ms.WriteByte(0x0A);
        }
        return ms.ToArray();
    }

    /// <summary>How much a decoded text looks like language: known words count most, impossible characters and letter mixtures count against it.</summary>
    static (double Score, double Fit) Score(byte[] sample, Encoding e, bool english)
    {
        var text = Encoding.GetEncoding(e.CodePage, EncoderFallback.ReplacementFallback, new DecoderReplacementFallback("\uFFFD")).GetString(sample);
        text = MarkupWord().Replace(text, " ");
        int foreign = 0, wrong = 0, right = 0, inWords = 0;
        // a text in Latin letters has hardly any of another script
        var latin = text.Count(char.IsAsciiLetter); var mostlyLatin = latin > 50 && latin > text.Count(c => c >= 128 && char.IsLetter(c)) * 3;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c < 128) continue;
            foreign++;
            if (char.IsLetter(c) && (i > 0 && char.IsLetter(text[i - 1]) || i + 1 < text.Length && char.IsLetter(text[i + 1]))) inWords++;
            if (c is '\uFFFD' or >= '\u0080' and <= '\u009F' or >= '\uE000' and <= '\uF8FF') { wrong += 3; continue; }
            var prev = i > 0 ? text[i - 1] : ' '; var next = i + 1 < text.Length ? text[i + 1] : ' ';
            var cat = char.GetUnicodeCategory(c);
            // a lone letter that is no word of any language ("\u00C2 " for a sign of the print)
            if (c is '‰' or '†' or '‡' or '„' or '‚' && char.IsLetter(prev) || c == '•' && char.IsLetter(prev) != char.IsLetter(next) || c == '–' && char.IsLower(prev) && char.IsLower(next)) wrong++;
            if (mostlyLatin && char.IsLetter(c) && !char.IsLetter(prev) && !char.IsLetter(next) && prev != '\'' && next != '\'' && !(prev is ' ' or '\u201C' or '(' or '"' or '\n' && "àáâéèêìíòóôùúåæøőÀÁÉÈÊÍÌÓÒÔÚÙÅÆØŐãñõĩũýỳ".Contains(c))) wrong++;
            if (cat == UnicodeCategory.NonSpacingMark && !char.IsLetter(prev) && char.GetUnicodeCategory(prev) != UnicodeCategory.NonSpacingMark) wrong++;
            // quotation marks where they belong
            if (c is '“' or '‘' or '«' or '„' && !char.IsLetterOrDigit(prev) && char.IsLetter(next) || c is '”' or '’' or '»' && !char.IsWhiteSpace(prev) && !char.IsLetter(next) || c == '’' && char.IsLetter(prev) && char.IsLetter(next) || c is '—' or '…' || c == '–' && !(char.IsLetter(prev) && char.IsLetter(next))) right++;
            if (english && char.IsLetter(c)) wrong++;
            // "ìLet": a small letter in front of a capital
            if (mostlyLatin && char.IsLower(c) && char.IsAsciiLetterUpper(next) && !char.IsLetter(prev)) wrong++;
            // "ÔÔWade": two accented capitals, or one in front of a capitalised word, are quotation marks of another set
            if (mostlyLatin && char.IsUpper(c) && (next == c || prev == c || !char.IsLetter(prev) && char.IsAsciiLetterUpper(next) && i + 2 < text.Length && char.IsAsciiLetterLower(text[i + 2]))) wrong++;
            // a big letter inside a word of small ones, a sign between two letters, two scripts in one word
            if (cat == UnicodeCategory.UppercaseLetter && char.IsLower(prev)) wrong++;
            else if (cat is UnicodeCategory.OtherSymbol or UnicodeCategory.CurrencySymbol or UnicodeCategory.MathSymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.OtherNumber or UnicodeCategory.Control) wrong++;
            else if (cat is UnicodeCategory.OtherPunctuation or UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OpenPunctuation && char.IsLetter(prev) && char.IsLetter(next) && c is not ('\u2019' or '\u00B7') && !LanguageGuess.IsUnspaced(prev)) wrong++;
            else if (char.IsLetter(c) && !IsLatin(c) && (mostlyLatin || prev < 128 && char.IsAsciiLetter(prev))) wrong++;
        }
        if (foreign == 0) return (0, 0);
        var (fit, _) = LanguageGuess.ForeignFit(text, mostlyLatin);
        // lone letters between ASCII words prove nothing
        if (mostlyLatin) fit *= Math.Min(1, 1.5 * inWords / foreign);
        return (fit * 2 - (double)wrong / foreign + 0.4 * right / foreign, fit);
    }

    static bool IsLatin(char c) => c is < '\u0250' or >= '\u1E00' and <= '\u1EFF' or >= '\u0300' and <= '\u036F' or 'ʻ' or 'ʼ' or 'ˊ';

    // ---- text that was decoded wrongly before it was saved -------------------------------------------------------------------

    /// <summary>"GÃ¶ttlich" → "Göttlich", when the whole file is written so.</summary>
    static string Fix(string text, out bool changed)
    {
        changed = false;
        for (var round = 0; round < 2; round++)   // some files went through it twice
        {
            var found = false;
            foreach (var cp in new[] { 1252, 1251, 1250, 1254, 850, 437 })
            {
                var map = Reverse(cp);
                int good = 0, other = 0, foreign = 0;
                foreach (var run in Runs(text, 200_000))
                {
                    foreign++;
                    if (Undo(run, map) is not null) good++; else if (run.Length > 1) other++;
                }
                // hardly any real text has such pairs; it takes a good number of them, and more than of the letters that do not fit
                if (good < 3 || good <= other * 3 || good * 5 < foreign * 2) continue;
                var fixedText = ReplaceRuns(text, map);
                if (LanguageGuess.ForeignFit(Part(fixedText)).Share + 0.001 < LanguageGuess.ForeignFit(Part(text)).Share) continue;
                text = fixedText; found = changed = true;
                break;
            }
            if (!found) break;
        }
        return text;
    }

    static string Part(string s) => s.Length <= 60_000 ? s : s.Substring(s.Length / 3, 60_000);

    static readonly Dictionary<int, Dictionary<char, byte>> ReverseMaps = [];
    static Dictionary<char, byte> Reverse(int cp)
    {
        lock (ReverseMaps)
        {
            if (ReverseMaps.TryGetValue(cp, out var d)) return d;
            d = [];
            var e = Encoding.GetEncoding(cp);
            for (var i = 0x80; i < 0x100; i++) { var s = e.GetString([(byte)i]); if (s.Length == 1 && s[0] != '\uFFFD') d.TryAdd(s[0], (byte)i); }
            for (var i = 0x80; i < 0xA0; i++) d.TryAdd((char)i, (byte)i);   // bytes the set leaves open come through as they are
            return ReverseMaps[cp] = d;
        }
    }

    static IEnumerable<string> Runs(string text, int max)
    {
        var end = Math.Min(text.Length, max);
        for (var i = 0; i < end; i++)
        {
            if (text[i] < 128) continue;
            var j = i; while (j < end && text[j] >= 128) j++;
            yield return text[i..j];
            i = j;
        }
    }

    static string? Undo(string run, Dictionary<char, byte> map)
    {
        if (run.Length < 2) return null;
        var bytes = new byte[run.Length];
        for (var i = 0; i < run.Length; i++) { if (!map.TryGetValue(run[i], out var b)) return null; bytes[i] = b; }
        var (bad, multi) = CheckUtf8(bytes);
        return bad == 0 && multi > 0 ? Encoding.UTF8.GetString(bytes) : null;
    }

    static string ReplaceRuns(string text, Dictionary<char, byte> map)
    {
        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length;)
        {
            if (text[i] < 128) { sb.Append(text[i++]); continue; }
            var j = i; while (j < text.Length && text[j] >= 128) j++;
            var run = text[i..j];
            sb.Append(Undo(run, map) ?? run);
            i = j;
        }
        return sb.ToString();
    }

    /// <summary>Places that look like text decoded wrongly ("Ã¶", "Ð°", "â€œ"), for the check after an import.</summary>
    public static int WrongPairs(string text)
    {
        if (!text.Any(c => c is '\u00C2' or '\u00C3' or '\u00D0' or '\u00D1' or '\u00E2' or '\u00CE' or '\u00CF')) return 0;
        return Runs(text, int.MaxValue).Count(r => r[0] is '\u00C2' or '\u00C3' or '\u00D0' or '\u00D1' or '\u00E2' or '\u00CE' or '\u00CF' && Undo(r, Reverse(1252)) is not null);
    }

    [GeneratedRegex(@"(?:encoding|charset)\s*=\s*[""']?\s*([A-Za-z0-9_-]{3,20})", RegexOptions.IgnoreCase)] private static partial Regex DeclaredCharset();
    [GeneratedRegex(@"\x1B(?:\$[@B]|\([BJ])")] private static partial Regex Iso2022();
    [GeneratedRegex(@"<[^<>]{1,200}>|\\[a-z]+\d*\*?")] private static partial Regex MarkupWord();
}
