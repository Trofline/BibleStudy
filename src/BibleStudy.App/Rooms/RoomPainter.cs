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

/// <summary>
/// Paints a place: first the sky, then all faces from the farthest to the nearest as they come out of the <see cref="RoomTree"/>, flames, smoke
/// and cloud in between. Works on every platform the same way, as it only needs triangles with a picture and colors (no OpenGL, Metal or DirectX code).
/// </summary>
sealed class RoomPainter
{
    const int Most = 6000, Few = 900; const float Near = 0.07f;
    readonly SKPoint[] _at = new SKPoint[Most], _uv = new SKPoint[Most]; readonly SKColor[] _color = new SKColor[Most]; readonly ushort[] _index = new ushort[Most * 3];
    readonly SKPoint[] _at2 = new SKPoint[Few], _uv2 = new SKPoint[Few]; readonly SKColor[] _color2 = new SKColor[Few]; readonly ushort[] _index2 = new ushort[Few * 3];
    readonly ushort[] _seen = new ushort[65536]; readonly int[] _stamp = new int[65536]; int _round;
    Vector3[] _cam = new Vector3[4096];
    int _n, _i;
    SKCanvas _canvas = null!; SKPaint _paint = null!;
    RoomEye _eye; Vector3 _r, _u, _f; float _w, _h, _left, _right, _top, _bottom, _cut, _under, _mid, _tiny; bool _noRoof; float _opened; int _lit; float _pulse;
    Vector3 _nl, _nr, _nt, _nb;   // the four sides of what is seen
    readonly List<(Puff Puff, Vector3 At, float Size, float Alpha)> _puffs = [];
    /// <summary>Triangles of the last picture (to measure).</summary>
    public int Triangles { get; private set; }
    /// <summary>How finely light and pictures are drawn: 1 = as fine as they are, towards 0 coarser and faster (while one walks on a slow device).</summary>
    public float Detail { get; set; } = 1;
    /// <summary>Boxes that are cut out of the building, so that one sees into it (pictures).</summary>
    public IReadOnlyList<RoomCut> Cuts { get; set; } = [];
    /// <summary>A plan from straight above: no sky, no smoke or cloud over it, and the ground does not fade away.</summary>
    public bool Plain { get; set; }
    readonly List<(RoomCut Cut, Vector4[] Sides)> _cuts = [];

