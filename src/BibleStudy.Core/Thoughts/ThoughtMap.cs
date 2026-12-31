using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace BibleStudy.Core.Thoughts;

/// <summary>
/// The words of a passage in one piece, and where each verse begins. They are kept with the structure and never change: a line is only a place in them where a new line begins,
/// so whatever is changed on two devices, no word of the Bible can get lost or stand there twice.
/// </summary>
public sealed class ThoughtText
{
    public string Text { get; }
    public IReadOnlyList<(int At, int Chapter, int Verse)> Verses { get; }
    readonly Lazy<List<TextWord>> _words;
    public IReadOnlyList<TextWord> Words => _words.Value;

    ThoughtText(string text, List<(int, int, int)> verses) { Text = text; Verses = verses; _words = new(() => Connectives.Words(text)); }

    public static ThoughtText Of(IEnumerable<(int Chapter, int Verse, string Text)> verses)
    {
        var all = new StringBuilder(); var starts = new List<(int, int, int)>();
        foreach (var (chapter, verse, words) in verses)
        {
            var clean = Regex.Replace(words, @"\s+", " ").Trim();
            if (clean.Length == 0) continue;
            if (all.Length > 0) all.Append(' ');
            starts.Add((all.Length, chapter, verse)); all.Append(clean);
        }
        return new(all.ToString(), starts);
    }

    /// <summary>As it is written in the vault: one verse per line, "3:16" and its words with a tab between.</summary>
    public override string ToString() => string.Join('\n', Verses.Select((v, i) => $"{v.Chapter}:{v.Verse}\t{Text[v.At..(i + 1 < Verses.Count ? Verses[i + 1].At - 1 : Text.Length)]}"));

    public static ThoughtText Parse(string kept) => Of(kept.Split('\n').Select(line =>
    {
        var tab = line.IndexOf('\t'); var place = tab < 0 ? [] : line[..tab].Split(':');
        return place.Length == 2 && int.TryParse(place[0], out var c) && int.TryParse(place[1], out var v) ? (c, v, line[(tab + 1)..]) : (0, 0, line);
    }));
}

/// <summary>A line of the structure: it begins at <paramref name="At"/> in the words and goes on to the next one.</summary>
public sealed record ThoughtLine(int At, int Level = 0, string Kind = "", string Note = "");

/// <summary>A structure in the list. <paramref name="Gone"/> is when it was deleted; it can be brought back for a while.</summary>
public sealed record ThoughtInfo(string Uid, string Title, string Ref, string Translation, string Language, DateTime Changed, DateTime? Gone);

/// <summary>The structure of a passage. It never changes: every step makes a new one, so undo is going back, and saving writes only the difference between two of them.</summary>
public sealed record ThoughtMap(ThoughtText Words, string Language, ImmutableSortedDictionary<int, ThoughtLine> Lines)
{
    public const int MaxLevel = 8;

    public static ThoughtMap Of(ThoughtText words, string language, IEnumerable<ThoughtLine> lines)
    {
        // a line that does not begin at a word of this text cannot be shown; the first one is always there
        var starts = words.Words.Select(w => w.Start).ToHashSet();
        var all = lines.Where(l => starts.Contains(l.At)).ToImmutableSortedDictionary(l => l.At, l => l);
        var first = words.Words.Count > 0 ? words.Words[0].Start : 0;
        return new(words, language, all.ContainsKey(first) ? all : all.Add(first, new(first)));
    }

    /// <summary>The proposal: lines by the signs and the connecting words of the text.</summary>
    public static ThoughtMap Propose(ThoughtText words, string language) =>
        Of(words, language, Connectives.Propose(words.Text, words.Verses.Select(v => v.At).ToHashSet(), language).Select(l => new ThoughtLine(l.At, l.Level, l.Kind)));

    public int EndOf(int at) => Lines.Keys.Where(k => k > at).DefaultIfEmpty(Words.Text.Length).First();
    public string TextOf(int at) => Words.Text[at..EndOf(at)].TrimEnd();
    public LinkWord? LinkOf(int at) => Connectives.Of(Words.Text, at, EndOf(at), Language);
    ThoughtLine? Before(int at) => Lines.Values.LastOrDefault(l => l.At < at);

    /// <summary>The line a line hangs on: the nearest one above that is set in less.</summary>
    public ThoughtLine? ParentOf(int at) => Lines.TryGetValue(at, out var line) ? Lines.Values.LastOrDefault(l => l.At < at && l.Level < line.Level) : null;

