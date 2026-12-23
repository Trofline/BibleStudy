using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using BibleStudy.Core.Canvas;
using BibleStudy.Core.Ink;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// The canvases in the program: the page (menu "Ansichten"), a window of its own beside the text, and "Auf eine Canvas legen" in the menu of a verse.
/// The surface itself is in <see cref="CanvasView"/> and <see cref="CanvasSurface"/>.
/// </summary>
public partial class MainWindow
{
    readonly List<CanvasView> _canvasViews = [];

    void InitCanvas()
    {
        WonderPane.NewCanvas = () =>
        {
            var view = new CanvasView(CanvasNeeds());
            view.CloseRequested += ShowReader;
            _canvasViews.Add(view);
            return view;
        };
        // words still being written are saved when the program goes (on a phone: when it goes to the background)
        Closing += (_, _) => LeaveCanvases();
        if (Application.Current?.TryGetFeature(typeof(Avalonia.Controls.ApplicationLifetimes.IActivatableLifetime)) is Avalonia.Controls.ApplicationLifetimes.IActivatableLifetime life)
            life.Deactivated += (_, e) => { if (e.Kind == Avalonia.Controls.ApplicationLifetimes.ActivationKind.Background) LeaveCanvases(); };
    }

    void InitCanvasKeys() => AddHandler(KeyDownEvent, (_, e) =>
    {
        if (WonderPane.IsVisible && WonderPane.Content is CanvasView canvas && canvas.IsKeyboardFocusWithin && canvas.HandleKey(e)) e.Handled = true;
    }, RoutingStrategies.Tunnel);

    void LeaveCanvases() { foreach (var v in _canvasViews) v.Leave(); }
    void CanvasVaultChanged() { foreach (var v in _canvasViews) v.VaultChanged(); }
    void ReloadCanvases(CanvasView? but = null) { foreach (var v in _canvasViews) if (v != but) v.Reload(); }

    CanvasHost CanvasNeeds() => new()
    {
        Phone = IsPhone, Vault = () => _vault, Place = CanvasPlace, FindVerses = FindCanvasVersesAsync, Picture = NoteBitmap,
        IsHandwriting = id => _vault.GetImage(id) is { } img && InkDrawing.FromPng(img.Data) is not null,
        PickPictures = PickCanvasPicturesAsync,
        Write = async (id, about) => { var vault = _vault; var (done, made) = await WriteAsync(id, about); return done && vault == _vault ? made : null; },
        Open = OpenCanvasCard, Say = text => StatusText.Text = text, SayWithUndo = (text, undo) => ShowUndoToast(text, undo),
        SavePicture = SaveCanvasPicture, OwnWindow = OpenCanvasWindow, Saved = (view, _) => ReloadCanvases(view), Serif = UiSerif,
    };

    /// <summary>"JHN 3:16-18" as it is written in the program.</summary>
    string CanvasPlace(string place) => string.Join("; ", StudyPassage.ParseList(place).Select(p =>
        Label(new VerseRef(p.Book, p.Chapter, Math.Max(0, p.From))) + (p.To > p.From && p.From > 0 ? "–" + p.To : "")));

    /// <summary>The passages typed, with their words in the shown translation; a passage over several chapters gives one card per chapter.</summary>
    async Task<List<(string, string)>> FindCanvasVersesAsync(string typed)
    {
        var found = new List<(string, string)>();
        if (PassageParser.Parse(typed, out _) is not { } passages) return found;
        foreach (var p in passages.Take(12))
        {
            var (verses, _) = await ExpandPassagesAsync([p]);
            foreach (var chapter in verses.GroupBy(v => (v.Book, v.Chapter)).Take(5))
            {
                var words = await VerseTextsAsync(chapter.Key.Book, chapter.Key.Chapter);
                var there = chapter.Select(v => (v.Verse, Text: words(v.Verse).Trim())).Where(v => v.Text.Length > 0).ToList();
                if (there.Count == 0) continue;
                var whole = p.FromVerse is null;
                found.Add((new StudyPassage(chapter.Key.Book, chapter.Key.Chapter, whole ? 0 : there[0].Verse, whole ? 0 : there[^1].Verse).ToString(), CanvasQuote(there)));
            }
        }
        return found;
    }

    /// <summary>One verse is its words alone, several carry their small numbers.</summary>
    static string CanvasQuote(IReadOnlyList<(int Verse, string Text)> verses) =>
        verses.Count == 1 ? verses[0].Text : string.Join(" ", verses.Select(v => Superscript(v.Verse) + " " + v.Text));

