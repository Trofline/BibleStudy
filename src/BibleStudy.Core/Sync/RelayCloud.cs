using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static BibleStudy.Core.Loc;

namespace BibleStudy.Core.Sync;

/// <summary>
/// The mailbox of the sync on the internet: the BibleStudy relay (relay/src/index.js, a Cloudflare Worker) keeps a box for each sync group, so the
/// devices need neither be on at the same time nor in the same network. It works like a cloud folder (<see cref="ICloudFolder"/>), but everything is
/// sealed here before it leaves the device, with a key made from the pairing code (AES-GCM): the relay sees neither the content nor the names of the
/// vaults, and the box itself is named by a hash of the code, so the relay never learns the code either.
/// A box holds at most 50 MB; it is deleted 90 days after it was last used, together with the recovery code (see <see cref="RecoveryCode"/>).
/// </summary>
public sealed class RelayCloudFolder : ICloudFolder
{
    readonly HttpClient _http;
    readonly string _box;
    readonly byte[] _key;
    readonly byte[] _fileKey;
    readonly byte[] _pairing;
    List<Entry>? _list;
    DateTime _listAt;
    long _used, _quota = long.MaxValue;

    sealed record Entry(string Device, string Id, string Name, DateTimeOffset Modified, long Size);

    /// <param name="server">the address of the relay (https://…; a wss:// address of "Study together" is taken as https://)</param>
    /// <param name="pairingKey">the 16 bytes of the pairing code</param>
    public RelayCloudFolder(string server, byte[] pairingKey, HttpClient? http = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        Server = HttpAddress(server);
        _pairing = [.. pairingKey];
        _box = Hex(HMACSHA256.HashData(pairingKey, "biblestudy-cloud-box"u8.ToArray()));
        _key = HMACSHA256.HashData(pairingKey, "biblestudy-cloud-data"u8.ToArray());
        _fileKey = HMACSHA256.HashData(pairingKey, "biblestudy-cloud-file"u8.ToArray());
    }

    /// <summary>The relay as https:// (or http:// for a test), without a slash at the end.</summary>
    public string Server { get; }

    public static string HttpAddress(string server)
    {
        var s = server.Trim().TrimEnd('/');
        if (s.StartsWith("wss://", StringComparison.OrdinalIgnoreCase)) return "https://" + s[6..];
        if (s.StartsWith("ws://", StringComparison.OrdinalIgnoreCase)) return "http://" + s[5..];
        return s;
    }

    public string Label => L("BibleStudy-Server (Internet)");

    /// <summary>What the box holds, and how much it may hold (known after the first look).</summary>
    public (long Used, long Quota) Usage => (_used, _quota);

    string BoxUrl => Server + "/s/" + _box;

    /// <summary>The name of a file on the relay: made from the device and the name, so the relay does not learn the name.</summary>
    string FileId(string device, string name) =>
        Hex(HMACSHA256.HashData(_fileKey, Encoding.UTF8.GetBytes(device + "\n" + name)))[..32];

    static string Hex(byte[] b) => Convert.ToHexString(b).ToLowerInvariant();

    /// <summary>A device's id goes over as it is (a random id, nothing personal), so it must be of the letters the relay takes.</summary>
    static bool IsDevice(string device) => device.Length is >= 8 and <= 64 && device.All(char.IsAsciiLetterOrDigit);

    public async Task<IReadOnlyList<string>> DevicesAsync() =>
        [.. (await ListAsync(true)).Select(e => e.Device).Distinct(StringComparer.Ordinal)];

    public async Task<IReadOnlyList<CloudFile>> FilesAsync(string device) =>
        [.. (await ListAsync(false)).Where(e => e.Device == device).Select(e => new CloudFile(e.Name, e.Modified, e.Size))];

