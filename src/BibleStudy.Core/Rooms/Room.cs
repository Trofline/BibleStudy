using System.Numerics;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Rooms;

/// <summary>A station of a place: what stands there, what the Bible says about it.</summary>
public sealed record RoomStation(string Id, IReadOnlyList<VerseRef> Verses, string Name, string Text);

/// <summary>A place one can walk through (Data/rooms.txt: names, texts, verses; the building itself: RoomPlans).</summary>
public sealed record RoomInfo(string Id, VerseRef Verse, string Name, string Text, string Doubt, IReadOnlyList<RoomStation> Stations)
{
    public static IReadOnlyList<RoomInfo> Load()
    {
        var all = new List<RoomInfo>(); List<RoomStation> stations = [];
        foreach (var r in NamedLists.Rows("data/rooms.txt"))
            if (r[0] == "R") all.Add(new RoomInfo(r[1], NamedLists.Verse(r[2]), NamedLists.Text(r, 3), NamedLists.Text(r, 8), NamedLists.Text(r, 13), stations = []));
            else if (r[0] == "S") stations.Add(new RoomStation(r[1], [.. r[2].Split(',').Select(v => NamedLists.Verse(v.Trim()))], NamedLists.Text(r, 3), NamedLists.Text(r, 8)));
        return all;
    }
}

/// <summary>A place, built and lit: what is drawn, where one can walk, and where its stations are.</summary>
public sealed class Room
{
    public required string Id { get; init; }
    public required RoomTree Tree { get; init; }
    public required Sky Sky { get; init; }
    internal IReadOnlyList<Lamp> Lamps { get; init; } = [];
    public required IReadOnlyList<Puff> Puffs { get; init; }
    public required IReadOnlyList<Solid> Solids { get; init; }
    public required IReadOnlyList<Ground> Grounds { get; init; }
    public required IReadOnlyList<Spot> Spots { get; init; }
    /// <summary>The station where one looks into the ark, its lid taken away; -1 where there is none.</summary>
    public int Opens { get; init; } = -1;
    /// <summary>The view from above: where the eye is and where it looks (degrees).</summary>
    public required (Vector3 At, float Yaw, float Pitch) Above { get; init; }
    /// <summary>Meters per second at a walk; large places are crossed faster.</summary>
    public float Pace { get; init; } = 2.6f;

    public const float Eye = 1.65f, Body = 0.28f, StepUp = 0.55f;

    /// <summary>Builds a place beside the page that shows it; in the browser (one thread) in small pieces.</summary>
    public static async Task<Room> BuildAsync(string id, CancellationToken stop, IProgress<double>? progress)
    {
        if (!OperatingSystem.IsBrowser()) return await Task.Run(() => Build(id, true, stop, progress), stop);
        var room = Build(id, false, stop);
        await RoomLight.ComputeInPiecesAsync(room.Tree, room.Sky, room.Lamps, stop, progress);
        return room;
    }

    /// <summary>Builds a place; takes a moment (away from the UI thread). Without light: only the shapes (tests).</summary>
    public static Room Build(string id, bool light = true, CancellationToken stop = default, IProgress<double>? progress = null)
    {
        var b = new RoomBuilder();
        var (sky, above, pace) = RoomPlans.Plan(id, b);
        b.Settle();
        stop.ThrowIfCancellationRequested();
        var tree = new RoomTree(b.Faces);
        stop.ThrowIfCancellationRequested();
        if (light) RoomLight.Compute(tree, sky, b.Lamps, stop, progress);
        return new Room { Id = id, Tree = tree, Sky = sky, Lamps = b.Lamps, Puffs = b.Puffs, Solids = b.Solids, Grounds = b.Grounds, Spots = b.Spots, Above = above, Pace = pace, Opens = b.Spots.FindIndex(s => s.Id == "inside") };
    }

    /// <summary>The floor under a point: the highest one that can be stepped on from the height <paramref name="feet"/>.</summary>
    public float FloorAt(float x, float z, float feet)
    {
        var best = 0f;
        foreach (var g in Grounds) if (g.Holds(x, z) && g.At(x, z) is var h && h <= feet + StepUp && h > best) best = h;
        return best;
    }

