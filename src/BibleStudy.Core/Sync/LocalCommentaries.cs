using System.IO.Compression;
using System.Text.Json;
using BibleStudy.Core.Import;

namespace BibleStudy.Core.Sync;

/// <summary>
/// The commentaries the person read in (<see cref="LocalCommentaryStore"/>), for the synchronisation between the own devices: each one goes over
/// whole, packed as JSON. They travel beside the imported translations (see <see cref="SyncLibrary"/>), under names that begin with <see cref="Prefix"/>.
/// </summary>
public sealed class LocalCommentaries(LocalCommentaryStore store, Action<string>? imported = null) : ISyncBibles
{
    /// <summary>What a commentary's name begins with in the list both devices compare (an imported translation is never called so).</summary>
    public const string Prefix = "commentary\u001f";

    /// <summary>A received commentary may unpack to at most this much.</summary>
    public const long MaxText = 200L * 1024 * 1024;

    sealed record Packed(string Name, List<CommentaryEntry> Entries);

    public IReadOnlyList<string> Names() => [.. store.List().Select(c => c.Name).Where(n => n.Trim().Length > 0).Distinct(StringComparer.Ordinal)];

    public Task<byte[]?> ExportAsync(string name) => Task.Run(() =>
    {
        var id = store.List().FirstOrDefault(c => c.Name == name)?.Id;
        return id is not null && store.Export(id) is { Entries.Count: > 0 } c ? Pack(c) : null;
    });

    public Task<bool> ImportAsync(string name, byte[] packed) => Task.Run(() =>
    {
        if (Unpack(packed) is not { Entries.Count: > 0 } c) return false;
        lock (store)
        {
            if (store.List().Any(x => x.Name == name)) return false;   // read in here meanwhile: left as it is
            var id = store.Save(c with { Name = name });
            imported?.Invoke(id);
        }
        return true;
    });

    public static byte[] Pack(ParsedCommentary c)
    {
        using var packed = new MemoryStream();
        using (var gz = new GZipStream(packed, CompressionLevel.Optimal, true))
            JsonSerializer.Serialize(gz, new Packed(c.Name, [.. c.Entries]));
        return packed.ToArray();
    }

    /// <summary>A packed commentary; null when it is not one (or would unpack to more than <see cref="MaxText"/>).</summary>
    public static ParsedCommentary? Unpack(byte[] data)
    {
        try
        {
            using var gz = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
            using var text = new MemoryStream();
            var buffer = new byte[81920];
            int n;
            while ((n = gz.Read(buffer)) > 0)
            {
                if (text.Length + n > MaxText) return null;
                text.Write(buffer, 0, n);
            }
            text.Position = 0;
            return JsonSerializer.Deserialize<Packed>(text) is { Name: not null, Entries: not null } p
                && p.Entries.All(e => e is { Book: not null, Text: not null })
                ? new ParsedCommentary(p.Name, p.Entries) : null;
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or NotSupportedException) { return null; }
    }
}

/// <summary>
/// The imported translations and the read-in commentaries as one list for the sync (see <see cref="ISyncBibles"/>): a commentary's name carries
/// <see cref="LocalCommentaries.Prefix"/>, so both devices tell them apart. An older version sees such a name as a translation it cannot read and leaves it.
/// </summary>
public sealed class SyncLibrary(ISyncBibles bibles, ISyncBibles? commentaries) : ISyncBibles
{
    public IReadOnlyList<string> Names() =>
        [.. bibles.Names().Where(n => !n.StartsWith(LocalCommentaries.Prefix, StringComparison.Ordinal)),
         .. commentaries?.Names().Select(n => LocalCommentaries.Prefix + n) ?? []];

    static bool IsCommentary(string name, out string inner)
    {
        inner = name.StartsWith(LocalCommentaries.Prefix, StringComparison.Ordinal) ? name[LocalCommentaries.Prefix.Length..] : name;
        return inner.Length != name.Length;
    }

    public Task<byte[]?> ExportAsync(string name) =>
        IsCommentary(name, out var inner) ? commentaries?.ExportAsync(inner) ?? Task.FromResult<byte[]?>(null) : bibles.ExportAsync(name);

    public Task<bool> ImportAsync(string name, byte[] packed) =>
        IsCommentary(name, out var inner) ? commentaries?.ImportAsync(inner, packed) ?? Task.FromResult(false) : bibles.ImportAsync(name, packed);
}
