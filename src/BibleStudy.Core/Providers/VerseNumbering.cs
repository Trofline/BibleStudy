using BibleStudy.Core.Import;

namespace BibleStudy.Core.Providers;

/// <summary>
/// Where a verse of one Bible stands in the numbering of the original text data (the Berean interlinear counts as the English Bibles do). Many Bibles
/// count the title of a psalm as verse 1 or let a chapter of the Old Testament begin a verse earlier or later; without this the Hebrew words of the
/// verse before or after would stand there. The verse counts are those of the SWORD project (Data/sword_versifications.txt).
/// </summary>
public static class VerseNumbering
{
    static readonly Dictionary<string, string[]> ByLanguage = new()
    {
        ["de"] = ["german", "luther", "mt"], ["fr"] = ["segond", "darbyfr", "mt"], ["ru"] = ["synodalprot"],
    };

    static readonly Lazy<Dictionary<string, string>> Osis = new(() =>
    {
        var kjv = SwordModule.Canon("kjv")!;
        return kjv["ot"].Concat(kjv["nt"]).Select((b, i) => (b.Osis, i)).ToDictionary(x => BookData.UsfmIds[x.i], x => x.Osis);
    });

    /// <summary>How many verses each chapter of a book has in a system ("kjv", "german" …); empty when it does not have the book.</summary>
    public static int[] Counts(string system, string book)
    {
        if (!Osis.Value.TryGetValue(book, out var osis) || SwordModule.Canon(system) is not { } canon) return [];
        return canon.Values.SelectMany(t => t).FirstOrDefault(b => b.Osis == osis).Counts ?? [];
    }

    /// <summary>
    /// Books where one system has a verse more than the other, so the count of the whole book shifts by one from there on: the Hebrew text splits
    /// 1 Sam 20:42 or joins Isa 63:19 and 64:1. The place is the first verse (in the numbering of the Hebrew text) that is counted differently.
    /// </summary>
    static readonly Dictionary<string, (int Chapter, int Verse, int More)> Shifts = new()
    {
        ["NUM"] = (26, 1, 1), ["1SA"] = (21, 1, 1), ["1KI"] = (22, 44, 1), ["1CH"] = (12, 5, 1), ["ISA"] = (64, 1, -1), ["NEH"] = (7, 68, -1),
    };

    /// <summary>"deu", "ger" or "de-DE" → "de": the Bibles name their language with three letters, the program with two.</summary>
    static string Code(string language) => language.Split('-')[0].ToLowerInvariant() switch
    {
        "deu" or "ger" => "de", "eng" => "en", "fra" or "fre" => "fr", "spa" => "es", "rus" => "ru", var other => other,
    };

    /// <summary>
    /// The place of a verse in the numbering of the original text. <paramref name="verses"/> = how many verses the chapter has in the Bible the verse
    /// was chosen in, <paramref name="language"/> its language ("de", "de-DE", "deu"). Where the numbering is not known the place stays as it is.
    /// </summary>
    public static (int Chapter, int Verse) ToOriginal(string book, int chapter, int verse, int verses, string language)
    {
        var same = (chapter, verse);
        if (!IsOldTestament(book) || chapter < 1) return same;   // the New Testament is counted alike but for single verses
        var english = Counts("kjv", book);
        var code = Code(language);
        if (book == "PSA")
        {
            if (code == "ru" && RussianPsalm(chapter, verse, verses) is { } hebrew) return FromHebrew(book, hebrew.Chapter, hebrew.Verse);
            if (chapter > english.Length) return same;
            // the title counts as one or two verses
            var title = verses - english[chapter - 1];
            return code != "en" && title is 1 or 2 && verses == Counts("mt", book)[chapter - 1] ? (chapter, Math.Max(1, verse - title)) : same;
        }
        // a Bible that counts this chapter as the English ones do: only the systems of its own language can still begin it elsewhere
        foreach (var system in ByLanguage.GetValueOrDefault(code) ?? (code == "en" ? [] : ["mt"]))
        {
            var counts = Counts(system, book);
            if (chapter > counts.Length || counts[chapter - 1] != verses) continue;
            if (ToEnglish(book, counts, english, chapter, verse) is { } place) return place;
        }
        return same;
    }

