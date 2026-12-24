using System.Numerics;
using static BibleStudy.Core.Rooms.RoomBuilder;

namespace BibleStudy.Core.Rooms;

/// <summary>The things that stand in more than one place: lampstand, table, ark, cherubim, people, animals.</summary>
static class RoomParts
{
    public static readonly Look Gold = new(Stuff.Metal, Rgb(0xFFCB5E), 0.9f), GoldWall = new(Stuff.Carved, Rgb(0xFFD27A), 0.55f), Bronze = new(Stuff.Metal, Rgb(0xD08A4C), 0.45f),
        Silver = new(Stuff.Metal, Rgb(0xDDE3EA), 0.7f), Wood = new(Stuff.Planks, Rgb(0xD9B58A)), Cedar = new(Stuff.Cedar, Vector3.One), Linen = new(Stuff.Linen, Vector3.One),
        Woven = new(Stuff.Woven, Vector3.One), Stone = new(Stuff.Ashlar, Rgb(0xFFF0DA)), Marble = new(Stuff.Marble, Vector3.One), Skin = new(Stuff.Plain, Rgb(0xB98A66)),
        Ember = new(Stuff.Glow, Rgb(0xFF8A3A), Glow: 1);
    public static readonly Vector3 Fire = new(1.25f, 0.78f, 0.36f), Warm = Rgb(0xFFC27A);

    public static Look Tint(this Look l, uint color) => l with { Tint = Rgb(color) };

    /// <summary>A station that looks from its place at a point.</summary>
    public static void See(this RoomBuilder b, string id, Vector3 feet, Vector3 at, Vector3 pin, params Vector3[] via)
    {
        var d = at - (feet + V(0, Room.Eye, 0));
        b.Station(id, feet, (MathF.Atan2(d.X, -d.Z) * 180 / MathF.PI + 360) % 360, MathF.Atan2(d.Y, MathF.Sqrt(d.X * d.X + d.Z * d.Z)) * 180 / MathF.PI, pin, via);
    }

    public static void Flame(this RoomBuilder b, Vector3 at, float size, float seed = 0)
    {
        b.Puffs.Add(new Puff(PuffKind.Glow, at, size * 5, Warm, 0.30f, seed));
        b.Puffs.Add(new Puff(PuffKind.Flame, at, size, Vector3.One, 1, seed));
    }

    public static void Smoke(this RoomBuilder b, Vector3 at, float size, float rise, int count, float alpha = 0.4f, uint color = 0xD8D2CC)
    {
        for (var i = 0; i < count; i++) b.Puffs.Add(new Puff(PuffKind.Smoke, at, size, Rgb(color), alpha, (float)i / count, rise));
    }

    /// <summary>The golden lampstand (Exodus 25:31-40): a shaft and six branches with cups like almond blossoms, seven lamps. It stands with its branches along x.</summary>
    public static void Lampstand(this RoomBuilder b, Vector3 at, float height = 1.45f, float yaw = 0, float light = 1.6f, float reach = 11, int sides = 8)
    {
        var s = height / 1.45f;
        b.At(at, yaw, () =>
        {
            b.Turned(Gold, V(0, 0, 0), sides, false, (0.30f, 0), (0.28f, 0.05f), (0.12f, 0.11f), (0.045f, 0.2f));
            b.Rod(Gold, 0.026f, sides, V(0, 0.18f, 0), V(0, 1.36f, 0));
            // four cups on the shaft, three on every branch, and a bud under each pair of branches (25:33-35)
            foreach (var y in new[] { 0.29f, 0.42f, 1.15f, 1.27f }) Blossom(b, V(0, y, 0));
            foreach (var (r, y) in new[] { (0.22f, 1.02f), (0.42f, 0.8f), (0.62f, 0.58f) })
            {
                b.Ball(Gold, V(0, y - 0.03f, 0), V(0.055f, 0.045f, 0.055f), 8);
                foreach (var side in new[] { -1, 1 })
                {
                    var arc = Enumerable.Range(0, 8).Select(i => { var a = i / 7f * MathF.PI / 2; return V(side * r * MathF.Sin(a), y + (1.36f - y) * (1 - MathF.Cos(a)), 0); }).ToArray();
                    b.Rod(Gold, 0.019f, 6, arc);
                    foreach (var i in new[] { 2, 4, 6 }) Blossom(b, arc[i]);
                }
            }
            for (var i = -3; i <= 3; i++)
            {
                var x = i == 0 ? 0 : MathF.Sign(i) * (0.02f + 0.2f * Math.Abs(i));
                b.Turned(Gold, V(x, 1.35f, 0), sides, false, (0.016f, 0), (0.05f, 0.04f), (0.062f, 0.085f), (0, 0.08f));
            }
        }, s);
        var (sn, cs) = MathF.SinCos(yaw * MathF.PI / 180);
        for (var i = -3; i <= 3; i++)
        {
            var x = (i == 0 ? 0 : MathF.Sign(i) * (0.02f + 0.2f * Math.Abs(i))) * s;
            b.Flame(at + V(x * cs, 1.50f * s, x * sn), 0.10f * s, i * 0.37f + at.X);
        }
        b.Lamps.Add(new Lamp(at + V(0, 1.72f * s, 0), Fire * light, reach));
        b.Pillar(at.X, at.Z, 0.35f * s, at.Y, at.Y + height);
    }

