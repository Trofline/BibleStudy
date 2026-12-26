using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using BibleStudy.Core.Ink;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Pictures and handwriting in the notes on verses and chapters: below the editor stand small previews; a click opens a picture large and a
/// handwritten page to write on. What is kept is the text of the note with a line for each picture (<see cref="NotePictures"/>).
/// </summary>
public partial class MainWindow
{
    internal const string IcoPicture = "M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M8.5 10a1.5 1.5 0 1 0 0-3 1.5 1.5 0 0 0 0 3z M21 15l-5-5L5 21";
    internal const string IcoWrite = "M3 17c3-6 5-9 7-9s-2 8 0 8 3-5 5-5 0 4 2 4 2-1 4-2 M3 21h18";

    List<NotePictures.Picture> _notePics = [];
    WrapPanel? _notePicsPanel;

    /// <summary>The note in the editor with its pictures, as it is saved; setting it fills the editor and the previews.</summary>
    string NoteText
    {
        get => NotePictures.Join(NoteEditor.Text ?? "", _notePics);
        set
        {
            var (text, pics) = NotePictures.Split(value);
            _notePics = pics;
            NoteEditor.Text = text;
            ShowNotePictures();
        }
    }

    /// <summary>Shows a note in the editor; it counts as saved until something is changed.</summary>
    void LoadNote(string text) { NoteText = text; _noteLoaded = NoteText; _noteStored = text; }

