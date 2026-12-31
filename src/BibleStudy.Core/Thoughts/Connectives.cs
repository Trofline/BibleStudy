using System.Globalization;
using System.Text;

namespace BibleStudy.Core.Thoughts;

/// <summary>What a line does for the line it belongs to. The names are kept in the vault as they are; the empty name is "nothing said".</summary>
public static class LinkKind
{
    public const string None = "", Reason = "reason", Purpose = "purpose", Result = "result", Contrast = "contrast", Condition = "condition", Concession = "concession",
        Comparison = "comparison", Time = "time", Means = "means", Content = "content", Series = "series";

    public static readonly string[] All = [Reason, Purpose, Result, Contrast, Condition, Concession, Comparison, Time, Means, Content, Series];

    /// <summary>Such a line hangs on another one and is set in under it; a contrast, a result or a further point stands beside it.</summary>
    public static bool IsUnder(string kind) => kind is Reason or Purpose or Condition or Concession or Comparison or Time or Means or Content;
}

/// <summary>A piece of a text without a gap: a word with its signs, or one character of a script that has no spaces.</summary>
public readonly record struct TextWord(int Start, int End);

/// <summary>A connecting word found in a line: from where to where it stands, and what it usually says.</summary>
public readonly record struct LinkWord(int Start, int End, string Kind);

/// <summary>
/// The small words that carry an argument ("denn", "damit", "aber" …) in the languages of the program and in Greek and Hebrew. What they say depends on the sentence,
/// so this is a proposal that the user can change; in a language that is not here the lines are made by the punctuation alone.
/// </summary>
public static class Connectives
{
    /// <summary>Where a word counts: anywhere; after a sign or at the start of a verse; only after a comma; only where a sentence or verse begins; or a little later in its clause ("Gott aber").</summary>
    enum At { Anywhere, Clause, Comma, Sentence, Late }

    sealed record Entry(string[] Words, string Kind, At Where);

    /// <summary>"so" after a clause that was put in front: back to the main thought.</summary>
    internal const string Main = "main";

