using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Marking, marking over and removing: what is marked anew replaces only that part of an older mark, a mark over several verses stays one mark,
/// the page is drawn again where it changed (no new build, so no flicker and no jump), and the last steps can be taken back with Ctrl+Z.
/// </summary>
public partial class MainWindow
{
    // ---- taking steps back --------------------------------------------------------------------------------------------

    /// <summary>
    /// Trash: the entries a removal put into the trash (thrown away again when the step is taken back, so nothing comes back twice).
    /// Jump: taking the step back opens its chapter (not for a mark deleted in the list of marks, far from the text).
    /// </summary>
    sealed record UndoStep(string Vault, string Book, int Chapter, List<Mark> Marks, List<long>? Trash = null, bool Jump = true)
    {
        /// <summary>The places corrected by hand of these marks in other translations (they would be lost with the marks put back).</summary>
        public List<(long Mark, string Translation, int Verse, int Start, int End)> Places { get; init; } = [];
        /// <summary>The marks of the chapter right after the step: taking it back touches only what the step itself changed.</summary>
        public List<Mark>? After { get; set; }
    }

    readonly List<UndoStep> _markUndo = [];

    /// <summary>Remembers the marks of this chapter as they are now (call before every change of marks).</summary>
    void PushUndo() => PushUndo(_curBook, _curChapter);

    void PushUndo(string book, int chapter, bool jump = true)
    {
        var marks = _vault.GetMarks(book, chapter); var ids = marks.Select(m => m.Id).ToHashSet();
        var places = _vault.GetMarkPlaces().Where(p => ids.Contains(p.Key.Mark)).Select(p => (p.Key.Mark, p.Key.Translation, p.Key.Verse, p.Value.Start, p.Value.End)).ToList();
        _markUndo.Add(new UndoStep(_vault.Name, book, chapter, marks, Jump: jump) { Places = places });
        if (_markUndo.Count > 40) _markUndo.RemoveAt(0);
        // the change follows in the same go; once it is done, the marks as they are then are kept too (the step is looked up again: it gets its trash with "with")
        var vault = _vault;
        Dispatcher.UIThread.Post(() =>
        {
            if (_markUndo.FirstOrDefault(s => ReferenceEquals(s.Marks, marks)) is { After: null } step) step.After = vault.GetMarks(book, chapter);
        }, DispatcherPriority.Send);
    }

    async Task UndoMarksAsync()
    {
        if (_markUndo.Count == 0) { StatusText.Text = L("Nichts rückgängig zu machen."); return; }
        var step = _markUndo[^1];
        if (step.Vault != _vault.Name) { _markUndo.Clear(); StatusText.Text = L("Nichts rückgängig zu machen."); return; }
        _markUndo.RemoveAt(_markUndo.Count - 1);
        if (step.Jump && (step.Book != _curBook || step.Chapter != _curChapter)) await GoToAsync(step.Book, step.Chapter);
        _vault.UndoMarks(step.Marks, step.After ?? _vault.GetMarks(step.Book, step.Chapter), step.Places);
        foreach (var t in step.Trash ?? []) _vault.DeleteFromTrash(t);
        HideUndoToast();
        if (_editMark is { } open) LoadEditor(open.Id);   // the mark open in the editor may be another one now, or gone
        ClearTextSelection(true);
        RefreshCollection(); RefreshCells();
        StatusText.Text = L("Markierung rückgängig gemacht.");
    }

    // ---- reading the page ---------------------------------------------------------------------------------------------

    /// <summary>The plain text of one verse in one translation of this chapter ("" if it is not there).</summary>
    string RawVerse(string translationId, int verse) =>
        _markSources.TryGetValue(translationId, out var ch) && ch.Verses.FirstOrDefault(v => v.Number == verse) is { } v ? MarkLogic.RawText(v.Segments) : "";

