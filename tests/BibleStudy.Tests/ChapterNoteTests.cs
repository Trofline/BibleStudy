using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

/// <summary>A note on a whole chapter is kept as the note on verse 0, so it travels like every other note.</summary>
public class ChapterNoteTests
{
    static (VaultStore Store, string Path) NewVault(string name)
    {
        var d = Path.Combine(Path.GetTempPath(), "bs_chapnote_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d);
        var p = Path.Combine(d, name + ".db");
        return (new VaultStore(p, name), p);
    }

    [Fact]
    public void A_chapter_note_is_its_own_note_next_to_the_verse_notes()
    {
        var (v, _) = NewVault("a");
        var chapter = VerseRef.WholeChapter("JHN", 3);
        Assert.True(chapter.IsChapter);
        Assert.False(new VerseRef("JHN", 3, 16).IsChapter);
        v.SetNote(chapter, "Gliederung: Nikodemus, Täufer");
        v.SetNote(new VerseRef("JHN", 3, 16), "Also hat Gott");
        Assert.Equal("Gliederung: Nikodemus, Täufer", v.GetNote(chapter)!.Text);
        Assert.Equal([0, 16], v.GetNotes().Select(n => n.Ref.Verse));   // the chapter's note comes first
        var f = v.AddFolder("Johannes");
        v.SetNoteFolder(chapter, f);
        Assert.Equal(f, v.GetNote(chapter)!.FolderId);
    }

    [Fact]
    public void A_chapter_note_goes_to_the_trash_and_comes_back()
    {
        var (v, _) = NewVault("a");
        var chapter = VerseRef.WholeChapter("ROM", 8);
        v.SetNote(chapter, "Leben im Geist");
        var id = v.TrashNote(chapter);
        Assert.Null(v.GetNote(chapter));
        Assert.True(v.RestoreFromTrash(id));
        Assert.Equal("Leben im Geist", v.GetNote(chapter)!.Text);
    }

    [Fact]
    public void A_chapter_note_comes_over_in_a_sync_merge()
    {
        var (a, _) = NewVault("a"); var (b, bPath) = NewVault("b");
        var chapter = VerseRef.WholeChapter("PSA", 23);
        b.SetNote(chapter, "Der gute Hirte");
        a.MergeFrom(bPath, " (Handy)");
        Assert.Equal("Der gute Hirte", a.GetNote(chapter)!.Text);
    }

    [Fact]
    public void A_chapter_note_of_the_markdown_export_is_read_back_as_a_chapter_note()
    {
        var page = MarkdownImport.Parse("---\nchapter: \"Johannes 3\"\n---\n\n# Johannes 3\n\nNikodemus und die neue Geburt\n", "Johannes 3.md");
        Assert.Equal(MarkdownImport.PageKind.Note, page.Kind);
        Assert.Equal(VerseRef.WholeChapter("JHN", 3), page.Verse);
        Assert.Equal("Nikodemus und die neue Geburt", page.Body);
    }
}
