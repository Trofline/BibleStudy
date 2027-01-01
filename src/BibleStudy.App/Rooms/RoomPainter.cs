using System.Numerics;
using BibleStudy.Core.Rooms;
using SkiaSharp;

namespace BibleStudy.App;

/// <summary>Where one looks from (the eye itself, not the feet), the direction in degrees, and how the picture lies in the window.</summary>
readonly record struct RoomEye(Vector3 At, float Yaw, float Pitch, float Focus, SKPoint Middle)
{
    public Vector3 Front { get { var (sy, cy) = MathF.SinCos(Yaw * MathF.PI / 180); var (sp, cp) = MathF.SinCos(Pitch * MathF.PI / 180); return new(sy * cp, sp, -cy * cp); } }
    public Vector3 Right { get { var (sy, cy) = MathF.SinCos(Yaw * MathF.PI / 180); return new(cy, 0, sy); } }
    public Vector3 Up => Vector3.Cross(Right, Front);

    /// <summary>A place as a point of the picture and its distance in depth; null behind the eye.</summary>
    public (SKPoint Point, float Far)? See(Vector3 p)
    {
        var d = p - At; var z = Vector3.Dot(d, Front); if (z < 0.05f) return null;
        return (new(Middle.X + Vector3.Dot(d, Right) / z * Focus, Middle.Y - Vector3.Dot(d, Up) / z * Focus), z);
    }

    /// <summary>The direction into the picture at a point.</summary>
    public Vector3 Ray(float x, float y) => Vector3.Normalize(Front + Right * ((x - Middle.X) / Focus) + Up * ((Middle.Y - y) / Focus));
}

/// <summary>What is the same for everyone who works on one picture: where the eye is, what it sees, and how fine the picture shall be.</summary>
abstract class RoomFrame
{
    protected const float Near = 0.07f;
    protected RoomEye _eye; protected Vector3 _r, _u, _f; protected float _w, _h, _cut, _under, _mid, _tiny, _opened, _pulse; protected bool _noRoof, _plain; protected int _lit;
    protected Vector3 _nl, _nr, _nt, _nb;   // the four sides of what is seen
    protected List<(RoomCut Cut, Vector4[] Sides)> _cuts = [];
    protected List<(Puff Puff, Vector3 At, float Size, float Alpha)> _puffs = [];

    protected void Take(RoomFrame o)
    {
        (_eye, _r, _u, _f, _w, _h) = (o._eye, o._r, o._u, o._f, o._w, o._h); (_cut, _under, _mid, _tiny, _opened, _pulse, _noRoof, _plain, _lit) = (o._cut, o._under, o._mid, o._tiny, o._opened, o._pulse, o._noRoof, o._plain, o._lit);
        (_nl, _nr, _nt, _nb, _cuts, _puffs) = (o._nl, o._nr, o._nt, o._nb, o._cuts, o._puffs);
    }

    /// <summary>Whether a ball around a point (in the space of the eye) can be seen.</summary>
    protected bool Seen(Vector3 c, float r) => c.Z > -r && Vector3.Dot(_nl, c) > -r && Vector3.Dot(_nr, c) > -r && Vector3.Dot(_nt, c) > -r && Vector3.Dot(_nb, c) > -r;
    protected Vector3 ToEye(Vector3 p) { var d = p - _eye.At; return new(Vector3.Dot(d, _r), Vector3.Dot(d, _u), Vector3.Dot(d, _f)); }
    protected static SKColor Color(Vector3 c, float a = 1) => new((byte)Math.Clamp(c.X * 255, 0, 255), (byte)Math.Clamp(c.Y * 255, 0, 255), (byte)Math.Clamp(c.Z * 255, 0, 255), (byte)Math.Clamp(a * 255, 0, 255));
}

/// <summary>Triangles that go to the canvas in one piece. Their arrays are used again for the next picture.</summary>
sealed class RoomBatch
{
    public const int Most = 6000;
    public readonly SKPoint[] At = new SKPoint[Most], Uv = new SKPoint[Most]; public readonly SKColor[] Color = new SKColor[Most]; public readonly ushort[] Index = new ushort[Most * 3];
    public int Points, Indices;
}

