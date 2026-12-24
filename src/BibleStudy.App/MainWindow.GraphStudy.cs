using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using BibleStudy.Core.Canvas;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>What can be done with the verses behind a graph: open, remember, mark, canvas, reading list, own cross reference, study document.</summary>
public partial class MainWindow
{
    /// <summary>As many pairs go on a canvas, or into a document, in one go; more would be a heap nobody can read.</summary>
    const int CanvasPairs = 12, DocumentPairs = 100;

    void InitGraphStudy()
    {
        GraphPane.Study.Host = new GraphStudyHost
        {
            Label = SpanLabel, Texts = VerseTextsAsync, WholeBible = WholeBibleAsync,
            Open = s => _ = GoToRangeAsync(s.First, s.Last),
            IsRemembered = pair => Sides(pair).All(s => _vault.GetBookmarkedVerses(s.First.Book, s.First.Chapter).Contains(s.First.Verse)),
            Remember = RememberPair, Mark = MarkPair, Canvas = ShowPairCanvasChoice, More = ShowPairMenu, All = ShowPairsMenu,
        };
        GraphPane.NetVerses = NetVersesAsync;
        TranslationBox.SelectionChanged += (_, _) => _ = GraphPane.Study.TextsChangedAsync();
    }

    string SpanLabel(VerseSpan s) => RangeLabel(Label, s.First, s.Last);
    string PairLabel(StudyPair p) => string.Join(" ↔ ", Sides(p).Select(SpanLabel));
    static IEnumerable<VerseSpan> Sides(StudyPair p) => p.B is { } b ? [p.A, b] : [p.A];
    static string PlaceKey(VerseSpan s) => new StudyPassage(s.First.Book, s.First.Chapter, s.First.Verse, s.Last).ToString();

    async Task<Func<VerseRef, string>?> WholeBibleAsync(Action<string> status)
    {
        if (TranslationBox.SelectedItem is not TranslationInfo t || await CorpusForNetsAsync(t, status) is not { } corpus) return null;
        if (_wholeBible?.Corpus != corpus) _wholeBible = (corpus, await Task.Run(() => corpus.GroupBy(v => v.Ref).ToDictionary(g => g.Key, g => g.First().Text)));
        var texts = _wholeBible.Value.Texts;
        return r => texts.GetValueOrDefault(r, "");
    }
    (List<Core.Search.CorpusVerse> Corpus, Dictionary<VerseRef, string> Texts)? _wholeBible;

    /// <summary>The bookmarks of both passages; a second press takes them off again. Returns true if they are remembered now.</summary>
    bool RememberPair(StudyPair pair, Func<VerseSpan, string> text)
    {
        bool Has(VerseSpan s) => _vault.GetBookmarkedVerses(s.First.Book, s.First.Chapter).Contains(s.First.Verse);
        var on = !Sides(pair).All(Has);
        foreach (var s in Sides(pair))
            if (Has(s) != on) _vault.ToggleBookmarks(s.First.Book, s.First.Chapter, [(s.First.Verse, s.Last, text(s))]);
        // taking a range off removes the entry of exactly this range; one verse inside of another range goes with that range
        RefreshBookmarks(); RefreshCells();
        Haptics.Tap();
        StatusText.Text = on ? L("{0} gemerkt – zu finden unter „Lesezeichen“ rechts.", PairLabel(pair)) : L("{0} nicht mehr gemerkt.", PairLabel(pair));
        return on;
    }

    void MarkPair(StudyPair pair, Func<VerseSpan, string> text)
    {
        var color = QuickColor(); var made = new List<long>();
        foreach (var s in Sides(pair))
        {
            // marked like this already: the mark that is there stays (its note and its folder are the user's)
            if (_vault.GetMarks(s.First.Book, s.First.Chapter).Any(m => m.WholeVerse && m.Ref.Verse == s.First.Verse && m.LastVerse == s.Last)) continue;
            made.Add(_vault.AddMark(Mark.AnyTranslation, s.First, -1, -1, text(s), color, "", null, AutoTags(s.First), s.Last));
        }
        if (made.Count == 0) { ShowUndoToast(L("{0} ist schon markiert.", PairLabel(pair)), () => { _ = GoToRangeAsync(pair.A.First, pair.A.Last); return Task.CompletedTask; }, L("Im Text öffnen")); return; }
        RefreshCollection(); RefreshCells();
        ShowUndoToast(L("Markiert: {0}", PairLabel(pair)), () => { _vault.DeleteMarks(made); RefreshCollection(); RefreshCells(); return Task.CompletedTask; });
    }

