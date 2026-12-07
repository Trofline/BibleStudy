using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

/// <summary>The structure editor: folders, marks, notes and documents moved inside a vault and into another one, taken back, and synchronised.</summary>
public class VaultMoveTests
{
    readonly string _dir;
    public VaultMoveTests() { _dir = Path.Combine(Path.GetTempPath(), "bs_move_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_dir); }

    VaultStore NewVault(string name) => new(Path.Combine(_dir, name + ".db"), name);
    string CopyOf(string path) { var c = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".db"); File.Copy(path, c); return c; }

    static long Mark(VaultStore v, string book, int ch, int verse, long? folder, string note = "") =>
        v.AddMark(BibleStudy.Core.Storage.Mark.AnyTranslation, new VerseRef(book, ch, verse), -1, -1, $"{book} {ch}:{verse}", "#E5484D", note, folder, ["gnade"]);

    static string PathOf(VaultStore v, long? id)
    {
        var f = v.GetFolders().ToDictionary(x => x.Id);
        var parts = new List<string>();
        for (var at = id; at is long x && f.TryGetValue(x, out var folder); at = folder.ParentId) parts.Insert(0, folder.Name);
        return string.Join("/", parts);
    }

    /// <summary>"Gnade" (a mark, a note, a document, the sub-folder "Paulus" with a mark, an empty "Leer"), "Anderes" (a mark), a mark without folder.</summary>
    (VaultStore V, long Grace, long Paul, long Other) Source(string name = "quelle")
    {
        var v = NewVault(name);
        var grace = v.AddFolder("Gnade"); var paul = v.AddFolder("Paulus"); v.SetFolderParent(paul, grace);
        var empty = v.AddFolder("Leer"); v.SetFolderParent(empty, grace);
        var other = v.AddFolder("Anderes");
        Mark(v, "JHN", 1, 16, grace, "Gnade um Gnade");
        Mark(v, "EPH", 2, 8, paul);
        Mark(v, "GEN", 1, 1, other);
        Mark(v, "PSA", 23, 1, null);
        v.SetNote(new VerseRef("JHN", 1, 17), "Gesetz und Gnade"); v.SetNoteFolder(new VerseRef("JHN", 1, 17), grace);
        v.AddDocument("Was ist Gnade?", "Unverdient.", null, false, ["lehre"], grace);
        return (v, grace, paul, other);
    }

    [Fact]
    public void A_folder_moves_into_another_and_back()
    {
        var (v, grace, paul, other) = Source();
        var r = v.MoveInside(other, [grace], [], [], []);
        Assert.Equal(1, r.Count);
        Assert.Equal("Anderes/Gnade/Paulus", PathOf(v, paul));
        Assert.Equal(4, v.GetMarks().Count);

        v.UndoMove(r);
        Assert.Equal("Gnade/Paulus", PathOf(v, paul));
    }

    [Fact]
    public void A_folder_can_not_go_into_its_own_sub_folder()
    {
        var (v, grace, paul, _) = Source();
        var r = v.MoveInside(paul, [grace], [], [], []);
        Assert.Equal((0, 1), (r.Count, r.Refused));
        Assert.Equal("Gnade/Paulus", PathOf(v, paul));
    }

    [Fact]
    public void Single_marks_and_notes_move_into_a_folder_and_what_lies_in_a_chosen_folder_comes_along_with_it()
    {
        var (v, grace, paul, other) = Source();
        var psalm = v.GetMarks().Single(m => m.Ref.Book == "PSA").Id;
        var eph = v.GetMarks().Single(m => m.Ref.Book == "EPH").Id;
        // EPH lies in "Paulus", which is moved too: it stays in "Paulus"
        var r = v.MoveInside(other, [paul], [psalm, eph], [new VerseRef("JHN", 1, 17)], []);
        Assert.Equal(3, r.Count);
        Assert.Equal(other, v.GetMarks().Single(m => m.Id == psalm).FolderId);
        Assert.Equal(paul, v.GetMarks().Single(m => m.Id == eph).FolderId);
        Assert.Equal(other, v.GetNotes().Single().FolderId);
        Assert.Equal("Anderes/Paulus", PathOf(v, paul));

        v.UndoMove(r);
        Assert.Null(v.GetMarks().Single(m => m.Id == psalm).FolderId);
        Assert.Equal(grace, v.GetNotes().Single().FolderId);
        Assert.Equal("Gnade/Paulus", PathOf(v, paul));
    }

    [Fact]
    public void A_folder_moves_into_another_vault_with_everything_in_it_and_nothing_is_lost()
    {
        var (v, grace, _, _) = Source();
        var target = NewVault("ziel");
        var studies = target.AddFolder("Studien");
        var r = v.MoveToVault(target, studies, [grace], [], [], []);

        Assert.Equal(1, r.Count);
        Assert.Equal(["Studien", "Studien/Gnade", "Studien/Gnade/Leer", "Studien/Gnade/Paulus"], target.GetFolders().Select(f => PathOf(target, f.Id)).Order());
        Assert.Equal("Studien/Gnade", PathOf(target, target.GetMarks().Single(m => m.Ref.Book == "JHN").FolderId));
        Assert.Equal("Gnade um Gnade", target.GetMarks().Single(m => m.Ref.Book == "JHN").Note);
        Assert.Equal("Studien/Gnade/Paulus", PathOf(target, target.GetMarks().Single(m => m.Ref.Book == "EPH").FolderId));
        Assert.Equal("Studien/Gnade", PathOf(target, target.GetNotes().Single().FolderId));
        Assert.Equal("Studien/Gnade", PathOf(target, target.GetDocuments().Single().FolderId));

        // here only what was not in the folder is left, the rest lies in the trash
        Assert.Equal(["Anderes"], v.GetFolders().Select(f => f.Name));
        Assert.Equal(["GEN", "PSA"], v.GetMarks().Select(m => m.Ref.Book).Order());
        Assert.Empty(v.GetNotes()); Assert.Empty(v.GetDocuments());

        // taken back: everything is home again, in its folders, and the other vault is as it was
        v.UndoMove(r, target);
        Assert.Equal(["Anderes", "Gnade", "Leer", "Paulus"], v.GetFolders().Select(f => f.Name).Order());
        Assert.Equal("Gnade/Paulus", PathOf(v, v.GetMarks().Single(m => m.Ref.Book == "EPH").FolderId));
        Assert.Equal("Gnade", PathOf(v, v.GetNotes().Single().FolderId));
        Assert.Equal("Gnade", PathOf(v, v.GetDocuments().Single().FolderId));
        Assert.Equal(["Studien"], target.GetFolders().Select(f => f.Name));
        Assert.Empty(target.GetMarks()); Assert.Empty(target.GetNotes()); Assert.Empty(target.GetDocuments());
    }

    [Fact]
    public void A_mark_that_is_in_the_other_vault_already_is_not_doubled_and_a_note_is_joined()
    {
        var (v, _, _, _) = Source();
        var target = NewVault("ziel");
        Mark(target, "PSA", 23, 1, null);
        target.SetNote(new VerseRef("JHN", 1, 17), "Schon da");
        var psalm = v.GetMarks().Single(m => m.Ref.Book == "PSA").Id;
        v.MoveToVault(target, null, [], [psalm], [new VerseRef("JHN", 1, 17)], []);

        Assert.Single(target.GetMarks());
        Assert.Contains("Schon da", target.GetNotes().Single().Text);
        Assert.Contains("Gesetz und Gnade", target.GetNotes().Single().Text);
        Assert.DoesNotContain(v.GetMarks(), m => m.Ref.Book == "PSA");
        Assert.Empty(v.GetNotes());
    }

    [Fact]
    public void A_folder_moved_into_a_vault_with_a_folder_of_that_name_joins_it()
    {
        var (v, grace, _, _) = Source();
        var target = NewVault("ziel");
        var there = target.AddFolder("gnade");
        Mark(target, "ROM", 3, 24, there);
        v.MoveToVault(target, null, [grace], [], [], []);
        Assert.Single(target.GetFolders(), f => f.ParentId is null);
        Assert.Equal(3, target.GetMarks().Count);
    }

    // ---- synchronising ------------------------------------------------------------------------------------------------

    [Fact]
    public void A_big_folder_moved_into_another_vault_leaves_the_synchronised_copy_too()
    {
        // twelve marks in "Gnade": more than the copy deletes at once otherwise (a lost copy looks like that)
        var pc = NewVault("pc");
        var grace = pc.AddFolder("Gnade");
        for (var i = 1; i <= 12; i++) Mark(pc, "JHN", 3, i, grace);
        Mark(pc, "GEN", 1, 1, null);
        var basePath = Path.Combine(_dir, "base.db"); pc.BackupTo(basePath);
        var phonePath = Path.Combine(_dir, "phone.db"); pc.BackupTo(phonePath);

        pc.MoveToVault(NewVault("ziel"), null, [grace], [], [], []);
        var phone = new VaultStore(phonePath, "phone");
        var r = phone.MergeFrom(CopyOf(Path.Combine(_dir, "pc.db")), "PC", basePath);

        Assert.Equal(0, r.Held);
        Assert.Equal(["GEN"], phone.GetMarks().Select(m => m.Ref.Book));
        Assert.Empty(phone.GetFolders());

        // and the PC gets nothing back from the phone's old copy
        pc.MergeFrom(CopyOf(phonePath), "Handy", basePath);
        Assert.Equal(["GEN"], pc.GetMarks().Select(m => m.Ref.Book));
        Assert.Empty(pc.GetFolders());
    }

    [Fact]
    public void A_lost_copy_still_deletes_nothing()
    {
        var pc = NewVault("pc");
        for (var i = 1; i <= 12; i++) Mark(pc, "JHN", 3, i, null);
        var basePath = Path.Combine(_dir, "base.db"); pc.BackupTo(basePath);
        var phone = NewVault("phone");   // empty, nothing moved
        var r = pc.MergeFrom(CopyOf(Path.Combine(_dir, "phone.db")), "Handy", basePath);
        Assert.Equal(12, r.Held);
        Assert.Equal(12, pc.GetMarks().Count);
    }

    [Fact]
    public void A_folder_moved_inside_the_vault_moves_on_the_other_device_too()
    {
        var (pc, grace, paul, other) = Source("pc");
        var basePath = Path.Combine(_dir, "base.db"); pc.BackupTo(basePath);
        var phonePath = Path.Combine(_dir, "phone.db"); pc.BackupTo(phonePath);

        pc.MoveInside(other, [paul], [], [], []);
        pc.RenameFolder(grace, "Gnade Gottes");
        var phone = new VaultStore(phonePath, "phone");
        phone.MergeFrom(CopyOf(Path.Combine(_dir, "pc.db")), "PC", basePath);

        Assert.Equal(["Anderes", "Anderes/Paulus", "Gnade Gottes", "Gnade Gottes/Leer"], phone.GetFolders().Select(f => PathOf(phone, f.Id)).Order());
        Assert.Equal("Anderes/Paulus", PathOf(phone, phone.GetMarks().Single(m => m.Ref.Book == "EPH").FolderId));
        Assert.Equal("Gnade Gottes", PathOf(phone, phone.GetMarks().Single(m => m.Ref.Book == "JHN").FolderId));
        Assert.Equal("Gnade Gottes", PathOf(phone, phone.GetNotes().Single().FolderId));
        Assert.Equal("Gnade Gottes", PathOf(phone, phone.GetDocuments().Single().FolderId));

        // the PC, with the phone's old copy: the old folders do not come back
        pc.MergeFrom(CopyOf(phonePath), "Handy", basePath);
        Assert.Equal(["Anderes", "Anderes/Paulus", "Gnade Gottes", "Gnade Gottes/Leer"], pc.GetFolders().Select(f => PathOf(pc, f.Id)).Order());
    }

    [Fact]
    public void Something_new_in_a_folder_the_other_side_moved_away_is_kept()
    {
        var (pc, grace, _, _) = Source("pc");
        var basePath = Path.Combine(_dir, "base.db"); pc.BackupTo(basePath);
        var phonePath = Path.Combine(_dir, "phone.db"); pc.BackupTo(phonePath);
        pc.MoveToVault(NewVault("ziel"), null, [grace], [], [], []);
        var phone = new VaultStore(phonePath, "phone");
        Mark(phone, "ROM", 5, 1, phone.GetFolders().Single(f => f.Name == "Gnade").Id);   // new on the phone, meanwhile

        pc.MergeFrom(CopyOf(phonePath), "Handy", basePath);
        Assert.Equal("Gnade", PathOf(pc, pc.GetMarks().Single(m => m.Ref.Book == "ROM").FolderId));
        Assert.DoesNotContain(pc.GetMarks(), m => m.Ref.Book == "JHN");
    }
}
