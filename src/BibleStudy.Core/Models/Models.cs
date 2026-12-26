namespace BibleStudy.Core.Models;

public sealed record LicenseInfo(string Attribution, string CommercialUse, string Derivatives, bool Copyleft, bool PublicDomain);

public sealed record TranslationInfo(
    string Id, string Name, string EnglishName, string ShortName, string Language, string LanguageName,
    string TextDirection, string? LicenseUrl, string? Website, LicenseInfo License, int NumberOfBooks)
{
    public override string ToString() => $"{ShortName} – {Name}";
}

public sealed record BookInfo(string Id, string Name, string CommonName, int Order, int NumberOfChapters)
{
    public override string ToString() => CommonName;
}

/// <summary>Text fragment of a verse (WordsOfJesus marks red-letter text); Strongs are the numbers of its word, Estimated marks numbers that were added afterwards (not from the source); Line = a line of poetry begins here (1, or 2 and more for one set in further; 0 = none).</summary>
public sealed record Segment(string Text, bool WordsOfJesus = false, IReadOnlyList<string>? Strongs = null, int? NoteId = null, bool Estimated = false, int Line = 0);

/// <param name="End">The last verse when the translation puts several together ("1–3"); 0 = a single one.</param>
public sealed record Verse(int Number, IReadOnlyList<Segment> Segments, int End = 0)
{
    /// <summary>The number as it is printed: "1", or "1–3" for verses that stand together.</summary>
    public string Label => End > Number ? $"{Number}–{End}" : Number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Plain text; a footnote marker stands where the source has no space, so it counts as one.</summary>
    public string Text => System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(
        string.Concat(Segments.Select(s => s.NoteId is null ? s.Text : " ")), @"\s+", " "), @" ([.,;:!?])", "$1").Trim();

    /// <summary>The person worded this verse differently (see VerseEditStore); null = as in the Bible.</summary>
    public VerseChange? Change { get; init; }
}

/// <summary>A verse of a Bible in the words of the person: the original, the new words, why (a footnote), and which of the two is shown.</summary>
public sealed record VerseChange(VerseRef Ref, string Original, string Text, string Note, bool Shown);

/// <summary>A footnote of a chapter; referenced from verse segments by <see cref="Segment.NoteId"/>.</summary>
public sealed record Footnote(int NoteId, int Verse, string Text);

/// <summary>One word of the original text with transliteration, grammar and the English meaning (Berean interlinear, public domain).</summary>
public sealed record InterlinearWord(int Position, string Language, string Text, string Translit, string Parsing, string ParsingFull, string Strongs, string Gloss)
{
    /// <summary>Hebrew and Aramaic (right to left); the source may label Aramaic parts differently, so the script decides as well.</summary>
    public bool IsHebrew => string.Equals(Language, "hebrew", StringComparison.OrdinalIgnoreCase) || Text.Any(c => c is >= '֐' and <= '׿');
}

/// <summary>One entry of Strong's dictionary (original-language word study).</summary>
public sealed record StrongsEntry(string Id, string Lemma, string Translit, string Pronunciation, string Definition, string KjvUsage, string Derivation);

/// <summary>
/// Location of a verse, independent of translation (USFM book id), so notes follow across translations.
/// Verse 0 stands for the whole chapter: a note on a chapter is kept like a note on a verse (so sync, backup, trash and versions need nothing new).
/// </summary>
public readonly record struct VerseRef(string Book, int Chapter, int Verse)
{
    /// <summary>The place of a note on the whole chapter (verse 0).</summary>
    public static VerseRef WholeChapter(string book, int chapter) => new(book, chapter, 0);
    /// <summary>True for a note on the whole chapter instead of one verse.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool IsChapter => Verse == 0;
}

/// <summary>Plain verse text for indexing.</summary>
public sealed record VerseText(string BookId, int Chapter, int Number, string Text);

/// <summary>A heading that belongs to the translation itself (an imported Bible with headings): it stands in front of the verse <paramref name="BeforeVerse"/>.</summary>
public sealed record ChapterHeading(int BeforeVerse, string Text, int Level = 2);

public sealed record Chapter(string TranslationId, string BookId, int Number, IReadOnlyList<Verse> Verses, IReadOnlyList<Footnote>? Footnotes = null, IReadOnlyList<ChapterHeading>? Headings = null);

/// <summary>A cross reference target (EndVerse = Target.Verse for single verses) with its relevance score.</summary>
public sealed record CrossRef(VerseRef Target, int EndVerse, int Score);

/// <summary>One tagged word in a translation, used for the Strong's concordance.</summary>
public sealed record StrongsOccurrence(string Strong, VerseRef Ref, string Word);

public sealed record CommentaryInfo(string Id, string Name, string LicenseUrl, string Language);
public sealed record CommentaryNote(int Verse, string Text);
public sealed record CommentaryChapter(string Introduction, IReadOnlyList<CommentaryNote> Notes, IReadOnlyList<(int From, int To)>? Ranges = null);
public sealed record LexiconItem(string Kind, string Id, string Name, int References);
public sealed record LexiconEntry(string Kind, string Id, string Name, IReadOnlyList<string> AlsoCalled, IReadOnlyList<string> Description,
    IReadOnlyList<VerseRef> References, IReadOnlyList<LexiconItem> Related, string FeatureType);
