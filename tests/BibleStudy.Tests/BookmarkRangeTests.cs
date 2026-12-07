using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Tests;

/// <summary>Several chosen verses are remembered as ONE entry (Joh 1:9–15), and older versions and the sync keep working with it.</summary>
public class BookmarkRangeTests : IDisposable
{
    readonly string _dir;
    public BookmarkRangeTests() { _dir = Path.Combine(Path.GetTempPath(), "bs_bmrange_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_dir); }
    public void Dispose() { SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    VaultStore Vault(string name) => new(Path.Combine(_dir, name + ".db"), name);
    string Snap(VaultStore s) { var c = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".db"); s.BackupTo(c); return c; }

    static void Sql(string path, string sql)
    {
        SqliteConnection.ClearAllPools();
        using var con = new SqliteConnection($"Data Source={path};Pooling=False"); con.Open();
        using var cmd = con.CreateCommand(); cmd.CommandText = sql; cmd.ExecuteNonQuery();
    }

    [Fact]
    public void Nine_to_fifteen_is_one_entry_with_a_star_on_every_verse()
    {
        var v = Vault("v");
        Assert.True(v.ToggleBookmarks("JHN", 1, [(9, 15, "Das war das wahre Licht …")]));
        var b = Assert.Single(v.GetBookmarks());
        Assert.Equal(new VerseRef("JHN", 1, 9), b.Ref);
        Assert.Equal(15, b.Last);
        Assert.Equal(Enumerable.Range(9, 7), v.GetBookmarkedVerses("JHN", 1).Order());

        Assert.False(v.ToggleBookmarks("JHN", 1, [(9, 15, "")]));                 // the same choice again takes it off
        Assert.Empty(v.GetBookmarks());

        v.ToggleBookmarks("JHN", 1, [(9, 15, "")]);
        Assert.False(v.ToggleBookmark(new VerseRef("JHN", 1, 12), ""));            // one verse inside: the whole entry goes, not a hole in it
        Assert.Empty(v.GetBookmarks());
    }

    [Fact]
    public void Verses_that_do_not_follow_each_other_become_one_entry_per_run()
    {
        var v = Vault("v");
        v.ToggleBookmarks("JHN", 1, [(3, 3, "a"), (7, 9, "b")]);
        Assert.Equal([(3, 3), (7, 9)], v.GetBookmarks().Select(b => (b.Ref.Verse, b.Last)).Order());
        Assert.False(v.ToggleBookmarks("JHN", 1, [(3, 3, "a"), (7, 9, "b")]));
        Assert.Empty(v.GetBookmarks());
    }

    [Fact]
    public void A_range_takes_in_the_entries_inside_it()
    {
        var v = Vault("v");
        v.ToggleBookmark(new VerseRef("JHN", 1, 9), "neun");
        v.ToggleBookmark(new VerseRef("JHN", 1, 12), "zwölf");
        v.ToggleBookmark(new VerseRef("JHN", 1, 20), "zwanzig");
        Assert.True(v.ToggleBookmarks("JHN", 1, [(9, 15, "neun bis fünfzehn")]));
        Assert.Equal([(9, 15), (20, 20)], v.GetBookmarks().Select(b => (b.Ref.Verse, b.Last)).Order());
    }

    [Fact]
    public void An_older_vault_is_migrated_and_an_older_version_still_reads_the_new_one()
    {
        var path = Path.Combine(_dir, "old.db");
        Sql(path, "CREATE TABLE bookmarks(id INTEGER PRIMARY KEY, book TEXT, chapter INT, verse INT, text TEXT, created TEXT, UNIQUE(book, chapter, verse));" +
                  "INSERT INTO bookmarks(book,chapter,verse,text,created) VALUES('JHN',3,16,'Denn also','2026-01-01')");
        var v = new VaultStore(path, "old");
        var old = Assert.Single(v.GetBookmarks());
        Assert.Equal(16, old.Last);                                                // a bookmark of before is a single verse

        v.ToggleBookmarks("JHN", 1, [(9, 15, "Licht")]);
        // what an older version asks for: the entry is there, as its first verse with the text of the whole passage
        SqliteConnection.ClearAllPools();
        using var con = new SqliteConnection($"Data Source={path};Pooling=False"); con.Open();
        using var cmd = con.CreateCommand(); cmd.CommandText = "SELECT verse,text FROM bookmarks WHERE book='JHN' AND chapter=1";
        using var r = cmd.ExecuteReader();
        Assert.True(r.Read()); Assert.Equal(9, r.GetInt32(0)); Assert.Equal("Licht", r.GetString(1));
    }

    [Fact]
    public void Sync_carries_the_range_and_a_copy_of_an_older_version_does_not_shrink_it()
    {
        var pc = Vault("pc");
        pc.ToggleBookmark(new VerseRef("ROM", 8, 28), "Wir wissen");
        var basePath = Path.Combine(_dir, "base.db"); pc.BackupTo(basePath);
        var phonePath = Path.Combine(_dir, "phone.db"); pc.BackupTo(phonePath);

        // a range made on the PC reaches the phone
        pc.ToggleBookmarks("JHN", 1, [(9, 15, "Licht")]);
        var phone = new VaultStore(phonePath, "phone");
        phone.MergeFrom(Snap(pc), "PC", basePath);
        Assert.Contains(phone.GetBookmarks(), b => b.Ref.Verse == 9 && b.Last == 15);

        // the phone still runs an older version: its copy knows no end_verse, and it took the entry over as verse 9 only
        var newBase = Snap(pc);
        var oldPhone = Snap(pc);
        Sql(oldPhone, "ALTER TABLE bookmarks DROP COLUMN end_verse");
        Sql(oldPhone, "DELETE FROM bookmarks WHERE book='ROM'");                   // and deleted Rom 8:28 there
        pc.MergeFrom(oldPhone, "Handy", newBase);
        Assert.Contains(pc.GetBookmarks(), b => b.Ref.Verse == 9 && b.Last == 15); // the range stays
        Assert.DoesNotContain(pc.GetBookmarks(), b => b.Ref.Book == "ROM");        // and a deletion over there still travels

        // the phone is updated later: its copy has the column now, empty – that must not shrink the range either
        var base2 = Snap(pc);
        var updated = Snap(pc);
        Sql(updated, "UPDATE bookmarks SET end_verse=NULL");
        pc.MergeFrom(updated, "Handy", base2);
        Assert.Contains(pc.GetBookmarks(), b => b.Ref.Verse == 9 && b.Last == 15);
    }
}
