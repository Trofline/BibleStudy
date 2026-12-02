using System.Net;
using System.Text;
using System.Text.Json;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;
using BibleStudy.Core.Sync;
using Xunit;

namespace BibleStudy.Tests;

/// <summary>
/// The sync through the mailbox on the internet (the BibleStudy relay): two devices that never see each other. The relay is played here by
/// <see cref="FakeRelay"/>, which keeps what it gets as relay/src/index.js does. With the variable BIBLESTUDY_TEST_RELAY (for example
/// http://127.0.0.1:8787 of "npx wrangler dev") the tests go to that relay instead.
/// </summary>
public class RelayCloudTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs_relay_" + Guid.NewGuid().ToString("N"));
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    static readonly string? RealRelay = Environment.GetEnvironmentVariable("BIBLESTUDY_TEST_RELAY");

    /// <summary>What relay/src/index.js does with the boxes, in memory.</summary>
    sealed class FakeRelay : HttpMessageHandler
    {
        public readonly Dictionary<string, (string Meta, byte[] Data, long T)> Files = [];
        public readonly Dictionary<string, byte[]> Slots = [];                       // the recovery codes: slot → sealed pairing code
        public readonly Dictionary<string, (string Slot, byte[] Note)> Recovery = [];  // box → its slot and note
        public long Quota = 50L * 1024 * 1024;
        public int Requests;

        static HttpResponseMessage Status(HttpStatusCode code, byte[]? data = null) => new(code) { Content = data is null ? new StringContent("{}") : new ByteArrayContent(data) };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            var path = request.RequestUri!.AbsolutePath;
            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);   // s, box[, f, dev, id]  or  k, slot  or  s, box, recovery
            Assert.Matches("^[0-9a-f]{64}$", parts[1]);
            if (parts[0] == "k")
            {
                if (request.Method == HttpMethod.Get) return Slots.TryGetValue(parts[1], out var k) ? Status(HttpStatusCode.OK, k) : Status(HttpStatusCode.NotFound);
                Assert.Equal(HttpMethod.Put, request.Method);
                if (Slots.ContainsKey(parts[1])) return Status(HttpStatusCode.Conflict);
                var sealedKey = await request.Content!.ReadAsByteArrayAsync(ct);
                Assert.InRange(sealedKey.Length, 1, 256);
                Slots[parts[1]] = sealedKey;
                return Status(HttpStatusCode.OK);
            }
            Assert.Equal("s", parts[0]);
            if (parts.Length == 2 && request.Method == HttpMethod.Delete)
            {
                foreach (var k in Files.Keys.Where(k => k.StartsWith(parts[1] + "/")).ToList()) Files.Remove(k);
                if (Recovery.Remove(parts[1], out var gone)) Slots.Remove(gone.Slot);
                return Status(HttpStatusCode.OK);
            }
            if (parts.Length == 3 && parts[2] == "recovery")
            {
                if (request.Method == HttpMethod.Get) return Recovery.TryGetValue(parts[1], out var rec) ? Status(HttpStatusCode.OK, rec.Note) : Status(HttpStatusCode.NotFound);
                var slot = request.Headers.GetValues("x-slot").Single();
                Assert.Matches("^[0-9a-f]{64}$", slot);
                if (Recovery.TryGetValue(parts[1], out var old) && old.Slot != slot) Slots.Remove(old.Slot);
                Recovery[parts[1]] = (slot, await request.Content!.ReadAsByteArrayAsync(ct));
                return Status(HttpStatusCode.OK);
            }
            long Used(string? except = null) => Files.Where(f => f.Key.StartsWith(parts[1] + "/") && f.Key != except).Sum(f => (long)f.Value.Data.Length);
            if (parts.Length == 2 && request.Method == HttpMethod.Get)
            {
                var files = Files.Where(f => f.Key.StartsWith(parts[1] + "/")).Select(f =>
                {
                    var k = f.Key.Split('/');
                    return new { d = k[1], f = k[2], m = f.Value.Meta, s = f.Value.Data.Length, t = f.Value.T };
                });
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { files, used = Used(), quota = Quota })) };
            }
            Assert.Equal(5, parts.Length);
            Assert.Matches("^[0-9A-Za-z]{8,64}$", parts[3]);
            Assert.Matches("^[0-9a-f]{32}$", parts[4]);
            var key = string.Join('/', parts[1], parts[3], parts[4]);
            if (request.Method == HttpMethod.Get)
                return Files.TryGetValue(key, out var file) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(file.Data) } : new HttpResponseMessage(HttpStatusCode.NotFound);
            var data = await request.Content!.ReadAsByteArrayAsync(ct);
            if (Used(key) + data.Length > Quota) return new HttpResponseMessage(HttpStatusCode.RequestEntityTooLarge);
            Files[key] = (request.Headers.GetValues("x-meta").Single(), data, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Files.Count);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
        }
    }

    readonly FakeRelay _relay = new();

    RelayCloudFolder Folder(string key) => RealRelay is { } url
        ? new RelayCloudFolder(url, SyncCode.Decode(key)!)
        : new RelayCloudFolder("wss://relay.example", SyncCode.Decode(key)!, new HttpClient(_relay));

    sealed class Device
    {
        public string Root; public LanSync Sync;
        public Device(string root, string name, string key, ICloudFolder net)
        {
            Root = root; Directory.CreateDirectory(root);
            var cfg = new SyncConfig { DeviceName = name, Key = key, Auto = false };
            Sync = new LanSync(new FolderVaults(root, null, "Abgleich"), cfg, Path.Combine(root, "sync.json"), Path.Combine(root, "tmp")) { Net = net };
        }
        public VaultStore Vault(string name = "Standard") => new(Path.Combine(Root, "vaults", name, "vault.db"), name);
    }

    static VerseRef R(int v) => new("JHN", 1, v);

    [Fact]
    public async Task Changes_travel_through_the_internet_without_both_being_on()
    {
        var key = SyncCode.NewKey();
        var pc = new Device(Path.Combine(_dir, "pc"), "PC", key, Folder(key));
        var phone = new Device(Path.Combine(_dir, "phone"), "iPhone", key, Folder(key));

        pc.Vault().SetNote(R(1), "vom PC");
        Assert.Null((await pc.Sync.NetRoundAsync())!.Error);
        var r = await phone.Sync.NetRoundAsync();
        Assert.Null(r!.Error);
        Assert.Equal("PC", r.PeerName);
        Assert.Equal("vom PC", phone.Vault().GetNotes().Single().Text);
        await pc.Sync.NetRoundAsync();

        phone.Vault().SetNote(R(2), "vom Handy");
        await phone.Sync.NetRoundAsync();
        pc.Vault().SetNote(R(1), "");
        pc.Vault().SetNote(R(3), "noch vom PC");
        await pc.Sync.NetRoundAsync();
        await phone.Sync.NetRoundAsync();
        await pc.Sync.NetRoundAsync();

        foreach (var d in new[] { pc, phone })
            Assert.Equal([2, 3], d.Vault().GetNotes().Select(n => n.Ref.Verse).Order());
    }

    [Fact]
    public async Task The_relay_sees_neither_the_code_nor_names_nor_content()
    {
        if (RealRelay is not null) return;
        var key = SyncCode.NewKey();
        var pc = new Device(Path.Combine(_dir, "pc"), "Mein Arbeitszimmer", key, Folder(key));
        pc.Vault("Geheimer Vault").SetNote(R(1), "Ganz persönliche Notiz");
        Assert.Null((await pc.Sync.NetRoundAsync())!.Error);

        Assert.Equal(2, _relay.Files.Count);   // the vault and the device's name
        foreach (var (path, file) in _relay.Files)
        {
            var all = path + file.Meta + Encoding.Latin1.GetString(file.Data);
            foreach (var secret in new[] { key, "Geheimer", "Arbeitszimmer", "persönliche", "SQLite format" })
                Assert.DoesNotContain(secret, all, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Another_group_sees_nothing_of_it()
    {
        var mine = SyncCode.NewKey();
        var pc = new Device(Path.Combine(_dir, "pc"), "PC", mine, Folder(mine));
        pc.Vault().SetNote(R(1), "meins");
        await pc.Sync.NetRoundAsync();

        var other = SyncCode.NewKey();
        var stranger = new Device(Path.Combine(_dir, "x"), "X", other, Folder(other));
        Assert.Empty(await Folder(other).DevicesAsync());
        var r = await stranger.Sync.NetRoundAsync();
        Assert.Equal(0, r!.Changed);
        Assert.Empty(stranger.Vault().GetNotes());
    }

    [Fact]
    public async Task A_round_without_changes_costs_one_request_and_sends_nothing()
    {
        if (RealRelay is not null) return;
        var key = SyncCode.NewKey();
        var pc = new Device(Path.Combine(_dir, "pc"), "PC", key, Folder(key));
        var phone = new Device(Path.Combine(_dir, "phone"), "iPhone", key, Folder(key));
        pc.Vault().SetNote(R(1), "eins");
        await pc.Sync.NetRoundAsync();
        await phone.Sync.NetRoundAsync();
        await pc.Sync.NetRoundAsync();

        var before = _relay.Requests;
        var r = await pc.Sync.NetRoundAsync();
        Assert.Equal(0, r!.Sent);
        Assert.Equal(1, _relay.Requests - before);
    }

    [Fact]
    public async Task A_full_box_is_reported_not_thrown()
    {
        if (RealRelay is not null) return;
        _relay.Quota = 100;
        var key = SyncCode.NewKey();
        var pc = new Device(Path.Combine(_dir, "pc"), "PC", key, Folder(key));
        pc.Vault().SetNote(R(1), "eins");
        var r = await pc.Sync.NetRoundAsync();
        Assert.NotNull(r!.Error);
        Assert.Contains("voll", r.Error);
    }

    [Fact]
    public void The_address_of_study_together_is_taken_as_https()
    {
        Assert.Equal("https://biblestudy-relay.example.workers.dev", RelayCloudFolder.HttpAddress("wss://biblestudy-relay.example.workers.dev/"));
        Assert.Equal("http://127.0.0.1:8787", RelayCloudFolder.HttpAddress("ws://127.0.0.1:8787"));
        Assert.Equal("https://x.example", RelayCloudFolder.HttpAddress(" https://x.example "));
    }

    [Fact]
    public void The_setting_is_kept()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "sync.json");
        Assert.True(new SyncConfig().Net);
        new SyncConfig { Net = false }.Save(path);
        Assert.False(SyncConfig.Load(path).Net);
    }

    // ---- the recovery code ---------------------------------------------------------------------------------------------------

    HttpClient Http() => RealRelay is null ? new HttpClient(_relay) : new HttpClient();
    string Server => RealRelay ?? "wss://relay.example";

    [Fact]
    public async Task A_recovery_code_brings_everything_back_to_a_new_device()
    {
        var key = SyncCode.NewKey();
        var pc = new Device(Path.Combine(_dir, "pc"), "PC", key, Folder(key));
        pc.Vault().SetNote(R(1), "nicht verlieren");
        Assert.Null((await pc.Sync.NetRoundAsync())!.Error);
        Assert.Null(await Folder(key).RecoveryNoteAsync());
        var code = await Folder(key).MakeRecoveryAsync("PC");
        var note = await Folder(key).RecoveryNoteAsync();
        Assert.Equal("PC", note!.Device);

        // all devices are gone; on a new one, only the code written on paper is left
        var typed = RecoveryCode.Pretty(code).ToLowerInvariant().Replace("-", " ");
        var found = await RelayCloudFolder.RecoverAsync(Server, RecoveryCode.Parse(typed)!, Http());
        Assert.Equal(key, SyncCode.Encode(found!));
        var fresh = new Device(Path.Combine(_dir, "neu"), "Neues Handy", key, Folder(key));
        Assert.Null((await fresh.Sync.NetRoundAsync())!.Error);
        Assert.Equal("nicht verlieren", fresh.Vault().GetNotes().Single().Text);
    }

    [Fact]
    public async Task A_new_recovery_code_makes_the_old_one_invalid()
    {
        var key = SyncCode.NewKey();
        var first = await Folder(key).MakeRecoveryAsync("PC");
        var second = await Folder(key).MakeRecoveryAsync("Handy");
        Assert.Null(await RelayCloudFolder.RecoverAsync(Server, first, Http()));
        Assert.Equal(SyncCode.Decode(key), await RelayCloudFolder.RecoverAsync(Server, second, Http()));
        Assert.Equal("Handy", (await Folder(key).RecoveryNoteAsync())!.Device);
        Assert.Null(await RelayCloudFolder.RecoverAsync(Server, RecoveryCode.New(), Http()));   // a code that was never made
    }

    [Fact]
    public async Task A_new_pairing_code_deletes_the_old_box_and_its_recovery_code()
    {
        var key = SyncCode.NewKey();
        var pc = new Device(Path.Combine(_dir, "pc"), "PC", key, Folder(key));
        pc.Vault().SetNote(R(1), "eins");
        await pc.Sync.NetRoundAsync();
        var code = await Folder(key).MakeRecoveryAsync("PC");

        await Folder(key).DeleteAllAsync();   // "device lost"
        Assert.Empty(await Folder(key).DevicesAsync());
        Assert.Null(await Folder(key).RecoveryNoteAsync());
        Assert.Null(await RelayCloudFolder.RecoverAsync(Server, code, Http()));
    }

    [Fact]
    public async Task The_relay_learns_neither_the_recovery_code_nor_the_pairing_code()
    {
        if (RealRelay is not null) return;
        var key = SyncCode.NewKey();
        var code = await Folder(key).MakeRecoveryAsync("Mein Arbeitszimmer");
        var everything = string.Join("|", _relay.Slots.Select(s => s.Key + Convert.ToHexString(s.Value)))
            + string.Join("|", _relay.Recovery.Select(r => r.Key + r.Value.Slot + Convert.ToHexString(r.Value.Note) + Encoding.Latin1.GetString(r.Value.Note)));
        foreach (var secret in new[] { key, SyncCode.Encode(code), Convert.ToHexString(code), Convert.ToHexString(SyncCode.Decode(key)!), "Arbeitszimmer" })
            Assert.DoesNotContain(secret, everything, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_recovery_code_is_never_taken_for_a_pairing_code()
    {
        var code = RecoveryCode.New();
        var pretty = RecoveryCode.Pretty(code);
        Assert.Equal(39, pretty.Length);   // 32 letters in groups of four
        Assert.Equal(code, RecoveryCode.Parse(pretty));
        Assert.Null(SyncCode.Parse(pretty));
        Assert.Null(RecoveryCode.Parse(SyncCode.Pretty(SyncCode.NewKey())));
        Assert.Null(RecoveryCode.Parse("kein Code"));
    }
}