    /// <param name="time">Seconds, for flames and smoke.</param><param name="lit">The station whose things are lifted out, or -1.</param><param name="opened">How far a lid is gone (0…1).</param>
    public void Paint(SKCanvas canvas, Room room, RoomEye eye, float width, float height, float time, int lit, bool noRoof, float opened, bool gpu)
    {
        _canvas = canvas; _eye = eye; (_r, _u, _f) = (eye.Right, eye.Up, eye.Front); (_w, _h) = (width, height); _noRoof = noRoof; _opened = opened; _lit = lit; _pulse = 0.5f + 0.5f * MathF.Sin(time * 3.2f); Triangles = 0;
        (_left, _right, _top, _bottom) = (-eye.Middle.X, width - eye.Middle.X, -eye.Middle.Y, height - eye.Middle.Y);
        _nl = Vector3.Normalize(new(eye.Focus, 0, -_left)); _nr = Vector3.Normalize(new(-eye.Focus, 0, _right)); _nt = Vector3.Normalize(new(0, -eye.Focus, -_top)); _nb = Vector3.Normalize(new(0, eye.Focus, _bottom));
        // how much longer on the screen an edge may be before its picture is cut finer
        _cut = 26 + 40 * (1 - Detail); _under = 26 + 44 * (1 - Detail); _mid = eye.Focus * 0.045f; _tiny = 0.7f + 1.3f * (1 - Detail);
        using var shader = RoomTextures.All.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, gpu ? new SKSamplingOptions(8) : new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Nearest));
        using var paint = new SKPaint { Shader = shader, IsAntialias = false }; _paint = paint;
        _cuts.Clear(); foreach (var c in Cuts) _cuts.Add((c, Sides(c)));
        if (Plain) canvas.Clear(new SKColor(0xE9, 0xDF, 0xC8)); else Heaven(room.Sky, eye);
        _puffs.Clear();
        foreach (var p in room.Puffs) if (!Plain || p.Kind is PuffKind.Flame) _puffs.Add(Now(p, time));
        if (!Plain) Clouds(room.Sky);
        Walk(room.Tree.Root, 0, _puffs.Count);
        Flush();
    }

    // ---- the sky --------------------------------------------------------------------------------------------------------

    static SKColor Color(Vector3 c, float a = 1) => new((byte)Math.Clamp(c.X * 255, 0, 255), (byte)Math.Clamp(c.Y * 255, 0, 255), (byte)Math.Clamp(c.Z * 255, 0, 255), (byte)Math.Clamp(a * 255, 0, 255));
    static Vector3 Eyes(Vector3 l) => new(MathF.Pow(l.X, 0.75f), MathF.Pow(l.Y, 0.75f), MathF.Pow(l.Z, 0.72f));

    void Heaven(Sky sky, RoomEye eye)
    {
        var horizon = eye.Middle.Y + eye.Focus * MathF.Tan(eye.Pitch * MathF.PI / 180);
        Vector3 low = Eyes(sky.Horizon) * new Vector3(1.32f, 1.30f, 1.26f), high = Eyes(sky.Top) * new Vector3(0.72f, 0.92f, 1.10f);
        using (var paint = new SKPaint())
        {
            using var s = SKShader.CreateLinearGradient(new(0, horizon), new(0, horizon - eye.Focus * 1.5f), [Color(low), Color(Vector3.Lerp(low, high, 0.55f)), Color(high)], [0, 0.35f, 1], SKShaderTileMode.Clamp);
            paint.Shader = s; _canvas.DrawRect(0, 0, _w, _h, paint);
        }
        if (Point(sky.Sun) is { } sun)
        {
            using var s = SKShader.CreateRadialGradient(sun, eye.Focus * 0.9f, [new SKColor(255, 250, 232, 235), new SKColor(255, 240, 205, 110), new SKColor(255, 236, 200, 0)], [0, 0.10f, 1], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = s }; _canvas.DrawRect(0, 0, _w, _h, paint);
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

    void Clouds(Sky sky)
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
                Spot(Stuff.Smoke, p, s, s * 0.45f, new SKColor(255, 253, 248, (byte)(sky.Clouds * 230)));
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

    void Puffs(int from, int to)
    {
        if (to - from > 1) _puffs.Sort(from, to - from, Comparer<(Puff Puff, Vector3 At, float Size, float Alpha)>.Create((a, b) => Vector3.DistanceSquared(b.At, _eye.At).CompareTo(Vector3.DistanceSquared(a.At, _eye.At))));
        for (var i = from; i < to; i++)
        {
            var (p, at, size, alpha) = _puffs[i];
            if (_eye.See(at) is not { } s) continue;
            var r = size / s.Far * _eye.Focus / 2; if (s.Point.X + r < 0 || s.Point.X - r > _w || s.Point.Y + r < 0 || s.Point.Y - r > _h) continue;
            // what one stands in the middle of must not fill the whole picture
            alpha *= Math.Clamp((s.Far - 0.1f) / Math.Max(0.4f, size * 0.7f), 0, 1);
            Spot(p.Kind switch { PuffKind.Flame => Stuff.Flame, PuffKind.Glow => Stuff.Blob, _ => Stuff.Smoke }, s.Point, p.Kind == PuffKind.Flame ? r * 0.62f : r, r, Color(p.Color, alpha));
        }
    }

    void Spot(Stuff stuff, SKPoint p, float rx, float ry, SKColor color)
    {
        if (color.Alpha == 0) return;
        Room4(4, 6); var (x, y) = RoomTextures.At(stuff); const float s = RoomTextures.Size; var n = _n;
        Put(new(p.X - rx, p.Y - ry), new(x, y), color); Put(new(p.X + rx, p.Y - ry), new(x + s, y), color); Put(new(p.X + rx, p.Y + ry), new(x + s, y + s), color); Put(new(p.X - rx, p.Y + ry), new(x, y + s), color);
        Tri(n, n + 1, n + 2); Tri(n, n + 2, n + 3);
    }

    // ---- the faces ------------------------------------------------------------------------------------------------------

    /// <summary>Whether a ball around a point (in the space of the eye) can be seen.</summary>
    bool Seen(Vector3 c, float r) => c.Z > -r && Vector3.Dot(_nl, c) > -r && Vector3.Dot(_nr, c) > -r && Vector3.Dot(_nt, c) > -r && Vector3.Dot(_nb, c) > -r;
    Vector3 ToEye(Vector3 p) { var d = p - _eye.At; return new(Vector3.Dot(d, _r), Vector3.Dot(d, _u), Vector3.Dot(d, _f)); }

    void Walk(RoomTree.Node? node, int from, int to)
    {
        while (true)
        {
            if (node is null) { if (to > from) Puffs(from, to); return; }
            if (to == from && !Seen(ToEye((node.Min + node.Max) / 2), (node.Max - node.Min).Length() / 2)) return;
            if (node.Leaf)
            {
                if (to == from) { foreach (var f in node.Faces) Draw(f); return; }
                // a flame behind or before a body: the farther first
                var c = (node.Min + node.Max) / 2; var far = Vector3.Distance(c, _eye.At); var mid = from;
                for (var i = from; i < to; i++) if (Vector3.Distance(_puffs[i].At, _eye.At) > far) { (_puffs[i], _puffs[mid]) = (_puffs[mid], _puffs[i]); mid++; }
                Puffs(from, mid); foreach (var f in node.Faces) Draw(f); Puffs(mid, to); return;
            }
            var before = Vector3.Dot(node.Normal, _eye.At) - node.D >= 0; var split = from;
            // the spots on the far side of the plane come first
            for (var i = from; i < to; i++) if (Vector3.Dot(node.Normal, _puffs[i].At) - node.D >= 0 != before) { (_puffs[i], _puffs[split]) = (_puffs[split], _puffs[i]); split++; }
            Walk(before ? node.Back : node.Front, from, split);
            foreach (var f in node.Faces) Draw(f);
            node = before ? node.Front : node.Back; from = split;
        }
    }

    void Draw(Face f)
    {
        if (_noRoof && f.Roof || _opened >= 1 && f.Lid || f.Points.Length == 0) return;   // no points: a sliver left over from cutting, too thin to be seen
        if (Vector3.Dot(f.Normal, _eye.At - f.Points[0]) <= 0 || !Seen(ToEye(f.Center), f.Reach)) return;
        var carve = false;
        foreach (var (cut, _) in _cuts) if (cut.Meets(f.Center, f.Reach)) { if (f.Points.All(cut.Holds)) return; carve = true; }
        var n = f.Points.Length; if (_cam.Length < n) _cam = new Vector3[Math.Max(n, _cam.Length * 2)];
        for (var i = 0; i < n; i++) _cam[i] = ToEye(f.Points[i]);
        var (tx, ty) = RoomTextures.At(f.Look.Stuff); const float s = RoomTextures.Size;
        var t = f.Triangles; _round++;
        // far away its one color is enough
        var away = Vector3.Distance(f.Center, _eye.At); if (f.Reach * _eye.Focus < _tiny * away) return;
        var (first, count) = f.Under > 0 && f.Reach < 1.6f && f.Reach * _eye.Focus < _under * away ? (0, f.Under) : (0, f.Full);
        if (count == f.Full && t.Length > f.Full && away - f.Reach > (f.Look.Cell > 4 ? _mid * 1.6f : _mid)) (first, count) = (f.Full, t.Length);
        var fade = !Plain && f.Normal.Y > 0.9f && f.Center.Y < 0.2f && away + f.Reach > 90; var shine = f.Look.Shine; var lit = f.Thing >= 0 && f.Thing == _lit;
        for (var i = first; i < count; i += 3)
        {
            int a = t[i], b = t[i + 1], c = t[i + 2]; var (pa, pb, pc) = (_cam[a], _cam[b], _cam[c]);
            if (pa.Z < Near && pb.Z < Near && pc.Z < Near) continue;
            if (Outside(_nl, pa, pb, pc) || Outside(_nr, pa, pb, pc) || Outside(_nt, pa, pb, pc) || Outside(_nb, pa, pb, pc)) continue;
            if (carve) { Carve(new(pa, Uv(a), Vec(a)), new(pb, Uv(b), Vec(b)), new(pc, Uv(c), Vec(c)), 0); continue; }
            if (pa.Z >= Near && pb.Z >= Near && pc.Z >= Near && !Long(pa, pb) && !Long(pb, pc) && !Long(pc, pa))
            {
                if (_n + 3 > Most || _i + 3 > _index.Length) { Flush(); _round++; }
                Tri(Point(a), Point(b), Point(c)); continue;
            }
            Split(new(pa, Uv(a), Vec(a)), new(pb, Uv(b), Vec(b)), new(pc, Uv(c), Vec(c)), 0);
        }
        SKPoint Uv(int k) => new(tx + f.Uv[k].X * s, ty + f.Uv[k].Y * s);
        Vector4 Vec(int k) { var c = Tone(k); return new(c.Red, c.Green, c.Blue, c.Alpha); }
        SKColor Tone(int k)
        {
            var c = (SKColor)f.Colors[k];
            if (shine > 0)
            {
                // the light in polished metal moves as one walks
                var d = Vector3.Normalize(f.Points[k] - _eye.At); var m = f.Normals[k]; var back = d - 2 * Vector3.Dot(d, m) * m; var g = Vector3.Dot(back, Vector3.Normalize(f.Glint - f.Points[k]));
                var up = 0.80f + 0.16f * back.Y; if (g > 0) { g *= g; g *= g; up += g * 0.42f; } var q = 1 + (up - 1) * shine; var add = g > 0 ? g * g * 62 * shine : 0;
                c = Bright(c.Red * q + add, c.Green * q + add * 0.88f, c.Blue * q + add * 0.6f);
            }
            if (lit) { var q = 1.10f + 0.14f * _pulse; c = Bright(c.Red * q + 10, c.Green * q + 8, c.Blue * q); }
            if (fade) { var far = Vector3.Distance(f.Points[k], _eye.At); if (far > 90) c = c.WithAlpha((byte)(255 * Math.Clamp(1 - (far - 90) / 170, 0, 1))); }
            if (f.Lid && _opened > 0) c = c.WithAlpha((byte)(c.Alpha * (1 - _opened)));
            return c;
        }
        int Point(int k)
        {
            if (_stamp[k] == _round) return _seen[k];
            _stamp[k] = _round; _seen[k] = (ushort)_n; var p = _cam[k]; Put(new(_eye.Middle.X + p.X / p.Z * _eye.Focus, _eye.Middle.Y - p.Y / p.Z * _eye.Focus), Uv(k), Tone(k)); return _seen[k];
        }
    }

    /// <summary>Brighter than the screen can show turns towards white, not towards another color.</summary>
    static SKColor Bright(float r, float g, float b)
    {
        var most = MathF.Max(r, MathF.Max(g, b)); if (most > 255) { var k = 255 / most; var white = MathF.Min(60, (most - 255) * 0.5f); (r, g, b) = (r * k, g * k + white * 0.6f, b * k + white); }
        return new(B(r), B(g), B(b));
    }

    static byte B(float v) => (byte)Math.Clamp(v, 0, 255);
    static bool Outside(Vector3 n, Vector3 a, Vector3 b, Vector3 c) => Vector3.Dot(n, a) < 0 && Vector3.Dot(n, b) < 0 && Vector3.Dot(n, c) < 0;

    /// <summary>An edge that runs so far into the depth that the picture on it would look bent. Asked of the edge alone, so both faces beside it are cut alike.</summary>
    bool Long(Vector3 a, Vector3 b)
    {
        float lo = MathF.Min(a.Z, b.Z), hi = MathF.Max(a.Z, b.Z); if (lo < Near) return hi > Near; if (hi < lo * 1.22f) return false;
        var dx = a.X / a.Z - b.X / b.Z; var dy = a.Y / a.Z - b.Y / b.Z; return (dx * dx + dy * dy) * _eye.Focus * _eye.Focus > _cut * _cut;
    }

    readonly record struct Tip(Vector3 P, SKPoint Uv, Vector4 Color)
    {
        public static Tip Between(Tip a, Tip b, float t) => new(Vector3.Lerp(a.P, b.P, t), new(a.Uv.X + (b.Uv.X - a.Uv.X) * t, a.Uv.Y + (b.Uv.Y - a.Uv.Y) * t), Vector4.Lerp(a.Color, b.Color, t));
    }

    /// <summary>The six sides of a box in the space of the eye: a point p is inside where dot(xyz, p) is at most w for all of them.</summary>
    Vector4[] Sides(RoomCut c)
    {
        Vector4 Side(Vector3 n, float d) => new(Vector3.Dot(n, _r), Vector3.Dot(n, _u), Vector3.Dot(n, _f), d - Vector3.Dot(n, _eye.At));
        return [Side(Vector3.UnitX, c.Max.X), Side(-Vector3.UnitX, -c.Min.X), Side(Vector3.UnitY, c.Max.Y), Side(-Vector3.UnitY, -c.Min.Y), Side(Vector3.UnitZ, c.Max.Z), Side(-Vector3.UnitZ, -c.Min.Z)];
    }

    /// <summary>Draws what is left of a triangle outside the boxes: at each side the part beyond it is kept, the rest goes on to the next side.</summary>
    void Carve(Tip a, Tip b, Tip c, int cut)
    {
        if (cut == _cuts.Count) { Split(a, b, c, 0); return; }
        List<Tip> rest = [a, b, c];
        foreach (var side in _cuts[cut].Sides)
        {
            List<Tip> beyond = [], inside = [];
            for (var i = 0; i < rest.Count; i++)
            {
                var (p, q) = (rest[i], rest[(i + 1) % rest.Count]); float dp = Over(side, p), dq = Over(side, q);
                (dp > 0 ? beyond : inside).Add(p);
                if (dp > 0 != dq > 0) { var m = Tip.Between(p, q, dp / (dp - dq)); beyond.Add(m); inside.Add(m); }
            }
            for (var i = 2; i < beyond.Count; i++) Carve(beyond[0], beyond[i - 1], beyond[i], cut + 1);
            rest = inside; if (rest.Count < 3) return;
        }
        static float Over(Vector4 side, Tip t) => side.X * t.P.X + side.Y * t.P.Y + side.Z * t.P.Z - side.W;
    }

    void Split(Tip a, Tip b, Tip c, int depth)
    {
        if (Outside(_nl, a.P, b.P, c.P) || Outside(_nr, a.P, b.P, c.P) || Outside(_nt, a.P, b.P, c.P) || Outside(_nb, a.P, b.P, c.P)) return;
        var behind = (a.P.Z < Near ? 1 : 0) + (b.P.Z < Near ? 1 : 0) + (c.P.Z < Near ? 1 : 0);
        if (behind == 3) return;
        if (behind > 0)
        {
            // turned so that a is the one alone on its side
            var alone = behind == 1; if (b.P.Z < Near == alone) (a, b, c) = (b, c, a); else if (c.P.Z < Near == alone) (a, b, c) = (c, a, b);
            var ab = Tip.Between(a, b, (Near - a.P.Z) / (b.P.Z - a.P.Z)); var ac = Tip.Between(a, c, (Near - a.P.Z) / (c.P.Z - a.P.Z));
            ab = ab with { P = ab.P with { Z = Near } }; ac = ac with { P = ac.P with { Z = Near } };
            if (alone) { Split(ab, b, c, depth); Split(ab, c, ac, depth); } else Split(a, ab, ac, depth);
            return;
        }
        if (depth < 7)
        {
            bool x = Long(a.P, b.P), y = Long(b.P, c.P), z = Long(c.P, a.P);
            if (x || y || z)
            {
                Tip ab = Tip.Between(a, b, 0.5f), bc = Tip.Between(b, c, 0.5f), ca = Tip.Between(c, a, 0.5f); depth++;
                if (x && y && z) { Split(a, ab, ca, depth); Split(ab, b, bc, depth); Split(ca, bc, c, depth); Split(ab, bc, ca, depth); }
                else if (x && y) { Split(ab, b, bc, depth); Split(a, ab, bc, depth); Split(a, bc, c, depth); }
                else if (y && z) { Split(bc, c, ca, depth); Split(a, b, bc, depth); Split(a, bc, ca, depth); }
                else if (z && x) { Split(a, ab, ca, depth); Split(ab, b, c, depth); Split(ab, c, ca, depth); }
                else if (x) { Split(a, ab, c, depth); Split(ab, b, c, depth); }
                else if (y) { Split(a, b, bc, depth); Split(a, bc, c, depth); }
                else { Split(a, b, ca, depth); Split(b, c, ca, depth); }
                return;
            }
        }
        if (_n + 3 > Most || _i + 3 > _index.Length) { Flush(); _round++; }
        var n = _n; Out(a); Out(b); Out(c); Tri(n, n + 1, n + 2);
    }

    void Out(Tip t) => Put(new(_eye.Middle.X + t.P.X / t.P.Z * _eye.Focus, _eye.Middle.Y - t.P.Y / t.P.Z * _eye.Focus), t.Uv, new SKColor((byte)t.Color.X, (byte)t.Color.Y, (byte)t.Color.Z, (byte)t.Color.W));

    // ---- triangles to the canvas ----------------------------------------------------------------------------------------

    void Room4(int points, int indices) { if (_n + points > Most || _i + indices > _index.Length) { Flush(); _round++; } }
    void Put(SKPoint at, SKPoint uv, SKColor c) { _at[_n] = at; _uv[_n] = uv; _color[_n++] = c; }
    // The canvas has a shorter way that takes the arrays, but it leaves the native copy to the garbage collector,
    // which may free it while it is still being drawn, and that ends the whole app. Held here, it stays until the end.
    void Put(SKPoint[] at, SKPoint[] uv, SKColor[] color, ushort[] index)
    {
        using var all = SKVertices.CreateCopy(SKVertexMode.Triangles, at, uv, color, index);
        _canvas.DrawVertices(all, SKBlendMode.Modulate, _paint);
    }

    void Tri(int a, int b, int c) { _index[_i++] = (ushort)a; _index[_i++] = (ushort)b; _index[_i++] = (ushort)c; Triangles++; }

    /// <summary>The arrays always have the same length (their rest: triangles without a surface), so nothing is thrown away with each picture.</summary>
    void Flush()
    {
        if (_i == 0) { _n = 0; return; }
        if (_n <= Few && _i <= _index2.Length)
        {
            Array.Copy(_at, _at2, _n); Array.Copy(_uv, _uv2, _n); Array.Copy(_color, _color2, _n); Array.Copy(_index, _index2, _i); Array.Clear(_index2, _i, _index2.Length - _i);
            Put(_at2, _uv2, _color2, _index2);
        }
        else { Array.Clear(_index, _i, _index.Length - _i); Put(_at, _uv, _color, _index); }
        _n = _i = 0;
    }
}
