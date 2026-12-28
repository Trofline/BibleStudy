using System.Text;
using BibleStudy.Core.Materials;

namespace BibleStudy.Core.Sync;

/// <summary>
/// The files of the materials folder for the synchronisation between the own devices (only in the same network, see <see cref="LanSync.Materials"/>): a file is known by
/// its place below the folder ("Kurs/Lektion 1.pdf"). A file that is missing comes over; one of the same name on both sides is left as it is, nothing is overwritten or deleted.
/// </summary>
/// <param name="folder">The materials folder of this device (it may change; it need not exist yet).</param>
/// <param name="look">How long the list of the files counts before the folder is read again (it may be large, and a device asks every few seconds).</param>
/// <param name="subfolders">Whether files in sub-folders belong to the materials here (null = yes).</param>
public sealed class LocalMaterials(Func<string> folder, TimeSpan look = default, Func<bool>? subfolders = null) : ISyncBibles
{
    /// <summary>Bigger files stay where they are: a phone keeps a file in memory while it goes over.</summary>
    public const long MaxFile = 50L * 1024 * 1024;

    readonly object _gate = new();
    (string Folder, DateTime At, Dictionary<string, string> Files)? _seen;

    /// <summary>Name for the other devices → path here.</summary>
    Dictionary<string, string> Files()
    {
        var root = folder();
        lock (_gate)
        {
            if (_seen is { } s && s.Folder == root && DateTime.UtcNow - s.At < look) return s.Files;
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (root.Length > 0)
                try
                {
                    foreach (var f in MaterialReader.Scan(root, subfolders?.Invoke() ?? true))
                    {
                        var name = Path.GetRelativePath(root, f).Replace(Path.DirectorySeparatorChar, '/').Normalize(NormalizationForm.FormC);   // (a Mac writes ü in two signs)
                        if (IsSafe(name) && new FileInfo(f).Length is > 0 and <= MaxFile) files.TryAdd(name, f);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { LogBook.Current?.Write(ex); }
            _seen = (root, DateTime.UtcNow, files);
            return files;
        }
    }

    /// <summary>A place below the folder that every system can write, and a kind of file that belongs in the materials (the name comes from another device).</summary>
    public static bool IsSafe(string name) =>
        name.Length is > 0 and <= 400 && MaterialReader.Listed.Contains(Path.GetExtension(name))
        && name.Split('/').All(p => p.Trim().Length > 0 && !p.StartsWith('.') && !p.StartsWith("~$", StringComparison.Ordinal) && !p.EndsWith('.') && !p.EndsWith(' ')
            && !p.Any(c => c < ' ' || "\\:*?\"<>|".Contains(c)));

    public IReadOnlyList<string> Names() { var files = Files(); lock (_gate) return [.. files.Keys]; }

    public async Task<byte[]?> ExportAsync(string name)
    {
        string? path;
        var files = Files();
        lock (_gate) if (!files.TryGetValue(name, out path)) return null;
        try { return new FileInfo(path) is { Exists: true, Length: > 0 and <= MaxFile } ? await File.ReadAllBytesAsync(path) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }   // open in another program: the next round
    }

    public async Task<bool> ImportAsync(string name, byte[] packed)
    {
        var root = folder();
        if (root.Length == 0 || packed.Length == 0 || packed.Length > MaxFile || !IsSafe(name)) return false;
        var target = Path.Combine([root, .. name.Split('/')]);
        var half = target + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            if (File.Exists(target)) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllBytesAsync(half, packed);
            File.Move(half, target);   // never over a file that came meanwhile
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogBook.Current?.Write(ex);
            try { File.Delete(half); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return false;
        }
        lock (_gate) if (_seen is { } s && s.Folder == root) s.Files.TryAdd(name, target);
        return true;
    }
}