    /// <summary>A cup like an almond blossom with its bud.</summary>
    static void Blossom(RoomBuilder b, Vector3 at)
    {
        b.Turned(Gold, at, 5, false, (0, -0.045f), (0.030f, -0.018f), (0.022f, 0.004f), (0.046f, 0.034f), (0, 0.022f));
    }

    /// <summary>A ring for a pole that runs along x (or along z).</summary>
    public static void Ring(RoomBuilder b, Look look, Vector3 at, float r, bool alongZ, float thick = 0.011f) =>
        b.Rod(look, thick, 4, [.. Enumerable.Range(0, 9).Select(i => { var (s, c) = MathF.SinCos(i * MathF.Tau / 8); return at + (alongZ ? V(c * r, s * r, 0) : V(0, s * r, c * r)); })]);

    /// <summary>The table with twelve loaves in two rows (Leviticus 24:5-6); its length along x: two cubits by one, a cubit and a half high.
    /// <paramref name="holy"/>: with the rim, the rings, the poles and the golden vessels of the tabernacle (Exodus 25:23-30).</summary>
    public static void Table(this RoomBuilder b, Vector3 at, Look look, bool bread = true, float l = 0.9f, float w = 0.45f, float h = 0.675f, bool holy = false)
    {
        b.At(at, 0, () =>
        {
            b.Box(look, -l / 2, h - 0.05f, -w / 2, l / 2, h, w / 2, "", false);
            b.Box(look, -l / 2 + 0.04f, h - 0.12f, -w / 2 + 0.04f, l / 2 - 0.04f, h - 0.05f, w / 2 - 0.04f, "t", false);
            foreach (var x in new[] { -1, 1 }) foreach (var z in new[] { -1, 1 }) b.Box(look, x * (l / 2 - 0.07f) - 0.03f, 0, z * (w / 2 - 0.07f) - 0.03f, x * (l / 2 - 0.07f) + 0.03f, h - 0.12f, z * (w / 2 - 0.07f) + 0.03f, "bt", false);
            if (holy)
            {
                // a rim of a handbreadth around it, a molding on table and rim, a ring at each leg close to the rim
                foreach (var y in new[] { h - 0.018f, h - 0.13f }) b.Box(look, -l / 2 - 0.012f, y - 0.012f, -w / 2 - 0.012f, l / 2 + 0.012f, y + 0.012f, w / 2 + 0.012f, "", false);
                foreach (var z in new[] { -1, 1 })
                {
                    foreach (var x in new[] { -1, 1 }) Ring(b, look, V(x * (l / 2 - 0.07f), h - 0.165f, z * (w / 2 + 0.02f)), 0.032f, false);
                    b.Rod(look, 0.02f, 6, V(-l, h - 0.165f, z * (w / 2 + 0.02f)), V(l, h - 0.165f, z * (w / 2 + 0.02f)));
                    // jars and bowls for the drink offerings, plates and cups
                    b.Turned(Gold, V(0, h, z * 0.135f), 10, false, (0.025f, 0), (0.042f, 0.05f), (0.016f, 0.11f), (0.024f, 0.14f), (0, 0.13f));
                    foreach (var x in new[] { -1, 1 }) b.Turned(Gold, V(x * 0.395f, h, z * 0.15f), 10, false, (0.018f, 0), (0.045f, 0.035f), (0, 0.012f));
                }
            }
            if (!bread) return;
            foreach (var x in new[] { -1, 1 })
            {
                for (var i = 0; i < 6; i++) b.Turned(new Look(Stuff.Plain, Rgb(i % 2 == 0 ? 0xD9A25Cu : 0xCF9650u)), V(x * l * 0.22f, h + i * 0.055f, 0), 10, false, (0.13f, 0), (0.15f, 0.025f), (0.12f, 0.05f), (0, 0.055f));
                b.Turned(Gold, V(x * l * 0.22f, h + 0.33f, 0), 8, false, (0.03f, 0), (0.05f, 0.05f), (0, 0.05f));
            }
        });
        b.Block(at.X - l / 2, at.Z - w / 2, at.X + l / 2, at.Z + w / 2, at.Y, at.Y + 1);
    }

    /// <summary>The altar of incense: a cubit square, two high, with horns (Exodus 30:1-5); in the tabernacle with rings and poles.</summary>
    public static void Incense(this RoomBuilder b, Vector3 at, float w = 0.45f, float h = 0.9f, Look? look = null, bool poles = false)
    {
        var gold = look ?? Gold;
        b.At(at, 0, () =>
        {
            b.Box(gold, -w / 2, 0, -w / 2, w / 2, h - 0.08f, w / 2, "b", false);
            b.Box(gold, -w / 2 - 0.03f, h - 0.08f, -w / 2 - 0.03f, w / 2 + 0.03f, h, w / 2 + 0.03f, "", false);
            Horns(b, gold, w / 2, h, w * 0.16f);
            b.Box(Ember, -w / 4, h, -w / 4, w / 4, h + 0.02f, w / 4, "b", false);
            if (poles) foreach (var z in new[] { -1, 1 }) { Ring(b, gold, V(0, h - 0.12f, z * (w / 2 + 0.025f)), 0.03f, false); b.Rod(gold, 0.018f, 6, V(-0.75f, h - 0.12f, z * (w / 2 + 0.025f)), V(0.75f, h - 0.12f, z * (w / 2 + 0.025f))); }
        });
        b.Block(at.X - w / 2, at.Z - w / 2, at.X + w / 2, at.Z + w / 2, at.Y, at.Y + h);
        b.Smoke(at + V(0, h, 0), 0.34f, 1.5f, 6, 0.24f);
        b.Lamps.Add(new Lamp(at + V(0, h + 0.3f, 0), Fire * 0.35f, 4));
    }