    /// <summary>A line with everything below it that hangs on it.</summary>
    public List<int> Branch(int at)
    {
        var branch = new List<int> { at };
        foreach (var l in Lines.Values.Where(l => l.At > at)) { if (l.Level <= Lines[at].Level) break; branch.Add(l.At); }
        return branch;
    }

    ThoughtMap With(ThoughtLine line) => this with { Lines = Lines.SetItem(line.At, line) };

    public bool CanSplit(int at) => !Lines.ContainsKey(at) && Words.Words.Any(w => w.Start == at) && at > Lines.Keys.First();

    /// <summary>A new line from this word on; a connecting word there says at once what the line is.</summary>
    public ThoughtMap Split(int at)
    {
        if (!CanSplit(at)) return this;
        var above = Before(at)!; var kind = Connectives.Of(Words.Text, at, EndOf(at), Language)?.Kind ?? "";
        // what hung on the line keeps hanging on it: the new line goes no further in than the one after it allows
        return With(new(at, Math.Min(MaxLevel, above.Level + (LinkKind.IsUnder(kind) && !Lines.Values.Any(l => l.At > at && l.At == EndOf(at) && l.Level > above.Level) ? 1 : 0)), kind));
    }

    public bool CanJoin(int at) => Lines.ContainsKey(at) && at != Lines.Keys.First();

    /// <summary>Back into the line above. Its note goes there too.</summary>
    public ThoughtMap Join(int at)
    {
        if (!CanJoin(at)) return this;
        var gone = Lines[at]; var above = Before(at)!;
        var map = this with { Lines = Lines.Remove(at) };
        if (gone.Note.Length > 0) map = map.With(above with { Note = above.Note.Length == 0 ? gone.Note : above.Note + "\n" + gone.Note });
        return map.Tidy();
    }

    public bool CanShift(int at, int by) => Lines.TryGetValue(at, out var l) && Before(at) is { } above && l.Level + by >= 0 && l.Level + by <= Math.Min(MaxLevel, above.Level + 1);

    /// <summary>Sets a line further in or out, with all that hangs on it.</summary>
    public ThoughtMap Shift(int at, int by)
    {
        if (!CanShift(at, by)) return this;
        var map = this;
        foreach (var k in Branch(at)) map = map.With(Lines[k] with { Level = Math.Clamp(Lines[k].Level + by, 0, MaxLevel) });
        return map.Tidy();
    }

    /// <summary>No line is set in more than one step further than the line above it; lines that stand beside each other move out together.</summary>
    ThoughtMap Tidy()
    {
        var lines = Lines.Values.ToList(); var above = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            var level = lines[i].Level; var over = level - above - 1;
            for (var k = i; over > 0 && k < lines.Count && lines[k].Level >= level; k++) lines[k] = lines[k] with { Level = lines[k].Level - over };
            above = lines[i].Level;
        }
        var map = this;
        foreach (var l in lines) if (Lines[l.At] != l) map = map.With(l);
        return map;
    }

    public ThoughtMap Mark(int at, string kind) => Lines.TryGetValue(at, out var l) && l.Kind != kind ? With(l with { Kind = kind }) : this;
    public ThoughtMap Write(int at, string note) => Lines.TryGetValue(at, out var l) && l.Note != note.Trim() ? With(l with { Note = note.Trim() }) : this;

    /// <summary>The structure as text: every line set in, with what it says and its note. <paramref name="name"/> gives the word for a kind of link, <paramref name="number"/> writes the number of a verse.</summary>
    public string ToText(Func<string, string> name, Func<int, string> number, bool markdown = false)
    {
        var text = new StringBuilder();
        foreach (var l in Lines.Values)
        {
            var pad = new string(' ', l.Level * 4); var words = new StringBuilder(); var end = EndOf(l.At); var from = l.At;
            foreach (var v in Words.Verses.Where(v => v.At >= l.At && v.At < end)) { words.Append(Words.Text, from, v.At - from).Append(number(v.Verse)).Append(' '); from = v.At; }
            words.Append(Words.Text, from, end - from);
            var line = words.ToString().TrimEnd();
            if (markdown) text.Append(pad).Append("- ").Append(l.Kind.Length > 0 ? $"**{name(l.Kind)}:** " : "").AppendLine(line);
            else text.Append(pad).Append(l.Kind.Length > 0 ? $"[{name(l.Kind)}] " : "").AppendLine(line);
            foreach (var note in l.Note.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                text.Append(pad).AppendLine(markdown ? $"    - *{note}*" : $"    → {note}");
        }
        return text.ToString().TrimEnd();
    }
}
