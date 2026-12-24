using BibleStudy.Core.Rooms;
using SkiaSharp;

namespace BibleStudy.App;

/// <summary>
/// The surfaces of the 3D places (sand, stone, gold, woven curtains, carved panels …), all drawn by the program itself when a place is opened for
/// the first time: one picture with a square for each <see cref="Stuff"/>, whose edges run on around it so that it can be made smaller cleanly.
/// </summary>
static class RoomTextures
{
    public const int Size = 256, Edge = 32, Pitch = Size + 2 * Edge, Columns = 6;

    static SKImage? s_all;
    static readonly Lock s_lock = new();
    public static SKImage All { get { lock (s_lock) return s_all ??= Build(); } }

    /// <summary>The upper left corner of a square; the picture in it is <see cref="Size"/> wide.</summary>
    public static (float X, float Y) At(Stuff s) => ((int)s % Columns * Pitch + Edge, (int)s / Columns * Pitch + Edge);

    static SKImage Build()
    {
        var kinds = Enum.GetValues<Stuff>(); var tiles = new SKBitmap[kinds.Length];
        Parallel.ForEach(kinds, k => tiles[(int)k] = Tile(k));
        var rows = (kinds.Length + Columns - 1) / Columns;
        using var all = SKSurface.Create(new SKImageInfo(Columns * Pitch, rows * Pitch, SKColorType.Rgba8888, SKAlphaType.Premul));
        all.Canvas.Clear();
        foreach (var k in kinds)
        {
            var (x, y) = At(k); using var tile = tiles[(int)k]; using var image = SKImage.FromBitmap(tile);
            // alone (a flame): nothing around it; else it repeats into the edge
            var alone = k is Stuff.Flame or Stuff.Smoke or Stuff.Blob;
            using var shader = image.ToShader(alone ? SKShaderTileMode.Decal : SKShaderTileMode.Repeat, alone ? SKShaderTileMode.Decal : SKShaderTileMode.Repeat, SKMatrix.CreateTranslation(x, y));
            using var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Src };
            all.Canvas.DrawRect(x - Edge, y - Edge, Pitch, Pitch, paint);
        }
        return all.Snapshot();
    }

    // ---- noise that repeats ---------------------------------------------------------------------------------------------

    static float Hash(int x, int y, int seed)
    {
        var h = (uint)(x * 374761393 + y * 668265263 + seed * 974634777); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
    }

    /// <summary>Soft noise 0…1 with so many cells across the square (it repeats after it).</summary>
    static float Noise(float x, float y, int cellsX, int cellsY, int seed)
    {
        x = x / Size * cellsX; y = y / Size * cellsY; int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y); float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float H(int a, int b) => Hash(((a % cellsX) + cellsX) % cellsX, ((b % cellsY) + cellsY) % cellsY, seed);
        float top = H(ix, iy) + (H(ix + 1, iy) - H(ix, iy)) * fx, low = H(ix, iy + 1) + (H(ix + 1, iy + 1) - H(ix, iy + 1)) * fx;
        return top + (low - top) * fy;
    }

    static float Cloudy(float x, float y, int cells, int seed, int octaves = 4)
    {
        float sum = 0, w = 0.5f, all = 0;
        for (var i = 0; i < octaves; i++) { sum += Noise(x, y, cells << i, cells << i, seed + i) * w; all += w; w /= 2; }
        return sum / all;
    }

    static SKBitmap Paint(Func<int, int, (float R, float G, float B)> color)
    {
        var bmp = new SKBitmap(new SKImageInfo(Size, Size, SKColorType.Rgba8888, SKAlphaType.Premul)); var px = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
            {
                var (r, g, b) = color(x, y); var i = (y * Size + x) * 4;
                px[i] = (byte)Math.Clamp(r * 255, 0, 255); px[i + 1] = (byte)Math.Clamp(g * 255, 0, 255); px[i + 2] = (byte)Math.Clamp(b * 255, 0, 255); px[i + 3] = 255;
            }
        System.Runtime.InteropServices.Marshal.Copy(px, 0, bmp.GetPixels(), px.Length);
        return bmp;
    }

    static (float, float, float) Mix((float R, float G, float B) a, (float R, float G, float B) b, float t) => (a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
    static (float R, float G, float B) C(uint c, float k = 1) => ((c >> 16 & 255) / 255f * k, (c >> 8 & 255) / 255f * k, (c & 255) / 255f * k);

    /// <summary>Drawn over a ground: the pattern first as a dark and a light copy beside it (as if raised), then itself.</summary>
    static SKBitmap Raised(SKBitmap ground, Action<SKCanvas, SKPaint> draw, float deep = 1.6f, byte alpha = 150, SKColor? body = null)
    {
        using var canvas = new SKCanvas(ground); using var p = new SKPaint { IsAntialias = true };
        canvas.Save(); canvas.Translate(deep, deep); p.Color = new SKColor(40, 24, 8, alpha); draw(canvas, p); canvas.Restore();
        canvas.Save(); canvas.Translate(-deep * 0.8f, -deep * 0.8f); p.Color = new SKColor(255, 250, 235, alpha); draw(canvas, p); canvas.Restore();
        p.Color = body ?? new SKColor(226, 220, 208); draw(canvas, p);
        return ground;
    }

    static SKPath PathOf(string svg) => SKPath.ParseSvgPathData(svg);

    // the figures of the carvings and curtains, in a field of 128 x 128
    const string Palm = "M61 124 C62 100 60 80 62 60 L66 60 C68 80 66 100 67 124Z M64 62 C52 40 34 38 20 50 C36 44 50 50 64 62Z M64 62 C76 40 94 38 108 50 C92 44 78 50 64 62Z M64 60 C50 26 34 20 22 24 C40 28 52 42 64 60Z M64 60 C78 26 94 20 106 24 C88 28 76 42 64 60Z M64 60 C56 30 58 14 64 4 C70 14 72 30 64 60Z M64 62 C50 56 32 60 26 76 C38 66 52 62 64 62Z M64 62 C78 56 96 60 102 76 C90 66 76 62 64 62Z M54 118 L74 118 L80 126 L48 126Z";
    const string Cherub = "M64 10 A9 10 0 1 1 63.9 10Z M54 34 C58 30 70 30 74 34 L78 60 L84 120 L44 120 L50 60Z M52 38 C34 22 18 20 4 28 C12 32 14 36 12 42 C18 42 20 46 18 52 C24 50 28 54 26 62 C32 58 36 62 36 72 C42 66 48 60 51 54Z M76 38 C94 22 110 20 124 28 C116 32 114 36 116 42 C110 42 108 46 110 52 C104 50 100 54 102 62 C96 58 92 62 92 72 C86 66 80 60 77 54Z";
    const string Flower = "M64 40 C56 24 72 24 64 40Z M64 40 C80 32 80 48 64 40Z M64 40 C72 56 56 56 64 40Z M64 40 C48 48 48 32 64 40Z";

    static void Figure(SKCanvas c, SKPaint p, string svg, float x, float y, float size)
    {
        using var path = PathOf(svg); c.Save(); c.Translate(x, y); c.Scale(size / 128); c.DrawPath(path, p); c.Restore();
    }

    // the letters as they were written before the exile (Old Hebrew), as strokes in a field of 10 x 10; a = alef … t = taw
    static readonly Dictionary<char, string> Letters = new()
    {
        ['a'] = "M9 1L1 5L9 9M6 0L6 10", ['b'] = "M7 5L3 4L6 1L7 5L7 8L3 9", ['g'] = "M7 9L7 1L3 4", ['d'] = "M6 1L2 6L8 6Z", ['h'] = "M7 0L7 10M7 1L2 2M7 4L2 5M7 7L2 8", ['w'] = "M6 10L6 5L3 1M6 5L9 2", ['z'] = "M2 2L8 2M5 2L5 8M2 8L8 8",
        ['x'] = "M2 0L2 10M8 0L8 10M2 2L8 2M2 5L8 5M2 8L8 8", ['j'] = "M3 2L8 1L7 5L3 5M7 5L6 9L2 9", ['k'] = "M7 10L6 4L3 1M6 4L8 0", ['l'] = "M6 0L5 8L8 9", ['m'] = "M8 10L7 3L5 5L4 2L2 5L1 2", ['n'] = "M7 10L6 4L3 5L3 1", ['o'] = "M5 2A3 3 0 1 1 4.9 2Z",
        ['p'] = "M7 10C6 6 7 2 3 2", ['c'] = "M7 10L7 1L5 4L3 1L2 4", ['q'] = "M5 0L5 10M5 0.5A2.6 2.6 0 1 1 4.9 0.5Z", ['r'] = "M7 10L7 1L2 4L7 6", ['s'] = "M1 2L3 8L5 3L7 8L9 2", ['t'] = "M2 2L8 8M8 2L2 8",
    };

    /// <summary>Stone with the first words of five commandments (Exodus 20) cut into it, read from the right to the left.</summary>
    static SKBitmap Written(string[] lines)
    {
        var bmp = Paint((x, y) => { var n = Cloudy(x, y, 6, 201, 5); var k = Math.Min(Math.Min(x, y), Math.Min(Size - 1 - x, Size - 1 - y)) < 5 ? 0.86f : 1; var (r, g, b) = Mix(C(0xB7A88C), C(0xE2D7BF), n * 0.85f + Hash(x, y, 202) * 0.15f); return (r * k, g * k, b * k); });
        using var canvas = new SKCanvas(bmp); using var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        foreach (var (by, color, wide) in new[] { (0.9f, new SKColor(255, 250, 235, 170), 3.0f), (0, new SKColor(58, 42, 28), 3.2f) })
            for (var row = 0; row < lines.Length; row++)
            {
                // the tablet is higher than wide: letters in the square picture are drawn wider
                const float w = 21, h = 23; var x = 236f;
                foreach (var letter in lines[row])
                {
                    if (letter == ' ') { x -= w * 0.45f; continue; }
                    x -= w; using var path = PathOf(Letters[letter]); canvas.Save(); canvas.Translate(x + by, 24 + row * 45 + by); canvas.Scale(w * 0.082f, h * 0.1f); p.Color = color; p.StrokeWidth = wide / 2; canvas.DrawPath(path, p); canvas.Restore();
                }
            }
        return bmp;
    }

    static SKBitmap Tile(Stuff kind)
    {
        switch (kind)
        {
            case Stuff.LawOne: return Written(["ankj jhwh", "la jhjh lk", "la tsa", "zkwr at jwm", "kbd at abjk"]);
            case Stuff.LawTwo: return Written(["la trcx", "la tnap", "la tgnb", "la tonh", "la txmd"]);
            case Stuff.Sand: return Paint((x, y) =>
            {
                float n = Cloudy(x, y, 4, 1), g = Hash(x, y, 3), r = MathF.Sin((y + 26 * Noise(x, y, 4, 4, 9)) / Size * MathF.Tau * 14) * 0.5f + 0.5f;
                return Mix(C(0xD9B98C), C(0xF0D9B0), n * 0.75f + r * 0.13f + g * 0.14f);
            });
            case Stuff.Earth: return Paint((x, y) => Mix(C(0x8D6C4C), C(0xB8946C), Cloudy(x, y, 5, 11) * 0.8f + Hash(x, y, 12) * 0.2f));
            case Stuff.Rock: return Paint((x, y) =>
            {
                var n = Cloudy(x, y, 5, 21, 5); var crack = MathF.Abs(Cloudy(x, y, 4, 27) - 0.5f) < 0.012f ? 0.86f : 1;
                var (r, g, b) = Mix(C(0xB9A78C), C(0xF0E4CC), n * 0.9f + Hash(x, y, 22) * 0.1f); return (r * crack, g * crack, b * crack);
            });
            case Stuff.Grass: return Paint((x, y) =>
            {
                float n = Cloudy(x, y, 5, 31), g = Noise(x, y, 128, 48, 32) * 0.6f + Hash(x, y, 33) * 0.4f;
                return Mix(Mix(C(0x7F9150), C(0xB3B870), g), C(0xC9B384), Math.Clamp((n - 0.42f) * 2.4f, 0, 0.75f));
            });
            case Stuff.Paving or Stuff.Ashlar or Stuff.Bricks:
            {
                int rows = kind == Stuff.Paving ? 4 : kind == Stuff.Ashlar ? 5 : 8, across = kind == Stuff.Paving ? 3 : kind == Stuff.Ashlar ? 2 : 4;
                return Paint((x, y) =>
                {
                    float h = Size / (float)rows, w = Size / (float)across; var row = (int)(y / h); var shift = row % 2 == 0 ? 0 : w * 0.5f; if (kind == Stuff.Paving) shift = Hash(row, 5, 41) * w;
                    var col = (int)MathF.Floor((x - shift + Size) / w) % across; float fx = ((x - shift + Size) % w) , fy = y % h;
                    var joint = Math.Min(Math.Min(fx, w - fx), Math.Min(fy, h - fy)); var tone = Hash(col, row, 42) * 0.55f + Cloudy(x, y, 8, 43 + row * 3 + col) * 0.45f;
                    var (r, g, b) = Mix(C(0xCDBB9C), C(0xF2E8D2), tone);
                    var k = joint < 1.6f ? 0.70f : joint < 3.2f ? 0.90f : fy < 5 || fx < 5 ? 1.05f : 1; return (r * k, g * k, b * k);
                });
            }
            case Stuff.Marble: return Paint((x, y) =>
            {
                float n = Cloudy(x, y, 3, 51, 5), v = MathF.Abs(MathF.Sin((x / (float)Size + n * 1.6f) * MathF.Tau)); var vein = MathF.Pow(1 - v, 7);
                var row = y / 64; var joint = y % 64 < 1.5f || (x + row % 2 * 64) % 128 < 1.5f ? 0.84f : 1; var (r, g, b) = Mix(C(0xFBF8F2), C(0xCFC9C0), vein * 0.55f + n * 0.12f); return (r * joint, g * joint, b * joint);
            });
            case Stuff.Planks: return Paint((x, y) => Board(x, y, 4, 0x9C7146, 0xD2A673, 61));
            case Stuff.Cedar: return Paint((x, y) => Board(x, y, 3, 0x7E4526, 0xBA7748, 71));
            case Stuff.Metal: return Paint((x, y) => { var v = 0.80f + 0.14f * Cloudy(x, y, 4, 81) + 0.05f * Noise(x, y, 6, 64, 82) + 0.03f * Hash(x, y, 83); return (v, v, v * 0.985f); });
            case Stuff.Knobs:   // two rows of ten round knobs
                return Paint((x, y) => { float u = (x + 0.5f) % 25.6f / 12.8f - 1, v = (y % 128 - 64) / 52f, r = u * u + v * v; var k = r < 0.9f ? 0.62f + 0.42f * MathF.Max(0, 0.75f - 0.45f * v - 0.3f * u) * MathF.Sqrt(1 - r) : 0.50f; return (k, k, k * 0.985f); });
            case Stuff.Net:     // a net of chains
                return Paint((x, y) =>
                {
                    float a = (x + y) % 64, b = (x - y + 256) % 64; var chain = MathF.Min(MathF.Min(a, 64 - a), MathF.Min(b, 64 - b)); var link = (y % 16 < 8 ? 0.92f : 0.78f);
                    var k = chain < 6 ? link + 0.1f * (1 - chain / 6) : 0.58f; return (k, k, k * 0.985f);
                });
            case Stuff.Feather:
            {
                var bmp = Paint((x, y) => { var v = 0.82f + 0.12f * Noise(x, y, 24, 6, 85); return (v, v, v); });
                return Raised(bmp, (c, p) => { p.Style = SKPaintStyle.Stroke; p.StrokeWidth = 3; for (var i = 0; i < 4; i++) c.DrawLine(32 + i * 64, 0, 32 + i * 64, 256, p); p.StrokeWidth = 2; for (var i = 0; i < 4; i++) for (var j = 0; j < 12; j++) { c.DrawLine(32 + i * 64, j * 22, 8 + i * 64, j * 22 + 20, p); c.DrawLine(32 + i * 64, j * 22, 56 + i * 64, j * 22 + 20, p); } }, 1.5f, 90, new SKColor(225, 225, 222));
            }
            case Stuff.Carved:
            {
                var bmp = Paint((x, y) => { var v = 0.80f + 0.10f * Cloudy(x, y, 6, 91) + 0.03f * Hash(x, y, 92); return (v, v, v * 0.98f); });
                return Raised(bmp, (c, p) =>
                {
                    p.Style = SKPaintStyle.Stroke; p.StrokeWidth = 5; c.DrawRect(5, 5, 246, 246, p); p.StrokeWidth = 2.5f; c.DrawRect(15, 15, 226, 226, p); p.Style = SKPaintStyle.Fill;
                    Figure(c, p, Cherub, 20, 34, 128); Figure(c, p, Palm, 126, 30, 132); foreach (var x in new[] { 8, 64, 120 }) { Figure(c, p, Flower, x, 182, 96); Figure(c, p, Flower, x, -10, 64); }
                }, 2.2f, 170);
            }
            case Stuff.Linen: return Paint((x, y) =>
            {
                var weave = ((x / 2 + y / 2) % 2 == 0 ? 0.965f : 1) * (0.95f + 0.05f * Noise(x, y, 64, 4, 101)) * (0.95f + 0.06f * Cloudy(x, y, 4, 102)); var (r, g, b) = C(0xFBF7EE); return (r * weave, g * weave, b * weave);
            });
            case Stuff.Goat: return Paint((x, y) => { var v = 0.42f + 0.22f * Noise(x, y, 96, 10, 111) + 0.18f * Noise(x, y, 40, 40, 112) + 0.1f * Cloudy(x, y, 4, 113); return (v * 1.04f, v * 0.96f, v * 0.88f); });
            case Stuff.Hide: return Paint((x, y) => { var v = 0.72f + 0.20f * Cloudy(x, y, 6, 121, 5) + 0.06f * Hash(x, y, 122); if ((x + (int)(6 * Noise(x, y, 4, 8, 123))) % 128 < 2) v *= 0.8f; return (v, v, v); });
            case Stuff.Straw: return Paint((x, y) => Mix(C(0xA98544), C(0xEBCF86), Noise(x + 0.35f * y, y, 90, 14, 131) * 0.6f + Noise(x, y + 0.3f * x, 16, 80, 132) * 0.4f));
            case Stuff.Water: return Paint((x, y) =>
            {
                float n = Cloudy(x, y, 5, 141, 4), w = MathF.Sin((y + 40 * n) / Size * MathF.Tau * 9) * 0.5f + 0.5f; return Mix(C(0x3E7E93), C(0xB8DEE6), MathF.Pow(w, 3) * 0.45f + n * 0.35f);
            });
            case Stuff.Woven:
            {
                // blue, purple and scarlet yarn and fine twisted linen
                uint[] band = [0x2F4E9E, 0xF3ECDD, 0x6E2F7C, 0xF3ECDD, 0xB52B34, 0xF3ECDD]; int[] wide = [52, 8, 60, 8, 60, 8]; // 196 … the rest is blue again
                return Paint((x, y) =>
                {
                    var at = x; var i = 0; while (i < 6 && at >= wide[i]) at -= wide[i++]; var c = i < 6 ? band[i] : 0x2F4E9Eu;
                    var thread = ((x + y) % 4 < 2 ? 0.93f : 1.03f) * (0.93f + 0.1f * Noise(x, y, 48, 48, 151));
                    var (r, g, b) = C(c); if (c != 0xF3ECDD && MathF.Abs(at - wide[Math.Min(i, 5)] / 2f) + MathF.Abs(y % 32 - 16) is > 7 and < 10) (r, g, b) = C(0xE3C27A); return (r * thread, g * thread, b * thread);
                });
            }
            case Stuff.Veil:
            {
                var ground = Paint((x, y) =>
                {
                    var t = MathF.Abs(x - 128) / 128f; var c = Mix(Mix(C(0x34489A), C(0x6B2C78), Math.Clamp(y / 150f, 0, 1)), C(0xA62A36), Math.Clamp((y - 150) / 90f, 0, 1)); var k = ((x + y) % 4 < 2 ? 0.94f : 1.04f) * (1.0f - 0.10f * t) * (0.94f + 0.1f * Noise(x, y, 40, 40, 161)); return (c.Item1 * k, c.Item2 * k, c.Item3 * k);
                });
                using var canvas = new SKCanvas(ground); using var p = new SKPaint { IsAntialias = true, Color = new SKColor(0xE9, 0xC2, 0x6A) };
                Figure(canvas, p, Cherub, 38, 34, 180);
                p.Style = SKPaintStyle.Stroke; p.StrokeWidth = 3; canvas.DrawLine(0, 6, 256, 6, p); canvas.DrawLine(0, 228, 256, 228, p); p.StrokeWidth = 1.5f; canvas.DrawLine(0, 12, 256, 12, p); canvas.DrawLine(0, 222, 256, 222, p); p.Style = SKPaintStyle.Fill;
                for (var i = 0; i < 8; i++) { Figure(canvas, p, Flower, i * 32 - 16, 226, 64); canvas.DrawCircle(i * 32 + 16, 19, 2.4f, p); }
                p.Color = new SKColor(0xF6, 0xE7, 0xC2, 190); using var gap = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, Color = new SKColor(0x54, 0x2A, 0x60, 170) };
                for (var i = 0; i < 4; i++) { canvas.DrawLine(112 + i * 11, 116, 108 + i * 13, 200, gap); canvas.DrawLine(52 + i * 14, 74 + i * 6, 76 + i * 11, 118 - i * 4, gap); canvas.DrawLine(204 - i * 14, 74 + i * 6, 180 - i * 11, 118 - i * 4, gap); }
                return ground;
            }
            case Stuff.Inlay:
            {
                var bmp = Paint((x, y) => { int cx = x / 32, cy = y / 32; var v = ((cx + cy) % 2 == 0 ? 0.92f : 0.80f) * (0.94f + 0.08f * Cloudy(x, y, 6, 171)); var edge = x % 32 < 1 || y % 32 < 1 ? 0.86f : 1; return (v * edge, v * edge * 0.97f, v * edge * 0.9f); });
                return bmp;
            }
            case Stuff.Glow or Stuff.Plain: return Paint((x, y) => kind == Stuff.Glow ? (1, 1, 1) : (0.95f + 0.05f * Hash(x / 2, y / 2, 181), 0.95f + 0.05f * Hash(x / 2, y / 2, 181), 0.95f + 0.05f * Hash(x / 2, y / 2, 181)));
            case Stuff.Flame: return Alone((x, y) =>
            {
                // a drop: round below, drawn out above
                float u = (x - 128) / 128f, v = y / 256f; var half = v < 0.70f ? 0.50f * MathF.Pow(v / 0.70f, 1.35f) : 0.50f * MathF.Sqrt(MathF.Max(0, 1 - MathF.Pow((v - 0.70f) / 0.27f, 2)));
                var d = half <= 0.001f ? 2 : MathF.Abs(u) / half; var a = Math.Clamp((1 - d) * 2.2f, 0, 1); var hot = Math.Clamp((1 - d) * 1.3f, 0, 1) * Math.Clamp(v * 1.5f, 0, 1);
                var c = Mix(Mix(C(0xF25A12), C(0xFFB52E), Math.Clamp(hot * 2, 0, 1)), C(0xFFF9DC), Math.Clamp(hot * 2 - 0.9f, 0, 1)); return (c.Item1, c.Item2, c.Item3, a * a * (3 - 2 * a));
            });
            case Stuff.Smoke: return Alone((x, y) =>
            {
                float u = (x - 128) / 128f, v = (y - 128) / 128f, r = MathF.Sqrt(u * u + v * v), n = Cloudy(x, y, 4, 191, 5); var a = Math.Clamp((1 - r) * 1.5f - (1 - n) * 0.9f + 0.15f, 0, 1) * Math.Clamp((1 - r) * 5, 0, 1); var l = 0.86f + 0.14f * n - 0.1f * v; return (l, l, l, a * 0.85f);
            });
            default: return Alone((x, y) => { float u = (x - 128) / 128f, v = (y - 128) / 128f; var a = Math.Clamp(1 - MathF.Sqrt(u * u + v * v), 0, 1); return (1, 1, 1, a * a); });
        }
    }

    static (float, float, float) Board(int x, int y, int boards, uint dark, uint light, int seed)
    {
        var w = Size / boards; var i = x / w; var at = x % w; var tone = Hash(i, 1, seed) * 0.4f; var grain = Noise(x + 5 * Noise(x, y, 4, 3, seed + 2), y, 96, 5, seed + 1);
        var (r, g, b) = Mix(C(dark), C(light), tone + grain * 0.45f + 0.15f * Cloudy(x, y, 4, seed + 3)); var k = at < 2 ? 0.55f : at < 4 ? 0.85f : at > w - 3 ? 0.9f : 1; return (r * k, g * k, b * k);
    }

    static SKBitmap Alone(Func<int, int, (float R, float G, float B, float A)> color)
    {
        var bmp = new SKBitmap(new SKImageInfo(Size, Size, SKColorType.Rgba8888, SKAlphaType.Premul)); var px = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++) { var (r, g, b, a) = color(x, y); var i = (y * Size + x) * 4; px[i] = (byte)(r * a * 255); px[i + 1] = (byte)(g * a * 255); px[i + 2] = (byte)(b * a * 255); px[i + 3] = (byte)(a * 255); }
        System.Runtime.InteropServices.Marshal.Copy(px, 0, bmp.GetPixels(), px.Length);
        return bmp;
    }
}