    /// <summary>Four horns on the corners of an altar.</summary>
    public static void Horns(this RoomBuilder b, Look look, float half, float y, float size)
    {
        foreach (var x in new[] { -1, 1 })
            foreach (var z in new[] { -1, 1 })
            {
                b.Shape();
                Vector3 P(float i, float j) => V(x * half - x * size * i, y, z * half - z * size * j); var top = V(x * (half + size * 0.15f), y + size * 1.5f, z * (half + size * 0.15f));
                Vector3[] ring = x * z > 0 ? [P(0, 0), P(0, 1), P(1, 1), P(1, 0)] : [P(0, 0), P(1, 0), P(1, 1), P(0, 1)];
                for (var i = 0; i < 4; i++)
                {
                    var (p, q) = (ring[i], ring[(i + 1) % 4]); var mid = V(x * (half - size / 2), y + size / 2, z * (half - size / 2));
                    var out_ = Vector3.Dot(Vector3.Cross(q - p, top - p), (p + q) / 2 - mid) > 0;
                    if (out_) b.Flat(look, p, q, top); else b.Flat(look, q, p, top);
                }
            }
    }

    /// <summary>The ark with the mercy seat, the two cherubim and the poles (Exodus 25:10-22): two and a half cubits long, one and a half wide and high; its length along z, as one sees it from the east.
    /// The poles point to the east, as their ends were seen from the holy place (1 Kings 8:8).
    /// What lies in it belongs to the station "inside": the two tablets, and with <paramref name="all"/> also Aaron's staff and the jar of manna (Hebrews 9:4; in the temple only the tablets, 1 Kings 8:9).</summary>
    public static void Ark(this RoomBuilder b, Vector3 at, bool all)
    {
        b.At(at, 90, () =>
        {
            const float L = 0.5625f, W = 0.3375f, x1 = L - 0.03f, z1 = W - 0.03f, y0 = 0.13f, y1 = 0.675f;   // half the length, half the width, the inside
            b.Box(Gold with { Cell = 0.3f }, -L, 0.07f, -W, L, y1, W, "t", false);
            // overlaid with gold inside too (25:11): the rim, the four walls and the floor
            var inner = Gold with { Cell = 0.15f };
            b.Shape(); b.Flat(inner, V(-x1, y0, -z1), V(-x1, y0, z1), V(x1, y0, z1), V(x1, y0, -z1));
            b.Shape(); b.Flat(inner, V(-x1, y0, z1), V(-x1, y1, z1), V(x1, y1, z1), V(x1, y0, z1)); b.Flat(inner, V(-x1, y0, -z1), V(x1, y0, -z1), V(x1, y1, -z1), V(-x1, y1, -z1));
            b.Flat(inner, V(-x1, y0, -z1), V(-x1, y1, -z1), V(-x1, y1, z1), V(-x1, y0, z1)); b.Flat(inner, V(x1, y0, -z1), V(x1, y0, z1), V(x1, y1, z1), V(x1, y1, -z1));
            b.Shape(); foreach (var z in new[] { -1, 1 }) b.Flat(Gold, V(-L, y1, z < 0 ? -W : z1), V(-L, y1, z < 0 ? -z1 : W), V(L, y1, z < 0 ? -z1 : W), V(L, y1, z < 0 ? -W : z1));
            foreach (var x in new[] { -1, 1 }) b.Flat(Gold, V(x < 0 ? -L : x1, y1, -z1), V(x < 0 ? -L : x1, y1, z1), V(x < 0 ? -x1 : L, y1, z1), V(x < 0 ? -x1 : L, y1, -z1));
            // the golden molding around it
            foreach (var y in new[] { 0.10f, 0.635f })
            {
                foreach (var z in new[] { -1, 1 }) b.Rod(Gold, 0.016f, 6, V(-L - 0.008f, y, z * (W + 0.008f)), V(L + 0.008f, y, z * (W + 0.008f)));
                foreach (var x in new[] { -1, 1 }) b.Rod(Gold, 0.016f, 6, V(x * (L + 0.008f), y, -W - 0.008f), V(x * (L + 0.008f), y, W + 0.008f));
            }
            foreach (var x in new[] { -1, 1 })
            {
                foreach (var z in new[] { -1, 1 })
                {
                    b.Box(Gold, x * (L - 0.06f) - 0.045f, 0, z * (W - 0.06f) - 0.045f, x * (L - 0.06f) + 0.045f, 0.07f, z * (W - 0.06f) + 0.045f, "bt", false);
                    Ring(b, Gold, V(x * (L + 0.045f), 0.20f, z * (W - 0.07f)), 0.040f, true, 0.013f);
                }
                b.Rod(Gold, 0.027f, 8, V(x * (L + 0.045f), 0.20f, -1.75f), V(x * (L + 0.045f), 0.20f, 1.75f));
            }
            b.Lid(() =>
            {
                b.Box(Gold, -L, 0.68f, -W, L, 0.745f, W, "", false);   // as long and as wide as the ark (25:17)
                foreach (var x in new[] { -1, 1 }) b.At(V(x * 0.43f, 0.745f, 0), x < 0 ? 90 : 270, () => Kneeling(b), 1.25f);
            });
            b.Thing("inside", () =>
            {
                // the first tablet on the right, as Hebrew is read
                Tablet(b, Stuff.LawOne, all ? -0.29f : -0.20f); Tablet(b, Stuff.LawTwo, all ? 0.06f : 0.20f);
                if (all) { Staff(b); Manna(b, V(0.39f, y0, 0.12f)); }
            });
        });
        b.Lamps.Add(new Lamp(at + V(0.12f, 0.64f, 0), V(0.62f, 0.54f, 0.42f), 1.2f));   // so that something is seen in it
        b.Block(at.X - 0.36f, at.Z - 0.66f, at.X + 0.36f, at.Z + 0.66f, at.Y, at.Y + 1.2f);
    }

