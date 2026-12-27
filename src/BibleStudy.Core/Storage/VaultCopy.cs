using BibleStudy.Core.Models;

namespace BibleStudy.Core.Storage;

public sealed partial class VaultStore
{
    /// <summary>
    /// Copies marks of this vault into <paramref name="target"/>: color, note, tags, the hand-corrected places and the folder (the same chain of folder names,
    /// made there when it is missing). A mark that is there already (the same words of the same verses) is not copied again, only its note and tags join the one there.
    /// Returns the ids of the marks copied, those already there counted as copied too (so a move may delete them here).
    /// </summary>
    public List<long> CopyMarksTo(VaultStore target, IEnumerable<long> ids) => CopyMarks(target, ids, new FolderCopier(this, target).Map, out _);

    /// <summary>The copy of marks with the folder each one gets there; <paramref name="added"/> counts those that were not there yet.</summary>
    List<long> CopyMarks(VaultStore target, IEnumerable<long> ids, Func<long?, long?> folderOf, out int added)
    {
        var mine = GetMarks().ToDictionary(m => m.Id);
        var there = new Dictionary<string, Mark>();
        foreach (var m in target.GetMarks()) there.TryAdd(MarkKey(m), m);
        var places = GetMarkPlaces();
        var done = new List<long>();
        added = 0;
        foreach (var id in ids.Distinct())
        {
            if (!mine.TryGetValue(id, out var m)) continue;
            done.Add(id);
            CopyImages(target, m.Note);
            if (there.TryGetValue(MarkKey(m), out var hit))
            {
                // a move deletes the mark here afterwards: what was written on it must be over there
                var joined = hit with { Note = MergeText(hit.Note, m.Note, out _), Tags = [.. hit.Tags.Union(m.Tags, StringComparer.OrdinalIgnoreCase)] };
                if (joined.Note != hit.Note || joined.Tags.Count != hit.Tags.Count) target.UpdateMark(hit.Id, hit.Color, joined.Note, hit.FolderId, joined.Tags);
                there[MarkKey(m)] = joined;
                continue;
            }
            var made = target.AddMark(m.TranslationId, m.Ref, m.Start, m.End, m.Text, m.Color, m.Note, folderOf(m.FolderId), m.Tags, m.EndVerse);
            there[MarkKey(m)] = m with { Id = made };
            added++;
            foreach (var ((mark, translation, verse), (start, end)) in places)
                if (mark == id) target.SetMarkPlace(made, translation, verse, start, end);
        }
        return done;
    }

    /// <summary>Copies notes into <paramref name="target"/> (with their folder). A note on a verse that has one there already is joined to it, nothing written is lost. Returns the verses copied.</summary>
    public List<VerseRef> CopyNotesTo(VaultStore target, IEnumerable<VerseRef> refs) => CopyNotes(target, refs, new FolderCopier(this, target).Map, out _);

    /// <summary>The pictures a text shows go along into the other vault.</summary>
    void CopyImages(VaultStore target, string text)
    {
        foreach (var id in NotePictures.Ids(text))
            if (GetImage(id) is { } img) target.AddImage(img.Data, img.Mime);
    }

    List<VerseRef> CopyNotes(VaultStore target, IEnumerable<VerseRef> refs, Func<long?, long?> folderOf, out int added)
    {
        var mine = GetNotes().ToDictionary(n => n.Ref);
        var there = target.GetNotes().ToDictionary(n => n.Ref);
        var done = new List<VerseRef>();
        added = 0;
        foreach (var r in refs.Distinct())
        {
            if (!mine.TryGetValue(r, out var n)) continue;
            done.Add(r);
            // the number in a link is that of a document of this vault: over there the link finds its document by the title
            var own = Unnumbered(n.Text);
            var text = there.TryGetValue(r, out var t) ? MergeText(t.Text, own, out _) : own;
            if (t is not null && Unnumbered(t.Text).Contains(own, StringComparison.Ordinal)) text = t.Text;
            CopyImages(target, n.Text);
            if (t is null || text != t.Text) { target.SetNote(r, text); added++; }
            if (t?.FolderId is null && folderOf(n.FolderId) is long f) target.SetNoteFolder(r, f);
        }
        return done;
    }

    /// <summary>
    /// A folder of one vault to the folder of the same names in another, made there when it is missing. With <paramref name="toRoot"/> the top of
    /// <paramref name="from"/> (or the folder <paramref name="fromRoot"/>) lands in that folder of <paramref name="to"/> instead of at its top.
    /// </summary>
    sealed class FolderCopier(VaultStore from, VaultStore to, long? toRoot = null, long? fromRoot = null)
    {
        readonly Dictionary<long, Folder> _from = from.GetFolders().ToDictionary(f => f.Id);
        readonly List<Folder> _to = to.GetFolders();
        readonly Dictionary<long, long> _done = [];

        public long? Map(long? id)
        {
            if (id is not long f || !_from.TryGetValue(f, out var folder) || f == fromRoot) return toRoot;
            if (_done.TryGetValue(f, out var known)) return known;
            var parent = folder.ParentId is long p && p != f ? Map(p) : toRoot;
            var match = _to.FirstOrDefault(x => x.ParentId == parent && string.Equals(x.Name.Trim(), folder.Name.Trim(), StringComparison.OrdinalIgnoreCase));
            long made;
            if (match is not null) made = match.Id;
            else
            {
                made = to.AddFolder(folder.Name);
                if (parent is long pp) to.SetFolderParent(made, pp);
                _to.Add(new Folder(made, folder.Name.Trim(), parent));
            }
            return _done[f] = made;
        }
    }
}
