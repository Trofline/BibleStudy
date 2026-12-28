using System.Globalization;
using System.Text;

namespace BibleStudy.Core;

/// <summary>Someone who speaks in the Bible (or several who speak together: the crowd, the disciples).</summary>
public sealed record SpeakerRole(int Id, bool Several, IReadOnlyList<string> Names)
{
    static readonly string[] Languages = ["en", "de", "es", "fr", "ru"];

    /// <summary>The name in the language of the program; English for a language the list does not have.</summary>
    public string Name(string language) => Names[Math.Max(0, Array.IndexOf(Languages, language))];
}

/// <summary>What one role reads without a break; the text of a verse may be split among several.</summary>
public sealed record RolePart(int Verse, bool VerseStart, int Role, string Text);

/// <summary>A role of a passage as it is handed out: <see cref="Share"/> tells the narrators apart when several share the narration (0 = there is one).</summary>
public sealed record RoleTask(int Role, int Share, int Words, bool Several)
{
    public (int, int) Key => (Role, Share);
}

/// <summary>
/// Reading the Bible with assigned roles: who speaks where, how the text of any translation is divided among the narrator and the speakers, and a
/// fair distribution among the people of a group. Where a speech begins is known for the original text, as a share of the verse; in the translation
/// the nearest place that looks like it is taken: a quotation mark, a colon, else the end of a clause.
/// </summary>
public static class RoleReading
{
    public const int Narrator = -1;

    sealed record Speech(int FromVerse, int From, int ToVerse, int To, int Role);

    static readonly Lazy<(List<SpeakerRole> Roles, Dictionary<(string, int), List<(int Last, List<Speech> Speeches)>> Chapters)> Data = new(Load);

    public static IReadOnlyList<SpeakerRole> Roles => Data.Value.Roles;

    /// <summary>Whether anyone but the narrator speaks in the chapter.</summary>
    public static bool HasSpeakers(string book, int chapter) => Data.Value.Chapters.ContainsKey((book, chapter));

