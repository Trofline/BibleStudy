using BibleStudy.Core.Models;

namespace BibleStudy.Core.Storage;

/// <summary>
/// The folder tree in a three-way merge (see <see cref="VaultStore.MergeFrom(string, string, string?)"/>). A folder is known by its path of names
/// (the same name at the same place is the same folder on every device), so moving, renaming and deleting folders travels to the other copy:
/// what the other side put elsewhere follows here, a folder that is gone there goes here once it is empty, and a folder that is gone here does not
/// come back from the other copy, unless something new lies in it there (that is never lost).
/// </summary>
public sealed partial class VaultStore
{
    /// <summary>The path of a folder as a key: its names from the top, without case ("" = no folder).</summary>
    static string FolderKey(Dictionary<long, Folder> folders, long? id)
    {
        var parts = new List<string>();
        for (var at = id; at is long f && folders.TryGetValue(f, out var folder) && parts.Count < 64; at = folder.ParentId)
            parts.Insert(0, folder.Name.Trim().ToLowerInvariant());
        return string.Join("/", parts);
    }

    static List<string> FolderNames(Dictionary<long, Folder> folders, long? id)
    {
        var parts = new List<string>();
        for (var at = id; at is long f && folders.TryGetValue(f, out var folder) && parts.Count < 64; at = folder.ParentId)
            parts.Insert(0, folder.Name.Trim());
        return parts;
    }

    /// <summary>The folder of this path of names, made where it is missing (null for no names = the top).</summary>
    long? EnsureFolderPath(IEnumerable<string> names)
    {
        long? at = null;
        foreach (var name in names)
        {
            var hit = GetFolders().FirstOrDefault(f => f.ParentId == at && string.Equals(f.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));
            if (hit is not null) { at = hit.Id; continue; }
            var made = AddFolder(name);
            if (at is long p) SetFolderParent(made, p);
            at = made;
        }
        return at;
    }

    /// <summary>
    /// Marks, notes and documents that the other side put into another folder since the last comparison, and that lie here still where they lay
    /// then, go into that folder here (made when missing). Returns how many moved.
    /// </summary>
    int TakeFolderMoves(VaultStore other, VaultStore bas)
    {
        var mineF = GetFolders().ToDictionary(f => f.Id);
        var theirF = other.GetFolders().ToDictionary(f => f.Id);
        var baseF = bas.GetFolders().ToDictionary(f => f.Id);
        var moved = 0;
        long? Follow(long? mine, long? was, long? theirs, out bool move)
        {
            var b = FolderKey(baseF, was);
            move = FolderKey(mineF, mine) == b && FolderKey(theirF, theirs) != b;
            return move ? EnsureFolderPath(FolderNames(theirF, theirs)) : null;
        }

        static Dictionary<string, Mark> Marks(VaultStore s) { var d = new Dictionary<string, Mark>(); foreach (var m in s.GetMarks()) d.TryAdd(MarkKey(m), m); return d; }
        var mineMarks = Marks(this); var theirMarks = Marks(other);
        foreach (var (key, b) in Marks(bas))
            if (mineMarks.TryGetValue(key, out var m) && theirMarks.TryGetValue(key, out var t) && Follow(m.FolderId, b.FolderId, t.FolderId, out var move) is var to && move)
            { SetMarkFolder(m.Id, to); moved++; }

        var mineNotes = GetNotes().ToDictionary(n => n.Ref); var theirNotes = other.GetNotes().ToDictionary(n => n.Ref);
        foreach (var b in bas.GetNotes())
            if (mineNotes.TryGetValue(b.Ref, out var m) && theirNotes.TryGetValue(b.Ref, out var t) && Follow(m.FolderId, b.FolderId, t.FolderId, out var move) is var to && move)
            { SetNoteFolder(m.Ref, to); moved++; }

        static Dictionary<string, Document> Docs(VaultStore s) { var d = new Dictionary<string, Document>(StringComparer.OrdinalIgnoreCase); foreach (var x in s.GetDocuments()) d.TryAdd(x.Title, x); return d; }
        var mineDocs = Docs(this); var theirDocs = Docs(other);
        foreach (var (title, b) in Docs(bas))
            if (mineDocs.TryGetValue(title, out var m) && theirDocs.TryGetValue(title, out var t) && Follow(m.FolderId, b.FolderId, t.FolderId, out var move) is var to && move)
            { SetDocumentFolder(m.Id, to); moved++; }
        return moved;
    }

    /// <summary>
    /// Folders that were there at the last comparison and are gone here (deleted, moved or renamed here) are taken out of the other copy before it is
    /// merged in, so they do not come back; only when everything in them there is here too (a mark, note or document new there keeps its folder).
    /// </summary>
    void DropFoldersGoneHere(VaultStore other, VaultStore bas)
    {
        var mineF = GetFolders().ToDictionary(f => f.Id);
        var minePaths = mineF.Keys.Select(id => FolderKey(mineF, id)).ToHashSet();
        var basF = bas.GetFolders().ToDictionary(f => f.Id);
        var basePaths = basF.Keys.Select(id => FolderKey(basF, id)).ToHashSet();
        var mineMarks = GetMarks().Select(MarkKey).ToHashSet();
        var mineNotes = GetNotes().Select(n => n.Ref).ToHashSet();
        var mineDocs = GetDocuments().Select(d => d.Title.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var theirF = other.GetFolders().ToDictionary(f => f.Id);
        var paths = theirF.Keys.ToDictionary(id => id, id => FolderKey(theirF, id));
        var marks = other.GetMarks(); var notes = other.GetNotes(); var docs = other.GetDocuments();
        foreach (var id in theirF.Keys.OrderByDescending(f => Depth(theirF, f)))
        {
            var p = paths[id];
            if (!basePaths.Contains(p) || minePaths.Contains(p)) continue;
            if (other.GetFolders().Any(f => f.ParentId == id)) continue;
            if (!marks.Where(m => m.FolderId == id).All(m => mineMarks.Contains(MarkKey(m)))) continue;
            if (!notes.Where(n => n.FolderId == id).All(n => mineNotes.Contains(n.Ref))) continue;
            if (!docs.Where(d => d.FolderId == id).All(d => mineDocs.Contains(d.Title.Trim()))) continue;
            other.DeleteFolder(id);
        }
    }

    /// <summary>Folders that were there at the last comparison and are gone in the other copy go here too, once nothing lies in them here.</summary>
    void DropFoldersGoneThere(VaultStore other, VaultStore bas)
    {
        var theirF = other.GetFolders().ToDictionary(f => f.Id);
        var theirPaths = theirF.Keys.Select(id => FolderKey(theirF, id)).ToHashSet();
        var basF = bas.GetFolders().ToDictionary(f => f.Id);
        var basePaths = basF.Keys.Select(id => FolderKey(basF, id)).ToHashSet();
        var mineF = GetFolders().ToDictionary(f => f.Id);
        var paths = mineF.Keys.ToDictionary(id => id, id => FolderKey(mineF, id));
        foreach (var id in mineF.Keys.OrderByDescending(f => Depth(mineF, f)))
            if (basePaths.Contains(paths[id]) && !theirPaths.Contains(paths[id]) && FolderIsEmpty(id)) DeleteFolder(id);
    }
}