    /// <summary>The marked text from (verse, offset) to (verse, offset), the verses joined by a blank.</summary>
    string RangeText(string translationId, int firstVerse, int start, int lastVerse, int end)
    {
        var parts = new List<string>();
        for (var v = firstVerse; v <= lastVerse; v++)
        {
            var raw = RawVerse(translationId, v);
            var s = v == firstVerse ? Math.Clamp(start, 0, raw.Length) : 0;
            var e = v == lastVerse ? Math.Clamp(end, 0, raw.Length) : raw.Length;
            if (e > s) parts.Add(raw[s..e].Trim());
        }
        return string.Join(" ", parts.Where(p => p.Length > 0));
    }

    string VerseRangeText(int from, int to) => string.Join(" ", Enumerable.Range(from, to - from + 1).Select(v => VerseTextOf(v).Trim()).Where(t => t.Length > 0));

    /// <summary>The label of a mark: "Genesis 1:4" or, over several verses, "Genesis 1:4–6".</summary>
    string MarkLabel(Mark m) => m.MultiVerse ? $"{BookName(m.Ref.Book)} {m.Ref.Chapter}:{m.Ref.Verse}–{m.LastVerse}" : Label(m.Ref);

    // ---- cutting out of older marks ---------------------------------------------------------------------------------

    /// <summary>Puts back what is left of a mark after a part was cut out of it (the mark itself is deleted; note, tags and folder go to every piece).</summary>
    int KeepRemnants(Mark old, IEnumerable<MarkLogic.Spec> specs)
    {
        _vault.DeleteMark(old.Id);
        var kept = 0;
        foreach (var sp in specs)
        {
            if (sp.Whole)
            {
                var from = new VerseRef(old.Ref.Book, old.Ref.Chapter, sp.FirstVerse);
                _vault.AddMark(old.TranslationId, from, -1, -1, VerseRangeText(sp.FirstVerse, sp.LastVerse), old.Color, old.Note, old.FolderId, old.Tags, sp.LastVerse);
                kept++;
                continue;
            }
            // a piece that is only blanks is not worth keeping; the ends of a piece lose their blanks
            var (s, e, fv, lv) = (sp.Start, sp.End, sp.FirstVerse, sp.LastVerse);
            var firstRaw = RawVerse(old.TranslationId, fv); var lastRaw = RawVerse(old.TranslationId, lv);
            if (fv == lv)
            {
                if (MarkLogic.Trim(firstRaw, s, e) is not { } t) continue;
                (s, e) = t;
            }
            else
            {
                if (MarkLogic.Trim(firstRaw, s, firstRaw.Length) is { } a) s = a.Start;
                if (MarkLogic.Trim(lastRaw, 0, e) is { } b) e = b.End;
            }
            var text = RangeText(old.TranslationId, fv, s, lv, e);
            if (text.Length == 0) continue;
            _vault.AddMark(old.TranslationId, new VerseRef(old.Ref.Book, old.Ref.Chapter, fv), s, e, text, old.Color, old.Note, old.FolderId, old.Tags, lv);
            kept++;
        }
        return kept;
    }

    Func<int, int> LengthIn(string translationId) => v => RawVerse(translationId, v).Length;

    // ---- marking -------------------------------------------------------------------------------------------------------

    /// <summary>Marks the selected text, or the chosen verses, in this color.</summary>
    /// <summary>True when the selected text lies only in verses that are marked as a whole: marking it then makes a sub-mark.</summary>
    bool InsideMarkedVerse() => !_normalMarking && _sel is { Parts.Count: > 0 } s && s.Parts.All(p => _wholeMarks.ContainsKey(p.Verse));

    /// <summary>The color of a sub-mark: the one chosen in the settings, else the accent color of the program (never a color of the normal marks).</summary>
    string SubMarkColor() => NormalizeHex(_settings.SubMarkColor) ?? HexOf((Res("BsAccent") as ISolidColorBrush)?.Color ?? Colors.Goldenrod);

