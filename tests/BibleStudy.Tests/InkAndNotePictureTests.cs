using BibleStudy.Core.Ink;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

public class InkAndNotePictureTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("bs_ink").FullName;
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(_dir, true); }
    VaultStore Vault(string name) => new(Path.Combine(_dir, name + ".db"), name);

    // the smallest PNG: one pixel
    static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    static readonly VerseRef John = new("JHN", 3, 16);

    static InkDrawing Drawing() => new(400, 300, true,
    [
        new(0xFF1B2A41, 3, false, [new(10, 10, 0.5f), new(60, 40, 1), new(120, 10, 0)]),
        new(0x66F5D90A, 18, true, [new(20, 100, 0.5f), new(200, 100, 0.5f)]),
    ]);

    [Fact]
    public void The_strokes_travel_inside_the_picture()
    {
        var png = Drawing().IntoPng(Png);
        var back = InkDrawing.FromPng(png)!;
        Assert.Equal((400f, 300f, true, 2), (back.Width, back.Height, back.Ruled, back.Strokes.Count));
        Assert.True(back.Strokes[1].Marker);
        Assert.Equal(new InkPoint(60, 40, 1), back.Strokes[0].Points[1]);
        Assert.Equal(png[^12..], Png[^12..]);   // still ends as a PNG does
        Assert.Null(InkDrawing.FromPng(Png));
    }

    [Fact]
    public void Broken_strokes_are_just_a_picture()
    {
        var png = Drawing().IntoPng(Png);
        for (var i = 0; i < png.Length; i++)
        {
            var broken = (byte[])png.Clone(); broken[i] ^= 0x5A;
            _ = InkDrawing.FromPng(broken);   // never throws
            _ = InkDrawing.FromPng(png[..i]);
        }
    }

    [Fact]
    public void All_pieces_of_a_stroke_turn_the_same_way()
    {
        var loop = new InkStroke(0xFF000000, 4, false, [.. Enumerable.Range(0, 60).Select(i => new InkPoint(50 + 30 * MathF.Cos(i / 5f), 50 + 30 * MathF.Sin(i / 3f), i / 60f))]);
        foreach (var p in InkShape.Polygons(loop))
            Assert.True(p.Select((a, i) => { var b = p[(i + 1) % p.Length]; return a.X * b.Y - b.X * a.Y; }).Sum() > 0);
    }

    [Fact]
    public void The_eraser_finds_the_stroke_between_its_points()
    {
        var s = Drawing().Strokes[1];
        Assert.True(InkShape.Touches(s, 110, 104, 4));
        Assert.False(InkShape.Touches(s, 110, 130, 4));
    }

    [Fact]
    public void A_note_splits_into_words_and_pictures_and_back()
    {
        var pics = new[] { new NotePictures.Picture("Handschrift", "0123456789abcdef"), new NotePictures.Picture("Karte", "fedcba9876543210") };
        var text = NotePictures.Join("Erste Zeile\n\nZweite", pics);
        var (words, back) = NotePictures.Split(text);
        Assert.Equal("Erste Zeile\n\nZweite", words);
        Assert.Equal(pics, back);
        Assert.Equal(text, NotePictures.Join(words, back));
        Assert.Equal("  nur Text \n", NotePictures.Split("  nur Text \n").Text);   // untouched without pictures
        Assert.Equal("▣ Handschrift", NotePictures.Plain(NotePictures.Join("", [pics[0]])));
        Assert.Single(NotePictures.Split(text + "\n\n" + text).Pictures, p => p.Name == "Karte");   // joined after a conflict: each once
    }

    [Fact]
    public void Synchronizing_brings_the_drawing_along()
    {
        var a = Vault("a"); var b = Vault("b");
        var id = a.AddImage(Drawing().IntoPng(Png), "image/png");
        var note = NotePictures.Join("Gedanke", [new("Handschrift", id)]);
        a.SetNote(John, note);
        b.MergeFrom(Path.Combine(_dir, "a.db"), " (a)", null);
        Assert.Equal(note, b.GetNote(John)!.Text);
        Assert.NotNull(InkDrawing.FromPng(b.GetImage(id)!.Value.Data));
    }

    [Fact]
    public void Copying_a_note_into_another_vault_takes_its_pictures()
    {
        var a = Vault("a"); var b = Vault("b");
        var id = a.AddImage(Png, "image/png");
        a.SetNote(John, NotePictures.Join("", [new("Foto", id)]));
        a.CopyNotesTo(b, [John]);
        Assert.NotNull(b.GetImage(id));
    }

    [Fact]
    public void Importing_exported_files_brings_their_pictures_back()
    {
        var id = VaultStore.ImageId(Png);
        var dir = Path.Combine(_dir, "export"); Directory.CreateDirectory(Path.Combine(dir, "images"));
        File.WriteAllBytes(Path.Combine(dir, "images", id + ".png"), Png);
        File.WriteAllText(Path.Combine(dir, "Reise.md"), $"# Reise\n\nText ![Karte](images/{id}.png) und ![fort](images/0123456789abcdef.png)\n");
        var store = Vault("c");
        MarkdownImport.ImportFolder(store, dir);
        Assert.Equal(Png, store.GetImage(id)!.Value.Data);
        var body = Assert.Single(store.GetDocuments()).Body;
        Assert.Contains($"![Karte](bild:{id})", body);
        Assert.Contains("![fort](images/0123456789abcdef.png)", body);   // no file: left as it was
    }
}

public class PaletteRankTests
{
    [Theory]
    [InlineData("Design wechseln (hell/dunkel)", "des", true)]
    [InlineData("Design wechseln (hell/dunkel)", "hell design", true)]
    [InlineData("Geteilte Ansicht an/aus", "gaa", true)]
    [InlineData("Lesepläne", "lesepla", true)]
    [InlineData("Quiz", "karte", false)]
    [InlineData("Quiz", "", false)]
    public void Finds_commands(string title, string typed, bool found) => Assert.Equal(found, BibleStudy.Core.Search.PaletteRank.Score(title, typed) > 0);

    [Fact]
    public void The_start_of_the_title_counts_most()
    {
        Assert.True(BibleStudy.Core.Search.PaletteRank.Score("Notizen", "not") > BibleStudy.Core.Search.PaletteRank.Score("Neue Notiz", "not"));
        Assert.True(BibleStudy.Core.Search.PaletteRank.Score("Neue Notiz", "not") > BibleStudy.Core.Search.PaletteRank.Score("Ohne Knoten", "not"));
        Assert.Equal([(0, 3), (16, 4)], BibleStudy.Core.Search.PaletteRank.Hits("Design wechseln hell", "hell des").Select(h => (h.Start, h.Length)));
    }
}
