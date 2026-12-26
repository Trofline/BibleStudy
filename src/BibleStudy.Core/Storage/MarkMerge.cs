namespace BibleStudy.Core.Storage;

public sealed partial class VaultStore
{
    static bool SameMarkRow(Mark a, Mark b) =>
        a.Id == b.Id && a.Ref == b.Ref && a.LastVerse == b.LastVerse && a.TranslationId == b.TranslationId && a.Start == b.Start && a.End == b.End
        && a.Color == b.Color && a.Note == b.Note && a.FolderId == b.FolderId && a.Tags.SequenceEqual(b.Tags);

    /// <summary>
    /// Takes one step of marking back: <paramref name="before"/> are the marks of the chapter before the step, <paramref name="after"/> those right after it.
    /// Only what the step itself changed goes back. A mark that came later (from another device, from a friend) or whose note was written since stays as it is;
    /// the marks keep their numbers and the places corrected by hand (<paramref name="places"/>). A folder that is gone by now is left out.
    /// </summary>
    public void UndoMarks(IReadOnlyList<Mark> before, IReadOnlyList<Mark> after, IReadOnlyList<(long Mark, string Translation, int Verse, int Start, int End)> places)
    {
        var folders = GetFolders().Select(f => f.Id).ToHashSet();
        var now = GetMarks().ToDictionary(m => m.Id);
        var was = before.ToDictionary(m => m.Id);
        var then = after.ToDictionary(m => m.Id);
        // made by the step (or made anew under a number that became free)
        bool SameSpan(Mark a, Mark b) => a.Ref == b.Ref && a.LastVerse == b.LastVerse && a.TranslationId == b.TranslationId && a.Start == b.Start && a.End == b.End;
        DeleteMarks(after.Where(m => !(was.TryGetValue(m.Id, out var b) && SameSpan(b, m)) && now.TryGetValue(m.Id, out var n) && SameSpan(n, m)).Select(m => m.Id).ToList());
        foreach (var m in before)
        {
            if (then.TryGetValue(m.Id, out var a) && SameSpan(a, m))
            {
                // still there after the step: only its color, note, folder or tags may have changed
                if (SameMarkRow(a, m) || !now.TryGetValue(m.Id, out var n) || !SameSpan(n, m)) continue;
                UpdateMark(m.Id, n.Color == a.Color ? m.Color : n.Color, n.Note == a.Note ? m.Note : n.Note,
                    n.FolderId == a.FolderId ? (m.FolderId is long f && folders.Contains(f) ? f : null) : n.FolderId, n.Tags.SequenceEqual(a.Tags) ? m.Tags : n.Tags);
                continue;
            }
            var id = RestoreMark(m with { FolderId = m.FolderId is long folder && folders.Contains(folder) ? folder : null });
            foreach (var p in places.Where(p => p.Mark == m.Id)) SetMarkPlace(id, p.Translation, p.Verse, p.Start, p.End);
        }
    }

    /// <summary>
    /// Whether these marks can become one: at least two, all marks of whole verses, in one chapter, and the verses follow each other without a gap.
    /// </summary>
    public static bool CanMergeMarks(IReadOnlyList<Mark> marks)
    {
        if (marks.Count < 2 || marks.Any(m => !m.WholeVerse)) return false;
        var first = marks[0];
        if (marks.Any(m => m.Ref.Book != first.Ref.Book || m.Ref.Chapter != first.Ref.Chapter)) return false;
        var reach = 0;
        foreach (var m in marks.OrderBy(m => m.Ref.Verse).ThenBy(m => m.LastVerse))
        {
            if (reach > 0 && m.Ref.Verse > reach + 1) return false;   // a verse in between that is not marked
            reach = Math.Max(reach, m.LastVerse);
        }
        return true;
    }

    /// <summary>
    /// Makes one mark of several that follow each other (see <see cref="CanMergeMarks"/>): it takes the colour and folder of the first, the notes and tags of all.
    /// The old marks go. Returns the new mark, or null when they cannot be put together.
    /// </summary>
    public Mark? MergeMarks(IReadOnlyList<Mark> marks)
    {
        if (!CanMergeMarks(marks)) return null;
        var sorted = marks.OrderBy(m => m.Ref.Verse).ThenBy(m => m.LastVerse).ToList();
        var first = sorted[0];
        var last = sorted.Max(m => m.LastVerse);
        var notes = sorted.Select(m => m.Note.Trim()).Where(n => n.Length > 0).Distinct().ToList();
        var tags = sorted.SelectMany(m => m.Tags).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var text = string.Join(" ", sorted.Select(m => m.Text.Trim()).Where(t => t.Length > 0));
        foreach (var m in sorted) DeleteMark(m.Id);
        var id = AddMark(first.TranslationId, first.Ref, -1, -1, text, first.Color, string.Join("\n\n", notes), first.FolderId, tags, last);
        return GetMarks(first.Ref.Book, first.Ref.Chapter).FirstOrDefault(m => m.Id == id);
    }

    /// <summary>
    /// Cuts a mark that covers several whole verses into one mark per verse (colour, note, folder and tags go to each). <paramref name="verseText"/> gives the text of a verse.
    /// Returns the new marks, or an empty list when the mark covers only one verse or is not a whole-verse mark.
    /// </summary>
    public List<Mark> SplitMark(Mark mark, Func<int, string> verseText)
    {
        if (!mark.WholeVerse || !mark.MultiVerse) return [];
        DeleteMark(mark.Id);
        var made = new HashSet<long>();
        for (var v = mark.Ref.Verse; v <= mark.LastVerse; v++)
            made.Add(AddMark(mark.TranslationId, new Models.VerseRef(mark.Ref.Book, mark.Ref.Chapter, v), -1, -1, verseText(v).Trim(), mark.Color, mark.Note, mark.FolderId, mark.Tags));
        return [.. GetMarks(mark.Ref.Book, mark.Ref.Chapter).Where(m => made.Contains(m.Id))];
    }
}
