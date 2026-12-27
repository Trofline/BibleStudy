using System.Numerics;

namespace BibleStudy.Core.Rooms;

/// <summary>
/// Computes once how light falls on every face (sun with shadows, sky, the lamps, a little light from around) and cuts the faces into pieces so
/// small that the light can be painted from corner to corner; where a shadow ends the pieces are finer.
/// </summary>
static class RoomLight
{
    /// <summary>The browser runs the program much more slowly and on one thread: fewer looks around and no finer pieces at the edges of shadows.</summary>
    static readonly bool Simple = OperatingSystem.IsBrowser();

    static readonly Vector3[] Around = Directions(Simple ? 6 : 22);

    static Vector3[] Directions(int n)
    {
        var d = new Vector3[n];
        for (var i = 0; i < n; i++)
        {
            // spread over the half ball, denser towards the top as light counts more there
            var r = MathF.Sqrt((i + 0.5f) / n); var a = i * 2.39996323f;
            d[i] = new Vector3(r * MathF.Cos(a), MathF.Sqrt(1 - r * r), r * MathF.Sin(a));
        }
        return d;
    }

    public static void Compute(RoomTree tree, Sky sky, IReadOnlyList<Lamp> lamps, CancellationToken stop, IProgress<double>? progress)
    {
        var done = 0; var part = Math.Max(1, tree.All.Count / 50);
        Parallel.ForEach(tree.All, new ParallelOptions { CancellationToken = stop, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, f =>
        {
            Face(f, tree, sky, lamps);
            if (progress is not null && Interlocked.Increment(ref done) is var n && n % part == 0) progress.Report((double)n / tree.All.Count);
        });
    }

    /// <summary>The same where there is no second thread (the browser): in small pieces, between which the page can draw and listen.</summary>
    public static async Task ComputeInPiecesAsync(RoomTree tree, Sky sky, IReadOnlyList<Lamp> lamps, CancellationToken stop, IProgress<double>? progress)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew(); var done = 0;
        foreach (var f in tree.All)
        {
            Face(f, tree, sky, lamps); done++;
            if (clock.ElapsedMilliseconds < 50) continue;
            progress?.Report((double)done / tree.All.Count);
            await Task.Delay(1, stop);
            clock.Restart();
        }
    }

    /// <summary>The light that comes straight from the sun and the lamps.</summary>
    static Vector3 Straight(Vector3 p, Vector3 n, Face f, RoomTree tree, Sky sky, IReadOnlyList<Lamp> lamps)
    {
        var from = p + f.Normal * 0.015f;
        var light = Vector3.Zero;
        var sun = Vector3.Dot(n, sky.Sun);
        if (sun > 0 && Vector3.Dot(f.Normal, sky.Sun) > 0 && tree.Hit(from, from + sky.Sun * 120, out _) is null) light += sky.SunColor * sun;
        foreach (var l in lamps)
        {
            var to = l.At - from; var far = to.Length();
            if (far > l.Reach || far < 0.01f) continue;
            var d = Vector3.Dot(n, to) / far;
            if (d <= 0 || Vector3.Dot(f.Normal, to) <= 0) continue;
            var fade = 1 - far / l.Reach; fade *= fade;
            if (far > 0.2f && tree.Hit(from, l.At - to / far * 0.15f, out _) is not null) continue;
            light += l.Color * (d * fade / (0.4f + far * far * 0.10f));
        }
        return light;
    }

