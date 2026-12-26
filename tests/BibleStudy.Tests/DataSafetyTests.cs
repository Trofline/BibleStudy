using System.Net;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;
using BibleStudy.Core.Sync;

namespace BibleStudy.Tests;

/// <summary>What must never get lost or go astray: links after the trash, tags in the comparison, a note written while two devices compare.</summary>
public sealed class DataSafetyTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs_safe_" + Guid.NewGuid().ToString("N"));
    public DataSafetyTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    VaultStore Store(string name) => new(Path.Combine(_dir, name + ".db"), name);
    static VerseRef R(int v) => new("JHN", 1, v);

    [Fact]
    public void A_link_to_a_document_from_the_trash_never_leads_to_the_next_new_document()
    {
        var s = Store("v");
        var target = s.AddDocument("Ziel", "Text", null, false, []);
        var from = s.AddDocument("Quelle", "Siehe [[Ziel]].", null, false, []);
        s.RestoreFromTrash(s.TrashDocument(target));
        var other = s.AddDocument("Etwas anderes", "neu", null, false, []);

        var docs = s.GetDocuments();
        var link = Assert.Single(DocumentLinks.Links(docs.Single(d => d.Id == from).Body));
        Assert.Equal(target, VaultStore.Resolve(docs, link)!.Id);
        Assert.NotEqual(other, link.Id);
    }

    [Fact]
    public void Tags_and_the_template_flag_of_a_document_travel_both_ways()
    {
        var pc = Store("pc");
        pc.AddDocument("Predigt", "Text", null, false, ["alt", "bleibt"]);
        var basePath = Path.Combine(_dir, "base.db"); pc.BackupTo(basePath);
        var phonePath = Path.Combine(_dir, "phone.db"); pc.BackupTo(phonePath);
        var phone = Store("phone");
        var d = phone.GetDocuments().Single();
        phone.UpdateDocument(d.Id, d.Title, d.Body, null, true, ["bleibt", "neu"]);   // one tag gone, one new, now a template
        d = pc.GetDocuments().Single();
        pc.UpdateDocument(d.Id, d.Title, d.Body, null, false, ["alt", "bleibt", "vom PC"]);

        var forPc = Path.Combine(_dir, "c1.db"); phone.BackupTo(forPc);
        var forPhone = Path.Combine(_dir, "c2.db"); pc.BackupTo(forPhone);
        pc.MergeFrom(forPc, "Handy", basePath);
        phone.MergeFrom(forPhone, "PC", basePath);

        foreach (var s in new[] { pc, phone })
        {
            var doc = Assert.Single(s.GetDocuments());
            Assert.Equal(["bleibt", "neu", "vom PC"], doc.Tags.Order(StringComparer.Ordinal));
            Assert.True(doc.IsTemplate);
        }
    }

    [Fact]
    public void Without_an_earlier_state_the_tags_of_the_same_document_are_joined()
    {
        var a = Store("a"); var b = Store("b");
        a.AddDocument("Predigt", "Text", null, false, ["eins"]);
        b.AddDocument("Predigt", "Text", null, false, ["zwei"]);
        a.MergeFrom(Path.Combine(_dir, "b.db"), "Kopie");
        Assert.Equal(["eins", "zwei"], a.GetDocuments().Single().Tags.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Deleting_everything_leaves_no_earlier_versions_behind()
    {
        var s = Store("w");
        s.SetNote(R(1), "geheim"); s.SetNote(R(1), "neu");
        Assert.NotEmpty(s.GetNoteVersions(R(1)));
        s.Wipe();
        Assert.Empty(s.GetNoteVersions(R(1)));
    }

    [Fact]
    public void Taking_a_step_of_marking_back_touches_only_what_the_step_changed()
    {
        var s = Store("u");
        var folder = s.AddFolder("F");
        long Add(int v, string note = "", long? f = null) => s.AddMark("*", R(v), -1, -1, "", "#111111", note, f, ["t"]);
        var cut = Add(1, "", folder); var recolored = Add(2, "alt"); var untouched = Add(3);
        s.SetMarkPlace(cut, "x", 1, 2, 5);
        var before = s.GetMarks("JHN", 1);
        var places = s.GetMarkPlaces().Select(p => (p.Key.Mark, p.Key.Translation, p.Key.Verse, p.Value.Start, p.Value.End)).ToList();

        s.DeleteMark(cut);                                                   // the step: one mark goes, one gets another color, one is new
        s.UpdateMark(recolored, "#222222", "alt", null, ["t"]);
        var made = Add(4);
        var after = s.GetMarks("JHN", 1);

        s.UpdateMark(recolored, "#222222", "seither geschrieben", null, ["t"]);   // since then: a note, a mark of a friend, a folder deleted
        var friend = Add(5);
        s.DeleteFolder(folder);
        s.UndoMarks(before, after, places);

        var now = s.GetMarks("JHN", 1).ToDictionary(m => m.Id);
        Assert.Equal([cut, recolored, untouched, friend], now.Keys.Order());
        Assert.DoesNotContain(made, now.Keys);
        Assert.Equal(("#111111", "seither geschrieben"), (now[recolored].Color, now[recolored].Note));
        Assert.Null(now[cut].FolderId);
        Assert.Contains(s.GetMarkPlaces(), p => p.Key.Mark == cut && p.Value == (2, 5));
    }

    /// <summary>Vaults where something is written by hand in the middle of a comparison.</summary>
    sealed class BusyVaults(string root) : FolderVaults(root, null, "Abgleich")
    {
        public Action? AfterSnapshot;
        public override void Snapshot(string name, string path) { base.Snapshot(name, path); var a = AfterSnapshot; AfterSnapshot = null; a?.Invoke(); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_note_written_while_two_devices_compare_is_not_deleted_by_the_next_round(bool writerIsAsked)
    {
        var key = SyncCode.NewKey();
        (BusyVaults Vaults, LanSync Sync, SyncConfig Cfg, Func<VaultStore> Vault) Device(string name)
        {
            var root = Path.Combine(_dir, name); Directory.CreateDirectory(root);
            var cfg = new SyncConfig { DeviceName = name, Key = key, Auto = false };
            var vaults = new BusyVaults(root);
            var sync = new LanSync(vaults, cfg, Path.Combine(root, "sync.json"), Path.Combine(root, "tmp"));
            sync.Start();
            return (vaults, sync, cfg, () => new VaultStore(Path.Combine(root, "vaults", "Standard", "vault.db"), "Standard"));
        }
        var a = Device("PC"); var b = Device("Handy");
        using var _1 = a.Sync; using var _2 = b.Sync;
        SyncPeer Peer(LanSync s, SyncConfig c) => new(c.DeviceId, c.DeviceName, IPAddress.Loopback, s.Port, DateTime.UtcNow);
        a.Vault().SetNote(R(1), "eins");
        Assert.Null((await a.Sync.SyncWithAsync(Peer(b.Sync, b.Cfg))).Error);

        // the PC asks; right after a device gave its copy away, someone writes a note on it
        var writer = writerIsAsked ? b : a; var reader = writerIsAsked ? a : b;
        a.Vault().SetNote(R(2), "zwei");
        writer.Vaults.AfterSnapshot = () => writer.Vault().SetNote(R(9), "gerade geschrieben");
        Assert.Null((await a.Sync.SyncWithAsync(Peer(b.Sync, b.Cfg))).Error);

        // the next rounds, whichever side asks, after another change on that device
        writer.Vault().SetNote(R(10), "noch eine");
        Assert.Null((await writer.Sync.SyncWithAsync(Peer(reader.Sync, reader.Cfg))).Error);
        Assert.Null((await reader.Sync.SyncWithAsync(Peer(writer.Sync, writer.Cfg))).Error);
        Assert.Contains(writer.Vault().GetNotes(), n => n.Text == "gerade geschrieben");
        Assert.Contains(reader.Vault().GetNotes(), n => n.Text == "gerade geschrieben");
    }
}