    Task ApplyColorAsync(string hex)
    {
        if (InsideMarkedVerse()) hex = SubMarkColor();
        var target = MarkTargetFolder();
        var before = target is null ? null : MarkIdsHere();
        var had = _chapterMarks.Concat(_vault.GetMarks(_curBook, _curChapter)).Select(m => m.Id).ToHashSet();
        string what;
        if (_sel is { Parts.Count: > 0 } sel) what = ApplyTextColor(sel, hex);
        else if (_selVerses.Count > 0 || _selected is not null) what = ApplyVerseColor(hex);
        else { StatusText.Text = L("Erst Text auswählen oder einen Vers anklicken."); return Task.CompletedTask; }
        Haptics.Tap();
        ClearTextSelection(false);
        RefreshCollection(); RefreshCells();
        DrawNewMarks(had);
        StatusText.Text = target is not null && MarkTargetLabel() is { } into
            ? L("Markiert: {0} · in „{1}“ · Strg+Z macht es rückgängig", what, into)
            : L("Markiert: {0} · Strg+Z macht es rückgängig", what);
        if (target is long f && before is not null) AfterMarkedIntoFolder(f, before);
        return Task.CompletedTask;
    }

    string ApplyTextColor(TextSel sel, string hex)
    {
        PushUndo();
        var tid = sel.TranslationId; var first = sel.Parts[0]; var last = sel.Parts[^1];
        var r = new VerseRef(_curBook, _curChapter, first.Verse);
        var touching = _chapterMarks.Where(m => !m.WholeVerse && m.TranslationId == tid && m.Ref.Verse <= last.Verse && m.LastVerse >= first.Verse).ToList();
        var same = touching.FirstOrDefault(m => m.Ref.Verse == first.Verse && m.LastVerse == last.Verse && m.Start == first.Start && m.End == last.End);
        if (same is not null) _vault.UpdateMark(same.Id, hex, same.Note, same.FolderId, same.Tags);   // marked again in another color: note and tags stay
        else
        {
            // marked right behind (or before, or over) a mark of the same colour: that mark grows, it does not get a neighbour; note, tags and folder stay
            var grown = MarkLogic.Extend(_chapterMarks, tid, hex, new MarkLogic.Pos(first.Verse, first.Start), new MarkLogic.Pos(last.Verse, last.End), v => RawVerse(tid, v));
            var (fv, fs, lv, le) = (first.Verse, first.Start, last.Verse, last.End);
            string note = ""; long? folder = MarkTargetFolder(); IEnumerable<string> tags = AutoTags(r);
            if (grown is { } g)
            {
                (fv, fs, lv, le) = (g.Start.Verse, g.Start.Offset, g.End.Verse, g.End.Offset);
                var firstOld = g.Absorbed.OrderBy(m => m.Ref.Verse).ThenBy(m => m.Start).First();
                note = string.Join("\n\n", g.Absorbed.OrderBy(m => m.Ref.Verse).ThenBy(m => m.Start).Select(m => m.Note.Trim()).Where(n => n.Length > 0).Distinct());
                folder = firstOld.FolderId;
                tags = g.Absorbed.SelectMany(m => m.Tags).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (g.Absorbed.Count == 1 && g.Absorbed[0].Ref.Verse == fv && g.Absorbed[0].Start == fs && g.Absorbed[0].LastVerse == lv && g.Absorbed[0].End == le)
                {
                    _markUndo.RemoveAt(_markUndo.Count - 1);   // nothing changed: no step to take back
                    return Loc.Quote(Shorten(SelectedText(), 40));   // already marked like this: nothing to extend
                }
                foreach (var old in g.Absorbed) _vault.DeleteMark(old.Id);
                touching = [.. touching.Where(m => !g.Absorbed.Any(a => a.Id == m.Id))];
            }
            // what lies under the new mark is cut out of the older marks; the rest of them stays
            var cut = new List<MarkLogic.Piece>();
            for (var v = fv; v <= lv; v++)
            {
                var len = RawVerse(tid, v).Length;
                var s = v == fv ? fs : 0; var e = v == lv ? le : len;
                cut.Add(new MarkLogic.Piece(v, s, e));
            }
            foreach (var m in touching) KeepRemnants(m, MarkLogic.CarveText(m, cut, LengthIn(tid)));
            var text = RangeText(tid, fv, fs, lv, le);
            _vault.AddMark(tid, new VerseRef(_curBook, _curChapter, fv), fs, le, text, hex, note, folder, tags, lv);
        }
        return Loc.Quote(Shorten(SelectedText(), 40));
    }