    /// <summary>The soft light from the sky and from everything around.</summary>
    static Vector3 Soft(Vector3 p, Vector3 n, Face f, RoomTree tree, Sky sky)
    {
        var from = p + f.Normal * 0.015f;
        var x = Vector3.Normalize(Vector3.Cross(MathF.Abs(n.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY, n)); var z = Vector3.Cross(x, n);
        var soft = Vector3.Zero;
        const float reach = 14;
        foreach (var a in Around)
        {
            var d = x * a.X + n * a.Y + z * a.Z;
            if (Vector3.Dot(d, f.Normal) <= 0.02f) { soft += sky.Inside * 0.5f; continue; }
            if (tree.Hit(from, from + d * reach, out var t) is not { } hit) soft += d.Y > 0 ? Vector3.Lerp(sky.Horizon, sky.Top, d.Y) : sky.Horizon * 0.45f;
            else soft += sky.Inside * (0.4f + 0.6f * MathF.Min(1, t * reach / 3)) * (hit.Look.Tint * 0.5f + new Vector3(0.5f));
        }
        return soft / Around.Length;
    }

    /// <summary>Light as the eye (and the screen) counts it; what is brighter than white is bent down softly.</summary>
    static Vector3 Shown(Vector3 l)
    {
        static float C(float v) { v = v < 0.7f ? v : 0.7f + 0.3f * (1 - MathF.Exp(-(v - 0.7f) / 0.3f)); return MathF.Pow(MathF.Max(0, v), 1 / 2.2f); }
        return new(C(l.X), C(l.Y), C(l.Z));
    }

    static uint Pack(Vector3 c)
    {
        static uint B(float v) => (uint)Math.Clamp((int)(v * 255 + 0.5f), 0, 255);
        return 0xFF000000 | B(c.X) << 16 | B(c.Y) << 8 | B(c.Z);
    }

    static void Face(Face f, RoomTree tree, Sky sky, IReadOnlyList<Lamp> lamps)
    {
        var points = new List<Vector3>(); var uv = new List<Vector2>(); var colors = new List<uint>(); var normals = new List<Vector3>(); var triangles = new List<ushort>();
        var center = Vector3.Zero; foreach (var c in f.Corners) center += c.P; center /= f.Corners.Length;
        f.Center = center; f.Reach = f.Corners.Max(c => (c.P - center).Length());
        var size = StuffSize.Of(f.Look.Stuff); var step = 1f / Math.Max(1, (int)MathF.Round(size / Math.Max(0.02f, f.Look.Cell)));   // pieces per picture
        float uLo = f.Corners.Min(c => c.U), uHi = f.Corners.Max(c => c.U), vLo = f.Corners.Min(c => c.V), vHi = f.Corners.Max(c => c.V);
        var lit = new Dictionary<Vector3, Vector3>(); var at = new Dictionary<(Vector3, int, int), ushort>();

        var soft = new Dictionary<Vector3, Vector3>(); var grown = 1;   // how many times larger than usual the picture lies on the face

        static Vector3 Key(Vector3 p) => new(MathF.Round(p.X, 3), MathF.Round(p.Y, 3), MathF.Round(p.Z, 3));
        // a corner sits exactly in the wall beside it: ask a little further in
        Vector3 Inward(Vector3 p) { var away = center - p; var far = away.Length(); return p + (far > 0.001f ? away / far * MathF.Min(0.035f, far * 0.3f) : default); }
        Vector3 SoftAt(Corner c) { var key = Key(c.P); return soft.TryGetValue(key, out var s) ? s : soft[key] = Soft(Inward(c.P), c.N, f, tree, sky); }

        Vector3 Light(Corner c, (Vector3 A, Vector3 B, Vector3 C, Vector3 D, float U, float V, float W)? square)
        {
            var key = Key(c.P);
            if (lit.TryGetValue(key, out var l)) return l;
            if (f.Look.Glow > 0) return lit[key] = new Vector3(f.Look.Glow);
            // inside a square whose corners are known the soft light lies between theirs (it changes slowly; only shadows need every point)
            if (square is { } q && !soft.ContainsKey(key)) { float u = Math.Clamp((c.U - q.U) / q.W, 0, 1), v = Math.Clamp((c.V - q.V) / q.W, 0, 1); soft[key] = Vector3.Lerp(Vector3.Lerp(q.A, q.B, u), Vector3.Lerp(q.C, q.D, u), v); }
            return lit[key] = Shown(Straight(Inward(c.P), c.N, f, tree, sky, lamps) + SoftAt(c));
        }

        void Piece(Corner[] c, float u0, float v0, float width, int finer, (Vector3 A, Vector3 B, Vector3 C, Vector3 D, float U, float V, float W)? square)
        {
            if (c.Length < 3) return;
            if (square is null && finer > 0 && c.Length == 4 && f.Look.Glow <= 0)
            {
                Corner? K(float u, float v) { foreach (var k in c) if (MathF.Abs(k.U - u) < 1e-4f && MathF.Abs(k.V - v) < 1e-4f) return k; return null; }
                if (K(u0, v0) is { } a && K(u0 + width, v0) is { } b && K(u0, v0 + width) is { } d && K(u0 + width, v0 + width) is { } e) square = (SoftAt(a), SoftAt(b), SoftAt(d), SoftAt(e), u0, v0, width);
            }
            if (finer > 0 && f.Look.Glow <= 0 && triangles.Count < 60000)
            {
                Vector3 lo = new(9), hi = default; var mid = c[0];
                foreach (var k in c) { var l = Light(k, square); lo = Vector3.Min(lo, l); hi = Vector3.Max(hi, l); }
                for (var i = 1; i < c.Length; i++) mid = Corner.Between(mid, c[i], 1f / (i + 1));
                var m = Light(mid, square); lo = Vector3.Min(lo, m); hi = Vector3.Max(hi, m);
                if (Vector3.Dot(hi - lo, new Vector3(0.33f)) > (width * size > 1.2f ? 0.05f : 0.13f))
                {
                    var half = width / 2;
                    var (right, left) = RoomTree.Cut(c, k => k.U - (u0 + half), 1e-5f);
                    foreach (var (part, u) in new[] { (left, u0), (right, u0 + half) })
                    {
                        if (part.Length < 3) continue;
                        var (low, high) = RoomTree.Cut(part, k => k.V - (v0 + half), 1e-5f);
                        Piece(high, u, v0, half, finer - 1, square); Piece(low, u, v0 + half, half, finer - 1, square);
                    }
                    return;
                }
            }
            int ku = (int)MathF.Floor((u0 + width / 2) / grown), kv = (int)MathF.Floor((v0 + width / 2) / grown);
            Span<ushort> index = stackalloc ushort[c.Length];
            for (var i = 0; i < c.Length; i++)
            {
                var key = (c[i].P, ku, kv);
                if (!at.TryGetValue(key, out var n))
                {
                    if (points.Count > 65000) return;
                    at[key] = n = (ushort)points.Count;
                    points.Add(c[i].P); uv.Add(new(Math.Clamp(c[i].U / grown - ku, 0, 1), Math.Clamp(c[i].V / grown - kv, 0, 1))); normals.Add(c[i].N);
                    colors.Add(Pack(Light(c[i], square) * f.Look.Tint));
                }
                index[i] = n;
            }
            for (var i = 2; i < c.Length; i++) { triangles.Add(index[0]); triangles.Add(index[i - 1]); triangles.Add(index[i]); }
        }

        // as fine as about 12 cm where a shadow ends
        var finest = 0; for (var w = step * size; w > 0.19f && finest < (f.Look.Cell > 1 ? 2 : 3); w /= 2) finest++;
        if (f.Reach < 0.25f) { finest = 0; step = 1; }
        if (f.Look.Cell > 4) finest = 0; else if (f.Look.Stuff is Stuff.Linen or Stuff.Woven or Stuff.Veil or Stuff.Goat or Stuff.Hide or Stuff.Metal) finest = Math.Min(finest, 1);
        
        void All(float step, int finer)
        {
            if (Simple) finer = 0;
            var rest = f.Corners;
            for (var iu = (int)MathF.Floor(uLo / step + 1e-4f); rest.Length > 2 && iu * step < uHi - 1e-5f; iu++)
            {
                var edge = (iu + 1) * step;
                var (after, strip) = edge < uHi - 1e-5f ? RoomTree.Cut(rest, c => c.U - edge, 1e-5f) : ([], rest);
                rest = after;
                for (var iv = (int)MathF.Floor(vLo / step + 1e-4f); strip.Length > 2 && iv * step < vHi - 1e-5f; iv++)
                {
                    var low = (iv + 1) * step;
                    var (below, piece) = low < vHi - 1e-5f ? RoomTree.Cut(strip, c => c.V - low, 1e-5f) : ([], strip);
                    strip = below;
                    Piece(piece, iu * step, iv * step, step, finer, null);
                }
            }
        }
        All(step, finest);
        var full = triangles.Count;
        // from far away: the light coarser; the open ground with a larger picture, as its small one would need too many pieces
        if (full > 60)
        {
            if (f.Look.Stuff is Stuff.Grass or Stuff.Rock or Stuff.Sand or Stuff.Earth) { grown = f.Look.Cell > 4 ? 3 : 2; at.Clear(); }
            var more = 0; for (var w = step; w < 0.99f; w *= 2) more++;
            All(grown, f.Look.Cell > 4 ? 0 : Math.Max(0, finest - 1) + more);
        }

        // pieces of different size meet in fine cracks: the whole face lies under them in one color
        if (points.Count > f.Corners.Length)
        {
            var mean = Vector3.Zero; foreach (var l in lit.Values) mean += l; mean = mean / Math.Max(1, lit.Count) * f.Look.Tint * 0.95f;
            var first = points.Count;
            foreach (var c in f.Corners) { points.Add(c.P); uv.Add(new(0.4f + 0.2f * (c.U - uLo) / MathF.Max(1e-4f, uHi - uLo), 0.4f + 0.2f * (c.V - vLo) / MathF.Max(1e-4f, vHi - vLo))); normals.Add(c.N); colors.Add(Pack(mean)); }
            var under = new List<ushort>();
            for (var i = 2; i < f.Corners.Length; i++) { under.Add((ushort)first); under.Add((ushort)(first + i - 1)); under.Add((ushort)(first + i)); }
            triangles.InsertRange(0, under); f.Under = under.Count; full += under.Count;
        }
        f.Full = full;
        (f.Points, f.Uv, f.Colors, f.Normals, f.Triangles) = ([.. points], [.. uv], [.. colors], f.Look.Shine > 0 ? [.. normals] : [], [.. triangles]);
        if (f.Look.Shine > 0)
        {
            var best = center + sky.Sun * 200; var most = tree.Hit(center + f.Normal * 0.02f, center + f.Normal * 0.02f + sky.Sun * 120, out _) is null ? 1.5f : 0;
            foreach (var l in lamps) { var to = l.At - center; var d = to.Length(); if (d < l.Reach && d > 0.01f && l.Color.X / (1 + d * d * 0.05f) is var s && s > most) { most = s; best = l.At; } }
            f.Glint = most > 0 ? best : center + Vector3.UnitY * 200;
        }
    }
}
