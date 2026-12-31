using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;
using BibleStudy.Core.Storage;
using BibleStudy.Core.Thoughts;

namespace BibleStudy.App;

/// <summary>The structures of passages in the program: the page (menu "Ansichten") and "Gedankengang zeigen" in the menu of a verse. The page itself is <see cref="ThoughtView"/>.</summary>
public partial class MainWindow
{
    /// <summary>More verses than this in one structure would be a heap nobody can read, and slow on a phone.</summary>
    internal const int ThoughtVerses = 80;

    void InitThoughts()
    {
        WonderPane.NewThoughts = () =>
        {
            var view = new ThoughtView(new ThoughtHost
            {
                Phone = IsPhone, Vault = () => _vault, Place = CanvasPlace, Find = FindThoughtPassageAsync,
                Suggest = () => _curBook.Length == 0 || _selected is null && _selVerses.Count == 0 ? "" : PlaceOf(_selVerses.Count > 0 ? _selVerses : [_selected!.Value]),
                OpenPlace = place => { if (StudyPassage.ParseList(place).FirstOrDefault() is { } p) OpenWonderVerse(p.Book, p.Chapter, Math.Max(1, p.From)); },
                Say = text => StatusText.Text = text, SayWithUndo = (text, undo) => ShowUndoToast(text, undo), SavePicture = SaveCanvasPicture, SaveDocument = SaveThoughtDocument, Serif = UiSerif,
                Letters = hebrew => (hebrew ? HebrewFont : ScriptureFont, Math.Clamp(_fontSize, 14, 34) * (hebrew ? 1.15 : 1)),
            });
            view.CloseRequested += ShowReader;
            return view;
        };
        Closing += (_, _) => WonderPane.OpenedThoughts?.Leave();
        if (Application.Current?.TryGetFeature(typeof(Avalonia.Controls.ApplicationLifetimes.IActivatableLifetime)) is Avalonia.Controls.ApplicationLifetimes.IActivatableLifetime life)
            life.Deactivated += (_, e) => { if (e.Kind == Avalonia.Controls.ApplicationLifetimes.ActivationKind.Background) WonderPane.OpenedThoughts?.Leave(); };
    }

    void InitThoughtKeys() => AddHandler(KeyDownEvent, (_, e) =>
    {
        if (WonderPane.IsVisible && WonderPane.Content is ThoughtView view && view.HandleKey(e)) e.Handled = true;
    }, RoutingStrategies.Tunnel);

    /// <summary>The passage typed with its words in the shown translation, up to <see cref="ThoughtVerses"/> verses.</summary>
    async Task<ThoughtPassage?> FindThoughtPassageAsync(string typed) => PassageParser.Parse(typed, out _) is { } passages ? await ThoughtPassageAsync(passages) : null;

    async Task<ThoughtPassage?> ThoughtPassageAsync(IReadOnlyList<PassageRef> passages)
    {
        if (TranslationBox.SelectedItem is not TranslationInfo t) return null;
        // "Eph 2,1-3.8" is one passage with a gap, "Eph 2; Joh 3" are two: only what is in one book belongs together
        var book = passages.FirstOrDefault()?.Book;
        var (all, _) = await ExpandPassagesAsync(passages.Where(p => p.Book == book));
        var verses = all.Distinct().OrderBy(v => v.Chapter).ThenBy(v => v.Verse).ToList();
        var words = new List<(int, int, string)>(); var steps = new List<StudyPassage>();
        foreach (var chapter in verses.Take(ThoughtVerses).GroupBy(v => v.Chapter))
        {
            var text = await VerseTextsAsync(book!, chapter.Key);
            var there = chapter.Select(v => (v.Verse, Text: text(v.Verse))).Where(v => v.Text.Trim().Length > 0).ToList();
            words.AddRange(there.Select(v => (chapter.Key, v.Verse, v.Text)));
            steps.AddRange(MarkLogic.Runs(there.Select(v => v.Verse)).Select(r => new StudyPassage(book!, chapter.Key, r.From, r.To)));
        }
        if (words.Count == 0) return null;
        var place = StudyPassage.Join(steps); var kept = ThoughtText.Of(words);
        return new ThoughtPassage(place, CanvasPlace(place), t.ShortName, Connectives.LanguageOf(t.Language, kept.Text), kept, verses.Count > ThoughtVerses);
    }

    /// <summary>From the menu of a verse: several chosen verses go straight into lines; for a single one the page asks how far the passage goes.</summary>
    async Task ShowThoughtOfAsync(List<int> verses)
    {
        var (book, chapter, place) = (_curBook, _curChapter, PlaceOf(verses));
        await ShowWonderAsync(Wonder.Thoughts);
        if (verses.Count == 1) { WonderPane.Thoughts.Ask(place); return; }
        await WonderPane.Thoughts.MakeAsync(ThoughtPassageAsync([.. MarkLogic.Runs(verses).Select(r => new PassageRef(book, chapter, r.From, r.To))]));
    }

    void SaveThoughtDocument(string title, string body)
    {
        var name = L("Gedankengang: {0}", title);
        if (_vault.FindDocument(name) is not null) name += " · " + DateTime.Now.ToString("g", Loc.Culture);
        _vault.AddDocument(name, body, null, false, []);
        RefreshCollection(); RefreshDocs();
        StatusText.Text = L("Gespeichert als Dokument „{0}“ (unter Dokumente).", name);
        ShowUndoToast(StatusText.Text, () =>
        {
            OpenWork(NavGroups.First(g => g.Name == "Dokumente"), KnowledgeTab);
            if (_vault.FindDocument(name) is { } doc) OpenDocument(doc);
            return Task.CompletedTask;
        }, L("Öffnen"));
    }
}
