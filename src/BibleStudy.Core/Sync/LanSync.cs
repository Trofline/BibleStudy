using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BibleStudy.Core.Storage;

namespace BibleStudy.Core.Sync;

/// <summary>Another device of the same group that was seen in the network.</summary>
public sealed record SyncPeer(string Id, string Name, IPAddress Address, int Port, DateTime Seen);

/// <summary>The outcome of one comparison. Changed = vaults that got something new here, Sent = vaults handed over, Error = what went wrong (null = all well),
/// Bibles = whole translations that came over or went over (see <see cref="ISyncBibles"/>).</summary>
public sealed record SyncReport(string PeerName, int Changed, int Sent, string? Error, int Bibles = 0);

/// <summary>
/// Compares the vaults of the user's own devices in the same network, without an account and without a server in between.
/// Devices find each other by a short broadcast (it carries only a tag that is made from the pairing code and a port), connect directly and talk over
/// an encrypted channel whose key is made from the pairing code: a device without the code cannot take part.
/// Each side sends a consistent copy of a vault that differs and the other side merges it (<see cref="VaultStore.MergeFrom"/>: nothing is deleted or
/// overwritten, where both differ both are kept). The fingerprint seen after the last comparison is remembered, so an unchanged vault is not sent again.
/// </summary>
public sealed class LanSync : IDisposable
{
    public const int DiscoveryPort = 47821;
    /// <summary>The port of the direct connection (another one when it is taken). It is in the pairing address, so that a device that cannot hear the call-out (an iPhone may not receive broadcasts) still finds the other.</summary>
    public const int DataPort = 47822;
    /// <summary>How often the devices in reach are asked even without a change here.</summary>
    public static TimeSpan PollEvery = TimeSpan.FromSeconds(20);
    const byte MsgList = 1, MsgGet = 2, MsgData = 3, MsgPut = 4, MsgOk = 5, MsgNone = 6, MsgGetBible = 7, MsgBible = 8, MsgPutBible = 9;
    const int MaxFrame = 512 * 1024 * 1024;

    readonly ISyncVaults _vaults;
    readonly SyncConfig _cfg;
    readonly string _cfgPath;
    readonly string _tmp;
    readonly ConcurrentDictionary<string, SyncPeer> _peers = new();
    readonly ConcurrentDictionary<string, DateTime> _tried = new();
    /// <summary>Devices and addresses whose last comparison failed, and when (the regular look leaves them out for two minutes).</summary>
    readonly ConcurrentDictionary<string, DateTime> _failed = new();
    readonly SemaphoreSlim _mergeGate = new(1, 1);
    CancellationTokenSource? _cts;
    TcpListener? _tcp;
    UdpClient? _udp;

    public LanSync(ISyncVaults vaults, SyncConfig cfg, string configPath, string tempDir)
    {
        _vaults = vaults; _cfg = cfg; _cfgPath = configPath; _tmp = tempDir;
    }

    /// <summary>The imported translations of this device (null = none go over). Only sent to a device that lists its own, so an older version is never asked.</summary>
    public ISyncBibles? Bibles { get; set; }

    /// <summary>Whole translations that came from another device (their names).</summary>
    public event Action<IReadOnlyList<string>>? BiblesReceived;

    ISyncBibles? ActiveBibles => _cfg.Bibles ? Bibles : null;

    /// <summary>
    /// The files of the materials folder (null = they stay here). They only go from device to device in the same network, never into a mailbox (too big for it),
    /// and only when both devices list theirs.
    /// </summary>
    public ISyncBibles? Materials { get; set; }

    /// <summary>Files of the materials that came from another device.</summary>
    public event Action<IReadOnlyList<string>>? MaterialsReceived;

    /// <summary>In the messages a file of the materials is told from a translation by this (never sent to a device that does not list materials).</summary>
    const string MaterialPrefix = "material\u001f";

    static bool IsMaterial(string name, out string inner)
    {
        inner = name.StartsWith(MaterialPrefix, StringComparison.Ordinal) ? name[MaterialPrefix.Length..] : name;
        return inner.Length != name.Length;
    }

    /// <summary>Files a device could not take (its storage is full, say): not offered again until the next start.</summary>
    readonly ConcurrentDictionary<string, bool> _refused = new();

    public int Port { get; private set; }
    public bool Running => _cts is not null;
    public IReadOnlyCollection<SyncPeer> Peers => [.. _peers.Values.Where(p => p.Seen > DateTime.UtcNow.AddMinutes(-2))];

    /// <summary>Vaults that got something new from another device (the program shows it).</summary>
    public event Action<IReadOnlyList<string>>? VaultsChanged;
    /// <summary>A comparison with a device is over.</summary>
    public event Action<SyncReport>? Finished;
    /// <summary>A device with the same code reached this one (its name): it compares from its side.</summary>
    public event Action<string>? Contacted;

    // ---- start and stop -------------------------------------------------------------------------------------------------