/// <summary>
/// Paints a place: first the sky, then all faces from the farthest to the nearest as they come out of the <see cref="RoomTree"/>, flames, smoke
/// and cloud in between. Works on every platform the same way, as it only needs triangles with a picture and colors (no OpenGL, Metal or DirectX code).
/// </summary>
sealed class RoomPainter : RoomFrame
{
    readonly SKPoint[] _at2 = new SKPoint[Few], _uv2 = new SKPoint[Few]; readonly SKColor[] _color2 = new SKColor[Few]; readonly ushort[] _index2 = new ushort[Few * 3]; const int Few = 900;
    SKCanvas _canvas = null!; SKPaint _paint = null!;
    /// <summary>What is to be drawn, from the farthest to the nearest: a face, or some of the soft spots.</summary>
    readonly List<(Face? Face, int From, int To)> _order = []; readonly List<RoomHand> _hands = [];
    /// <summary>Triangles of the last picture (to measure).</summary>
    public int Triangles { get; private set; }
    /// <summary>How finely light and pictures are drawn: 1 = as fine as they are, towards 0 coarser and faster (while one walks on a slow device).</summary>
    public float Detail { get; set; } = 1;
    /// <summary>Boxes that are cut out of the building, so that one sees into it (pictures).</summary>
    public IReadOnlyList<RoomCut> Cuts { get; set; } = [];
    /// <summary>How many points of the window one pixel of the picture covers: what is smaller than it is left out.</summary>
    public float Grain { get; set; } = 1;
    /// <summary>A plan from straight above: no sky, no smoke or cloud over it, and the ground does not fade away.</summary>
    public bool Plain { get; set; }
    /// <summary>Fills the triangles instead of Skia; the canvas (for the sky) paints into the same pixels.</summary>
    public RoomRaster? Raster { get; set; }

