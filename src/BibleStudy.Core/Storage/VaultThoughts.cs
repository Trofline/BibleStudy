using System.Globalization;
using BibleStudy.Core.Thoughts;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Core.Storage;

/// <summary>
/// The structures of passages ("Gedankengang"). The words of the passage are kept once and never change; every line is a row of its own whose name is made of the structure and
/// the place where the line begins, so the same line has the same name on all devices and the synchronizing joins a structure line by line. Deleting only sets "gone",
/// like on a canvas (<see cref="CanvasKeepDays"/>).
/// </summary>
public sealed partial class VaultStore
{
    void InitThoughts()
    {
        Exec("""
            CREATE TABLE IF NOT EXISTS thoughts(id INTEGER PRIMARY KEY, uid TEXT NOT NULL UNIQUE, title TEXT NOT NULL, ref TEXT, translation TEXT, language TEXT, words TEXT NOT NULL, gone TEXT, created TEXT, changed TEXT);
            CREATE TABLE IF NOT EXISTS thought_lines(id INTEGER PRIMARY KEY, uid TEXT NOT NULL UNIQUE, thought TEXT NOT NULL, at INT NOT NULL, level INT, kind TEXT, text TEXT, gone TEXT, changed TEXT);
            CREATE INDEX IF NOT EXISTS thought_lines_of ON thought_lines(thought);
            """);
        var old = Stamp(DateTime.UtcNow.AddDays(-3 * CanvasKeepDays));
        foreach (var table in new[] { "thoughts", "thought_lines" })
            Exec($"DELETE FROM {table} WHERE gone IS NOT NULL AND gone<$o", c => c.Parameters.AddWithValue("$o", old));
        Exec("DELETE FROM thought_lines WHERE thought NOT IN (SELECT uid FROM thoughts)");
    }

    /// <summary>The structures, the one worked on last first; or those deleted that can still be brought back.</summary>
    public List<ThoughtInfo> GetThoughts(bool gone = false) =>
        Query($"""
            SELECT t.uid, t.title, IFNULL(t.ref,''), IFNULL(t.translation,''), IFNULL(t.language,''), MAX(IFNULL(t.changed,''), IFNULL((SELECT MAX(changed) FROM thought_lines l WHERE l.thought=t.uid),'')) AS last, t.gone
            FROM thoughts t WHERE t.gone {(gone ? "IS NOT NULL AND t.gone>=$since" : "IS NULL")} ORDER BY last DESC, t.id DESC
            """,
            c => { if (gone) c.Parameters.AddWithValue("$since", Stamp(DateTime.UtcNow.AddDays(-CanvasKeepDays))); },
            r => new ThoughtInfo(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), Time(r, 5) ?? DateTime.Now, Time(r, 6)));

    public ThoughtInfo AddThought(string title, string place, string translation, ThoughtMap map)
    {
        var uid = Canvas.CanvasBoard.NewUid(); var now = Stamp(DateTime.UtcNow);
        Exec("INSERT INTO thoughts(uid,title,ref,translation,language,words,created,changed) VALUES($u,$t,$r,$b,$l,$w,$n,$n)", c =>
        {
            c.Parameters.AddWithValue("$u", uid); c.Parameters.AddWithValue("$t", title.Trim()); c.Parameters.AddWithValue("$r", place); c.Parameters.AddWithValue("$b", translation);
            c.Parameters.AddWithValue("$l", map.Language); c.Parameters.AddWithValue("$w", map.Words.ToString()); c.Parameters.AddWithValue("$n", now);
        });
        SaveThought(uid, null, map);
        return new ThoughtInfo(uid, title.Trim(), place, translation, map.Language, DateTime.Now, null);
    }

    public void RenameThought(string uid, string title) => ChangeThought(uid, "title=$v", title.Trim());

    /// <summary>Deletes a structure, or brings a deleted one back.</summary>
    public void SetThoughtGone(string uid, bool gone) => ChangeThought(uid, "gone=$v", gone ? Stamp(DateTime.UtcNow) : null);

    void ChangeThought(string uid, string set, string? value) => Exec($"UPDATE thoughts SET {set}, changed=$n WHERE uid=$u", c =>
    {
        c.Parameters.AddWithValue("$u", uid); c.Parameters.AddWithValue("$v", (object?)value ?? DBNull.Value); c.Parameters.AddWithValue("$n", Stamp(DateTime.UtcNow));
    });

    public ThoughtMap? GetThought(string uid)
    {
        var kept = Query("SELECT words, IFNULL(language,'') FROM thoughts WHERE uid=$u", c => c.Parameters.AddWithValue("$u", uid), r => (Words: r.GetString(0), Language: r.GetString(1)));
        if (kept.Count == 0) return null;
        static string S(SqliteDataReader r, int i) => r.IsDBNull(i) ? "" : r.GetString(i);
        var lines = Query("SELECT at,level,kind,text FROM thought_lines WHERE thought=$u AND gone IS NULL", c => c.Parameters.AddWithValue("$u", uid),
            r => new ThoughtLine(r.GetInt32(0), r.IsDBNull(1) ? 0 : Math.Clamp(r.GetInt32(1), 0, ThoughtMap.MaxLevel), S(r, 2), S(r, 3)));
        return ThoughtMap.Of(ThoughtText.Parse(kept[0].Words), kept[0].Language, lines);
    }

    /// <summary>Writes the lines that changed between two states, all or nothing. What is not among the changes stays as it is in the vault.</summary>
    public void SaveThought(string uid, ThoughtMap? before, ThoughtMap after)
    {
        var now = Stamp(DateTime.UtcNow);
        using var con = Open();
        using var tx = con.BeginTransaction();
        void Run(string sql, params (string Name, object Value)[] values)
        {
            using var cmd = con.CreateCommand();
            cmd.CommandText = sql;
            foreach (var (name, value) in values) cmd.Parameters.AddWithValue(name, value);
            cmd.Parameters.AddWithValue("$n", now);
            cmd.ExecuteNonQuery();
        }
        string Name(int at) => uid + "@" + at.ToString(CultureInfo.InvariantCulture);
        foreach (var l in after.Lines.Values)
            if (before?.Lines.GetValueOrDefault(l.At) != l)
                Run("""
                    INSERT INTO thought_lines(uid,thought,at,level,kind,text,changed) VALUES($u,$t,$a,$l,$k,$x,$n)
                    ON CONFLICT(uid) DO UPDATE SET level=$l,kind=$k,text=$x,gone=NULL,changed=$n
                    """, ("$u", Name(l.At)), ("$t", uid), ("$a", l.At), ("$l", l.Level), ("$k", l.Kind), ("$x", l.Note));
        if (before is not null)
            foreach (var gone in before.Lines.Keys.Where(k => !after.Lines.ContainsKey(k))) Run("UPDATE thought_lines SET gone=$n, changed=$n WHERE uid=$u", ("$u", Name(gone)));
        tx.Commit();
    }
}
