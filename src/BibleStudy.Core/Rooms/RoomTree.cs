using System.Numerics;

namespace BibleStudy.Core.Rooms;

/// <summary>
/// All faces of a place cut and sorted in a tree (binary space partitioning): from any point one can go through them from the farthest to the
/// nearest, so the picture needs no depth buffer; and a ray finds what it meets first in a few steps (light, shadows, what was tapped).
/// </summary>
public sealed class RoomTree
{
    public sealed class Node
    {
        public Vector3 Normal; public float D;
        public Node? Front, Back;
        public Face[] Faces = [];
        /// <summary>A leaf: faces of one convex body, none of which can cover another.</summary>
        public bool Leaf;
        public Vector3 Min, Max;
    }

    const float Thick = 0.0004f;
    public Node Root { get; }
    public List<Face> All { get; } = [];

    public RoomTree(List<Face> faces) { Root = Build(faces, 0); Chunks(Root); }

    /// <summary>Large faces are taken apart (along the edges of their picture), so that each part can be left out or drawn simpler on its own.</summary>
    void Chunks(Node? node)
    {
        for (; node is not null; node = node.Back)
        {
            if (node.Faces.Any(Large)) node.Faces = [.. node.Faces.SelectMany(Apart)];
            All.AddRange(node.Faces);
            Chunks(node.Front);
        }
    }

    const int Pictures = 4;
    static bool Large(Face f) => f.Corners.Max(c => c.U) - f.Corners.Min(c => c.U) > Pictures * 1.5f || f.Corners.Max(c => c.V) - f.Corners.Min(c => c.V) > Pictures * 1.5f;
    static IEnumerable<Face> Apart(Face f)
    {
        if (!Large(f) || StuffSize.Of(f.Look.Stuff) < 1.5f) { yield return f; yield break; }
        var many = f.Look.Cell > 4 ? Pictures * 3 : Pictures; var rest = f.Corners;
        for (var u = MathF.Floor(rest.Min(c => c.U) / many) * many + many; rest.Length > 2; u += many)
        {
            var (after, strip) = Cut(rest, c => c.U - u, 1e-5f); rest = after;
            for (var v = strip.Length > 2 ? MathF.Floor(strip.Min(c => c.V) / many) * many + many : 0; strip.Length > 2; v += many)
            {
                var (below, piece) = Cut(strip, c => c.V - v, 1e-5f); strip = below;
                if (piece.Length > 2) yield return f.Part(piece);
            }
        }
    }

    static float Side(Vector3 n, float d, Vector3 p) => Vector3.Dot(n, p) - d;

    /// <summary>-1 behind, 1 in front, 0 in the plane, 2 on both sides.</summary>
    static int Where(Face f, Vector3 n, float d)
    {
        bool front = false, back = false;
        foreach (var c in f.Corners) { var s = Side(n, d, c.P); if (s > Thick) front = true; else if (s < -Thick) back = true; }
        return front ? back ? 2 : 1 : back ? -1 : 0;
    }

    Node Build(List<Face> faces, int depth)
    {
        var node = new Node { Min = new(float.MaxValue), Max = new(float.MinValue) };
        foreach (var f in faces) foreach (var c in f.Corners) { node.Min = Vector3.Min(node.Min, c.P); node.Max = Vector3.Max(node.Max, c.P); }
        if (Convex(faces)) { node.Leaf = true; node.Faces = [.. faces]; return node; }
        Face? own = null; var (n, d) = Between(faces) ?? Best(faces, out own);
        node.Normal = n; node.D = d;
        List<Face> front = [], back = [], here = [];
        foreach (var f in faces)
            switch (f == own ? 0 : Where(f, n, d))   // (rounding may put a face a hair out of its own plane)
            {
                case 0: here.Add(f); break;
                case 1: front.Add(f); break;
                case -1: back.Add(f); break;
                default:
                    var (a, b) = Cut(f.Corners, c => Side(n, d, c.P));
                    if (a.Length > 2) front.Add(f.Part(a));
                    if (b.Length > 2) back.Add(f.Part(b));
                    break;
            }
        node.Faces = [.. here];
        if (front.Count > 0) node.Front = Build(front, depth + 1);
        if (back.Count > 0) node.Back = Build(back, depth + 1);
        return node;
    }

    /// <summary>No face lies in front of another one.</summary>
    static bool Convex(List<Face> faces)
    {
        if (faces.Count > 48) return false;
        foreach (var f in faces)
        {
            var d = f.D;
            foreach (var g in faces) if (g != f && Where(g, f.Normal, d) > 0) return false;
        }
        return true;
    }

