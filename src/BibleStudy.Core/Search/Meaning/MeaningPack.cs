using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BibleStudy.Core.Search.Meaning;

/// <summary>
/// The file behind the search in one's own words: a small multilingual language model (only what is needed to read a question) and the meaning of
/// every verse as a row of numbers, both made by tools/MeaningSearch/build_pack.py. It is downloaded once, on request; after that nothing leaves
/// the device. Layout: "BSMEAN01", length of the header (int32), the header as JSON, then the sections it names (little endian).
/// </summary>
public sealed class MeaningPack
{
    static ReadOnlySpan<byte> Magic => "BSMEAN01"u8;

    /// <summary>One way of counting verses (English, German …): the verse counts of the chapters of each book.</summary>
    public sealed record Numbering(string Name, Dictionary<string, int[]> Books);

    public sealed record Header(string Name, int Dim, int Layers, int Heads, int Ffn, int MaxTokens, int Tokens, int Verses, int Bos, int Eos, int Unk,
        float NormEps, List<Numbering> Numberings, Dictionary<string, long[]> Sections);

    readonly byte[] _data;
    readonly int _base;

    public Header Info { get; }

    MeaningPack(byte[] data)
    {
        if (data.Length < 12 || !data.AsSpan(0, 8).SequenceEqual(Magic)) throw new InvalidDataException("meaning pack: not such a file");
        var length = BitConverter.ToInt32(data, 8);
        if (length <= 0 || length > data.Length - 12) throw new InvalidDataException("meaning pack: broken header");
        Info = JsonSerializer.Deserialize<Header>(data.AsSpan(12, length), new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidDataException("meaning pack: empty header");
        _data = data; _base = 12 + length;
        foreach (var (name, at) in Info.Sections)
            if (at.Length != 2 || at[0] < 0 || at[1] < 0 || _base + at[0] + at[1] > data.Length) throw new InvalidDataException("meaning pack: section " + name);
    }

    public static MeaningPack Read(byte[] data) => new(data);
    public static MeaningPack Load(string path) => new(File.ReadAllBytes(path));

    public ReadOnlyMemory<byte> Bytes(string section) => Info.Sections.TryGetValue(section, out var at)
        ? _data.AsMemory(_base + (int)at[0], (int)at[1]) : throw new InvalidDataException("meaning pack: no section " + section);

    /// <summary>Whole numbers of one byte: a view into the file, not a copy.</summary>
    public ReadOnlySpan<sbyte> SBytes(string section) => MemoryMarshal.Cast<byte, sbyte>(Bytes(section).Span);
    public float[] Floats(string section) => MemoryMarshal.Cast<byte, float>(Bytes(section).Span).ToArray();
    public int[] Ints(string section) => MemoryMarshal.Cast<byte, int>(Bytes(section).Span).ToArray();

    /// <summary>The pieces of words the model knows, each with how likely it is.</summary>
    public (string[] Pieces, float[] Scores) Vocabulary()
    {
        var span = Bytes("vocab").Span;
        var pieces = new string[Info.Tokens]; var scores = new float[Info.Tokens];
        for (int i = 0, at = 0; i < pieces.Length; i++)
        {
            int n = BitConverter.ToUInt16(span[at..]);
            pieces[i] = Encoding.UTF8.GetString(span.Slice(at + 2, n));
            scores[i] = BitConverter.ToSingle(span[(at + 2 + n)..]);
            at += 6 + n;
        }
        return (pieces, scores);
    }

    // ---- the file on this device ------------------------------------------------------------------------------------------------

    static string Dir(string root) => Path.Combine(root, "cache", "meaning");
    public static string FilePath(string root) => Path.Combine(Dir(root), MeaningSource.FileName);
    public static bool IsReady(string root) => File.Exists(FilePath(root));

    /// <summary>Downloads the file when it is missing and checks that it is exactly the expected one.</summary>
    public static async Task EnsureAsync(HttpClient http, string root, IProgress<string>? progress, CancellationToken ct)
    {
        if (IsReady(root)) return;
        Directory.CreateDirectory(Dir(root));
        var part = FilePath(root) + ".part";
        await NaturalVoice.DownloadAsync(http, MeaningSource.Url, part, "", progress, ct);
        string hash;
        await using (var s = File.OpenRead(part)) hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(s, ct));
        if (hash != MeaningSource.Sha256)
        {
            File.Delete(part);
            throw new InvalidDataException(Loc.L("Die heruntergeladene Datei ist nicht die erwartete (Prüfsumme weicht ab)."));
        }
        // an older version of the file is of no use any more
        foreach (var old in Directory.EnumerateFiles(Dir(root), "*.bsm")) File.Delete(old);
        File.Move(part, FilePath(root), overwrite: true);
    }

    public static void Remove(string root)
    {
        try { if (Directory.Exists(Dir(root))) Directory.Delete(Dir(root), true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
