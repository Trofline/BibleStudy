using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Carrying verses with the mouse: hold the verse number and pull sideways (or pull down over several verses first and then out of the text).
/// The verse comes along as a card and can be let go on a note, in a document, or on a folder. Resting on a sign of the side bar or on one of
/// the pills above the panel opens it, so every place can be reached without letting go. Esc puts the verse back.
/// (Pulling over the words still selects words, and pulling down from a number still chooses verses.)
/// </summary>
public partial class MainWindow
{
    /// <summary>A place that takes verses. The verses are those of the chapter that is open.</summary>
    sealed record VerseTarget(Action<List<int>, PointerEventArgs> Drop);

    static readonly AttachedProperty<VerseTarget?> VerseTargetProperty = AvaloniaProperty.RegisterAttached<MainWindow, Control, VerseTarget?>("VerseTarget");

    static void TakesVerses(Control c, Action<List<int>> drop) => c.SetValue(VerseTargetProperty, new VerseTarget((v, _) => drop(v)));

    sealed class VerseCarry
    {
        public required DragCard Card;
        public required List<int> Verses;
        public Control? Over;
        public Button? Rest;
        public DispatcherTimer? RestTimer;
        /// <summary>Where the hand rested when a page opened: the bar may have moved under it, so the next one needs a real move first.</summary>
        public Point? OpenedAt;
        public Point Here;
        /// <summary>The note editor was set back to the note it showed before the verse was pressed.</summary>
        public bool NoteSwitched;
    }

    VerseCarry? _carry;
    /// <summary>The note the editor showed before the verse was pressed (pressing a verse opens the note of that verse).</summary>
    VerseRef? _noteBeforePress;