    bool _recolorGroup;

    /// <summary>
    /// The verse number of a marked verse was clicked: the verses of the same color that lie directly beside it (a mark over several verses,
    /// or several marks in a row) are one group, so a new color changes all of them and does not tear the group apart.
    /// </summary>
    HashSet<int> MarkedGroupAround(int verse)
    {
        var group = new HashSet<int> { verse };
        if (!_wholeMarks.TryGetValue(verse, out var color)) return group;
        bool Same(int v) => _wholeMarks.TryGetValue(v, out var c) && string.Equals(c, color, StringComparison.OrdinalIgnoreCase) && _verseBoxes.ContainsKey(v);
        for (var v = verse - 1; Same(v); v--) group.Add(v);
        for (var v = verse + 1; Same(v); v++) group.Add(v);
        return group;
    }

    string ApplyVerseColor(string hex)
    {
        PushUndo();
        var verses = _selVerses.Count > 0 ? _selVerses.ToHashSet() : _selected is int one ? [one] : [];
        if (_recolorGroup && verses.Count == 1) verses = MarkedGroupAround(verses.First());
        _recolorGroup = false;
        var runs = MarkLogic.Runs(verses);
        var covered = (Mark m) => Enumerable.Range(m.Ref.Verse, m.LastVerse - m.Ref.Verse + 1);
        var wholes = _chapterMarks.Where(m => m.WholeVerse && covered(m).Any(verses.Contains)).ToList();
        var done = new HashSet<long>();
        foreach (var (from, to) in runs)   // exactly the same verses again: only the color changes (note and tags stay)
            if (wholes.FirstOrDefault(m => m.Ref.Verse == from && m.LastVerse == to) is { } exact) { _vault.UpdateMark(exact.Id, hex, exact.Note, exact.FolderId, exact.Tags); done.Add(exact.Id); }
        foreach (var m in wholes.Where(m => !done.Contains(m.Id))) KeepRemnants(m, MarkLogic.CarveWhole(m, verses));
        // a verse that is only part of such a run was cut out above; the runs without a mark of their own are new
        foreach (var (from, to) in runs)
        {
            if (wholes.Any(m => done.Contains(m.Id) && m.Ref.Verse == from && m.LastVerse == to)) continue;
            var r = new VerseRef(_curBook, _curChapter, from);
            _vault.AddMark(Mark.AnyTranslation, r, -1, -1, VerseRangeText(from, to), hex, "", MarkTargetFolder(), AutoTags(r), to);
        }
        return string.Join(", ", runs.Select(x => x.From == x.To ? $"{BookName(_curBook)} {_curChapter}:{x.From}" : $"{BookName(_curBook)} {_curChapter}:{x.From}–{x.To}"));
    }

    // ---- removing -------------------------------------------------------------------------------------------------------