    /// <summary>One step from a place (its height = the feet), along walls instead of through them.</summary>
    public Vector3 Walk(Vector3 from, Vector2 by)
    {
        var parts = Math.Max(1, (int)MathF.Ceiling(by.Length() / 0.15f)); by /= parts;
        for (var i = 0; i < parts; i++)
        {
            var p = Free(new Vector3(from.X + by.X, from.Y, from.Z + by.Y));
            p.Y = FloorAt(p.X, p.Z, from.Y);
            if (Blocked(p)) break;
            from = p;
        }
        return from;
    }

    static bool Near(Solid s, Vector3 p, out Vector2 away, out float gap)
    {
        var c = new Vector2(Math.Clamp(p.X, s.X0, s.X1), Math.Clamp(p.Z, s.Z0, s.Z1)); away = new Vector2(p.X, p.Z) - c; gap = away.Length() - s.Round - Body;
        return gap < 0 && s.Y1 > p.Y + StepUp && s.Y0 < p.Y + Eye + 0.1f;
    }

    bool Blocked(Vector3 p) { foreach (var s in Solids) if (Near(s, p, out _, out var gap) && gap < -0.06f) return true; return false; }

    public Vector3 Free(Vector3 p)
    {
        for (var turn = 0; turn < 4; turn++)
        {
            var moved = false;
            foreach (var s in Solids)
            {
                if (!Near(s, p, out var away, out var gap)) continue;
                if (away.Length() < 1e-4f)
                {
                    // inside: out over the nearest edge
                    float w = p.X - s.X0, e = s.X1 - p.X, n = p.Z - s.Z0, o = s.Z1 - p.Z; var least = Math.Min(Math.Min(w, e), Math.Min(n, o)); var out_ = least + s.Round + Body + 0.001f;
                    if (least == w) p.X -= out_; else if (least == e) p.X += out_; else if (least == n) p.Z -= out_; else p.Z += out_;
                }
                else { away *= -gap / away.Length() * 1.002f; p.X += away.X; p.Z += away.Y; }
                moved = true;
            }
            if (!moved) break;
        }
        return p;
    }

    /// <summary>Whether one gets from one point to another in a straight line.</summary>
    public bool Clear(Vector3 a, Vector3 b)
    {
        var p = a;
        for (var left = 4000; left > 0; left--)
        {
            var to = new Vector2(b.X - p.X, b.Z - p.Z); var far = to.Length();
            if (far < 0.12f) return MathF.Abs(p.Y - b.Y) < 1.2f;
            var next = Walk(p, to / far * MathF.Min(0.14f, far));
            if (new Vector2(b.X - next.X, b.Z - next.Z).Length() > far - 0.03f) return false;
            p = next;
        }
        return false;
    }

    /// <summary>The way along the stations as one line of points, and the place of each station in it.</summary>
    public (List<Vector3> Points, int[] Stations) Line()
    {
        var points = new List<Vector3>(); var at = new int[Spots.Count];
        for (var i = 0; i < Spots.Count; i++) { points.AddRange(Spots[i].Via); at[i] = points.Count; points.Add(Spots[i].At); }
        return (points, at);
    }

    /// <summary>The way from where one is to a station: over the point of the line that is reached without a wall between; empty when there is none.</summary>
    public List<Vector3> WayTo(Vector3 from, int station)
    {
        var (line, at) = Line(); var goal = at[station];
        if (Clear(from, line[goal])) return [from, line[goal]];
        var length = new float[line.Count]; for (var i = 1; i < line.Count; i++) length[i] = length[i - 1] + (line[i] - line[i - 1]).Length();
        // first where it is short, then simply what is near
        var all = Enumerable.Range(0, line.Count).ToList(); float Far(int i) => (line[i] - from).Length();
        foreach (var i in all.OrderBy(i => 1.6f * Far(i) + MathF.Abs(length[goal] - length[i])).Take(8).Concat(all.OrderBy(Far).Take(10)).Distinct())
        {
            if (!Clear(from, line[i])) continue;
            var way = new List<Vector3> { from };
            for (var k = i; k != goal; k += Math.Sign(goal - i)) way.Add(line[k]);
            way.Add(line[goal]);
            return way;
        }
        return [];
    }
}
