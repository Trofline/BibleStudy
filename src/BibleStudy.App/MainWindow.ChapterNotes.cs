using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// Notes on a whole chapter. They are kept as a note on "verse 0" of the chapter, so the list, folders, search, trash, versions, sync,
/// backup and export treat them like every other note. The notes panel switches between "Vers" and "Ganzes Kapitel"; under the large
/// chapter number a chip opens the chapter's note, and a saved one shows there as a small card.
/// </summary>
public partial class MainWindow
{
    Button? _chapterNoteChip;
    ContentControl? _chapterNoteCard;

    void InitChapterNotes()
    {
        NoteChapterBtn.Click += (_, _) => EditChapterNote(reveal: false);
        NoteVerseBtn.Click += (_, _) =>
        {
            if (_noteRef is { IsChapter: false }) return;
            if (_selected is int v) { SelectVerse(v); return; }
            SaveNoteDraft();
            _noteRef = null; _noteLoaded = "";
            NoteEditor.Text = "";
            NoteTarget.Text = L("Vers anklicken, um eine Notiz zu schreiben");
            ShowNoteScope();
            RefreshNotesTreeIfShown();
            if (IsPhone) RefreshPhoneShell();
        };
    }

    /// <summary>Opens the note on the whole chapter that is shown in the editor of the notes panel.</summary>
    void EditChapterNote(bool reveal = true)
    {
        if (_curBook == "" || _curChapter <= 0) { StatusText.Text = L("Erst ein Kapitel öffnen."); return; }
        var r = VerseRef.WholeChapter(_curBook, _curChapter);
        if (_noteRef != r) SaveNoteDraft();
        NoteTarget.Text = L("Notiz zum ganzen Kapitel {0}", Label(r));
        NoteEditor.Text = _noteLoaded = _vault.GetNote(r)?.Text ?? "";
        _noteRef = r;
        LoadNoteFolderBox(r);
        ShowNoteScope();
        if (reveal) RevealSideTab(2);
        RefreshNotesTreeIfShown();
        if (IsPhone) RefreshPhoneShell();
        if (reveal) Avalonia.Threading.Dispatcher.UIThread.Post(() => NoteEditor.Focus(), Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>"Vers" or "Ganzes Kapitel" is lit, after what the editor shows.</summary>
    void ShowNoteScope()
    {
        var chapter = _noteRef is { IsChapter: true };
        NoteVerseBtn.Classes.Set("active", !chapter);
        NoteChapterBtn.Classes.Set("active", chapter);
        NoteEditor.PlaceholderText = chapter
            ? L("Deine Notiz zum ganzen Kapitel: Gliederung, Thema, Gedanken. Bibelstellen wie Joh 3,16 werden darunter zu Links.")
            : L("Deine Notiz. Bibelstellen wie Joh 3,16 werden darunter zu Links.");
    }

    /// <summary>The chip under the chapter number: "Kapitelnotiz" (lit when the chapter has one), a click opens it.</summary>
    Button ChapterNoteChip()
    {
        var has = _vault.GetNote(VerseRef.WholeChapter(_curBook, _curChapter)) is not null;
        var chip = MetaChip(L("Kapitelnotiz"), has ? IcoNote : IcoPlus);
        if (has) chip.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsAccent"));
        else chip.Opacity = 0.75;
        var button = new Button { Classes = { "ghost" }, Padding = new(0), Background = Brushes.Transparent, Content = chip, Cursor = new Cursor(StandardCursorType.Hand) };
        ToolTip.SetTip(button, has ? L("Notiz zum ganzen Kapitel öffnen") : L("Notiz zum ganzen Kapitel schreiben"));
        button.Click += (_, _) => EditChapterNote();
        return button;
    }

    /// <summary>A saved note on the chapter shows under the chapter number (its first lines); a click opens it to edit.</summary>
    void FillChapterNoteCard()
    {
        if (_chapterNoteCard is null) return;
        if (_vault.GetNote(VerseRef.WholeChapter(_curBook, _curChapter)) is not { } note) { _chapterNoteCard.Content = null; _chapterNoteCard.IsVisible = false; return; }
        var icon = new Icon { Data = Geo(IcoNote), IconSize = 14, Margin = new(0, 2, 10, 0), VerticalAlignment = VerticalAlignment.Top };
        icon.Bind(Avalonia.Controls.Documents.TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        var text = new TextBlock { Text = note.Text.Trim(), TextWrapping = TextWrapping.Wrap, MaxLines = 4, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13.5, MaxWidth = 620 };
        var row = new DockPanel { Children = { icon, text } };
        DockPanel.SetDock(icon, Dock.Left);
        var card = new Border { Child = row, Padding = new(12, 9), CornerRadius = new(12), Margin = new(0, 12, 0, 0), BorderThickness = new(1), Cursor = new Cursor(StandardCursorType.Hand) };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface2"));
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        ToolTip.SetTip(card, L("Notiz zum ganzen Kapitel öffnen"));
        card.PointerReleased += (_, e) => { if (e.InitialPressMouseButton is MouseButton.Left or MouseButton.None) EditChapterNote(); };
        _chapterNoteCard.Content = card;
        _chapterNoteCard.IsVisible = true;
    }

    /// <summary>After a note was saved, deleted, restored or synced: the chip and card under the chapter number follow.</summary>
    void RefreshChapterNoteHeader()
    {
        if (_vault is null || _curBook == "" || _chapterNoteChip?.Parent is not Panel chips) return;
        var i = chips.Children.IndexOf(_chapterNoteChip);
        _chapterNoteChip = ChapterNoteChip();
        chips.Children[i] = _chapterNoteChip;
        FillChapterNoteCard();
    }
}
