using System.Text;

namespace BibleStudy.Core;

/// <summary>
/// Reads the morphology codes of the Open Scriptures Hebrew Bible (as STEPBible's TAHOT uses them, e.g. "HC/Vqw3ms") as English words,
/// in the style of the Berean interlinear the Old Testament shows ("Conjunction + Verb - Qal - Sequential Imperfect - 3rd Person Masculine Singular").
/// The first letter is the language (H Hebrew, A Aramaic); "/" separates prefix, word and suffix.
/// </summary>
public static class HebrewMorph
{
    static readonly Dictionary<char, string> HebrewStems = new()
    {
        ['q'] = "Qal", ['N'] = "Niphal", ['p'] = "Piel", ['P'] = "Pual", ['h'] = "Hiphil", ['H'] = "Hophal", ['t'] = "Hithpael", ['o'] = "Polel",
        ['O'] = "Polal", ['r'] = "Hithpolel", ['m'] = "Poel", ['M'] = "Poal", ['k'] = "Palel", ['K'] = "Pulal", ['Q'] = "Qal Passive", ['l'] = "Pilpel",
        ['L'] = "Polpal", ['f'] = "Hithpalpel", ['D'] = "Nithpael", ['j'] = "Pealal", ['i'] = "Pilel", ['u'] = "Hothpaal", ['c'] = "Tiphil",
        ['v'] = "Hishtaphel", ['w'] = "Nithpalel", ['y'] = "Nithpoel", ['z'] = "Hithpoel",
    };

    static readonly Dictionary<char, string> AramaicStems = new()
    {
        ['q'] = "Peal", ['Q'] = "Peil", ['u'] = "Hithpeel", ['p'] = "Pael", ['P'] = "Ithpaal", ['M'] = "Hithpaal", ['a'] = "Aphel", ['h'] = "Haphel",
        ['s'] = "Saphel", ['e'] = "Shaphel", ['H'] = "Hophal", ['i'] = "Ithpeel", ['t'] = "Hishtaphel", ['v'] = "Ishtaphel", ['w'] = "Hithaphel",
        ['o'] = "Polel", ['z'] = "Ithpoel", ['r'] = "Hithpolel", ['f'] = "Hithpalpel", ['b'] = "Hephal", ['c'] = "Tiphel", ['m'] = "Poel",
        ['l'] = "Palpel", ['L'] = "Ithpalpel", ['O'] = "Ithpolel", ['G'] = "Ittaphal",
    };

    static readonly Dictionary<char, string> VerbTypes = new()
    {
        ['p'] = "Perfect", ['q'] = "Consecutive Perfect", ['i'] = "Imperfect", ['w'] = "Consecutive Imperfect", ['h'] = "Cohortative",
        ['j'] = "Jussive", ['v'] = "Imperative", ['r'] = "Participle Active", ['s'] = "Participle Passive", ['a'] = "Infinitive Absolute",
        ['c'] = "Infinitive Construct",
    };

    static string Person(char c) => c switch { '1' => "1st Person", '2' => "2nd Person", '3' => "3rd Person", _ => "" };
    static string Gender(char c) => c switch { 'm' => "Masculine", 'f' => "Feminine", 'b' or 'c' => "Common", _ => "" };
    static string Number(char c) => c switch { 's' => "Singular", 'p' => "Plural", 'd' => "Dual", _ => "" };
    static string State(char c) => c switch { 'a' => "", 'c' => "Construct", 'd' => "Determined", _ => "" };

    /// <summary>"HC/Vqw3ms" → "Conjunction + Verb - Qal - Consecutive Imperfect - 3rd Person Masculine Singular"; "" for an empty code.</summary>
    public static string Describe(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "";
        var aramaic = code[0] == 'A';
        var body = code[0] is 'H' or 'A' ? code[1..] : code;
        return string.Join(" + ", body.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(s => Segment(s, aramaic)).Where(s => s.Length > 0));
    }

    static string Words(params string[] parts) => string.Join(" ", parts.Where(p => p.Length > 0));

    /// <summary>Person, gender, number (and state) from the letters after the part of speech, e.g. "3ms", "mpa".</summary>
    static string Pgn(string rest)
    {
        var parts = new List<string>();
        var i = 0;
        if (i < rest.Length && char.IsDigit(rest[i])) parts.Add(Person(rest[i++]));
        if (i < rest.Length) parts.Add(Gender(rest[i++]));
        if (i < rest.Length) parts.Add(Number(rest[i++]));
        if (i < rest.Length) parts.Add(State(rest[i]));
        return Words([.. parts]);
    }

    static string Segment(string s, bool aramaic)
    {
        if (s.Length == 0) return "";
        var type = s.Length > 1 ? s[1] : ' ';
        var rest = s.Length > 2 ? s[2..] : "";
        string Join(string head, string tail) => tail.Length > 0 ? $"{head} - {tail}" : head;
        switch (s[0])
        {
            case 'C': return "Conjunction";
            case 'c': return "Conjunction (consecutive)";
            case 'D': return "Adverb";
            case 'R': return type == 'd' ? "Preposition with article" : "Preposition";
            case 'A':
                var adjective = type switch { 'c' => "Number (cardinal)", 'o' => "Number (ordinal)", 'g' => "Adjective (gentilic)", _ => "Adjective" };
                return Join(adjective, Pgn(rest));
            case 'N':
                if (type == 'p') return "Noun - Proper Name";
                return Join(type == 'g' ? "Noun (gentilic)" : "Noun", Pgn(rest));
            case 'P':
                var pronoun = type switch { 'd' => "Demonstrative Pronoun", 'f' => "Indefinite Pronoun", 'i' => "Interrogative Pronoun", 'r' => "Relative Pronoun", _ => "Personal Pronoun" };
                return Join(pronoun, Pgn(rest));
            case 'S':
                return type switch
                {
                    'd' => "Directional He", 'h' => "Paragogic He", 'n' => "Paragogic Nun",
                    _ => Join("Pronominal Suffix", Pgn(rest)),
                };
            case 'T':
                return type switch
                {
                    'a' => "Particle of Affirmation", 'd' => "Article", 'e' => "Particle of Exhortation", 'i' => "Interrogative Particle",
                    'j' => "Interjection", 'm' => "Demonstrative Particle", 'n' => "Negative Particle", 'o' => "Direct Object Marker",
                    'r' => "Relative Particle", _ => "Particle",
                };
            case 'V':
                var stems = aramaic ? AramaicStems : HebrewStems;
                var sb = new StringBuilder("Verb");
                if (stems.TryGetValue(type, out var stem)) sb.Append(" - ").Append(stem);
                if (rest.Length > 0 && VerbTypes.TryGetValue(rest[0], out var form)) sb.Append(" - ").Append(form);
                if (rest.Length > 1 && Pgn(rest[1..]) is { Length: > 0 } pgn) sb.Append(" - ").Append(pgn);
                return sb.ToString();
            default: return s;
        }
    }
}