    void ShowPairMenu(Control anchor, StudyPair pair, Func<VerseSpan, string> text)
    {
        var parts = new List<object>();
        if (pair.B is { } b)
        {
            parts.Add(new DropItem(IcoLink, L("Als eigenen Querverweis speichern …"), L("mit einer Notiz, warum die Verse zusammengehören"), () => ShowPairNote(anchor, pair.A, b)));
            if (!IsPhone) parts.Add(new DropItem(IcoPassage, L("Beide in Reitern öffnen"), null, () => _ = OpenBothAsync(pair.A, b)));
        }
        parts.Add(new DropItem(IcoList, L("Auf die Leseliste"), null, () => AddToQueue(Sides(pair).Select(s => (s.First, SpanLabel(s))))));
        parts.Add(new DropItem(IcoCopy, L("Text kopieren"), null, () => _ = CopyPairAsync(pair, text)));
        ShowDropMenu(anchor, PairLabel(pair), parts, PlacementMode.BottomEdgeAlignedLeft);
    }

    /// <summary>The first in the text, the second in a tab next to it.</summary>
    async Task OpenBothAsync(VerseSpan a, VerseSpan b)
    {
        await GoToRangeAsync(a.First, a.Last);
        OpenContextTab(b.First, b.Last);
    }

    async Task CopyPairAsync(StudyPair pair, Func<VerseSpan, string> text)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(string.Join("\n\n", Sides(pair).Select(s => SpanLabel(s) + "\n" + text(s))));
        StatusText.Text = L("{0} kopiert.", PairLabel(pair));
    }

    void ShowPairNote(Control anchor, VerseSpan a, VerseSpan b)
    {
        var note = new TextBox { PlaceholderText = L("Was verbindet die beiden? (freiwillig)"), AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxLength = 1000, MaxHeight = 140 };
        var save = new Button { Content = L("Querverweis speichern"), Classes = { "primary" }, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        var fly = new Flyout { Content = new StackPanel { Spacing = 8, Width = PW(300), Children = { new TextBlock { Text = SpanLabel(a) + " → " + SpanLabel(b), FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, note, save } } };
        save.Click += async (_, _) =>
        {
            var had = _vault.GetMyXrefs(a.First.Book, a.First.Chapter).Select(x => x.Id).ToHashSet();
            _vault.AddMyXref(a.First, b.First, b.Last, note.Text?.Trim() ?? "");
            _myXrefKey = null;
            fly.Hide();
            var made = _vault.GetMyXrefs(a.First.Book, a.First.Chapter).Where(x => !had.Contains(x.Id)).ToList();
            if (made.Count == 0) { StatusText.Text = L("Diesen Querverweis hast du schon."); return; }
            if (_curBook == a.First.Book && _curChapter == a.First.Chapter) await RedrawChapterAsync();
            ShowUndoToast(L("Querverweis {0} → {1} gespeichert.", SpanLabel(a), SpanLabel(b)), async () =>
            {
                foreach (var x in made) _vault.DeleteMyXref(x.Id);
                _myXrefKey = null;
                if (_curBook == a.First.Book && _curChapter == a.First.Chapter) await RedrawChapterAsync();
            });
        };
        fly.ShowAt(anchor);
        note.Focus();
    }

    // ---- the whole list -----------------------------------------------------------------------------------------------------

    void ShowPairsMenu(Control anchor, string title, string? book, IReadOnlyList<StudyPair> pairs, Func<IReadOnlyList<StudyPair>, Task<Func<VerseSpan, string>>> texts)
    {
        string First(int most) => pairs.Count > most ? L("die ersten {0} der Liste", most) : L("alle {0} der Liste", pairs.Count);
        var parts = new List<object>
        {
            new DropItem(IcoDoc, L("Als Studien-Dokument speichern"), First(DocumentPairs), () => _ = PairsDocumentAsync(title, [.. pairs.Take(DocumentPairs)], texts)),
            new DropItem(CanvasView.IcoCanvas, L("Auf eine Canvas legen …"), First(CanvasPairs), () => _ = PairsOnCanvasAsync(anchor, title, [.. pairs.Take(CanvasPairs)], texts)),
            new DropItem(IcoList, L("Auf die Leseliste"), First(DocumentPairs), () => AddToQueue(pairs.Take(DocumentPairs).SelectMany(Sides).DistinctBy(s => s.First).Select(s => (s.First, SpanLabel(s))))),
        };
        if (book is not null) parts.Add(new DropItem(IcoFind, L("Verse von {0} in der Suche", BookName(book)), null, () => GraphPane.SearchBook(book)));
        ShowDropMenu(anchor, title, parts);
    }

    async Task PairsDocumentAsync(string title, List<StudyPair> pairs, Func<IReadOnlyList<StudyPair>, Task<Func<VerseSpan, string>>> texts)
    {
        StatusText.Text = L("Wird geladen …");
        var vault = _vault; var words = await texts(pairs);
        if (vault != _vault) return;   // another vault was opened meanwhile
        var name = L("Studium: {0}", title);
        if (_vault.FindDocument(name) is not null) name += " · " + DateTime.Now.ToString("g", Loc.Culture);
        var body = new System.Text.StringBuilder();
        foreach (var pair in pairs)
        {
            body.Append("## ").AppendLine(PairLabel(pair)).AppendLine();
            foreach (var s in Sides(pair)) body.Append("> **").Append(SpanLabel(s)).Append("** ").AppendLine(words(s)).AppendLine();
            body.Append(L("Meine Gedanken:")).AppendLine(" ").AppendLine();
        }
        _vault.AddDocument(name, body.ToString().TrimEnd(), null, false, []);
        RefreshCollection(); RefreshDocs();
        StatusText.Text = L("Gespeichert als Dokument „{0}“ (unter Dokumente).", name);
        ShowUndoToast(StatusText.Text, () =>
        {
            OpenWork(NavGroups.First(g => g.Name == "Dokumente"), KnowledgeTab);
            if (_vault.FindDocument(name) is { } doc) OpenDocument(doc);
            return Task.CompletedTask;
        }, L("Öffnen"));
    }

    async Task PairsOnCanvasAsync(Control anchor, string title, List<StudyPair> pairs, Func<IReadOnlyList<StudyPair>, Task<Func<VerseSpan, string>>> texts) =>
        ShowPairCanvasChoice(anchor, title, pairs, await texts(pairs));

    void ShowPairCanvasChoice(Control anchor, IReadOnlyList<StudyPair> pairs, Func<VerseSpan, string> text) => ShowPairCanvasChoice(anchor, PairLabel(pairs[0]), pairs, text);

    void ShowPairCanvasChoice(Control anchor, string title, IReadOnlyList<StudyPair> pairs, Func<VerseSpan, string> text)
    {
        var parts = new List<object> { new DropItem(IcoPlus, L("Neue Canvas"), title, () => PutPairsOnCanvas(_vault.AddCanvas(title), title, pairs, text)) };
        foreach (var c in _vault.GetCanvases().Take(8))
            parts.Add(new DropItem(CanvasView.IcoCanvas, c.Title.Length > 0 ? c.Title : L("Ohne Namen"), c.Changed.ToString("d", Loc.Culture), () => PutPairsOnCanvas(c, title, pairs, text)));
        ShowDropMenu(anchor, L("Auf eine Canvas legen"), parts, PlacementMode.BottomEdgeAlignedLeft);
    }

    void PutPairsOnCanvas(CanvasInfo canvas, string title, IReadOnlyList<StudyPair> pairs, Func<VerseSpan, string> text)
    {
        LeaveCanvases();
        var before = _vault.GetBoard(canvas.Uid);
        var board = before.WithPairs([.. pairs.Select(p => ((PlaceKey(p.A), text(p.A)), p.B is { } b ? (PlaceKey(b), text(b)) : ((string, string)?)null))]);
        _vault.SaveBoard(canvas.Uid, before, board);
        ReloadCanvases();
        ShowUndoToast(L("{0} liegt jetzt auf „{1}“.", title, Shorten(canvas.Title, 40)), () => OpenCanvasAsync(canvas.Uid), L("Öffnen"));
    }

    async Task OpenCanvasAsync(string uid)
    {
        if (_canvasWindow is { Content: CanvasView shown } win) { shown.OpenCanvas(uid); win.Activate(); return; }
        await ShowWonderAsync(Wonder.Canvas); WonderPane.Canvas.OpenCanvas(uid);
    }

    // ---- words, people, topics ----------------------------------------------------------------------------------------------

    /// <summary>The verses behind a node of a network: those it shares with the one in the middle, or else all of its own.</summary>
    async Task<IReadOnlyList<StudyPair>> NetVersesAsync(string kind, string key, string? center)
    {
        IEnumerable<VerseRef> verses;
        switch (kind)
        {
            case "word":
                if (_analyzer is null) return [];
                var ids = Terms(key).Concat(center is null ? [] : Terms(center)).Distinct().ToList();
                verses = _analyzer.Together(ids);
                break;
            case "person":
                var people = new List<HashSet<VerseRef>>();
                foreach (var id in new[] { key, center }.OfType<string>().Distinct()) people.Add([.. (await _hello.GetLexiconEntryAsync("people", id)).References]);
                var both = people.Aggregate((a, b) => [.. a.Intersect(b)]);
                // named in the same chapters but never in one verse: the verses about this person in those chapters
                var chapters = people.Select(p => p.Select(r => (r.Book, r.Chapter)).ToHashSet()).Aggregate((a, b) => [.. a.Intersect(b)]);
                verses = both.Count > 0 ? both : people[0].Where(r => chapters.Contains((r.Book, r.Chapter)));
                break;
            default:
                if (!_topicVerses.TryGetValue(key, out var own)) return [];
                var shared = center is not null && _topicVerses.TryGetValue(center, out var middle) ? own.Where(middle.Contains).ToHashSet() : own;
                verses = shared.Count > 0 ? shared : own;
                break;
        }
        return LinkStudy.InBibleOrder(verses.Where(v => v.Verse > 0).Distinct().Select(v => new StudyPair(new VerseSpan(v), null, 0)));
    }
}
