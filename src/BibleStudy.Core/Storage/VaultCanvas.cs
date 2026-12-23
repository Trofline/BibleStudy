using System.Globalization;
using BibleStudy.Core.Canvas;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Core.Storage;

/// <summary>
/// The canvases of a vault: endless surfaces with cards and arrows. Every card is a row of its own with a name that is the same on all devices, so two
/// devices can work on the same canvas and the synchronizing joins it card by card. Deleting only sets "gone": the other devices learn of it like of
/// any change, a canvas can be brought back, and what is gone for long is cleared away.
/// </summary>
public sealed partial class VaultStore
{
    /// <summary>How long a deleted canvas can be brought back.</summary>
    public const int CanvasKeepDays = 30;

    void InitCanvas()
    {
        Exec("""
            CREATE TABLE IF NOT EXISTS canvases(id INTEGER PRIMARY KEY, uid TEXT NOT NULL UNIQUE, title TEXT NOT NULL, gone TEXT, created TEXT, changed TEXT);
            CREATE TABLE IF NOT EXISTS canvas_cards(id INTEGER PRIMARY KEY, uid TEXT NOT NULL UNIQUE, canvas TEXT NOT NULL, kind TEXT NOT NULL, x INT, y INT, w INT, h INT, z INT, text TEXT, ref TEXT, color TEXT, gone TEXT, changed TEXT);
            CREATE TABLE IF NOT EXISTS canvas_arrows(id INTEGER PRIMARY KEY, uid TEXT NOT NULL UNIQUE, canvas TEXT NOT NULL, a TEXT NOT NULL, b TEXT NOT NULL, text TEXT, color TEXT, ends INT, gone TEXT, changed TEXT);
            CREATE INDEX IF NOT EXISTS canvas_cards_of ON canvas_cards(canvas);
            CREATE INDEX IF NOT EXISTS canvas_arrows_of ON canvas_arrows(canvas);
            """);
        // long gone: three times as long as a canvas can be brought back, so that a device that was away for a while still learns that it is gone
        var old = Stamp(DateTime.UtcNow.AddDays(-3 * CanvasKeepDays));
        foreach (var table in new[] { "canvases", "canvas_cards", "canvas_arrows" })
            Exec($"DELETE FROM {table} WHERE gone IS NOT NULL AND gone<$o", c => c.Parameters.AddWithValue("$o", old));
        Exec("DELETE FROM canvas_cards WHERE canvas NOT IN (SELECT uid FROM canvases)");
        Exec("DELETE FROM canvas_arrows WHERE canvas NOT IN (SELECT uid FROM canvases)");
    }

    static string Stamp(DateTime utc) => utc.ToString("o", CultureInfo.InvariantCulture);
    static DateTime? Time(SqliteDataReader r, int i) =>
        !r.IsDBNull(i) && DateTime.TryParse(r.GetString(i), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t) ? t.ToLocalTime() : null;

    /// <summary>The canvases, the one worked on last first; or those deleted that can still be brought back.</summary>
    public List<CanvasInfo> GetCanvases(bool gone = false) =>
        Query($"""
            SELECT c.uid, c.title, MAX(IFNULL(c.changed,''), IFNULL((SELECT MAX(changed) FROM canvas_cards k WHERE k.canvas=c.uid),'')) AS last, c.gone
            FROM canvases c WHERE c.gone {(gone ? "IS NOT NULL AND c.gone>=$since" : "IS NULL")} ORDER BY last DESC, c.id DESC
            """,
            c => { if (gone) c.Parameters.AddWithValue("$since", Stamp(DateTime.UtcNow.AddDays(-CanvasKeepDays))); },
            r => new CanvasInfo(r.GetString(0), r.GetString(1), Time(r, 2) ?? DateTime.Now, Time(r, 3)));

    public CanvasInfo AddCanvas(string title, CanvasBoard? board = null)
    {
        var uid = CanvasBoard.NewUid(); var now = Stamp(DateTime.UtcNow);
        Exec("INSERT INTO canvases(uid,title,created,changed) VALUES($u,$t,$n,$n)", c => { c.Parameters.AddWithValue("$u", uid); c.Parameters.AddWithValue("$t", title.Trim()); c.Parameters.AddWithValue("$n", now); });
        if (board is not null) SaveBoard(uid, CanvasBoard.Empty, board);
        return new CanvasInfo(uid, title.Trim(), DateTime.Now, null);
    }

    public void RenameCanvas(string uid, string title) => ChangeCanvas(uid, "title=$v", title.Trim());

    /// <summary>Deletes a canvas, or brings a deleted one back.</summary>
    public void SetCanvasGone(string uid, bool gone) => ChangeCanvas(uid, "gone=$v", gone ? Stamp(DateTime.UtcNow) : null);

