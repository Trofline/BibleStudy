using System.Numerics;

namespace BibleStudy.Core.Rooms;

/// <summary>What a face is made of; each has its own little picture (drawn by the program, see RoomTextures) that repeats.</summary>
public enum Stuff : byte { Plain, Sand, Earth, Paving, Ashlar, Marble, Planks, Cedar, Metal, Carved, Linen, Woven, Veil, Goat, Hide, Water, Rock, Grass, Straw, Inlay, Feather, Bricks, Glow, Flame, Smoke, Blob, LawOne, LawTwo, Knobs, Net }

public static class StuffSize
{
    /// <summary>The width in meters of one picture of the material.</summary>
    public static float Of(Stuff s) => s switch
    {
        Stuff.Sand or Stuff.Earth or Stuff.Grass or Stuff.Rock => 5, Stuff.Water => 6, Stuff.Paving => 3, Stuff.Ashlar => 3, Stuff.Bricks => 1.6f, Stuff.Marble or Stuff.Inlay => 4,
        Stuff.Planks or Stuff.Cedar or Stuff.Goat or Stuff.Hide or Stuff.Straw => 2, Stuff.Carved => 2.25f, _ => 1,
    };
}

/// <summary>How a face looks: material, color over it, how much it shines (gold), whether it gives light itself, and the finest step in which light falls on it.</summary>
public readonly record struct Look(Stuff Stuff, Vector3 Tint, float Shine = 0, float Glow = 0, bool Both = false, float Cell = 1f);

/// <summary>A corner of a face. U and V count whole pictures of the material.</summary>
public readonly record struct Corner(Vector3 P, Vector3 N, float U, float V)
{
    public static Corner Between(Corner a, Corner b, float t) =>
        new(Vector3.Lerp(a.P, b.P, t), Vector3.Normalize(Vector3.Lerp(a.N, b.N, t)), a.U + (b.U - a.U) * t, a.V + (b.V - a.V) * t);
}

/// <summary>A flat convex face, seen from the side its normal points to.</summary>
public sealed class Face
{
    public required Corner[] Corners;
    public required Vector3 Normal;
    public required Look Look;
    public int Thing = -1;       // the station it belongs to
    public int Cluster;          // faces of one simple shape: kept together when the tree is built
    public bool Roof;            // left out when one looks from above
    public bool Lid;             // fades away where one looks into something (Room.Opens)
    public float D => Vector3.Dot(Normal, Corners[0].P);

    // filled when the light is computed (RoomLight)
    public Vector3[] Points = []; public Vector2[] Uv = []; public uint[] Colors = []; public Vector3[] Normals = [];
    public ushort[] Triangles = [];
    /// <summary>Three ways to draw it, one after the other in <see cref="Triangles"/>: the whole face in one color (it also lies under the others), all pieces, and fewer pieces for farther away.</summary>
    public int Under, Full;
    public Vector3 Glint;        // where the strongest light stands (only for what shines)
    public Vector3 Center; public float Reach;

    public float Area()
    {
        var a = Vector3.Zero;
        for (var i = 2; i < Corners.Length; i++) a += Vector3.Cross(Corners[i - 1].P - Corners[0].P, Corners[i].P - Corners[0].P);
        return a.Length() / 2;
    }

    public Face Part(Corner[] corners) => new() { Corners = corners, Normal = Normal, Look = Look, Thing = Thing, Cluster = Cluster, Roof = Roof, Lid = Lid };
}

/// <summary>Something one cannot walk through, between two heights: a rectangle, or a circle (<paramref name="Round"/> = its radius around the middle).</summary>
public readonly record struct Solid(float X0, float Z0, float X1, float Z1, float Y0, float Y1, float Round = 0);

/// <summary>A floor to stand on: level, or rising from <paramref name="Y0"/> to <paramref name="Y1"/> along x (or z).</summary>
public readonly record struct Ground(float X0, float Z0, float X1, float Z1, float Y0, float Y1, bool AlongZ = false)
{
    public bool Holds(float x, float z) => x >= X0 && x <= X1 && z >= Z0 && z <= Z1;
    public float At(float x, float z) => Y0 + (Y1 - Y0) * (AlongZ ? (z - Z0) / Math.Max(0.01f, Z1 - Z0) : (x - X0) / Math.Max(0.01f, X1 - X0));
}

