using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>The globe of the journeys, the line from Adam to Jesus, "Meine Bibel als Kunstwerk" and the places in 3D: opened from the menu "Ansichten" and from the start page.</summary>
public partial class MainWindow
{
    void InitWonders()
    {
        WonderPane.Connect = view =>
        {
            if (view is GlobeView globe) { globe.Label = r => Label(r); globe.OpenVerse += OpenWonderVerse; globe.CloseRequested += ShowReader; }
            if (view is LineageView line) { line.Label = r => Label(r); line.OpenVerse += OpenWonderVerse; line.CloseRequested += ShowReader; }
            if (view is RoomsView rooms) { rooms.Label = r => Label(r); rooms.OpenVerse += OpenWonderVerse; rooms.CloseRequested += ShowReader; rooms.ShareRequested += ShareArt; }
            if (view is TranslateView own) ConnectTranslate(own);
            if (view is DevotionView devotion) ConnectDevotion(devotion);
            if (view is ArtView art) { art.CloseRequested += ShowReader; art.ShareRequested += p => ShareArt(p, L("Meine Bibel")); }
        };
        // whatever else takes the main area ends this page (so that the other pages need not know it)
        foreach (var pane in new Control[] { Home, ReaderHost, GraphPane, MapPane, TimelinePane, FamilyPane, KnowledgePane })
            pane.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && pane.IsVisible) WonderPane.IsVisible = false; };
        WorkHost.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && WorkHost.IsVisible) WonderPane.Rest(); };
        WonderPane.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && !WonderPane.IsVisible) WonderPane.Rest(); };
        Home.Discover = id => FeatureAction("cmd:" + id[(id.IndexOf('.') + 1)..])?.Invoke();   // the same way as from the list of all features
        Home.ArtOf = ArtData;
        InitCanvas();
    }

    async void OpenWonderVerse(string book, int chapter, int verse)
    {
        try { await GoToAsync(book, chapter, verse); }
        catch (Exception ex) { StatusText.Text = NetError.Describe(ex); }
    }

    async Task ShowWonderAsync(Wonder what)
    {
        Control view = what switch { Wonder.Globe => WonderPane.Globe, Wonder.Lineage => WonderPane.Lineage, Wonder.Rooms => WonderPane.Rooms, Wonder.Canvas => WonderPane.Canvas, Wonder.Translate => WonderPane.Translate, Wonder.Devotion => WonderPane.Devotion, _ => WonderPane.Art };
        WonderPane.Show(view);
        foreach (var pane in new Control[] { Home, ReaderHost, GraphPane, MapPane, TimelinePane, FamilyPane, KnowledgePane }) pane.IsVisible = false;
        WonderPane.IsVisible = true;
        if (view is GlobeView globe) await globe.OpenAsync();
        if (view is ArtView art) art.Open(ArtData());
        if (view is CanvasView canvas) canvas.Enter();
        if (view is DevotionView devotion) devotion.Open();
    }

    /// <summary>The Bible as it was read and marked so far, for the picture.</summary>
    BibleArt.Data ArtData()
    {
        var books = _books.Select(b => new BibleArt.Book(b.Id, b.NumberOfChapters, BookColorAt(_books, b.Id), BookCategories.IsOldTestament(BookCategories.Of(b.Id)))).ToList();
        var marks = new Dictionary<(string, int), List<Color>>();
        var known = books.Select(b => b.Id).ToHashSet();
        foreach (var m in _vault.GetMarks())
        {
            if (!known.Contains(m.Ref.Book)) continue;
            if (!marks.TryGetValue((m.Ref.Book, m.Ref.Chapter), out var list)) marks[(m.Ref.Book, m.Ref.Chapter)] = list = [];
            list.Add(MarkColor(m.Color));
        }
        return new BibleArt.Data(books, _read, marks);
    }

    void ShareArt(RenderTargetBitmap picture, string name)
    {
        using (picture)
        {
            var path = Path.Combine(ExportFolder, $"{name} {DateTime.Now:yyyy-MM-dd HH-mm-ss}.png");
            try { picture.Save(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { StatusText.Text = ex.Message; return; }
            StatusText.Text = L("Bild gespeichert: {0}", path);
            // on a phone this opens the share sheet
            try { Shell.Open(path); } catch { /* no viewer: the path is in the status line */ }
        }
    }
}