    void ChangeCanvas(string uid, string set, string? value) => Exec($"UPDATE canvases SET {set}, changed=$n WHERE uid=$u", c =>
    {
        c.Parameters.AddWithValue("$u", uid); c.Parameters.AddWithValue("$v", (object?)value ?? DBNull.Value); c.Parameters.AddWithValue("$n", Stamp(DateTime.UtcNow));
    });

    /// <summary>What lies on a canvas.</summary>
    public CanvasBoard GetBoard(string uid)
    {
        static string S(SqliteDataReader r, int i) => r.IsDBNull(i) ? "" : r.GetString(i);
        static int N(SqliteDataReader r, int i) => r.IsDBNull(i) ? 0 : r.GetInt32(i);
        var cards = Query("SELECT uid,kind,x,y,w,h,text,ref,color,z FROM canvas_cards WHERE canvas=$c AND gone IS NULL", c => c.Parameters.AddWithValue("$c", uid),
            r => new CanvasCard(r.GetString(0), r.GetString(1), N(r, 2), N(r, 3), Math.Max(1, N(r, 4)), Math.Max(1, N(r, 5)), S(r, 6), S(r, 7), S(r, 8), N(r, 9)));
        var arrows = Query("SELECT uid,a,b,text,color,ends FROM canvas_arrows WHERE canvas=$c AND gone IS NULL", c => c.Parameters.AddWithValue("$c", uid),
            r => new CanvasArrow(r.GetString(0), r.GetString(1), r.GetString(2), S(r, 3), S(r, 4), N(r, 5)));
        return CanvasBoard.Of(cards, arrows);
    }

    /// <summary>Writes what changed between two states of a canvas, all or nothing. What is not among the changes stays as it is in the vault.</summary>
    public void SaveBoard(string uid, CanvasBoard before, CanvasBoard after)
    {
        var now = Stamp(DateTime.UtcNow);
        using var con = Open();
        using var tx = con.BeginTransaction();
        void Run(string sql, params (string Name, object? Value)[] values)
        {
            using var cmd = con.CreateCommand();
            cmd.CommandText = sql;
            foreach (var (name, value) in values) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$n", now);
            cmd.ExecuteNonQuery();
        }
        foreach (var c in after.Cards.Values)
            if (before.Cards.GetValueOrDefault(c.Uid) != c)
                Run("""
                    INSERT INTO canvas_cards(uid,canvas,kind,x,y,w,h,z,text,ref,color,changed) VALUES($u,$c,$k,$x,$y,$w,$h,$z,$t,$r,$f,$n)
                    ON CONFLICT(uid) DO UPDATE SET kind=$k,x=$x,y=$y,w=$w,h=$h,z=$z,text=$t,ref=$r,color=$f,gone=NULL,changed=$n
                    """, ("$u", c.Uid), ("$c", uid), ("$k", c.Kind), ("$x", c.X), ("$y", c.Y), ("$w", c.W), ("$h", c.H), ("$z", c.Z), ("$t", c.Text), ("$r", c.Ref), ("$f", c.Color));
        foreach (var a in after.Arrows.Values)
            if (before.Arrows.GetValueOrDefault(a.Uid) != a)
                Run("""
                    INSERT INTO canvas_arrows(uid,canvas,a,b,text,color,ends,changed) VALUES($u,$c,$a,$b,$t,$f,$e,$n)
                    ON CONFLICT(uid) DO UPDATE SET a=$a,b=$b,text=$t,color=$f,ends=$e,gone=NULL,changed=$n
                    """, ("$u", a.Uid), ("$c", uid), ("$a", a.From), ("$b", a.To), ("$t", a.Text), ("$f", a.Color), ("$e", a.Ends));
        foreach (var gone in before.Cards.Keys.Where(k => !after.Cards.ContainsKey(k))) Run("UPDATE canvas_cards SET gone=$n, changed=$n WHERE uid=$u", ("$u", gone));
        foreach (var gone in before.Arrows.Keys.Where(k => !after.Arrows.ContainsKey(k))) Run("UPDATE canvas_arrows SET gone=$n, changed=$n WHERE uid=$u", ("$u", gone));
        tx.Commit();
    }

    /// <summary>A document got another title: the cards that show it follow (they know it by its title).</summary>
    static void RenameOnCanvases(SqliteConnection con, long document, string title)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE canvas_cards SET ref=$t, changed=$n WHERE kind=$k AND ref=(SELECT title FROM documents WHERE id=$i) AND ref<>$t";
        cmd.Parameters.AddWithValue("$t", title.Trim()); cmd.Parameters.AddWithValue("$n", Stamp(DateTime.UtcNow));
        cmd.Parameters.AddWithValue("$k", CanvasKind.Document); cmd.Parameters.AddWithValue("$i", document);
        cmd.ExecuteNonQuery();
    }
}
