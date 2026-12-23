using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;
using BibleStudy.Core.Storage;
using BibleStudy.Core.Sync;

namespace BibleStudy.Tests;

/// <summary>"Meine Übersetzung": the own verses, their way between the devices, and which verse of the original stands for a verse.</summary>
public sealed class OwnTranslationTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("bs_own_").FullName;
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }
    OwnTranslationStore New(string name = "a") => new(Path.Combine(_dir, name + ".db"));
    static VerseRef John(int v) => new("JHN", 3, v);

    [Fact]
    public async Task A_verse_is_read_like_a_verse_of_any_Bible()
    {
        var own = New();
        Assert.Empty(await own.GetTranslationsAsync());
        Assert.True(own.Save(John(16), "  Denn so hat Gott\ndie Welt geliebt ", "agapao: lieben", true, ["G3779", "G25"]));
        Assert.False(own.Save(John(16), "Denn so hat Gott die Welt geliebt", "agapao: lieben", true));
        Assert.Single(await own.GetTranslationsAsync());
        var ch = await own.GetChapterAsync(OwnTranslationStore.Id, "JHN", 3);
        Assert.Equal("Denn so hat Gott die Welt geliebt", Assert.Single(ch.Verses).Text);
        Assert.Equal(16, Assert.Single(ch.Footnotes!).Verse);
        Assert.Equal(66, (await own.GetBooksAsync(OwnTranslationStore.Id)).Count);
        Assert.Equal(1, own.GetProgress()[("JHN", 3)]);
        Assert.Equal(John(16), Assert.Single(own.WithWord("G25", John(1))).Ref);
        Assert.Empty(own.WithWord("G2", John(1)));
        Assert.Empty(own.WithWord("G25", John(16)));
        Assert.True(own.Save(John(16), "", "", true));
        Assert.True(own.IsEmpty);
        Assert.Empty(own.GetVerses("JHN", 3));
    }

    [Fact]
    public void Saved_as_a_file_it_can_be_read_in_again()
    {
        var own = New();
        own.Head = () => ("Elberfelder von mir", "de");
        own.Save(John(17), "Zwei", "", false); own.Save(John(16), "Eins", "warum", true); own.Save(new("GEN", 1, 1), "Am Anfang", "", true);
        var back = BibleTextFile.Read(BibleTextFile.Write(own.ToBible()).Split('\n'), "x", "en");
        Assert.Equal("Elberfelder von mir", back.Name);
        Assert.Equal([("GEN", 1), ("JHN", 16), ("JHN", 17)], back.Verses.Select(v => (v.Book, v.Verse)));
        Assert.Equal("warum", Assert.Single(back.Footnotes).Note.Text);
    }

    [Fact]
    public void Between_devices_the_newer_verse_wins_and_nothing_else_is_touched()
    {
        OwnTranslationStore a = New("a"), b = New("b");
        a.Save(John(1), "von a", "", false); a.Save(John(2), "alt", "", false);
        // a device that starts empty takes everything and deletes nothing
        Assert.Equal(2, b.Merge(a.Export())); Assert.Equal(0, a.Merge(b.Export()));
        b.Save(John(2), "neu von b", "", true); b.Save(John(3), "nur b", "", false); a.Save(John(1), "", "", false);
        a.Merge(b.Export()); b.Merge(a.Export());
        Assert.Equal(a.Export(), b.Export());
        Assert.False(a.GetVerses("JHN", 3).ContainsKey(1));   // deleted on one side stays deleted on both
        Assert.Equal("neu von b", a.GetVerses("JHN", 3)[2].Text);
        // deleted and written again
        b.Save(John(1), "wieder da", "", false); a.Merge(b.Export());
        Assert.Equal("wieder da", a.GetVerses("JHN", 3)[1].Text);
    }

    [Fact]
    public void Both_devices_end_the_same_when_two_changes_have_the_same_time()
    {
        OwnTranslationStore a = New("a"), b = New("b");
        a.Merge(new Dictionary<string, string> { ["JHN 3 1"] = """{"T":"eins","N":"","D":false,"S":"","C":5}""" });
        b.Merge(new Dictionary<string, string> { ["JHN 3 1"] = """{"T":"zwei","N":"","D":false,"S":"","C":5}""" });
        var (ea, eb) = (a.Export(), b.Export());
        a.Merge(eb); b.Merge(ea);
        Assert.Equal(a.Export(), b.Export());
    }

    [Fact]
    public void Broken_lines_of_another_device_are_left_out()
    {
        var a = New();
        Assert.Equal(0, a.Merge(new Dictionary<string, string> { ["XXX 1 1"] = """{"T":"x","N":"","D":false,"S":"","C":5}""", ["JHN 3 1"] = "kaputt", ["JHN 3 2"] = "{}", ["JHN 3 3"] = "null", ["JHN 999 1"] = """{"T":"x","N":"","D":false,"S":"","C":5}""", [""] = "" }));
        Assert.True(a.IsEmpty);
    }

    [Fact]
    public void The_verses_travel_inside_a_vault_copy()
    {
        var a = New("a"); var b = New("b");
        a.Save(John(16), "Denn so", "", true, ["G3779"]);
        var vault = Path.Combine(_dir, "vault.db");
        AppData.WriteInto(vault, new Dictionary<string, Dictionary<string, string>> { ["translation"] = a.Export() });
        Assert.Equal(1, b.Merge(AppData.ReadFrom(vault)!["translation"]));
        Assert.Equal("Denn so", b.GetVerses("JHN", 3)[16].Text);
    }

    [Theory]
    [InlineData("PSA", 3, 1, 9, "de", 3, 1)]      // the title is verse 1 in a German Bible, and part of verse 1 in the original's count
    [InlineData("PSA", 3, 2, 9, "de", 3, 1)]
    [InlineData("PSA", 3, 9, 9, "de", 3, 8)]
    [InlineData("PSA", 51, 3, 21, "de", 51, 1)]   // a title of two verses
    [InlineData("PSA", 1, 2, 6, "de", 1, 2)]
    [InlineData("GEN", 32, 1, 33, "de", 31, 55)]  // the chapter begins a verse earlier
    [InlineData("GEN", 32, 33, 33, "de", 32, 32)]
    [InlineData("JOL", 3, 1, 5, "de", 2, 28)]     // a chapter more
    [InlineData("JOL", 4, 1, 21, "de", 3, 1)]
    [InlineData("MAL", 3, 19, 24, "de", 4, 1)]
    [InlineData("GEN", 32, 1, 32, "de", 32, 1)]   // a German Bible that counts as the English ones
    [InlineData("GEN", 1, 1, 31, "de", 1, 1)]
    [InlineData("PSA", 3, 2, 8, "en", 3, 2)]
    [InlineData("JHN", 3, 16, 36, "de", 3, 16)]
    [InlineData("GEN", 99, 1, 3, "de", 99, 1)]
    public void A_verse_finds_its_place_in_the_original(string book, int chapter, int verse, int verses, string language, int c, int v) =>
        Assert.Equal((c, v), VerseNumbering.ToOriginal(book, chapter, verse, verses, language));

    [Fact]
    public void Every_book_has_its_verse_counts()
    {
        Assert.All(BookData.UsfmIds, id => Assert.NotEmpty(VerseNumbering.Counts("kjv", id)));
        Assert.Equal((50, 150, 22, 21), (VerseNumbering.Counts("kjv", "GEN").Length, VerseNumbering.Counts("kjv", "PSA").Length, VerseNumbering.Counts("kjv", "REV").Length, VerseNumbering.Counts("kjv", "JHN").Length));
    }

    [Fact]
    public void A_tagged_Bible_says_how_it_translates_each_word()
    {
        static InterlinearWord W(string s) => new(1, "greek", "x", "", "", "", s, "");
        var verse = new Verse(16, [new("Also", Strongs: ["G3779"]), new(" hat ", Strongs: null), new("Gott,", Strongs: ["G2316"]), new(" Gott", Strongs: ["G02316"]), new("", NoteId: 1)]);
        Assert.Equal(["Gott", "Also", "Gott", "", ""], WordRenderings.Match([W("G2316"), W("G3779"), W("G2316"), W("G2316"), W("")], verse));
        // "Juda's": only the "s" carries the number
        Assert.Equal(["Juda's"], WordRenderings.Match([W("H3063")], new Verse(1, [new("wann ich das Gefängnis Juda'"), new("s", Strongs: ["H3063"])])));
    }
}
