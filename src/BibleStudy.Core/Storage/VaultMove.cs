using BibleStudy.Core.Models;

namespace BibleStudy.Core.Storage;

/// <summary>
/// What one move of the structure editor changed, so that it can be taken back. Inside one vault the old places are kept
/// (<see cref="Folders"/>, <see cref="Marks"/>, <see cref="Notes"/>, <see cref="Docs"/>); into another vault the entries of the trash here
/// (<see cref="Trash"/>, in the order they were made) and what was made new over there (the <c>New…</c> lists).
/// </summary>
public sealed class MoveReceipt
{
    public bool OtherVault { get; init; }
    public List<(long Id, long? Was)> Folders { get; } = [];
    public List<(long Id, long? Was)> Marks { get; } = [];
    public List<(VerseRef Ref, long? Was)> Notes { get; } = [];
    public List<(long Id, long? Was)> Docs { get; } = [];
    public List<long> Trash { get; } = [];
    public List<long> NewFolders { get; } = [];
    public List<long> NewMarks { get; } = [];
    public List<VerseRef> NewNotes { get; } = [];
    public List<long> NewDocs { get; } = [];
    /// <summary>How many folders, marks, notes and documents were moved (what came along inside a moved folder not counted).</summary>
    public int Count { get; set; }
    /// <summary>Folders that could not go where they were dropped (into themselves or one of their own sub-folders).</summary>
    public int Refused { get; set; }
}

/// <summary>
/// Moving folders, marks, notes and documents around: inside one vault (a folder into another, a mark into a folder) and into another vault,
/// a folder with everything in it. Nothing is lost on the way: into another vault everything is first copied (a mark that is there already is not
/// added twice, a note on a verse that has one there is joined to it), and only what arrived goes into the trash here. Every move can be taken
/// back with <see cref="UndoMove"/>.
/// </summary>
public sealed partial class VaultStore
{
    void InitMoves() =>
        Exec("CREATE TABLE IF NOT EXISTS moved_out(key TEXT PRIMARY KEY, at TEXT NOT NULL)");

    /// <summary>
    /// Keys of what was moved into another vault from here. A synchronised copy of this vault takes such deletions over even when there are many of
    /// them at once (it holds many deletions back otherwise, as a lost copy looks like that), see <see cref="MergeFrom(string, string, string?)"/>.
    /// </summary>
    HashSet<string> MovedOut() =>
        [.. Query("SELECT key FROM moved_out WHERE at > $d", c => c.Parameters.AddWithValue("$d", DateTime.UtcNow.AddDays(-120).ToString("o")), r => r.GetString(0))];