    async Task<List<string>> PickCanvasPicturesAsync()
    {
        var vault = _vault; var ids = new List<string>();
        foreach (var file in await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = L("Bild einfügen"), AllowMultiple = true, FileTypeFilter = [FilePickerFileTypes.ImageAll] }))
            try
            {
                await using var stream = await file.OpenReadAsync();
                using var memory = new MemoryStream();
                await stream.CopyToAsync(memory);
                var (data, mime) = ShrinkImage(memory.ToArray(), file.Name);
                if (vault == _vault) ids.Add(vault.AddImage(data, mime));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
            {
                StatusText.Text = L("Das Bild ließ sich nicht laden: {0}", NetError.Describe(ex));
            }
        return ids;
    }

    async void OpenCanvasCard(CanvasCard card)
    {
        try
        {
            switch (card.Kind)
            {
                case CanvasKind.Verse or CanvasKind.Note when StudyPassage.ParseList(card.Ref).FirstOrDefault() is { } p:
                    Activate();
                    // verse 0 is the note on the whole chapter; a card of a whole chapter opens the chapter
                    await GoToAsync(p.Book, p.Chapter, p.From > 0 ? p.From : card.Kind == CanvasKind.Note ? 0 : null);
                    break;
                case CanvasKind.Document when _vault.GetDocuments().FirstOrDefault(d => string.Equals(d.Title, card.Ref, StringComparison.OrdinalIgnoreCase)) is { } doc:
                    Activate(); OpenWork(NavGroups.First(g => g.Name == "Dokumente"), KnowledgeTab); OpenDocument(doc);
                    break;
                case CanvasKind.Picture: ShowPicture(card.Ref, card.Text); break;
            }
        }
        catch (Exception ex) { StatusText.Text = NetError.Describe(ex); }
    }

    void SaveCanvasPicture(RenderTargetBitmap picture, string title)
    {
        using (picture)
        {
            var name = string.Concat(title.Select(ch => char.IsLetterOrDigit(ch) || ch is ' ' or '-' ? ch : '_')).Trim();
            var path = Path.Combine(ExportFolder, $"{(name.Length > 60 ? name[..60] : name)} {DateTime.Now:yyyy-MM-dd HH-mm-ss}.png");
            try { Directory.CreateDirectory(ExportFolder); picture.Save(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { StatusText.Text = ex.Message; return; }
            StatusText.Text = L("Bild gespeichert: {0}", path);
            try { Shell.Open(path); } catch { /* no viewer: the path is in the status line */ }
        }
    }

    Window? _canvasWindow;

    /// <summary>A canvas in a window of its own, so that the text stays beside it.</summary>
    void OpenCanvasWindow(string uid)
    {
        ShowReader();
        if (_canvasWindow is { Content: CanvasView shown } open) { shown.OpenCanvas(uid); open.Activate(); return; }
        var view = new CanvasView(CanvasNeeds(), ownWindow: true);
        var win = new Window { Title = L("BibleStudy – {0}", L("Canvas")), Width = 900, Height = 700, MinWidth = 420, MinHeight = 320, Background = Res("BsBackground"), Icon = Icon, Content = view, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        _canvasViews.Add(view); _canvasWindow = win;
        win.Closing += (_, _) => view.Leave();
        win.Closed += (_, _) => { _canvasViews.Remove(view); if (_canvasWindow == win) _canvasWindow = null; };
        win.Show(this);
        view.OpenCanvas(uid);
    }

    // ---- from the text ------------------------------------------------------------------------------------------------------

    /// <summary>The menu "Auf eine Canvas legen …": a new one or one of those there are.</summary>
    void ShowCanvasChoice(List<int> verses)
    {
        if (verses.Count == 0) return;
        var cards = MarkLogic.Runs(verses).Select(run =>
        {
            var words = Enumerable.Range(run.From, run.To - run.From + 1).Select(n => (n, Text: VerseTextOf(n).Trim())).Where(v => v.Text.Length > 0).ToList();
            return (Ref: new StudyPassage(_curBook, _curChapter, run.From, run.To).ToString(), Text: CanvasQuote(words));
        }).ToList();
        var parts = new List<object>
        {
            new DropItem(IcoPlus, L("Neue Canvas"), PlaceOf(verses), () => PutOnCanvas(_vault.AddCanvas(PlaceOf(verses)), cards)),
        };
        foreach (var c in _vault.GetCanvases().Take(8))
            parts.Add(new DropItem(CanvasView.IcoCanvas, c.Title.Length > 0 ? c.Title : L("Ohne Namen"), c.Changed.ToString("d", Loc.Culture), () => PutOnCanvas(c, cards)));
        Control at = _verseBoxes.TryGetValue(verses[0], out var box) && box.IsEffectivelyVisible ? box : ReaderScroll;
        ShowDropMenu(at, L("Auf eine Canvas legen"), parts, PlacementMode.BottomEdgeAlignedLeft);
    }

    void PutOnCanvas(CanvasInfo canvas, List<(string Ref, string Text)> verses)
    {
        LeaveCanvases();
        var before = _vault.GetBoard(canvas.Uid); var board = before;
        foreach (var (place, text) in verses)
        {
            var w = text.Length > 420 ? 420 : text.Length > 160 ? 340 : 280;
            // about as high as the words need; the exact height is only known on the surface
            var h = Math.Clamp(62 + (int)Math.Ceiling(text.Length * 7.6 / (w - 28)) * 23, 90, 560);
            var b = board.Bounds();
            var (x, y) = board.FreePlace(b is { } r ? r.X : 0, b is { } s ? s.Y + s.H + 24 : 0, w, h);
            board = board.With(new CanvasCard(CanvasBoard.NewUid(), CanvasKind.Verse, x, y, w, h, text, place, "", board.TopZ + 1));
        }
        _vault.SaveBoard(canvas.Uid, before, board);
        ReloadCanvases();
        ShowUndoToast(L("{0} liegt jetzt auf „{1}“.", string.Join("; ", verses.Select(v => CanvasPlace(v.Ref))), Shorten(canvas.Title, 40)), async () =>
        {
            if (_canvasWindow is { Content: CanvasView shown } win) { shown.OpenCanvas(canvas.Uid); win.Activate(); return; }
            await ShowWonderAsync(Wonder.Canvas); WonderPane.Canvas.OpenCanvas(canvas.Uid);
        }, L("Öffnen"));
    }
}
