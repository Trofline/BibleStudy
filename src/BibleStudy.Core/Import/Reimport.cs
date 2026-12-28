using BibleStudy.Core.Models;

namespace BibleStudy.Core.Import;

/// <summary>How a Bible was imported: all its files (a Bible may come as one file for each book) and the character set, when the person chose one.</summary>
public sealed record ImportOptions(IReadOnlyList<string> Files, string? Charset = null);

/// <summary>What the person decided about one verse while importing (or let an AI correct): the reader had read <see cref="Read"/>, <see cref="Kept"/> stands in the Bible. "" = no such verse.</summary>
public sealed record ImportChoice(string Book, int Chapter, int Verse, string Read, string Kept);

/// <summary>
/// A Bible that is already here, read again by a better import. The person is not asked anything they answered before: the name, the abbreviation and the language stay,
/// the verses they chose or corrected stay, and a text that would lose verses or is another Bible does not take the place of the one that is there.
/// </summary>
public static class Reimport
{
    /// <summary>Lost: many verses would be gone. Worse: the new text is not readable. Other: the file holds another Bible.</summary>
    public enum Outcome { Fine, Lost, Worse, Other }

    static string TextOf(ParsedVerse v) => string.Concat(v.Segments.Where(s => s.NoteId is null).Select(s => s.Text));
    static (string, int, int) At(ParsedVerse v) => (v.Book, v.Chapter, v.Verse);

    /// <summary>The verses in which the Bible to be stored differs from what was read.</summary>
    public static List<ImportChoice> Choices(ParsedBible read, ParsedBible wanted)
    {
        if (ReferenceEquals(read, wanted)) return [];
        var before = new Dictionary<(string, int, int), string>();
        foreach (var v in read.Verses) before.TryAdd(At(v), TextOf(v));
        var after = new Dictionary<(string, int, int), string>();
        foreach (var v in wanted.Verses) after.TryAdd(At(v), TextOf(v));
        return [.. before.Keys.Union(after.Keys).Select(k => new ImportChoice(k.Item1, k.Item2, k.Item3, before.GetValueOrDefault(k) ?? "", after.GetValueOrDefault(k) ?? "")).Where(c => c.Read != c.Kept)];
    }

    /// <summary>The new reading with everything of the old copy that was the person's own.</summary>
    /// <param name="languageWasGuessed">The old import could not tell the language and took that of the program: then the one found in the text counts.</param>
    public static (Outcome Outcome, ParsedBible Bible) Combine(ParsedBible old, ParsedBible fresh, IReadOnlyCollection<ImportChoice> choices, bool languageWasGuessed = false)
    {
        var language = languageWasGuessed || old.LanguageCode.Length == 0 ? fresh.DetectedLanguage ?? old.LanguageCode : old.LanguageCode;
        var bible = fresh with
        {
            Name = old.Name, ShortName = old.ShortName, BookNames = fresh.BookNames ?? old.BookNames,
            LanguageCode = language.Length > 0 ? language : fresh.LanguageCode,
        };
        var oldBad = ImportReview.Of(old).Result == ImportReview.Verdict.Bad;
        if (!oldBad)
        {
            if (IsOther(old, fresh)) return (Outcome.Other, bible);
            if (Lost(old, fresh)) return (Outcome.Lost, bible);
            if (ImportReview.Of(fresh).Result == ImportReview.Verdict.Bad) return (Outcome.Worse, bible);
        }
        else if (Lost(old, fresh)) return (Outcome.Lost, bible);
        return (Outcome.Fine, KeepBetter(old, Apply(old, bible, choices), choices));
    }

    /// <summary>More than a few verses of the old copy have no counterpart (a few always go: headings or numbers that the old import took for verses).</summary>
    static bool Lost(ParsedBible old, ParsedBible fresh)
    {
        var there = Covered(fresh);
        var had = old.Verses.Count(v => TextOf(v).Trim().Length > 0);
        return there.Count < had * 0.97;
    }

    static HashSet<(string, int, int)> Covered(ParsedBible bible)
    {
        var there = new HashSet<(string, int, int)>();
        foreach (var v in bible.Verses) for (var n = v.Verse; n <= Math.Max(v.Verse, Math.Min(v.EndVerse, v.Verse + 200)); n++) there.Add((v.Book, v.Chapter, n));
        return there;
    }

    /// <summary>Verses of the same place that hardly share their letters: a file of the same name with another Bible in it.</summary>
    static bool IsOther(ParsedBible old, ParsedBible fresh)
    {
        var now = new Dictionary<(string, int, int), string>();
        foreach (var v in fresh.Verses) now.TryAdd(At(v), TextOf(v));
        var both = old.Verses.Where(v => now.ContainsKey(At(v)) && TextOf(v).Length > 10).ToList();
        if (both.Count == 0) return fresh.Verses.Count > 0 && old.Verses.Count > 0;
        var some = Enumerable.Range(0, Math.Min(60, both.Count)).Select(i => both[(int)((long)i * both.Count / Math.Min(60, both.Count))]);
        static string Cut(string s) => s.Length > 200 ? s[..200] : s;
        var alike = some.Select(v => ImportFileFinder.Similarity(Cut(TextOf(v)), Cut(now[At(v)]))).Order().ToList();
        return alike[alike.Count / 2] < 0.6;
    }

    static ParsedBible Apply(ParsedBible old, ParsedBible fresh, IReadOnlyCollection<ImportChoice> choices)
    {
        if (choices.Count == 0) return fresh;
        var byPlace = choices.ToDictionary(c => (c.Book, c.Chapter, c.Verse));
        var verses = new List<ParsedVerse>(fresh.Verses.Count);
        foreach (var v in fresh.Verses)
        {
            if (!byPlace.TryGetValue(At(v), out var c)) verses.Add(v);
            else if (c.Kept.Length > 0) verses.Add(TextOf(v) == c.Kept ? v : v with { Segments = ImportCheck.WithText(v.Segments, c.Kept) });
        }
        var there = Covered(fresh);
        verses.AddRange(old.Verses.Where(v => byPlace.TryGetValue(At(v), out var c) && c.Kept.Length > 0 && !there.Contains(At(v)))
            .Select(v => v with { Segments = [.. v.Segments.Where(s => s.NoteId is null)] }));   // (its footnotes went with the old reading)
        return fresh with { Verses = verses };
    }

    /// <summary>
    /// Copies from before the choices were kept: a verse that is clean in the old copy and has a reading error in the new one was corrected by the person or an AI. It stays.
    /// </summary>
    static ParsedBible KeepBetter(ParsedBible old, ParsedBible fresh, IReadOnlyCollection<ImportChoice> choices)
    {
        var faulty = ImportCheck.FaultyVerses(fresh);
        faulty.ExceptWith(choices.Select(c => (c.Book, c.Chapter, c.Verse)));
        if (faulty.Count == 0) return fresh;
        faulty.ExceptWith(ImportCheck.FaultyVerses(old));
        var before = new Dictionary<(string, int, int), string>();
        foreach (var v in old.Verses) if (faulty.Contains(At(v))) before.TryAdd(At(v), TextOf(v));
        return fresh with
        {
            Verses = [.. fresh.Verses.Select(v => before.TryGetValue(At(v), out var was) && ImportFileFinder.Similarity(was, TextOf(v)) >= 0.8 ? v with { Segments = ImportCheck.WithText(v.Segments, was) } : v)],
        };
    }
}