    void InitVerseCarry()
    {
        TakesVerses(NoteEditor, v => { if ((_noteRef ?? new VerseRef(_curBook, _curChapter, v[0])) is var r) VersesIntoNote(v, r); });
        DocBodyBox.SetValue(VerseTargetProperty, new VerseTarget((v, e) =>
        {
            // where it was let go
            if (DocBodyBox.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is { } presenter)
            {
                var at = presenter.TextLayout.HitTestPoint(e.GetPosition(presenter)).TextPosition;
                _docSel = (at, at);
            }
            InsertIntoDoc(PassageQuoteBlock(v), null);
        }));
        AddHandler(PointerMovedEvent, (_, e) => { if (_carry is not null) { e.Handled = true; CarryMove(e); } }, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, (_, e) => { if (_carry is not null) { e.Handled = true; CarryEnd(e); } }, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, (_, e) => { if (_carry is not null && ReferenceEquals(e.Source, this)) CarryEnd(null); }, RoutingStrategies.Direct | RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, (_, e) => { if (_carry is not null && e.Key == Key.Escape) { e.Handled = true; CarryEnd(null); } }, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>
    /// While a verse number is held: pulled clearly sideways, or (with several verses chosen by pulling down) out of the text to the side,
    /// the verses are taken along. True when that begins now.
    /// </summary>
    bool TryCarryVerses(DragState d, PointerEventArgs e)
    {
        if (_phone || !d.VerseRange || !d.MouseNumber || e.Pointer.Type == PointerType.Touch) return false;
        var p = e.GetPosition(this);
        if (d.RangeStarted)
        {
            var x = e.GetPosition(ReaderScroll).X;
            if (x >= 0 && x <= ReaderScroll.Bounds.Width) return false;
        }
        else
        {
            var (dx, dy) = (Math.Abs(p.X - d.Start.X), Math.Abs(p.Y - d.Start.Y));
            if (dx < 26 || dx < dy * 1.6) return false;
            // already beside another verse: that is pulling down (or up) to choose several, only aslant
            if (_verseBoxes.TryGetValue(d.Verse, out var own) && e.GetPosition(own).Y is var y && (y < -8 || y > own.Bounds.Height + 8)) return false;
        }
        var verses = _selVerses.Contains(d.Verse) && _selVerses.Count > 1 ? _selVerses.Order().ToList() : [d.Verse];
        _drag = null; d.Timer?.Stop();
        HideSelectionPopup();
        _verseBoxes.TryGetValue(verses[0], out var box);
        if (DragCard.Lift(this, box, e.GetPosition, IcoBook, PlaceOf(verses), Shorten(PassageQuote(verses), 90), verses.Count) is not { } card) return false;
        _carry = new VerseCarry { Card = card, Verses = verses };
        e.Pointer.Capture(this);   // the window itself: another page may open over the text meanwhile
        // the editor goes back to the note that was being written: that is the one the verse is meant for
        if (_noteBeforePress is { } before && before != _noteRef) { ShowNoteOf(before); _carry.NoteSwitched = true; }
        CarryMove(e);
        return true;
    }

    void CarryMove(PointerEventArgs e)
    {
        if (_carry is not { } c) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { CarryEnd(null); return; }
        var hit = this.InputHitTest(e.GetPosition(this)) as Visual;
        c.Over = VerseTargetAt(hit);
        c.Card.Move(e.GetPosition, c.Over);

        // resting on a sign of the bar, on a pill of the panel or on a tab opens it
        var rest = c.Over is null ? hit?.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("rail") || b.Parent == SubPills) : null;
        var here = c.Here = e.GetPosition(this);
        if (rest is null || (c.OpenedAt is { } o && Math.Abs(o.X - here.X) + Math.Abs(o.Y - here.Y) > 24)) c.OpenedAt = null;
        if (c.OpenedAt is not null || ReferenceEquals(rest, c.Rest)) return;
        c.RestTimer?.Stop();
        c.Rest = rest;
        if (rest is null || rest.Classes.Contains("active")) return;
        c.RestTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        c.RestTimer.Tick += (_, _) =>
        {
            c.RestTimer?.Stop();
            if (!ReferenceEquals(_carry, c) || !ReferenceEquals(c.Rest, rest)) return;
            c.OpenedAt = c.Here; c.Rest = null;
            rest.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        c.RestTimer.Start();
    }

    static Control? VerseTargetAt(Visual? hit) => hit?.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(x => x.GetValue(VerseTargetProperty) is not null);

    /// <summary>Let go (null: broken off, the verse goes back).</summary>
    void CarryEnd(PointerReleasedEventArgs? e)
    {
        if (_carry is not { } c) return;
        _carry = null;
        c.RestTimer?.Stop();
        e?.Pointer.Capture(null);
        var target = e is null ? null : VerseTargetAt(this.InputHitTest(e.GetPosition(this)) as Visual);   // the place under the pointer as it is now
        if (target?.GetValue(VerseTargetProperty) is { } drop)
        {
            c.Card.Land(c.Card.PlaceOf(target));
            try { drop.Drop(c.Verses, e!); }
            catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { ErrorLog.Write(ex); StatusText.Text = NetError.Describe(ex); }
            if (ReferenceEquals(target, NoteEditor)) return;   // its note stays open
        }
        else c.Card.Cancel();
        if (c.NoteSwitched && _selected is int v) ShowNoteOf(new VerseRef(_curBook, _curChapter, v));
    }

    /// <summary>Shows a note in the editor without choosing its verse in the text.</summary>
    void ShowNoteOf(VerseRef r)
    {
        SaveNoteDraft();
        NoteTarget.Text = r.IsChapter ? L("Notiz zum ganzen Kapitel {0}", Label(r)) : L("Notiz zu ") + Label(r);
        LoadNote(_vault.GetNote(r)?.Text ?? "");
        _noteRef = r;
        LoadNoteFolderBox(r);
        ShowNoteScope();
        RefreshNotesTreeIfShown();
    }

    // ---- what happens where it is let go -----------------------------------------------------------------------------------

    /// <summary>The verses go to the end of a note, as a quotation with its place (which becomes a link below the note).</summary>
    void VersesIntoNote(List<int> verses, VerseRef r)
    {
        var shown = _noteRef == r;
        if (shown) SaveNoteDraft();   // with what came in from another device meanwhile
        var old = shown ? NoteText : _vault.GetNote(r)?.Text ?? "";   // with its pictures
        void Write(string text)
        {
            _vault.SetNote(r, text);
            if (_noteRef == r)
            {
                LoadNote(text);
                if (text.Length > 0 && SelectedNoteFolder() is long f) _vault.SetNoteFolder(r, f);
            }
            RefreshLists(); RefreshCells();
        }
        var (words, pictures) = NotePictures.Split(old);
        Write(NotePictures.Join((words.TrimEnd() is { Length: > 0 } before ? before + "\n" : "") + Loc.Quote(PassageQuote(verses)) + " (" + PlaceOf(verses) + ")", pictures));
        if (shown) NoteEditor.CaretIndex = NoteEditor.Text?.Length ?? 0;
        ShowUndoToast(L("{0} steht jetzt in der Notiz zu {1}.", PlaceOf(verses), Label(r)), () => { Write(old); return Task.CompletedTask; });
    }

    /// <summary>The verses go to the end of a document of the list.</summary>
    void VersesIntoDocument(List<int> verses, long id)
    {
        if (_vault.GetDocuments().FirstOrDefault(d => d.Id == id) is not { } doc) return;
        if (_doc?.Id == id && DocEditorPanel.IsVisible) { var end = (DocBodyBox.Text ?? "").Length; _docSel = (end, end); InsertIntoDoc(PassageQuoteBlock(verses), null); return; }
        void Write(string body) { _vault.UpdateDocument(doc.Id, doc.Title, body, doc.Path, doc.IsTemplate, doc.Tags, doc.FolderId); RefreshDocs(); }
        Write((doc.Body.TrimEnd() is { Length: > 0 } before ? before + "\n\n" : "") + PassageQuoteBlock(verses));
        ShowUndoToast(L("{0} steht jetzt in „{1}“.", PlaceOf(verses), Shorten(doc.Title, 40)), () => { Write(doc.Body); return Task.CompletedTask; });
    }

    /// <summary>
    /// The verses go into a folder as a mark (a folder holds marks, notes and documents). A mark that covers exactly these verses already moves
    /// there; else they are marked, in the color they have or in the quick color.
    /// </summary>
    void VersesIntoFolder(List<int> verses, long? folder, string folderName)
    {
        PushUndo();
        var before = MarkIdsHere();
        var set = verses.ToHashSet();
        var wholes = _vault.GetMarks(_curBook, _curChapter).Where(m => m.WholeVerse && Enumerable.Range(m.Ref.Verse, m.LastVerse - m.Ref.Verse + 1).Any(set.Contains)).ToList();
        var runs = MarkLogic.Runs(verses);
        var moved = new List<Mark>();
        foreach (var (from, to) in runs)
            if (wholes.FirstOrDefault(m => m.Ref.Verse == from && m.LastVerse == to) is { } exact) { _vault.SetMarkFolder(exact.Id, folder); moved.Add(exact); }
        foreach (var m in wholes.Where(m => !moved.Contains(m))) KeepRemnants(m, MarkLogic.CarveWhole(m, set));
        foreach (var (from, to) in runs)
        {
            if (moved.Any(m => m.Ref.Verse == from && m.LastVerse == to)) continue;
            var r = new VerseRef(_curBook, _curChapter, from);
            var color = wholes.FirstOrDefault(m => m.Covers(from))?.Color ?? QuickColor();
            _vault.AddMark(Mark.AnyTranslation, r, -1, -1, VerseRangeText(from, to), color, "", folder, AutoTags(r), to);
        }
        if (folder is long f) _exOpen.Add(f);
        AfterExplorerView(() => { RefreshCollection(); RefreshNotesTree(); });
        RefreshCells();
        if (folder is long into) AfterMarkedIntoFolder(into, before);
        var text = L("{0} liegt jetzt in „{1}“.", PlaceOf(verses), folderName);
        if (ExplorerShown) { ExRemember(text, () => _ = UndoMarksAsync(), true); ExNote(text, true); }
        else ShowUndoToast(text, UndoMarksAsync);
    }

    bool ExplorerShown => _exBuilt && ExplorerHost.IsAttachedToVisualTree() && ExplorerHost.IsEffectivelyVisible;

    /// <summary>Changes that build the list of the explorer anew: its rows glide to their new places.</summary>
    void AfterExplorerView(Action change)
    {
        if (!ExplorerShown) { change(); return; }
        var before = RowGlide.Places(_exList);
        change();
        RefreshExplorer();
        RowGlide.Settle(_exList, before);
    }
}