public enum PuffKind : byte { Flame, Smoke, Glow, Cloud }
/// <summary>A soft spot that always faces the one who looks: a flame, smoke, the shine of a lamp, the cloud over the tent.</summary>
public readonly record struct Puff(PuffKind Kind, Vector3 At, float Size, Vector3 Color, float Alpha, float Seed, float Rise = 0);

public readonly record struct Lamp(Vector3 At, Vector3 Color, float Reach);

/// <summary>The sky and the light of a place.</summary>
public sealed record Sky(Vector3 Sun, Vector3 SunColor, Vector3 Top, Vector3 Horizon, Vector3 Inside, Vector3 Hills, float HillHeight = 0.09f, float Clouds = 0.4f, bool Stars = false);

/// <summary>Where a station stands, where one looks from there (degrees; 0 = north, 90 = east) and the points on the way from the station before.</summary>
public sealed record Spot(string Id, Vector3 At, float Yaw, float Pitch, Vector3 Pin, Vector3[] Via);

/// <summary>Collects the faces of a place. x = east, y = up, z = south, in meters.</summary>
public sealed class RoomBuilder
{
    public readonly List<Face> Faces = [];
    public readonly List<Solid> Solids = [];
    public readonly List<Ground> Grounds = [];
    public readonly List<Puff> Puffs = [];
    public readonly List<Lamp> Lamps = [];
    public readonly List<Spot> Spots = [];
    int _thing = -1, _cluster; bool _roof, _lid;
    Matrix4x4 _place = Matrix4x4.Identity; bool _placed;

