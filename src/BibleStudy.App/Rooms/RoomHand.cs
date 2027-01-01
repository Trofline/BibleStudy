using System.Numerics;
using BibleStudy.Core.Rooms;
using SkiaSharp;

namespace BibleStudy.App;

/// <summary>One of those who lay down the triangles of a picture: it takes a stretch of the faces, leaves out what is not seen, and cuts what is too long.</summary>
sealed class RoomHand : RoomFrame
{
    readonly List<RoomBatch> _batches = []; int _used;
    SKPoint[] _at = [], _uv = []; SKColor[] _color = []; ushort[] _index = []; int _n, _i;
    ushort[] _seen = new ushort[1024]; int[] _stamp = new int[1024]; int _round;
    Vector3[] _cam = new Vector3[1024];
    public int Triangles { get; private set; }
    public IEnumerable<RoomBatch> Batches => _batches.Take(_used);

    public void Begin(RoomFrame frame) { Take(frame); Triangles = 0; _used = 0; Next(); }

    public void Lay(List<(Face? Face, int From, int To)> order, int from, int to)
    {
        for (var i = from; i < to; i++) if (order[i] is { Face: { } f }) Draw(f); else Puffs(order[i].From, order[i].To);
        Close();
    }

    void Close() { var b = _batches[_used - 1]; (b.Points, b.Indices) = (_n, _i); }

    /// <summary>The batch is full: on with the next one.</summary>
    void Turn() { Close(); Next(); _round++; }

    void Next()
    {
        if (_used == _batches.Count) _batches.Add(new());
        var b = _batches[_used++]; (_at, _uv, _color, _index, _n, _i) = (b.At, b.Uv, b.Color, b.Index, 0, 0);
    }

    void Put(SKPoint at, SKPoint uv, SKColor c) { _at[_n] = at; _uv[_n] = uv; _color[_n++] = c; }
    void Tri(int a, int b, int c) { _index[_i++] = (ushort)a; _index[_i++] = (ushort)b; _index[_i++] = (ushort)c; Triangles++; }

    // ---- flames, smoke, clouds ------------------------------------------------------------------------------------------

    void Puffs(int from, int to)
    {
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

    public void Spot(Stuff stuff, SKPoint p, float rx, float ry, SKColor color)
    {
        if (color.Alpha == 0) return;
        if (_n + 4 > RoomBatch.Most || _i + 6 > _index.Length) Turn(); var (x, y) = RoomTextures.At(stuff); const float s = RoomTextures.Size; var n = _n;
        Put(new(p.X - rx, p.Y - ry), new(x, y), color); Put(new(p.X + rx, p.Y - ry), new(x + s, y), color); Put(new(p.X + rx, p.Y + ry), new(x + s, y + s), color); Put(new(p.X - rx, p.Y + ry), new(x, y + s), color);
        Tri(n, n + 1, n + 2); Tri(n, n + 2, n + 3);
    }

    // ---- the faces ------------------------------------------------------------------------------------------------------

    void Draw(Face f)
    {
        if (_noRoof && f.Roof || _opened >= 1 && f.Lid || f.Points.Length == 0) return;   // no points: a sliver left over from cutting, too thin to be seen
        if (Vector3.Dot(f.Normal, _eye.At - f.Points[0]) <= 0 || !Seen(ToEye(f.Center), f.Reach)) return;
        var away = Vector3.Distance(f.Center, _eye.At); if (f.Reach * _eye.Focus < _tiny * away) return;
        var carve = false;
        foreach (var (cut, _) in _cuts) if (cut.Meets(f.Center, f.Reach)) { if (f.Points.All(cut.Holds)) return; carve = true; }
        var n = f.Points.Length; if (_cam.Length < n) (_cam, _seen, _stamp) = (new Vector3[Math.Max(n, _cam.Length * 2)], new ushort[Math.Max(n, _cam.Length * 2)], new int[Math.Max(n, _cam.Length * 2)]);
        var (tx, ty) = RoomTextures.At(f.Look.Stuff); const float s = RoomTextures.Size;
        var t = f.Triangles; _round++;
        // far away its one color is enough
        var (first, count) = f.Under > 0 && f.Reach < 1.6f && f.Reach * _eye.Focus < _under * away ? (0, f.Under) : (0, f.Full);
        if (count == f.Full && t.Length > f.Full && away - f.Reach > (f.Look.Cell > 4 ? _mid * 1.6f : _mid)) (first, count) = (f.Full, t.Length);
        for (var i = count == f.Under ? n - f.Corners.Length : 0; i < n; i++) _cam[i] = ToEye(f.Points[i]);   // (the one color has its own points, the last ones)
        var fade = !_plain && f.Normal.Y > 0.9f && f.Center.Y < 0.2f && away + f.Reach > 90; var shine = f.Look.Shine; var lit = f.Thing >= 0 && f.Thing == _lit;
        for (var i = first; i < count; i += 3)
        {
            int a = t[i], b = t[i + 1], c = t[i + 2]; var (pa, pb, pc) = (_cam[a], _cam[b], _cam[c]);
            if (pa.Z < Near && pb.Z < Near && pc.Z < Near) continue;
            if (Outside(_nl, pa, pb, pc) || Outside(_nr, pa, pb, pc) || Outside(_nt, pa, pb, pc) || Outside(_nb, pa, pb, pc)) continue;
            if (carve) { Carve(new(pa, Uv(a), Vec(a)), new(pb, Uv(b), Vec(b)), new(pc, Uv(c), Vec(c)), 0); continue; }
            if (pa.Z >= Near && pb.Z >= Near && pc.Z >= Near && !Long(pa, pb) && !Long(pb, pc) && !Long(pc, pa))
            {
                if (_n + 3 > RoomBatch.Most || _i + 3 > _index.Length) Turn();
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
        if (_n + 3 > RoomBatch.Most || _i + 3 > _index.Length) Turn();
        var n = _n; Out(a); Out(b); Out(c); Tri(n, n + 1, n + 2);
    }

    void Out(Tip t) => Put(new(_eye.Middle.X + t.P.X / t.P.Z * _eye.Focus, _eye.Middle.Y - t.P.Y / t.P.Z * _eye.Focus), t.Uv, new SKColor((byte)t.Color.X, (byte)t.Color.Y, (byte)t.Color.Z, (byte)t.Color.W));
}
