using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;
using BibleStudy.Core.Sync;
using System.Net;
using Xunit;

namespace BibleStudy.Tests;

/// <summary>Ways on which something written could get lost: an old copy in a mailbox, both sides changed the same entry, a mark that is in the other vault already.</summary>
public class NothingLostTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs_lost_" + Guid.NewGuid().ToString("N"));
    public NothingLostTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    static VerseRef R(int v) => new("JHN", 1, v);
    VaultStore New(string name) => new(Path.Combine(_dir, name + ".db"), name);
    string CopyOf(VaultStore s) { var c = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".db"); s.BackupTo(c); return c; }

    sealed class Device : IDisposable
    {
        public string Root; public LanSync Sync;
        public Device(string root, string name, string key, ICloudFolder cloud, ICloudFolder? net = null)
        {
            Root = root; Directory.CreateDirectory(root);
            var cfg = new SyncConfig { DeviceName = name, Key = key, Auto = false };
            Sync = new LanSync(new FolderVaults(root, null, "Abgleich"), cfg, Path.Combine(root, "sync.json"), Path.Combine(root, "tmp")) { Cloud = cloud, Net = net };
            Sync.Start();
        }
        public VaultStore Vault => new(Path.Combine(Root, "vaults", "Standard", "vault.db"), "Standard");
        public async Task With(Device other) => Assert.Null((await Sync.SyncWithAsync(new SyncPeer("", "", IPAddress.Loopback, other.Sync.Port, DateTime.UtcNow))).Error);
        public void Dispose() => Sync.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_older_copy_in_the_mailbox_undoes_nothing_that_came_over_the_network(bool pcAsks)
    {
        var cloud = new PathCloudFolder(Path.Combine(_dir, "Drive"));
        var key = SyncCode.NewKey();
        using var pc = new Device(Path.Combine(_dir, "pc"), "PC", key, cloud);
        using var phone = new Device(Path.Combine(_dir, "phone"), "Handy", key, cloud);
        phone.Vault.SetNote(R(1), "unterwegs");
        await phone.Sync.CloudRoundAsync();              // on the road: the phone leaves its copy in the mailbox
        phone.Vault.SetNote(R(1), "unterwegs, zu Hause ergänzt");
        phone.Vault.SetNote(R(2), "zu Hause geschrieben");
        phone.Vault.AddTodo("Röm 8 lesen", null);
        if (pcAsks) await pc.With(phone); else await phone.With(pc);
        Assert.Equal(2, pc.Vault.GetNotes().Count);

        await pc.Sync.CloudRoundAsync();                 // only now the PC looks into the mailbox and finds the copy from the road
        Assert.Equal(["unterwegs, zu Hause ergänzt", "zu Hause geschrieben"], pc.Vault.GetNotes().Select(n => n.Text));
        Assert.Single(pc.Vault.GetTodos());

        // what the phone leaves there afterwards counts again (both know by now what the other has)
        await pc.With(phone);
        phone.Vault.SetNote(R(2), "");
        await phone.Sync.CloudRoundAsync();
        await pc.Sync.CloudRoundAsync();
        Assert.Single(pc.Vault.GetNotes());
    }

    [Fact]
    public async Task Of_two_mailboxes_the_older_copy_undoes_nothing()
    {
        var cloud = new PathCloudFolder(Path.Combine(_dir, "Drive")); var net = new PathCloudFolder(Path.Combine(_dir, "Net"));
        var key = SyncCode.NewKey();
        using var pc = new Device(Path.Combine(_dir, "pc"), "PC", key, cloud, net);
        using var phone = new Device(Path.Combine(_dir, "phone"), "Handy", key, cloud, net);
        phone.Vault.SetNote(R(1), "eins");
        await phone.Sync.CloudRoundAsync();
        phone.Vault.SetNote(R(2), "zwei");
        await phone.Sync.NetRoundAsync();
        await pc.Sync.NetRoundAsync();
        await pc.Sync.CloudRoundAsync();
        Assert.Equal(2, pc.Vault.GetNotes().Count);
    }

    [Fact]
    public void The_same_note_changed_on_both_devices_becomes_the_same_text_on_both()
    {
        var pc = New("pc"); var phone = New("phone");
        pc.SetNote(R(1), "zuerst am PC"); phone.SetNote(R(1), "am Handy");
        // both take the other's copy at the same time (a cloud folder is slow), several times
        for (var i = 0; i < 4; i++)
        {
            var a = CopyOf(pc); var b = CopyOf(phone);
            pc.MergeFrom(b, "x"); phone.MergeFrom(a, "x");
        }
        var text = pc.GetNotes().Single().Text;
        Assert.Equal(text, phone.GetNotes().Single().Text);
        Assert.Contains("zuerst am PC", text); Assert.Contains("am Handy", text);
        Assert.True(text.Length < 30, text);
    }

    [Fact]
    public void A_study_changed_on_both_devices_keeps_what_both_wrote()
    {
        var pc = New("pc");
        var day = new DateOnly(2026, 12, 20);
        pc.AddStudy(day, "Bibelstunde", [new StudyPassage("JHN", 1)], "Notizen");
        var start = CopyOf(pc);
        var phonePath = Path.Combine(_dir, "phone.db"); File.Copy(start, phonePath);
        var phone = New("phone");
        void Write(VaultStore s, string notes, string questions) => s.UpdateStudy(s.GetStudies().Single() with { Notes = notes, Questions = questions });
        Write(pc, "Notizen\nam PC", ""); Write(phone, "Notizen\nam Handy", "Wer war Johannes?");

        // two rounds as the devices do them: take theirs, hand over the result, which becomes the base
        var bas = start;
        for (var i = 0; i < 2; i++)
        {
            pc.MergeFrom(CopyOf(phone), "x", bas);
            var sent = CopyOf(pc);
            phone.MergeFrom(CopyOf(pc), "x", bas);
            bas = sent;
        }
        foreach (var s in new[] { pc, phone })
        {
            var study = s.GetStudies().Single();
            Assert.Contains("am PC", study.Notes); Assert.Contains("am Handy", study.Notes);
            Assert.Equal("Wer war Johannes?", study.Questions);
        }
    }

    [Fact]
    public void A_study_made_on_both_devices_the_same_day_keeps_what_both_wrote()
    {
        var pc = New("pc"); var phone = New("phone");
        var bas = CopyOf(New("empty"));
        var day = new DateOnly(2026, 12, 20);
        pc.AddStudy(day, "Bibelstunde", [new StudyPassage("JHN", 1)], "am PC");
        phone.AddStudy(day, "Bibelstunde", [new StudyPassage("JHN", 1)], "am Handy");
        pc.AddMyXref(R(1), new VerseRef("GEN", 1, 1), 1, "Anfang"); phone.AddMyXref(R(1), new VerseRef("GEN", 1, 1), 1, "Wort");
        for (var i = 0; i < 2; i++)
        {
            pc.MergeFrom(CopyOf(phone), "x", bas);
            var sent = CopyOf(pc);
            phone.MergeFrom(CopyOf(pc), "x", bas);
            bas = sent;
        }
        foreach (var s in new[] { pc, phone })
        {
            Assert.Contains("am PC", s.GetStudies().Single().Notes); Assert.Contains("am Handy", s.GetStudies().Single().Notes);
            Assert.Contains("Anfang", s.GetMyXrefs().Single().Note); Assert.Contains("Wort", s.GetMyXrefs().Single().Note);
        }
    }

    [Fact]
    public void A_mark_moved_onto_the_same_mark_in_the_other_vault_brings_its_note_and_tags()
    {
        var from = New("from"); var to = New("to");
        var id = from.AddMark("t", R(1), 0, 4, "Wort", "#ffcc00", "wichtig", null, ["neu"]);
        to.AddMark("t", R(1), 0, 4, "Wort", "#00ff00", "schon da", null, ["alt"]);
        from.MoveToVault(to, null, [], [id], [], []);
        var m = to.GetMarks().Single();
        Assert.Contains("wichtig", m.Note); Assert.Contains("schon da", m.Note);
        Assert.Equal(["alt", "neu"], m.Tags.Order());
        Assert.Equal("#00ff00", m.Color);
    }

    [Fact]
    public void A_note_copied_into_another_vault_keeps_its_link()
    {
        var from = New("from"); var to = New("to");
        from.AddDocument("Gnade", "x", null, false, []);
        from.SetNote(R(1), "siehe [[Gnade]]");
        from.SetNote(R(1), from.GetNotes().Single().Text);
        from.AddDocument("Zweites", "y", null, false, []);   // numbers the links
        to.AddDocument("Etwas anderes", "z", null, false, []);
        from.CopyNotesTo(to, [R(1)]);
        to.AddDocument("Noch eins", "z", null, false, []);
        Assert.Contains("Gnade", to.GetNotes().Single().Text);
    }

    [Fact]
    public void Two_documents_of_the_same_title_stay_two()
    {
        var pc = New("pc");
        pc.AddDocument("Predigt (Kopie)", "Erste Fassung, lang", null, false, []);
        Thread.Sleep(5);
        pc.AddDocument("Predigt (Kopie)", "Zweite Fassung", null, false, []);
        var bas = CopyOf(pc);
        File.Copy(bas, Path.Combine(_dir, "phone.db"));
        var phone = New("phone");
        Thread.Sleep(5);
        var first = pc.GetDocuments().Single(d => d.Body.StartsWith("Erste"));
        pc.UpdateDocument(first.Id, first.Title, "Erste Fassung, überarbeitet", null, false, []);
        for (var i = 0; i < 2; i++)
        {
            pc.MergeFrom(CopyOf(phone), "x", bas);
            var sent = CopyOf(pc);
            phone.MergeFrom(CopyOf(pc), "x", bas);
            bas = sent;
        }
        foreach (var s in new[] { pc, phone })
            Assert.Equal(["Erste Fassung, überarbeitet", "Zweite Fassung"], s.GetDocuments().Select(d => d.Body).Order());
    }

    [Fact]
    public void A_sermon_changed_on_both_devices_stays_as_two_whole_sermons()
    {
        static string Sermon(string text) => $"# Predigt\n\n## Teil\n\n{text}\n\n<!--sermon:{{\"Title\":\"P\",\"Notes\":\"{text}\"}}-->";
        var pc = New("pc");
        pc.AddDocument("Predigt: P", Sermon("Anfang"), null, false, ["Predigt"]);
        var bas = CopyOf(pc);
        File.Copy(bas, Path.Combine(_dir, "phone.db"));
        var phone = New("phone");
        foreach (var (s, text) in new[] { (pc, "am PC"), (phone, "am Handy") })
        {
            var d = s.GetDocuments().Single();
            s.UpdateDocument(d.Id, d.Title, Sermon(text), null, false, d.Tags);
            Thread.Sleep(5);
        }
        for (var i = 0; i < 3; i++)
        {
            var a = CopyOf(pc); var b = CopyOf(phone);   // both at the same time
            pc.MergeFrom(b, "Sync", bas); phone.MergeFrom(a, "Sync", bas);
            bas = CopyOf(pc);
        }
        foreach (var s in new[] { pc, phone })
        {
            Assert.Equal([Sermon("am Handy"), Sermon("am PC")], s.GetDocuments().Select(d => d.Body).Order(StringComparer.Ordinal));
            Assert.Equal(Sermon("am Handy"), s.FindDocument("Predigt: P")!.Body);   // written last
        }
    }

    [Fact]
    public void A_mark_from_the_trash_has_its_corrected_places_again()
    {
        var s = New("v");
        var id = s.AddMark("t", R(1), 0, 4, "Wort", "#ffcc00", "", null, []);
        s.SetMarkPlace(id, "u", 1, 3, 9);
        s.RestoreFromTrash(s.TrashMark(id));
        Assert.Equal((3, 9), s.GetMarkPlaces()[(s.GetMarks().Single().Id, "u", 1)]);
    }

    [Fact]
    public void A_text_deleted_shortly_after_it_was_written_is_among_the_versions()
    {
        var s = New("v");
        var id = s.AddDocument("Predigt", "Erster Satz.", null, false, []);
        var text = "Erster Satz. " + string.Concat(Enumerable.Repeat("Viel mehr Text. ", 20));
        s.UpdateDocument(id, "Predigt", text, null, false, []);   // keeps "Erster Satz." as a version
        s.UpdateDocument(id, "Predigt", "", null, false, []);     // everything deleted by mistake, saved by itself
        Assert.Contains(s.GetDocumentVersions(id), v => v.Body == text);
        s.SetNote(R(1), "kurz"); s.SetNote(R(1), text); s.SetNote(R(1), "x");
        Assert.Contains(s.GetNoteVersions(R(1)), v => v.Body == text);
    }

    [Fact]
    public void A_sub_task_whose_task_was_deleted_elsewhere_stands_on_its_own()
    {
        var pc = New("pc");
        pc.AddTodo("Hauskreis", null);
        var bas = CopyOf(pc);
        File.Copy(bas, Path.Combine(_dir, "phone.db"));
        var phone = New("phone");
        pc.AddTodo("Lieder aussuchen", null, pc.GetTodos().Single().Id);
        phone.DeleteTodo(phone.GetTodos().Single().Id);
        pc.MergeFrom(CopyOf(phone), "x", bas);
        var kid = pc.GetTodos().Single(t => t.Text == "Lieder aussuchen");
        Assert.True(kid.ParentId is null || pc.GetTodos().Any(t => t.Id == kid.ParentId));
    }

    /// <summary>
    /// Three devices write at random and compare over the network and two mailboxes in any order. Every word written is one of a kind: at the end each one that
    /// stands in something never deleted is on every device, once in each text.
    /// </summary>
    public static IEnumerable<object[]> Seeds() => Enumerable.Range(1, 6).Select(i => new object[] { i });
    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task Whatever_the_order_of_writing_and_comparing_no_word_is_lost(int seed)
    {
        var rnd = new Random(seed);
        var cloud = new PathCloudFolder(Path.Combine(_dir, "Drive")); var net = new PathCloudFolder(Path.Combine(_dir, "Net"));
        var key = SyncCode.NewKey();
        var devices = new[] { "PC", "Handy", "Tablet" }.Select(n => new Device(Path.Combine(_dir, n), n, key, cloud, net)).ToList();
        try
        {
            var words = new Dictionary<string, string>();   // the word → the entry it was written into
            var gone = new HashSet<string>();
            var day = new DateOnly(2026, 12, 1);
            var n = 0;
            for (var step = 0; step < 70; step++)
            {
                var d = devices[rnd.Next(devices.Count)]; var v = d.Vault; var k = rnd.Next(1, 5);
                string Word(string entry) { var w = $"w{++n}x"; words[w] = entry; return w; }
                switch (rnd.Next(10))
                {
                    case 0 or 1: { var w = Word("note" + k); v.SetNote(R(k), ((v.GetNote(R(k))?.Text ?? "") + "\n" + w).Trim()); break; }
                    case 2:
                    {
                        var w = Word("doc" + k);
                        if (v.FindDocument("Dok " + k) is { } doc) v.UpdateDocument(doc.Id, doc.Title, doc.Body + "\n" + w, null, false, []);
                        else v.AddDocument("Dok " + k, w, null, false, []);
                        break;
                    }
                    case 3:
                    {
                        var w = Word("study" + k);
                        if (v.GetStudies().FirstOrDefault(s => s.Title == "S" + k) is { } st) v.UpdateStudy(st with { Notes = st.Notes + "\n" + w });
                        else v.AddStudy(day, "S" + k, [new StudyPassage("JHN", k)], w);
                        break;
                    }
                    case 4: { var w = Word("todo" + n); v.AddTodo(w, null); break; }
                    case 5: if (v.GetNote(R(k)) is not null) { v.SetNote(R(k), ""); gone.Add("note" + k); } break;
                    case 6: await d.With(devices[(devices.IndexOf(d) + 1 + rnd.Next(2)) % 3]); break;
                    case 7: Assert.Null((await d.Sync.CloudRoundAsync())!.Error); break;
                    default: Assert.Null((await d.Sync.NetRoundAsync())!.Error); break;
                }
            }
            for (var round = 0; round < 3; round++) { await devices[0].With(devices[1]); await devices[1].With(devices[2]); await devices[2].With(devices[0]); }
            foreach (var d in devices)
            {
                var v = d.Vault;
                var texts = v.GetNotes().Select(x => x.Text).Concat(v.GetDocuments().Select(x => x.Body)).Concat(v.GetStudies().Select(x => x.Notes)).Concat(v.GetTodos().Select(x => x.Text)).ToList();
                var all = string.Join("\n", texts);
                Assert.Empty(words.Where(w => !gone.Contains(w.Value) && !all.Contains(w.Key)).Select(w => $"{d.Root[^3..]}: {w.Key} in {w.Value}"));
                Assert.Empty(words.Keys.Where(w => all.IndexOf(w, StringComparison.Ordinal) != all.LastIndexOf(w, StringComparison.Ordinal)).Select(w => w + " in " + words[w] + ": " + string.Join(" // ", texts.Where(t => t.Contains(w)))));
            }
        }
        finally { foreach (var d in devices) d.Dispose(); }
    }
}