    /// <summary>
    /// The place of a verse in the Hebrew Bible itself (the syntax trees and word lists of MACULA count so): there the title of a psalm is a verse of
    /// its own, and Joel has four chapters. For the New Testament the place stays as it is.
    /// </summary>
    public static (int Chapter, int Verse) ToHebrew(string book, int chapter, int verse, int verses, string language)
    {
        if (!IsOldTestament(book) || chapter < 1) return (chapter, verse);
        if (book == "PSA")
        {
            if (Code(language) == "ru" && RussianPsalm(chapter, verse, verses) is { } psalm) return psalm;
            // a Bible that counts the title too: its first verse is the title, which the English numbering cannot name
            if (chapter <= 150 && verses == Counts("mt", book)[chapter - 1]) return (chapter, verse);
        }
        var english = Counts("kjv", book); var hebrew = Counts("mt", book);
        // a chapter of a length only the Hebrew Bible gives it: counted as there
        if (chapter <= hebrew.Length && verses == hebrew[chapter - 1] && (chapter > english.Length || verses != english[chapter - 1])) return (chapter, verse);
        var (c, v) = ToOriginal(book, chapter, verse, verses, language);
        return FromEnglish("mt", book, c, v);
    }

    /// <summary>The place an English verse has in another system.</summary>
    static (int Chapter, int Verse) FromEnglish(string system, string book, int c, int v)
    {
        var english = Counts("kjv", book); var hebrew = Counts(system, book);
        if (c > english.Length || v > english[c - 1] || hebrew.Length == 0) return (c, v);
        if (book == "PSA") return (c, v + hebrew[c - 1] - english[c - 1]);
        var at = english.Take(c - 1).Sum() + v;
        if (hebrew.Sum() != english.Sum())
        {
            if (ShiftOf(book, hebrew, english) is not { } shift) return (c, v);
            var from = hebrew.Take(shift.Chapter - 1).Sum() + shift.Verse;
            // a split verse stands with its first half, in Num 26:1 with its second (the first is only "after the plague"); a joined one with the verse before
            if (book == "NUM") from--;
            if (at >= from) at += shift.More;
        }
        return Place(hebrew, at) ?? (c, v);
    }

    static bool IsOldTestament(string book) => Array.IndexOf(BookData.UsfmIds, book) is >= 0 and < 39;

    static (int Chapter, int Verse) FromHebrew(string book, int chapter, int verse) =>
        Counts("mt", book) is var counts && chapter <= counts.Length ? ToOriginal(book, chapter, verse, counts[chapter - 1], "he") : (chapter, verse);

    /// <summary>
    /// How a Bible counts its verses, as two chapters and its language show it: Psalm 51 (is the title counted, or is it another psalm altogether?) and
    /// Malachi 3 (which some end at verse 18). <paramref name="Books"/> = the system of the other books of the Old Testament.
    /// </summary>
    public sealed record Counting(bool HebrewPsalms, bool RussianPsalms, string Books)
    {
        public static Counting? Of(int versesOfPsalm51, int versesOfMalachi3, string language)
        {
            if (versesOfPsalm51 <= 0 || versesOfMalachi3 <= 0) return null;
            var titles = versesOfPsalm51 == 21; var russian = versesOfPsalm51 == 11;
            return new(titles, russian, versesOfMalachi3 == 24 ? "mt" : russian ? "synodalprot" : titles && Code(language) == "fr" ? "segond" : "kjv");
        }

