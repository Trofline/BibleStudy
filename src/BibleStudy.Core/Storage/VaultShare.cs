using System.Text.Json;
using System.Text.RegularExpressions;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Storage;

/// <summary>How many entries a share file brought (or found there already).</summary>
public sealed record ShareResult(int Folders, int Marks, int Notes, int Documents, int AlreadyThere)
{
    public int Total => Marks + Notes + Documents;
}

/// <summary>
/// What a share file is: one folder (its content lies at the top of the file, <see cref="Name"/> is the folder's name) or a selection
/// (single marks, notes, documents and folders). It travels as "share.json" next to the "vault.db" of an ordinary vault export, so an
/// older version still opens the file as a vault of its own.
/// </summary>
public sealed record ShareManifest(int Format, string Kind, string Name)
{
    public const string Entry = "share.json";
    public const string FolderKind = "folder";
    public const string SelectionKind = "selection";
    public bool IsFolder => Kind == FolderKind;

    public string ToJson() => JsonSerializer.Serialize(new { format = Format, kind = Kind, name = Name });

    /// <summary>The manifest of a share file; null when the text is none (an ordinary vault export has no manifest).</summary>
    public static ShareManifest? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            var kind = root.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null;
            var name = root.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
            var format = root.TryGetProperty("format", out var f) && f.TryGetInt32(out var fi) ? fi : 1;
            if (kind is not (FolderKind or SelectionKind)) return null;
            name = name.Trim();
            if (name.Length > 80) name = name[..80];
            return new ShareManifest(format, kind, name);
        }
        catch (JsonException) { return null; }
    }
}

public sealed partial class VaultStore
{
    /// <summary>
    /// Copies a part of this vault into <paramref name="target"/> (an empty vault: the share file). A shared folder comes with its sub-folders and
    /// all marks, notes and documents in them. When exactly one folder is shared and nothing else, its content lies at the top of the target;
    /// otherwise every shared folder is a folder at the top of it. Single marks, notes and documents lie at the top without a folder.
    /// </summary>
    public ShareResult ShareInto(VaultStore target, IEnumerable<long> folderIds, IEnumerable<long> markIds, IEnumerable<VerseRef> noteRefs, IEnumerable<long> docIds)
    {
        var folders = GetFolders().ToDictionary(f => f.Id);
        var chosen = folderIds.Distinct().Where(folders.ContainsKey).ToList();
        // a folder inside another shared folder comes with that one
        chosen = [.. chosen.Where(f => !chosen.Any(o => o != f && Subtree(folders, o).Contains(f)))];
        var loneMarks = markIds.Distinct().ToList();
        var loneNotes = noteRefs.Distinct().ToList();
        var loneDocs = docIds.Distinct().ToList();
        var single = chosen.Count == 1 && loneMarks.Count == 0 && loneNotes.Count == 0 && loneDocs.Count == 0;

        var marks = GetMarks();
        var notes = GetNotes();
        var docs = GetDocuments();
        int nFolders = 0, nMarks = 0, nNotes = 0, nDocs = 0;
        foreach (var root in chosen)
        {
            var tree = Subtree(folders, root);
            long? top = single ? null : target.AddFolder(folders[root].Name);
            if (top is not null) nFolders++;
            var copier = new FolderCopier(this, target, top, root);
            foreach (var f in tree.Where(f => f != root)) { copier.Map(f); nFolders++; }   // empty sub-folders come along too
            CopyMarks(target, marks.Where(m => m.FolderId is long f && tree.Contains(f)).Select(m => m.Id), copier.Map, out var a); nMarks += a;
            CopyNotes(target, notes.Where(n => n.FolderId is long f && tree.Contains(f)).Select(n => n.Ref), copier.Map, out var b); nNotes += b;
            nDocs += CopyDocuments(target, docs.Where(d => d.FolderId is long f && tree.Contains(f)), copier.Map, out _);
        }
        long? Loose(long? _) => null;
        CopyMarks(target, loneMarks, Loose, out var lm); nMarks += lm;
        CopyNotes(target, loneNotes, Loose, out var ln); nNotes += ln;
        nDocs += CopyDocuments(target, docs.Where(d => loneDocs.Contains(d.Id)), Loose, out _);
        return new ShareResult(nFolders, nMarks, nNotes, nDocs, 0);
    }

    /// <summary>
    /// Takes in everything of a share file (<paramref name="package"/>): its folders, marks, notes and documents go into the folder
    /// <paramref name="into"/> of this vault (null = the top). A folder of the same name at the same place is used, not made twice; a mark that is
    /// here already is not added again, a note on a verse that has one here is joined to it. Nothing here is deleted or overwritten.
    /// </summary>
    public ShareResult TakeShare(VaultStore package, long? into)
    {
        var before = GetFolders().Count;
        var copier = new FolderCopier(package, this, into);
        foreach (var f in package.GetFolders()) copier.Map(f.Id);   // empty folders too
        var marks = package.GetMarks();
        var notes = package.GetNotes();
        var docs = package.GetDocuments();
        package.CopyMarks(this, marks.Select(m => m.Id), copier.Map, out var nMarks);
        package.CopyNotes(this, notes.Select(n => n.Ref), copier.Map, out var nNotes);
        var nDocs = package.CopyDocuments(this, docs, copier.Map, out var sameDocs);
        var there = marks.Count - nMarks + notes.Count - nNotes + sameDocs;
        return new ShareResult(GetFolders().Count - before, nMarks, nNotes, nDocs, there);
    }

    /// <summary>The folder with all folders below it.</summary>
    static HashSet<long> Subtree(Dictionary<long, Folder> folders, long root)
    {
        var tree = new HashSet<long> { root };
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var f in folders.Values)
                if (f.ParentId is long p && tree.Contains(p) && tree.Add(f.Id)) grew = true;
        }
        return tree;
    }

    [GeneratedRegex(@"\(bild:(?<id>[0-9a-f]{8,64})\)")]
    private static partial Regex ImageRef();

    /// <summary>
    /// Copies documents with their tags and pictures. A document with the same title and text there already is not copied again; another one
    /// with the same title gets a number behind its title. Returns how many were added; <paramref name="same"/> counts those that were there already.
    /// </summary>
    int CopyDocuments(VaultStore target, IEnumerable<Document> docs, Func<long?, long?> folderOf, out int same)
    {
        var there = target.GetDocuments();
        var added = 0;
        same = 0;
        foreach (var d in docs)
        {
            var body = Unnumbered(d.Body);
            if (there.Any(t => string.Equals(t.Title, d.Title, StringComparison.OrdinalIgnoreCase) && Unnumbered(t.Body).Trim() == body.Trim())) { same++; continue; }
            var title = d.Title;
            for (var n = 2; there.Any(t => string.Equals(t.Title, title, StringComparison.OrdinalIgnoreCase)); n++) title = $"{d.Title} ({n})";
            foreach (var id in ImageRef().Matches(body).Select(m => m.Groups["id"].Value).Distinct())
                if (GetImage(id) is { } img) target.AddImage(img.Data, img.Mime);
            var made = target.AddDocument(title, body, d.Path, d.IsTemplate, d.Tags, folderOf(d.FolderId));
            there.Add(new Document(made, title, body, d.Path, d.IsTemplate, DateTime.UtcNow, d.Tags, null));
            added++;
        }
        return added;
    }
}
