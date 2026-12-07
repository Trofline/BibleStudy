using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Tests;

/// <summary>A whole chapter can be remembered to read it later: one entry on "verse 0", next to the remembered verses of the chapter.</summary>
public class BookmarkChapterTests : IDisposable
{
    readonly string _dir;
    public BookmarkChapterTests() { _dir = Path.Combine(Path.GetTempPath(), "bs_bmchapter_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_dir); }
    public void Dispose() { SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    VaultStore Vault(string name) => new(Path.Combine(_dir, name + ".db"), name);
    string Snap(VaultStore s) { var c = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".db"); s.BackupTo(c); return c; }

    [Fact]
    public void The_chapter_is_one_entry_and_a_second_press_takes_it_off()
    {
        var v = Vault("v");
        Assert.False(v.IsChapterBookmarked("ROM", 8));
        Assert.True(v.ToggleChapterBookmark("ROM", 8, "So gibt es nun keine Verdammnis …"));
        Assert.True(v.IsChapterBookmarked("ROM", 8));
        var b = Assert.Single(v.GetBookmarks());
        Assert.True(b.IsChapter);
        Assert.Equal(VerseRef.WholeChapter("ROM", 8), b.Ref);
        Assert.Empty(v.GetBookmarkedVerses("ROM", 8));                           // no star on a verse: the chapter is not one of its verses

        Assert.False(v.ToggleChapterBookmark("ROM", 8, ""));
        Assert.False(v.IsChapterBookmarked("ROM", 8));
        Assert.Empty(v.GetBookmarks());
    }

    [Fact]
    public void Verses_of_the_chapter_and_the_chapter_live_side_by_side()
    {
        var v = Vault("v");
        v.ToggleBookmarks("ROM", 8, [(28, 30, "Wir wissen")]);
        v.ToggleChapterBookmark("ROM", 8, "");
        Assert.Equal(2, v.GetBookmarks().Count);
        Assert.Equal(Enumerable.Range(28, 3), v.GetBookmarkedVerses("ROM", 8).Order());

        Assert.False(v.ToggleBookmarks("ROM", 8, [(28, 30, "")]));              // the verses go, the chapter stays
        Assert.True(v.IsChapterBookmarked("ROM", 8));
        v.ToggleBookmark(new VerseRef("ROM", 8, 1), "");
        v.ToggleChapterBookmark("ROM", 8, "");                                    // the chapter goes, the verse stays
        Assert.Equal(1, Assert.Single(v.GetBookmarks()).Ref.Verse);
    }

    [Fact]
    public void Sync_carries_the_chapter_and_its_removal()
    {
        var pc = Vault("pc");
        var basePath = Path.Combine(_dir, "base.db"); pc.BackupTo(basePath);
        var phonePath = Path.Combine(_dir, "phone.db"); pc.BackupTo(phonePath);

        pc.ToggleChapterBookmark("JHN", 3, "Es war aber ein Mensch");
        var phone = new VaultStore(phonePath, "phone");
        phone.MergeFrom(Snap(pc), "PC", basePath);
        Assert.True(phone.IsChapterBookmarked("JHN", 3));

        // read on the phone and taken off there: it goes on the PC too
        var base2 = Snap(phone);
        phone.ToggleChapterBookmark("JHN", 3, "");
        pc.MergeFrom(Snap(phone), "Handy", base2);
        Assert.False(pc.IsChapterBookmarked("JHN", 3));
    }
}
