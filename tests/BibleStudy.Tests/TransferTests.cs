using System.Net;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;
using BibleStudy.Core.Sync;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Tests;

/// <summary>What the person brought into the program on one device comes to the other: the better reading of an imported Bible, and the files of the materials.</summary>
public class TransferTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs_transfer_" + Guid.NewGuid().ToString("N"));
    readonly string _key = SyncCode.NewKey();
    readonly List<Device> _devices = [];
    public void Dispose() { foreach (var d in _devices) d.Sync.Dispose(); SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    sealed class Device
    {
        public required string Root; public required SyncConfig Cfg; public required LanSync Sync; public required LocalBibleStore Bibles;
        public string Papers => Path.Combine(Root, "papers");
        public SyncPeer AsPeer() => new(Cfg.DeviceId, Cfg.DeviceName, IPAddress.Loopback, Sync.Port, DateTime.UtcNow);
        public string TextOfVerse2() => string.Concat(Bibles.Load(Assert.Single(Bibles.GetTranslationsAsync().Result).Id)!.Verses[1].Segments.Select(s => s.Text));
        public void Put(string name, string text) { var p = Path.Combine([Papers, .. name.Split('/')]); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, text); }
        public string Paper(string name) => File.ReadAllText(Path.Combine([Papers, .. name.Split('/')]));
        public bool Has(string name) => File.Exists(Path.Combine([Papers, .. name.Split('/')]));
    }

    Device New(string name, bool materials = false)
    {
        var root = Path.Combine(_dir, name); Directory.CreateDirectory(root);
        var cfg = new SyncConfig { DeviceName = name, Key = _key, Auto = false };
        var bibles = new LocalBibleStore(Path.Combine(root, "local.db"));
        var sync = new LanSync(new FolderVaults(root, null, "Abgleich"), cfg, Path.Combine(root, "sync.json"), Path.Combine(root, "tmp")) { Bibles = new LocalBibles(bibles) };
        var d = new Device { Root = root, Cfg = cfg, Sync = sync, Bibles = bibles };
        if (materials) sync.Materials = new LocalMaterials(() => d.Papers);
        sync.Start();
        _devices.Add(d);
        return d;
    }

    static string Line(int n) => n % 2 == 0 ? $"Und Boas ging am {n}. Tag hinaus auf das Feld." : $"Da sprach Rut zu ihr am {n}. Abend: Ich will gehen.";
    const string Broken = "Und Boas gin g am 2. Tag hinaus.";
    static ParsedBible Bible(bool old) => new("Meine Bibel", "MB", "de", [.. Enumerable.Range(1, 100).Select(n => new ParsedVerse("GEN", 1 + (n - 1) / 25, 1 + (n - 1) % 25, [new Segment(old && n == 2 ? Broken : Line(n))]))], []);

    static void Sql(Device d, string sql) { using var con = new SqliteConnection("Data Source=" + Path.Combine(d.Root, "local.db")); con.Open(); using var c = con.CreateCommand(); c.CommandText = sql; c.ExecuteNonQuery(); }
    static void OldImport(Device d) { d.Bibles.Save(Bible(old: true), "/x/b.pdf"); Sql(d, "UPDATE translations SET importer=3, made=NULL, renewed=NULL"); }

    static async Task Round(Device from, Device to) => Assert.Null((await from.Sync.SyncWithAsync(to.AsPeer())).Error);

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]    // imported by the new reader in the days before it was noted which import made a text
    public async Task A_Bible_imported_anew_on_one_device_replaces_the_old_import_on_the_other(bool pcAsks, bool beforeNoted)
    {
        Device pc = New("pc"), phone = New("phone");
        OldImport(phone);
        pc.Bibles.Save(Bible(old: false), "/y/b.pdf", new ImportOptions(["/y/b.pdf"]));   // for the first time there: nothing old was replaced on the PC
        if (beforeNoted) Sql(pc, "UPDATE translations SET made=NULL, renewed=NULL");
        await (pcAsks ? Round(pc, phone) : Round(phone, pc));
        Assert.Equal(Line(2), phone.TextOfVerse2());
        Assert.Empty(phone.Bibles.GetOutdated());
        Assert.Equal(Line(2), pc.TextOfVerse2());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_offer_that_an_older_version_did_not_understand_is_made_again_after_its_update(bool pcAsks)
    {
        Device pc = New("pc"), phone = New("phone");
        OldImport(phone);
        pc.Bibles.Save(Bible(old: false), "/y/b.pdf");
        var offer = pc.Sync.Bibles!.Names().Single(LocalBibles.IsRenewed);
        // what both noted while the phone still had the version before
        pc.Cfg.Done["bible|" + phone.Cfg.DeviceId + "|" + offer] = "1";
        phone.Cfg.Done["bible|" + pc.Cfg.DeviceId + "|" + offer] = "1";
        await (pcAsks ? Round(pc, phone) : Round(phone, pc));
        Assert.Equal(Line(2), phone.TextOfVerse2());
    }

    [Fact]
    public async Task Through_the_mailbox_too_after_the_update()
    {
        var cloud = new PathCloudFolder(Path.Combine(_dir, "Cloud"));
        Device pc = New("pc"), phone = New("phone");
        pc.Sync.Cloud = phone.Sync.Cloud = cloud;
        OldImport(phone);
        pc.Bibles.Save(Bible(old: false), "/y/b.pdf");
        await pc.Sync.CloudRoundAsync();
        phone.Cfg.Done["cloud|bible|" + pc.Cfg.DeviceId + "|" + LanSync.BibleFileName(pc.Sync.Bibles!.Names().Single(LocalBibles.IsRenewed))] = "1";
        await phone.Sync.CloudRoundAsync();
        Assert.Equal(Line(2), phone.TextOfVerse2());
    }

    [Fact]
    public async Task A_Bible_that_is_new_over_there_goes_over_once_and_stays_deleted()
    {
        Device pc = New("pc"), phone = New("phone");
        pc.Bibles.Save(Bible(old: false), "/y/b.pdf");
        Assert.Equal(1, (await pc.Sync.SyncWithAsync(phone.AsPeer())).Bibles);
        Assert.Equal(pc.Sync.Bibles!.Names().Order(), phone.Sync.Bibles!.Names().Order());   // the phone knows it has the good text: no second transfer
        Assert.Equal(0, (await pc.Sync.SyncWithAsync(phone.AsPeer())).Bibles);
        phone.Bibles.Remove(phone.Bibles.GetTranslationsAsync().Result.Single().Id);
        await Round(pc, phone); await Round(phone, pc);
        Assert.Empty(phone.Bibles.GetTranslationsAsync().Result);
        Assert.Single(pc.Bibles.GetTranslationsAsync().Result);
    }

    [Fact]
    public async Task Papers_go_both_ways_and_nothing_is_overwritten_or_comes_back()
    {
        Device pc = New("pc", materials: true), phone = New("phone", materials: true);
        pc.Put("Kurs/Lektion ä.pdf", "eins"); pc.Put("gleich.txt", "vom PC"); pc.Put("programm.exe", "nein");
        phone.Put("Bild.png", "zwei"); phone.Put("gleich.txt", "vom Handy");
        var told = new List<string>();
        phone.Sync.MaterialsReceived += told.AddRange;
        await Round(pc, phone);
        for (var i = 0; i < 50 && told.Count == 0; i++) await Task.Delay(50);   // told when the line is closed
        Assert.Equal(["Kurs/Lektion ä.pdf"], told);
        Assert.Equal("eins", phone.Paper("Kurs/Lektion ä.pdf"));
        Assert.Equal("zwei", pc.Paper("Bild.png"));
        Assert.Equal(("vom PC", "vom Handy"), (pc.Paper("gleich.txt"), phone.Paper("gleich.txt")));
        Assert.False(phone.Has("programm.exe"));

        await Round(phone, pc);   // both have seen that both have them
        File.Delete(Path.Combine(phone.Papers, "Bild.png"));
        await Round(pc, phone); await Round(phone, pc);
        Assert.False(phone.Has("Bild.png"));
        Assert.True(pc.Has("Bild.png"));
    }

    [Fact]
    public async Task Papers_stay_where_they_are_unless_both_devices_want_them()
    {
        Device pc = New("pc", materials: true), phone = New("phone");
        pc.Put("a.pdf", "eins");
        await Round(pc, phone); await Round(phone, pc);
        Assert.False(phone.Has("a.pdf"));
        phone.Sync.Materials = new LocalMaterials(() => phone.Papers);   // switched on later
        await Round(phone, pc);
        Assert.Equal("eins", phone.Paper("a.pdf"));
    }

    [Theory]
    [InlineData("../a.pdf")]
    [InlineData("/etc/a.pdf")]
    [InlineData("C:/a.pdf")]
    [InlineData("a\\..\\b.pdf")]
    [InlineData("x/../../a.pdf")]
    [InlineData(".versteckt/a.pdf")]
    [InlineData("a.exe")]
    [InlineData("")]
    public async Task A_name_from_another_device_never_leaves_the_folder(string name)
    {
        Assert.False(LocalMaterials.IsSafe(name));
        Assert.False(await new LocalMaterials(() => Path.Combine(_dir, "in")).ImportAsync(name, [1]));
    }
}
