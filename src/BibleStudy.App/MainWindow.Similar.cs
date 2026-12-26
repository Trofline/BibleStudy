using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;
using BibleStudy.Core.Search;
using BibleStudy.Core.Search.Meaning;

namespace BibleStudy.App;

/// <summary>
/// What only nearly fits, in the ordinary search: "der Vers mit dem guten Hirten", a misspelt word, half a sentence from another translation. The
/// verses with exactly the typed words stay what the search counts; these passages stand beside them under a heading of their own.
/// </summary>
public partial class MainWindow
{
    const int SimilarAlone = 30, SimilarBeside = 10, SimilarOnTop = 3;

    /// <summary>Made for this very list of verses, with or without the language model (it may arrive later).</summary>
    (List<CorpusVerse> Corpus, bool Meaning, PassageFinder Finder)? _finder;
    /// <summary>Passages shown beside the hits; <see cref="_similarFirst"/>: above them, since there are many hits.</summary>
    List<SearchResult> _similar = [];
    bool _similarFirst;

    async Task<PassageFinder> FinderAsync(TranslationInfo t, List<CorpusVerse> corpus, bool withMeaning)
    {
        if (_finder is { } known && known.Corpus == corpus && known.Meaning == withMeaning) return known.Finder;
        IReadOnlyDictionary<VerseRef, VerseRef>? english = null;
        if (withMeaning) { var (meaning, rows) = await MeaningForAsync(corpus); english = await Task.Run(() => meaning.English(rows.Rows)); }
        var finder = await Task.Run(() => new PassageFinder(corpus, t.Language, english));
        _finder = (corpus, withMeaning, finder);
        return finder;
    }

    /// <summary>The passages that fit best, only among the verses searched. A damaged language file is thrown away; the search does without it.</summary>
    async Task<(List<SearchResult> Verses, string? Corrected)> FindSimilarAsync(TranslationInfo t, string text, List<CorpusVerse> searched, HashSet<string>? books)
    {
        var corpus = await CorpusForAsync(t);
        MeaningSearch? meaning = null; Dictionary<VerseRef, int>? rows = null;
        // the exact search has its result already: whatever goes wrong here must not take it away
        try { if (MeaningPack.IsReady(_root)) { var (m, known) = await MeaningForAsync(corpus); (meaning, rows) = (m, known.Rows); } }
        catch (InvalidDataException ex) { ErrorLog.Write(ex); ForgetMeaning(); MeaningPack.Remove(_root); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OutOfMemoryException) { ErrorLog.Write(ex); ForgetMeaning(); }
        var finder = await FinderAsync(t, corpus, meaning is not null);
        return await Task.Run(() =>
        {
            Dictionary<VerseRef, string>? own = null;
            if (!ReferenceEquals(searched, corpus)) { own = []; foreach (var c in searched) own.TryAdd(c.Ref, c.Text); }
            var found = finder.Find(text, SimilarAlone, meaning, rows, r => (books is null || books.Contains(r.Book)) && (own is null || own.ContainsKey(r)));
            var verses = found.Close(meaning is not null).Select(v => own is not null && own[v.Ref] != v.Text ? new SearchResult(v.Ref, own[v.Ref], []) : new SearchResult(v.Ref, v.Text, v.Spans)).ToList();
            return (verses, found.Corrected);
        });
    }

    /// <summary>Beside exact hits: below a few of them, a handful above many. A single word that was found needs nothing beside it.</summary>
    void PlaceSimilar(string text, (List<SearchResult> Verses, string? Corrected) fit, IReadOnlyList<SearchResult> exact)
    {
        if (exact.Count == 0 || !PassageFinder.SaysMoreThanAWord(text)) return;
        _similarFirst = exact.Count > SimilarBeside;
        var there = exact.Select(e => e.Ref).ToHashSet();
        _similar = _similarFirst ? fit.Verses.Take(SimilarOnTop).ToList() : fit.Verses.Where(v => !there.Contains(v.Ref)).Take(SimilarBeside).ToList();
    }

    List<Entry> WithSimilar(List<Entry> hits)
    {
        if (_similar.Count == 0 || hits.Count == 0) return hits;
        List<Entry> Under(string head, List<Entry> list) => [list[0] with { Head = head }, .. list.Skip(1)];
        var near = _similar.Select(h => new Entry(h.Ref, $"{Label(h.Ref)}\n{h.Marked()}")).ToList();
        return _similarFirst ? [.. Under(L("PASST AM BESTEN"), near), .. Under(L("ALLE VERSE MIT DIESEN WÖRTERN"), hits)]
            : [.. Under(L("VERSE MIT DIESEN WÖRTERN"), hits), .. Under(L("PASST AUCH DAZU"), near)];
    }

    /// <summary>Shows passages found by what they say, not by a word: the other views show these very verses, there is no word to look for in them.</summary>
    void ShowFound(TranslationInfo t, List<SearchResult> found, string how)
    {
        _hits = found;
        var refs = found.Select(h => h.Ref).ToHashSet();
        NoteSearchRun(new("", new SearchOptions(Language: t.Language), null, false, refs.Contains));
        _foundByMeaning = true; _searchExtra = how;
        ShowHits(t);
    }
    /// <summary>The hits are no verses with a word: nothing to count, no forms to choose from.</summary>
    bool _foundByMeaning;
}
