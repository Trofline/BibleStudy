namespace BibleStudy.Core.Storage;

public sealed partial class VaultStore
{
    /// <summary>
    /// A plain list of a vault for the three-way merge: <paramref name="Key"/> says which rows are the same entry (an SQL expression over the row "t"),
    /// <paramref name="Columns"/> are what can change about it. <paramref name="Later"/> is a column that came in a later version: a copy of an older version
    /// does not have it (or lost it), so its being empty there says nothing; the list is compared all the same, and an empty value there never wins over a filled one.
    /// </summary>
    sealed record ListSpec(string Table, string Key, string[] Columns, string? Later = null);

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
            }
        }
        return total;
    }
}