        /// <summary>Where this Bible has a verse that is named as the English Bibles count (the cross references are).</summary>
        public (int Chapter, int Verse) FromEnglish(string book, int chapter, int verse)
        {
            if (!IsOldTestament(book) || chapter < 1 || (book == "PSA" ? !HebrewPsalms && !RussianPsalms : Books == "kjv")) return (chapter, verse);
            if (book != "PSA") return VerseNumbering.FromEnglish(Books, book, chapter, verse);
            var place = VerseNumbering.FromEnglish("mt", book, chapter, verse);
            return RussianPsalms ? ToRussianPsalm(place.Chapter, place.Verse) : place;
        }

        /// <summary>Where this Bible has a verse that is named as the Hebrew Bible counts (the grammar data is).</summary>
        public (int Chapter, int Verse) FromHebrew(string book, int chapter, int verse)
        {
            if (!IsOldTestament(book) || chapter < 1 || (book == "PSA" ? HebrewPsalms : Books == "mt")) return (chapter, verse);
            if (book == "PSA" && RussianPsalms) return ToRussianPsalm(chapter, verse);
            var english = VerseNumbering.FromHebrew(book, chapter, verse);
            return FromEnglish(book, english.Chapter, english.Verse);
        }
    }

    static (int Chapter, int Verse) ToRussianPsalm(int chapter, int verse) => chapter switch
    {
        < 10 or > 147 => (chapter, verse),
        10 => (9, verse + 21),
        114 => (113, verse),
        115 => (113, verse + 8),
        116 => verse <= 9 ? (114, verse) : (115, verse - 9),
        147 => verse <= 11 ? (146, verse) : (147, verse - 11),
        _ => (chapter - 1, verse),
    };

    /// <summary>The place where a system counts a verse more or less, as the Hebrew one does; null when it differs somewhere else (the Russian Isaiah joins two verses in chapter 3).</summary>
    static (int Chapter, int Verse, int More)? ShiftOf(string book, int[] system, int[] english) =>
        Shifts.TryGetValue(book, out var shift) && shift.More == system.Sum() - english.Sum()
        && system.Take(shift.Chapter - 1).Sum() == Counts("mt", book).Take(shift.Chapter - 1).Sum() ? shift : null;

    static (int Chapter, int Verse)? ToEnglish(string book, int[] system, int[] english, int chapter, int verse)
    {
        var at = system.Take(chapter - 1).Sum() + verse;
        var more = system.Sum() - english.Sum();
        if (more != 0)
        {
            if (ShiftOf(book, system, english) is not { } shift) return null;
            if (at >= system.Take(shift.Chapter - 1).Sum() + shift.Verse) at -= more;
        }
        return Place(english, at);
    }

    /// <summary>The chapter and verse of the n-th verse of a book.</summary>
    static (int Chapter, int Verse)? Place(int[] counts, int at)
    {
        for (var c = 0; c < counts.Length; c++)
        {
            if (at <= counts[c]) return (c + 1, at);
            at -= counts[c];
        }
        return null;
    }

    /// <summary>
    /// The psalms of the Russian Bible (as those of the Greek one) are numbered another way: 9 and 10 are one psalm, 114 and 115 too, 116 and 147 are
    /// two each. The place in the Hebrew Bible, or null when the chapter does not have the length it has there.
    /// </summary>
    static (int Chapter, int Verse)? RussianPsalm(int chapter, int verse, int verses)
    {
        var counts = Counts("synodalprot", "PSA");
        if (chapter > counts.Length || counts[chapter - 1] != verses && !(chapter == 141 && verses == 8)) return null;
        return chapter switch
        {
            < 9 or > 147 => (chapter, verse),
            9 => verse <= 21 ? (9, verse) : (10, verse - 21),
            113 => verse <= 8 ? (114, verse) : (115, verse - 8),
            114 => (116, verse),
            115 => (116, verse + 9),
            146 => (147, verse),
            147 => (147, verse + 11),
            _ => (chapter + 1, verse),
        };
    }
}
