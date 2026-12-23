using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

public sealed class VerseEditTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("bs-edits").FullName;
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(_dir, true); }

    VerseEditStore Store(string name = "a") => new(Path.Combine(_dir, name + ".db"));

    static readonly VerseRef At = new("JHN", 3, 16);
    static VerseChange Change(string text, string note = "", bool shown = true) => new(At, "Also hat Gott die Welt geliebt.", text, note, shown);

    static Chapter John() => new("x", "JHN", 3,
    [
        new(15, [new("Davor.")]),
        new(16, [new("Also", true, ["G3779"]), new(" hat ", true), new("Gott", true, ["G2316"]), new("", NoteId: 0), new(" die ", true), new("Welt", true, ["G2889"]), new(" geliebt.", true), new("", NoteId: 1)]),
    ], [new(0, 16, "alt"), new(1, 16, "Ende")]);

    [Fact]
    public void A_changed_verse_keeps_what_belongs_to_the_words_that_stayed()
    {
        var s = Store();
        Assert.True(s.Save("x", Change("Denn so sehr hat Gott diese Welt geliebt.", "weil")));
        var ch = s.Apply(John());
        var v = ch.Verses[1];
        Assert.Equal("Denn so sehr hat Gott diese Welt geliebt.", MarkLogic.RawText(v.Segments));
        Assert.Equal(["Gott", "Welt"], v.Segments.Where(x => x.Strongs is not null).Select(x => x.Text));
        Assert.True(v.Segments.Where(x => x.NoteId is null).All(x => x.WordsOfJesus));
        Assert.Equal([0, 1], v.Segments.Where(x => x.NoteId < 10).Select(x => x.NoteId!.Value));
        Assert.Equal("Gott", v.Segments[v.Segments.ToList().FindIndex(x => x.NoteId == 0) - 1].Text);
        Assert.Equal("weil", ch.Footnotes!.Single(n => n.NoteId == v.Segments[^1].NoteId).Text);
        Assert.Equal("Also hat Gott die Welt geliebt.", v.Change!.Original);
        Assert.Null(ch.Verses[0].Change);
    }

    [Fact]
    public void The_original_can_be_shown_again_and_the_change_is_not_lost()
    {
        var s = Store();
        s.Save("x", Change("Neu.", shown: false));
        var v = s.Apply(John()).Verses[1];
        Assert.Equal("Also hat Gott die Welt geliebt.", v.Text);
        Assert.Equal("Neu.", v.Change!.Text);
        Assert.Equal("Also hat Gott die Welt geliebt.", s.TextNow("x", At));
        s.Save("x", v.Change with { Shown = true });
        Assert.Equal("Neu.", s.Apply(John()).Verses[1].Text);
        Assert.Equal("Neu.", s.Apply("x", [new VerseText("JHN", 3, 16, "alt")])[0].Text);
        // the words of the original again: no change any more
        Assert.True(s.Save("x", Change("Also hat Gott die Welt geliebt.")));
        Assert.Empty(s.Of("x"));
        Assert.Null(s.Apply(John()).Verses[1].Change);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ganz andere Worte")]
    [InlineData("Welt Gott also")]
    [InlineData("  Gott, Gott (Gott)! ")]
    [InlineData("…")]
    public void The_new_words_are_always_complete(string text)
    {
        var segments = VerseEditStore.Reworded(John().Verses[1].Segments, text);
        Assert.Equal(text, MarkLogic.RawText(segments));
        if (text.Length > 0) Assert.Equal(2, segments.Count(s => s.NoteId is not null));
    }

    [Fact]
    public void Between_devices_the_later_change_wins_also_a_change_taken_back()
    {
        var a = Store("a"); var b = Store("b");
        a.Save("x", Change("Vom PC."));
        Assert.Equal([("x", At)], b.Merge(a.Export()));
        b.Save("x", Change("Vom Handy.")); a.Merge(b.Export());
        Assert.Equal("Vom Handy.", a.Get("x", At)!.Text);
        a.Remove("x", At); b.Merge(a.Export());
        Assert.Null(b.Get("x", At));
        Assert.Empty(b.Merge(a.Export()));
        Assert.Empty(b.Merge(new Dictionary<string, string> { ["x\t../a\t1\t1"] = "{}", ["x\tJHN\t3\t16"] = "kaputt" }));
    }

    [Fact]
    public void The_file_holds_the_original_and_the_change()
    {
        var bible = new ParsedBible("Test", "T", "de", [new("JHN", 3, 15, [new("Davor.")]), new("JHN", 3, 16, [new("Also hat Gott")])], [])
        { Changes = [new VerseChange(At, "Also hat Gott", "Denn so\\ hat Gott", "Grund\tzwei", true)] };
        var text = BibleTextFile.Write(bible);
        Assert.Contains("JHN 3:16\tAlso hat Gott\n#CHANGED\tJHN 3:16\t1\t", text);
        var read = BibleTextFile.Read(text.Split('\n'), "x", "de");
        Assert.Equal("Also hat Gott", new Verse(16, read.Verses[1].Segments).Text);
        Assert.Equal(bible.Changes, read.Changes!);
        Assert.Null(BibleTextFile.Read(BibleTextFile.Write(bible with { Changes = null }).Split('\n'), "x", "de").Changes);
    }

    [Fact]
    public void The_search_finds_the_new_words()
    {
        var store = new UserStore(Path.Combine(_dir, "i.db"));
        store.Index("x", [new VerseText("JHN", 3, 16, "Also hat Gott")]);
        store.UpdateVerse("x", At, "Denn so");
        Assert.Empty(store.Search("x", "Also"));
        Assert.Equal(At, store.Search("x", "Denn").Single().Ref);
    }
}