    /// <summary>A tablet of stone, leaning against the back of the ark, its writing to the one who looks in.</summary>
    static void Tablet(RoomBuilder b, Stuff writing, float x)
    {
        const float w = 0.155f, thick = 0.045f; var rock = new Look(Stuff.Plain, Rgb(0xC9BBA2), Cell: 0.1f);
        Vector3 low = V(x, 0.135f, 0.08f), up = Vector3.Normalize(V(0, 0.36f, 0.19f)) * 0.42f, back = Vector3.Normalize(V(0, -0.19f, 0.36f)) * thick, side = V(w, 0, 0);
        // as one looks at it from the front, x runs to the left
        Vector3 ul = low + side + up, ll = low + side, lr = low - side, ur = low - side + up;
        b.Shape(); b.Panel(new Look(writing, Vector3.One, Cell: 0.1f), ul, ll, lr, ur, 1, 1);
        b.Flat(rock, ul + back, ul, ur, ur + back); b.Flat(rock, ul + back, ll + back, ll, ul); b.Flat(rock, ur, lr, lr + back, ur + back); b.Flat(rock, ur + back, lr + back, ll + back, ul + back);
    }

    /// <summary>Aaron's staff that had budded, blossomed and borne almonds (Numbers 17).</summary>
    static void Staff(RoomBuilder b)
    {
        Look bark = new(Stuff.Plain, Rgb(0x7A5636), Cell: 0.1f), leaf = new(Stuff.Plain, Rgb(0x6E8F45), Both: true, Cell: 0.1f), petal = new(Stuff.Plain, Rgb(0xFBEDF0), Cell: 0.1f), heart = new(Stuff.Plain, Rgb(0xD9728C), Cell: 0.1f), almond = new(Stuff.Plain, Rgb(0xB98850), Cell: 0.1f);
        Vector3[] line = [V(-0.50f, 0.16f, 0.03f), V(-0.30f, 0.165f, 0.005f), V(-0.08f, 0.175f, -0.01f), V(0.12f, 0.17f, -0.03f), V(0.32f, 0.175f, -0.05f), V(0.50f, 0.165f, -0.09f)];
        b.Rod(bark, 0.017f, 8, line);
        Vector3 On(float t) { t *= line.Length - 1; var i = Math.Min((int)t, line.Length - 2); return Vector3.Lerp(line[i], line[i + 1], t - i); }
        for (var i = 0; i < 7; i++)
        {
            var at = On(0.30f + i * 0.108f); var s = i % 2 == 0 ? 1 : -1; var tip = at + V(0.03f, 0.045f + 0.012f * (i % 3), s * 0.045f);
            b.Rod(bark, 0.005f, 4, at, tip);
            b.Shape(); b.Flat(leaf, at + V(0.005f, 0.018f, 0), at + V(0.045f, 0.040f, s * -0.022f), at + V(0.095f, 0.036f, s * -0.030f), at + V(0.050f, 0.020f, s * -0.040f));
            if (i % 3 == 2) { b.Ball(almond, tip, V(0.022f, 0.014f, 0.014f), 8); continue; }
            for (var k = 0; k < 5; k++) { var (sn, cs) = MathF.SinCos(k * MathF.Tau / 5); b.Ball(petal, tip + V(cs * 0.017f, 0.004f, sn * 0.017f), V(0.013f, 0.006f, 0.013f), 6); }
            b.Ball(heart, tip + V(0, 0.008f, 0), V(0.007f, 0.006f, 0.007f), 6);
        }
    }

