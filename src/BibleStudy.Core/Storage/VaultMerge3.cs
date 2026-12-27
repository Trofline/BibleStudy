using BibleStudy.Core.Models;

namespace BibleStudy.Core.Storage;

/// <summary>What a three-way merge did besides the plain merge: Taken = changes of the other side taken over, Deleted = items deleted here because the other side deleted them, Held = deletions that were not done because too many at once looked like a lost copy.</summary>
public sealed record ThreeWayResult(MergeResult Merge, int Taken, int Deleted, int Held);

public sealed partial class VaultStore
{
    /// <summary>
    /// Merges another copy with the help of the state both had after their last comparison (<paramref name="basePath"/>), so that it is clear which side changed what:
    /// changed only there → taken over here; changed only here → stays (the old text of the other side is not added to it); deleted only there and unchanged here →
    /// deleted here too (into the trash). Changed on both sides → both kept, as <see cref="MergeFrom(string, string)"/> does.
    /// A side that never had an item never deletes it: an empty or new copy only adds. When more than a few items, or more than a quarter, would be deleted
    /// at once, nothing is deleted (a reset or reinstalled device must not empty the other one).
    /// <paramref name="otherDbPath"/> must be a copy that may be changed.
    /// </summary>
    public ThreeWayResult MergeFrom(string otherDbPath, string copySuffix, string? basePath)
    {
        using var quiet = QuietPaths();
        if (basePath is null || !File.Exists(basePath)) return new ThreeWayResult(MergeFrom(otherDbPath, copySuffix), 0, 0, 0);
        // before the copies are opened (opening makes the lists they lack): which lists does an older version's copy or the old state not have at all?
        var skipLists = ListsMissingIn(otherDbPath); skipLists.UnionWith(ListsMissingIn(basePath));
        var bas = new VaultStore(basePath, "base");
        var other = new VaultStore(otherDbPath, "other");
        int taken = 0;
        var deletions = new List<Action>();
        var intended = new List<Action>();   // moved into another vault over there: no lost copy, these deletions are meant
        var movedThere = other.MovedOut();

        // marks: the same words of the same verses; what can change is the color, the note and the tags
        static Dictionary<string, Mark> Marks(VaultStore s) { var d = new Dictionary<string, Mark>(); foreach (var m in s.GetMarks()) d.TryAdd(MarkKey(m), m); return d; }
        static bool SameMark(Mark a, Mark b) => a.Color == b.Color && a.Note.Trim() == b.Note.Trim() && a.Tags.Order().SequenceEqual(b.Tags.Order());
        var mineMarks = Marks(this); var theirMarks = Marks(other);
        foreach (var (key, b) in Marks(bas))
        {
            mineMarks.TryGetValue(key, out var m); theirMarks.TryGetValue(key, out var t);
            var mineSame = m is not null && SameMark(m, b); var theirSame = t is not null && SameMark(t, b);
            if (mineSame && t is null) { var id = m!.Id; (movedThere.Contains(MovedMarkKey(m)) ? intended : deletions).Add(() => TrashMark(id)); }
            else if (mineSame && !theirSame) { UpdateMark(m!.Id, t!.Color, t.Note, m.FolderId, t.Tags); taken++; }
            else if (theirSame && m is null) other.DeleteMark(t!.Id);                                   // deleted here: it must not come back
            else if (theirSame && !mineSame) other.UpdateMark(t!.Id, m!.Color, m.Note, t.FolderId, m.Tags);   // the old state there must not be added to the new one here
        }

        // notes: one per verse
        var mineNotes = GetNotes().ToDictionary(n => n.Ref); var theirNotes = other.GetNotes().ToDictionary(n => n.Ref);
        foreach (var b in bas.GetNotes())
        {
            mineNotes.TryGetValue(b.Ref, out var m); theirNotes.TryGetValue(b.Ref, out var t);
            var was = Unnumbered(b.Text).Trim();
            var mineSame = m is not null && Unnumbered(m.Text).Trim() == was; var theirSame = t is not null && Unnumbered(t.Text).Trim() == was;
            if (mineSame && t is null) { var r = b.Ref; (movedThere.Contains(MovedNoteKey(r)) ? intended : deletions).Add(() => TrashNote(r)); }
            else if (mineSame && !theirSame) { SetNote(b.Ref, Unnumbered(t!.Text)); taken++; }
            else if (theirSame && m is null) other.SetNote(b.Ref, "");
            else if (theirSame && !mineSame) other.SetNote(b.Ref, Unnumbered(m!.Text));
        }

        // documents: the same title is the same document
        var (baseDocs, mineDocs, theirDocs) = PairDocuments(bas, this, other);
        foreach (var (title, b) in baseDocs)
        {
            mineDocs.TryGetValue(title, out var m); theirDocs.TryGetValue(title, out var t);
            if (m is not null && t is not null)
            {
                // tags and "template" beside the text: each one that was added or taken away on one side only is so on both, whatever happened to the text
                var tags = m.Tags.Union(t.Tags, StringComparer.OrdinalIgnoreCase)
                    .Where(x => !b.Tags.Contains(x, StringComparer.OrdinalIgnoreCase) || (m.Tags.Contains(x, StringComparer.OrdinalIgnoreCase) && t.Tags.Contains(x, StringComparer.OrdinalIgnoreCase))).ToList();
                var template = m.IsTemplate != b.IsTemplate ? m.IsTemplate : t.IsTemplate;
                if (template != m.IsTemplate || !tags.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(m.Tags)) { SetDocumentTags(m.Id, tags, template); taken++; }
                if (template != t.IsTemplate || !tags.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(t.Tags)) other.SetDocumentTags(t.Id, tags, template);
                m = m with { Tags = tags, IsTemplate = template }; t = t with { Tags = tags, IsTemplate = template };
            }
            var was = Unnumbered(b.Body).Trim();
            var mineSame = m is not null && Unnumbered(m.Body).Trim() == was; var theirSame = t is not null && Unnumbered(t.Body).Trim() == was;
            if (mineSame && t is null) { var id = m!.Id; (movedThere.Contains(MovedDocKey(m.Title)) ? intended : deletions).Add(() => TrashDocument(id)); }
            else if (mineSame && !theirSame) { UpdateDocument(m!.Id, m.Title, Unnumbered(t!.Body), m.Path, m.IsTemplate, m.Tags, m.FolderId); taken++; }
            else if (theirSame && m is null) other.DeleteDocument(t!.Id);
            else if (theirSame && !mineSame) other.UpdateDocument(t!.Id, t.Title, Unnumbered(m!.Body), t.Path, t.IsTemplate, t.Tags, t.FolderId);
        }

        // the plain lists: to-dos, bookmarks, the reading queue, prayers, own headings and cross references, the archive of the Bible studies
        var listCount = MergeLists(other, bas, deletions, ref taken, skipLists);

        // the structure: a mark, note or document that the other side put into another folder (and that lies here where it lay before) follows it
        taken += TakeFolderMoves(other, bas);

        var total = mineMarks.Count + mineNotes.Count + mineDocs.Count + listCount;
        var held = 0;
        if (deletions.Count > Math.Max(5, total / 4)) held = deletions.Count;   // looks like a lost or reset copy over there: keep everything
        else foreach (var d in deletions) d();
        LiftOrphanTodos();   // before anything new comes in, which could get the number of a deleted task
        foreach (var d in intended) d();
        // a folder deleted (or moved, or renamed) here must not come back from the other copy, when nothing new lies in it there
        DropFoldersGoneHere(other, bas);
        MergeMovedOut(other);
        var merge = MergeFrom(otherDbPath, copySuffix);
        // a folder deleted (or moved, or renamed) over there goes here too, when it is empty here by now
        if (held == 0) DropFoldersGoneThere(other, bas);
        return new ThreeWayResult(merge, taken, held > 0 ? intended.Count : deletions.Count + intended.Count, held);
    }