    public static Vector3 V(float x, float y, float z) => new(x, y, z);
    public static Vector3 Rgb(uint c) => new((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f);

    /// <summary>What <paramref name="build"/> makes belongs to the station with this name (it need not be added yet).</summary>
    public void Thing(string id, Action build)
    {
        var before = _thing; _thing = _names.IndexOf(id); if (_thing < 0) { _names.Add(id); _thing = _names.Count - 1; }
        build(); _thing = before;
    }
    readonly List<string> _names = [];
    public void Roof(Action build) { _roof = true; build(); _roof = false; }
    public void Lid(Action build) { _lid = true; build(); _lid = false; }
    public void At(Vector3 at, float yaw, Action build, float scale = 1)
    {
        var (before, placed) = (_place, _placed);
        _place = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationY(-yaw * MathF.PI / 180) * Matrix4x4.CreateTranslation(at) * _place; _placed = true;
        build(); (_place, _placed) = (before, placed);
    }

    public void Station(string id, Vector3 at, float yaw, float pitch, Vector3 pin, params Vector3[] via) => Spots.Add(new Spot(id, at, yaw, pitch, pin, via));

    /// <summary>The names of the things become the numbers of their stations.</summary>
    internal void Settle() { foreach (var f in Faces) f.Thing = f.Thing < 0 ? -1 : Spots.FindIndex(s => s.Id == _names[f.Thing]); }

    // ---- faces ----------------------------------------------------------------------------------------------------------

    /// <summary>A new shape: its faces stay together.</summary>
    public void Shape() => _cluster++;

    void Add(Corner[] c, Look look)
    {
        if (_placed) for (var i = 0; i < c.Length; i++) c[i] = c[i] with { P = Vector3.Transform(c[i].P, _place), N = Vector3.Normalize(Vector3.TransformNormal(c[i].N, _place)) };
        var n = Vector3.Zero;
        for (var i = 2; i < c.Length; i++) n += Vector3.Cross(c[i - 1].P - c[0].P, c[i].P - c[0].P);
        if (n.Length() < 1e-8f) return;
        n = Vector3.Normalize(n);
        Faces.Add(new Face { Corners = c, Normal = n, Look = look, Thing = _thing, Cluster = _cluster, Roof = _roof, Lid = _lid });
        if (look.Both) Faces.Add(new Face { Corners = [.. c.Reverse().Select(x => x with { N = -x.N })], Normal = -n, Look = look, Thing = _thing, Cluster = _cluster, Roof = _roof, Lid = _lid });
    }

    /// <summary>A flat face; its corners go around against the clock as one looks at it. The picture lies in it as it does in the world.</summary>
    public void Flat(Look look, params Vector3[] p)
    {
        var n = Vector3.Normalize(Vector3.Cross(p[1] - p[0], p[2] - p[0]));
        var size = StuffSize.Of(look.Stuff);
        var along = MathF.Abs(n.Y) > 0.72f ? Vector3.UnitX : Vector3.Normalize(Vector3.Cross(Vector3.UnitY, n));
        Add([.. p.Select(q => new Corner(q, n, Vector3.Dot(q, along) / size, (MathF.Abs(n.Y) > 0.72f ? q.Z : -q.Y) / size))], look);
    }

    /// <summary>Four corners (top left, bottom left, bottom right, top right) with the picture laid over it so many times.</summary>
    public void Panel(Look look, Vector3 tl, Vector3 bl, Vector3 br, Vector3 tr, float across = 1, float down = 1)
    {
        var n = Vector3.Normalize(Vector3.Cross(bl - tl, br - tl));
        Add([new(tl, n, 0, 0), new(bl, n, 0, down), new(br, n, across, down), new(tr, n, across, 0)], look);
    }

    /// <summary>A band around an upright axis (a wreath of knobs, a net), its picture so many times around it.</summary>
    public void Band(Look look, Vector3 at, float r, float y0, float y1, int sides, float around, float down = 1)
    {
        Shape();
        Corner C(int i, float y, float v) { var (s, c) = MathF.SinCos(i * MathF.Tau / sides); return new Corner(at + new Vector3(c * r, y, s * r), new Vector3(c, 0, s), -around * i / sides, v); }
        for (var i = 0; i < sides; i++) Add([C(i, y0, down), C(i, y1, 0), C(i + 1, y1, 0), C(i + 1, y0, down)], look);
    }

    /// <summary>A box. <paramref name="open"/>: letters of the sides to leave out (n e s w t b).</summary>
    public void Box(Look look, float x0, float y0, float z0, float x1, float y1, float z1, string open = "b", bool solid = true)
    {
        Shape();
        if (x0 > x1) (x0, x1) = (x1, x0); if (y0 > y1) (y0, y1) = (y1, y0); if (z0 > z1) (z0, z1) = (z1, z0);
        if (!open.Contains('t')) Flat(look, V(x0, y1, z0), V(x0, y1, z1), V(x1, y1, z1), V(x1, y1, z0));
        if (!open.Contains('b')) Flat(look, V(x0, y0, z1), V(x0, y0, z0), V(x1, y0, z0), V(x1, y0, z1));
        if (!open.Contains('s')) Flat(look, V(x0, y1, z1), V(x0, y0, z1), V(x1, y0, z1), V(x1, y1, z1));
        if (!open.Contains('n')) Flat(look, V(x1, y1, z0), V(x1, y0, z0), V(x0, y0, z0), V(x0, y1, z0));
        if (!open.Contains('e')) Flat(look, V(x1, y1, z1), V(x1, y0, z1), V(x1, y0, z0), V(x1, y1, z0));
        if (!open.Contains('w')) Flat(look, V(x0, y1, z0), V(x0, y0, z0), V(x0, y0, z1), V(x0, y1, z1));
        if (solid && !_placed) Block(x0, z0, x1, z1, y0, y1);
    }

    public void Block(float x0, float z0, float x1, float z1, float y0 = -1, float y1 = 50) => Solids.Add(new Solid(Math.Min(x0, x1), Math.Min(z0, z1), Math.Max(x0, x1), Math.Max(z0, z1), y0, y1));
    public void Pillar(float x, float z, float r, float y0 = -1, float y1 = 50) => Solids.Add(new Solid(x, z, x, z, y0, y1, r));
    public void Floor(float x0, float z0, float x1, float z1, float y) => Grounds.Add(new Ground(Math.Min(x0, x1), Math.Min(z0, z1), Math.Max(x0, x1), Math.Max(z0, z1), y, y));

    /// <summary>Something turned on a lathe around an upright axis: pairs of radius and height from the bottom to the top.</summary>
    public void Turned(Look look, Vector3 at, int sides, bool solid, params (float R, float Y)[] line) => Turned(look, at, sides, solid, 0, line);
    public void Turned(Look look, Vector3 at, int sides, bool solid, float turn, params (float R, float Y)[] line)
    {
        float around = line.Max(l => l.R) * MathF.Tau, size = StuffSize.Of(look.Stuff), whole = MathF.Max(1, MathF.Round(around / size)), up = 0;
        for (var k = 0; k + 1 < line.Length; k++)
        {
            Shape();
            var (r0, y0) = line[k]; var (r1, y1) = line[k + 1];
            var run = MathF.Sqrt((r1 - r0) * (r1 - r0) + (y1 - y0) * (y1 - y0));
            if (run < 1e-5f) continue;
            var slope = new Vector2(y1 - y0, r0 - r1) / run;   // the normal in the plane of the profile
            Corner C(int i, float r, float y, float v)
            {
                var (s, c) = MathF.SinCos((i + turn) * MathF.Tau / sides);
                return new Corner(at + new Vector3(c * r, y, s * r), Vector3.Normalize(new Vector3(c * slope.X, slope.Y, s * slope.X) + new Vector3(0, 1e-6f, 0)), whole * i / sides, v / size);
            }
            for (var i = 0; i < sides; i++)
            {
                if (r1 < 1e-4f) Add([C(i, r0, y0, -up), C(i, 0, y1, -up - run), C(i + 1, r0, y0, -up)], look);
                else if (r0 < 1e-4f) Add([C(i, 0, y0, -up), C(i, r1, y1, -up - run), C(i + 1, r1, y1, -up - run)], look);
                else Add([C(i, r0, y0, -up), C(i, r1, y1, -up - run), C(i + 1, r1, y1, -up - run), C(i + 1, r0, y0, -up)], look);
            }
            up += run;
        }
        if (solid && !_placed) Pillar(at.X, at.Z, line.Max(l => l.R), at.Y + line.Min(l => l.Y), at.Y + line.Max(l => l.Y));
    }

    /// <summary>A round rod along points.</summary>
    public void Rod(Look look, float r, int sides, params Vector3[] p)
    {
        Shape();
        var rings = new (Vector3 C, Vector3 X, Vector3 Y)[p.Length];
        var x = Vector3.Zero;
        for (var i = 0; i < p.Length; i++)
        {
            var d = Vector3.Normalize(p[Math.Min(p.Length - 1, i + 1)] - p[Math.Max(0, i - 1)]);
            if (i == 0) x = Vector3.Normalize(Vector3.Cross(d, MathF.Abs(d.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY));
            x = Vector3.Normalize(x - d * Vector3.Dot(x, d));
            rings[i] = (p[i], x, Vector3.Cross(d, x));
        }
        float size = StuffSize.Of(look.Stuff), along = 0;
        if (r > 0.1f) foreach (var end in new[] { 0, p.Length - 1 })
        {
            var ring = Enumerable.Range(0, sides).Select(k => { var (s, c) = MathF.SinCos((end == 0 ? -k : k) * MathF.Tau / sides); return rings[end].C + (rings[end].X * c + rings[end].Y * s) * r; }).ToArray();
            Flat(look, ring);
        }
        for (var i = 0; i + 1 < p.Length; i++)
        {
            var step = (p[i + 1] - p[i]).Length();
            Corner C(int ring, int k, float v)
            {
                var (s, c) = MathF.SinCos(k * MathF.Tau / sides); var n = rings[ring].X * c + rings[ring].Y * s;
                return new Corner(rings[ring].C + n * r, n, (float)k / sides, v / size);
            }
            for (var k = 0; k < sides; k++) Quad(C(i, k, along), C(i, k + 1, along), C(i + 1, k + 1, along + step), C(i + 1, k, along + step), look);
            along += step;
        }
    }

    /// <summary>Four corners that need not lie in one plane.</summary>
    void Quad(Corner a, Corner b, Corner c, Corner d, Look look)
    {
        var n = Vector3.Cross(b.P - a.P, c.P - a.P);
        if (n.Length() > 1e-9f && MathF.Abs(Vector3.Dot(Vector3.Normalize(n), d.P - a.P)) < 2e-4f) Add([a, b, c, d], look);
        else { Add([a, b, c], look); Add([a, c, d], look); }
    }

    /// <summary>A ball, drawn out along the three axes and tilted (degrees, around z).</summary>
    public void Ball(Look look, Vector3 at, Vector3 r, int sides = 10, float tilt = 0)
    {
        Shape();
        var rings = Math.Max(4, sides / 2 + 1); var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, tilt * MathF.PI / 180);
        Corner C(int i, int k)
        {
            var (sp, cp) = MathF.SinCos(MathF.PI * k / rings - MathF.PI / 2); var (s, c) = MathF.SinCos(MathF.Tau * i / sides);
            var d = new Vector3(c * cp, sp, s * cp);
            return new Corner(at + Vector3.Transform(d * r, turn), Vector3.Normalize(Vector3.Transform(d / r, turn)), (float)i / sides, 1 - (float)k / rings);
        }
        for (var k = 0; k < rings; k++)
            for (var i = 0; i < sides; i++)
                if (k == 0) Add([C(i, 0), C(i, 1), C(i + 1, 1)], look);
                else if (k == rings - 1) Add([C(i, k), C(i, k + 1), C(i + 1, k)], look);
                else Quad(C(i, k), C(i, k + 1), C(i + 1, k + 1), C(i + 1, k), look);
    }

    /// <summary>Hanging cloth in soft folds between two points on the floor, seen from both sides.</summary>
    public void Cloth(Look look, Vector3 from, Vector3 to, float y0, float y1, float fold = 0.45f, float deep = 0.05f, float across = 0, float down = 0)
    {
        Shape();
        look = look with { Both = true };
        var run = to - from; var length = run.Length(); run /= length;
        var side = Vector3.Cross(run, Vector3.UnitY); var size = StuffSize.Of(look.Stuff);
        var n = Math.Max(2, (int)MathF.Round(length / fold)) * 4;
        Corner C(int i, float y)
        {
            var t = (float)i / n; var a = t * n / 4 * MathF.Tau;
            var slope = -MathF.Cos(a) * deep / fold * MathF.Tau;
            return new Corner(from + run * (length * t) + side * (MathF.Sin(a) * deep) + new Vector3(0, y, 0), Vector3.Normalize(side + run * slope),
                across > 0 ? t * across : length * t / size, down > 0 ? (y1 - y) / (y1 - y0) * down : -y / size);
        }
        for (var i = 0; i < n; i++) { if (i % 4 == 0) Shape(); Quad(C(i, y1), C(i, y0), C(i + 1, y0), C(i + 1, y1), look); }
    }

    /// <summary>Steps that rise from (x0, y0) to (x1, y1) along x (or along z); one walks on them as on a ramp.</summary>
    public void Steps(Look look, float x0, float z0, float x1, float z1, float y0, float y1, int count, bool alongZ = false, bool falling = false)
    {
        for (var i = 0; i < count; i++)
        {
            float a = (float)i / count, b = (float)(i + 1) / count, h = y0 + (y1 - y0) * (falling ? 1 - a : b);
            if (alongZ) Box(look, x0, y0 - 0.02f, z0 + (z1 - z0) * a, x1, h, z0 + (z1 - z0) * b, solid: false);
            else Box(look, x0 + (x1 - x0) * a, y0 - 0.02f, z0, x0 + (x1 - x0) * b, h, z1, solid: false);
        }
        Grounds.Add(new Ground(x0, z0, x1, z1, falling ? y1 : y0, falling ? y0 : y1, alongZ));
    }
}