    /// <summary>The golden jar with an omer of manna, white like coriander seed (Exodus 16:31-34).</summary>
    static void Manna(RoomBuilder b, Vector3 at)
    {
        b.Turned(Gold with { Cell = 0.1f }, at, 18, false, (0.050f, 0), (0.046f, 0.015f), (0.085f, 0.07f), (0.098f, 0.14f), (0.085f, 0.21f), (0.060f, 0.25f), (0.064f, 0.27f), (0.076f, 0.29f), (0.066f, 0.288f), (0.056f, 0.262f));
        var seed = new Look(Stuff.Plain, Rgb(0xFFFDF4), Cell: 0.1f);
        b.Turned(seed, at + V(0, 0.262f, 0), 14, false, (0.058f, 0), (0.035f, 0.014f), (0, 0.02f));
        for (var i = 0; i < 22; i++) { var r = 0.052f * MathF.Sqrt((i + 0.5f) / 22); var (sn, cs) = MathF.SinCos(i * 2.39996f); b.Ball(seed, at + V(cs * r, 0.280f - r * 0.22f, sn * r), V(0.009f, 0.008f, 0.009f), 5); }
    }

    /// <summary>A cherub on the mercy seat, looking north before it is turned: kneeling, bowed, its wings spread forward over the seat.</summary>
    static void Kneeling(RoomBuilder b)
    {
        b.Turned(Gold, V(0, 0, 0.02f), 14, false, (0.100f, 0), (0.098f, 0.05f), (0.066f, 0.15f), (0.072f, 0.26f), (0.052f, 0.325f), (0.022f, 0.355f));
        b.Ball(Gold, V(0, 0.045f, -0.05f), V(0.085f, 0.045f, 0.10f), 12);   // the knees
        b.Ball(Gold, V(0, 0.395f, -0.012f), V(0.040f, 0.052f, 0.045f), 12);
        foreach (var x in new[] { -1, 1 }) b.Rod(Gold, 0.017f, 6, V(x * 0.068f, 0.30f, 0.01f), V(x * 0.080f, 0.20f, -0.03f), V(x * 0.015f, 0.215f, -0.095f));
        foreach (var x in new[] { -1, 1 }) Wing(b, Gold, V(x * 0.055f, 0.29f, 0.05f), V(x * 0.10f, 0.20f, -0.08f), V(x * 0.05f, 0.20f, -0.325f), 0.17f);
    }

    /// <summary>A wing of long feathers from the shoulder over the bend to the tip.</summary>
    public static void Wing(this RoomBuilder b, Look look, Vector3 shoulder, Vector3 up, Vector3 tip, float deep)
    {
        look = look with { Stuff = Stuff.Feather, Both = true };
        const int n = 7;
        Vector3 Arc(float t) => shoulder + up * MathF.Sin(MathF.Min(1, t * 1.15f) * MathF.PI * 0.62f) * 1.05f * (1 - t * 0.35f) + tip * t;
        for (var i = 0; i < n; i++)
        {
            float t0 = i / (float)n, t1 = (i + 1) / (float)n;
            Vector3 a = Arc(t0), c = Arc(t1);
            Vector3 fall0 = V(0, -deep * (0.75f + 0.65f * MathF.Sin(t0 * MathF.PI)), 0) + tip * 0.10f, fall1 = V(0, -deep * (0.75f + 0.65f * MathF.Sin(t1 * MathF.PI)) * (i == n - 1 ? 0.5f : 1), 0) + tip * 0.10f;
            b.Shape();
            b.Panel(look, a, a + fall0, c + fall1, c);
        }
    }

    /// <summary>A standing cherub as in Solomon's temple: a robe, a face and two wide wings; looks north before it is turned; height 1, half the span 0.5.</summary>
    public static void Cherub(this RoomBuilder b, Look look)
    {
        b.Turned(look, V(0, 0, 0), 14, false, (0.115f, 0), (0.10f, 0.1f), (0.075f, 0.45f), (0.085f, 0.67f), (0.06f, 0.80f), (0.028f, 0.855f));
        b.Ball(look, V(0, 0.93f, -0.005f), V(0.052f, 0.07f, 0.057f), 14);
        foreach (var x in new[] { -1, 1 })
        {
            b.Wing(look, V(x * 0.06f, 0.76f, 0.03f), V(x * 0.05f, 0.18f, 0.02f), V(x * 0.44f, 0.02f, 0), 0.30f);
            b.Rod(look, 0.022f, 6, V(x * 0.08f, 0.73f, 0), V(x * 0.10f, 0.56f, -0.04f), V(x * 0.03f, 0.59f, -0.10f));
        }
    }

    /// <summary>A person in a long garment, looking north before being turned. No faces are drawn.</summary>
    public static void Person(this RoomBuilder b, Vector3 at, float yaw, Look robe, Look over, Look head, float size = 1.7f, bool solid = true)
    {
        b.At(at, yaw, () =>
        {
            b.Turned(robe, V(0, 0, 0), 14, false, (0.155f, 0.01f), (0.14f, 0.12f), (0.105f, 0.45f), (0.105f, 0.56f));
            b.Turned(over, V(0, 0, 0), 14, false, (0.112f, 0.44f), (0.108f, 0.56f), (0.125f, 0.74f), (0.085f, 0.82f), (0.035f, 0.85f));
            b.Rod(Skin, 0.03f, 8, V(0, 0.83f, 0), V(0, 0.88f, 0));
            b.Ball(Skin, V(0, 0.925f, -0.004f), V(0.05f, 0.066f, 0.056f), 12);
            b.Turned(head, V(0, 0.93f, 0.006f), 12, false, (0.062f, 0), (0.07f, 0.025f), (0.06f, 0.07f), (0, 0.09f));
            foreach (var x in new[] { -1, 1 })
            {
                b.Rod(over, 0.036f, 8, V(x * 0.105f, 0.775f, 0), V(x * 0.15f, 0.62f, -0.01f), V(x * 0.11f, 0.52f, -0.08f));
                b.Ball(Skin, V(x * 0.10f, 0.515f, -0.10f), V(0.02f, 0.02f, 0.03f), 6);
            }
        }, size);
        if (solid) b.Pillar(at.X, at.Z, 0.25f, at.Y, at.Y + size);
    }

