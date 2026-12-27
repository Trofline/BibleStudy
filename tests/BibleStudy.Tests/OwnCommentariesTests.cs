using BibleStudy.Core.Import;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Tests;

public class OwnCommentariesTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs_cmt_" + Guid.NewGuid().ToString("N"));
    public OwnCommentariesTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch { } }

    const string Text = "# Mein Kommentar\n\nEine Vorrede, die zu keiner Stelle gehört.\n\n## Johannes 3\n\nEinleitung zum Kapitel.\n\n## Joh 3,16-18\n\nGott liebt die Welt.\nZweite Zeile.\n\n**Joh 3,19:**\nDas Licht ist gekommen.\n\n## Römer 8,28\n\nAlles dient zum Besten.\n";

    [Fact]
    public void A_heading_with_several_places_gives_its_text_to_each()
    {
        var c = OwnCommentaries.ReadText("## Röm 8,1\nA\n\n## 1. Joh 1,9; 2,1-2\nB\n\n## Offb 22,21\nC\n", "x");
        Assert.Equal(["ROM 8:1-1 A", "1JN 1:9-9 B", "1JN 2:1-2 B", "REV 22:21-21 C"], c.Entries.Select(e => $"{e.Book} {e.Chapter}:{e.From}-{e.To} {e.Text}"));
        // a heading with words in it is no place: it stays part of the text
        Assert.Single(OwnCommentaries.ReadText("## Röm 8,1\nA\n## Vergleich mit Joh 3,16 und Joh 5,24\nB\n", "x").Entries);
    }

    [Fact]
    public void Markdown_references_start_entries_and_a_chapter_heading_is_the_introduction()
    {
        var c = OwnCommentaries.ReadText(Text, "Datei");
        Assert.Equal("Mein Kommentar", c.Name);
        Assert.Equal(
            [("JHN", 3, 0, 0), ("JHN", 3, 16, 18), ("JHN", 3, 19, 19), ("ROM", 8, 28, 28)],
            c.Entries.Select(e => (e.Book, e.Chapter, e.From, e.To)).ToArray());
        Assert.Equal("Gott liebt die Welt.\nZweite Zeile.", c.Entries[1].Text);
        Assert.Equal("Das Licht ist gekommen.", c.Entries[2].Text);
    }

    [Fact]
    public void A_file_without_any_reference_is_refused_with_a_reason()
    {
        var path = Path.Combine(_dir, "leer.md");
        File.WriteAllText(path, "Nur Text ohne Bibelstelle.");
        Assert.Throws<InvalidDataException>(() => OwnCommentaries.Read(path));
    }

    [Fact]
    public void An_esword_module_is_read_with_its_title_and_verse_ranges()
    {
        var path = Path.Combine(_dir, "Mein.cmtx");
        using (var con = new SqliteConnection($"Data Source={path}"))
        {
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "CREATE TABLE Details(Title TEXT, Abbreviation TEXT); INSERT INTO Details VALUES('Mein Auslegung','MA');"
                + "CREATE TABLE Commentary(Book INT, ChapterBegin INT, VerseBegin INT, ChapterEnd INT, VerseEnd INT, Comments TEXT);"
                + "INSERT INTO Commentary VALUES(43,3,16,3,18,'Gott liebt die <b>Welt</b>.');"
                + "INSERT INTO Commentary VALUES(43,3,0,3,0,'Zum ganzen Kapitel.');";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
        var c = OwnCommentaries.Read(path);
        Assert.Equal("Mein Auslegung", c.Name);
        Assert.Contains(c.Entries, e => e is { Book: "JHN", Chapter: 3, From: 16, To: 18 } && e.Text == "Gott liebt die Welt.");
        Assert.Contains(c.Entries, e => e is { Book: "JHN", Chapter: 3, From: 0 } && e.Text == "Zum ganzen Kapitel.");
    }

    [Fact]
    public void The_store_gives_back_a_chapter_with_ranges_replaces_a_commentary_of_the_same_name_and_removes_it()
    {
        var store = new LocalCommentaryStore(Path.Combine(_dir, "c.db"));
        var id = store.Save(OwnCommentaries.ReadText(Text, "x"), "Mein.md");
        Assert.Equal("own:mein-kommentar", id);
        Assert.Equal(["Mein Kommentar"], store.List().Select(i => i.Name).ToArray());
        var chapter = store.GetChapter(id, "JHN", 3)!;
        Assert.Equal("Einleitung zum Kapitel.", chapter.Introduction);
        Assert.Equal([(16, 18), (19, 19)], chapter.Ranges!.ToArray());
        Assert.Equal([16, 19], chapter.Notes.Select(n => n.Verse).ToArray());
        Assert.Null(store.GetChapter(id, "GEN", 1));
        Assert.Equal(4, store.All(id).Count);

        store.Save(new ParsedCommentary("Mein Kommentar", [new CommentaryEntry("GEN", 1, 1, 1, "Neu")]));
        Assert.Single(store.List());
        Assert.Null(store.GetChapter(id, "JHN", 3));
        Assert.Equal("Neu", store.GetChapter(id, "GEN", 1)!.Notes[0].Text);

        store.Remove(id);
        Assert.Empty(store.List());
        Assert.Empty(store.All(id));
    }

    /// <summary>A small e-book like a printed commentary: book and chapter headings, notes numbered by verse (made-up text).</summary>
    string MakeEpub(params string[] pages)
    {
        var path = Path.Combine(_dir, "Notes.epub");
        using var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
        void Put(string name, string text) { using var w = new StreamWriter(zip.CreateEntry(name).Open()); w.Write(text); }
        Put("mimetype", "application/epub+zip");
        Put("META-INF/container.xml", "<?xml version=\"1.0\"?><container xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\"><rootfiles><rootfile full-path=\"OEBPS/content.opf\"/></rootfiles></container>");
        var items = string.Concat(pages.Select((_, i) => $"<item id=\"p{i}\" href=\"p{i}.xhtml\" media-type=\"application/xhtml+xml\"/>"));
        var spine = string.Concat(pages.Select((_, i) => $"<itemref idref=\"p{i}\"/>"));
        Put("OEBPS/content.opf", $"<?xml version=\"1.0\"?><package xmlns=\"http://www.idpf.org/2007/opf\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><metadata><dc:title>Sample Notes</dc:title></metadata><manifest>{items}</manifest><spine>{spine}</spine></package>");
        for (var i = 0; i < pages.Length; i++) Put($"OEBPS/p{i}.xhtml", $"<html xmlns=\"http://www.w3.org/1999/xhtml\"><body>{pages[i]}</body></html>");
        return path;
    }

    [Fact]
    public void An_epub_with_notes_numbered_by_verse_is_read_in_reading_order()
    {
        var path = MakeEpub(
            "<h1>Comments</h1><p>A preface that belongs to no verse.</p><h2>Genesis</h2><h3>Chapter 1</h3><p>About the chapter as a whole.</p>"
            + "<p>1-3 (Heb. 11:3). <b>The Beginning.</b>—A first note.</p><p>It goes on here. {X 1.1}</p>"
            + "<p><b>26, 27.</b> A note on two verses.</p><p>Three points:</p><p>1. one</p><p>2. two</p>",
            "<p>Chapter 2</p><p>4. A note in the next chapter.</p><h2>Exodus</h2><h3>Chapter 3</h3><p>14. I am.</p>");
        var c = OwnCommentaries.Read(path);
        Assert.Equal("Sample Notes", c.Name);
        Assert.Equal(
            [("GEN", 1, 0, 0), ("GEN", 1, 1, 3), ("GEN", 1, 26, 27), ("GEN", 2, 4, 4), ("EXO", 3, 14, 14)],
            c.Entries.Select(e => (e.Book, e.Chapter, e.From, e.To)).ToArray());
        Assert.Equal("1-3 (Heb. 11:3). The Beginning.—A first note.\nIt goes on here. {X 1.1}", c.Entries[1].Text);
        // the numbered list inside the note on 26–27 goes back behind verse 26: it stays text
        Assert.Equal("26, 27. A note on two verses.\nThree points:\n1. one\n2. two", c.Entries[2].Text);
    }

    [Fact]
    public void Plain_numbered_lines_in_markdown_stay_text()
    {
        var c = OwnCommentaries.ReadText("## Johannes 3\n\n16. kein Vers, nur eine Liste\n", "x");
        Assert.Equal([("JHN", 3, 0, 0)], c.Entries.Select(e => (e.Book, e.Chapter, e.From, e.To)).ToArray());
    }

    [Fact]
    public void The_volumes_of_one_work_are_one_series()
    {
        Assert.Equal("sda bible commentary (egw)", LocalCommentaryStore.Series("SDA Bible Commentary, vol. 1 (EGW)"));
        Assert.Equal(LocalCommentaryStore.Series("SDA Bible Commentary, vol. 7A (EGW)"), LocalCommentaryStore.Series("SDA Bible Commentary, vol. 5 (EGW)"));
        Assert.Equal("calvin", LocalCommentaryStore.Series("Calvin"));
    }

    [Fact]
    public void The_volume_that_has_the_book_comes_instead_of_the_chosen_one()
    {
        var store = new LocalCommentaryStore(Path.Combine(_dir, "v.db"));
        var one = store.Save(new ParsedCommentary("Werk, vol. 1", [new CommentaryEntry("EXO", 1, 8, 8, "acht")]));
        var five = store.Save(new ParsedCommentary("Werk, vol. 5", [new CommentaryEntry("MAT", 5, 3, 3, "drei")]));
        var other = store.Save(new ParsedCommentary("Anderer", [new CommentaryEntry("MAT", 5, 3, 3, "x")]));
        var all = store.List();
        var first = all.Single(c => c.Id == one);
        Assert.Equal(five, store.VolumeFor(first, all, "MAT").Id);
        Assert.Equal(one, store.VolumeFor(first, all, "EXO").Id);
        Assert.Equal(one, store.VolumeFor(first, all, "REV").Id);   // no volume has it: the chosen one stays
        Assert.Equal(other, store.VolumeFor(all.Single(c => c.Id == other), all, "EXO").Id);   // another work is no volume of it
    }
}