    static readonly Dictionary<string, Entry[]> ByLanguage = new()
    {
        ["de"] = Read("""
            reason   . weil; zumal
            reason   , denn
            reason   ,, da
            purpose  . auf dass; auf daß
            purpose  , damit; dass nicht; daß nicht
            purpose  ,, um
            result   . sodass; so dass; sodaß; so daß
            result   , darum; deshalb; deswegen; daher; also; folglich; somit; demnach; infolgedessen
            contrast , aber; sondern; doch; jedoch; hingegen; dagegen; vielmehr; nicht aber
            condition . falls; es sei denn; sofern
            condition , wenn; wofern; wo aber
            concession . obwohl; obgleich; obschon; wiewohl
            concession , auch wenn; ob auch; wenn auch; selbst wenn
            comparison . gleichwie; ebenso wie; so wie; genauso wie
            comparison , wie; gemäß; ebenso
            time     , als; nachdem; bis; während; sobald; solange; bevor; ehe
            means    . indem
            means    , dadurch dass; dadurch
            content  , dass; daß; nämlich
            series   ! und; auch; sowie; ferner; oder; noch
            contrast ~ aber; jedoch
            reason   ~ nämlich
            result   ~ also; nun
            main     ,, so; dann
            """),
        ["en"] = Read("""
            reason   . because; since; inasmuch as; forasmuch as
            reason   , for; seeing that
            purpose  . so that; in order that; in order to; to the end that; lest
            purpose  ,, that
            result   . as a result
            result   , therefore; wherefore; thus; hence; so then; consequently; accordingly; for this reason; so; then
            contrast , but; yet; however; nevertheless; rather; instead; on the contrary
            condition . unless; provided that; except that
            condition , if; even if
            concession . although; though; even though
            comparison . just as; even as; according as; in the same way; likewise
            comparison , as; like; according to
            time     , when; whenever; while; after; before; until; till; once; as soon as
            means    ,, by
            content  , that is; namely
            series   ! and; also; moreover; furthermore; or; nor; neither
            contrast ~ however
            result   ~ therefore; then
            main     ,, then; so
            """),
        ["es"] = Read("""
            reason   . porque; ya que; puesto que
            reason   , pues; pues que
            purpose  . para que; a fin de que; a fin de
            result   . de modo que; de manera que; de suerte que
            result   , por tanto; por lo tanto; por eso; por esto; por consiguiente; así que; así pues; luego
            contrast , pero; mas; sino; sin embargo; antes; antes bien; más bien; empero
            condition . a menos que; con tal que; con tal de que; a no ser que
            condition , si
            concession . aunque; a pesar de que; aun cuando
            comparison . así como; de la misma manera; del mismo modo; tal como
            comparison , como; según; conforme a
            time     . después que; después de que; hasta que; antes que; antes de que; mientras que
            time     , cuando; mientras
            content  ,, que
            content  , es decir; esto es
            series   ! y; e; también; además; o; ni
            result   ~ pues
            contrast ~ sin embargo; empero
            main     ,, entonces
            """),
        ["fr"] = Read("""
            reason   . parce que; parce qu'; puisque; puisqu'; vu que; attendu que
            reason   , car
            purpose  . afin que; afin qu'; afin de; afin d'; pour que; pour qu'; de peur que; de peur qu'
            result   . de sorte que; de sorte qu'; si bien que; si bien qu'
            result   , c'est pourquoi; donc; ainsi; par conséquent; dès lors; voilà pourquoi
            contrast , mais; cependant; toutefois; or; pourtant; au contraire; néanmoins
            condition . à moins que; à moins qu'; pourvu que; pourvu qu'
            condition , si; s'il; s'ils
            concession . bien que; bien qu'; quoique; quoiqu'; même si
            comparison . de même que; de même qu'; ainsi que; ainsi qu'; tout comme
            comparison , comme; selon; selon que; de même
            time     . après que; après qu'; jusqu'à ce que; jusqu'à ce qu'; avant que; avant qu'; tandis que; tandis qu'
            time     , quand; lorsque; lorsqu'; pendant que; dès que
            content  , c'est-à-dire; à savoir
            series   ! et; aussi; de plus; ou; ni
            reason   ~ en effet
            contrast ~ cependant; toutefois
            result   ~ donc
            main     ,, alors
            """),
        ["ru"] = Read("""
            reason   . потому что; так как; поскольку
            reason   , ибо
            purpose  . чтобы; дабы; для того чтобы; чтоб
            result   . так что
            result   , поэтому; посему; потому; итак; следовательно; значит; сего ради
            contrast , но; а; однако; напротив; только
            condition , если; ежели; разве; если бы
            concession . хотя; несмотря на то что
            comparison . подобно как; подобно тому как; так же как; равно как
            comparison , как; словно; по
            time     . после того как; прежде нежели; до тех пор пока
            time     , когда; пока; доколе; едва
            content  ,, что
            content  , то есть
            series   ! и; также; или; ни; притом
            contrast ~ же; однако
            result   ~ итак
            main     ,, то; тогда
            """),
        ["grc"] = Read("""
            reason   . διοτι; επειδη; επειδηπερ
            reason   , οτι; επει
            purpose  . ινα; οπως; μηποτε
            result   . ωστε
            result   , διο; αρα; δια τουτο; διοπερ; τοιγαρουν; ουκουν
            contrast . αλλα; αλλ
            contrast , πλην; μενουνγε
            condition , ει; εαν; ειπερ; ει μη; εαν μη
            concession . καιπερ; καιτοι
            comparison . καθως; ωσπερ; καθαπερ; καθο
            comparison , ως; κατα
            time     . οταν; οποτε
            time     , οτε; εως; αχρι; πριν
            series   ! και; ουδε; μηδε; ουτε; μητε; ετι
            reason   ~ γαρ
            result   ~ ουν; τοινυν
            contrast ~ δε
            """),
        ["hbo"] = Read("""
            reason   . כי; יען; יען אשר
            purpose  . למען; פן; לבלתי; בעבור
            result   , לכן; על כן; ועתה; לכן
            condition , אם; ואם; לו; לולי
            contrast , אך; אבל; אולם; ואולם
            comparison . כאשר; כן
            time     , עד; אחר; אחרי; בטרם; אז
            series   ! וגם; גם; אף
            """),
    };

