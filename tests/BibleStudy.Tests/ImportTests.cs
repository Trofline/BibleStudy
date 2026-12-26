using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Tests;

public class ImportTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs_" + Guid.NewGuid().ToString("N"));
    public ImportTests() => Directory.CreateDirectory(_dir);

    const string CsvVerse = """
        <p class="vb-paragraph"><span class="bible-verse"><span class="btn-group btn-verse-button"><button type="button" class="btn" data-reference="1. Mo 1,{0}" data-url="u" data-player-start="0">{0}</button></span> <span class="bible-verse-text">Im<span class="cp-ref cp-hidden"></span> <a href="s" class="strong-link strong-H7225" data-position="H7225@1@1@1">Anfang<span class="strong-no cp-sup"> H7225</span></a> <a href="s" class="strong-link" data-position="H8064@1@1@1">Himmel<span class="strong-no"> <span class="fas"></span>H8064</span></a><sup class="footnote" data-footnote="Im Hebr. &quot;Himmel&quot; im Plural.">a</sup> und <small>die</small> Erde.</span></span></p>
        """;

    [Fact]
    public void CsvOfflineHtml_ReadsVersesStrongsAndFootnotes()
    {
        var path = Path.Combine(_dir, "csv.html");
        File.WriteAllText(path, "<html>" + string.Concat(Enumerable.Range(1, 1100).Select(i => string.Format(CsvVerse, (i % 30) + 1))) + "</html>");
        var bible = BibleImporters.ReadCsvOfflineHtml(path);
        var v = bible.Verses[0];
        Assert.Equal(("GEN", 1, 2), (v.Book, v.Chapter, v.Verse));
        Assert.Equal("Im Anfang Himmel und die Erde.", new Verse(v.Verse, v.Segments).Text.Replace("  ", " "));
        Assert.Equal(["H7225"], v.Segments.First(s => s.Text == "Anfang").Strongs);
        Assert.Equal(["H8064"], v.Segments.First(s => s.Text == "Himmel").Strongs);
        Assert.Contains(v.Segments, s => s.NoteId is not null);
        Assert.Contains("Himmel", bible.Footnotes[0].Note.Text);
    }

    [Theory]
    [InlineData("A. l. infolge der bisherigen G2193+G737 NA Gewöhnung NA an das NA Götzenbild.", "A. l. infolge der bisherigen Gewöhnung an das Götzenbild.")]
    [InlineData("O. Gesinnung G5427.", "O. Gesinnung.")]
    [InlineData("A. f. h. durch NA Sidon NA.", "A. f. h. durch Sidon.")]
    [InlineData("O. &ulcorner;mit ihnen&urcorner; zu Tisch lag.", "O. ⌜mit ihnen⌝ zu Tisch lag.")]
    [InlineData("W. und über das, was in den Weinbergen an Weinvorräten H214+H3196 war.", "W. und über das, was in den Weinbergen an Weinvorräten war.")]
    [InlineData("O. &quot;Liebe&quot; <i>agape</i>", "O. \"Liebe\" agape")]
    [InlineData("TR: und er sprach.", "TR: und er sprach.")]
    [InlineData("So nach NA; TR liest anders.", "So nach NA; TR liest anders.")]
    [InlineData("Im Hebr. \"Himmel\" im Plural.", "Im Hebr. \"Himmel\" im Plural.")]
    public void CsvNote_LosesStrongNumbersAndEditionMarkers(string raw, string clean) => Assert.Equal(clean, BibleImporters.CleanCsvNote(raw));

    [Theory]
    [InlineData("Or \"love\"; Gk. agape G26.", "Or \"love\"; Gk. agape.")]
    [InlineData("Some manuscripts add the verse. NA", "Some manuscripts add the verse. NA")]   // other translations: no edition markers taken out
    [InlineData("\\f + \\fr 1:1 \\ft In the beginning\\f*", "+ 1:1 In the beginning")]
    public void AnyNote_LosesMarkupLeftovers(string raw, string clean) => Assert.Equal(clean, TextLeftovers.CleanNote(raw, editionMarkers: false));

    [Fact]
    public void Find_NamesTheLeftovers()
    {
        Assert.Equal([TextLeftovers.Kind.Strong, TextLeftovers.Kind.EditionMarker], TextLeftovers.Find("A. l. infolge der bisherigen G2193+G737 NA Gewöhnung", true));
        Assert.Empty(TextLeftovers.Find("Im Hebr. \"Himmel\" im Plural.", true));
        Assert.Contains(TextLeftovers.Kind.HtmlTag, TextLeftovers.Find("ein <b>Wort</b>", false));
        // words in angle brackets are text (Translation for Translators, New Messianic Version), not tags
        Assert.Empty(TextLeftovers.Find("as numerous as particles of <dust/dirt>?", false));
        Assert.Equal("Amen. <Written to the Romans>", TextLeftovers.CleanNote("Amen. <Written to the Romans>", false));
    }

    [Fact]
    public void CsvOfflineHtml_NoteWithNumberSpansReadsAsText()
    {
        const string verse = """
            <p class="vb-paragraph"><span class="bible-verse"><span class="btn-group btn-verse-button"><button type="button" class="btn" data-reference="1. Kor 8,{0}" data-url="u" data-player-start="0">{0}</button></span> <span class="bible-verse-text">Aber nicht in allen<sup class="footnote" data-footnote="A. l. infolge der &lt;a class=&quot;strong-link&quot;&gt;bisherigen&lt;span class=&quot;strong-no&quot;&gt; G2193+G737&lt;/span&gt;&lt;/a&gt;&lt;span class=&quot;text-variant&quot;&gt;NA&lt;/span&gt; Gewöhnung">b</sup> ist die Erkenntnis.</span></span></p>
            """;
        var path = Path.Combine(_dir, "note.html");
        File.WriteAllText(path, "<html>" + string.Concat(Enumerable.Range(1, 1100).Select(i => string.Format(verse, (i % 30) + 1))) + "</html>");
        var bible = BibleImporters.ReadCsvOfflineHtml(path);
        Assert.Equal("A. l. infolge der bisherigen Gewöhnung", bible.Footnotes[0].Note.Text);
    }

    [Fact]
    public void CsvOfflineHtml_KeepsTheParagraphsAVerseGoesOnIn()
    {
        const string poem = """
            <p class="vb-paragraph"><span class="bible-verse"><span class="btn-group btn-verse-button"><button type="button" class="btn" data-reference="4. Mo 23,{0}" data-url="u" data-player-start="0">{0}</button></span> <span class="bible-verse-text vb-verse-text">Da hob er seinen Spruch an und sprach:</span></span></p> <p class="vb-paragraph"><span class="bible-par cp-none"></span><span class="bible-verse"><span class="bible-verse-text vb-verse-text">Aus Aram hat Balak mich hergeführt!</span></span></p>
            """;
        var path = Path.Combine(_dir, "poem.html");
        File.WriteAllText(path, "<html>" + string.Concat(Enumerable.Range(1, 1100).Select(i => string.Format(poem, (i % 30) + 1))) + "<div class=\"font-default bible-footnotes cp-none\"><ol><li>Eine Fußnote</li></ol></div><h1 class=\"page-title\">4. Mose 24</h1></html>");
        var bible = BibleImporters.ReadCsvOfflineHtml(path);
        var text = new Verse(bible.Verses[0].Verse, bible.Verses[0].Segments).Text;
        Assert.Equal("Da hob er seinen Spruch an und sprach: Aus Aram hat Balak mich hergeführt!", text);
        Assert.DoesNotContain(bible.Verses, v => new Verse(v.Verse, v.Segments).Text.Contains("Fußnote") || new Verse(v.Verse, v.Segments).Text.Contains("Mose 24"));
    }

    [Fact]
    public void LocalStore_RoundTripsSegmentsAndServesChapters()
    {
        var store = new LocalBibleStore(Path.Combine(_dir, "local.db"));
        var id = store.Save(new ParsedBible("Test Bibel", "TST", "de",
            [new("JHN", 1, 1, [new Segment("Im Anfang ", false, null), new Segment("Wort", false, ["G3056"]), new Segment("", false, null, 0)])],
            [("JHN", 1, new Footnote(0, 1, "Fußnote"))]));
        Assert.Equal("local:tst", id);
        var chapter = store.GetChapterAsync(id, "JHN", 1).Result;
        Assert.Equal(["G3056"], chapter.Verses[0].Segments[1].Strongs);
        Assert.Equal("Fußnote", chapter.Footnotes![0].Text);
        Assert.Equal("Johannes", store.GetBooksAsync(id).Result.Single().CommonName);
        Assert.Single(store.GetTranslationsAsync().Result);
        store.Remove(id);
        Assert.Empty(store.GetTranslationsAsync().Result);
    }

    [Fact]
    public void Esword_And_Zefania_AreRead()
    {
        var bblx = Path.Combine(_dir, "t.bblx");
        using (var con = new SqliteConnection($"Data Source={bblx}"))
        {
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "CREATE TABLE Details(Title TEXT, Abbreviation TEXT); INSERT INTO Details VALUES('Meine Bibel','MB'); CREATE TABLE Bible(Book INT, Chapter INT, Verse INT, Scripture TEXT); INSERT INTO Bible VALUES(43,3,16,'Denn so <RF>Hinweis<Rf>hat Gott &amp; die Welt <FI>innig <Fi>geliebt');";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
        var e = BibleImporters.ReadEsword(bblx, "de");
        Assert.Equal(("JHN", 3, 16), (e.Verses[0].Book, e.Verses[0].Chapter, e.Verses[0].Verse));
        Assert.Equal("Denn so hat Gott & die Welt innig geliebt", string.Concat(e.Verses[0].Segments.Select(s => s.Text)));
        Assert.Equal("Hinweis", Assert.Single(e.Footnotes).Note.Text);

        var xml = Path.Combine(_dir, "z.xml");
        File.WriteAllText(xml, "<XMLBIBLE biblename=\"Zef Bibel\"><BIBLEBOOK bnumber=\"1\"><CHAPTER cnumber=\"1\"><VERS vnumber=\"1\">Im Anfang <NOTE>x</NOTE>schuf Gott</VERS></CHAPTER></BIBLEBOOK></XMLBIBLE>");
        var z = BibleImporters.ReadZefania(xml, "de");
        Assert.Equal("Zef Bibel", z.Name);
        Assert.Equal("Im Anfang schuf Gott", string.Concat(z.Verses[0].Segments.Select(s => s.Text)));
        Assert.Equal("x", Assert.Single(z.Footnotes).Note.Text);
    }

    public void Dispose() { SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Number_and_edition_markers_after_a_word_are_not_part_of_the_text()
    {
        var html = "Asa<span class=\"strong-no cp-option\"> G760 <span class=\"text-variant\">TR</span></span> zeugte <b>Josaphat</b><span class=\"other\">!</span>";
        Assert.Equal("Asa zeugte <b>Josaphat</b><span class=\"other\">!</span>", BibleImporters.RemoveSpans(html, "strong-no", "text-variant"));
        Assert.Equal("kein span", BibleImporters.RemoveSpans("kein span", "strong-no"));
    }

    [Fact]
    public void Headings_of_an_imported_bible_are_stored_and_come_back_with_the_chapter()
    {
        var path = Path.Combine(Path.GetTempPath(), "bs_head_" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
                var store = new LocalBibleStore(path);
            {
                var id = store.Save(new ParsedBible("Mit Überschriften", "MÜ", "de",
                    [new ParsedVerse("GEN", 1, 1, [new Segment("Am Anfang")]), new ParsedVerse("GEN", 1, 2, [new Segment("Und die Erde")])], [],
                    [("GEN", 1, 1, "Die Schöpfung"), ("GEN", 1, 2, "Der Anfang der Erde")]));
                var chapter = store.GetChapterAsync(id, "GEN", 1).GetAwaiter().GetResult();
                Assert.Equal(["Die Schöpfung", "Der Anfang der Erde"], chapter.Headings!.Select(h => h.Text).ToArray());
                Assert.Equal([1, 2], chapter.Headings!.Select(h => h.BeforeVerse).ToArray());
                store.Remove(id);
                Assert.Null(store.GetChapterAsync(id, "GEN", 1).GetAwaiter().GetResult().Headings);
            }
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { File.Delete(path); } catch (IOException) { } }
    }
}