    Task RemoveMarksAsync()
    {
        var gone = new List<Mark>();   // marks that went as a whole (a mark cut in two is no loss)
        HashSet<int>? wholeVerses = null;
        if (_sel is { Parts.Count: > 0 } sel0)
        {
            var first0 = sel0.Parts[0]; var last0 = sel0.Parts[^1];
            var partial = _chapterMarks.Any(m => !m.WholeVerse && m.Ref.Verse <= last0.Verse && m.LastVerse >= first0.Verse && (m.TranslationId == sel0.TranslationId || CellMarksTouch(m, sel0)));
            // a word chosen in a marked verse (a long press on the phone) and no mark under it but the verse's own: "no color" means the verse mark
            if (!partial && sel0.Parts.All(p => _wholeMarks.ContainsKey(p.Verse))) wholeVerses = sel0.Parts.Select(p => p.Verse).ToHashSet();
        }
        if (wholeVerses is null && _sel is { Parts.Count: > 0 } sel)
        {
            var first = sel.Parts[0]; var last = sel.Parts[^1];
            var cut = sel.Parts.Select(p => new MarkLogic.Piece(p.Verse, p.Start, p.End)).ToList();
            var touching = _chapterMarks.Where(m => !m.WholeVerse && m.Ref.Verse <= last.Verse && m.LastVerse >= first.Verse).ToList();
            // a mark of another translation shows here, but its offsets are those of that text: it goes as a whole
            var affected = touching.Where(m => m.TranslationId == sel.TranslationId || CellMarksTouch(m, sel)).ToList();
            if (affected.Count == 0) { StatusText.Text = L("Nichts zum Entfernen ausgewählt."); return Task.CompletedTask; }
            PushUndo();
            foreach (var m in affected)
            {
                if (m.TranslationId != sel.TranslationId) { _vault.DeleteMark(m.Id); gone.Add(m); }
                else if (KeepRemnants(m, MarkLogic.CarveText(m, cut, LengthIn(m.TranslationId))) == 0) gone.Add(m);
            }
        }
        else
        {
            var verses = wholeVerses ?? (_selVerses.Count > 0 ? _selVerses.ToHashSet() : _selected is int v ? [v] : []);
            // the number of a marked verse was tapped: the mark of the verses beside it in the same color goes with it, as a new color would go to all of them
            if (verses.Count == 1 && (_recolorGroup || wholeVerses is not null)) verses = MarkedGroupAround(verses.First());
            _recolorGroup = false;
            var touching = _chapterMarks.Where(m => Enumerable.Range(m.Ref.Verse, m.LastVerse - m.Ref.Verse + 1).Any(verses.Contains)).ToList();
            if (touching.Count == 0) { StatusText.Text = L("Nichts zum Entfernen ausgewählt."); return Task.CompletedTask; }
            PushUndo();
            var cut = verses.Select(v => new MarkLogic.Piece(v, 0, int.MaxValue)).ToList();
            foreach (var m in touching)
                if (KeepRemnants(m, m.WholeVerse ? MarkLogic.CarveWhole(m, verses) : MarkLogic.CarveText(m, cut, LengthIn(m.TranslationId))) == 0) gone.Add(m);
        }
        // what went as a whole waits in the trash as well (taking the step back throws those entries away again)
        if (gone.Count > 0 && _markUndo.Count > 0) _markUndo[^1] = _markUndo[^1] with { Trash = gone.Select(_vault.KeepInTrash).ToList() };
        ClearTextSelection(false);
        // the verse is no longer chosen either: its veil in the accent color looked as if the color had stayed
        _selVerses.Clear(); _selected = null; _anchorVerse = null; ThreadPane.SelectedVerse = null;
        RefreshCollection(); RefreshCells();
        StatusText.Text = L("Markierung entfernt · Strg+Z macht es rückgängig");
        ShowUndoToast(gone.Count > 1 ? L("{0} Markierungen entfernt.", gone.Count) : L("Markierung entfernt."), UndoMarksAsync, trash: gone.Count > 0);
        return Task.CompletedTask;
    }