    /// <summary>
    /// The documents of the old state and of both copies under a common key: the title. Several documents may carry the same title ("Predigt (Kopie)" twice);
    /// then those with the same text belong together, and what is left over in the order in which they were made. Taking only one of them compared
    /// one document with another, and wrote its text over that.
    /// </summary>
    static (Dictionary<string, Document> Base, Dictionary<string, Document> Mine, Dictionary<string, Document> Theirs) PairDocuments(VaultStore bas, VaultStore mine, VaultStore theirs)
    {
        var made = new[] { bas, mine, theirs }.Select(_ => new Dictionary<string, Document>(StringComparer.OrdinalIgnoreCase)).ToArray();
        var all = new[] { bas, mine, theirs }.Select(s => s.GetDocuments().OrderBy(d => d.Id).ToLookup(d => d.Title, StringComparer.OrdinalIgnoreCase)).ToArray();
        foreach (var title in all.SelectMany(l => l.Select(g => g.Key)).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
        {
            var texts = new List<HashSet<string>>();   // the texts of the documents that belong together, by number
            string Key(int n) => n == 0 ? title : title + "\u0001" + n;
            for (var copy = 0; copy < all.Length; copy++)
            {
                var left = new List<Document>();
                void Put(int n, Document d)
                {
                    if (n == texts.Count) texts.Add([]);
                    texts[n].Add(Unnumbered(d.Body).Trim()); made[copy][Key(n)] = d;
                }
                foreach (var d in all[copy][title])
                {
                    var n = 0;
                    while (n < texts.Count && (made[copy].ContainsKey(Key(n)) || !texts[n].Contains(Unnumbered(d.Body).Trim()))) n++;
                    if (n < texts.Count) Put(n, d); else left.Add(d);
                }
                foreach (var d in left)
                {
                    var n = 0;
                    while (made[copy].ContainsKey(Key(n))) n++;
                    Put(n, d);
                }
            }
        }
        return (made[0], made[1], made[2]);
    }
}
