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
    [InlineData("PSA", 51, 3, 21, "deu", 51, 1)]  // the Bibles name their language with three letters
    [InlineData("ISA", 9, 5, 20, "de", 9, 6)]     // "Denn uns ist ein Kind geboren": a book with a verse less
    [InlineData("ISA", 66, 1, 24, "de", 66, 1)]
    [InlineData("NUM", 17, 1, 28, "de", 16, 36)]  // a book with a verse more
    [InlineData("NUM", 30, 1, 17, "de", 29, 40)]
    [InlineData("1KI", 5, 1, 32, "de", 4, 21)]
    [InlineData("1KI", 22, 54, 54, "de", 22, 53)]
    [InlineData("1SA", 24, 1, 23, "de", 23, 29)]
    [InlineData("PSA", 22, 1, 6, "ru", 23, 1)]    // the Russian psalms are numbered as the Greek ones
    [InlineData("PSA", 50, 3, 21, "rus", 51, 1)]
    [InlineData("PSA", 9, 22, 39, "ru", 10, 1)]
    [InlineData("PSA", 147, 1, 9, "ru", 147, 12)]
    public void A_verse_finds_its_place_in_the_original(string book, int chapter, int verse, int verses, string language, int c, int v) =>
        Assert.Equal((c, v), VerseNumbering.ToOriginal(book, chapter, verse, verses, language));

    [Theory]
    [InlineData("PSA", 51, 3, 21, "deu", 51, 3)]  // counts the title as the Hebrew Bible does
    [InlineData("PSA", 51, 1, 19, "deu", 51, 3)]  // Luther 1912: without the title
    [InlineData("PSA", 51, 1, 19, "eng", 51, 3)]
    [InlineData("PSA", 23, 1, 6, "eng", 23, 1)]
    [InlineData("PSA", 22, 1, 6, "rus", 23, 1)]
    [InlineData("JOL", 2, 28, 32, "eng", 3, 1)]
    [InlineData("MAL", 4, 1, 6, "eng", 3, 19)]
    [InlineData("MAL", 3, 19, 24, "deu", 3, 19)]
    [InlineData("ISA", 9, 6, 21, "eng", 9, 5)]
    [InlineData("ISA", 64, 2, 12, "eng", 64, 1)]
    [InlineData("ISA", 66, 24, 24, "eng", 66, 24)]
    [InlineData("NUM", 36, 1, 13, "eng", 36, 1)]
    [InlineData("GEN", 1, 1, 31, "eng", 1, 1)]
    [InlineData("JHN", 3, 16, 36, "eng", 3, 16)]
    public void A_verse_finds_its_place_in_the_Hebrew_Bible(string book, int chapter, int verse, int verses, string language, int c, int v) =>
        Assert.Equal((c, v), VerseNumbering.ToHebrew(book, chapter, verse, verses, language));

    [Theory]
    [InlineData("deu", 21, 24, "PSA", 51, 1, 51, 3)]   // Elberfelder
    [InlineData("deu", 19, 18, "PSA", 51, 1, 51, 1)]   // Luther 1912
    [InlineData("rus", 11, 18, "PSA", 23, 1, 22, 1)]   // Synodal
    [InlineData("rus", 11, 18, "PSA", 10, 1, 9, 22)]
    [InlineData("rus", 11, 18, "HOS", 13, 16, 14, 1)]
    [InlineData("rus", 11, 18, "ISA", 40, 1, 40, 1)]
    [InlineData("deu", 21, 24, "ISA", 9, 6, 9, 5)]
    [InlineData("deu", 19, 18, "ISA", 9, 6, 9, 6)]
    [InlineData("fra", 21, 18, "ISA", 9, 6, 9, 5)]   // Louis Segond
    [InlineData("fra", 21, 18, "MAL", 4, 1, 4, 1)]
    [InlineData("deu", 21, 24, "JHN", 3, 16, 3, 16)]
    public void A_cross_reference_gets_the_numbers_of_the_open_Bible(string language, int psalm51, int malachi3, string book, int chapter, int verse, int c, int v) =>
        Assert.Equal((c, v), VerseNumbering.Counting.Of(psalm51, malachi3, language)!.FromEnglish(book, chapter, verse));

    [Theory]
    [InlineData("deu", 21, 24, "PSA", 51, 3, 51, 3)]
    [InlineData("deu", 19, 18, "PSA", 51, 3, 51, 1)]
    [InlineData("deu", 19, 18, "JOL", 3, 1, 2, 28)]
    [InlineData("rus", 11, 18, "PSA", 116, 10, 115, 1)]
    [InlineData("fra", 21, 18, "HOS", 2, 1, 2, 1)]
    public void A_word_of_the_grammar_data_gets_the_numbers_of_the_open_Bible(string language, int psalm51, int malachi3, string book, int chapter, int verse, int c, int v) =>
        Assert.Equal((c, v), VerseNumbering.Counting.Of(psalm51, malachi3, language)!.FromHebrew(book, chapter, verse));

    [Fact]
    public void The_Russian_Isaiah_joins_two_verses_in_chapter_3_and_counts_on_as_the_English_one() =>
        Assert.Equal((40, 1), VerseNumbering.ToOriginal("ISA", 40, 1, 31, "rus"));

    /// <summary>A Bible that counts as the Hebrew one: every verse of it comes back to its own place.</summary>
    [Fact]
    public void Every_verse_of_the_Hebrew_Bible_finds_its_place()
    {
        foreach (var book in BookData.UsfmIds.Take(39))
        {
            var counts = VerseNumbering.Counts("mt", book);
            for (var c = 1; c <= counts.Length; c++)
                for (var v = 1; v <= counts[c - 1]; v++)
                {
                    var place = VerseNumbering.ToHebrew(book, c, v, counts[c - 1], "de");
                    // the second half of a verse that is one in English stands with its first half
                    if (place != (c, v)) Assert.Contains($"{book} {c}:{v}", new[] { "1SA 21:1", "1KI 22:44", "1CH 12:5" });
                }
        }
    }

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