    void InitNotePictures()
    {
        if (NoteSaveBtn.Parent is not Panel buttons || NoteEditor.Parent is not Panel card) return;
        Button Make(string icon, string tip, Func<Task> act)
        {
            var b = new Button { Classes = { "tool" }, Width = 34, Height = 34, Padding = new(0), Content = new Icon { Data = Geo(icon), IconSize = 17 } };
            ToolTip.SetTip(b, tip); Avalonia.Automation.AutomationProperties.SetName(b, tip);
            b.Click += async (_, _) => await act();
            return b;
        }
        buttons.Children.Insert(2, Make(IcoWrite, L("Von Hand schreiben oder zeichnen"), () => WriteInNoteAsync(null)));
        buttons.Children.Insert(3, Make(IcoPicture, L("Bild einfügen"), AddPictureToNoteAsync));
        _notePicsPanel = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, IsVisible = false };
        card.Children.Insert(card.Children.IndexOf(NoteEditor) + 1, _notePicsPanel);
    }

    /// <summary>The verse (or chapter) the note belongs to; a hint in the status line when none is chosen.</summary>
    VerseRef? NoteTargetRef()
    {
        var r = _noteRef ?? (_selected is int v ? new VerseRef(_curBook, _curChapter, v) : null);
        if (r is null) StatusText.Text = L("Erst einen Vers anklicken.");
        return r;
    }

    /// <summary>Changes the pictures of a note and saves it at once: in the editor when it still shows that note, else (the reader went on meanwhile) in the vault.</summary>
    async Task ChangeNotePicturesAsync(VerseRef r, Action<List<NotePictures.Picture>> change)
    {
        if (_noteRef is null || _noteRef == r)
        {
            _noteRef ??= r;
            change(_notePics);
            ShowNotePictures();
            await SaveNoteAsync(NoteText);
            return;
        }
        var (text, pics) = NotePictures.Split(_vault.GetNote(r)?.Text ?? "");
        change(pics);
        _vault.SetNote(r, NotePictures.Join(text, pics));
        RefreshLists(); RefreshCells();
    }

    async Task AddPictureToNoteAsync()
    {
        if (NoteTargetRef() is not { } r) return;
        var vault = _vault;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = L("Bild einfügen"), AllowMultiple = true, FileTypeFilter = [FilePickerFileTypes.ImageAll] });
        var added = new List<NotePictures.Picture>();
        foreach (var file in files)
            try
            {
                await using var stream = await file.OpenReadAsync();
                using var memory = new MemoryStream();
                await stream.CopyToAsync(memory);
                var (data, mime) = ShrinkImage(memory.ToArray(), file.Name);
                added.Add(new(System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(file.Name), @"[\[\]()]", " ").Trim(), vault.AddImage(data, mime)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
            {
                StatusText.Text = L("Das Bild ließ sich nicht laden: {0}", NetError.Describe(ex));
            }
        if (added.Count > 0 && vault == _vault) await ChangeNotePicturesAsync(r, pics => pics.AddRange(added.Where(a => pics.All(p => p.Id != a.Id))));
    }

    /// <summary>A new handwritten page for the note, or one of its pages to write on.</summary>
    async Task WriteInNoteAsync(NotePictures.Picture? page)
    {
        if (NoteTargetRef() is not { } r) return;
        var vault = _vault;
        var (done, id) = await WriteAsync(page?.Id, Label(r));
        if (!done || vault != _vault) return;
        await ChangeNotePicturesAsync(r, pics =>
        {
            var at = page is null ? -1 : pics.FindIndex(p => p.Id == page.Id);
            if (id is null) { if (at >= 0) pics.RemoveAt(at); return; }   // everything rubbed out
            var picture = new NotePictures.Picture(page?.Name ?? L("Handschrift"), id);
            if (at >= 0) pics[at] = picture; else if (pics.All(p => p.Id != id)) pics.Add(picture);
        });
    }

    /// <summary>Opens the paper (empty, or with a page from the vault). Done: whether "Fertig" was pressed; Id: the new picture, null for an empty page.</summary>
    async Task<(bool Done, string? Id)> WriteAsync(string? id, string about)
    {
        var vault = _vault;
        var open = id is not null && vault.GetImage(id) is { } img ? InkDrawing.FromPng(img.Data) : null;
        var pad = new InkPad(L("Handschrift · {0}", about), open, IsPhone);
        if (await pad.ShowDialog<InkDrawing?>(this) is not { } drawing) return (false, null);
        return InkPaper.ToPng(drawing) is { } png ? (true, vault.AddImage(png, "image/png")) : (id is not null, null);
    }

    Bitmap? NoteBitmap(string id)
    {
        if (_imageCache.TryGetValue(id, out var bitmap)) return bitmap;
        try { if (_vault.GetImage(id) is { } img) return _imageCache[id] = new Bitmap(new MemoryStream(img.Data)); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException) { /* shown as missing */ }
        return null;
    }

    void ShowNotePictures()
    {
        if (_notePicsPanel is not { } panel) return;
        panel.Children.Clear();
        foreach (var p in _notePics)
        {
            var picture = p;
            var remove = new Button { Content = "✕", FontSize = 11, Width = 24, Height = 24, Padding = new(0), CornerRadius = new(12), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(4) };
            remove.Bind(BackgroundProperty, this.GetResourceObservable("BsSurface"));
            ToolTip.SetTip(remove, L("Aus der Notiz nehmen")); Avalonia.Automation.AutomationProperties.SetName(remove, L("Aus der Notiz nehmen"));
            remove.Click += async (_, _) =>
            {
                if (_noteRef is not { } r) return;
                var before = NoteText;
                await ChangeNotePicturesAsync(r, pics => pics.RemoveAll(x => x.Id == picture.Id));
                ShowUndoToast(L("„{0}“ aus der Notiz genommen.", Shorten(picture.Name, 40)), async () =>
                {
                    if (_noteRef == r) NoteText = NotePictures.Join(NoteEditor.Text ?? "", NotePictures.Split(before).Pictures);
                    if (_noteRef == r) await SaveNoteAsync(NoteText); else { _vault.SetNote(r, before); RefreshLists(); RefreshCells(); }
                });
            };
            panel.Children.Add(new Panel { Children = { NoteThumb(picture, 104, () => OpenNotePicture(picture)), remove } });
        }
        panel.IsVisible = _notePics.Count > 0;
    }

    /// <summary>A small preview of a picture of a note.</summary>
    Control NoteThumb(NotePictures.Picture p, double height, Action? open)
    {
        Control inner = NoteBitmap(p.Id) is { } bitmap
            ? new Image { Source = bitmap, Height = height, MaxWidth = height * 2.2, Stretch = Stretch.Uniform }
            : new TextBlock { Text = L("Bild fehlt: {0}", p.Name), Classes = { "caption" }, Margin = new(10), TextWrapping = TextWrapping.Wrap, MaxWidth = 160 };
        RenderOptions.SetBitmapInterpolationMode(inner, BitmapInterpolationMode.HighQuality);
        var frame = new Border { CornerRadius = new(10), ClipToBounds = true, BorderThickness = new(1), Child = inner };
        frame.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        if (open is null) return frame;
        var b = new Button { Classes = { "ghost" }, Padding = new(0), Content = frame, Cursor = new Cursor(StandardCursorType.Hand) };
        ToolTip.SetTip(b, p.Name); Avalonia.Automation.AutomationProperties.SetName(b, p.Name);
        b.Click += (_, _) => open();
        return b;
    }

    void OpenNotePicture(NotePictures.Picture p)
    {
        if (_vault.GetImage(p.Id) is not { } img) return;
        if (InkDrawing.FromPng(img.Data) is not null) { _ = WriteInNoteAsync(p); return; }
        ShowPicture(p.Id, p.Name);
    }

    /// <summary>A picture large, in a window of its own.</summary>
    void ShowPicture(string id, string name)
    {
        if (NoteBitmap(id) is not { } bitmap) return;
        var win = new Window { Title = name.Length > 0 ? name : L("Bild"), Width = 900, Height = 680, MinWidth = 320, MinHeight = 240, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        win.Content = new Image { Source = bitmap, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new(16) };
        win.KeyDown += (_, e) => { if (e.Key == Key.Escape) win.Close(); };
        win.Show(this);
    }

    /// <summary>A note to read (not to edit): its words, below them its pictures.</summary>
    Control NoteBody(string note, int maxLines = 0)
    {
        var (text, pics) = NotePictures.Split(note);
        var words = new TextBlock { Text = text.Trim(), TextWrapping = TextWrapping.Wrap, IsVisible = text.Trim().Length > 0 };
        if (maxLines > 0) { words.MaxLines = maxLines; words.TextTrimming = TextTrimming.CharacterEllipsis; }
        if (pics.Count == 0) return words;
        var row = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        foreach (var p in pics) row.Children.Add(NoteThumb(p, 84, null));
        return new StackPanel { Spacing = 8, Children = { words, row } };
    }

    // ---- the same in documents ------------------------------------------------------------------------------------------

    async Task WriteInDocumentAsync()
    {
        var doc = _doc; var vault = _vault;
        var (_, id) = await WriteAsync(null, DocTitleBox.Text is { Length: > 0 } t ? t : L("Dokument"));
        if (id is null || doc != _doc || vault != _vault) return;
        InsertIntoDoc("\n\n![" + L("Handschrift") + "](bild:" + id + ")\n\n", null);
    }

    /// <summary>A handwritten page in the finished view of a document: a click opens it, and the changed page takes its place in the text.</summary>
    async Task RewriteInDocumentAsync(string id)
    {
        var doc = _doc; var vault = _vault;
        var (done, changed) = await WriteAsync(id, DocTitleBox.Text ?? "");
        if (!done || changed == id || doc != _doc || vault != _vault) return;
        var body = DocBodyBox.Text ?? "";
        DocBodyBox.Text = changed is null
            ? System.Text.RegularExpressions.Regex.Replace(body, @"!\[[^\]]*\]\(bild:" + System.Text.RegularExpressions.Regex.Escape(id) + @"\)\n*", "")   // everything rubbed out: the page goes, as in a note
            : body.Replace("(bild:" + id + ")", "(bild:" + changed + ")");
        if (DocReadBtn.IsChecked == true) RenderPreview();
    }
}