    /// <summary>Whether a mark of another translation is shown under the selection (and so is meant when the selection is cleared).</summary>
    bool CellMarksTouch(Mark m, TextSel sel)
    {
        foreach (var p in sel.Parts)
        {
            if (!m.Covers(p.Verse) || m.TranslationId == Mark.AnyTranslation) continue;
            var cell = _cells.FirstOrDefault(c => c.Data.Number == p.Verse && c.Data.T.Id == sel.TranslationId && c.Data.Col == sel.Col);
            if (cell?.Tb.Tag is not CellInfo info) continue;
            if (CellMarks(cell.Data, info.RawText).Any(x => x.Shared && x.Mark.Id == m.Id && x.Start < p.End && x.End > p.Start)) return true;
        }
        return false;
    }

    // ---- redrawing where it changed ----------------------------------------------------------------------------------------

    /// <summary>
    /// Draws the verses again with the marks, notes and bookmarks of now, without building the chapter anew: the page stays where it is,
    /// nothing flickers and the window does not move.
    /// </summary>
    void RefreshCells()
    {
        if (_vault is null || _curBook == "" || _cells.Count == 0) return;
        _colMarkCache.Clear();   // the columns with a passage of their own read their marks again
        var keep = ReaderScroll.Offset;
        var keepCols = _colScrolls.Select(s => s.Offset).ToList();
        LoadChapterMarks();
        var noted = _vault.GetNotes().Where(n => n.Ref.Book == _curBook && n.Ref.Chapter == _curChapter).Select(n => n.Ref.Verse).ToHashSet();
        foreach (var c in _cells.ToList())
        {
            if (!c.Tb.IsAttachedToVisualTree()) continue;
            c.Data = c.Data with { HasNote = c.Data.Col == 0 && noted.Contains(c.Data.Number) };
            SelPart? part = _sel is { } s && s.TranslationId == c.Data.T.Id && s.Col == c.Data.Col ? s.Parts.FirstOrDefault(p => p.Verse == c.Data.Number) : null;
            FillCell(c.Tb, c.Data, part is null ? null : (part.Start, part.End));
        }
        _hoverSpan = null;
        Paint(); ApplyWordMarks(); RebuildHeadings();
        Dispatcher.UIThread.Post(() =>
        {
            ReaderScroll.Offset = keep;
            for (var i = 0; i < Math.Min(keepCols.Count, _colScrolls.Count); i++) _colScrolls[i].Offset = keepCols[i];
        }, DispatcherPriority.Background);
    }

    /// <summary>The chapters of the translations whose marks show here (the shown ones and those other marks were made in).</summary>
    async Task LoadMarkSourcesAsync(IEnumerable<(string Id, Chapter? C)> shown)
    {
        _markSources.Clear();
        foreach (var (id, c) in shown) if (c is not null) _markSources[id] = c;
        SettleChapterMarks();
        if (!_settings.ShareMarksAcrossTranslations) return;
        var wanted = _chapterMarks.Where(m => !m.WholeVerse && m.TranslationId != Mark.AnyTranslation).Select(m => m.TranslationId).Distinct().Where(id => !_markSources.ContainsKey(id)).ToList();
        foreach (var id in wanted)
        {
            try { _markSources[id] = await _provider.GetChapterAsync(id, _curBook, _curChapter); }
            catch (Exception) { /* offline or the translation is gone: its marks are simply not shown here */ }
        }
        SettleChapterMarks();
    }

    /// <summary>The marks of this chapter stand at their words, also when their translation got spaces that were missing before.</summary>
    void SettleChapterMarks()
    {
        List<Mark> Settled(List<Mark> marks) => [.. marks.Select(m => _markSources.TryGetValue(m.TranslationId, out var ch) && ch.BookId == m.Ref.Book && ch.Number == m.Ref.Chapter ? SettledIn(ch, m) : m)];
        _chapterMarks = Settled(_chapterMarks); _otherChapterMarks = Settled(_otherChapterMarks);
    }

    static Mark SettledIn(Chapter ch, Mark m) => MarkLogic.Settle(m, n => ch.Verses.FirstOrDefault(v => v.Number == n) is { } v ? MarkLogic.RawText(v.Segments) : null);
}