    /// <summary>A plane along an axis that cuts nothing and has whole shapes on both sides; the most even one.</summary>
    static (Vector3, float)? Between(List<Face> faces)
    {
        var boxes = new Dictionary<int, (Vector3 Min, Vector3 Max, int Count)>();
        foreach (var f in faces)
        {
            var b = boxes.TryGetValue(f.Cluster, out var x) ? x : (new(float.MaxValue), new(float.MinValue), 0);
            foreach (var c in f.Corners) { b.Item1 = Vector3.Min(b.Item1, c.P); b.Item2 = Vector3.Max(b.Item2, c.P); }
            b.Item3++; boxes[f.Cluster] = b;
        }
        if (boxes.Count < 2) return null;
        (Vector3, float)? best = null; var most = (int)(faces.Count * 0.12f);
        for (var axis = 0; axis < 3; axis++)
        {
            var row = boxes.Values.Select(b => (Lo: b.Min[axis], Hi: b.Max[axis], b.Count)).OrderBy(b => b.Lo).ThenBy(b => b.Hi).ToList();
            var reach = float.MinValue; var before = 0;
            foreach (var b in row)
            {
                if (before > 0 && b.Lo >= reach - 0.0002f && Math.Min(before, faces.Count - before) > most)
                { most = Math.Min(before, faces.Count - before); best = (axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ, (reach + b.Lo) / 2); }
                reach = Math.Max(reach, b.Hi); before += b.Count;
            }
        }
        return best;
    }

    /// <summary>The plane of a face that cuts few others; large faces are tried first.</summary>
    static (Vector3, float) Best(List<Face> faces, out Face? best)
    {
        var tries = faces.Count <= 14 ? faces : [.. faces.OrderByDescending(f => f.Area()).Take(9), .. Enumerable.Range(1, 5).Select(i => faces[i * (faces.Count - 1) / 5])];
        best = null; var least = double.MaxValue;
        foreach (var t in tries)
        {
            int front = 0, back = 0, cut = 0; var d = t.D;
            foreach (var f in faces) switch (Where(f, t.Normal, d)) { case 1: front++; break; case -1: back++; break; case 2: cut++; break; }
            var cost = cut * 6.0 + Math.Abs(front - back);
            if (cost < least) { least = cost; best = t; }
        }
        return (best!.Normal, best.D);
    }

    /// <summary>A convex outline cut in two: where the distance is positive, and where it is negative.</summary>
    internal static (Corner[] Plus, Corner[] Minus) Cut(Corner[] c, Func<Corner, float> distance, float thick = Thick)
    {
        List<Corner> plus = [], minus = [];
        var last = c[^1]; var before = distance(last);
        foreach (var now in c)
        {
            var s = distance(now);
            if ((before > thick && s < -thick) || (before < -thick && s > thick)) { var m = Corner.Between(last, now, before / (before - s)); plus.Add(m); minus.Add(m); }
            if (s >= -thick) plus.Add(now);
            if (s <= thick) minus.Add(now);
            last = now; before = s;
        }
        return ([.. plus], [.. minus]);
    }

    // ---- rays -----------------------------------------------------------------------------------------------------------

    /// <summary>The first face between two points, and how far on the way it is (0…1). Faces that give light, and with <paramref name="noRoof"/> the roofs, with <paramref name="noLid"/> the lids, are passed through.</summary>
    public Face? Hit(Vector3 a, Vector3 b, out float at, bool noRoof = false, bool noLid = false) => Hit(Root, a, b, 0, 1, a, b - a, (noRoof, noLid), out at);

    static Face? Hit(Node? node, Vector3 a, Vector3 b, float ta, float tb, Vector3 from, Vector3 way, (bool Roof, bool Lid) no, out float at)
    {
        while (true)
        {
            at = 1;
            if (node is null) return null;
            if (node.Leaf)
            {
                Face? first = null;
                foreach (var f in node.Faces)
                {
                    var down = Vector3.Dot(f.Normal, way); if (MathF.Abs(down) < 1e-9f) continue;
                    var t = (f.D - Vector3.Dot(f.Normal, from)) / down;
                    if (t >= ta - 1e-5f && t <= tb + 1e-5f && t < at && Stops(f, no) && Inside(f, from + way * t)) { at = t; first = f; }
                }
                return first;
            }
            float sa = Side(node.Normal, node.D, a), sb = Side(node.Normal, node.D, b);
            if (sa >= 0 && sb >= 0) { node = node.Front; continue; }
            if (sa < 0 && sb < 0) { node = node.Back; continue; }
            var k = sa / (sa - sb); var mid = a + (b - a) * k; var tm = ta + (tb - ta) * k;
            var (near, far) = sa >= 0 ? (node.Front, node.Back) : (node.Back, node.Front);
            if (Hit(near, a, mid, ta, tm, from, way, no, out at) is { } hit) return hit;
            foreach (var f in node.Faces) if (Stops(f, no) && Inside(f, mid)) { at = tm; return f; }
            node = far; a = mid; ta = tm;
        }
    }

    static bool Stops(Face f, (bool Roof, bool Lid) no) => f.Look.Glow <= 0 && !(no.Roof && f.Roof) && !(no.Lid && f.Lid);

    static bool Inside(Face f, Vector3 p)
    {
        var c = f.Corners;
        for (var i = 0; i < c.Length; i++)
        {
            var a = c[i].P; var b = c[i + 1 == c.Length ? 0 : i + 1].P;
            if (Vector3.Dot(Vector3.Cross(b - a, p - a), f.Normal) < -1e-5f) return false;
        }
        return true;
    }
}
