using System.Globalization;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Storage;

/// <summary>One quiet time ("Stille Zeit"): the verse that spoke that day (<paramref name="Words"/> as it was read) and what was written to it.</summary>
public sealed record Devotion(long Id, string Uid, DateTime Day, VerseRef Ref, string Words, string Text);

/// <summary>
/// The journal of the quiet times. An entry has a name that is the same on all devices, and deleting it only sets "gone", so the synchronizing
/// joins it like a card of a canvas (see <see cref="ListSpec"/>): nothing written on two devices is lost, and what was deleted stays deleted.
/// </summary>
public sealed partial class VaultStore
{
    const string DevotionDay = "yyyy-MM-dd";

    void InitDevotions()
    {
        Exec("CREATE TABLE IF NOT EXISTS devotions(id INTEGER PRIMARY KEY, uid TEXT NOT NULL UNIQUE, day TEXT NOT NULL, book TEXT NOT NULL, chapter INT NOT NULL, verse INT NOT NULL, words TEXT, text TEXT, gone TEXT, created TEXT, changed TEXT)");
        // long gone: every device had the time to learn of it
        Exec("DELETE FROM devotions WHERE gone IS NOT NULL AND gone<$o", c => c.Parameters.AddWithValue("$o", Stamp(DateTime.UtcNow.AddDays(-3 * CanvasKeepDays))));
    }

    /// <summary>All quiet times, the newest first.</summary>
    public List<Devotion> GetDevotions() =>
        Query("SELECT id,uid,day,book,chapter,verse,words,text FROM devotions WHERE gone IS NULL ORDER BY day DESC, created DESC, id DESC", _ => { },
            r => new Devotion(r.GetInt64(0), r.GetString(1),
                DateTime.TryParseExact(r.GetString(2), DevotionDay, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : DateTime.MinValue,
                new VerseRef(r.GetString(3), r.GetInt32(4), r.GetInt32(5)), r.IsDBNull(6) ? "" : r.GetString(6), r.IsDBNull(7) ? "" : r.GetString(7)));

    /// <summary>Keeps a quiet time; returns its name.</summary>
    public string AddDevotion(DateTime day, VerseRef verse, string words, string text)
    {
        var uid = Guid.NewGuid().ToString("N");
        Exec("INSERT INTO devotions(uid,day,book,chapter,verse,words,text,created,changed) VALUES($u,$d,$b,$c,$v,$w,$t,$n,$n)", c =>
        {
            c.Parameters.AddWithValue("$u", uid); c.Parameters.AddWithValue("$d", day.ToString(DevotionDay, CultureInfo.InvariantCulture));
            c.Parameters.AddWithValue("$b", verse.Book); c.Parameters.AddWithValue("$c", verse.Chapter); c.Parameters.AddWithValue("$v", verse.Verse);
            c.Parameters.AddWithValue("$w", words.Trim()); c.Parameters.AddWithValue("$t", text.Trim()); c.Parameters.AddWithValue("$n", Stamp(DateTime.UtcNow));
        });
        return uid;
    }

    public void SetDevotionText(string uid, string text) => ChangeDevotion(uid, "text=$v", text.Trim());

    /// <summary>Deletes an entry, or brings it back.</summary>
    public void SetDevotionGone(string uid, bool gone) => ChangeDevotion(uid, "gone=$v", gone ? Stamp(DateTime.UtcNow) : null);

    void ChangeDevotion(string uid, string set, string? value) => Exec($"UPDATE devotions SET {set}, changed=$n WHERE uid=$u", c =>
    {
        c.Parameters.AddWithValue("$u", uid); c.Parameters.AddWithValue("$v", (object?)value ?? DBNull.Value); c.Parameters.AddWithValue("$n", Stamp(DateTime.UtcNow));
    });
}
