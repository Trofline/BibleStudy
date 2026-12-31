namespace BibleStudy.Core.Storage;

public sealed partial class VaultStore
{
    /// <summary>
    /// A plain list of a vault for the three-way merge: <paramref name="Key"/> says which rows are the same entry (an SQL expression over the row "t"),
    /// <paramref name="Columns"/> are what can change about it. <paramref name="Later"/> is a column that came in a later version: a copy of an older version
    /// does not have it (or lost it), so its being empty there says nothing; the list is compared all the same, and an empty value there never wins over a filled one.
    /// <paramref name="Stamped"/>: the columns "changed" (when) and "gone" (deleted) are among them, so an entry changed on both sides can be settled, see <see cref="Settle"/>.
    /// </summary>
    sealed record ListSpec(string Table, string Key, string[] Columns, string? Later = null, bool Stamped = false);

    static readonly ListSpec[] Lists =
    [
        // a to-do is its text under its parent task; ticking off, the date and the verse can change
        new("todos", "IFNULL((SELECT p.text FROM todos p WHERE p.id=t.parent_id),'')||char(1)||IFNULL(t.text,'')", ["done", "due", "book", "chapter", "verse"]),
        // a bookmark is its first verse; a range (9–15) keeps its last verse in end_verse, which older versions do not know
        new("bookmarks", "t.book||'|'||t.chapter||'|'||IFNULL(t.verse,'')", ["text", "end_verse"], Later: "end_verse"),
        new("queue", "t.book||'|'||t.chapter||'|'||IFNULL(t.verse,'')", ["label"]),
        new("prayers", "IFNULL(t.text,'')||char(1)||IFNULL(t.created,'')", ["answered", "note", "book", "chapter", "verse"]),
        new("headings", "t.book||'|'||t.chapter||'|'||IFNULL(t.verse,'')||'|'||t.text", ["level"]),
        new("my_xrefs", "t.fbook||'|'||t.fchapter||'|'||IFNULL(t.fverse,'')||'>'||t.tbook||'|'||t.tchapter||'|'||IFNULL(t.tverse,'')", ["tend", "note"]),
        new("hidden_xrefs", "t.fbook||'|'||t.fchapter||'|'||IFNULL(t.fverse,'')||'>'||t.tbook||'|'||t.tchapter||'|'||IFNULL(t.tverse,'')", ["hidden"]),
        new("studies", "t.day||char(1)||t.title", ["passages", "notes", "questions"]),
        // a reading path is its name; its colour, its steps, the folder of the explorer it belongs to and whether it grows with it can change
        new("reading_paths", "t.name", ["color", "steps", "folder", "grow"]),
        // a spoken note is its sound; its name and its verse can change
        new("voice_notes", "t.uid", ["title", "book", "chapter", "verse"]),
        // a key word is its word and the book it is for; its forms, its sign and its color can change
        new("keywords", "t.book||char(1)||lower(t.word)", ["forms", "strongs", "symbol", "color"]),
        // a canvas, its cards and its arrows: deleting is a change like any other ("gone")
        new("canvases", "t.uid", ["title", "gone", "changed"], Stamped: true),
        new("canvas_cards", "t.uid", ["kind", "x", "y", "w", "h", "z", "text", "ref", "color", "gone", "changed"], Stamped: true),
        new("canvas_arrows", "t.uid", ["a", "b", "text", "color", "ends", "gone", "changed"], Stamped: true),
        // the structure of a passage and its lines; the words of the passage never change
        new("thoughts", "t.uid", ["title", "gone", "changed"], Stamped: true),
        new("thought_lines", "t.uid", ["level", "kind", "text", "gone", "changed"], Stamped: true),
    ];

    sealed record ListRow(long Id, object?[] Values);

    /// <summary>Whether a copy still holds the entry as it was: equal in every column, where an empty <see cref="ListSpec.Later"/> column of the copy counts as unchanged.</summary>
    static bool Unchanged(ListSpec spec, ListRow copy, ListRow was)
    {
        for (var i = 0; i < spec.Columns.Length; i++)
        {
            if (copy.Values[i] is null && spec.Columns[i] == spec.Later) continue;
            if ((copy.Values[i]?.ToString() ?? "") != (was.Values[i]?.ToString() ?? "")) return false;
        }
        return true;
    }

