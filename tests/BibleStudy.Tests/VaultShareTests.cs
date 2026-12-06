using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

/// <summary>Sharing one folder (with its sub-folders) or a few marks, and taking such a file in wherever the user wants it.</summary>
public class VaultShareTests
{
    static VaultStore NewVault(string name) { var d = Path.Combine(Path.GetTempPath(), "bs_share_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return new VaultStore(Path.Combine(d, name + ".db"), name); }

    static long Mark(VaultStore v, string book, int ch, int verse, long? folder, string note = "") =>
        v.AddMark(BibleStudy.Core.Storage.Mark.AnyTranslation, new VerseRef(book, ch, verse), -1, -1, $"{book} {ch}:{verse}", "#E5484D", note, folder, ["gnade"]);

    /// <summary>A vault with "Gnade" (a mark, a note, a document, the sub-folder "Paulus" with a mark and an empty "Leer") and "Anderes" (a mark).</summary>
    static (VaultStore V, long Grace, long Paul, long Other) Source()
    {
        var v = NewVault("quelle");
        var grace = v.AddFolder("Gnade"); var paul = v.AddFolder("Paulus"); v.SetFolderParent(paul, grace);
        var empty = v.AddFolder("Leer"); v.SetFolderParent(empty, grace);
        var other = v.AddFolder("Anderes");
        Mark(v, "JHN", 1, 16, grace, "Gnade um Gnade");
        Mark(v, "EPH", 2, 8, paul);
        Mark(v, "GEN", 1, 1, other);
        v.SetNote(new VerseRef("JHN", 1, 17), "Gesetz und Gnade"); v.SetNoteFolder(new VerseRef("JHN", 1, 17), grace);
        v.AddDocument("Was ist Gnade?", "Unverdient.", null, false, ["lehre"], grace);
        return (v, grace, paul, other);
    }

    [Fact]
    public void A_shared_folder_brings_its_sub_folders_and_nothing_else_and_lies_at_the_top()
    {
        var (v, grace, _, _) = Source();
        var pack = NewVault("pack");
        var r = v.ShareInto(pack, [grace], [], [], []);
        Assert.Equal((2, 2, 1, 1), (r.Folders, r.Marks, r.Notes, r.Documents));

        var folders = pack.GetFolders();
        Assert.Equal(["Leer", "Paulus"], folders.Select(f => f.Name).Order());
        Assert.All(folders, f => Assert.Null(f.ParentId));   // the content of "Gnade" is the top of the file
        var marks = pack.GetMarks();
        Assert.Equal(2, marks.Count);
        Assert.DoesNotContain(marks, m => m.Ref.Book == "GEN");   // "Anderes" stays home
        Assert.Null(marks.Single(m => m.Ref.Book == "JHN").FolderId);
        Assert.Equal("Paulus", folders.Single(f => f.Id == marks.Single(m => m.Ref.Book == "EPH").FolderId).Name);
        Assert.Equal("Gnade um Gnade", marks.Single(m => m.Ref.Book == "JHN").Note);
        Assert.Equal(["gnade"], marks[0].Tags);
        Assert.Equal("Gesetz und Gnade", Assert.Single(pack.GetNotes()).Text);
        Assert.Equal("Was ist Gnade?", Assert.Single(pack.GetDocuments()).Title);
    }

    [Fact]
    public void Only_some_marks_are_shared_without_their_folders()
    {
        var (v, _, _, _) = Source();
        var pack = NewVault("pack");
        var ids = v.GetMarks().Where(m => m.Ref.Book != "JHN").Select(m => m.Id).ToList();
        var r = v.ShareInto(pack, [], ids, [], []);
        Assert.Equal((0, 2), (r.Folders, r.Marks));
        Assert.Empty(pack.GetFolders());
        Assert.All(pack.GetMarks(), m => Assert.Null(m.FolderId));
        Assert.Empty(pack.GetNotes());
        Assert.Empty(pack.GetDocuments());
    }

    [Fact]
    public void Several_folders_and_a_mark_each_keep_their_folder_at_the_top()
    {
        var (v, grace, paul, other) = Source();
        var pack = NewVault("pack");
        var lone = v.AddMark(BibleStudy.Core.Storage.Mark.AnyTranslation, new VerseRef("PSA", 23, 1), -1, -1, "Ps 23", "#333333", "", null, []);
        v.ShareInto(pack, [grace, paul, other], [lone], [], []);   // "Paulus" lies in "Gnade": it comes once, inside it
        var folders = pack.GetFolders();
        Assert.Equal(["Anderes", "Gnade", "Leer", "Paulus"], folders.Select(f => f.Name).Order());
        var top = folders.Where(f => f.ParentId is null).Select(f => f.Name).Order();
        Assert.Equal(["Anderes", "Gnade"], top);
        Assert.Null(pack.GetMarks().Single(m => m.Ref.Book == "PSA").FolderId);
    }

    [Fact]
    public void A_share_goes_into_a_folder_or_the_top_and_joins_what_is_there()
    {
        var (v, grace, _, _) = Source();
        var pack = NewVault("pack");
        v.ShareInto(pack, [grace], [], [], []);

        // as a sub-folder: the receiver makes "Gnade" under "Studien" and takes the file into it
        var me = NewVault("ich");
        var studies = me.AddFolder("Studien");
        var made = me.AddFolder("Gnade"); me.SetFolderParent(made, studies);
        me.SetNote(new VerseRef("JHN", 1, 17), "Meine Notiz");
        var r = me.TakeShare(pack, made);
        Assert.Equal((2, 2, 1, 1), (r.Folders, r.Marks, r.Notes, r.Documents));
        var folders = me.GetFolders();
        Assert.Equal(made, folders.Single(f => f.Name == "Paulus").ParentId);
        Assert.All(me.GetMarks(), m => Assert.True(m.FolderId == made || folders.Single(f => f.Id == m.FolderId).ParentId == made));
        Assert.Contains("Meine Notiz", me.GetNote(new VerseRef("JHN", 1, 17))!.Text);
        Assert.Contains("Gesetz und Gnade", me.GetNote(new VerseRef("JHN", 1, 17))!.Text);

        // the same file a second time into the same folder: nothing doubles
        var again = me.TakeShare(pack, made);
        Assert.Equal((0, 0, 0, 0), (again.Folders, again.Marks, again.Notes, again.Documents));
        Assert.Equal(4, again.AlreadyThere);
        Assert.Equal(2, me.GetMarks().Count);
        Assert.Single(me.GetDocuments());

        // into the top of another vault: the sub-folders become top folders
        var other = NewVault("andere");
        other.TakeShare(pack, null);
        Assert.All(other.GetFolders(), f => Assert.Null(f.ParentId));
        Assert.Contains(other.GetMarks(), m => m.FolderId is null);
    }

    [Fact]
    public void A_document_with_the_same_title_but_other_text_gets_a_number()
    {
        var (v, grace, _, _) = Source();
        var pack = NewVault("pack");
        v.ShareInto(pack, [grace], [], [], []);
        var me = NewVault("ich");
        me.AddDocument("Was ist Gnade?", "Meine eigene Antwort.", null, false, []);
        me.TakeShare(pack, null);
        Assert.Equal(["Was ist Gnade?", "Was ist Gnade? (2)"], me.GetDocuments().Select(d => d.Title).Order());
    }

    [Fact]
    public void The_manifest_says_what_the_file_is_and_ignores_anything_else()
    {
        var m = new ShareManifest(1, ShareManifest.FolderKind, "Gnade");
        Assert.Equal(m, ShareManifest.Parse(m.ToJson()));
        Assert.True(m.IsFolder);
        Assert.Null(ShareManifest.Parse(null));
        Assert.Null(ShareManifest.Parse("{\"kind\":\"vault\"}"));
        Assert.Null(ShareManifest.Parse("not json"));
        Assert.Equal(80, ShareManifest.Parse("{\"kind\":\"selection\",\"name\":\"" + new string('x', 200) + "\"}")!.Name.Length);
    }
}
