using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// The note and the document that are open for writing, and what happens to them in the vault meanwhile (the phone synchronises, the explorer moves or
/// deletes them, another tool writes them). Untouched, they simply show the new state; with something typed that is not saved yet, both are kept:
/// saving puts the lines of the other side in as well, instead of writing over them with the text as it was when it was opened.
/// </summary>
public partial class MainWindow
{
    string _noteStored = "";     // the note as it lay in the vault when it was shown or saved last
    Document? _docStored;        // the open document as it lay in the vault when it was opened or saved last (null = it is not there yet)

    /// <summary>A text with every [[link]] in the form the vault keeps it in today: the vault changes the links by itself, and that is no change of the text.</summary>
    static string WithLinksOfToday(string text, List<Document> docs)
    {
        if (!text.Contains("[[", StringComparison.Ordinal)) return text;
        var titles = docs.ToDictionary(d => d.Id, d => d.Title);
        var ids = docs.GroupBy(d => d.Title.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
        return DocumentLinks.NumberLinks(text, id => titles.GetValueOrDefault(id), t => ids.TryGetValue(t, out var id) ? id : null);
    }

    /// <summary>What was typed, together with what came into the vault since it was opened (<paramref name="opened"/>); as typed when nothing came.</summary>
    static string WithWhatCameIn(string typed, string opened, string stored, List<Document> docs)
    {
        if (stored.Trim().Length == 0 || stored == opened) return typed;
        opened = WithLinksOfToday(opened, docs); stored = WithLinksOfToday(stored, docs);
        if (stored.Trim() == opened.Trim()) return typed;
        var mine = WithLinksOfToday(typed, docs);
        return VaultStore.MergeLines(mine, stored, out _) ?? VaultStore.MergeText(mine, stored, out _);
    }

    /// <summary>The note as it is to be saved for this verse: what was typed and what came into the vault meanwhile.</summary>
    string NoteToSave(VerseRef r, string typed) =>
        WithWhatCameIn(typed, _noteRef == r ? _noteStored : "", _vault.GetNote(r)?.Text ?? "", _vault.GetDocuments());

    /// <summary>Writes the open document into the vault. One that is gone there by now (deleted on another device) is written as a new one: nothing typed is lost.</summary>
    void StoreOpenDocument(string title)
    {
        if (_doc is null) return;
        var body = DocBodyBox.Text ?? "";
        string[] Tags() => [.. (DocTagsBox.Text ?? "").Split(',', ';').Where(t => !IsCategoryTag(t.Trim())).Concat(SelectedCategoryTag())];
        var tags = Tags();
        var template = DocTemplateCheck.IsChecked == true;
        var folder = (DocFolderBox.SelectedItem as Folder)?.Id;
        var all = _vault.GetDocuments();
        var now = _doc.Id == 0 ? null : all.FirstOrDefault(d => d.Id == _doc.Id);
        long id;
        if (now is null) id = _vault.AddDocument(title, body, _doc.Path, template, tags, folder);
        else
        {
            id = now.Id;
            if (_docStored is { } was)
            {
                var merged = WithWhatCameIn(body, was.Body, now.Body, all);
                if (merged != body)
                {
                    var caret = DocBodyBox.CaretIndex;
                    body = merged;
                    DocBodyBox.Text = body; DocBodyBox.CaretIndex = Math.Min(caret, body.Length);
                }
                // what was not touched here follows the vault
                if (title == was.Title && now.Title != title) DocTitleBox.Text = title = now.Title;
                if (folder == was.FolderId) folder = now.FolderId;
                if (template == was.IsTemplate) template = now.IsTemplate;
                if (tags.Select(t => t.Trim()).Where(t => t.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(was.Tags)) tags = [.. now.Tags];
            }
            _vault.UpdateDocument(id, title, body, _doc.Path, template, tags, folder);
        }
        _docStored = _vault.GetDocuments().FirstOrDefault(d => d.Id == id);
        if (_docStored is { } saved) _doc = saved;
    }

    /// <summary>Something changed in the vault from outside: the open note and the open document show it, unless something typed there is not saved yet.</summary>
    void RefreshOpenEdits()
    {
        if (_noteRef is { } r && NoteText == _noteLoaded)
        {
            var text = _vault.GetNote(r)?.Text ?? "";
            if (text != _noteStored) LoadNote(text);
        }
        if (_doc is not { Id: > 0 } open || !DocEditorPanel.IsVisible || DocState() != _docSnapshot) return;
        if (_vault.GetDocuments().FirstOrDefault(d => d.Id == open.Id) is not { } now) { CloseDocument(); return; }
        if (_docStored is { } was && was.Title == now.Title && was.Body == now.Body && was.FolderId == now.FolderId && was.IsTemplate == now.IsTemplate && was.Tags.SequenceEqual(now.Tags)) return;
        var at = DocBodyBox.CaretIndex;
        OpenDocument(now);
        DocBodyBox.CaretIndex = Math.Min(at, DocBodyBox.Text?.Length ?? 0);
    }
}