    /// <summary>
    /// An entry changed on both sides, with the time of each change: what is still there wins over what was deleted, else the later change wins; words written on
    /// both sides are joined, none are lost. Both devices come to the same result, whichever compares first.
    /// </summary>
    static object?[] Settle(ListSpec spec, ListRow mine, ListRow theirs, ListRow was)
    {
        int At(string column) => Array.IndexOf(spec.Columns, column);
        static string S(object? v) => v?.ToString() ?? "";
        var gone = At("gone"); var changed = At("changed"); var text = At("text");
        bool mineWins;
        if ((mine.Values[gone] is null) != (theirs.Values[gone] is null)) mineWins = mine.Values[gone] is null;
        else
        {
            var order = string.CompareOrdinal(S(mine.Values[changed]), S(theirs.Values[changed]));
            if (order == 0) order = string.CompareOrdinal(string.Join('|', mine.Values.Select(S)), string.Join('|', theirs.Values.Select(S)));
            mineWins = order >= 0;
        }
        var settled = (object?[])(mineWins ? mine : theirs).Values.Clone();
        if (text >= 0 && mine.Values[gone] is null && theirs.Values[gone] is null)
        {
            string m = S(mine.Values[text]), t = S(theirs.Values[text]), b = S(was.Values[text]);
            if (m != b && t != b && m != t) settled[text] = MergeLines(m, t, out _) ?? MergeText(m, t, out _);
            else if (m != b) settled[text] = m;
            else if (t != b) settled[text] = t;
        }
        return settled;
    }

    static bool SameValues(object?[] a, object?[] b) => a.Select(v => v?.ToString() ?? "").SequenceEqual(b.Select(v => v?.ToString() ?? ""));

    /// <summary>The columns in which the user writes, and those that are a list ("JHN 1;GEN 3"): of two changes neither may be lost.</summary>
    static readonly HashSet<string> Written = ["note", "notes", "questions"], Listed = ["passages", "steps", "forms", "strongs"], Place = ["book", "chapter", "verse"];

    /// <summary>
    /// An entry without times that both sides changed: what only one side changed is taken from there; words written on both sides are joined, as are lists of passages;
    /// of anything else changed on both sides the same one counts on both devices. Without an old state (<paramref name="was"/> null) what is here stays, unless it is empty.
    /// Leaving both as they were lost one of them: the state after the comparison is the base of the next one, which then took the other side for the only one that changed.
    /// </summary>
    static object?[] JoinRow(ListSpec spec, ListRow mine, ListRow theirs, ListRow? was)
    {
        static string S(object? v) => v?.ToString() ?? "";
        var joined = (object?[])mine.Values.Clone();
        for (var i = 0; i < joined.Length; i++)
        {
            var column = spec.Columns[i];
            if (Place.Contains(column) && column != "book") continue;   // the place is one thing: taken over with its book below
            int[] part = column == "book" ? [.. Enumerable.Range(0, joined.Length).Where(k => Place.Contains(spec.Columns[k]))] : [i];
            string Of(ListRow? r) => r is null ? "" : string.Join('|', part.Select(k => S(r.Values[k])));
            string m = Of(mine), t = Of(theirs), b = was is null ? string.Join('|', part.Select(_ => "")) : Of(was);
            if (m == t || t == b || (column == spec.Later && t.Length == 0)) continue;
            if (m != b)
            {
                if (Written.Contains(column)) { joined[i] = MergeLines(m, t, out _) ?? JoinText(m, t, out _); continue; }
                if (Listed.Contains(column)) { joined[i] = (MergeLines(m.Replace(';', '\n'), t.Replace(';', '\n'), out _) ?? m).Replace('\n', ';'); continue; }
                if (was is null || string.CompareOrdinal(m, t) > 0) continue;
            }
            foreach (var k in part) joined[k] = theirs.Values[k];
        }
        return joined;
    }

    /// <summary>Entries that both copies have and that differ, without an old state to compare with: what was written over there is added to what stands here. Returns how many changed.</summary>
    int JoinLists(VaultStore other)
    {
        var changed = 0;
        foreach (var spec in Lists)
        {
            var theirs = other.ListRows(spec);
            foreach (var (key, m) in ListRows(spec))
            {
                if (!theirs.TryGetValue(key, out var t) || SameValues(m.Values, t.Values)) continue;
                var both = spec.Stamped ? Settle(spec, m, t, new ListRow(0, new object?[m.Values.Length])) : JoinRow(spec, m, t, null);
                if (SameValues(m.Values, both)) continue;
                SetListRow(spec, m.Id, both); changed++;
            }
        }
        return changed;
    }

    /// <summary>A sub-task whose task was deleted on the other device stands on its own, instead of hanging on a task that is no longer there (or on the next new one, which gets its number).</summary>
    void LiftOrphanTodos() => Exec("UPDATE todos SET parent_id=NULL WHERE parent_id IS NOT NULL AND parent_id NOT IN (SELECT id FROM todos)");

