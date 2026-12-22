using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace BibleStudy.Core;

/// <summary>A version to update to. A quick release has no full package (<see cref="DownloadUrl"/> is empty), only the list of files in <see cref="ManifestUrl"/>.</summary>
public sealed record UpdateInfo(string Version, string Notes, string AssetName, string DownloadUrl, string? Sha256, long Size, string PageUrl, string? ManifestUrl = null);

/// <summary>A published version that can be installed by choice (also an older one): its list of files for this system, the way a quick update goes.</summary>
public sealed record ReleaseVersion(string Version, DateTime? Date, string PageUrl, string ManifestUrl, bool Full);

public sealed record ReleaseNote(string Version, string Notes, DateTime? Date, string PageUrl, UpdateInfo? Setup = null, UpdateInfo? Portable = null);

/// <summary>Looks for a newer release on GitHub and downloads it (installer for installed copies, zip for portable ones).</summary>
public sealed class Updater(HttpClient http)
{
    public const string Repo = "trofline/BibleStudy";

    /// <summary>Set by the Android app: its updates are the APK of a release (also the older "android-…" ones), not the installer of a PC.</summary>
    public static bool ApkMode;

    public static Version? Parse(string v)
    {
        v = v.Trim();
        if (v.StartsWith("android-", StringComparison.Ordinal) || v.StartsWith("ios-", StringComparison.Ordinal)) v = v[(v.LastIndexOf('-') + 1)..];   // "android-beta-1.9.2"
        v = v.TrimStart('v', 'V');
        var dash = v.IndexOfAny(['-', '+']);
        if (dash >= 0) v = v[..dash];
        return Version.TryParse(v, out var parsed) ? parsed : null;
    }

    /// <summary>
    /// The tag of the one beta release: every change merged into main is built into it at once (.github/workflows/beta.yml), its files replace the
    /// ones before. Its tag is no version, so copies that do not ask for the beta (and all older ones) never see it.
    /// </summary>
    public const string BetaTag = "beta";

    /// <summary>
    /// The newest version this copy can update to, otherwise null. Reads the list of releases: quick releases are pre-releases, which "latest" leaves out.
    /// With <paramref name="beta"/> the beta release counts too, when it is newer than the newest full release.
    /// </summary>
    public async Task<UpdateInfo?> CheckAsync(string currentVersion, bool portable, bool beta = false, CancellationToken ct = default)
    {
        var stable = await GetAsync($"https://api.github.com/repos/{Repo}/releases?per_page=40", currentVersion, ct) is { } list
            ? ParseUpdate(list, currentVersion, portable, DeltaUpdate.Rid) : null;   // no release yet
        if (!beta) return stable;
        var betaInfo = await GetAsync($"https://api.github.com/repos/{Repo}/releases/tags/{BetaTag}", currentVersion, ct) is { } one
            ? ParseBeta(one, currentVersion, DeltaUpdate.Rid) : null;   // no beta built yet
        return Newer(stable, betaInfo);
    }

    /// <summary>The answer of the GitHub API, null when it has no such thing (404).</summary>
    async Task<string?> GetAsync(string url, string currentVersion, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("BibleStudy", currentVersion));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var resp = await http.SendAsync(req, ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStringAsync(ct);
    }

    /// <summary>The higher of two versions (either may be missing); the full release when both are the same number.</summary>
    public static UpdateInfo? Newer(UpdateInfo? a, UpdateInfo? b) =>
        a is null ? b : b is null ? a : Parse(b.Version) > Parse(a.Version) ? b : a;