    /// <summary>
    /// The list of the box. One look at the devices asks the relay; the files of each device in the same round come from that answer
    /// (each request counts against the free daily limit of the relay).
    /// </summary>
    async Task<List<Entry>> ListAsync(bool fresh)
    {
        if (!fresh && _list is { } had && DateTime.UtcNow - _listAt < TimeSpan.FromMinutes(1)) return had;
        var json = await Call(() => _http.GetAsync(BoxUrl), r => r.Content.ReadAsByteArrayAsync());
        var list = new List<Entry>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("used", out var u) && u.TryGetInt64(out var used)) _used = used;
            if (root.TryGetProperty("quota", out var q) && q.TryGetInt64(out var quota)) _quota = quota;
            foreach (var f in root.GetProperty("files").EnumerateArray())
            {
                var dev = f.GetProperty("d").GetString() ?? "";
                var id = f.GetProperty("f").GetString() ?? "";
                // a name that does not open with this key (another group cannot write here, but a broken upload could be there): left out
                if (OpenName(f.GetProperty("m").GetString() ?? "", dev) is not { } name || FileId(dev, name) != id) continue;
                list.Add(new Entry(dev, id, name, DateTimeOffset.FromUnixTimeMilliseconds(f.GetProperty("t").GetInt64()), f.GetProperty("s").GetInt64()));
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new IOException(L("Der Server hat unverständlich geantwortet."), ex);
        }
        _list = list; _listAt = DateTime.UtcNow;
        return list;
    }

    public async Task DownloadAsync(string device, string name, string localPath)
    {
        var sealedData = await Call(() => _http.GetAsync(BoxUrl + "/f/" + device + "/" + FileId(device, name)), r => r.Content.ReadAsByteArrayAsync());
        var plain = Open(sealedData, Aad("data", device, name)) ?? throw new InvalidDataException(L("Eine Kopie auf dem Server ließ sich nicht entschlüsseln."));
        await File.WriteAllBytesAsync(localPath, plain);
    }

    public async Task UploadAsync(string device, string name, string localPath)
    {
        if (!IsDevice(device)) throw new IOException("device id");
        var sealedData = Seal(await File.ReadAllBytesAsync(localPath), Aad("data", device, name));
        var id = FileId(device, name);
        // the relay would refuse it; asked first, because a refused upload may only show as a broken connection
        var old = _list?.FirstOrDefault(e => e.Device == device && e.Id == id)?.Size ?? 0;
        if (_used - old + sealedData.Length > _quota) throw new IOException(Full());
        var meta = Convert.ToBase64String(Seal(Encoding.UTF8.GetBytes(name), Aad("meta", device, ""))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        await Call(() =>
        {
            var req = new HttpRequestMessage(HttpMethod.Put, BoxUrl + "/f/" + device + "/" + id) { Content = new ByteArrayContent(sealedData) };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            req.Headers.Add("x-meta", meta);
            return _http.SendAsync(req);
        }, r => Task.FromResult(0));
        _used += sealedData.Length - old;
        if (_list is { } list)
        {
            list.RemoveAll(e => e.Device == device && e.Id == id);
            list.Add(new Entry(device, id, name, DateTimeOffset.UtcNow, sealedData.Length));
        }
    }

    string Full() => L("Der Speicher für deine Geräte im Internet ist voll ({0} MB). Im selben WLAN oder über einen eigenen Cloud-Ordner geht es weiter.",
        (_quota / (1024 * 1024)).ToString(CultureInfo.CurrentCulture));

    /// <summary>One request; what goes wrong on the way is an <see cref="IOException"/> (the sync reports it and tries again later).</summary>
    async Task<T> Call<T>(Func<Task<HttpResponseMessage>> send, Func<HttpResponseMessage, Task<T>> read)
    {
        try
        {
            using var r = await send();
            if (r.StatusCode == HttpStatusCode.RequestEntityTooLarge) throw new IOException(Full());
            if ((int)r.StatusCode == 429 || r.StatusCode == HttpStatusCode.ServiceUnavailable)
                throw new IOException(L("Der Server hat für heute genug Anfragen bekommen. Morgen geht es weiter; im selben WLAN geht es sofort."));
            if (!r.IsSuccessStatusCode) throw new IOException(L("Der Server antwortet nicht wie erwartet ({0}).", (int)r.StatusCode));
            return await read(r);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new IOException(L("Der Server ist gerade nicht erreichbar."), ex);
        }
    }

    // ---- the recovery code ---------------------------------------------------------------------------------------------------

    /// <summary>When the recovery code of the group was made, and on which device.</summary>
    public sealed record RecoveryNote(DateTimeOffset Made, string Device);

    /// <summary>
    /// Makes a new recovery code for this group and gives it back (to be shown once and written down). The relay keeps the pairing code sealed with it;
    /// the box links to the new slot, and the relay deletes the slot of the old code at that moment, so the old code stops working.
    /// </summary>
    public async Task<byte[]> MakeRecoveryAsync(string deviceName)
    {
        var code = RecoveryCode.New();
        var slot = RecoveryCode.Slot(code);
        var sealedKey = RecoveryCode.Seal(code, _pairing);
        await Call(() => _http.PutAsync(Server + "/k/" + slot, new ByteArrayContent(sealedKey)), r => Task.FromResult(0));
        var note = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object> { ["t"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ["d"] = deviceName });
        await Call(() =>
        {
            var req = new HttpRequestMessage(HttpMethod.Put, BoxUrl + "/recovery") { Content = new ByteArrayContent(Seal(note, Aad("recovery", "", ""))) };
            req.Headers.Add("x-slot", slot);
            return _http.SendAsync(req);
        }, r => Task.FromResult(0));
        return code;
    }

    /// <summary>The note of the group's recovery code, or null when there is none (never made, or deleted with the box after 90 days).</summary>
    public async Task<RecoveryNote?> RecoveryNoteAsync()
    {
        var data = await CallOrMissing(() => _http.GetAsync(BoxUrl + "/recovery"));
        if (data is null || Open(data, Aad("recovery", "", "")) is not { } plain) return null;
        try
        {
            using var doc = JsonDocument.Parse(plain);
            return new RecoveryNote(DateTimeOffset.FromUnixTimeMilliseconds(doc.RootElement.GetProperty("t").GetInt64()), doc.RootElement.GetProperty("d").GetString() ?? "");
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    /// <summary>Deletes the whole box with its recovery code at once (a new pairing code: the old one, perhaps on a lost device, reaches nothing any more).</summary>
    public Task DeleteAllAsync() => Call(() => _http.DeleteAsync(BoxUrl), r => Task.FromResult(0));

    /// <summary>The pairing code (16 bytes) that a recovery code opens, or null when the relay has no slot for it (replaced, or gone after 90 days).</summary>
    public static async Task<byte[]?> RecoverAsync(string server, byte[] code, HttpClient? http = null)
    {
        var f = new RelayCloudFolder(server, new byte[16], http);
        var data = await f.CallOrMissing(() => f._http.GetAsync(f.Server + "/k/" + RecoveryCode.Slot(code)));
        return data is null ? null : RecoveryCode.Open(code, data) is { Length: 16 } key ? key : null;
    }

    /// <summary>Like <see cref="Call"/>, but null for "not there" (404).</summary>
    async Task<byte[]?> CallOrMissing(Func<Task<HttpResponseMessage>> send)
    {
        var missing = false;
        var data = await Call(async () =>
        {
            var r = await send();
            if (r.StatusCode != HttpStatusCode.NotFound) return r;
            missing = true; r.Dispose();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([]) };
        }, r => r.Content.ReadAsByteArrayAsync());
        return missing ? null : data;
    }

    static byte[] Aad(string what, string device, string name) => Encoding.UTF8.GetBytes("biblestudy-cloud1\n" + what + "\n" + device + "\n" + name);

    /// <summary>nonce (12) + tag (16) + ciphertext</summary>
    byte[] Seal(byte[] plain, byte[] aad)
    {
        var output = new byte[28 + plain.Length];
        var nonce = output.AsSpan(0, 12);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(nonce, plain, output.AsSpan(28), output.AsSpan(12, 16), aad);
        return output;
    }

    byte[]? Open(byte[] data, byte[] aad)
    {
        if (data.Length < 28) return null;
        var plain = new byte[data.Length - 28];
        try
        {
            using var aes = new AesGcm(_key, 16);
            aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain, aad);
            return plain;
        }
        catch (CryptographicException) { return null; }
    }

    string? OpenName(string meta, string device)
    {
        try
        {
            var b64 = meta.Replace('-', '+').Replace('_', '/');
            b64 += new string('=', (4 - b64.Length % 4) % 4);
            return Open(Convert.FromBase64String(b64), Aad("meta", device, "")) is { } plain ? Encoding.UTF8.GetString(plain) : null;
        }
        catch (FormatException) { return null; }
    }
}
