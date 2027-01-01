using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using BibleStudy.Core.Rooms;
using SkiaSharp;

namespace BibleStudy.App;

/// <summary>
/// Fills the triangles of a place with the processor, for computers without a graphics card (or with one that is slower than this). Skia sets up
/// a whole chain of steps for every single triangle; here it is one tight loop over its rows, and all cores share the picture in bands.
/// It goes from the nearest triangle to the farthest: what is covered already is passed over, so that each pixel is reckoned hardly more than once.
/// </summary>
sealed unsafe class RoomRaster
{
    /// <summary>The surfaces (<see cref="RoomTextures"/>) in memory, each step half as large as the one before, so that far ones do not flicker.</summary>
    sealed class Surfaces
    {
        public const int Steps = 6;   // the edge around each square (32) is one pixel wide in the last
        public readonly uint*[] At = new uint*[Steps]; public readonly int[] Wide = new int[Steps], High = new int[Steps];

        public Surfaces()
        {
            var all = RoomTextures.All; (Wide[0], High[0]) = (all.Width, all.Height);
            At[0] = (uint*)NativeMemory.Alloc((nuint)(Wide[0] * High[0]), 4);   // stays as long as the app, as the picture itself does
            all.ReadPixels(new SKImageInfo(Wide[0], High[0], Order, SKAlphaType.Premul), (nint)At[0], Wide[0] * 4, 0, 0);
            for (var i = 1; i < Steps; i++)
            {
                int w = Wide[i] = Wide[i - 1] / 2, h = High[i] = High[i - 1] / 2, before = Wide[i - 1]; var to = At[i] = (uint*)NativeMemory.Alloc((nuint)(w * h), 4); var from = At[i - 1];
                for (var y = 0; y < h; y++)
                    for (var x = 0; x < w; x++)
                    {
                        uint a = from[2 * y * before + 2 * x], b = from[2 * y * before + 2 * x + 1], c = from[(2 * y + 1) * before + 2 * x], d = from[(2 * y + 1) * before + 2 * x + 1];
                        uint Mean(int s) => ((a >> s & 255) + (b >> s & 255) + (c >> s & 255) + (d >> s & 255) + 2) / 4 << s;
                        to[y * w + x] = Mean(0) | Mean(8) | Mean(16) | Mean(24);
                    }
            }
        }
    }

    /// <summary>The order of the colors is that of the window: then the finished picture is only copied there, not turned around pixel by pixel.</summary>
    public static readonly SKColorType Order = SKImageInfo.PlatformColorType; static readonly bool s_blueFirst = Order == SKColorType.Bgra8888;

    static readonly Lazy<Surfaces> s_surfaces = new(() => new());
    static readonly int s_cores = OperatingSystem.IsBrowser() ? 1 : Math.Clamp(Environment.ProcessorCount, 1, 8);
    static readonly ParallelOptions s_all = new() { MaxDegreeOfParallelism = s_cores };

    SKPoint[] _at = new SKPoint[32768], _uv = new SKPoint[32768]; SKColor[] _color = new SKColor[32768]; int[] _index = new int[65536]; int _n, _i;
    int[][] _bands = []; int[] _many = []; int _band;
    uint[] _pixels = [], _sky = []; int[] _free = []; int _w, _h; float _scale;

    /// <summary>The picture, to paint the sky into it before the triangles. Its pixels live in this object and are used again for the next one.</summary>
    public void Begin(int width, int height, float scale)
    {
        (_w, _h, _scale, _n, _i) = (width, height, scale, 0, 0);
        if (_pixels.Length < width * height) { _pixels = GC.AllocateUninitializedArray<uint>(width * height, pinned: true); _sky = GC.AllocateUninitializedArray<uint>(width * height, pinned: true); }
        if (_free.Length < height) _free = new int[height];
    }

