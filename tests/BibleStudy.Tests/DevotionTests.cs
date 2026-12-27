using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

public class DevotionTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("bs-devotion").FullName;
    static readonly DateTime Today = new(2026, 12, 27);
    static readonly VerseRef Psalm = new("PSA", 23, 1), John = new("JHN", 3, 16);

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    string PathOf(string name) => Path.Combine(_dir, name + ".db");
    VaultStore Vault(string name) => new(PathOf(name), name);

    string Copy(string from, string to)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Copy(PathOf(from), PathOf(to), true);
        return PathOf(to);
    }

    /// <summary>Both devices take over what the other one has, from the state they last had in common.</summary>
    void Sync(VaultStore a, VaultStore b)
    {
        string fromA = Copy("a", "fromA"), fromB = Copy("b", "fromB"), stateA = Copy("base", "stateA"), stateB = Copy("base", "stateB");
        a.MergeFrom(fromB, "Sync", stateA);
        b.MergeFrom(fromA, "Sync", stateB);
    }

    [Fact]
    public void An_entry_is_kept_changed_deleted_and_brought_back()
    {
        var v = Vault("v");
        var uid = v.AddDevotion(Today, Psalm, "Der Herr ist mein Hirte", " Danke ");
        v.AddDevotion(Today.AddDays(-1), John, "Denn so hat Gott", "");
        Assert.Equal([Psalm, John], v.GetDevotions().Select(d => d.Ref));   // the newest first
        var entry = v.GetDevotions()[0];
        Assert.Equal((Today, "Der Herr ist mein Hirte", "Danke"), (entry.Day, entry.Words, entry.Text));
        v.SetDevotionText(uid, "Er sorgt für mich");
        Assert.Contains(OwnSearch.Search(v, "sorgt"), h => h.Kind == OwnKind.Devotion && h.Ref == Psalm);
        Assert.Contains(OwnSearch.About(v, Psalm), h => h.Kind == OwnKind.Devotion);
        v.SetDevotionGone(uid, true);
        Assert.Single(v.GetDevotions());
        v.SetDevotionGone(uid, false);
        Assert.Equal(2, v.GetDevotions().Count);
        v.Wipe();
        Assert.Empty(v.GetDevotions());
    }

    [Fact]
    public void Two_devices_come_to_the_same_journal()
    {
        var a = Vault("a");
        var kept = a.AddDevotion(Today.AddDays(-2), Psalm, "Hirte", "Anfang");
        var gone = a.AddDevotion(Today.AddDays(-1), John, "Gott", "weg damit");
        Copy("a", "b"); Copy("a", "base");
        var b = Vault("b");
        a.SetDevotionText(kept, "Anfang\nvom PC"); b.SetDevotionText(kept, "Anfang\nvom Handy");
        a.SetDevotionGone(gone, true);
        a.AddDevotion(Today, Psalm, "Hirte", "am PC"); b.AddDevotion(Today, John, "Gott", "am Handy");
        Sync(a, b);
        Assert.Equal(a.GetDevotions().Select(d => (d.Uid, d.Text)).Order(), b.GetDevotions().Select(d => (d.Uid, d.Text)).Order());
        Assert.Equal(3, a.GetDevotions().Count);
        Assert.DoesNotContain(a.GetDevotions(), d => d.Uid == gone);
        var both = a.GetDevotions().Single(d => d.Uid == kept).Text;
        Assert.Contains("vom PC", both); Assert.Contains("vom Handy", both);
    }

    static Devotion On(DateTime day) => new(0, day.ToString("d"), day, Psalm, "", "");

    [Fact]
    public void The_look_back_prefers_the_same_day_a_year_ago()
    {
        var year = On(Today.AddYears(-1).AddDays(2)); var older = On(Today.AddYears(-3)); var month = On(Today.AddMonths(-1)); var week = On(Today.AddDays(-7));
        Assert.Same(year, Devotions.LookBack([week, month, older, year], Today));
        Assert.Same(older, Devotions.LookBack([week, month, older], Today));
        Assert.Same(month, Devotions.LookBack([week, month], Today));
        Assert.Same(week, Devotions.LookBack([week, On(Today)], Today));
        Assert.Null(Devotions.LookBack([On(Today), On(Today.AddDays(-1))], Today));
        Assert.Null(Devotions.LookBack([], Today));
    }

    [Fact]
    public void Every_day_has_another_question_than_the_day_before() =>
        Assert.All(Enumerable.Range(0, 40), i => Assert.NotEqual(Devotions.QuestionOf(Today.AddDays(i)), Devotions.QuestionOf(Today.AddDays(i + 1))));
}
