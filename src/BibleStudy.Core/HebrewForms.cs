using System.IO.Compression;
using System.Text;
using BibleStudy.Core.Models;

namespace BibleStudy.Core;

/// <summary>
/// Word for word for a Hebrew text that has no interlinear of its own, such as the Hebrew New Testament of Salkinson and Ginsburg:
/// each word is looked up among the word forms of the Hebrew Old Testament, and the analysis that form has there most often
/// (transliteration, English meaning, Strong's number, grammar) is shown. Salkinson wrote in biblical Hebrew, so most words are found;
/// a form the Old Testament does not have (a Greek name, a word coined for the New Testament) stays without data.
/// The forms come from STEPBible's TAHOT (Tyndale House Cambridge, CC BY 4.0), built by tools/HebrewForms/build_hebrew_forms.py.
/// </summary>
public static class HebrewForms
{
    public const string Attribution = "TAHOT (Translators Amalgamated Hebrew OT), STEPBible / Tyndale House Cambridge, CC BY 4.0";

    /// <summary>One analysis: the columns of hebrew_forms.tsv.gz.</summary>
    public sealed record Form(string Text, string Translit, string Gloss, string Strongs, string Morph, int Count);

    /// <summary>How a word was found: as it stands, by its letters only (other vowels), after taking off a prefix such as "and", "the", "in", or not at all.</summary>
    public enum Match { Exact, Letters, Prefix, None }

    public sealed record Word(string Text, Form? Analysis, Match How);

    static readonly Lazy<(Dictionary<string, Form> Exact, Dictionary<string, Form> Letters)> Table = new(Load);

    static (Dictionary<string, Form>, Dictionary<string, Form>) Load()
    {
        var exact = new Dictionary<string, Form>(StringComparer.Ordinal);
        var letters = new Dictionary<string, Form>(StringComparer.Ordinal);
        using var s = typeof(HebrewForms).Assembly.GetManifestResourceStream("data/hebrew_forms.tsv.gz")!;
        using var reader = new StreamReader(new GZipStream(s, CompressionMode.Decompress), Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#')) continue;
            var c = line.Split('\t');
            if (c.Length < 6) continue;
            var f = new Form(c[0], c[1], c[2], c[3], c[4], int.TryParse(c[5], out var n) ? n : 1);
            exact[f.Text] = f;
            var key = Consonants(f.Text);
            if (!letters.TryGetValue(key, out var old) || old.Count < f.Count) letters[key] = f;
        }
        return (exact, letters);
    }

    static bool IsLetter(char c) => c is >= 'א' and <= 'ת';
    static bool IsPoint(char c) => c is >= 'ְ' and <= 'ּ' or 'ֿ' or 'ׁ' or 'ׂ' or 'ׇ';

    /// <summary>Unicode's canonical order of the Hebrew points under one letter (as NFD sorts them), so differently typed words compare equal.</summary>
    static int Order(char c) => c switch
    {
        >= 'ְ' and <= 'ֹ' => c - 'ְ' + 10,
        'ֻ' => 20, 'ּ' => 21, 'ֿ' => 23, 'ׁ' => 24, 'ׂ' => 25, 'ׇ' => 18, _ => 0,
    };

    /// <summary>
    /// Letters and vowel points only, in canonical order: without cantillation, meteg, maqaf and punctuation.
    /// Must stay the same as norm() in tools/HebrewForms/build_hebrew_forms.py.
    /// </summary>
    public static string Normalize(string word)
    {
        var sb = new StringBuilder(word.Length);
        var marks = new List<char>();
        void Flush()
        {
            marks.Sort((a, b) => Order(a).CompareTo(Order(b)));   // List.Sort is not stable, but equal classes do not occur twice under one letter
            sb.Append(marks.ToArray());
            marks.Clear();
        }
        foreach (var raw in word)
        {
            var c = raw == 'ֺ' ? 'ֹ' : raw;   // holam haser for vav: the same vowel
            if (IsLetter(c)) { Flush(); sb.Append(c); }
            else if (IsPoint(c) && sb.Length > 0) marks.Add(c);
        }
        Flush();
        return sb.ToString();
    }

    public static string Consonants(string word) => new([.. word.Where(IsLetter)]);

    /// <summary>The single letters that stand in front of a word: and, the, in, like, to, from, that.</summary>
    static readonly Dictionary<char, (string Gloss, string Morph, string Latin)> Prefixes = new()
    {
        ['ו'] = ("and", "C", "v"), ['ה'] = ("the", "Td", "h"), ['ב'] = ("in", "R", "b"), ['כ'] = ("like", "R", "k"),
        ['ל'] = ("to", "R", "l"), ['מ'] = ("from", "R", "m"), ['ש'] = ("that", "Tr", "sh"),
    };