    /// <summary>What lies behind everything: the canvas paints here.</summary>
    public nint Behind => (nint)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(_sky));
    /// <summary>The finished picture (after <see cref="End"/>).</summary>
    public nint Pixels => (nint)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(_pixels));   // (pinned)
    public SKImageInfo Info => new(_w, _h, Order, SKAlphaType.Premul);

    /// <summary>The sky: a color for each row (three colors up from the horizon), and the light around the sun (three colors out from it).</summary>
    public void Sky(SKColor[] air, float airMiddle, float horizon, float high, SKColor[] shine, float shineMiddle, SKPoint? sun, float reach)
    {
        static Vector4 Of(SKColor[] c, float middle, float t)
        {
            static Vector4 V(SKColor k) => s_blueFirst ? new(k.Blue, k.Green, k.Red, k.Alpha) : new(k.Red, k.Green, k.Blue, k.Alpha);
            t = Math.Clamp(t, 0, 1); return t < middle ? Vector4.Lerp(V(c[0]), V(c[1]), t / middle) : Vector4.Lerp(V(c[1]), V(c[2]), (t - middle) / (1 - middle));
        }
        const int fine = 1024; var glow = new Vector4[fine + 2];   // how much of the sky stays, and what comes to it
        for (var i = 0; i < glow.Length; i++) { var c = Of(shine, shineMiddle, (float)i / fine); var a = c.W / 255; glow[i] = new(c.X * a, c.Y * a, c.Z * a, 1 - a); }
        reach *= _scale; var at = sun is { } s ? new Vector2(s.X, s.Y) * _scale : default; var parts = s_cores == 1 ? 1 : s_cores * 2; var tall = (_h + parts - 1) / parts;
        void Rows(int part)
        {
            for (int y = part * tall, end = Math.Min(_h, y + tall); y < end; y++)
            {
                var c = Of(air, airMiddle, (horizon - (y + 0.5f) / _scale) / high); var row = new Span<uint>((uint*)Behind + y * _w, _w);
                row.Fill(0xFF000000 | (uint)(c.Z + 0.5f) << 16 | (uint)(c.Y + 0.5f) << 8 | (uint)(c.X + 0.5f));
                var dy = y + 0.5f - at.Y; if (sun is null || MathF.Abs(dy) >= reach) continue;
                var half = MathF.Sqrt(reach * reach - dy * dy); var k = fine / reach;
                for (int x = (int)Math.Clamp(at.X - half, 0, _w), last = (int)Math.Clamp(at.X + half + 1, 0, _w); x < last; x++)
                {
                    var dx = x + 0.5f - at.X; var g = glow[Math.Min(fine, (int)(MathF.Sqrt(dx * dx + dy * dy) * k))];
                    row[x] = 0xFF000000 | (uint)(c.Z * g.W + g.Z + 0.5f) << 16 | (uint)(c.Y * g.W + g.Y + 0.5f) << 8 | (uint)(c.X * g.W + g.X + 0.5f);
                }
            }
        }
        if (parts == 1) Rows(0); else Parallel.For(0, parts, s_all, Rows);
    }

    /// <summary>More triangles, nearer than all before.</summary>
    public void Add(SKPoint[] at, SKPoint[] uv, SKColor[] color, int points, ushort[] index, int indices)
    {
        if (_n + points > _at.Length) { var l = Math.Max(_at.Length * 2, _n + points); Array.Resize(ref _at, l); Array.Resize(ref _uv, l); Array.Resize(ref _color, l); }
        if (_i + indices > _index.Length) Array.Resize(ref _index, Math.Max(_index.Length * 2, _i + indices));
        for (var i = 0; i < points; i++) _at[_n + i] = new(at[i].X * _scale, at[i].Y * _scale);
        Array.Copy(uv, 0, _uv, _n, points); Array.Copy(color, 0, _color, _n, points);
        for (var i = 0; i < indices; i++) _index[_i + i] = index[i] + _n;
        _n += points; _i += indices;
    }

    /// <summary>Fills them all.</summary>
    public void End()
    {
        // each band gets its triangles in their order
        var bands = s_cores == 1 ? 1 : Math.Clamp(_h / 16, 1, s_cores * 4); _band = (_h + bands - 1) / bands;
        if (_bands.Length < bands) { Array.Resize(ref _bands, bands); Array.Resize(ref _many, bands); }
        for (var b = 0; b < bands; b++) { _bands[b] ??= new int[8192]; _many[b] = 0; }
        for (var i = 0; i < _i; i += 3)
        {
            float a = _at[_index[i]].Y, b = _at[_index[i + 1]].Y, c = _at[_index[i + 2]].Y, lo = MathF.Min(a, MathF.Min(b, c)), hi = MathF.Max(a, MathF.Max(b, c));
            if (!(hi > 0 && lo < _h)) continue;
            // no row (or no column) of pixels has its middle in it
            if (MathF.Ceiling(lo - 0.5f) >= MathF.Ceiling(hi - 0.5f)) continue;
            a = _at[_index[i]].X; b = _at[_index[i + 1]].X; c = _at[_index[i + 2]].X; float left = MathF.Min(a, MathF.Min(b, c)), right = MathF.Max(a, MathF.Max(b, c));
            if (!(right > 0 && left < _w) || MathF.Ceiling(left - 0.5f) >= MathF.Ceiling(right - 0.5f)) continue;
            for (int k = (int)MathF.Max(0, lo) / _band, last = Math.Min(bands - 1, (int)MathF.Min(_h, hi) / _band); k <= last; k++)
            {
                if (_many[k] == _bands[k].Length) Array.Resize(ref _bands[k], _many[k] * 2);
                _bands[k][_many[k]++] = i;
            }
        }
        _ = s_surfaces.Value;
        if (bands == 1) Fill(0); else Parallel.For(0, bands, s_all, Fill);
    }

    uint[] _fit = []; int[] _column = [];

    /// <summary>The finished picture in another size, each pixel mixed from the four around its place (Skia does the same, but on one core and much slower).</summary>
    public nint Fit(int w, int h)
    {
        if (w == _w && h == _h || _w < 2 || _h < 2) return Pixels;
        if (_fit.Length < w * h) _fit = GC.AllocateUninitializedArray<uint>(w * h, pinned: true); if (_column.Length < w) _column = new int[w];
        static int At(int i, int of, int from) => (int)Math.Clamp(((2L * i + 1) * from * 32768) / of - 32768, 0, ((long)(from - 1) << 16) - 1);
        for (var x = 0; x < w; x++) _column[x] = At(x, w, _w);
        var to = (uint*)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(_fit)); var parts = s_cores == 1 ? 1 : s_cores * 2; var tall = (h + parts - 1) / parts; var from = (uint*)Pixels; var wide = _w; var column = _column; var high = _h;
        void Rows(int part)
        {
            for (int y = part * tall, end = Math.Min(h, y + tall); y < end; y++)
            {
                var v = At(y, h, high); var row = from + (v >> 16) * wide; var low = Vector128.Create((ushort)(v >> 8 & 255)); var up = Vector128.Create((ushort)256) - low; var line = to + y * w;
                for (var x = 0; x < w; x++)
                {
                    var u = column[x]; var at = row + (u >> 16); var fx = (ulong)(u >> 8 & 255) * 0x0001000100010001UL;
                    var two = (Vector128.WidenLower(Vector128.CreateScalarUnsafe(*(ulong*)at).AsByte()) * up + Vector128.WidenLower(Vector128.CreateScalarUnsafe(*(ulong*)(at + wide)).AsByte()) * low) >>> 8;
                    two = (two * Vector128.Create(0x0100010001000100UL - fx, fx).AsUInt16()) >>> 8; two += Vector128.Shuffle(two.AsUInt64(), Vector128.Create(1UL, 1UL)).AsUInt16();
                    line[x] = Vector128.Narrow(two, two).AsUInt32().ToScalar() | 0xFF000000;
                }
            }
        }
        if (parts == 1) Rows(0); else Parallel.For(0, parts, s_all, Rows);
        return (nint)to;
    }

    void Fill(int band)
    {
        int top = band * _band, bottom = Math.Min(_h, top + _band); var list = _bands[band]; var pixels = (uint*)Pixels; var surfaces = s_surfaces.Value;
        // _free: how many pixels of a row are not covered yet
        new Span<uint>(pixels + top * _w, (bottom - top) * _w).Clear(); _free.AsSpan(top, bottom - top).Fill(_w); var rows = bottom - top;
        for (var i = _many[band] - 1; i >= 0 && rows > 0; i--) rows -= Triangle(list[i], top, bottom, pixels, surfaces);
        var sky = (uint*)Behind;
        for (var y = top; y < bottom; y++)
        {
            if (_free[y] == 0) continue;
            uint* to = pixels + y * _w, from = sky + y * _w;
            for (var end = to + _w; to < end; to++, from++) if (*to >> 24 is var a && a < 255) *to = a == 0 ? *from : Under(*to, Vector128.WidenLower(Vector128.CreateScalarUnsafe(*from).AsByte())) | 0xFF000000;
        }
    }

    /// <summary>What lies under something one sees through.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static uint Under(uint above, Vector128<ushort> c)
    {
        var a = above >> 24; var sum = Vector128.WidenLower(Vector128.CreateScalarUnsafe(above).AsByte()) + ((c * Vector128.Create((ushort)(256 - a - (a >> 7)))) >>> 8);
        return Vector128.Narrow(Vector128.Min(sum, Vector128.Create((ushort)255)), default).AsUInt32().ToScalar();
    }

    /// <summary>Gives back how many rows are now covered from one side to the other.</summary>
    int Triangle(int i, int top, int bottom, uint* pixels, Surfaces surfaces)
    {
        int a = _index[i], b = _index[i + 1], c = _index[i + 2];
        if (_at[b].Y < _at[a].Y) (a, b) = (b, a); if (_at[c].Y < _at[a].Y) (a, c) = (c, a); if (_at[c].Y < _at[b].Y) (b, c) = (c, b);   // from the top to the bottom
        SKPoint pa = _at[a], pb = _at[b], pc = _at[c], ua = _uv[a], ub = _uv[b], uc = _uv[c]; SKColor ca = _color[a], cb = _color[b], cc = _color[c];

        float x1 = pb.X - pa.X, y1 = pb.Y - pa.Y, x2 = pc.X - pa.X, y2 = pc.Y - pa.Y, area = x1 * y2 - x2 * y1; if (!(MathF.Abs(area) is > 1e-4f and < 1e12f)) return 0;   // (also where something is no number)
        int y = (int)MathF.Max(top, MathF.Ceiling(pa.Y - 0.5f)), end = (int)MathF.Min(bottom, MathF.Ceiling(pc.Y - 0.5f)), middle = (int)Math.Clamp(MathF.Ceiling(pb.Y - 0.5f), -1e9f, 1e9f);
        while (y < end && _free[y] == 0) y++; if (y >= end) return 0;
        var q = 1 / area; var full = 0;
        // how fine the picture lies on the screen: the step whose pixels are about as large as those here
        var dense = MathF.Abs(((ub.X - ua.X) * (uc.Y - ua.Y) - (uc.X - ua.X) * (ub.Y - ua.Y)) * q); var step = 0; while (step < Surfaces.Steps - 1 && dense > 3) { dense /= 4; step++; }
        var wide = surfaces.Wide[step]; var tex = surfaces.At[step]; var size = 65536f / (1 << step);

        // picture and color as they change from pixel to pixel: u, v (16 bits behind the point) and r, g, b, a
        static Vector128<float> Tone(SKColor k) => (s_blueFirst ? Vector128.Create((float)k.Blue, k.Green, k.Red, k.Alpha) : Vector128.Create((float)k.Red, k.Green, k.Blue, k.Alpha)) * 65536f;
        static Vector128<float> Place(SKPoint p, float size) => Vector128.Create(p.X * size - 32768, p.Y * size - 32768, 0, 0);
        Vector128<float> t0 = Place(ua, size), t1 = Place(ub, size), t2 = Place(uc, size), k0 = Tone(ca), k1 = Tone(cb), k2 = Tone(cc);
        Vector128<float> tx = ((t1 - t0) * y2 - (t2 - t0) * y1) * q, ty = ((t2 - t0) * x1 - (t1 - t0) * x2) * q, kx = ((k1 - k0) * y2 - (k2 - k0) * y1) * q, ky = ((k2 - k0) * x1 - (k1 - k0) * x2) * q;
        // never beyond the corners: a hair outside would be the next picture (or no memory at all)
        var least = Vector128.Create(64f, 64, 0, 0);   // (a hair of room for the rounding along a row)
        Vector128<float> tLow = Vector128.Max(least, Vector128.Min(t0, Vector128.Min(t1, t2))), tHigh = Vector128.Min(Vector128.Create((wide - 2) * 65536f, (surfaces.High[step] - 2) * 65536f, 0, 0), Vector128.Max(least, Vector128.Max(t0, Vector128.Max(t1, t2))));
        Vector128<float> kLow = Vector128.Min(k0, Vector128.Min(k1, k2)), kHigh = Vector128.Max(k0, Vector128.Max(k1, k2));
        tLow = Vector128.Min(tLow, tHigh);

        var stuff = (Stuff)((int)(ua.X / RoomTextures.Pitch) + (int)(ua.Y / RoomTextures.Pitch) * RoomTextures.Columns);
        var clear = stuff is Stuff.Flame or Stuff.Smoke or Stuff.Blob || (ca.Alpha & cb.Alpha & cc.Alpha) != 255;

        // The edges are always reckoned from their upper end, so two triangles at one edge never leave a gap or paint a pixel twice.
        float long_ = (pc.X - pa.X) / (pc.Y - pa.Y), upper = pb.Y > pa.Y ? (pb.X - pa.X) / (pb.Y - pa.Y) : 0, lower = pc.Y > pb.Y ? (pc.X - pb.X) / (pc.Y - pb.Y) : 0;
        for (; y < end; y++)
        {
            if (_free[y] == 0) continue;
            var yc = y + 0.5f; float l = pa.X + (yc - pa.Y) * long_, r = y < middle ? pa.X + (yc - pa.Y) * upper : pb.X + (yc - pb.Y) * lower; if (l > r) (l, r) = (r, l);
            int x = (int)MathF.Max(0, MathF.Ceiling(l - 0.5f)), xe = (int)MathF.Min(_w, MathF.Ceiling(r - 0.5f)), n = xe - x; if (n <= 0) continue;
            float dx = x + 0.5f - pa.X, dy = yc - pa.Y; Vector128<float> t = t0 + tx * dx + ty * dy, k = k0 + kx * dx + ky * dy;
            Vector128<float> te = t + tx * (n - 1), ke = k + kx * (n - 1); var (ts, ks) = (tx, kx);
            if (!(Vector128.GreaterThanOrEqualAll(Vector128.Min(t, te), tLow) && Vector128.LessThanOrEqualAll(Vector128.Max(t, te), tHigh))) { t = Vector128.Min(tHigh, Vector128.Max(tLow, t)); te = Vector128.Min(tHigh, Vector128.Max(tLow, te)); ts = n > 1 ? (te - t) / (n - 1) : default; }
            if (!(Vector128.GreaterThanOrEqualAll(Vector128.Min(k, ke), kLow) && Vector128.LessThanOrEqualAll(Vector128.Max(k, ke), kHigh))) { k = Vector128.Min(kHigh, Vector128.Max(kLow, k)); ke = Vector128.Min(kHigh, Vector128.Max(kLow, ke)); ks = n > 1 ? (ke - k) / (n - 1) : default; }
            var tone = Vector128.ConvertToInt32(k); var toneBy = Vector128.ConvertToInt32(ks); var at = Vector128.ConvertToInt32(t); var by = Vector128.ConvertToInt32(ts);
            int u = at.GetElement(0), v = at.GetElement(1), du = by.GetElement(0), dv = by.GetElement(1);
            var to = pixels + y * _w + x;
            if (clear) Through(to, n, tex, wide, u, v, du, dv, tone, toneBy); else if ((_free[y] -= Over(to, n, tex, wide, u, v, du, dv, tone, toneBy)) == 0) full++;
        }
        return full;
    }

    /// <summary>The picture at a place (mixed from the four pixels around it) times the color: four numbers from 0 to 255.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Vector128<ushort> Mixed(uint* tex, int wide, int u, int v, Vector128<int> tone)
    {
        var from = tex + (v >> 16) * wide + (u >> 16); var fx = (ushort)(u >> 8 & 255); var fy = (ushort)(v >> 8 & 255);
        var high = Vector128.WidenLower(Vector128.CreateScalarUnsafe(*(ulong*)from).AsByte()); var low = Vector128.WidenLower(Vector128.CreateScalarUnsafe(*(ulong*)(from + wide)).AsByte());
        var two = (high * Vector128.Create((ushort)(256 - fy)) + low * Vector128.Create(fy)) >>> 8;
        var side = (ulong)fx * 0x0001000100010001UL; two = (two * Vector128.Create(0x0100010001000100UL - side, side).AsUInt16()) >>> 8;
        var one = two + Vector128.Shuffle(two.AsUInt64(), Vector128.Create(1UL, 1UL)).AsUInt16();
        var color = tone >>> 16; color += color >>> 7;   // 255 counts as whole
        return (one * Vector128.Narrow(color, color).AsUInt16()) >>> 8;
    }

    /// <summary>Something one cannot see through; gives back how many pixels it covered.</summary>
    static int Over(uint* to, int n, uint* tex, int wide, int u, int v, int du, int dv, Vector128<int> tone, Vector128<int> by)
    {
        var covered = 0;
        for (var end = to + n; to < end; to++, u += du, v += dv, tone += by)
        {
            var above = *to; if (above >= 0xFF000000) continue;
            var c = Mixed(tex, wide, u, v, tone); covered++;
            *to = (above == 0 ? Vector128.Narrow(c, c).AsUInt32().ToScalar() : Under(above, c)) | 0xFF000000;
        }
        return covered;
    }

    static void Through(uint* to, int n, uint* tex, int wide, int u, int v, int du, int dv, Vector128<int> tone, Vector128<int> by)
    {
        for (var end = to + n; to < end; to++, u += du, v += dv, tone += by)
        {
            var above = *to; if (above >= 0xFE000000) continue;
            var c = Mixed(tex, wide, u, v, tone); var alpha = (uint)tone.GetElement(3) >> 16; alpha += alpha >> 7;
            // the pictures bring their colors already times how dense they are; the color does not
            c = (c * Vector128.Create((ushort)alpha, (ushort)alpha, (ushort)alpha, 256, 0, 0, 0, 0)) >>> 8;
            *to = Math.Min(Under(above, c), 0xFEFFFFFF);   // (whole is only what the rows have counted)
        }
    }
}
