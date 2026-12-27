using System.IO.Compression;
using System.Text;
using BibleStudy.Core.Import;
using BibleStudy.Core.Materials;
using BibleStudy.Core.Storage;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Tests;

/// <summary>What went wrong when files of other programs were read (whole-program check in December 2026).</summary>
public class ImportFixesTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs_" + Guid.NewGuid().ToString("N"));

    public ImportFixesTests() { Directory.CreateDirectory(_dir); Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); }
    public void Dispose() { SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    string Text(string name, string content, Encoding? encoding = null) { var p = Path.Combine(_dir, name); File.WriteAllBytes(p, (encoding ?? new UTF8Encoding(false)).GetBytes(content)); return p; }

    string Zip(string name, params (string Entry, string Content)[] entries)
    {
        var path = Path.Combine(_dir, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entry, content) in entries) { using var w = new StreamWriter(zip.CreateEntry(entry).Open()); w.Write(content); }
        return path;
    }

    static string Verse(ParsedBible b, int verse, int chapter = 1) => string.Concat(b.Verses.Single(v => v.Chapter == chapter && v.Verse == verse).Segments.Select(s => s.Text));
    static IEnumerable<int> Others => Enumerable.Range(3, 10);

    // ---- RTF ----------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(@"{\rtf1\ansi\ansicpg1252 K\u246\'f6nig}", "König")]                                    // LibreOffice, Word: the stand-in for old programs is no letter
    [InlineData(@"{\rtf1\uc1 \u1055?\u1072?}", "Па")]
    [InlineData(@"{\rtf1\uc0 K\u246 nig}", "König")]
    [InlineData(@"{\rtf1 God\rquote s \ldblquote Word\rdblquote \emdash yes}", "God’s “Word”—yes")]
    [InlineData(@"{\rtf1\ansicpg1251 \'c1\'ee\'e3}", "Бог")]
    [InlineData(@"{\rtf1\ansicpg1252{\fonttbl{\f0\fcharset0 Arial;}{\f1\fcharset204 Arial;}}\f0 K\'f6nig \f1 \'c1\'ee\'e3}", "König Бог")]
    [InlineData(@"{\rtf1 zwei\~Worte{\v versteckt} hier}", "zwei Worte hier")]
    [InlineData("{\\rtf1 Eins\\\nZwei}", "Eins\nZwei")]                                                 // TextEdit on the Mac
    [InlineData(@"{\rtf1 {\headerr Kopf}{\*\bkmkstart x}Text\par}", "Text\n")]
    public void Rtf_is_read_as_the_program_that_wrote_it_shows_it(string rtf, string expected)
    {
        Assert.Equal(expected, EswordNotes.RtfToText(rtf));
        Assert.Equal(expected.Split('\n', StringSplitOptions.RemoveEmptyEntries), BibleImporters.RtfToLines(rtf));
    }

    [Fact]
    public void Rtf_verse_numbers_stay_marked() =>
        Assert.Equal(["<sup>12</sup> Und Gott <sup>13</sup> sah"], BibleImporters.RtfToLines(@"{\rtf1 {\super 12}Und Gott \super 13\nosupersub sah\par}"));

    // ---- Bible files --------------------------------------------------------------------------------------------------------

    [Fact]
    public void Module_keeps_added_words_and_umlauts_and_drops_notes()
    {
        var path = Path.Combine(_dir, "m.bblx");
        using (var con = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE Bible(Book INT, Chapter INT, Verse INT, Scripture TEXT);
                INSERT INTO Bible VALUES(1,1,1,'and darkness <FI>was<Fi> upon the face<RF q=a>a note<Rf> of the deep');
                INSERT INTO Bible VALUES(1,1,2,'Der K\''f6nig {\cf6 Dav}id sprach\par');
                """;
            cmd.ExecuteNonQuery();
        }
        var b = BibleImporters.Read(path, "de");
        Assert.Equal("and darkness was upon the face of the deep", Verse(b, 1));
        Assert.Equal("Der König David sprach", Verse(b, 2));
    }

    [Fact]
    public void Usx_puts_no_space_before_a_comma()
    {
        var more = string.Concat(Others.Select(v => $"<verse number=\"{v}\"/>Vers {v} <verse eid=\"x\"/>"));
        var b = BibleImporters.Read(Text("a.usx", "<usx><book code=\"GEN\" style=\"id\"/><chapter number=\"1\"/><para style=\"p\"><verse number=\"1\"/>Im <char style=\"w\">Anfang</char>, da<note>n</note>"
            + " war</para><para style=\"q1\">Gott<figure style=\"fig\">Ein Bild</figure>.</para><para style=\"p\"><verse number=\"2\"/><char style=\"vp\">2b</char>Und" + more + "</para></usx>"), "de");
        Assert.Equal("Im Anfang, da war Gott.", Verse(b, 1));
        Assert.Equal("Und", Verse(b, 2));
    }

    [Fact]
    public void Usfm_verses_may_begin_in_the_middle_of_a_line()
    {
        var b = BibleImporters.Read(Text("a.usfm", "\\id GEN\n\\c 1\n\\p \\v 1 Im Anfang\\fig Bild|x.jpg\\fig* war~Gott. \\v 2 Und die Erde\n" + string.Join("\n", Others.Select(v => $"\\v {v} Vers"))), "de");
        Assert.Equal("Im Anfang war Gott.", Verse(b, 1));
        Assert.Equal("Und die Erde", Verse(b, 2));
        Assert.Equal(12, b.Verses.Count);
    }

    [Fact]
    public void Osis_lines_of_a_poem_stay_apart()
    {
        var more = string.Concat(Others.Select(v => $"<verse osisID=\"Ps.1.{v}\">Vers</verse>"));
        var b = BibleImporters.Read(Text("a.osis", $"<osis><osisText><verse osisID=\"Ps.1.1\"><l>Selig der <w>Mann</w>,</l><l>der nicht</l></verse><verse osisID=\"Ps.1.2\">Und<lb/>doch</verse>{more}</osisText></osis>"), "de");
        Assert.Equal("Selig der Mann, der nicht", Verse(b, 1));
        Assert.Equal("Und doch", Verse(b, 2));
    }

    [Fact]
    public void Csv_text_may_hold_commas_and_quotation_marks()
    {
        var b = BibleImporters.Read(Text("a.csv", "GEN,1,1,Im Anfang, da, ja da, schuf, Gott\nGEN,1,2,\"Und, siehe \"\"sehr\"\" gut\"\n" + string.Join("\n", Others.Select(v => $"GEN,1,{v},\"Nein\" sprach er"))), "de");
        Assert.Equal("Im Anfang, da, ja da, schuf, Gott", Verse(b, 1));
        Assert.Equal("Und, siehe \"sehr\" gut", Verse(b, 2));
        Assert.Equal("\"Nein\" sprach er", Verse(b, 3));
        // semicolons between the fields, many commas in the text
        b = BibleImporters.Read(Text("b.csv", string.Join("\n", Enumerable.Range(1, 12).Select(v => $"1;1;{v};a, b, c, d, e, f, g"))), "de");
        Assert.Equal("a, b, c, d, e, f, g", Verse(b, 5));
    }

    [Fact]
    public void Text_of_old_windows_programs_keeps_its_umlauts()
    {
        var western = Encoding.GetEncoding(1252);
        var b = BibleImporters.Read(Text("a.txt", string.Join("\n", Enumerable.Range(1, 12).Select(v => $"1. Mose 1:{v} Söhne und Töchter")), western), "de");
        Assert.Equal("Söhne und Töchter", Verse(b, 1));
        Assert.Equal("Größe", MaterialReader.Read(Text("b.txt", "Größe", western)).Blocks.Single().Text);
        Assert.Equal("<meta charset=windows-1251>Бог", MaterialReader.TextOf(Text("c.html", "<meta charset=windows-1251>Бог", Encoding.GetEncoding(1251))));
    }

    [Fact]
    public void Json_with_a_list_of_verses_or_books_counted_from_zero()
    {
        var verses = string.Join(",", Enumerable.Range(1, 12).Select(v => $"{{\"book_name\":\"Exodus\",\"book\":2,\"chapter\":1,\"verse\":{v},\"text\":\"T{v}\"}}"));
        Assert.Equal("EXO", BibleImporters.Read(Text("a.json", $"{{\"metadata\":{{}},\"verses\":[{verses}]}}"), "en").Verses[0].Book);
        var list = string.Join(",", Enumerable.Range(1, 12).Select(v => $"\"T{v}\""));
        Assert.Equal("EXO", BibleImporters.Read(Text("b.json", $"[{{\"id\":1,\"name\":\"Exodus\",\"chapters\":[[{list}]]}}]"), "en").Verses[0].Book);
    }

    // ---- materials ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void Web_page_with_boxes_in_boxes_keeps_all_its_text() =>
        Assert.Equal(["a", "b", "c"], MaterialReader.Read(Text("a.html", "<div><p>a</p>b</div><p>c</p>")).Blocks.Select(b => b.Text));

    [Fact]
    public void A_footnote_of_an_odt_stands_in_the_text_once()
    {
        const string note = "<text:note><text:note-citation>1</text:note-citation><text:note-body><text:p>Erster Absatz</text:p><text:p>Zweiter</text:p></text:note-body></text:note>";
        const string content = "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\">"
            + "<office:body><office:text><text:p>Vorher" + note + " nachher</text:p><table:table><table:table-row><table:table-cell><text:p>Zelle" + note + "</text:p></table:table-cell></table:table-row></table:table></office:text></office:body></office:document-content>";
        var blocks = MaterialReader.Read(Zip("note.odt", ("content.xml", content))).Blocks.Select(b => b.Text.Trim()).ToList();
        Assert.Equal(["Vorher (Erster Absatz Zweiter) nachher", "Zelle (Erster Absatz Zweiter)"], blocks);
    }

    [Fact]
    public void OpenDocument_without_deleted_text_and_comments()
    {
        const string content = """
            <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0" xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"><office:body><office:text><text:tracked-changes><text:changed-region><text:deletion><text:p>Gelöscht</text:p></text:deletion></text:changed-region></text:tracked-changes><text:p>Eins<text:tab/>zwei<office:annotation><text:p>Kommentar</text:p></office:annotation> drei</text:p></office:text></office:body></office:document-content>
            """;
        var text = string.Join("\n", MaterialReader.Read(Zip("a.odt", ("content.xml", content))).Blocks.Select(b => b.Text));
        Assert.DoesNotContain("Gelöscht", text);
        Assert.DoesNotContain("Kommentar", text);
        Assert.Contains("zwei", text);
        Assert.DoesNotContain("Einszwei", text);
    }

    [Fact]
    public void Word_text_box_stands_there_once()
    {
        const string box = "<w:txbxContent><w:p><w:r><w:t>Kasten</w:t></w:r></w:p></w:txbxContent>";
        var xml = "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><w:body><w:p><w:r><w:t>Text</w:t></w:r><w:r>"
            + $"<mc:AlternateContent><mc:Choice Requires=\"wps\">{box}</mc:Choice><mc:Fallback>{box}</mc:Fallback></mc:AlternateContent></w:r></w:p></w:body></w:document>";
        var text = string.Join("\n", MaterialReader.Read(Zip("a.docx", ("word/document.xml", xml))).Blocks.Select(b => b.Text));
        Assert.Equal(2, text.Split("Kasten").Length);
    }

    [Fact]
    public void Slides_come_in_the_order_of_the_talk()
    {
        static string Slide(string t) => $"<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><p:cSld><p:spTree><p:sp><p:txBody><a:p><a:r><a:t>{t}</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld></p:sld>";
        var path = Zip("a.pptx",
            ("ppt/presentation.xml", "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><p:sldIdLst><p:sldId id=\"256\" r:id=\"rId2\"/><p:sldId id=\"257\" r:id=\"rId1\"/></p:sldIdLst></p:presentation>"),
            ("ppt/_rels/presentation.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Target=\"slides/slide1.xml\"/><Relationship Id=\"rId2\" Target=\"slides/slide2.xml\"/></Relationships>"),
            ("ppt/slides/slide1.xml", Slide("Schluss")), ("ppt/slides/slide2.xml", Slide("Anfang")));
        var text = string.Join("\n", MaterialReader.Read(path).Blocks.Select(b => b.Text));
        Assert.True(text.IndexOf("Anfang", StringComparison.Ordinal) < text.IndexOf("Schluss", StringComparison.Ordinal), text);
    }

    [Fact]
    public void Material_that_word_has_open_is_read()
    {
        var path = Text("offen.txt", "Hallo");
        using var open = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        Assert.Equal("Hallo", MaterialReader.Read(path).Blocks.Single().Text);
        Assert.True(MaterialReader.Read(Path.Combine(_dir, "fehlt.txt")).Unread);
    }

    [Fact]
    public void Markdown_sums_are_no_italics() =>
        Assert.Equal("2 * 3 * 4", MaterialReader.Read(Text("a.md", "2 * 3 * 4")).Blocks.Single().Text);

    [Fact]
    public void Search_for_a_name_with_a_hyphen() => Assert.DoesNotContain("NOT", UserStore.BuildFtsQuery("Beth-El")!);

    [Theory]
    [InlineData("fr", 0)]   // French writes a blank before the question mark
    [InlineData("de", 1)]
    public void A_blank_before_a_question_mark_is_right_in_French(string language, int faults)
    {
        var verse = new ParsedVerse("JHN", 1, 1, [new BibleStudy.Core.Models.Segment("Qui es tu ? dit il.")]);
        var check = ImportCheck.Analyze(new ParsedBible("x", "x", language, [verse], []));
        Assert.Equal(faults, check.Findings.Count(f => f.Kind == "space-before-punctuation"));
    }
}
