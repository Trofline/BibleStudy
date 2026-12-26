using System.Text;

namespace BibleStudy.Core.Search;

/// <summary>
/// Makes words comparable that are only nearly the same: how a word sounds (<see cref="Sound"/>: Himmel and himel, Volk and folk are one) and what
/// is left without its ending (<see cref="Stem"/>: Hirte, Hirten; geliebt, liebte). For finding what was half remembered; the exact search does not use it.
/// </summary>
public static class WordKeys
{
    /// <summary>The word without capitals, accents and doubled letters, and with letters that sound alike made one.</summary>
    public static string Sound(string word, string language)
    {
        var s = SearchQuery.Fold(SearchQuery.Composed(word), true);
        if (language == "de") s = s.Replace("ph", "f").Replace("th", "t").Replace("ck", "k").Replace("tz", "z").Replace("dt", "t").Replace('v', 'f').Replace('y', 'i').Replace("ae", "a").Replace("oe", "o").Replace("ue", "u");
        else if (language == "ru") s = s.Replace('ё', 'е');
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (sb.Length > 0 && sb[^1] == c && !char.IsDigit(c)) continue;
            if (language == "de" && c == 'h' && i > 0 && "aeiou".Contains(s[i - 1]) && (i + 1 == s.Length || !"aeiouc".Contains(s[i + 1]))) continue;   // an h that only makes the vowel long: sehr, Schuh
            sb.Append(c);
        }
        if (language == "de" && sb.Length > 1 && sb[^1] == 'd') sb[^1] = 't';   // und and unt sound the same
        return sb.ToString();
    }

    static readonly Dictionary<string, string[]> Endings = new()
    {
        ["de"] = ["enden", "ern", "ender", "endes", "ende", "end", "eten", "ete", "sten", "ste", "ten", "ter", "tes", "tem", "te", "est", "en", "er", "es", "em", "et", "st", "e", "n", "s", "t"],
        ["en"] = ["ings", "ing", "edst", "ed", "eth", "est", "es", "ly", "s", "e", "y", "i"],
        ["es"] = ["ariamos", "ieramos", "aremos", "eremos", "iremos", "abamos", "iendo", "ieron", "aron", "ando", "aban", "adas", "ados", "idas", "idos", "aste", "iste", "amos", "emos", "imos", "aba", "ada", "ado", "ida", "ido", "ara", "era", "ira", "ian", "ia", "io", "ar", "er", "ir", "as", "os", "es", "an", "en", "a", "o", "e", "s"],
        ["fr"] = ["eraient", "erait", "erent", "aient", "erons", "eront", "antes", "ants", "ante", "ant", "ait", "ais", "ons", "ent", "ez", "ees", "ee", "es", "er", "ir", "it", "is", "e", "s", "t"],
        ["ru"] = ["иями", "ями", "ами", "ыми", "ими", "ого", "его", "ому", "ему", "ешь", "ишь", "ете", "ите", "ает", "али", "ила", "ала", "ила", "или", "ить", "ать", "еть", "ует", "ают", "ает", "ьте", "ого", "ия", "ие", "ию", "ии", "ий", "ый", "ой", "ая", "яя", "ое", "ее", "ые", "ов", "ев", "ей", "ам", "ям", "ах", "ях", "ом", "ем", "ым", "им", "ую", "юю", "ет", "ит", "ут", "ют", "ат", "ят", "ал", "ил", "ел", "а", "я", "о", "е", "ы", "и", "у", "ю", "ь", "й", "л"],
        ["pt"] = ["ando", "endo", "indo", "aram", "eram", "iram", "ado", "ada", "ido", "ida", "ou", "ar", "er", "ir", "as", "os", "es", "a", "o", "e", "s"],
        ["it"] = ["ando", "endo", "ato", "ata", "ati", "uto", "are", "ere", "ire", "a", "e", "i", "o"],
        ["nl"] = ["ende", "end", "en", "de", "te", "e", "s", "t"],
    };

    /// <summary>What remains of a word (as <see cref="Sound"/> writes it) without its ending; irregular forms go to their base form.</summary>
    public static string Stem(string sound, string language)
    {
        if (Irregular(language).TryGetValue(sound, out var known)) return known;
        return Cut(sound, language);
    }

    static string Cut(string s, string language)
    {
        if (!Endings.TryGetValue(language, out var endings)) return s;
        if (language == "de" && s.Length > 6 && s.StartsWith("ge", StringComparison.Ordinal) && (s[^1] is 't' || s.EndsWith("en", StringComparison.Ordinal))) s = s[2..];   // geliebt, gegeben
        foreach (var e in endings) if (s.Length - e.Length >= 3 && s.EndsWith(e, StringComparison.Ordinal)) return s[..^e.Length];
        return s;
    }

    static readonly Dictionary<string, Dictionary<string, string>> IrregularForms = [];
    static Dictionary<string, string> Irregular(string language)
    {
        lock (IrregularForms)
        {
            if (IrregularForms.TryGetValue(language, out var known)) return known;
            var table = language switch { "de" => SearchEngine.Irregular, "en" => SearchEngine.EnglishIrregular, _ => [] };
            var forms = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (word, all) in table)
                foreach (var form in all.Append(word)) forms.TryAdd(Sound(form.Replace("'", ""), language), Cut(Sound(word, language), language));
            return IrregularForms[language] = forms;
        }
    }

    /// <summary>How many letters are added, left out, changed or swapped with their neighbour; stops above <paramref name="max"/>.</summary>
    public static int Distance(string a, string b, int max)
    {
        if (Math.Abs(a.Length - b.Length) > max) return max + 1;
        Span<int> older = stackalloc int[b.Length + 1], old = stackalloc int[b.Length + 1], now = stackalloc int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) old[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            now[0] = i; var best = i;
            for (var j = 1; j <= b.Length; j++)
            {
                now[j] = Math.Min(Math.Min(old[j], now[j - 1]) + 1, old[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) now[j] = Math.Min(now[j], older[j - 2] + 1);
                best = Math.Min(best, now[j]);
            }
            if (best > max) return max + 1;
            var free = older; older = old; old = now; now = free;
        }
        return old[b.Length];
    }

    /// <summary>How many wrong letters a word of this length may have: one in short words, two from seven letters on, three in very long ones.</summary>
    public static int Slips(int length) => length < 4 ? 0 : length < 7 ? 1 : length < 12 ? 2 : 3;
}