    /// <param name="time">Seconds, for flames and smoke.</param><param name="lit">The station whose things are lifted out, or -1.</param><param name="opened">How far a lid is gone (0…1).</param>
    public void Paint(SKCanvas canvas, Room room, RoomEye eye, float width, float height, float time, int lit, bool noRoof, float opened, bool gpu)
    {
        _canvas = canvas; _eye = eye; _plain = Plain; (_r, _u, _f) = (eye.Right, eye.Up, eye.Front); (_w, _h) = (width, height); _noRoof = noRoof; _opened = opened; _lit = lit; _pulse = 0.5f + 0.5f * MathF.Sin(time * 3.2f); Triangles = 0;
        var (left, right, top, bottom) = (-eye.Middle.X, width - eye.Middle.X, -eye.Middle.Y, height - eye.Middle.Y);
        _nl = Vector3.Normalize(new(eye.Focus, 0, -left)); _nr = Vector3.Normalize(new(-eye.Focus, 0, right)); _nt = Vector3.Normalize(new(0, -eye.Focus, -top)); _nb = Vector3.Normalize(new(0, eye.Focus, bottom));
        // how much longer on the screen an edge may be before its picture is cut finer
        _cut = 26 + 40 * (1 - Detail); _under = 26 + 44 * (1 - Detail); _mid = eye.Focus * 0.045f; _tiny = (0.7f + 1.3f * (1 - Detail)) * Math.Max(1, Grain);
        using var shader = RoomTextures.All.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, gpu ? new SKSamplingOptions(8) : new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Nearest));
        using var paint = new SKPaint { Shader = shader, IsAntialias = false }; _paint = paint;
        _cuts.Clear(); foreach (var c in Cuts) _cuts.Add((c, Sides(c)));
        if (Plain) canvas.Clear(new SKColor(0xE9, 0xDF, 0xC8)); else Heaven(room.Sky, eye);
        _puffs.Clear();
        foreach (var p in room.Puffs) if (!Plain || p.Kind is PuffKind.Flame) _puffs.Add(Now(p, time));
        _order.Clear(); Walk(room.Tree.Root, 0, _puffs.Count);

        // All cores share the way: each takes a stretch of it and lays its triangles down for itself; to the canvas they go in order.
        var parts = s_cores == 1 || _order.Count < 2000 ? 1 : s_cores * 3; while (_hands.Count < parts) _hands.Add(new());
        for (var i = 0; i < parts; i++) _hands[i].Begin(this);
        if (!Plain) Clouds(room.Sky, _hands[0]);
        void Part(int i) => _hands[i].Lay(_order, (int)((long)_order.Count * i / parts), (int)((long)_order.Count * (i + 1) / parts));
        if (parts == 1) Part(0); else Parallel.For(0, parts, s_all, Part);
        for (var i = 0; i < parts; i++)
        {
            Triangles += _hands[i].Triangles;
            foreach (var b in _hands[i].Batches) if (Raster is not null) Raster.Add(b.At, b.Uv, b.Color, b.Points, b.Index, b.Indices); else Put(b);
        }
        Raster?.End();
    }

    // (one thread in the browser; on a phone the memory for more is worth more than the time)
    static readonly int s_cores = OperatingSystem.IsBrowser() || AppPlatform.IsMobile ? 1 : Math.Clamp(Environment.ProcessorCount, 1, 8);
    static readonly ParallelOptions s_all = new() { MaxDegreeOfParallelism = s_cores };

    void Walk(RoomTree.Node? node, int from, int to)
    {
        while (true)
        {
            if (node is null) { Puffs(from, to); return; }
            if (to == from && !Seen(ToEye((node.Min + node.Max) / 2), (node.Max - node.Min).Length() / 2)) return;
            if (node.Leaf)
            {
                if (to == from) { foreach (var f in node.Faces) _order.Add((f, 0, 0)); return; }
                // a flame behind or before a body: the farther first
                var c = (node.Min + node.Max) / 2; var far = Vector3.Distance(c, _eye.At); var mid = from;
                for (var i = from; i < to; i++) if (Vector3.Distance(_puffs[i].At, _eye.At) > far) { (_puffs[i], _puffs[mid]) = (_puffs[mid], _puffs[i]); mid++; }
                Puffs(from, mid); foreach (var f in node.Faces) _order.Add((f, 0, 0)); Puffs(mid, to); return;
            }
            var before = Vector3.Dot(node.Normal, _eye.At) - node.D >= 0; var split = from;
            // the spots on the far side of the plane come first
            for (var i = from; i < to; i++) if (Vector3.Dot(node.Normal, _puffs[i].At) - node.D >= 0 != before) { (_puffs[i], _puffs[split]) = (_puffs[split], _puffs[i]); split++; }
            Walk(before ? node.Back : node.Front, from, split);
            foreach (var f in node.Faces) _order.Add((f, 0, 0));
            node = before ? node.Front : node.Back; from = split;
        }
    }

    /// <summary>Soft spots, the farthest first.</summary>
    void Puffs(int from, int to)
    {
        if (to <= from) return;
        if (to - from > 1) _puffs.Sort(from, to - from, Comparer<(Puff Puff, Vector3 At, float Size, float Alpha)>.Create((a, b) => Vector3.DistanceSquared(b.At, _eye.At).CompareTo(Vector3.DistanceSquared(a.At, _eye.At))));
        _order.Add((null, from, to));
    }

    /// <summary>The six sides of a box in the space of the eye: a point p is inside where dot(xyz, p) is at most w for all of them.</summary>
    Vector4[] Sides(RoomCut c)
    {
        Vector4 Side(Vector3 n, float d) => new(Vector3.Dot(n, _r), Vector3.Dot(n, _u), Vector3.Dot(n, _f), d - Vector3.Dot(n, _eye.At));
        return [Side(Vector3.UnitX, c.Max.X), Side(-Vector3.UnitX, -c.Min.X), Side(Vector3.UnitY, c.Max.Y), Side(-Vector3.UnitY, -c.Min.Y), Side(Vector3.UnitZ, c.Max.Z), Side(-Vector3.UnitZ, -c.Min.Z)];
    }

    // ---- the sky --------------------------------------------------------------------------------------------------------

    static Vector3 Eyes(Vector3 l) => new(MathF.Pow(l.X, 0.75f), MathF.Pow(l.Y, 0.75f), MathF.Pow(l.Z, 0.72f));

    void Heaven(Sky sky, RoomEye eye)
    {
        var horizon = eye.Middle.Y + eye.Focus * MathF.Tan(eye.Pitch * MathF.PI / 180);
        Vector3 low = Eyes(sky.Horizon) * new Vector3(1.32f, 1.30f, 1.26f), high = Eyes(sky.Top) * new Vector3(0.72f, 0.92f, 1.10f);
        SKColor[] air = [Color(low), Color(Vector3.Lerp(low, high, 0.55f)), Color(high)], shine = [new SKColor(255, 250, 232, 235), new SKColor(255, 240, 205, 110), new SKColor(255, 236, 200, 0)]; var sunAt = Point(sky.Sun);
        if (Raster is not null) Raster.Sky(air, 0.35f, horizon, eye.Focus * 1.5f, shine, 0.10f, sunAt, eye.Focus * 0.9f);
        else
        {
            using var s = SKShader.CreateLinearGradient(new(0, horizon), new(0, horizon - eye.Focus * 1.5f), air, [0, 0.35f, 1], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = s }; _canvas.DrawRect(0, 0, _w, _h, paint);
            if (sunAt is { } sun)
            {
                using var glow = SKShader.CreateRadialGradient(sun, eye.Focus * 0.9f, shine, [0, 0.10f, 1], SKShaderTileMode.Clamp);
                paint.Shader = glow; _canvas.DrawRect(0, 0, _w, _h, paint);
            }
        }
        // hills far away, two rows
        for (var row = 0; row < 2; row++)
        {
            using var path = new SKPath(); var begun = false; var last = default(SKPoint);
            for (var a = -78f; a <= 78; a += 1.5f)
            {
                var yaw = (eye.Yaw + a) * MathF.PI / 180; var turn = yaw * (row == 0 ? 1 : 1.0f);
                var up = sky.HillHeight * (row == 0 ? 1 : 0.55f) * (0.55f + 0.25f * MathF.Sin(turn * 3 + row * 2) + 0.16f * MathF.Sin(turn * 7 + 1 + row) + 0.09f * MathF.Sin(turn * 17 + 2) + 0.05f * MathF.Sin(turn * 31 + row * 5));
                if (Point(Vector3.Normalize(new(MathF.Sin(yaw), Math.Max(0.002f, up), -MathF.Cos(yaw)))) is not { } p) continue;
                if (!begun) { path.MoveTo(p.X, Math.Max(p.Y, horizon) + 3000); begun = true; }
                path.LineTo(p); last = p;
            }
            if (!begun) continue;
            path.LineTo(last.X, Math.Max(last.Y, horizon) + 3000); path.Close();
            using var paint = new SKPaint { IsAntialias = true, Color = Color(Vector3.Lerp(low, sky.Hills, row == 0 ? 0.42f : 0.68f)) };
            if (MathF.Abs(eye.Pitch) < 60) _canvas.DrawPath(path, paint);
        }
        // what lies beyond the ground
        using var haze = new SKPaint { Color = Color(Vector3.Lerp(low, sky.Hills, 0.72f)) }; if (horizon < _h) _canvas.DrawRect(0, Math.Max(0, horizon), _w, _h, haze);
    }

    SKPoint? Point(Vector3 way)
    {
        var z = Vector3.Dot(way, _f); if (z < 0.08f) return null;
        return new(_eye.Middle.X + Vector3.Dot(way, _r) / z * _eye.Focus, _eye.Middle.Y - Vector3.Dot(way, _u) / z * _eye.Focus);
    }

    void Clouds(Sky sky, RoomHand hand)
    {
        if (sky.Clouds <= 0) return;
        for (var i = 0; i < 16; i++)
        {
            float yaw = i * 2.39996f, up = 0.14f + 0.05f * (i * 5 % 9); var wide = 0.10f + 0.05f * (i % 4);
            for (var k = 0; k < 6; k++)
            {
                var a = yaw + (k - 2.5f) * wide * 0.75f; var y = up + 0.018f * MathF.Sin(k * 2.3f + i) + (k is 2 or 3 ? 0.03f : 0);
                if (Point(Vector3.Normalize(new(MathF.Sin(a), y, -MathF.Cos(a)))) is not { } p) continue;
                var s = _eye.Focus * wide * (k is 0 or 5 ? 0.75f : 1.15f); if (p.X < -s * 2 || p.X > _w + s * 2 || p.Y < -s * 2 || p.Y > _h + s) continue;
                hand.Spot(Stuff.Smoke, p, s, s * 0.45f, new SKColor(255, 253, 248, (byte)(sky.Clouds * 230)));
            }
        }
    }

    // ---- flames, smoke, clouds ------------------------------------------------------------------------------------------

    static (Puff, Vector3, float, float) Now(Puff p, float time)
    {
        switch (p.Kind)
        {
            case PuffKind.Smoke:
                var t = (p.Seed + time * 0.10f) % 1; var way = MathF.Sin((p.Seed + t) * 9) * 0.10f * p.Rise * t;
                return (p, p.At + new Vector3(way + p.Rise * 0.14f * t, p.Rise * t, way * 0.5f), p.Size * (0.6f + 1.5f * t), p.Alpha * MathF.Sin(MathF.PI * MathF.Pow(t, 0.55f)));
            case PuffKind.Flame: return (p, p.At + new Vector3(MathF.Sin(time * 7 + p.Seed * 40) * 0.05f * p.Size, 0, 0), p.Size * (1 + 0.10f * MathF.Sin(time * 11 + p.Seed * 50) + 0.06f * MathF.Sin(time * 23 + p.Seed * 20)), p.Alpha);
            case PuffKind.Cloud: return (p, p.At + new Vector3(MathF.Sin(time * 0.35f + p.Seed * 30), MathF.Sin(time * 0.27f + p.Seed * 17) * 0.5f, MathF.Cos(time * 0.31f + p.Seed * 23)) * 0.35f, p.Size, p.Alpha);
            default: return (p, p.At, p.Size * (1 + 0.04f * MathF.Sin(time * 5 + p.Seed * 40)), p.Alpha);
        }
    }

    // ---- triangles to the canvas ----------------------------------------------------------------------------------------

    // The canvas has a shorter way that takes the arrays, but it leaves the native copy to the garbage collector,
    // which may free it while it is still being drawn, and that ends the whole app. Held here, it stays until the end.
    void Put(SKPoint[] at, SKPoint[] uv, SKColor[] color, ushort[] index)
    {
        using var all = SKVertices.CreateCopy(SKVertexMode.Triangles, at, uv, color, index);
        _canvas.DrawVertices(all, SKBlendMode.Modulate, _paint);
    }

    /// <summary>The arrays always have the same length (their rest: triangles without a surface), so nothing is thrown away with each picture.</summary>
    void Put(RoomBatch b)
    {
        if (b.Indices == 0) return;
        if (b.Points <= Few && b.Indices <= _index2.Length)
        {
            Array.Copy(b.At, _at2, b.Points); Array.Copy(b.Uv, _uv2, b.Points); Array.Copy(b.Color, _color2, b.Points); Array.Copy(b.Index, _index2, b.Indices); Array.Clear(_index2, b.Indices, _index2.Length - b.Indices);
            Put(_at2, _uv2, _color2, _index2);
        }
        else { Array.Clear(b.Index, b.Indices, b.Index.Length - b.Indices); Put(b.At, b.Uv, b.Color, b.Index); }
    }
}