    void NoteMovedOut(IEnumerable<string> keys)
    {
        using var con = Open(); using var tx = con.BeginTransaction();
        foreach (var k in keys)
        {
            using var cmd = con.CreateCommand();
            cmd.CommandText = "INSERT OR REPLACE INTO moved_out(key,at) VALUES($k,$d)";
            cmd.Parameters.AddWithValue("$k", k); cmd.Parameters.AddWithValue("$d", DateTime.UtcNow.ToString("o"));
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    void ForgetMovedOut(IEnumerable<string> keys)
    {
        foreach (var k in keys) Exec("DELETE FROM moved_out WHERE key=$k", c => c.Parameters.AddWithValue("$k", k));
    }

    /// <summary>The moves of the other copy join those here (a copy of the vault on another device).</summary>
    void MergeMovedOut(VaultStore other)
    {
        var mine = Query("SELECT key,at FROM moved_out", _ => { }, r => (r.GetString(0), r.GetString(1))).ToDictionary(x => x.Item1, x => x.Item2);
        foreach (var (k, at) in other.Query("SELECT key,at FROM moved_out", _ => { }, r => (r.GetString(0), r.GetString(1))))
            if (!mine.TryGetValue(k, out var was) || string.CompareOrdinal(was, at) < 0)
                Exec("INSERT OR REPLACE INTO moved_out(key,at) VALUES($k,$d)", c => { c.Parameters.AddWithValue("$k", k); c.Parameters.AddWithValue("$d", at); });
    }

    internal static string MovedMarkKey(Mark m) => "mark:" + MarkKey(m);
    internal static string MovedNoteKey(VerseRef r) => $"note:{r.Book}|{r.Chapter}|{r.Verse}";
    internal static string MovedDocKey(string title) => "doc:" + title.Trim().ToLowerInvariant();

    /// <summary>Takes out what lies inside a chosen folder already (it comes along with that folder) and folders inside other chosen folders.</summary>
    (List<long> Folders, List<long> Marks, List<VerseRef> Notes, List<long> Docs) Tidy(IEnumerable<long> folderIds, IEnumerable<long> markIds, IEnumerable<VerseRef> noteRefs, IEnumerable<long> docIds)
    {
        var folders = GetFolders().ToDictionary(f => f.Id);
        var chosen = folderIds.Distinct().Where(folders.ContainsKey).ToList();
        chosen = [.. chosen.Where(f => !chosen.Any(o => o != f && Subtree(folders, o).Contains(f)))];
        var inside = chosen.SelectMany(f => Subtree(folders, f)).ToHashSet();
        bool Free(long? folder) => folder is not long f || !inside.Contains(f);
        var marks = GetMarks().ToDictionary(m => m.Id);
        var notes = GetNotes().ToDictionary(n => n.Ref);
        var docs = GetDocuments().ToDictionary(d => d.Id);
        return (chosen,
            [.. markIds.Distinct().Where(id => marks.TryGetValue(id, out var m) && Free(m.FolderId))],
            [.. noteRefs.Distinct().Where(r => notes.TryGetValue(r, out var n) && Free(n.FolderId))],
            [.. docIds.Distinct().Where(id => docs.TryGetValue(id, out var d) && Free(d.FolderId))]);
    }

    /// <summary>
    /// Moves folders (with all they hold), marks, notes and documents into the folder <paramref name="into"/> of this vault (null = the top).
    /// A folder can not go into itself or one of its own sub-folders: it stays where it is (counted in <see cref="MoveReceipt.Refused"/>).
    /// </summary>
    public MoveReceipt MoveInside(long? into, IEnumerable<long> folderIds, IEnumerable<long> markIds, IEnumerable<VerseRef> noteRefs, IEnumerable<long> docIds)
    {
        var receipt = new MoveReceipt();
        if (into is long t && GetFolders().All(f => f.Id != t)) return receipt;
        var (folders, marks, notes, docs) = Tidy(folderIds, markIds, noteRefs, docIds);
        var allFolders = GetFolders().ToDictionary(f => f.Id);
        foreach (var id in folders)
        {
            var was = allFolders[id].ParentId;
            if (was == into) continue;
            if (!SetFolderParent(id, into)) { receipt.Refused++; continue; }
            receipt.Folders.Add((id, was));
        }
        var allMarks = GetMarks().ToDictionary(m => m.Id);
        foreach (var id in marks)
            if (allMarks[id].FolderId != into) { receipt.Marks.Add((id, allMarks[id].FolderId)); SetMarkFolder(id, into); }
        var allNotes = GetNotes().ToDictionary(n => n.Ref);
        foreach (var r in notes)
            if (allNotes[r].FolderId != into) { receipt.Notes.Add((r, allNotes[r].FolderId)); SetNoteFolder(r, into); }
        var allDocs = GetDocuments().ToDictionary(d => d.Id);
        foreach (var id in docs)
            if (allDocs[id].FolderId != into) { receipt.Docs.Add((id, allDocs[id].FolderId)); SetDocumentFolder(id, into); }
        receipt.Count = receipt.Folders.Count + receipt.Marks.Count + receipt.Notes.Count + receipt.Docs.Count;
        return receipt;
    }

    /// <summary>
    /// Moves folders (with their sub-folders and all they hold), marks, notes and documents into the folder <paramref name="into"/> of the vault
    /// <paramref name="target"/> (null = its top). A moved folder keeps its name there; one of the same name at that place is used, not made twice.
    /// Everything is copied first; only what arrived goes into the trash here, the folders last (so "Rückgängig" brings them back with their content).
    /// </summary>
    public MoveReceipt MoveToVault(VaultStore target, long? into, IEnumerable<long> folderIds, IEnumerable<long> markIds, IEnumerable<VerseRef> noteRefs, IEnumerable<long> docIds)
    {
        var receipt = new MoveReceipt { OtherVault = true };
        if (into is long t && target.GetFolders().All(f => f.Id != t)) return receipt;
        var (chosen, loneMarks, loneNotes, loneDocs) = Tidy(folderIds, markIds, noteRefs, docIds);

        var beforeFolders = target.GetFolders().Select(f => f.Id).ToHashSet();
        var beforeMarks = target.GetMarks().Select(m => m.Id).ToHashSet();
        var beforeNotes = target.GetNotes().Select(n => n.Ref).ToHashSet();
        var beforeDocs = target.GetDocuments().Select(d => d.Id).ToHashSet();

        var folders = GetFolders().ToDictionary(f => f.Id);
        var marks = GetMarks();
        var notes = GetNotes();
        var docs = GetDocuments();
        var goneMarks = new List<long>(); var goneNotes = new List<VerseRef>(); var goneDocs = new List<long>();
        var goneFolders = new List<long>();
        foreach (var root in chosen)
        {
            var tree = Subtree(folders, root);
            var name = folders[root].Name.Trim();
            var top = target.GetFolders().FirstOrDefault(f => f.ParentId == into && string.Equals(f.Name.Trim(), name, StringComparison.OrdinalIgnoreCase))?.Id;
            if (top is null) { top = target.AddFolder(name); if (into is long p) target.SetFolderParent(top.Value, p); }
            var copier = new FolderCopier(this, target, top, root);
            foreach (var f in tree.Where(f => f != root)) copier.Map(f);   // empty sub-folders come along too
            goneMarks.AddRange(CopyMarks(target, marks.Where(m => m.FolderId is long f && tree.Contains(f)).Select(m => m.Id), copier.Map, out _));
            goneNotes.AddRange(CopyNotes(target, notes.Where(n => n.FolderId is long f && tree.Contains(f)).Select(n => n.Ref), copier.Map, out _));
            var inTree = docs.Where(d => d.FolderId is long f && tree.Contains(f)).ToList();
            CopyDocuments(target, inTree, copier.Map, out _);
            goneDocs.AddRange(inTree.Select(d => d.Id));
            // the deepest first: each folder goes into the trash empty, and comes back before what lay in it
            goneFolders.AddRange(tree.OrderByDescending(f => Depth(folders, f)));
            receipt.Count++;
        }
        long? Into(long? _) => into;
        goneMarks.AddRange(CopyMarks(target, loneMarks, Into, out _));
        goneNotes.AddRange(CopyNotes(target, loneNotes, Into, out _));
        CopyDocuments(target, docs.Where(d => loneDocs.Contains(d.Id)), Into, out _);
        goneDocs.AddRange(loneDocs);
        receipt.Count += loneMarks.Count + loneNotes.Count + loneDocs.Count;

        // what arrived over there no longer counts as moved out of that vault (it may have been moved back)
        var arrived = target.GetMarks().Where(m => !beforeMarks.Contains(m.Id)).ToList();
        target.ForgetMovedOut([.. arrived.Select(MovedMarkKey), .. goneNotes.Select(MovedNoteKey), .. docs.Where(d => goneDocs.Contains(d.Id)).Select(d => MovedDocKey(d.Title))]);
        // here: the keys first (a copy on another device takes these deletions over), then into the trash
        var byId = marks.ToDictionary(m => m.Id);
        NoteMovedOut([.. goneMarks.Select(id => MovedMarkKey(byId[id])), .. goneNotes.Select(MovedNoteKey), .. docs.Where(d => goneDocs.Contains(d.Id)).Select(d => MovedDocKey(d.Title))]);
        foreach (var id in goneMarks) if (TrashMark(id) is > 0 and var x) receipt.Trash.Add(x);
        foreach (var r in goneNotes) if (TrashNote(r) is > 0 and var x) receipt.Trash.Add(x);
        foreach (var id in goneDocs) if (TrashDocument(id) is > 0 and var x) receipt.Trash.Add(x);
        foreach (var id in goneFolders) if (TrashFolder(id) is > 0 and var x) receipt.Trash.Add(x);

        receipt.NewFolders.AddRange(target.GetFolders().Select(f => f.Id).Where(id => !beforeFolders.Contains(id)));
        receipt.NewMarks.AddRange(arrived.Select(m => m.Id));
        receipt.NewNotes.AddRange(target.GetNotes().Select(n => n.Ref).Where(r => !beforeNotes.Contains(r)));
        receipt.NewDocs.AddRange(target.GetDocuments().Select(d => d.Id).Where(id => !beforeDocs.Contains(id)));
        return receipt;
    }

    static int Depth(Dictionary<long, Folder> folders, long id)
    {
        var depth = 0;
        for (var at = folders.GetValueOrDefault(id)?.ParentId; at is long p && depth < 64; at = folders.GetValueOrDefault(p)?.ParentId) depth++;
        return depth;
    }

    /// <summary>
    /// Takes a move back: inside this vault everything goes back to its old place; from another vault (<paramref name="target"/>) what was moved
    /// comes out of the trash here, and what the move made over there goes into the trash there (so nothing written meanwhile is lost) and its new folders go, when empty.
    /// </summary>
    public void UndoMove(MoveReceipt receipt, VaultStore? target = null)
    {
        if (!receipt.OtherVault)
        {
            foreach (var (id, was) in receipt.Docs) SetDocumentFolder(id, was);
            foreach (var (r, was) in receipt.Notes) SetNoteFolder(r, was);
            foreach (var (id, was) in receipt.Marks) SetMarkFolder(id, was);
            foreach (var (id, was) in Enumerable.Reverse(receipt.Folders)) SetFolderParent(id, was);
            return;
        }
        var back = new List<string>();
        foreach (var id in Enumerable.Reverse(receipt.Trash)) RestoreFromTrash(id);
        if (target is null) return;
        var marks = target.GetMarks().ToDictionary(m => m.Id);
        foreach (var id in receipt.NewMarks) if (marks.TryGetValue(id, out var m)) { back.Add(MovedMarkKey(m)); target.TrashMark(id); }
        foreach (var r in receipt.NewNotes) { back.Add(MovedNoteKey(r)); target.TrashNote(r); }
        var docs = target.GetDocuments().ToDictionary(d => d.Id);
        foreach (var id in receipt.NewDocs) if (docs.TryGetValue(id, out var d)) { back.Add(MovedDocKey(d.Title)); target.TrashDocument(id); }
        // the new folders, the deepest first, only when nothing is in them (anything put there meanwhile keeps its folder)
        var folders = target.GetFolders().ToDictionary(f => f.Id);
        foreach (var id in receipt.NewFolders.Where(folders.ContainsKey).OrderByDescending(f => Depth(folders, f)))
            if (target.FolderIsEmpty(id)) target.DeleteFolder(id);
        ForgetMovedOut(back);
    }

    /// <summary>True when the folder holds no marks, notes, documents or folders.</summary>
    public bool FolderIsEmpty(long id) =>
        Query("SELECT 1 FROM folders WHERE parent_id=$i UNION ALL SELECT 1 FROM marks WHERE folder_id=$i UNION ALL SELECT 1 FROM notes WHERE folder_id=$i UNION ALL SELECT 1 FROM documents WHERE folder_id=$i LIMIT 1",
            c => c.Parameters.AddWithValue("$i", id), _ => 1).Count == 0;
}