    static Form? Find(string normal, out Match how)
    {
        var (exact, letters) = Table.Value;
        if (exact.TryGetValue(normal, out var f)) { how = Match.Exact; return f; }
        if (letters.TryGetValue(Consonants(normal), out f)) { how = Match.Letters; return f; }
        how = Match.None;
        return null;
    }

    /// <summary>The analysis of one word: as it stands, else by its letters, else after one or two prefixes (וּבְ, וְהַ, מֵהַ …).</summary>
    public static Word Analyze(string word)
    {
        var normal = Normalize(word);
        if (normal.Length == 0) return new(word, null, Match.None);
        if (Find(normal, out var how) is { } found) return new(word, found, how);
        var rest = normal;
        var glosses = new List<string>();
        var morphs = new List<string>();
        var latin = new StringBuilder();
        for (var i = 0; i < 2; i++)
        {
            if (rest.Length == 0 || !Prefixes.TryGetValue(rest[0], out var p)) break;
            var end = 1;
            while (end < rest.Length && !IsLetter(rest[end])) end++;
            var marks = rest[1..end];
            rest = rest[end..];
            if (Consonants(rest).Length < 2) break;   // what stays must still be a word
            glosses.Add(p.Gloss);
            morphs.Add(p.Morph);
            latin.Append(PrefixLatin(p.Latin, marks));
            if (Find(rest, out _) is { } main)
            {
                var language = main.Morph.Length > 0 ? main.Morph[0].ToString() : "H";
                return new(word, new Form(main.Text,
                    latin + main.Translit,
                    string.Join(' ', glosses) + " " + main.Gloss,
                    main.Strongs,
                    language + string.Join('/', morphs) + "/" + (main.Morph.Length > 1 ? main.Morph[1..] : ""),
                    main.Count), Match.Prefix);
            }
        }
        return new(word, null, Match.None);
    }

    /// <summary>A rough reading of a prefix letter with its vowel (וּ = u, וְ = ve, הַ = ha …).</summary>
    static string PrefixLatin(string latin, string marks)
    {
        if (latin == "v" && marks.Contains('ּ') && !marks.Any(m => m is >= 'ְ' and <= 'ֻ')) return "u";
        var vowel = marks.FirstOrDefault(m => m is >= 'ְ' and <= 'ֻ') switch
        {
            'ְ' or 'ֱ' or 'ֵ' or 'ֶ' => "e",
            'ֲ' or 'ַ' or 'ָ' => "a",
            'ִ' => "i",
            'ֳ' or 'ֹ' => "o",
            'ֻ' => "u",
            _ => "",
        };
        return latin + vowel;
    }

    /// <summary>Hebrew numerals: 19 = יט, 15 = טו, 16 = טז.</summary>
    public static string Numeral(int n)
    {
        var sb = new StringBuilder();
        foreach (var (value, letter) in new[] { (400, 'ת'), (300, 'ש'), (200, 'ר'), (100, 'ק') })
            while (n >= value) { sb.Append(letter); n -= value; }
        if (n == 15) return sb + "טו";
        if (n == 16) return sb + "טז";
        if (n >= 10) { sb.Append("יכלמנסעפצ"[n / 10 - 1]); n %= 10; }
        if (n > 0) sb.Append("אבגדהוזחט"[n - 1]);
        return sb.ToString();
    }

    /// <summary>
    /// The words of a verse, each with its analysis. A maqaf stays with the word before it (so the verse can be put together again);
    /// the verse number in Hebrew letters that the text starts with (יט) is left out.
    /// </summary>
    public static List<Word> AnalyzeVerse(string text, int verse)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c)) { if (current.Length > 0) tokens.Add(current.ToString()); current.Clear(); continue; }
            current.Append(c);
            if (c == '־') { tokens.Add(current.ToString()); current.Clear(); }
        }
        if (current.Length > 0) tokens.Add(current.ToString());
        if (tokens.Count > 0 && verse > 0 && Consonants(tokens[0]) == Numeral(verse) && Normalize(tokens[0]).Length == Consonants(tokens[0]).Length) tokens.RemoveAt(0);
        return [.. tokens.Where(t => t.Any(IsLetter)).Select(Analyze)];
    }

    /// <summary>The words as interlinear words, so the original-text tab shows them like the Old Testament's.</summary>
    public static List<InterlinearWord> ToInterlinear(IEnumerable<Word> words, string unknown) =>
        [.. words.Select((w, i) => w.Analysis is { } a
            ? new InterlinearWord(i + 1, "hebrew", w.Text, a.Translit, a.Morph, HebrewMorph.Describe(a.Morph), a.Strongs, a.Gloss)
            : new InterlinearWord(i + 1, "hebrew", w.Text, "", "", unknown, "", ""))];
}