    static Entry[] Read(string table) =>
    [.. table.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).SelectMany(line =>
    {
        var parts = line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var where = parts[1] switch { "." => At.Anywhere, "," => At.Clause, ",," => At.Comma, "!" => At.Sentence, _ => At.Late };
        return parts[2].Split(';', StringSplitOptions.TrimEntries).Select(p => new Entry(p.Split(' '), parts[0], where));
    }).OrderByDescending(e => e.Words.Length)];   // "so dass" before "so"

    /// <summary>The language as it is known here ("deu" → "de"), or "" when its connecting words are not known. The script counts more than what was said.</summary>
    public static string LanguageOf(string? code, string text)
    {
        int greek = 0, hebrew = 0, russian = 0, latin = 0;
        foreach (var c in text)
            if (c is >= '\u0370' and <= '\u03FF' or >= '\u1F00' and <= '\u1FFF') greek++;
            else if (c is >= '\u05D0' and <= '\u05EA') hebrew++;
            else if (c is >= '\u0400' and <= '\u04FF') russian++;
            else if (char.IsAsciiLetter(c)) latin++;
        if (greek > latin + hebrew + russian) return "grc";
        if (hebrew > latin + greek + russian) return "hbo";
        var known = (code ?? "").Split('-', '_')[0].ToLowerInvariant() switch
        {
            "de" or "deu" or "ger" => "de", "en" or "eng" or "enm" => "en", "es" or "spa" => "es", "fr" or "fra" or "fre" => "fr", "ru" or "rus" => "ru", _ => "",
        };
        return known.Length == 0 || (known == "ru") != (russian > latin) ? "" : known;
    }

    // ---- words -----------------------------------------------------------------------------------------------------------------

    static bool IsUnspaced(char c) => c is >= '\u3040' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF' or >= '\u0E00' and <= '\u0EFF' or >= '\u1000' and <= '\u109F' or >= '\u1780' and <= '\u17FF';
    static bool IsOpening(char c) => c is '(' or '[' or '{' or '«' or '„' or '“' or '‘' or '‚' or '‹' or '「' or '『' or '（' or '《' or '¿' or '¡';

    /// <summary>
    /// The words of a text, each with the signs that belong to it: closing ones and dashes stay with the word before, opening ones go with the word after.
    /// A line can begin at every one of them.
    /// </summary>
    public static List<TextWord> Words(string text)
    {
        var words = new List<TextWord>();
        var i = 0; int? opened = null;
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i])) { i++; continue; }
            var start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]))
            {
                if (i > start && IsUnspaced(text[i]) && char.IsLetter(text[i]) && text[start..i].Any(char.IsLetterOrDigit)) break;
                i++;
            }
            if (!text[start..i].Any(char.IsLetterOrDigit))   // signs alone
            {
                if (IsOpening(text[start])) { opened ??= start; continue; }
                if (words.Count > 0 && opened is null) { words[^1] = new(words[^1].Start, i); continue; }
                opened ??= start; continue;
            }
            words.Add(new(opened ?? start, i)); opened = null;
        }
        if (opened is not null && words.Count > 0) words[^1] = new(words[^1].Start, text.Length);
        return words;
    }

    /// <summary>A word as it is compared: small letters without signs, accents (Greek) and vowel points (Hebrew).</summary>
    internal static string Bare(string word, string language)
    {
        if (language == "hbo" && word.IndexOf('\u05BE') is > 0 and var joined) word = word[..joined];   // "כי־אם" is two words joined by a line
        if (language is "grc" or "hbo") word = word.Normalize(NormalizationForm.FormD);
        var b = new StringBuilder(word.Length);
        foreach (var c in word)
            if (char.IsLetter(c)) b.Append(char.ToLowerInvariant(c));
            else if (c is '\'' or '’' or '-' && language is not ("grc" or "hbo") && b.Length > 0) b.Append(c == '’' ? '\'' : c);
        while (b.Length > 0 && b[^1] == '-') b.Length--;
        return language is "fr" ? b.ToString() : b.ToString().TrimEnd('\'');
    }

    /// <summary>How a word ends its clause: 0 = not at all, 1 = a comma or dash, 2 = the end of a sentence (also a semicolon).</summary>
    internal static int Pause(ReadOnlySpan<char> word)
    {
        var end = word.Length;
        while (end > 0 && (char.IsWhiteSpace(word[end - 1]) || word[end - 1] is ')' or ']' or '"' or '\'' or '”' or '“' or '’' or '‘' or '»' or '«' or '›' or '‹' or '」' or '』' or '）' or '¶')) end--;
        if (end == 0) return 0;
        switch (word[end - 1])
        {
            case '.':
                // "1." and "z." end no sentence
                var letters = 0; foreach (var c in word[..(end - 1)]) if (char.IsLetter(c)) letters++;
                return letters > 1 ? 2 : 0;
            case ';' or ':' or '!' or '?' or '·' or '\u0387' or '…' or '。' or '！' or '？' or '；' or '：' or '؟' or '؛' or '۔' or '।' or '։' or '\u05C3': return 2;
            case ',' or '–' or '—' or '،' or '、' or '，': return 1;
        }
        // the strongest pause inside a Hebrew verse is written as an accent
        return word.Contains('\u0591') ? 1 : 0;
    }

    /// <summary>
    /// The connecting word at <paramref name="i"/>, if one stands there. <paramref name="pause"/> is how the word before ended (see <see cref="Pause"/>), <paramref name="starts"/>
    /// whether a verse or the text begins here.
    /// </summary>
    static (LinkWord Word, int Count)? Find(string text, IReadOnlyList<TextWord> words, int i, string language, int pause, bool starts)
    {
        if (!ByLanguage.TryGetValue(language, out var entries)) return null;
        string At_(int k) => k < words.Count ? Bare(text[words[k].Start..words[k].End], language) : "";
        var first = At_(i);
        if (first.Length == 0) return null;
        foreach (var e in entries)
        {
            var fits = e.Where switch { At.Anywhere => true, At.Clause => pause > 0 || starts, At.Comma => pause == 1, At.Sentence => pause == 2 || starts, _ => false };
            if (!fits) continue;
            var same = true; var cut = 0;
            for (var k = 0; same && k < e.Words.Length; k++)
            {
                var have = k == 0 ? first : At_(i + k); var want = e.Words[k];
                // "afin qu'il": the last word may go on
                if (want.EndsWith('\'')) { same = have.Length > want.Length && have.StartsWith(want, StringComparison.Ordinal); cut = have.Length - want.Length; }
                else same = have == want;
                if (same && k < e.Words.Length - 1 && Pause(text.AsSpan(words[i + k].Start, words[i + k].End - words[i + k].Start)) > 0) same = false;
            }
            if (!same || language == "de" && first == "damit" && IsWherewith(text, words, i)) continue;
            var last = words[i + e.Words.Length - 1];
            if (language == "hbo" && text.IndexOf('\u05BE', last.Start, last.End - last.Start) is > 0 and var joined) last = new(last.Start, joined);
            return (new LinkWord(words[i].Start, TrimmedEnd(text, last, cut), e.Kind), e.Words.Length);
        }
        if (pause == 2 || starts)
            for (var k = i + 1; k <= i + 3 && k < words.Count; k++)   // "Gott aber", "οὕτως γὰρ"
            {
                if (Pause(text.AsSpan(words[k - 1].Start, words[k - 1].End - words[k - 1].Start)) > 0) break;
                foreach (var e in entries)
                    if (e.Where == At.Late && e.Words.Select((w, n) => At_(k + n) == w).All(x => x)) return (new LinkWord(words[k].Start, TrimmedEnd(text, words[k + e.Words.Length - 1], 0), e.Kind), 1);
            }
        return null;
    }

    /// <summary>"durch seine große Liebe, damit er uns geliebt hat": in old German the word also means "with which", and then says no purpose.</summary>
    static bool IsWherewith(string text, IReadOnlyList<TextWord> words, int i)
    {
        var k = i; while (k < words.Count - 1 && Pause(text.AsSpan(words[k].Start, words[k].End - words[k].Start)) == 0) k++;
        if (k < i + 3 || Bare(text[words[k].Start..words[k].End], "de") is not ("hat" or "hast" or "habt")) return false;
        var done = Bare(text[words[k - 1].Start..words[k - 1].End], "de");
        return done.Length > 4 && done.StartsWith("ge", StringComparison.Ordinal) && (done.EndsWith('t') || done.EndsWith("en", StringComparison.Ordinal));
    }

    /// <summary>The end of a word without the signs behind it, and without <paramref name="cut"/> letters of what follows an apostrophe.</summary>
    static int TrimmedEnd(string text, TextWord w, int cut)
    {
        var end = w.End;
        while (end > w.Start && !char.IsLetter(text[end - 1]) && CharUnicodeInfo.GetUnicodeCategory(text[end - 1]) != UnicodeCategory.NonSpacingMark) end--;
        return Math.Max(w.Start + 1, end - cut);
    }

    /// <summary>The connecting word a line begins with (or has near its beginning), as places in the whole text.</summary>
    public static LinkWord? Of(string text, int from, int to, string language)
    {
        var line = text[from..to]; var words = Words(line);
        if (words.Count == 0) return null;
        // the pause before the line decides what may count here
        var before = Words(text[..from]); var pause = before.Count == 0 ? 2 : Math.Max(1, Pause(text.AsSpan(before[^1].Start, before[^1].End - before[^1].Start)));
        // a line made by hand begins where the user says: a word that needs the start of a sentence counts there too
        if ((Find(line, words, 0, language, pause, before.Count == 0) ?? Find(line, words, 0, language, 2, true)) is not { } hit) return null;
        // the word begins after an opening sign
        var start = hit.Word.Start; while (start < hit.Word.End - 1 && !char.IsLetter(line[start])) start++;
        return new LinkWord(start + from, hit.Word.End + from, hit.Word.Kind == Main ? LinkKind.None : hit.Word.Kind);
    }

    /// <summary>The lines a text falls into by its signs and connecting words: where each begins, how far it is set in and what it says.</summary>
    internal static List<(int At, int Level, string Kind)> Propose(string text, IReadOnlySet<int> verses, string language)
    {
        var words = Words(text); var lines = new List<(int At, int Level, string Kind)>();
        var least = language == "hbo" ? 1 : 2;   // a Hebrew word often says what takes two or three elsewhere
        var begun = 0; var opening = "";   // the word the line began with, and what the sentence began with
        for (var i = 0; i < words.Count; i++)
        {
            var pause = i == 0 ? 2 : Pause(text.AsSpan(words[i - 1].Start, words[i - 1].End - words[i - 1].Start));
            if (pause == 0 && (text[words[i].Start] is '(' or '[')) pause = 1;   // "(denn aus Gnade seid ihr gerettet)"
            var verse = i == 0 || verses.Any(v => v > words[i - 1].Start && v <= words[i].Start);
            var hit = Find(text, words, i, language, pause, verse);
            var kind = hit?.Word.Kind ?? "";
            if (kind == Main && (pause != 1 || lines[^1].Level == 0 || !(opening is LinkKind.Condition or LinkKind.Comparison or LinkKind.Concession or LinkKind.Time))) { hit = null; kind = ""; }
            if (pause < 2 && !verse && (hit is null || i - begun < least)) continue;
            if (pause == 2 && !verse && i - begun < 2 && lines.Count > 0 && hit is null) continue;   // "Wahrlich! Wahrlich!"
            int level;
            if (lines.Count == 0) level = 0;
            else if (pause == 2) level = LinkKind.IsUnder(kind) ? 1 : 0;
            else if (kind == Main) { level = lines[^1].Level - 1; kind = ""; opening = ""; }
            else if (LinkKind.IsUnder(kind)) level = lines[^1].Kind == kind ? lines[^1].Level : Math.Min(lines[^1].Level + 1, 3);
            else level = lines[^1].Level;
            if (pause == 2) opening = kind;
            lines.Add((words[i].Start, level, kind)); begun = i;
        }
        return lines;
    }
}