    public void Start()
    {
        if (_cts is not null || _cfg.KeyBytes is null) return;
        try { if (Directory.Exists(_tmp)) Directory.Delete(_tmp, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* leftovers of a crash */ }
        Directory.CreateDirectory(_tmp);
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        if (OperatingSystem.IsBrowser()) { _ = KeepRunning(WatchLoop, ct); return; }   // a page has no local network: only the way over the internet
        try { _tcp = new TcpListener(IPAddress.Any, DataPort); _tcp.Start(); }
        catch (SocketException) { _tcp = new TcpListener(IPAddress.Any, 0); _tcp.Start(); }
        Port = ((IPEndPoint)_tcp.LocalEndpoint).Port;
        try
        {
            _udp = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
            _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udp.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
            _ = Task.Run(() => ListenLoop(_udp, ct));
        }
        catch (SocketException) { _udp?.Dispose(); _udp = null; }   // no discovery: the other device can still find us
        _ = Task.Run(() => AcceptLoop(_tcp, ct));
        _ = KeepRunning(AnnounceLoop, ct);
        _ = KeepRunning(HostLoop, ct);
        _ = KeepRunning(WatchLoop, ct);
    }

    /// <summary>A loop that ends by an error would end the sync silently until the next start: the error is noted and the loop begins again.</summary>
    static Task KeepRunning(Func<CancellationToken, Task> loop, CancellationToken ct) => Task.Run(async () =>
    {
        while (!ct.IsCancellationRequested)
        {
            try { await loop(ct); return; }
            catch (Exception ex) when (!ct.IsCancellationRequested) { LogBook.Current?.Write(ex); }
            catch (Exception) { return; }   // stopped meanwhile
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { return; }
        }
    });

    public void Stop()
    {
        var cts = _cts; _cts = null;
        if (cts is null) return;
        cts.Cancel();
        try { _tcp?.Stop(); } catch (SocketException) { }
        try { _udp?.Dispose(); } catch (ObjectDisposedException) { }
        _tcp = null; _udp = null; _peers.Clear();
    }

    public void Dispose() => Stop();

    // ---- finding each other ---------------------------------------------------------------------------------------------

    string Tag() => Convert.ToHexString(HMACSHA256.HashData(_cfg.KeyBytes!, "tag"u8.ToArray()), 0, 8);

    byte[] Packet() => Encoding.UTF8.GetBytes($"BSYNC1|{Tag()}|{Port}|{_cfg.DeviceId}|{_cfg.DeviceName.Replace('|', ' ')}");

    async Task AnnounceLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            Announce();
            try { await Task.Delay(TimeSpan.FromSeconds(25), ct); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Calls out to the network once (all the networks the device is in).</summary>
    public void Announce()
    {
        var udp = _udp;
        if (udp is null || _cfg.KeyBytes is null) return;
        var data = Packet();
        var targets = new HashSet<IPAddress> { IPAddress.Broadcast };
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask is null) continue;
                    var a = ua.Address.GetAddressBytes(); var m = ua.IPv4Mask.GetAddressBytes();
                    var b = new byte[4];
                    for (var i = 0; i < 4; i++) b[i] = (byte)(a[i] | ~m[i]);
                    targets.Add(new IPAddress(b));
                }
            }
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException or SocketException) { /* the plain broadcast has to do */ }
        foreach (var t in targets)
            try { udp.Send(data, data.Length, new IPEndPoint(t, DiscoveryPort)); } catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { }
    }

    async Task ListenLoop(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult r;
            try { r = await udp.ReceiveAsync(ct); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { return; } continue; }
            try { OnPacket(r); } catch (Exception ex) when (ex is FormatException or ArgumentException or SocketException) { /* not ours */ }
        }
    }

    void OnPacket(UdpReceiveResult r)
    {
        if (_cfg.KeyBytes is null) return;
        var parts = Encoding.UTF8.GetString(r.Buffer).Split('|');
        if (parts.Length < 5 || parts[0] != "BSYNC1" || parts[1] != Tag() || parts[3] == _cfg.DeviceId) return;
        if (!int.TryParse(parts[2], out var port) || port is < 1 or > 65535) return;
        var known = _peers.ContainsKey(parts[3]);
        var peer = new SyncPeer(parts[3], parts[4], r.RemoteEndPoint.Address, port, DateTime.UtcNow);
        _peers[peer.Id] = peer;
        if (!known) try { var d = Packet(); _udp?.Send(d, d.Length, new IPEndPoint(peer.Address, DiscoveryPort)); } catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { }   // so it finds us at once
        // of two devices the one with the higher id starts the comparison; every two minutes at the most
        if (!_cfg.Auto || string.CompareOrdinal(_cfg.DeviceId, peer.Id) <= 0) return;
        if (_tried.TryGetValue(peer.Id, out var last) && DateTime.UtcNow - last < TimeSpan.FromMinutes(2)) return;
        _tried[peer.Id] = DateTime.UtcNow;
        _ = Task.Run(() => SyncWithAsync(peer));
    }

    // ---- at once after a change -------------------------------------------------------------------------------------------
    readonly Dictionary<string, DateTime> _stamps = new(StringComparer.OrdinalIgnoreCase);
    long _changedAt;   // ticks of the first change that is not sent yet (0 = none)
    int _running;

    /// <summary>Something was changed here (or the app came to the front): the devices that can be reached get it in a moment.</summary>
    public void Nudge() => Interlocked.Exchange(ref _changedAt, DateTime.UtcNow.AddSeconds(-10).Ticks);

    /// <summary>Looks every few seconds whether a vault was written; three seconds after the last change the devices in reach get it (not only every two minutes).</summary>
    async Task WatchLoop(CancellationToken ct)
    {
        ReadStamps();
        var lastRound = DateTime.UtcNow;
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(1), ct); } catch (OperationCanceledException) { return; }
            if (!_cfg.Auto) continue;
            if (ReadStamps()) Interlocked.CompareExchange(ref _changedAt, DateTime.UtcNow.Ticks, 0);
            var since = Interlocked.Read(ref _changedAt);
            var settled = since != 0 && DateTime.UtcNow - new DateTime(since, DateTimeKind.Utc) >= TimeSpan.FromSeconds(1);
            // besides after a change here: a short look every 20 seconds (only sends what differs), so a change over there
            // that could not be sent at once (the other app was closed, the line broke) still arrives soon
            if (!settled && DateTime.UtcNow - lastRound < PollEvery) continue;
            lastRound = DateTime.UtcNow;
            await SyncKnownAsync(poll: !settled);
        }
    }

    /// <summary>True when a vault was written since the last look.</summary>
    bool ReadStamps()
    {
        var changed = false;
        lock (_stamps)
        try
        {
            foreach (var n in _vaults.Names())
            {
                var s = _vaults.Stamp(n);
                if (_stamps.TryGetValue(n, out var old) && old != s) changed = true;
                _stamps[n] = s;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return changed;
    }

    /// <summary>Compares at once with every device that was seen or whose address is known (one round at a time). The program calls it before it closes too.</summary>
    public Task SyncKnownAsync() => SyncKnownAsync(false, true);

    /// <param name="poll">the regular look: devices that failed in the last two minutes are left out (a closed iPhone is not asked every 20 seconds)</param>
    /// <param name="forced">asked for from outside (the program closes or goes away): the mailbox on the internet is looked at too, however recently</param>
    async Task SyncKnownAsync(bool poll, bool forced = false)
    {
        if (poll) { if (Interlocked.Exchange(ref _running, 1) == 1) return; }   // a regular look: one round at a time is enough
        else while (Interlocked.Exchange(ref _running, 1) == 1) await Task.Delay(100);   // asked for (a change, the app goes away): after the round that runs, one more with what is new
        try
        {
            Interlocked.Exchange(ref _changedAt, 0);
            var peers = Peers.ToList();
            bool Resting(string id) => poll && _failed.TryGetValue(id, out var at) && DateTime.UtcNow - at < TimeSpan.FromMinutes(2);
            foreach (var p in peers) { if (Resting(p.Id)) continue; _tried[p.Id] = DateTime.UtcNow; await SyncWithAsync(p); }
            foreach (var h in _cfg.HostList())
            {
                var at = h.LastIndexOf(':');
                if (at < 0 || !IPAddress.TryParse(h[..at], out var ip) || !int.TryParse(h[(at + 1)..], out var port) || peers.Any(p => p.Address.Equals(ip)) || Resting("host:" + h)) continue;
                _tried["host:" + h] = DateTime.UtcNow;
                await SyncWithAsync(new SyncPeer("host:" + h, h, ip, port, DateTime.UtcNow));
            }
            await CloudAndReport();
            await NetAndReport(forced);
            ReadStamps();   // what the comparison itself wrote is no change to send
        }
        finally { Interlocked.Exchange(ref _running, 0); }
    }

    /// <summary>Tries the addresses of devices that were seen or given before (the pairing address carries one): for a device that does not hear the call-out.</summary>
    async Task HostLoop(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(20), ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            if (_cfg.Auto)
                foreach (var h in _cfg.HostList())
                {
                    var at = h.LastIndexOf(':');
                    if (at < 0 || !IPAddress.TryParse(h[..at], out var ip) || !int.TryParse(h[(at + 1)..], out var port)) continue;
                    if (Peers.Any(p => p.Address.Equals(ip))) continue;   // found by the call-out: that one takes care
                    if (_tried.TryGetValue("host:" + h, out var last) && DateTime.UtcNow - last < TimeSpan.FromMinutes(2)) continue;
                    _tried["host:" + h] = DateTime.UtcNow;
                    await SyncWithAsync(new SyncPeer("host:" + h, h, ip, port, DateTime.UtcNow));
                }
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>The addresses of this device in the networks it is in (for the pairing address).</summary>
    public static IReadOnlyList<string> LocalAddresses()
    {
        var list = new List<string>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address) && !ua.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal)) list.Add(ua.Address.ToString());
            }
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException or SocketException) { }
        return list;
    }

    // ---- being asked --------------------------------------------------------------------------------------------------

    async Task AcceptLoop(TcpListener tcp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await tcp.AcceptTcpClientAsync(ct); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException)
            {
                // a device that hung up while it was still waiting: the next one must get through (when the listener was closed, ct is cancelled too)
                try { await Task.Delay(500, ct); } catch (OperationCanceledException) { return; }
                continue;
            }
            catch (InvalidOperationException) { return; }   // the listener was stopped
            _ = Task.Run(() => Serve(c, ct));
        }
    }

    async Task Serve(TcpClient c, CancellationToken ct)
    {
        using (c)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromMinutes(5));
            try
            {
                using var stream = c.GetStream();
                using var ch = await Channel.Open(stream, _cfg.KeyBytes!, false, limit.Token);
                var asker = ""; var askerName = "";
                int got = 0, gave = 0, bibles = 0;
                var given = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // the state in which each vault went to the asking device
                var gotBibles = new List<string>(); var gotMaterials = new List<string>();
                var askerRenews = false;
                PeerClock? clock = null;
                while (await ch.Receive(limit.Token) is { } msg)
                {
                    switch (msg.Type)
                    {
                        case MsgList:
                            if (ReadInfo(msg.Data) is { } asked) { asker = asked.Id; askerRenews = asked.Renews; }
                            if (c.Client.RemoteEndPoint is IPEndPoint remote && ReadInfo(msg.Data) is { Port: > 0 } who) _cfg.RememberHost(remote.Address, who.Port, _cfgPath);   // so that it can be found again without the call-out
                            var list = ListPayload();
                            clock = new PeerClock(ReadInfo(msg.Data)?.Now);
                            // vaults that are the same on both sides need no exchange, but the base for the next merge with that device must be this state
                            // (they may have become the same through a third device or the cloud folder): else a later deletion would come back
                            if (asker.Length > 0 && ReadInfo(msg.Data) is { } same)
                                foreach (var n in _vaults.Names())
                                    if (same.Vaults.TryGetValue(n, out var theirFp) && await Task.Run(() => _vaults.Fingerprint(n), limit.Token) is var fp && fp == theirFp)
                                    {
                                        await Task.Run(() => EnsureBase(asker, n, fp), limit.Token);
                                        KnowState(asker, n, clock);
                                    }
                            // translations both have: a deletion on one side later is not undone from the other
                            if (asker.Length > 0 && ActiveBibles is { } here && ReadInfo(msg.Data) is { Bibles: { } theirBibles })
                                foreach (var n in here.Names().Intersect(theirBibles, StringComparer.Ordinal)) MarkBible(asker, n, true);
                            // answered only now: the other device takes the round as done with this answer, and its next one (with a deletion) must find the base above
                            await ch.Send(MsgList, list, limit.Token);
                            if (ReadInfo(msg.Data) is { Name.Length: > 0 } caller)
                            {
                                askerName = caller.Name;
                                // this side was reached: it counts as a comparison here too (the reminder after some days without one looks at it)
                                _cfg.LastTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture); _cfg.LastPeer = caller.Name;
                                _cfg.Save(_cfgPath);
                                Contacted?.Invoke(caller.Name);
                            }
                            break;
                        case MsgGet:
                        {
                            var name = Encoding.UTF8.GetString(msg.Data);
                            if (!MarkLogic.IsValidVaultName(name) || !_vaults.Names().Contains(name, StringComparer.OrdinalIgnoreCase)) { await ch.Send(MsgNone, [], limit.Token); break; }
                            given[name] = await Task.Run(() => _vaults.Fingerprint(name), limit.Token);
                            await ch.Send(MsgData, await Snapshot(name), limit.Token);
                            gave++;
                            break;
                        }
                        case MsgGetBible:
                        {
                            var name = Encoding.UTF8.GetString(msg.Data);
                            if (IsMaterial(name, out var wanted))
                            {
                                if (Materials is not { } files || await files.ExportAsync(wanted) is not { } content) { await ch.Send(MsgNone, [], limit.Token); break; }
                                await ch.Send(MsgBible, content, limit.Token);
                                break;
                            }
                            var packed = ActiveBibles is { } bs && bs.Names().Contains(name, StringComparer.Ordinal) ? await bs.ExportAsync(name) : null;
                            if (packed is null) { await ch.Send(MsgNone, [], limit.Token); break; }
                            await ch.Send(MsgBible, packed, limit.Token);
                            if (asker.Length > 0) MarkBible(asker, name, askerRenews);
                            bibles++;
                            break;
                        }
                        case MsgPutBible:
                        {
                            var len = BitConverter.ToInt32(msg.Data, 0);
                            var name = Encoding.UTF8.GetString(msg.Data, 4, len);
                            if (IsMaterial(name, out var given1))
                            {
                                var kept = Materials is { } files && await files.ImportAsync(given1, msg.Data[(4 + len)..]);
                                if (kept) gotMaterials.Add(given1);
                                await ch.Send(kept ? MsgOk : MsgNone, [], limit.Token);
                                break;
                            }
                            if (ActiveBibles is not { } bs || name.Trim().Length == 0) { await ch.Send(MsgNone, [], limit.Token); break; }
                            var took = !bs.Names().Contains(name, StringComparer.Ordinal) && await bs.ImportAsync(name, msg.Data[(4 + len)..]);
                            if (asker.Length > 0) MarkBible(asker, name, true);
                            if (took) { bibles++; gotBibles.Add(name); }
                            await ch.Send(took ? MsgOk : MsgNone, [], limit.Token);
                            break;
                        }
                        case MsgPut:
                        {
                            var len = BitConverter.ToInt32(msg.Data, 0);
                            var name = Encoding.UTF8.GetString(msg.Data, 4, len);
                            if (!MarkLogic.IsValidVaultName(name)) { await ch.Send(MsgNone, [], limit.Token); break; }
                            var file = TempFile();
                            try
                            {
                                await File.WriteAllBytesAsync(file, msg.Data.AsMemory(4 + len).ToArray(), limit.Token);
                                // what was written here since our copy went over is not over there yet: then their copy is the base, else the next round
                                // took it for deleted there and deleted it here
                                string? theirs = null;
                                if (given.TryGetValue(name, out var gaveFp) && await Task.Run(() => _vaults.Fingerprint(name), limit.Token) != gaveFp) { theirs = TempFile(); File.Copy(file, theirs); }
                                string fpNow;
                                try
                                {
                                    if (await MergeInto(name, file, asker)) got++;
                                    fpNow = await Task.Run(() => _vaults.Fingerprint(name), limit.Token);
                                    if (asker.Length > 0)
                                    {
                                        if (theirs is not null) KeepBase(asker, name, theirs, "");
                                        else await Task.Run(() => SaveBase(asker, name, fpNow), limit.Token);
                                        KnowState(asker, name, clock ?? new PeerClock(null));
                                    }
                                }
                                finally { if (theirs is not null) TryDelete(theirs); }
                                await ch.Send(MsgOk, Encoding.UTF8.GetBytes(fpNow), limit.Token);
                            }
                            finally { TryDelete(file); }
                            break;
                        }
                    }
                }
                // the other device closed the line: its round is over, here as well (an iPhone is only ever asked, so it learns of the end only this way)
                if (gotBibles.Count > 0) BiblesReceived?.Invoke(gotBibles);
                if (gotMaterials.Count > 0) MaterialsReceived?.Invoke(gotMaterials);
                if (bibles > 0) _cfg.Save(_cfgPath);
                if (askerName.Length > 0) Finished?.Invoke(new SyncReport(askerName, got, gave, null, bibles));
            }
            catch (Exception ex) when (ex is IOException or CryptographicException or OperationCanceledException or SocketException or InvalidDataException or InvalidOperationException or ArgumentException or UnauthorizedAccessException or JsonException or Microsoft.Data.Sqlite.SqliteException)
            { /* a device with another code, or the line broke: nothing happens */ }
        }
    }

    // ---- asking ----------------------------------------------------------------------------------------------------------

    /// <summary>Compares now with every device seen in the last minutes (also those that would have been left to the other side).</summary>
    public async Task<IReadOnlyList<SyncReport>> SyncAllNowAsync()
    {
        Announce();
        try { await Task.Delay(1500); } catch (OperationCanceledException) { }
        var list = new List<SyncReport>();
        var peers = Peers.ToList();
        foreach (var p in peers) { _tried[p.Id] = DateTime.UtcNow; list.Add(await SyncWithAsync(p)); }
        // also the remembered addresses: an iPhone never answers the call-out, it is only reached there
        foreach (var h in _cfg.HostList())
        {
            var at = h.LastIndexOf(':');
            if (at < 0 || !IPAddress.TryParse(h[..at], out var ip) || !int.TryParse(h[(at + 1)..], out var port) || peers.Any(p => p.Address.Equals(ip))) continue;
            _tried["host:" + h] = DateTime.UtcNow;
            list.Add(await SyncWithAsync(new SyncPeer("host:" + h, h, ip, port, DateTime.UtcNow)));
        }
        if (await CloudRoundAsync() is { } cloud) { list.Add(cloud); _cloudGreeted = true; Finished?.Invoke(cloud); }
        if (await NetRoundAsync() is { } net) { list.Add(net); _netGreeted = true; Finished?.Invoke(net); }
        return list;
    }

    /// <summary>One comparison with one device (it can be called for an address from a test too).</summary>
    public async Task<SyncReport> SyncWithAsync(SyncPeer peer)
    {
        SyncReport report;
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var ct = limit.Token;
        int changed = 0, sent = 0, bibles = 0;
        try
        {
            using var tcp = new TcpClient();
            using (var connect = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                connect.CancelAfter(TimeSpan.FromSeconds(6));
                await tcp.ConnectAsync(peer.Address, peer.Port, connect.Token);
            }
            using var stream = tcp.GetStream();
            using var ch = await Channel.Open(stream, _cfg.KeyBytes!, true, ct);
            await ch.Send(MsgList, ListPayload(), ct);
            var reply = await ch.Receive(ct) ?? throw new InvalidDataException("no answer");
            var info = ReadList(reply.Data);
            var clock = new PeerClock(info.Now);
            var theirs = info.Vaults;
            if (info.Id.Length > 0) peer = peer with { Id = info.Id, Name = info.Name.Length > 0 ? info.Name : peer.Name };
            if (info.Port > 0) _cfg.RememberHost(peer.Address, info.Port, _cfgPath);
            var mine = _vaults.Names();
            foreach (var name in mine.Concat(theirs.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            {
                if (!MarkLogic.IsValidVaultName(name)) continue;
                var have = mine.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
                var theirName = theirs.Keys.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
                var myFp = have is null ? "" : await Task.Run(() => _vaults.Fingerprint(have), ct);
                var theirFp = theirName is null ? "" : theirs[theirName];
                var key = peer.Id + "|" + (have ?? name);
                if (myFp == theirFp)
                {
                    Remember(key, myFp, theirFp);
                    if (have is not null && peer.Id.Length > 0) await Task.Run(() => EnsureBase(peer.Id, have, myFp), ct);   // see Serve: the base must be this state
                    KnowState(peer.Id, have ?? name, clock);
                    continue;
                }
                string? done; lock (_cfg.Done) _cfg.Done.TryGetValue(key, out done);
                if (done == myFp + "|" + theirFp) continue;   // neither side changed since the last comparison

                if (theirName is not null)
                {
                    await ch.Send(MsgGet, Encoding.UTF8.GetBytes(theirName), ct);
                    var data = await ch.Receive(ct) ?? throw new InvalidDataException("no answer");
                    if (data.Type == MsgData)
                    {
                        var file = TempFile();
                        try
                        {
                            await File.WriteAllBytesAsync(file, data.Data, ct);
                            if (await MergeInto(have ?? theirName, file, peer.Id)) changed++;
                        }
                        finally { TryDelete(file); }
                    }
                }
                var nowMine = have ?? (theirName is null ? null : _vaults.Names().FirstOrDefault(n => string.Equals(n, theirName, StringComparison.OrdinalIgnoreCase)));
                var theirNow = theirFp;
                string? sentFp = null;   // the state of our vault that went over
                if (have is not null)   // what we had goes over too (not when the vault was just made from theirs)
                {
                    var file = TempFile();
                    try
                    {
                        sentFp = await Task.Run(() => _vaults.Fingerprint(have), ct);   // before the copy: what is written meanwhile makes it differ, and goes over next time
                        await Task.Run(() => _vaults.Snapshot(have, file), ct);
                        var nameBytes = Encoding.UTF8.GetBytes(theirName ?? have);
                        var payload = new byte[4 + nameBytes.Length + new FileInfo(file).Length];
                        BitConverter.GetBytes(nameBytes.Length).CopyTo(payload, 0);
                        nameBytes.CopyTo(payload, 4);
                        using (var fs = File.OpenRead(file)) await fs.ReadExactlyAsync(payload.AsMemory(4 + nameBytes.Length), ct);
                        await ch.Send(MsgPut, payload, ct);
                        var ok = await ch.Receive(ct) ?? throw new InvalidDataException("no answer");
                        if (ok.Type == MsgOk) { theirNow = Encoding.UTF8.GetString(ok.Data); sent++; }
                        // the base is exactly what went over, not the vault as it is by now: a note written meanwhile is not over there yet, and with it in the
                        // base the next round took it for deleted there and deleted it here
                        if (peer.Id.Length > 0) KeepBase(peer.Id, have, file, sentFp);
                    }
                    finally { TryDelete(file); }
                }
                if (sentFp is not null) Remember(key, sentFp, theirNow);
                else if (nowMine is not null)
                {
                    var fpNow = await Task.Run(() => _vaults.Fingerprint(nowMine), ct);
                    Remember(key, fpNow, theirNow);
                    if (peer.Id.Length > 0) await Task.Run(() => SaveBase(peer.Id, nowMine, fpNow), ct);
                }
                if (nowMine is not null) KnowState(peer.Id, nowMine, clock);
            }
            // the notes first, then the translations (they are bigger, and a line that breaks there leaves the notes done)
            if (ActiveBibles is { } here && info.Bibles is { } theirBibles && peer.Id.Length > 0)
                bibles = await ExchangeBibles(ch, here, peer.Id, theirBibles, info.Renews, ct);
            if (Materials is { } files && info.Materials is { } theirFiles && peer.Id.Length > 0) await ExchangeMaterials(ch, files, peer.Id, theirFiles, ct);
            _cfg.LastTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture); _cfg.LastPeer = peer.Name;
            _cfg.Save(_cfgPath);
            report = new SyncReport(peer.Name, changed, sent, null, bibles);
        }
        catch (Exception ex) when (ex is IOException or CryptographicException or OperationCanceledException or SocketException or InvalidDataException or InvalidOperationException or ArgumentException or UnauthorizedAccessException or JsonException or KeyNotFoundException or Microsoft.Data.Sqlite.SqliteException)
        {
            report = new SyncReport(peer.Name, changed, sent, ex is CryptographicException ? "code" : NetError.Describe(ex), bibles);
        }
        if (report.Error is null) _failed.TryRemove(peer.Id, out _); else _failed[peer.Id] = DateTime.UtcNow;
        Finished?.Invoke(report);
        return report;
    }

    // ---- whole translations -------------------------------------------------------------------------------------------------

    /// <summary>
    /// Translations that only one side has go to the other one: fetched or handed over as packed .txt. One that was on both sides once (or went over)
    /// is not brought back after it was deleted on one of them; one of the same name on both sides is left as it is.
    /// </summary>
    /// <param name="renews">the other device knows what a renewed translation is (see <see cref="MarkBible"/>)</param>
    async Task<int> ExchangeBibles(Channel ch, ISyncBibles here, string peerId, IReadOnlyList<string> theirs, bool renews, CancellationToken ct)
    {
        var count = 0;
        var mine = here.Names();
        var got = new List<string>();
        foreach (var n in mine.Intersect(theirs, StringComparer.Ordinal)) MarkBible(peerId, n, true);
        foreach (var name in theirs.Except(mine, StringComparer.Ordinal).ToList())
        {
            if (name.Trim().Length == 0 || KnowsBible(peerId, name, true)) continue;
            await ch.Send(MsgGetBible, Encoding.UTF8.GetBytes(name), ct);
            var data = await ch.Receive(ct) ?? throw new InvalidDataException("no answer");
            if (data.Type != MsgBible) continue;
            if (!here.Names().Contains(name, StringComparer.Ordinal) && await here.ImportAsync(name, data.Data)) { count++; got.Add(name); }
            MarkBible(peerId, name, true);
        }
        foreach (var name in mine.Except(theirs, StringComparer.Ordinal).ToList())
        {
            if (KnowsBible(peerId, name, renews) || await here.ExportAsync(name) is not { } packed) continue;
            var nameBytes = Encoding.UTF8.GetBytes(name);
            var payload = new byte[4 + nameBytes.Length + packed.Length];
            BitConverter.GetBytes(nameBytes.Length).CopyTo(payload, 0);
            nameBytes.CopyTo(payload, 4);
            packed.CopyTo(payload, 4 + nameBytes.Length);
            await ch.Send(MsgPutBible, payload, ct);
            var ok = await ch.Receive(ct) ?? throw new InvalidDataException("no answer");
            if (ok.Type == MsgOk) count++;
            MarkBible(peerId, name, renews);
        }
        if (got.Count > 0) BiblesReceived?.Invoke(got);
        return count;
    }

    static string BibleKey(string peerId, string name) => "bible|" + peerId + "|" + name;

    /// <summary>
    /// How it is noted that a renewed translation was looked at: a version of the program that did not know them yet took the offer for something unreadable and noted
    /// it as done ("1"), so after its update the better text never came. Only a device that understands it counts.
    /// </summary>
    const string Understood = "2";

    static string DoneMark(string name, bool understood) => understood && LocalBibles.IsRenewed(name) ? Understood : "1";

    /// <param name="understood">the device that got the offer knows renewed translations</param>
    void MarkBible(string peerId, string name, bool understood)
    {
        lock (_cfg.Done)
        {
            var key = BibleKey(peerId, name);
            if (_cfg.Done.GetValueOrDefault(key) != Understood) _cfg.Done[key] = DoneMark(name, understood);
        }
    }

    bool KnowsBible(string peerId, string name, bool understands)
    {
        lock (_cfg.Done) return _cfg.Done.TryGetValue(BibleKey(peerId, name), out var mark) && (mark == Understood || mark == DoneMark(name, understands));
    }

    // ---- the files of the materials --------------------------------------------------------------------------------------------

    /// <summary>One comparison may take five minutes: after this time the rest of the files waits for the next one, a few seconds later.</summary>
    static readonly TimeSpan MaterialsTime = TimeSpan.FromMinutes(2);

    /// <summary>Files only one side has go to the other one. One that was on both sides once is not brought back after it was deleted on one of them.</summary>
    async Task ExchangeMaterials(Channel ch, ISyncBibles here, string peerId, IReadOnlyList<string> theirs, CancellationToken ct)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var got = new List<string>();
        var mine = here.Names().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var there = theirs.ToHashSet(StringComparer.OrdinalIgnoreCase);
        static string Key(string name) => MaterialPrefix + name.ToLowerInvariant();
        bool Leave(string name) => KnowsBible(peerId, Key(name), true) || _refused.ContainsKey(peerId + "|" + name);
        try
        {
            foreach (var n in mine.Where(there.Contains)) MarkBible(peerId, Key(n), true);
            foreach (var name in there.Where(n => !mine.Contains(n)).Order(StringComparer.OrdinalIgnoreCase))
            {
                if (clock.Elapsed > MaterialsTime) return;
                if (Leave(name) || !LocalMaterials.IsSafe(name)) continue;
                await ch.Send(MsgGetBible, Encoding.UTF8.GetBytes(MaterialPrefix + name), ct);
                var data = await ch.Receive(ct) ?? throw new InvalidDataException("no answer");
                if (data.Type != MsgBible) continue;
                if (await here.ImportAsync(name, data.Data)) { got.Add(name); MarkBible(peerId, Key(name), true); }
                else _refused[peerId + "|" + name] = true;
            }
            foreach (var name in mine.Where(n => !there.Contains(n)).Order(StringComparer.OrdinalIgnoreCase))
            {
                if (clock.Elapsed > MaterialsTime) return;
                if (Leave(name) || await here.ExportAsync(name) is not { } content) continue;
                await ch.Send(MsgPutBible, BiblePayload(MaterialPrefix + name, content), ct);
                var ok = await ch.Receive(ct) ?? throw new InvalidDataException("no answer");
                if (ok.Type == MsgOk) MarkBible(peerId, Key(name), true); else _refused[peerId + "|" + name] = true;
            }
        }
        finally { if (got.Count > 0) MaterialsReceived?.Invoke(got); }
    }

    // ---- small things ----------------------------------------------------------------------------------------------------

    void Remember(string key, string mine, string theirs)
    {
        lock (_cfg.Done) _cfg.Done[key] = mine + "|" + theirs;
    }

    /// <summary>The state of a vault after the last comparison with one device: the third copy that shows which side changed or deleted what.</summary>
    string BasePath(string peerId, string vault) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_cfgPath))!, "sync-base", string.Concat(peerId.Where(char.IsLetterOrDigit)), vault.ToLowerInvariant() + ".db");

    void SaveBase(string peerId, string vault, string? fingerprint = null)
    {
        // the fingerprint of what the base holds is noted with it (taken before the copy: a change while copying makes it differ, so the
        // base is written anew next time, never the other way round); else EnsureBase could keep an older base that only looked current
        fingerprint ??= _vaults.Fingerprint(vault);
        var path = BasePath(peerId, vault);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var fresh = path + "." + Guid.NewGuid().ToString("N") + ".new";   // two comparisons at once must not write the same file
        _vaults.Snapshot(vault, fresh);
        File.Move(fresh, path, true);
        lock (_cfg.Done) _cfg.Done[BaseKey(peerId, vault)] = fingerprint;
    }

    /// <summary>Takes a copy that is known to be on the other device as the base (<paramref name="fingerprint"/>: of what it holds, "" when not known).</summary>
    void KeepBase(string peerId, string vault, string copy, string fingerprint)
    {
        var path = BasePath(peerId, vault);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var fresh = path + "." + Guid.NewGuid().ToString("N") + ".new";
        File.Copy(copy, fresh, true);
        File.Move(fresh, path, true);
        lock (_cfg.Done) _cfg.Done[BaseKey(peerId, vault)] = fingerprint;
    }

    // ---- how old a copy in a mailbox is ----------------------------------------------------------------------------------

    /// <summary>The clock of another device, from the time it said at the start of a comparison: its own time, so clocks that differ do not matter.</summary>
    sealed class PeerClock(long? now)
    {
        readonly long _start = now ?? DateTime.UtcNow.Ticks;
        readonly System.Diagnostics.Stopwatch _since = System.Diagnostics.Stopwatch.StartNew();
        public long Start => _start;
        public long Now => _start + _since.Elapsed.Ticks;
    }

    enum CopyAge { Newer, Meanwhile, Older }

    static string StateKey(string peerId, string vault) => "state|" + peerId + "|" + vault.ToLowerInvariant();

    /// <summary>Notes that everything the device had in this vault until now is here: the time by its own clock, from the beginning to the end of the comparison.</summary>
    void KnowState(string peerId, string vault, PeerClock clock) => KnowState(peerId, vault, clock.Start, clock.Now);

    void KnowState(string peerId, string vault, long from, long to)
    {
        if (peerId.Length == 0) return;
        // a clock over there that ran far ahead and was set right would make every later copy look old
        var most = DateTime.UtcNow.AddMinutes(5).Ticks;
        lock (_cfg.Done) _cfg.Done[StateKey(peerId, vault)] = FormattableString.Invariant($"{Math.Min(from, most)}/{Math.Min(to, most)}");
    }

    CopyAge AgeOfCopy(string peerId, string vault, long made)
    {
        string? known; lock (_cfg.Done) _cfg.Done.TryGetValue(StateKey(peerId, vault), out known);
        if (known?.Split('/') is not [var a, var b] || !long.TryParse(a, out var from) || !long.TryParse(b, out var to)) return CopyAge.Newer;
        return made <= from ? CopyAge.Older : made <= to ? CopyAge.Meanwhile : CopyAge.Newer;
    }

    /// <summary>Writes into a copy for a mailbox which device made it and when (by its clock). The device is named because a vault may be made from another device's copy.</summary>
    static void WriteStateTime(string file, string device, long ticks)
    {
        using var con = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        con.Open();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "CREATE TABLE IF NOT EXISTS sync_state(device TEXT, at INTEGER); DELETE FROM sync_state; INSERT INTO sync_state(device,at) VALUES($d,$a)";
        cmd.Parameters.AddWithValue("$d", device); cmd.Parameters.AddWithValue("$a", ticks);
        cmd.ExecuteNonQuery();
    }

    /// <summary>When the device made this copy; null when the copy does not say (an older version made it).</summary>
    static long? ReadStateTime(string file, string device)
    {
        try
        {
            using var con = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = file, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "SELECT at FROM sync_state WHERE device=$d";
            cmd.Parameters.AddWithValue("$d", device);
            return cmd.ExecuteScalar() as long?;
        }
        catch (Microsoft.Data.Sqlite.SqliteException) { return null; }   // no such table, or no database at all (that is said when it is merged)
    }

    static string BaseKey(string peerId, string vault) => "base|" + peerId + "|" + vault.ToLowerInvariant();

    /// <summary>
    /// True when a device already has this state of the vault (its fingerprint): a comparison with it ended with this state on both sides.
    /// Then there is nothing to send, whatever files were written meanwhile (opening a vault, the settings of a window).
    /// </summary>
    public bool IsOnADevice(string vault, string fingerprint)
    {
        lock (_cfg.Done)
            foreach (var (key, value) in _cfg.Done)
            {
                if (key.StartsWith("cloud|", StringComparison.Ordinal) || key.StartsWith(NetPrefix, StringComparison.Ordinal) || key.StartsWith("bible|", StringComparison.Ordinal) || key.StartsWith("state|", StringComparison.Ordinal) || !key.EndsWith("|" + vault, StringComparison.OrdinalIgnoreCase)) continue;
                // "device|vault" holds "mine|theirs" of the last comparison, "base|device|vault" the state both had
                if (key.StartsWith("base|", StringComparison.Ordinal) ? value == fingerprint : value.StartsWith(fingerprint + "|", StringComparison.Ordinal)) return true;
            }
        return false;
    }

    /// <summary>Makes the base for a device the state of a vault that is the same on both sides; written only when that state changed since the last time.</summary>
    void EnsureBase(string peerId, string vault, string fp)
    {
        string? had; lock (_cfg.Done) _cfg.Done.TryGetValue(BaseKey(peerId, vault), out had);
        if (had == fp && File.Exists(BasePath(peerId, vault))) return;
        SaveBase(peerId, vault, fp);
    }

    // ---- the cloud folder ------------------------------------------------------------------------------------------------

    /// <summary>A folder that a cloud service keeps the same on all devices (null = none): a mailbox, so the devices need not be on at the same time.</summary>
    public ICloudFolder? Cloud { get; set; }

    /// <summary>
    /// One look into the cloud folder: what the other devices put there since the last look is merged here (as with a device in the network), then this
    /// device's vaults go there when they changed. The base for the next merge with a device is its own copy that was merged now: what it changes or
    /// deletes later is taken over, what was added here meanwhile stays (it never had it).
    /// </summary>
    public Task<SyncReport?> CloudRoundAsync() => Cloud is { } cloud ? MailboxRoundAsync(cloud, "cloud|", _cloudGate) : Task.FromResult<SyncReport?>(null);

    /// <summary>One look into the mailbox on the internet (see <see cref="Net"/>); the same as <see cref="CloudRoundAsync"/>.</summary>
    public async Task<SyncReport?> NetRoundAsync()
    {
        if (Net is not { } net) return null;
        return await MailboxRoundAsync(net, NetPrefix, _netGate);
    }

    async Task<SyncReport?> MailboxRoundAsync(ICloudFolder cloud, string prefix, SemaphoreSlim gate)
    {
        var me = _cfg.DeviceId;
        int changed = 0, sent = 0, bibles = 0;
        string? who = null, damaged = null;
        var bibleFiles = new List<(string Device, CloudFile File)>();
        // the automatic round and "sync now" may come at the same time: one look into the folder at a time (they would write the same files)
        await gate.WaitAsync();
        try
        {
            Directory.CreateDirectory(_tmp);
            foreach (var dev in await cloud.DevicesAsync())
            {
                if (dev == me || dev.Length < 8 || !dev.All(char.IsLetterOrDigit)) continue;
                var files = await cloud.FilesAsync(dev);
                // the newest name file (a device that was renamed has an old one too); a strange file there must not stop the whole round
                var name = files.Where(f => f.Name.StartsWith(CloudSync.NamePrefix, StringComparison.Ordinal) && f.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.Modified).FirstOrDefault()?.Name;
                var devName = name is null || name.Length <= CloudSync.NamePrefix.Length + 4 ? dev[..8] : name[CloudSync.NamePrefix.Length..^4];
                foreach (var f in files)
                {
                    if (IsBibleFile(f.Name)) { bibleFiles.Add((dev, f)); continue; }
                    if (!f.Name.EndsWith(".db", StringComparison.OrdinalIgnoreCase)) continue;
                    var vault = f.Name[..^3];
                    if (!MarkLogic.IsValidVaultName(vault)) continue;
                    var key = prefix + dev + "|" + vault.ToLowerInvariant();
                    var stamp = f.Modified.UtcTicks + "/" + f.Size;
                    string? seen; lock (_cfg.Done) _cfg.Done.TryGetValue(key, out seen);
                    if (seen == stamp) continue;
                    var file = TempFile();
                    try
                    {
                        await cloud.DownloadAsync(dev, f.Name, file);
                        var target = _vaults.Names().FirstOrDefault(n => string.Equals(n, vault, StringComparison.OrdinalIgnoreCase)) ?? vault;
                        var made = ReadStateTime(file, dev) ?? f.Modified.UtcTicks;
                        var age = AgeOfCopy(dev, target, made);
                        // older than what came from that device since (over the network, or through another mailbox): all of it is here already, and against
                        // the newer base everything written after it would look deleted over there
                        if (age == CopyAge.Older) { CheckCopy(file); lock (_cfg.Done) _cfg.Done[key] = stamp; continue; }
                        // made while the two were comparing: what it lacks says nothing, so it only adds
                        if (age == CopyAge.Meanwhile) { if (await MergeInto(target, file, "")) changed++; lock (_cfg.Done) _cfg.Done[key] = stamp; who = devName; continue; }
                        // their copy becomes the base for the next one: taken before the merge, which may change the file it gets
                        var basePath = BasePath(dev, target);
                        Directory.CreateDirectory(Path.GetDirectoryName(basePath)!);
                        File.Copy(file, basePath + ".new", true);
                        if (await MergeInto(target, file, dev)) changed++;
                        File.Move(basePath + ".new", basePath, true);
                        lock (_cfg.Done) _cfg.Done[key] = stamp;
                        KnowState(dev, target, made, made);
                        who = devName;
                    }
                    // one damaged copy (half uploaded, say) must not keep the other devices' copies and this device's own out; looked at again when it is new
                    catch (Exception ex) when (ex is InvalidDataException or Microsoft.Data.Sqlite.SqliteException)
                    {
                        LogBook.Current?.Write(ex);
                        damaged ??= $"{devName}, {vault}: " + (ex is InvalidDataException ? ex.Message : L("Die Datei ist beschädigt oder anders aufgebaut als erwartet und lässt sich nicht lesen."));
                    }
                    finally { TryDelete(file); }
                }
            }
            // this device's vaults, when they are not there yet as they are now
            var files0 = await cloud.FilesAsync(me);
            var nameFile = CloudSync.NameFile(_cfg.DeviceName);
            if (!files0.Any(f => f.Name == nameFile))
            {
                var empty = TempFile();
                try { await File.WriteAllBytesAsync(empty, []); await cloud.UploadAsync(me, nameFile, empty); } finally { TryDelete(empty); }
            }
            foreach (var name in _vaults.Names())
            {
                var fp = await Task.Run(() => _vaults.Fingerprint(name));
                var key = prefix + "mine|" + name.ToLowerInvariant();
                string? done; lock (_cfg.Done) _cfg.Done.TryGetValue(key, out done);
                if (done == fp && files0.Any(f => string.Equals(f.Name, name + ".db", StringComparison.OrdinalIgnoreCase))) continue;
                var file = TempFile();
                try
                {
                    var now = DateTime.UtcNow.Ticks;   // before the copy: it holds at least what was there then
                    await Task.Run(() => { _vaults.Snapshot(name, file); WriteStateTime(file, me, now); });
                    await cloud.UploadAsync(me, name + ".db", file);
                    lock (_cfg.Done) _cfg.Done[key] = fp;
                    sent++;
                }
                finally { TryDelete(file); }
            }
            // whole translations and commentaries last: the vaults always come first, and a full mailbox never keeps them out
            if (ActiveBibles is { } library) bibles = await MailboxBibles(cloud, prefix, library, bibleFiles, files0);
            if (changed + sent + bibles > 0) { _cfg.LastTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture); _cfg.LastPeer = who ?? cloud.Label; }
            _cfg.Save(_cfgPath);
            ReadStamps();   // what the merge wrote is no change to send again
            return new SyncReport(who ?? cloud.Label, changed, sent, damaged, bibles);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException or InvalidDataException or Microsoft.Data.Sqlite.SqliteException)
        {
            return new SyncReport(cloud.Label, changed, sent, NetError.Describe(ex));
        }
        finally { gate.Release(); }
    }

    readonly SemaphoreSlim _cloudGate = new(1, 1), _netGate = new(1, 1);

    // ---- whole translations in the mailbox -----------------------------------------------------------------------------------

    const string BibleFilePrefix = "bible-";

    /// <summary>The space a mailbox on the internet keeps free for the vaults: a translation is not put there when it would leave less.</summary>
    public const long MailboxRoomForVaults = 15L * 1024 * 1024;

    static bool IsBibleFile(string name) => name.StartsWith(BibleFilePrefix, StringComparison.Ordinal) && name.EndsWith(".bin", StringComparison.Ordinal);

    /// <summary>The file of a translation (or commentary) in the mailbox: named by a hash of its name, so a device sees without loading it whether it has it.</summary>
    public static string BibleFileName(string name) =>
        BibleFilePrefix + (LocalBibles.IsRenewed(name) ? "z" : "") + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..24].ToLowerInvariant() + ".bin";

    /// <summary>Name and packed content in one file (as it goes over the network): the length of the name, the name, the content.</summary>
    public static byte[] BiblePayload(string name, byte[] packed)
    {
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var payload = new byte[4 + nameBytes.Length + packed.Length];
        BitConverter.GetBytes(nameBytes.Length).CopyTo(payload, 0);
        nameBytes.CopyTo(payload, 4);
        packed.CopyTo(payload, 4 + nameBytes.Length);
        return payload;
    }

    public static (string Name, byte[] Packed)? ReadBiblePayload(byte[] payload)
    {
        if (payload.Length < 4) return null;
        var len = BitConverter.ToInt32(payload, 0);
        if (len <= 0 || len > 4096 || 4 + len > payload.Length) return null;
        return (Encoding.UTF8.GetString(payload, 4, len), payload[(4 + len)..]);
    }

    /// <summary>
    /// The imported translations and commentaries through the mailbox (a cloud folder or the server on the internet): what another device put there
    /// and this one lacks is taken over (once: one deleted here later does not come back); what only this one has is put there, once for all devices,
    /// as long as the mailbox keeps room for the vaults. What goes wrong here never stops the round of the vaults.
    /// </summary>
    async Task<int> MailboxBibles(ICloudFolder cloud, string prefix, ISyncBibles library, List<(string Device, CloudFile File)> theirs, IReadOnlyList<CloudFile> mineInBox)
    {
        var count = 0;
        var got = new List<string>();
        try
        {
            var mine = library.Names().ToDictionary(BibleFileName, n => n, StringComparer.Ordinal);
            // (a translation that was read again comes after the plain ones, see BibleFileName: it takes the place of a copy that is here)
            foreach (var (dev, f) in theirs.OrderBy(t => t.File.Name, StringComparer.Ordinal))
            {
                var key = prefix + "bible|" + dev + "|" + f.Name;
                var mark = f.Name.StartsWith(BibleFilePrefix + "z", StringComparison.Ordinal) ? Understood : "1";   // (see Understood)
                bool seen; lock (_cfg.Done) seen = _cfg.Done.GetValueOrDefault(key) == mark;
                if (seen) continue;
                if (mine.ContainsKey(f.Name)) { lock (_cfg.Done) _cfg.Done[key] = mark; continue; }   // here already
                var file = TempFile();
                try
                {
                    await cloud.DownloadAsync(dev, f.Name, file);
                    if (ReadBiblePayload(await File.ReadAllBytesAsync(file)) is { } b && BibleFileName(b.Name) == f.Name
                        && !library.Names().Contains(b.Name, StringComparer.Ordinal) && await library.ImportAsync(b.Name, b.Packed))
                    {
                        count++; got.Add(b.Name); mine[f.Name] = b.Name;
                    }
                    lock (_cfg.Done) _cfg.Done[key] = mark;
                }
                finally { TryDelete(file); }
            }
            var inBox = new HashSet<string>(theirs.Select(t => t.File.Name).Concat(mineInBox.Select(f => f.Name)), StringComparer.Ordinal);
            // (the renewed ones last: every device without the Bible needs the plain copies and the commentaries, and the room is limited)
            foreach (var (fileName, name) in mine.OrderBy(m => LocalBibles.IsRenewed(m.Value)))
            {
                if (inBox.Contains(fileName) || await library.ExportAsync(name) is not { } packed) continue;
                var payload = BiblePayload(name, packed);
                if (cloud is RelayCloudFolder relay && relay.Usage.Used + payload.Length + 64 > relay.Usage.Quota - MailboxRoomForVaults) continue;
                var file = TempFile();
                try
                {
                    await File.WriteAllBytesAsync(file, payload);
                    await cloud.UploadAsync(_cfg.DeviceId, fileName, file);
                    count++;
                }
                finally { TryDelete(file); }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException or InvalidDataException or Microsoft.Data.Sqlite.SqliteException)
        {
            // the translations wait for the next round (or go over the network at home)
        }
        if (got.Count > 0) BiblesReceived?.Invoke(got);
        return count;
    }

    bool _cloudGreeted;

    /// <summary>The cloud round of the automatic sync: reported when something went over or failed (and once at the start, so the first contact shows).</summary>
    async Task CloudAndReport()
    {
        if (await CloudRoundAsync() is not { } r) return;
        if (r.Changed + r.Sent > 0 || r.Error is not null || !_cloudGreeted) { _cloudGreeted = true; Finished?.Invoke(r); }
    }

    // ---- the mailbox on the internet -------------------------------------------------------------------------------------

    const string NetPrefix = "net|";

    /// <summary>
    /// The mailbox on the internet (null = none): for when the other devices are not in reach in the network. It is looked at when the program
    /// starts or comes to the front again (what the others left there comes in, see <see cref="NetSoon"/>) and when it closes or goes to the
    /// background (what is new here goes there, <see cref="SyncKnownAsync()"/>); not in between, so a free server with a daily limit is enough.
    /// </summary>
    public ICloudFolder? Net { get; set; }

    bool _netWanted, _netGreeted;

    /// <summary>The program started or came to the front: the mailbox on the internet is looked at in a moment.</summary>
    public void NetSoon() { _netWanted = true; Nudge(); }

    /// <param name="forced">asked for: the program closes or goes to the background</param>
    async Task NetAndReport(bool forced)
    {
        if (Net is null || !(forced || _netWanted)) return;
        _netWanted = false;
        if (await NetRoundAsync() is not { } r) return;
        if (r.Changed + r.Sent > 0 || r.Error is not null || !_netGreeted) { _netGreeted = true; Finished?.Invoke(r); }
    }

    /// <summary>Forgets what was taken from and put into the cloud folder (another folder was chosen).</summary>
    public void ForgetCloud()
    {
        lock (_cfg.Done) foreach (var k in _cfg.Done.Keys.Where(k => k.StartsWith("cloud|", StringComparison.Ordinal)).ToList()) _cfg.Done.Remove(k);
        _cfg.Save(_cfgPath);
    }

    string TempFile() => Path.Combine(_tmp, Guid.NewGuid().ToString("N") + ".db");

    static void TryDelete(string file)
    {
        try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* removed with the folder at the next start */ }
    }

    /// <summary>Merges a copy into a vault, one merge at a time. True when the vault is different afterwards.</summary>
    async Task<bool> MergeInto(string name, string file, string peerId)
    {
        await _mergeGate.WaitAsync();
        try
        {
            var before = _vaults.Names().Contains(name, StringComparer.OrdinalIgnoreCase) ? await Task.Run(() => _vaults.Fingerprint(name)) : "";
            // a copy of the base: the merge opens it, and an open file could not be replaced afterwards
            if (before.Length == 0) CheckCopy(file);   // it becomes a vault here as it is
            var basePath = peerId.Length > 0 ? BasePath(peerId, name) : null;
            string? baseCopy = null;
            if (basePath is not null && File.Exists(basePath)) { baseCopy = TempFile(); File.Copy(basePath, baseCopy); }
            try { await _vaults.MergeAsync(name, file, baseCopy); }
            finally { if (baseCopy is not null) TryDelete(baseCopy); }
            var after = await Task.Run(() => _vaults.Fingerprint(name));
            if (before == after) return false;
            VaultsChanged?.Invoke([name]);
            return true;
        }
        finally { _mergeGate.Release(); }
    }

    /// <summary>A damaged copy must not become a new vault: it could never be opened and would stop every later comparison.</summary>
    static void CheckCopy(string file)
    {
        var fine = false;
        try
        {
            using var con = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = file, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name='notes'";
            if (cmd.ExecuteScalar() is long and > 0) { cmd.CommandText = "PRAGMA quick_check(1)"; fine = cmd.ExecuteScalar() is "ok"; }
        }
        catch (Microsoft.Data.Sqlite.SqliteException) { /* not readable at all */ }
        if (!fine) throw new InvalidDataException(L("Die Datei ist beschädigt oder anders aufgebaut als erwartet und lässt sich nicht lesen."));
    }

    async Task<byte[]> Snapshot(string name)
    {
        var file = TempFile();
        try
        {
            await Task.Run(() => _vaults.Snapshot(name, file));
            return await File.ReadAllBytesAsync(file);
        }
        finally { TryDelete(file); }
    }

    byte[] ListPayload()
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("id", _cfg.DeviceId); w.WriteString("name", _cfg.DeviceName); w.WriteNumber("port", Port); w.WriteNumber("now", DateTime.UtcNow.Ticks);
            w.WriteStartArray("v");
            foreach (var n in _vaults.Names()) { w.WriteStartObject(); w.WriteString("n", n); w.WriteString("f", _vaults.Fingerprint(n)); w.WriteEndObject(); }
            w.WriteEndArray();
            if (ActiveBibles is { } bibles)
            {
                w.WriteStartArray("b");
                foreach (var n in bibles.Names()) w.WriteStringValue(n);
                w.WriteEndArray();
            }
            w.WriteBoolean("renews", true);
            if (Materials is { } files)
            {
                w.WriteStartArray("m");
                foreach (var n in files.Names()) w.WriteStringValue(n);
                w.WriteEndArray();
            }
            w.WriteEndObject();
        }
        return ms.ToArray();
    }

    /// <param name="Bibles">the imported translations of the other device; null = it sends none (an older version, or switched off)</param>
    /// <param name="Now">the clock of the other device (UTC ticks); null = it does not say (an older version)</param>
    /// <param name="Renews">it takes a renewed translation in the place of its older copy, and notes it as done only then</param>
    /// <param name="Materials">the files of its materials folder; null = they stay on their device there</param>
    sealed record Info(string Id, string Name, int Port, Dictionary<string, string> Vaults, IReadOnlyList<string>? Bibles, long? Now, bool Renews, IReadOnlyList<string>? Materials);

    static Info? ReadInfo(byte[] data)
    {
        try { return ReadList(data); } catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    static Info ReadList(byte[] data)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(data);
        var root = doc.RootElement;
        string Str(string n) => root.TryGetProperty(n, out var s) && s.GetString() is { } t ? t : "";
        var port = root.TryGetProperty("port", out var p) && p.TryGetInt32(out var pn) ? pn : 0;
        if (doc.RootElement.TryGetProperty("v", out var v))
            foreach (var e in v.EnumerateArray())
                if (e.TryGetProperty("n", out var n) && e.TryGetProperty("f", out var f) && n.GetString() is { } name && f.GetString() is { } fp) d[name] = fp;
        List<string>? Strings(string n) => root.TryGetProperty(n, out var b) && b.ValueKind == JsonValueKind.Array
            ? [.. b.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).Distinct(StringComparer.Ordinal)] : null;
        return new Info(Str("id"), Str("name"), port, d, Strings("b"), root.TryGetProperty("now", out var at) && at.TryGetInt64(out var ticks) ? ticks : null,
            root.TryGetProperty("renews", out var rn) && rn.ValueKind == JsonValueKind.True, Strings("m"));
    }

    // ---- the encrypted line -----------------------------------------------------------------------------------------------

    sealed record Message(byte Type, byte[] Data);

    /// <summary>Both sides send a random number; from them and the pairing code two keys are made (one per direction). Every message is sealed with AES-GCM: with a wrong code the first message already fails.</summary>
    sealed class Channel : IDisposable
    {
        readonly Stream _s;
        readonly AesGcm _out, _in;
        ulong _no, _ni;

        Channel(Stream s, AesGcm o, AesGcm i) { _s = s; _out = o; _in = i; }

        public static async Task<Channel> Open(Stream s, byte[] key, bool client, CancellationToken ct)
        {
            var mine = RandomNumberGenerator.GetBytes(16);
            var theirs = new byte[16];
            if (client) { await s.WriteAsync(mine, ct); await s.ReadExactlyAsync(theirs, ct); }
            else { await s.ReadExactlyAsync(theirs, ct); await s.WriteAsync(mine, ct); }
            var nc = client ? mine : theirs; var ns = client ? theirs : mine;
            byte[] Derive(string label) => HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(label).Concat(nc).Concat(ns).ToArray());
            var c2s = new AesGcm(Derive("c2s"), 16); var s2c = new AesGcm(Derive("s2c"), 16);
            return client ? new Channel(s, c2s, s2c) : new Channel(s, s2c, c2s);
        }

        static byte[] Nonce(ulong n) { var b = new byte[12]; BitConverter.GetBytes(n).CopyTo(b, 4); return b; }

        public async Task Send(byte type, byte[] data, CancellationToken ct)
        {
            var plain = new byte[1 + data.Length];
            plain[0] = type; data.CopyTo(plain, 1);
            var frame = new byte[4 + plain.Length + 16];
            BitConverter.GetBytes(plain.Length).CopyTo(frame, 0);
            _out.Encrypt(Nonce(_no++), plain, frame.AsSpan(4, plain.Length), frame.AsSpan(4 + plain.Length, 16));
            await _s.WriteAsync(frame, ct);
            await _s.FlushAsync(ct);
        }

        public async Task<Message?> Receive(CancellationToken ct)
        {
            var head = new byte[4];
            if (await _s.ReadAtLeastAsync(head, 4, false, ct) < 4) return null;
            var len = BitConverter.ToInt32(head, 0);
            if (len < 1 || len > MaxFrame) throw new InvalidDataException("frame");
            var cipher = new byte[len]; var tag = new byte[16];
            await _s.ReadExactlyAsync(cipher, ct); await _s.ReadExactlyAsync(tag, ct);
            var plain = new byte[len];
            _in.Decrypt(Nonce(_ni++), cipher, tag, plain);
            return new Message(plain[0], plain[1..]);
        }

        public void Dispose() { _out.Dispose(); _in.Dispose(); }
    }
}