    /// <summary>The high priest in the garments of Exodus 28: tunic, blue robe with bells, ephod, breastpiece with twelve stones, turban with the golden plate.</summary>
    public static void HighPriest(this RoomBuilder b, Vector3 at, float yaw)
    {
        var blue = new Look(Stuff.Linen, Rgb(0x3E5FA8));
        b.At(at, yaw, () =>
        {
            b.Turned(Linen, V(0, 0, 0), 16, false, (0.15f, 0.005f), (0.142f, 0.12f));
            b.Turned(blue, V(0, 0, 0), 16, false, (0.158f, 0.10f), (0.112f, 0.44f), (0.106f, 0.56f), (0.124f, 0.74f), (0.085f, 0.82f), (0.035f, 0.85f));
            for (var i = 0; i < 24; i++) { var a = i * MathF.Tau / 24; b.Ball(i % 2 == 0 ? Gold : new Look(Stuff.Plain, Rgb((i / 2 % 3) switch { 0 => 0x3E5FA8u, 1 => 0x7A3E9Du, _ => 0xA4323Eu })), V(MathF.Cos(a) * 0.158f, 0.095f, MathF.Sin(a) * 0.158f), V(0.011f, 0.014f, 0.011f), 6); }
            b.Turned(Woven, V(0, 0, 0), 16, false, (0.135f, 0.32f), (0.116f, 0.52f), (0.131f, 0.70f), (0.126f, 0.755f));
            b.Turned(Woven, V(0, 0, 0), 16, false, (0.123f, 0.485f), (0.123f, 0.525f));   // the band is of the same work as the ephod (28:8)
            b.Box(Gold, -0.066f, 0.575f, -0.146f, 0.066f, 0.715f, -0.120f, "s", false);
            uint[] stones = [0xB3242E, 0xE3C04A, 0x2E8B57, 0x2F9E8F, 0x274E9C, 0xCFE6EE, 0xE07B2A, 0x8D8FA3, 0x7A3E9D, 0x59B7A6, 0x20222A, 0x5C9E52];
            for (var i = 0; i < 12; i++) { var (x, y) = (-0.045f + i % 3 * 0.045f, 0.695f - i / 3 * 0.034f); b.Ball(new Look(Stuff.Plain, Rgb(stones[i]), 0.7f), V(x, y, -0.147f), V(0.013f, 0.011f, 0.008f), 6); }
            foreach (var x in new[] { -1, 1 })
            {
                b.Rod(blue, 0.038f, 8, V(x * 0.105f, 0.775f, 0), V(x * 0.155f, 0.63f, -0.01f), V(x * 0.135f, 0.52f, -0.09f));
                b.Ball(Skin, V(x * 0.13f, 0.515f, -0.115f), V(0.02f, 0.02f, 0.03f), 6);
                b.Ball(new Look(Stuff.Plain, Rgb(0x25272E), 0.6f), V(x * 0.08f, 0.823f, -0.015f), V(0.018f, 0.012f, 0.018f), 6);
                b.Rod(Gold, 0.004f, 4, V(x * 0.08f, 0.826f, -0.03f), V(x * 0.075f, 0.775f, -0.115f), V(x * 0.058f, 0.712f, -0.149f));   // chains to the breastpiece (28:24-25)
            }
            b.Rod(Skin, 0.03f, 8, V(0, 0.83f, 0), V(0, 0.88f, 0));
            b.Ball(Skin, V(0, 0.925f, -0.004f), V(0.05f, 0.066f, 0.056f), 12);
            b.Ball(new Look(Stuff.Plain, Rgb(0x5A4636)), V(0, 0.888f, -0.028f), V(0.042f, 0.05f, 0.034f), 10);
            b.Turned(Linen, V(0, 0.94f, 0.004f), 14, false, (0.062f, 0), (0.078f, 0.03f), (0.07f, 0.075f), (0, 0.10f));
            b.Turned(blue, V(0, 0.94f, 0.004f), 14, false, (0.075f, 0.012f), (0.078f, 0.026f)); b.Box(Gold, -0.045f, 0.948f, -0.083f, 0.045f, 0.972f, -0.070f, "s", false);   // the plate on a blue cord (28:36-37)
        }, 1.78f);
        b.Pillar(at.X, at.Z, 0.28f, at.Y, at.Y + 1.8f);
    }

