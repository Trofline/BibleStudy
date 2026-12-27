using System.Text;
using BibleStudy.Core;
using BibleStudy.Core.Import;

namespace BibleStudy.Tests;

/// <summary>
/// A Bible file with a few odd lines in it (numbers too big for a number, digits of other scripts, stray markers) still imports: one bad line
/// must not make the whole Bible fail with a message nobody understands.
/// </summary>
public class ImporterRobustnessTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs-import-fuzz-" + Guid.NewGuid().ToString("N"));
    public ImporterRobustnessTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    static readonly string[] OddLines =
    [
        "Genesis 99999999999:1 zu groß", "Genesis 1:99999999999 zu groß", "1. Mose ٣:١ arabische Ziffern", "Gen ۱۲:۳ persische Ziffern", "Gen ３:１６ breite Ziffern",
        "\\c 99999999999", "\\v 99999999999 zu groß", "\\c ٣", "\\v ١ arabisch", "\\v", "\\c", "# 99999999999", "## ٣", "99999999999 Vers", "١ Vers",
        "Kapitel 99999999999", "Chapter ٣", "", "   ", "\t", ":", "1:", ":1", "Gen", "Gen 1", "Gen 1:", "Gen :1",
    ];

    string Write(string name, string text) { var p = Path.Combine(_dir, name); File.WriteAllText(p, text, new UTF8Encoding(false)); return p; }

    [Theory]
    [InlineData("bibel.txt", "1. Mose 1:1 Im Anfang schuf Gott Himmel und Erde.\n1. Mose 1:2 Und die Erde war wüst und leer.\n{0}\n1. Mose 1:3 Und Gott sprach: Es werde Licht!\n")]
    [InlineData("bibel.usfm", "\\id GEN\n\\c 1\n\\v 1 Im Anfang schuf Gott Himmel und Erde.\n{0}\n\\v 2 Und die Erde war wüst und leer.\n")]
    [InlineData("bibel.md", "# 1. Mose\n## 1\n1 Im Anfang schuf Gott Himmel und Erde.\n{0}\n2 Und die Erde war wüst und leer.\n")]
    [InlineData("bibel.csv", "Gen,1,1,Im Anfang schuf Gott Himmel und Erde.\n{0}\nGen,1,2,Und die Erde war wüst und leer.\n")]
    [InlineData("bibel.html", "<html><body><h1>1. Mose</h1><h2>Kapitel 1</h2><p><sup>1</sup> Im Anfang schuf Gott Himmel und Erde.</p><p>{0}</p><p><sup>2</sup> Und die Erde war wüst und leer.</p></body></html>")]
    public void An_odd_line_does_not_break_the_import(string name, string template)
    {
        var failed = new List<string>();
        foreach (var odd in OddLines)
        {
            var path = Write(name, template.Replace("{0}", odd));
            try { BibleImporters.Read(path, "de"); }
            catch (Exception ex) when (ex is FormatException or OverflowException or IndexOutOfRangeException or ArgumentOutOfRangeException or NullReferenceException or InvalidOperationException or KeyNotFoundException)
            {
                failed.Add($"{name} with \"{odd}\": {ex.GetType().Name} {ex.Message}");
            }
            catch (Exception) { /* a clear "no Bible text found" is fine for a file that is only odd */ }
        }
        Assert.True(failed.Count == 0, string.Join("\n", failed));
    }

    [Fact]
    public void A_Bible_in_Word_keeps_its_hyphens_and_reads_moved_and_boxed_text_once()
    {
        const string ns = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        static string Run(string inner) => $"<w:r>{inner}</w:r>";
        static string Text(string t) => $"<w:t xml:space=\"preserve\">{t}</w:t>";
        var body = new StringBuilder("<w:p><w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr>" + Run(Text("1. Mose 1")) + "</w:p>");
        for (var v = 1; v <= 12; v++)
            body.Append("<w:p>").Append(Run("<w:rPr><w:vertAlign w:val=\"superscript\"/></w:rPr>" + Text(v.ToString()))).Append(Run(Text("Vers Nord") + "<w:noBreakHyphen/>" + Text("Süd " + v)))
                .Append("<w:moveFrom>" + Run(Text(" ALT")) + "</w:moveFrom></w:p>");
        var path = Path.Combine(_dir, "bibel.docx");
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
        using (var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open())) w.Write($"<w:document xmlns:w=\"{ns}\"><w:body>{body}</w:body></w:document>");
        var verses = BibleImporters.Read(path, "de").Verses;
        Assert.Equal(12, verses.Count);
        Assert.Equal("Vers Nord-Süd 3", string.Concat(verses[2].Segments.Select(s => s.Text)));
    }

    [Fact]
    public void Broken_JSON_is_told_in_plain_words()
    {
        var ex = Assert.Throws<InvalidDataException>(() => BibleImporters.Read(Write("tief.json", new string('[', 5000)), "de"));
        Assert.DoesNotContain("LineNumber", ex.Message);
    }

    [Fact]
    public void A_Bible_written_with_Arabic_digits_imports_with_its_numbers()
    {
        static string Arabic(int n) => string.Concat(n.ToString().Select(c => (char)('٠' + (c - '0'))));
        var text = new StringBuilder("# 1. Mose\n");
        foreach (var chapter in new[] { 1, 12 })
        {
            text.Append("## ").Append(Arabic(chapter)).Append('\n');
            for (var v = 1; v <= 11; v++) text.Append(Arabic(v)).Append(" Vers ").Append(v).Append('\n');
        }
        var bible = BibleImporters.Read(Write("arabisch.md", text.ToString()), "ar");
        Assert.Contains(bible.Verses, v => v.Book == "GEN" && v.Chapter == 12 && v.Verse == 11);
        Assert.Equal(22, bible.Verses.Count);
    }

    [Fact]
    public void Numbers_of_any_script_are_read_and_too_big_ones_are_no_place()
    {
        Assert.Equal(16, BibleImporters.Num("16"));
        Assert.Equal(16, BibleImporters.Num("١٦"));
        Assert.Equal(12, BibleImporters.Num("۱۲"));
        Assert.Equal(3, BibleImporters.Num("３"));
        Assert.Equal(0, BibleImporters.Num("99999999999"));
    }

    [Fact]
    public void One_impossible_row_does_not_end_the_import_of_an_eSword_Bible()
    {
        var path = Path.Combine(_dir, "x.bblx");
        using (var con = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False"))
        {
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "CREATE TABLE Bible(Book, Chapter, Verse, Scripture TEXT); INSERT INTO Bible VALUES(1,1,1,'Am Anfang'),(1,99999999999,1,'x'),(NULL,1,1,'x'),(1,NULL,2,'x'),('1','1','2','Und die Erde');";
            cmd.ExecuteNonQuery();
        }
        Assert.Equal(2, BibleImporters.Read(path, "de").Verses.Count);
    }

    [Fact]
    public void An_EPUB_that_uses_an_id_twice_is_read()
    {
        var path = Path.Combine(_dir, "x.epub");
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
        {
            void Put(string name, string text) { using var w = new StreamWriter(zip.CreateEntry(name).Open()); w.Write(text); }
            Put("META-INF/container.xml", "<container><rootfiles><rootfile full-path=\"c.opf\"/></rootfiles></container>");
            Put("c.opf", "<package><manifest><item id=\"a\" href=\"b.xhtml\"/><item id=\"a\" href=\"b.xhtml\"/></manifest><spine><itemref idref=\"a\"/></spine></package>");
            Put("b.xhtml", "<html><body><p>1. Mose 1:1 Am Anfang</p></body></html>");
        }
        Assert.Single(BibleImporters.EpubHtml(path).Pages);
    }

    [Fact]
    public void Half_an_emoji_in_a_name_is_no_error()
    {
        Assert.Null(BibleStudy.Core.Models.DocumentLinks.BookId("Joh\ud83d x"));
        Assert.Equal(["liebe"], Synopsis.Words("\ud83d Liebe"));
    }
}