    /// <summary>
    /// The version in the beta release (one release object of the API) when it is newer than this one, otherwise null. It has no full package, only
    /// the list of files of each system (a quick update); while a new beta is uploaded it can hold two lists for a moment, the higher one counts.
    /// Its version is "x.y.z.&lt;commits&gt;-beta", above the last release and below the next one.
    /// </summary>
    public static UpdateInfo? ParseBeta(string json, string currentVersion, string rid)
    {
        if (Parse(currentVersion) is not { } current) return null;
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object || (r.TryGetProperty("draft", out var draft) && draft.GetBoolean())) return null;
        if (!r.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        var prefix = DeltaUpdate.ManifestAsset(rid, "");   // "BibleStudy-Update-<rid>-.json"
        prefix = prefix[..^".json".Length];
        UpdateInfo? best = null; Version? bestVersion = null;
        foreach (var a in assets.EnumerateArray())
        {
            var name = a.GetProperty("name").GetString() ?? "";
            if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal)) continue;
            var version = name[prefix.Length..^".json".Length];
            if (Parse(version) is not { } v || v <= current || (bestVersion is not null && v <= bestVersion)) continue;
            var notes = r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            var page = r.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
            best = new UpdateInfo(version, notes, "", "", null, 0, page, a.GetProperty("browser_download_url").GetString());
            bestVersion = v;
        }
        return best;
    }

    /// <summary>The source SideStore reads: the iPhone app is only told of a version once SideStore can install it (the release comes first, its IPA minutes later).</summary>
    public const string SideStoreSource = "https://trofline.github.io/BibleStudy/sidestore.json";

    /// <summary>The newest version in the SideStore source when it is newer than this one, otherwise null.</summary>
    public async Task<UpdateInfo?> CheckSideStoreAsync(string currentVersion, CancellationToken ct = default)
    {
        // a fresh copy: the page is cached for some minutes, the question mark goes past that cache
        using var req = new HttpRequestMessage(HttpMethod.Get, SideStoreSource + "?t=" + DateTime.UtcNow.Ticks);
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("BibleStudy", currentVersion));
        using var resp = await http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        return ParseSideStore(await resp.Content.ReadAsStringAsync(ct), currentVersion);
    }

    public static UpdateInfo? ParseSideStore(string json, string currentVersion)
    {
        if (Parse(currentVersion) is not { } current) return null;
        using var doc = JsonDocument.Parse(json);
        UpdateInfo? best = null; Version? bestVersion = null;
        foreach (var app in doc.RootElement.GetProperty("apps").EnumerateArray())
        {
            if (!app.TryGetProperty("versions", out var versions)) continue;
            foreach (var v in versions.EnumerateArray())
            {
                if (Parse(v.GetProperty("version").GetString() ?? "") is not { } ver || ver <= current || (bestVersion is not null && ver <= bestVersion)) continue;
                var notes = v.TryGetProperty("localizedDescription", out var d) ? d.GetString() ?? "" : "";
                var url = v.TryGetProperty("downloadURL", out var u) ? u.GetString() ?? "" : "";
                best = new UpdateInfo(ver.ToString(), notes, "", url, null, 0, $"https://github.com/{Repo}/releases/tag/v{ver}");
                bestVersion = ver;
            }
        }
        return best;
    }

    /// <summary>
    /// Picks the newest newer release from the list of releases, with its full package for this kind of copy and its list of files for this system; either can
    /// be missing. How many versions lie in between does not matter: the list of files of the newest one leads to every file, also in packs of older releases.
    /// A pre-release counts only as a quick release (it has lists of files): programs before 1.6.7 ask for "latest" only, so they never see it and go to
    /// the last full release instead of finding no installer.
    /// </summary>
    public static UpdateInfo? ParseUpdate(string json, string currentVersion, bool portable, string rid)
    {
        if (Parse(currentVersion) is not { } current) return null;
        using var doc = JsonDocument.Parse(json);
        UpdateInfo? best = null; Version? bestVersion = null;
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            if (r.TryGetProperty("draft", out var draft) && draft.GetBoolean()) continue;
            var tagName = r.GetProperty("tag_name").GetString() ?? "";
            // from 1.9.7 one release holds every system (its APK too); the older phone releases were "android-…" and "ios-…" of their own
            if (tagName.StartsWith("ios-", StringComparison.Ordinal) || (tagName.StartsWith("android-", StringComparison.Ordinal) && !ApkMode)) continue;
            if (Parse(r.GetProperty("tag_name").GetString() ?? "") is not { } v || v <= current || (bestVersion is not null && v <= bestVersion)) continue;
            var version = v.ToString();
            string? manifest = null;
            foreach (var a in r.GetProperty("assets").EnumerateArray())
                if (a.GetProperty("name").GetString() == DeltaUpdate.ManifestAsset(rid, version)) manifest = a.GetProperty("browser_download_url").GetString();
            if (r.TryGetProperty("prerelease", out var pre) && pre.GetBoolean() && manifest is null && !ApkMode) continue;   // a real test version is not for everyone
            var notes = r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            var page = r.GetProperty("html_url").GetString() ?? "";
            var package = PackageOf(r, version, notes, page, ApkMode ? ".apk" : portable ? "Portable" : "Setup");
            if (package is null && manifest is null) continue;
            best = (package ?? new UpdateInfo(version, notes, "", "", null, 0, page)) with { ManifestUrl = manifest };
            bestVersion = v;
        }
        return best;
    }

    /// <summary>The list of files of a version (small; only read when the release has one).</summary>
    public async Task<UpdateManifest> GetManifestAsync(string url, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("BibleStudy", AppPaths.Version));
        using var resp = await http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        return DeltaUpdate.ParseManifest(await resp.Content.ReadAsStringAsync(ct));
    }

    /// <summary>The newest release with a full package that is newer than the running version: a quick release has none, and a quick update can fail.</summary>
    public async Task<UpdateInfo?> FindFullAsync(string currentVersion, bool portable, CancellationToken ct = default)
    {
        var current = Parse(currentVersion);
        foreach (var r in await ListAsync(currentVersion, ct))
            if (Parse(r.Version) > current && (portable ? r.Portable : r.Setup) is { } package) return package;
        return null;
    }

    /// <summary>All published releases, newest first (for the patch notes). Cached in the data folder, so they can be read offline.</summary>
    public async Task<List<ReleaseNote>> ListAsync(string currentVersion, CancellationToken ct = default)
    {
        var cache = Path.Combine(AppPaths.Root, "releases-cache.json");
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repo}/releases?per_page=40");
            req.Headers.UserAgent.Add(new ProductInfoHeaderValue("BibleStudy", currentVersion));
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var resp = await http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);
            var list = ParseReleases(json);
            try { Directory.CreateDirectory(AppPaths.Root); File.WriteAllText(cache, JsonSerializer.Serialize(list)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the cache is optional */ }
            return list;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            if (File.Exists(cache)) { try { return JsonSerializer.Deserialize<List<ReleaseNote>>(File.ReadAllText(cache)) ?? []; } catch (JsonException) { } }
            throw;
        }
    }

    /// <summary>
    /// Every published version this system can switch to, newest first (Settings › "Install another version", e.g. back to an older one when a
    /// new one has a problem). Only versions with a list of files for <paramref name="rid"/> (from 1.6.7): any of them is reached by a quick
    /// update, older ones as well as newer ones. The beta and test versions are left out.
    /// </summary>
    public async Task<List<ReleaseVersion>> ListVersionsAsync(string currentVersion, string rid, CancellationToken ct = default)
    {
        var json = await GetAsync($"https://api.github.com/repos/{Repo}/releases?per_page=100", currentVersion, ct);
        return json is null ? [] : ParseVersions(json, rid);
    }

    public static List<ReleaseVersion> ParseVersions(string json, string rid)
    {
        var result = new List<(Version V, ReleaseVersion R)>();
        using var doc = JsonDocument.Parse(json);
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            if (r.TryGetProperty("draft", out var d) && d.GetBoolean()) continue;
            var tag = r.GetProperty("tag_name").GetString() ?? "";
            if (!tag.StartsWith('v') || Parse(tag) is not { } v) continue;   // "beta", the old phone releases
            var name = tag[1..];
            string? manifest = null;
            if (r.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                foreach (var a in assets.EnumerateArray())
                    if (a.GetProperty("name").GetString() == DeltaUpdate.ManifestAsset(rid, name)) manifest = a.GetProperty("browser_download_url").GetString();
            if (manifest is null) continue;
            DateTime? date = r.TryGetProperty("published_at", out var pa) && pa.GetString() is { } s && DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt) ? dt.ToLocalTime() : null;
            var full = !(r.TryGetProperty("prerelease", out var p) && p.GetBoolean());
            result.Add((v, new ReleaseVersion(name, date, r.GetProperty("html_url").GetString() ?? "", manifest, full)));
        }
        return [.. result.OrderByDescending(x => x.V).Select(x => x.R)];
    }

    /// <summary>The installer ("Setup") or the portable zip of a release, with the checksum GitHub gives; null when the release has none.</summary>
    static UpdateInfo? PackageOf(JsonElement release, string version, string notes, string page, string wanted)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var a in assets.EnumerateArray())
        {
            var name = a.GetProperty("name").GetString() ?? "";
            if (!name.Contains(wanted, StringComparison.OrdinalIgnoreCase) || name.EndsWith(".sha256")) continue;
            string? sha = null;
            if (a.TryGetProperty("digest", out var d) && d.GetString() is { } digest && digest.StartsWith("sha256:")) sha = digest["sha256:".Length..];
            return new UpdateInfo(version, notes, name, a.GetProperty("browser_download_url").GetString() ?? "", sha, a.GetProperty("size").GetInt64(), page);
        }
        return null;
    }

    public static List<ReleaseNote> ParseReleases(string json)
    {
        var result = new List<ReleaseNote>();
        using var doc = JsonDocument.Parse(json);
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            if (r.TryGetProperty("draft", out var d) && d.GetBoolean()) continue;
            // a pre-release is shown only as a quick release (it has lists of files); a real test version stays out
            if (r.TryGetProperty("prerelease", out var p) && p.GetBoolean() && !(r.TryGetProperty("assets", out var listed) && listed.ValueKind == JsonValueKind.Array && listed.EnumerateArray().Any(a => (a.GetProperty("name").GetString() ?? "").StartsWith("BibleStudy-Update-", StringComparison.Ordinal)))) continue;
            var tag = r.GetProperty("tag_name").GetString() ?? "";
            if (tag.StartsWith("android-", StringComparison.Ordinal) || tag.StartsWith("ios-", StringComparison.Ordinal)) continue;   // the phone apps have their own releases
            if (Parse(tag) is not { } v) continue;
            DateTime? date = r.TryGetProperty("published_at", out var pa) && pa.GetString() is { } s && DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt) ? dt.ToLocalTime() : null;
            var body = r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            var page = r.GetProperty("html_url").GetString() ?? "";
            result.Add(new ReleaseNote(v.ToString(), body, date, page, PackageOf(r, v.ToString(), body, page, "Setup"), PackageOf(r, v.ToString(), body, page, "Portable")));
        }
        return result.OrderByDescending(x => Parse(x.Version)).ToList();
    }

    /// <summary>
    /// The notes are written twice, German ("## Neu in …") and English ("## New in …"). Returns the part for the language
    /// (German for "de", English for all others), without the list of files at the end; the whole text when it is not in that form.
    /// </summary>
    public static string NotesFor(string notes, string lang)
    {
        var sections = new List<(string Head, List<string> Lines)>();
        foreach (var line in notes.Replace("\r", "").Split('\n'))
        {
            if (line.StartsWith("## ")) sections.Add((line[3..].Trim(), []));
            else if (sections.Count > 0) sections[^1].Lines.Add(line);
        }
        var wanted = lang == "de" ? "Neu in" : "New in";
        var hit = sections.FirstOrDefault(s => s.Head.StartsWith(wanted, StringComparison.OrdinalIgnoreCase));
        if (hit.Lines is null) hit = sections.FirstOrDefault(s => s.Head.StartsWith("New in", StringComparison.OrdinalIgnoreCase));   // notes written in English only
        if (hit.Lines is null) return notes.Trim();
        return string.Join("\n", hit.Lines.TakeWhile(l => !l.StartsWith("Dateien:", StringComparison.OrdinalIgnoreCase) && !l.StartsWith("Files:", StringComparison.OrdinalIgnoreCase))).Trim();
    }

    /// <summary>Downloads the asset into a temp folder and checks size and SHA-256 (when GitHub provides it).</summary>
    public async Task<string> DownloadAsync(UpdateInfo info, IProgress<double>? progress, CancellationToken ct = default)
    {
        var dir = Path.Combine(Path.GetTempPath(), "BibleStudy-Update-" + info.Version);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, info.AssetName);
        using var req = new HttpRequestMessage(HttpMethod.Get, info.DownloadUrl);
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("BibleStudy", AppPaths.Version));
        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? info.Size;
        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
        await using (var dst = File.Create(path))
        {
            var buf = new byte[81920]; long done = 0; int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0) { await dst.WriteAsync(buf.AsMemory(0, n), ct); done += n; if (total > 0) progress?.Report((double)done / total); }
        }
        if (info.Size > 0 && new FileInfo(path).Length != info.Size) { File.Delete(path); throw new InvalidDataException(L("Der Download ist unvollständig.")); }
        if (info.Sha256 is { } expected)
        {
            await using var fs = File.OpenRead(path);
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct));
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase)) { fs.Close(); File.Delete(path); throw new InvalidDataException(L("Die Prüfsumme der Datei stimmt nicht – Update abgebrochen.")); }
        }
        return path;
    }
}