    static (List<SpeakerRole>, Dictionary<(string, int), List<(int, List<Speech>)>>) Load()
    {
        var roles = new List<SpeakerRole>();
        var chapters = new Dictionary<(string, int), List<(int, List<Speech>)>>();
        using var reader = new StreamReader(typeof(RoleReading).Assembly.GetManifestResourceStream("data/speakers.txt")!, Encoding.UTF8);
        static int Int(string s) => int.Parse(s, CultureInfo.InvariantCulture);
        static (int Verse, int Share) Place(string s, int whole) => s.Split('.') is [var v, var p] ? (Int(v), Int(p)) : (Int(s), whole);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            if (line[0] == '@')
            {
                var several = line[1] == '*';
                roles.Add(new(roles.Count, several, line[(several ? 2 : 1)..].Split('|')));
                continue;
            }
            var bar = line.IndexOf('|');
            var head = line[..bar].Split(' ');
            var speeches = new List<Speech>();
            foreach (var s in line[(bar + 1)..].Split(';'))
            {
                var eq = s.IndexOf('='); var dash = s.IndexOf('-');
                var (v1, a) = Place(s[..dash], 0); var (v2, b) = Place(s[(dash + 1)..eq], 100);
                speeches.Add(new(v1, a, v2, b, Int(s[(eq + 1)..])));
            }
            var key = (head[0], Int(head[1]));
            if (!chapters.TryGetValue(key, out var list)) chapters[key] = list = [];
            list.Add((Int(head[2]), speeches));
        }
        return (roles, chapters);
    }

    /// <summary>
    /// The verses of a chapter divided among the roles, in order. <paramref name="lastVerse"/> is the last verse of the whole chapter in this
    /// translation: it tells which way of numbering the Bible follows (Genesis 32 begins one verse earlier in many of them).
    /// </summary>
    public static List<RolePart> Divide(string book, int chapter, int lastVerse, IEnumerable<(int Verse, int End, string Text)> verses)
    {
        var speeches = Data.Value.Chapters.TryGetValue((book, chapter), out var kinds) ? kinds.MinBy(k => Math.Abs(k.Last - lastVerse)).Speeches : [];
        var parts = new List<RolePart>();
        foreach (var (verse, end, text) in verses)
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            // verses that stand together share the text evenly
            var last = Math.Max(verse, end); var count = last - verse + 1;
            var spans = new List<(double From, double To, int Role)>();
            foreach (var s in speeches)
                for (var v = Math.Max(verse, s.FromVerse); v <= Math.Min(last, s.ToVerse); v++)
                {
                    double from = v == s.FromVerse ? s.From : 0, to = v == s.ToVerse ? s.To : 100;
                    if (from <= 4) from = 0;
                    if (to >= 94) to = 100;
                    from = (v - verse + from / 100) / count; to = (v - verse + to / 100) / count;
                    if (spans.Count > 0 && spans[^1].Role == s.Role && from - spans[^1].To < 1e-6) spans[^1] = (spans[^1].From, to, s.Role);
                    else spans.Add((from, to, s.Role));
                }
            var first = true;
            foreach (var (role, piece) in SplitText(text.Trim(), spans)) { parts.Add(new(verse, first, role, piece)); first = false; }
        }
        return parts;
    }

    static bool IsQuote(char c) => c is '"' or '„' or '“' or '”' or '«' or '»' or '「' or '」' or '『' or '』';

    /// <summary>
    /// A translation that sets what is said in quotation marks tells exactly where a speech begins and ends, also where its words stand in another
    /// order than in the original ("Go," said Jesus. "Your son will live."). Null when the marks do not fit what is known of the verse.
    /// </summary>
    static List<(int Role, string Text)>? ByQuotes(string text, IReadOnlyList<(double From, double To, int Role)> spans)
    {
        var said = new List<(int From, int To)>();
        var open = -1; var any = false;
        for (var i = 0; i < text.Length; i++)
        {
            if (!IsQuote(text[i])) continue;
            // a mark before a word opens, one after a word or a full stop closes, whatever the language uses
            var opens = i + 1 < text.Length && !char.IsWhiteSpace(text[i + 1]) && (i == 0 || char.IsWhiteSpace(text[i - 1]) || text[i - 1] is '(' or ':' or '—' or '–' || IsQuote(text[i - 1]));
            if (opens) { if (open < 0) open = i; }
            else if (open >= 0 || !any) { said.Add((Math.Max(0, open), i + 1)); open = -1; }   // the first mark closes: the speech began in an earlier verse
            any = true;
        }
        if (open >= 0) said.Add((open, text.Length));
        if (said.Count == 0 || said.Count < spans.Count) return null;
        double length = text.Length;
        if (said.Sum(q => q.To - q.From) / length < 0.6 * spans.Sum(s => s.To - s.From)) return null;   // only what is quoted within the speech is marked

        // each piece goes to the speech it lies nearest to, in order, and nobody is left out
        int m = said.Count, k = spans.Count;
        var cost = new double[m, k]; var from = new int[m, k];
        for (var q = 0; q < m; q++)
            for (var s = 0; s < k; s++)
            {
                var own = Math.Abs((said[q].From + said[q].To) / 2 / length - (spans[s].From + spans[s].To) / 2);
                if (q == 0) { cost[q, s] = s == 0 ? own : double.PositiveInfinity; continue; }
                var stay = cost[q - 1, s]; var next = s > 0 ? cost[q - 1, s - 1] : double.PositiveInfinity;
                cost[q, s] = own + Math.Min(stay, next); from[q, s] = next < stay ? s - 1 : s;
            }
        if (double.IsInfinity(cost[m - 1, k - 1])) return null;
        var whose = new int[m];
        whose[m - 1] = k - 1;
        for (var q = m - 1; q > 0; q--) whose[q - 1] = from[q, whose[q]];

        var result = new List<(int, string)>();
        void Add(int role, string piece)
        {
            piece = piece.Trim();
            if (piece.Length == 0) return;
            if (result.Count > 0 && (result[^1].Item1 == role || !piece.Any(char.IsLetterOrDigit))) result[^1] = (result[^1].Item1, result[^1].Item2 + " " + piece);
            else result.Add((role, piece));
        }
        var at = 0;
        for (var q = 0; q < m; q++) { Add(Narrator, text[at..said[q].From]); Add(spans[whose[q]].Role, text[said[q].From..said[q].To]); at = said[q].To; }
        Add(Narrator, text[at..]);
        return result;
    }

    /// <summary>The text of one verse cut where the speaker changes; what stands between two speeches is the narrator's.</summary>
    public static List<(int Role, string Text)> SplitText(string text, IReadOnlyList<(double From, double To, int Role)> spans)
    {
        var roles = new List<int>(); var goals = new List<double>();   // goals[i]: where roles[i] ends and roles[i + 1] begins
        var at = 0.0;
        foreach (var (from, to, role) in spans)
        {
            if (from > at + 1e-6) { if (roles.Count > 0) goals.Add(at); roles.Add(Narrator); at = from; }
            if (roles.Count > 0) goals.Add(from);
            roles.Add(role); at = to;
        }
        if (roles.Count == 0) return [(Narrator, text)];
        if (at < 1 - 1e-6) { goals.Add(at); roles.Add(Narrator); }
        if (goals.Count == 0) return [(roles[0], text)];
        if (ByQuotes(text, spans) is { } quoted) return quoted;

        // the places where the text can be cut: before a word, with what stands there
        var places = new List<(int At, double Open, double Close)>();
        for (var i = 1; i < text.Length; i++)
        {
            var cjk = text[i] >= 0x2E80;   // no spaces between the words
            if (!char.IsWhiteSpace(text[i - 1]) && !(cjk && !char.IsLetterOrDigit(text[i - 1])) && !(IsQuote(text[i]) && text[i - 1] == ':')) continue;
            if (char.IsWhiteSpace(text[i])) continue;
            var b = i - 1;
            while (b > 0 && char.IsWhiteSpace(text[b])) b--;
            var closed = IsQuote(text[b]) || (b > 0 && IsQuote(text[b - 1]) && !char.IsLetterOrDigit(text[b]));
            var mark = text[b];
            for (var m = b; m > 0 && !char.IsLetterOrDigit(mark) && !".,;:!?".Contains(mark); ) mark = text[--m];
            var clause = ",;.!?:—–-)…،؛؟、。，：；！？·".Contains(text[b]) || closed;
            var opens = IsQuote(text[i]);
            var colon = mark is ':' or '：';
            places.Add((i, opens ? 0 : colon ? 0.04 : clause ? 0.3 : 0.9, closed ? 0 : text[i] is '(' or '—' or '–' ? 0.12 : clause ? opens ? 0.35 : 0.2 : 0.9));
        }
        if (places.Count < goals.Count)
        {
            var longest = 0; var best = -1.0;
            for (var i = 0; i < roles.Count; i++)
            {
                var length = (i < goals.Count ? goals[i] : 1) - (i > 0 ? goals[i - 1] : 0);
                if (length > best) { best = length; longest = i; }
            }
            return [(roles[longest], text)];
        }

        // the cheapest cuts in their order (dynamic programming over places and cuts)
        var n = places.Count; var k = goals.Count;
        var cost = new double[k, n]; var back = new int[k, n];
        for (var g = 0; g < k; g++)
        {
            var bestBefore = double.PositiveInfinity; var bestAt = -1;
            for (var p = 0; p < n; p++)
            {
                var own = Math.Abs((double)places[p].At / text.Length - goals[g]) + (roles[g + 1] == Narrator ? places[p].Close : roles[g] == Narrator ? places[p].Open : Math.Min(places[p].Open, places[p].Close));
                if (g == 0) { cost[g, p] = own; continue; }
                if (p > 0 && cost[g - 1, p - 1] < bestBefore) { bestBefore = cost[g - 1, p - 1]; bestAt = p - 1; }
                cost[g, p] = bestBefore + own; back[g, p] = bestAt;
            }
        }
        var chosen = new int[k];
        chosen[k - 1] = Enumerable.Range(k - 1, n - k + 1).MinBy(p => cost[k - 1, p]);
        for (var g = k - 1; g > 0; g--) chosen[g - 1] = back[g, chosen[g]];

        var result = new List<(int, string)>();
        for (var i = 0; i < roles.Count; i++)
        {
            var from = i == 0 ? 0 : places[chosen[i - 1]].At; var to = i == k ? text.Length : places[chosen[i]].At;
            var piece = text[from..to].Trim();
            if (result.Count > 0 && result[^1].Item1 == roles[i]) result[^1] = (roles[i], result[^1].Item2 + " " + piece);
            else result.Add((roles[i], piece));
        }
        return result;
    }

    // ---- handing the roles out ------------------------------------------------------------------------------------------

    static int Words(string text) => Math.Max(1, text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);

    /// <summary>
    /// The roles of a passage for so many people, in the order they first speak, and for each part which of them reads it. With more people than
    /// roles, or a lot to tell, the narration is divided among several, one after the other.
    /// </summary>
    public static (List<RoleTask> Tasks, int[] TaskOf) Tasks(IReadOnlyList<RolePart> parts, int people, bool severalByAll = false)
    {
        var words = parts.Select(p => Words(p.Text)).ToArray();
        var roles = parts.Where(p => p.Role != Narrator && !(severalByAll && Roles[p.Role].Several)).Select(p => p.Role).Distinct().Count();
        var told = Enumerable.Range(0, parts.Count).Where(i => parts[i].Role == Narrator).ToList();
        var narration = told.Sum(i => words[i]);
        var narrators = 1;
        if (people > 1 && told.Count > 0)
        {
            var fair = Math.Max(1.0, (double)words.Sum() / people);
            narrators = Math.Clamp(Math.Max(people - roles, Math.Min((int)(narration / fair), (people - 1) / 2)), 1, Math.Min(people, told.Count));
        }
        var tasks = new List<RoleTask>(); var taskOf = new int[parts.Count];
        double read = 0;
        for (var i = 0; i < parts.Count; i++)
        {
            var role = parts[i].Role; var share = 0;
            if (role == Narrator && narrators > 1)
            {
                share = 1 + Math.Min(narrators - 1, (int)((read + words[i] / 2.0) / narration * narrators));
                read += words[i];
            }
            var t = tasks.FindIndex(x => x.Key == (role, share));
            if (t < 0) { t = tasks.Count; tasks.Add(new(role, share, 0, role != Narrator && Roles[role].Several)); }
            tasks[t] = tasks[t] with { Words = tasks[t].Words + words[i] };
            taskOf[i] = t;
        }
        return (tasks, taskOf);
    }

    /// <summary>
    /// Who reads which task (index of the person): everybody about the same amount, and if possible not two who talk with each other.
    /// -1 = everyone together (the crowd, when <paramref name="severalByAll"/> is on). <paramref name="turn"/> passes the roles on to the next person.
    /// </summary>
    public static int[] Distribute(IReadOnlyList<RoleTask> tasks, IReadOnlyList<int> taskOf, int people, bool severalByAll = false, int turn = 0)
    {
        var reader = new int[tasks.Count];
        if (people <= 0) return reader;
        var talks = new HashSet<(int, int)>();
        var before = -1;
        foreach (var t in taskOf)
        {
            if (tasks[t].Role == Narrator) continue;
            if (before >= 0 && before != t) { talks.Add((before, t)); talks.Add((t, before)); }
            before = t;
        }
        var open = Enumerable.Range(0, tasks.Count).Where(t => !(severalByAll && tasks[t].Several)).ToList();
        var fair = open.Sum(t => tasks[t].Words) / (double)people;
        var load = new double[people]; var has = new List<int>[people];
        for (var p = 0; p < people; p++) has[p] = [];
        Array.Fill(reader, -1);
        foreach (var t in open.OrderByDescending(t => tasks[t].Words).ThenBy(t => t))
        {
            var p = Enumerable.Range(0, people).MinBy(p => load[p] + (has[p].Any(o => talks.Contains((o, t))) ? fair * 0.5 : 0));
            load[p] += tasks[t].Words; has[p].Add(t); reader[t] = (p + turn) % people;
        }
        return reader;
    }

    /// <summary>The names as they were typed, separated by commas, semicolons or lines; each once.</summary>
    public static List<string> People(string? typed) =>
        (typed ?? "").Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.CurrentCultureIgnoreCase).Take(40).ToList();
}
