using System.Buffers.Binary;
using System.IO.Compression;

namespace BibleStudy.Core.Ink;

/// <summary>A point of a stroke, in points of the paper, with the pressure of the pen (0..1; 0.5 for a finger or a mouse).</summary>
public readonly record struct InkPoint(float X, float Y, float Pressure);

/// <summary>One stroke: its color (ARGB), its width in points of the paper, and whether it is the see-through marker (always the same width).</summary>
public sealed record InkStroke(uint Color, float Width, bool Marker, IReadOnlyList<InkPoint> Points);

/// <summary>
/// A handwritten page: the size of the paper and the strokes. It is kept as an ordinary PNG picture with the strokes in a chunk of its own
/// inside it, so everything that knows pictures (synchronizing, backup, sharing, export, older versions of the program) takes it along and shows
/// it, and here it can still be opened and written on.
/// </summary>
public sealed record InkDrawing(float Width, float Height, bool Ruled, IReadOnlyList<InkStroke> Strokes)
{
    // "inKt": not needed to show the picture, private, may be kept by programs that do not know it
    static readonly byte[] Chunk = "inKt"u8.ToArray();
    static readonly byte[] PngHead = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    const byte Format = 1;
    const int MaxStrokes = 20_000, MaxPoints = 2_000_000, MaxBytes = 32 * 1024 * 1024;

    /// <summary>The PNG picture with the strokes put into it (before its last chunk).</summary>
    public byte[] IntoPng(byte[] png)
    {
        var end = -1;
        foreach (var (at, _, type) in Chunks(png)) if (type.SequenceEqual("IEND"u8)) end = at;
        if (end < 0) throw new ArgumentException("not a PNG", nameof(png));
        var data = Pack();
        var chunk = new byte[data.Length + 12];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        Chunk.CopyTo(chunk, 4); data.CopyTo(chunk, 8);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), Crc(chunk.AsSpan(4, data.Length + 4)));
        return [.. png.AsSpan(0, end), .. chunk, .. png.AsSpan(end)];
    }

    /// <summary>The strokes inside a picture; null when it is an ordinary picture (or they cannot be read).</summary>
    public static InkDrawing? FromPng(byte[] png)
    {
        foreach (var (at, length, type) in Chunks(png))
            if (type.SequenceEqual(Chunk))
                try { return Unpack(png.AsSpan(at + 8, length).ToArray()); }
                catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException) { return null; }
        return null;
    }

    static IEnumerable<(int At, int Length, byte[] Type)> Chunks(byte[] png)
    {
        if (png.Length < 20 || !png.AsSpan(0, 8).SequenceEqual(PngHead)) yield break;
        for (var at = 8; at + 12 <= png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            if (length < 0 || length > png.Length - at - 12) yield break;
            yield return (at, length, png[(at + 4)..(at + 8)]);
            at += length + 12;
        }
    }

    byte[] Pack()
    {
        using var memory = new MemoryStream();
        using (var deflate = new DeflateStream(memory, CompressionLevel.Optimal, leaveOpen: true))
        using (var w = new BinaryWriter(deflate))
        {
            w.Write(Format); w.Write(Width); w.Write(Height); w.Write(Ruled); w.Write(Strokes.Count);
            foreach (var s in Strokes)
            {
                w.Write(s.Color); w.Write(s.Width); w.Write(s.Marker); w.Write(s.Points.Count);
                foreach (var p in s.Points) { w.Write(p.X); w.Write(p.Y); w.Write((byte)Math.Round(Math.Clamp(p.Pressure, 0, 1) * 255)); }
            }
        }
        return memory.ToArray();
    }

    /// <summary>Reads what <see cref="Pack"/> wrote. It can come from someone else (a shared note), so sizes are checked before they are believed.</summary>
    static InkDrawing Unpack(byte[] data)
    {
        using var plain = new MemoryStream();
        using (var deflate = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress))
        {
            var buffer = new byte[64 * 1024];
            for (int n; (n = deflate.Read(buffer)) > 0;)
            {
                if (plain.Length + n > MaxBytes) throw new InvalidDataException("too large");
                plain.Write(buffer, 0, n);
            }
        }
        plain.Position = 0;
        using var r = new BinaryReader(plain);
        static float Size(float v, float max) => float.IsFinite(v) && v > 0 && v <= max ? v : throw new InvalidDataException("size");
        static float Place(float v) => float.IsFinite(v) && Math.Abs(v) <= 100_000 ? v : throw new InvalidDataException("place");
        if (r.ReadByte() != Format) throw new InvalidDataException("format");
        var width = Size(r.ReadSingle(), 20_000); var height = Size(r.ReadSingle(), 20_000);
        var ruled = r.ReadBoolean();
        var count = r.ReadInt32();
        if (count is < 0 or > MaxStrokes) throw new InvalidDataException("strokes");
        var strokes = new List<InkStroke>(); var total = 0;
        for (var i = 0; i < count; i++)
        {
            var color = r.ReadUInt32(); var w = Size(r.ReadSingle(), 1000); var marker = r.ReadBoolean();
            var n = r.ReadInt32();
            if (n < 0 || (total += n) > MaxPoints || n > (plain.Length - plain.Position) / 9) throw new InvalidDataException("points");
            var points = new InkPoint[n];
            for (var k = 0; k < n; k++) points[k] = new(Place(r.ReadSingle()), Place(r.ReadSingle()), r.ReadByte() / 255f);
            strokes.Add(new(color, w, marker, points));
        }
        return new(width, height, ruled, strokes);
    }

    static uint Crc(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        return ~crc;
    }

    /// <summary>The part of the paper that is written on, with a margin; null when nothing is.</summary>
    public (float X, float Y, float Width, float Height)? Written(float margin = 18)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        foreach (var s in Strokes)
            foreach (var p in s.Points)
            {
                var r = s.Width / 2;
                x0 = Math.Min(x0, p.X - r); y0 = Math.Min(y0, p.Y - r); x1 = Math.Max(x1, p.X + r); y1 = Math.Max(y1, p.Y + r);
            }
        if (x1 < x0) return null;
        x0 = Math.Max(0, x0 - margin); y0 = Math.Max(0, y0 - margin); x1 = Math.Min(Width, x1 + margin); y1 = Math.Min(Height, y1 + margin);
        return x1 - x0 < 1 || y1 - y0 < 1 ? null : (x0, y0, x1 - x0, y1 - y0);
    }
}