    /// <summary>A scroll, rolled up from both ends, lying along x.</summary>
    public static void Scroll(this RoomBuilder b, Vector3 at, float yaw) => b.At(at, yaw, () =>
    {
        var skin = new Look(Stuff.Linen, Rgb(0xE2CFA4), Cell: 0.2f);
        foreach (var z in new[] { -0.045f, 0.045f }) { b.Rod(skin, 0.045f, 10, V(-0.20f, 0.045f, z), V(0.20f, 0.045f, z)); }
        b.Shape(); b.Flat(skin, V(-0.20f, 0.09f, 0.045f), V(0.20f, 0.09f, 0.045f), V(0.20f, 0.09f, -0.045f), V(-0.20f, 0.09f, -0.045f));
    });

    /// <summary>How a four-legged animal is built (in parts of its shoulder height).</summary>
    public readonly record struct Beast(uint Color, float Height, float Long = 1.25f, float Fat = 0.30f, float Neck = 0.35f, float NeckUp = 0.35f, float Head = 0.17f, float Leg = 0.07f, uint HeadColor = 0, char Extra = ' ');

    public static readonly Beast Ox = new(0xB58A5E, 1.35f, 1.35f, 0.33f, 0.3f, 0.12f, 0.17f, 0.075f, 0, 'h'), Sheep = new(0xEDE6D6, 0.72f, 1.15f, 0.40f, 0.22f, 0.25f, 0.17f, 0.055f, 0x5C4A3C),
        Camel = new(0xC79E68, 1.9f, 1.05f, 0.24f, 0.55f, 0.35f, 0.12f, 0.05f, 0, 'c'), Elephant = new(0x8E8A88, 2.7f, 1.15f, 0.40f, 0.26f, 0.08f, 0.24f, 0.12f, 0, 'e'), Giraffe = new(0xD9A95A, 2.4f, 0.75f, 0.20f, 0.35f, 1.0f, 0.09f, 0.045f),
        Lion = new(0xCF9C54, 1.05f, 1.35f, 0.26f, 0.25f, 0.22f, 0.20f, 0.065f, 0, 'm'), Horse = new(0x7A5236, 1.5f, 1.25f, 0.25f, 0.38f, 0.38f, 0.14f, 0.05f), Donkey = new(0x8F8579, 1.1f, 1.2f, 0.27f, 0.3f, 0.32f, 0.16f, 0.055f, 0, 'a'),
        Goat = new(0x6E5A4A, 0.75f, 1.2f, 0.28f, 0.25f, 0.35f, 0.16f, 0.055f, 0, 'h'), Bear = new(0x5B4030, 1.1f, 1.35f, 0.38f, 0.22f, 0.08f, 0.24f, 0.11f), Deer = new(0xA9764A, 1.15f, 1.15f, 0.22f, 0.3f, 0.5f, 0.13f, 0.04f, 0, 'd'), Bronze12 = new(0xD08A4C, 1.45f, 1.4f, 0.33f, 0.3f, 0.12f, 0.17f, 0.08f, 0, 'h');

    /// <summary>An animal, looking north before it is turned.</summary>
    public static void Animal(this RoomBuilder b, Beast a, Vector3 at, float yaw, bool metal = false)
    {
        Look Of(uint c) => metal ? Bronze : new Look(c == Sheep.Color ? Stuff.Goat : Stuff.Hide, c == Sheep.Color ? new Vector3(1.45f, 1.5f, 1.55f) : Rgb(c) * 1.2f);
        var skin = Of(a.Color); var face = Of(a.HeadColor == 0 ? a.Color : a.HeadColor);
        b.At(at, yaw, () =>
        {
            float l = a.Long / 2, y = 1 - a.Fat * 0.85f;
            b.Ball(skin, V(0, y, 0), V(a.Fat, a.Fat * 0.95f, l), 12);
            foreach (var x in new[] { -1, 1 }) foreach (var z in new[] { -1, 1 }) b.Rod(skin, a.Leg, 6, V(x * a.Fat * 0.55f, y, z * l * 0.66f), V(x * a.Fat * 0.55f, y * 0.5f, z * l * 0.70f), V(x * a.Fat * 0.55f, 0, z * l * 0.66f));
            Vector3 root = V(0, y + a.Fat * 0.35f, -l * 0.78f), head = V(0, y + a.Fat * 0.35f + a.NeckUp, -l * 0.78f - a.Neck);
            b.Rod(skin, Math.Max(a.Leg * 1.35f, a.Head * 0.62f), 8, root + V(0, -0.05f, 0.08f), (root + head) / 2, head);
            b.Ball(face, head + V(0, 0.01f, -a.Head * 0.5f), V(a.Head * 0.62f, a.Head * 0.68f, a.Head * 1.15f), 10);
            foreach (var x in new[] { -1, 1 }) b.Ball(face, head + V(x * a.Head * (a.Extra == 'e' ? 1.15f : 0.65f), a.Head * 0.5f, a.Head * 0.15f), a.Extra switch { 'e' => V(a.Head * 0.75f, a.Head * 0.85f, 0.03f), 'a' => V(0.025f, a.Head * 0.75f, 0.035f), _ => V(a.Head * 0.32f, a.Head * 0.2f, 0.03f) }, 6);
            b.Rod(skin, 0.02f, 5, V(0, y + a.Fat * 0.3f, l * 0.95f), V(0, y - 0.05f, l * 1.12f), V(0, y * 0.55f, l * 1.1f));
            var horn = metal ? Bronze : new Look(Stuff.Plain, Rgb(0xE8DCC0));
            switch (a.Extra)
            {
                case 'h': foreach (var x in new[] { -1, 1 }) b.Rod(horn, 0.022f, 5, head + V(x * a.Head * 0.4f, a.Head * 0.55f, 0), head + V(x * a.Head * 1.2f, a.Head * 0.9f, 0), head + V(x * a.Head * 1.35f, a.Head * 1.6f, -0.05f)); break;
                case 'd': foreach (var x in new[] { -1, 1 }) { b.Rod(horn, 0.014f, 5, head + V(x * 0.04f, 0.08f, 0), head + V(x * 0.16f, 0.28f, 0.05f), head + V(x * 0.14f, 0.5f, 0)); b.Rod(horn, 0.012f, 5, head + V(x * 0.15f, 0.26f, 0.05f), head + V(x * 0.28f, 0.42f, 0)); } break;
                case 'e':
                    b.Rod(skin, 0.05f, 8, head + V(0, -0.02f, -a.Head * 1.4f), head + V(0, -0.3f, -a.Head * 1.75f), head + V(0, -0.62f, -a.Head * 1.6f));
                    foreach (var x in new[] { -1, 1 }) b.Rod(horn, 0.018f, 5, head + V(x * 0.09f, -0.12f, -a.Head * 1.2f), head + V(x * 0.11f, -0.2f, -a.Head * 2.1f)); break;
                case 'c': b.Ball(skin, V(0, y + a.Fat * 1.05f, 0.03f), V(0.13f, 0.17f, 0.2f), 8); break;
                case 'm': b.Ball(Of(0x7E4E25), head + V(0, -0.02f, a.Head * 0.35f), V(a.Head * 1.2f, a.Head * 1.3f, a.Head * 0.8f), 10); break;
            }
        }, a.Height);
        b.Pillar(at.X, at.Z, a.Height * a.Long * 0.36f, at.Y, at.Y + a.Height);
    }

