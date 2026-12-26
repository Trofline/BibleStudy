using BibleStudy.Core.Diagram;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;

namespace BibleStudy.App;

/// <summary>
/// The Bibles do not count alike: in the Elberfelder "Have mercy on me, O God" is Ps 51:3, in the Luther Bible Ps 51:1. The interlinear counts as the
/// English Bibles, the syntax trees as the Hebrew one. Here a verse of the open Bible finds its place in both, and their words get its verse numbers.
/// </summary>
public partial class MainWindow
{
    string OpenBibleLanguage => (TranslationBox.SelectedItem as TranslationInfo)?.Language ?? "en";

    /// <summary>How many verses a chapter has in the open Bible (0 = unknown: then nothing is counted anew).</summary>
    async Task<int> VersesInChapterAsync(string book, int chapter)
    {
        if (book == _curBook && chapter == _curChapter && _curChapterData is { Verses.Count: > 0 } open) return open.Verses.Max(v => v.Number);
        if (TranslationBox.SelectedItem is not TranslationInfo t) return 0;
        try { return (await _provider.GetChapterAsync(t.Id, book, chapter)).Verses.Select(v => v.Number).DefaultIfEmpty(0).Max(); }
        catch (Exception) { return 0; }   // without the chapter the numbers stay as they are
    }

    /// <summary>Where the interlinear has a verse of the open Bible.</summary>
    async Task<(int Chapter, int Verse)> InterlinearPlaceAsync(VerseRef r) =>
        await VersesInChapterAsync(r.Book, r.Chapter) is > 0 and var verses ? VerseNumbering.ToOriginal(r.Book, r.Chapter, r.Verse, verses, OpenBibleLanguage) : (r.Chapter, r.Verse);

    /// <summary>Where the syntax trees have a verse of the open Bible.</summary>
    async Task<(int Chapter, int Verse)> SyntaxPlaceAsync(VerseRef r) =>
        await VersesInChapterAsync(r.Book, r.Chapter) is > 0 and var verses ? VerseNumbering.ToHebrew(r.Book, r.Chapter, r.Verse, verses, OpenBibleLanguage) : (r.Chapter, r.Verse);

    /// <summary>The verses of a chapter of the open Bible by their place in the syntax trees; null when both count alike.</summary>
    async Task<Dictionary<(int Chapter, int Verse), int>?> SyntaxPlacesAsync(string book, int chapter)
    {
        var verses = await VersesInChapterAsync(book, chapter);
        var language = OpenBibleLanguage;
        var places = new Dictionary<(int Chapter, int Verse), int>();
        var same = true;
        for (var v = 1; v <= verses; v++)
        {
            var place = VerseNumbering.ToHebrew(book, chapter, v, verses, language);
            places.TryAdd(place, v);
            same &= place == (chapter, v);
        }
        return same ? null : places;
    }

    /// <summary>The words of a chapter of the open Bible with their grammar, counted as that Bible counts them.</summary>
    async Task<List<GrammarWord>> ChapterGrammarAsync(string book, int chapter)
    {
        if (await SyntaxPlacesAsync(book, chapter) is not { } places) return await _syntax.LoadChapterWordsAsync(book, chapter);
        var words = new List<GrammarWord>();
        foreach (var c in places.Keys.Select(k => k.Chapter).Distinct().Order())
            foreach (var w in await _syntax.LoadChapterWordsAsync(book, c))
                if (places.TryGetValue((w.Chapter, w.Verse), out var v)) words.Add(w with { Chapter = chapter, Verse = v });
        return words;
    }

    /// <summary>The sentences of a chapter of the open Bible, counted as that Bible counts the verses.</summary>
    async Task<List<DSentence>> ChapterSentencesAsync(string book, int chapter)
    {
        if (await SyntaxPlacesAsync(book, chapter) is not { } places) return await _syntax.GetSentencesAsync(book, chapter);
        var list = new List<DSentence>();
        foreach (var c in places.Keys.Select(k => k.Chapter).Distinct().Order())
            foreach (var s in await _syntax.GetSentencesAsync(book, c))
            {
                var verses = s.Words.Select(w => places.GetValueOrDefault((w.Chapter, w.Verse))).Where(v => v > 0).ToList();
                if (verses.Count == 0) continue;
                // a word of another chapter keeps chapter 0, so it does not count as one of this chapter
                var words = s.Words.Select(w => places.TryGetValue((w.Chapter, w.Verse), out var v) ? w with { Chapter = chapter, Verse = v } : w with { Chapter = 0 }).ToList();
                list.Add(s.At(list.Count + 1, chapter, verses.Min(), verses.Max(), words));
            }
        return list;
    }
}
