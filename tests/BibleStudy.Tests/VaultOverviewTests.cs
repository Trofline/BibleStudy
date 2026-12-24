using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Tests;

/// <summary>The list "Alles": everything of the user's own in one place, and how it is searched and grouped.</summary>
public class VaultOverviewTests : IDisposable
{
    readonly string _dir;
    public VaultOverviewTests() { _dir = Path.Combine(Path.GetTempPath(), "bs_overview_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_dir); }
    public void Dispose() { SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    VaultStore Vault() => new(Path.Combine(_dir, "v.db"), "v");

    [Fact]
    public void Every_kind_is_in_the_list_and_a_part_of_a_marked_verse_is_no_entry_of_its_own()
    {
        var v = Vault();
        var folder = v.AddFolder("Gnade");
        v.ToggleBookmarks("JHN", 1, [(4, 5, "In ihm war das Leben")]);
        v.SetNote(new VerseRef("JHN", 1, 9), "Licht für alle");
        v.SetNoteFolder(new VerseRef("JHN", 1, 9), folder);
        v.AddMark("LUT", new VerseRef("ROM", 8, 28), -1, -1, "Wir wissen aber", "#F5C542", "", folder, ["Trost"]);
        v.AddMark("LUT", new VerseRef("ROM", 8, 28), 0, 3, "Wir", "#5B8DEF", "", null, []);
        v.AddMark("LUT", new VerseRef("ROM", 8, 1), 0, 2, "So", "#5B8DEF", "", null, []);
        v.AddDocument("Predigt", "Text", null, false, [], null);

        var all = v.GetOwnEntries();
        Assert.Equal(5, all.Count);
        var b = Assert.Single(all, e => e.Kind == SavedKind.Bookmark);
        Assert.Equal((4, 5), (b.Ref!.Value.Verse, b.Last));
        Assert.Equal(folder, Assert.Single(all, e => e.Kind == SavedKind.Note).FolderId);
        Assert.Equal(2, all.Count(e => e.Kind == SavedKind.Mark));
        Assert.Equal("Predigt", Assert.Single(all, e => e.Kind == SavedKind.Document).Title);
        Assert.All(all, e => Assert.Equal(OwnAge.Today, OwnList.Age(e.When, DateTime.Now)));
        Assert.Equal(all.OrderByDescending(e => e.When).Select(e => e.When), all.Select(e => e.When));
    }

    [Fact]
    public void A_removed_bookmark_comes_back_as_it_was()
    {
        var v = Vault();
        v.ToggleBookmarks("JHN", 1, [(9, 15, "Das war das Licht")]);
        var before = Assert.Single(v.GetBookmarks());
        v.RemoveBookmark(before.Id);
        Assert.Empty(v.GetBookmarks());
        v.RestoreBookmark(before);
        v.RestoreBookmark(before);   // twice does no harm
        Assert.Equal(before, Assert.Single(v.GetBookmarks()));
    }

    [Theory]
    [InlineData("licht", true)]
    [InlineData("Joh 1,4", true)]
    [InlineData("1:4", true)]
    [InlineData("1,5", false)]
    [InlineData("leben gnade", true)]
    [InlineData("weihnachten", true)]
    [InlineData("leben hirte", false)]
    [InlineData("", true)]
    public void The_search_looks_at_the_place_the_text_the_folder_and_the_tags(string query, bool found)
    {
        var e = new OwnEntry(SavedKind.Mark, 1, new VerseRef("JHN", 1, 4), 4, "", "In ihm war das Leben", "Das Licht", null, 1, ["Weihnachten"], DateTime.Now);
        Assert.Equal(found, OwnList.Matches(e, "Johannes 1:4", "Gnade", query));
    }

    [Fact]
    public void Entries_are_grouped_by_the_calendar_day_not_by_hours()
    {
        var now = new DateTime(2026, 12, 24, 0, 30, 0);
        Assert.Equal(OwnAge.Today, OwnList.Age(now.AddMinutes(-20), now));
        Assert.Equal(OwnAge.Yesterday, OwnList.Age(now.AddMinutes(-40), now));
        Assert.Equal(OwnAge.Week, OwnList.Age(now.AddDays(-6), now));
        Assert.Equal(OwnAge.Month, OwnList.Age(now.AddDays(-7), now));
        Assert.Equal(OwnAge.Older, OwnList.Age(now.AddDays(-30), now));
    }
}
