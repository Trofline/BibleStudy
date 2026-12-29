using System.IO.Compression;
using System.Text;
using BibleStudy.Core.Import;

namespace BibleStudy.Core.Sync;

/// <summary>
/// The imported translations of a <see cref="LocalBibleStore"/> for the synchronisation between the own devices: each one goes over whole and
/// without loss, as the program's .txt format (<see cref="BibleTextFile"/>, with Strong's numbers, footnotes, headings and the words of Jesus), packed.
/// </summary>
public sealed class LocalBibles(LocalBibleStore store, Action<string>? imported = null, Action<string>? renewed = null) : ISyncBibles
{
    /// <summary>A received translation may unpack to at most this much text (a whole Bible with Strong's numbers is around 15 MB).</summary>
    public const long MaxText = 200L * 1024 * 1024;

    /// <summary>
    /// A translation that was read again with a better import is offered a second time under such a name: prefix, version of the import, "|", its name.
    /// A device that has it from the older import does not list this name, asks for it and puts it in the place of its copy. An older version of the
    /// program sees a translation it cannot read (<see cref="RenewedMagic"/>) and leaves it.
    /// </summary>
    const string RenewedPrefix = "\u0001renewed|";
    const string RenewedMagic = "#BIBLESTUDY-RENEWED\n";

    public static bool IsRenewed(string name) => name.StartsWith(RenewedPrefix, StringComparison.Ordinal);

    /// <summary>The name of the translation as people know it.</summary>
    public static string PlainName(string name) => Renewal(name)?.Name ?? name;

    static (int Made, string Name)? Renewal(string name) =>
        IsRenewed(name) && name[RenewedPrefix.Length..].Split('|', 2) is [var made, { Length: > 0 } plain] && int.TryParse(made, out var n) && n > 0 ? (n, plain) : null;

    public IReadOnlyList<string> Names() =>
        [.. store.GetTranslationsAsync().GetAwaiter().GetResult().Select(t => t.Name).Where(n => n.Trim().Length > 0).Distinct(StringComparer.Ordinal),
         .. store.Renewed().Where(r => r.Name.Trim().Length > 0).Select(r => RenewedPrefix + r.Made + "|" + r.Name)];

    public Task<byte[]?> ExportAsync(string name) => Task.Run(() =>
    {
        if (Renewal(name) is { } renewal)
            return store.Renewed().FirstOrDefault(r => r.Name == renewal.Name && r.Made == renewal.Made) is { Id: { } its } && store.Load(its) is { Verses.Count: > 0 } better
                ? Zip(RenewedMagic + BibleTextFile.Write(better)) : null;
        var id = store.GetTranslationsAsync().GetAwaiter().GetResult().FirstOrDefault(t => t.Name == name)?.Id;
        return id is not null && store.Load(id) is { Verses.Count: > 0 } bible ? Pack(bible, store.MadeBy(id)) : null;
    });

    public Task<bool> ImportAsync(string name, byte[] packed) => Task.Run(() =>
    {
        if (Renewal(name) is { } renewal) return TakeRenewed(renewal.Name, renewal.Made, packed);
        if (Unpack(packed) is not { } text) return false;
        var bible = BibleTextFile.Read(text.Split('\n'), name, Loc.Code);
        if (bible.Verses.Count == 0) return false;
        // the name the other device lists is the one both sides know it by (the next comparison finds it here then)
        if (bible.Name != name) bible = bible with { Name = name };
        lock (store)
        {
            if (store.GetTranslationsAsync().GetAwaiter().GetResult().Any(t => t.Name == name)) return false;   // imported here meanwhile: left as it is
            var id = store.Save(bible);
            if (MadeOf(text) is > 0 and var made) store.SetMade(id, made);   // so the same text does not come a second time as a renewed one
            imported?.Invoke(id);
        }
        return true;
    });

    /// <summary>The better reading of another device takes the place of the older one here. One that was deleted here does not come back.</summary>
    bool TakeRenewed(string name, int made, byte[] packed)
    {
        if (UnzipText(packed) is not { } text || !text.StartsWith(RenewedMagic, StringComparison.Ordinal)) return false;
        var better = BibleTextFile.Read(text[RenewedMagic.Length..].Split('\n'), name, Loc.Code);
        string id;
        lock (store)
        {
            if (store.GetTranslationsAsync().GetAwaiter().GetResult().FirstOrDefault(t => t.Name == name)?.Id is not { } mine || store.MadeBy(mine) >= made || store.Load(mine) is not { } old) return false;
            var (outcome, bible) = Reimport.Combine(old, better, store.ChoicesOf(mine));
            if (outcome != Reimport.Outcome.Fine) return false;
            store.Renew(id = mine, bible with { LanguageCode = better.LanguageCode, ShortName = better.ShortName }, null, made);
        }
        renewed?.Invoke(id);
        return true;
    }

    /// <summary>A translation as packed .txt (text shrinks to about a quarter).</summary>
    /// <param name="made">The import that made the text (0 = not known); an older version of the program passes over that line.</param>
    public static byte[] Pack(ParsedBible bible, int made = 0)
    {
        var text = BibleTextFile.Write(bible);
        return Zip(made > 0 ? text.Insert(text.IndexOf('\n') + 1, MadeLine + made + "\n") : text);
    }

    const string MadeLine = "#MADE\t";

    static int MadeOf(string text)
    {
        var start = text.IndexOf('\n') + 1;
        if (start == 0 || string.CompareOrdinal(text, start, MadeLine, 0, MadeLine.Length) != 0) return 0;
        start += MadeLine.Length;
        var end = text.IndexOf('\n', start);
        return end > 0 && int.TryParse(text[start..end], out var made) ? made : 0;
    }

    static byte[] Zip(string text)
    {
        using var packed = new MemoryStream();
        using (var gz = new GZipStream(packed, CompressionLevel.Optimal, true))
            gz.Write(new UTF8Encoding(false).GetBytes(text));
        return packed.ToArray();
    }

    /// <summary>Unpacks received text, never more than <see cref="MaxText"/>; null when it is not packed text of the program's format.</summary>
    public static string? Unpack(byte[] data) =>
        UnzipText(data) is { } text && BibleTextFile.IsOwnFormat(text[..Math.Min(text.Length, 400)].Split('\n')) ? text : null;

    static string? UnzipText(byte[] data)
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
            return new UTF8Encoding(false).GetString(text.GetBuffer(), 0, (int)text.Length);
        }
        catch (InvalidDataException) { return null; }
    }
}
