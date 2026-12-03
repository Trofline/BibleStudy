using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BibleStudy.Core.Storage;

namespace BibleStudy.Core.Sync;

/// <summary>
/// When each value of the person's own data (<see cref="AppData"/>) was last changed on this device, so that a setting changed on the PC and on the
/// phone between two comparisons ends as the one changed last ("last change wins"). The device notices a change itself: each time the sets are
/// collected, a value that differs from the one it saw before gets the time of now. A value that came from another device keeps that device's time.
/// Kept in a small file of its own next to the settings; it travels with the sets as the set <see cref="SetName"/> ("set\u001fkey" → UTC ticks).
/// </summary>
public sealed class AppDataTimes(string path)
{
    /// <summary>The name of the set that carries the times inside a vault copy (not merged like the others).</summary>
    public const string SetName = "@times";

    sealed class Seen
    {
        public string H { get; set; } = "";
        public long T { get; set; }
    }

    Dictionary<string, Seen>? _seen;
    readonly object _lock = new();

    static string Key(string set, string key) => set + "\u001f" + key;

    static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..16];

    Dictionary<string, Seen> Load()
    {
        if (_seen is { } had) return had;
        try { _seen = File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, Seen>>(File.ReadAllText(path)) : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { _seen = null; }
        return _seen ??= [];
    }

    void Save()
    {
        try { SafeFile.WriteAllText(path, JsonSerializer.Serialize(_seen)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the times are a help for conflicts only */ }
    }

    /// <summary>
    /// Notes what changed since the last look and gives the times of all values (as the set <see cref="SetName"/>). A value seen for the first time
    /// gets <paramref name="firstSeen"/> (set, key, value → UTC ticks; 0 = not known, e.g. a setting still at its default).
    /// </summary>
    public Dictionary<string, string> Touch(IReadOnlyDictionary<string, Dictionary<string, string>> sets, Func<string, string, string, long>? firstSeen = null, DateTime? now = null)
    {
        lock (_lock)
        {
            var seen = Load();
            var changed = false;
            var ticks = (now ?? DateTime.UtcNow).Ticks;
            var present = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (set, values) in sets)
            {
                if (set == SetName) continue;
                foreach (var (key, value) in values)
                {
                    var k = Key(set, key);
                    present.Add(k);
                    var h = Hash(value);
                    if (seen.TryGetValue(k, out var s))
                    {
                        if (s.H == h) continue;
                        s.H = h; s.T = ticks;
                    }
                    else seen[k] = new Seen { H = h, T = firstSeen?.Invoke(set, key, value) ?? 0 };
                    changed = true;
                }
            }
            foreach (var k in seen.Keys.Where(k => !present.Contains(k)).ToList()) { seen.Remove(k); changed = true; }
            if (changed) Save();
            return seen.ToDictionary(e => e.Key, e => e.Value.T.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparer.Ordinal);
        }
    }

    /// <summary>A value came from another device: it counts as changed when it was changed there, not now.</summary>
    public void Adopt(string set, string key, string value, long ticks)
    {
        lock (_lock)
        {
            var seen = Load();
            seen[Key(set, key)] = new Seen { H = Hash(value), T = ticks };
            Save();
        }
    }

    /// <summary>The times of one set out of the set <see cref="SetName"/> (null when the other device sent none: an older version).</summary>
    public static Dictionary<string, long>? Of(IReadOnlyDictionary<string, Dictionary<string, string>>? sets, string set)
    {
        if (sets?.GetValueOrDefault(SetName) is not { } times) return null;
        var prefix = set + "\u001f";
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (k, v) in times)
            if (k.StartsWith(prefix, StringComparison.Ordinal) && long.TryParse(v, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var t))
                result[k[prefix.Length..]] = t;
        return result;
    }
}
