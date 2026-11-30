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
        public long Quota = 50L * 1024 * 1024;
        public int Requests;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            var path = request.RequestUri!.AbsolutePath;
            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);   // s, box[, f, dev, id]
            Assert.Equal("s", parts[0]);
            Assert.Matches("^[0-9a-f]{64}$", parts[1]);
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
}