    Dictionary<string, ListRow> ListRows(ListSpec spec)
    {
        var rows = new Dictionary<string, ListRow>();
        try
        {
            foreach (var (key, row) in Query($"SELECT t.id, {spec.Key}, {string.Join(",", spec.Columns.Select(c => "t." + c))} FROM {spec.Table} t", _ => { },
                         r => (r.IsDBNull(1) ? "" : r.GetValue(1).ToString() ?? "", new ListRow(r.GetInt64(0), [.. Enumerable.Range(2, spec.Columns.Length).Select(i => r.IsDBNull(i) ? null : r.GetValue(i))]))))
                rows.TryAdd(key, row);
        }
        catch (Microsoft.Data.Sqlite.SqliteException) { /* an older copy without this list (or a column of it) */ }
        return rows;
    }

    /// <summary>
    /// The lists that a copy does not hold (completely): a copy of an older version has no such table, or lacks a column. This must be looked at in the file
    /// BEFORE a <see cref="VaultStore"/> opens it, because opening creates what is missing, empty, and an empty list looks like "everything deleted over there".
    /// That is how a reading path made on the PC vanished when the phone still ran a version without reading paths.
    /// </summary>
    internal static HashSet<string> ListsMissingIn(string? path)
    {
        var missing = new HashSet<string>();
        if (path is null || !File.Exists(path)) return missing;
        try
        {
            using var con = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = path, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            con.Open();
            foreach (var spec in Lists)
            {
                using var cmd = con.CreateCommand();
                cmd.CommandText = $"SELECT name FROM pragma_table_info('{spec.Table}')";   // the names are ours, not from outside
                var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var r = cmd.ExecuteReader()) while (r.Read()) columns.Add(r.GetString(0));
                if (spec.Columns.Any(c => c != spec.Later && !columns.Contains(c))) missing.Add(spec.Table);
            }
        }
        catch (Microsoft.Data.Sqlite.SqliteException) { foreach (var spec in Lists) missing.Add(spec.Table); }   // not readable: compare nothing
        return missing;
    }

    void SetListRow(ListSpec spec, long id, object?[] values) =>
        Exec($"UPDATE {spec.Table} SET {string.Join(",", spec.Columns.Select((c, i) => $"{c}=$v{i}"))} WHERE id=$id", c =>
        {
            for (var i = 0; i < values.Length; i++) c.Parameters.AddWithValue("$v" + i, values[i] ?? DBNull.Value);
            c.Parameters.AddWithValue("$id", id);
        });

    void DeleteListRow(ListSpec spec, long id) => Exec($"DELETE FROM {spec.Table} WHERE id=$id", c => c.Parameters.AddWithValue("$id", id));

    /// <summary>
    /// The plain lists in the three-way merge (see <see cref="MergeFrom(string, string, string?)"/>): an entry changed only there is taken over, deleted only there
    /// is deleted here (through <paramref name="deletions"/>, which may be held back), changed or deleted only here is set in the other copy so that the
    /// plain merge afterwards does not bring the old state back. Returns how many entries there were here (for the guard against mass deletions).
    /// </summary>
    int MergeLists(VaultStore other, VaultStore bas, List<Action> deletions, ref int taken, ISet<string>? skip = null)
    {
        var total = 0;
        foreach (var spec in Lists)
        {
            // a copy from an older version has no such list: nothing to compare, so nothing is deleted or set (see ListsMissingIn)
            if (skip?.Contains(spec.Table) == true) { total += ListRows(spec).Count; continue; }
            var mine = ListRows(spec); var theirs = other.ListRows(spec);
            total += mine.Count;
            foreach (var (key, b) in bas.ListRows(spec))
            {
                mine.TryGetValue(key, out var m); theirs.TryGetValue(key, out var t);
                var mineSame = m is not null && Unchanged(spec, m, b); var theirSame = t is not null && Unchanged(spec, t, b);
                if (mineSame && t is null) { var id = m!.Id; var s = spec; deletions.Add(() => DeleteListRow(s, id)); }
                else if (mineSame && !theirSame) { SetListRow(spec, m!.Id, t!.Values); taken++; }
                else if (theirSame && m is null) other.DeleteListRow(spec, t!.Id);          // deleted here: it must not come back
                else if (theirSame && !mineSame) other.SetListRow(spec, t!.Id, m!.Values);   // changed here: the old state there must not win
                else if (m is not null && t is not null)
                {
                    // changed on both sides: the copy gets the outcome too, so that it counts as the same entry from here on
                    var both = spec.Stamped ? Settle(spec, m, t, b) : JoinRow(spec, m, t, b);
                    if (!SameValues(m.Values, both)) { SetListRow(spec, m.Id, both); taken++; }
                    if (!SameValues(t.Values, both)) other.SetListRow(spec, t.Id, both);
                }
            }
        }
        return total;
    }
}