    /// <summary>A column with base and capital.</summary>
    public static void Column(this RoomBuilder b, Look look, Vector3 at, float r, float h, int sides = 12, Look? cap = null)
    {
        b.Box(look, at.X - r * 1.35f, at.Y, at.Z - r * 1.35f, at.X + r * 1.35f, at.Y + r * 0.45f, at.Z + r * 1.35f, "b", false);
        b.Turned(look, at, sides, true, (r * 1.2f, r * 0.45f), (r * 1.2f, r * 0.7f), (r, r * 0.95f), (r * 0.86f, h - r * 1.7f));
        b.Turned(cap ?? look, at, sides, false, (r * 0.86f, h - r * 1.7f), (r * 0.98f, h - r * 1.55f), (r * 0.95f, h - r * 1.3f), (r * 1.35f, h - r * 0.4f));
        b.Box(cap ?? look, at.X - r * 1.4f, at.Y + h - r * 0.4f, at.Z - r * 1.4f, at.X + r * 1.4f, at.Y + h, at.Z + r * 1.4f, "", false);
    }

    /// <summary>The fire of a great altar: wood, embers, flames and smoke.</summary>
    public static void AltarFire(this RoomBuilder b, Vector3 at, float half, float size)
    {
        b.Box(Ember, at.X - half, at.Y, at.Z - half, at.X + half, at.Y + 0.05f, at.Z + half, "b", false);
        for (var i = 0; i < 5; i++)
        {
            var z = at.Z - half * 0.8f + i * half * 0.4f;
            b.Rod(new Look(Stuff.Planks, Rgb(0x6B4A32)), size * 0.10f, 6, V(at.X - half * 0.95f, at.Y + size * 0.13f, z), V(at.X + half * 0.95f, at.Y + size * 0.13f, z));
            b.Rod(new Look(Stuff.Planks, Rgb(0x5A3C28)), size * 0.10f, 6, V(at.X - half * 0.8f + i * half * 0.4f, at.Y + size * 0.30f, at.Z - half * 0.95f), V(at.X - half * 0.8f + i * half * 0.4f, at.Y + size * 0.30f, at.Z + half * 0.95f));
        }
        var n = 0;
        foreach (var (x, z, s) in new[] { (0f, 0f, 1.25f), (-0.5f, 0.3f, 0.9f), (0.5f, -0.25f, 1f), (0.2f, 0.55f, 0.8f), (-0.3f, -0.5f, 0.85f), (0.6f, 0.4f, 0.7f) })
            b.Puffs.Add(new Puff(PuffKind.Flame, at + V(x * half, size * (0.35f + s * 0.45f), z * half), size * s, Vector3.One, 1, n++ * 0.61f));
        b.Puffs.Add(new Puff(PuffKind.Glow, at + V(0, size * 0.7f, 0), size * 5, Rgb(0xFF9A4A), 0.28f, 0));
        b.Smoke(at + V(0, size * 1.2f, 0), size * 1.7f, size * 9, 9, 0.34f, 0xB9B2AB);
        b.Lamps.Add(new Lamp(at + V(0, size * 1.1f, 0), Fire * 1.1f, 9));
    }
}
