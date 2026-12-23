using System.Numerics;
using static BibleStudy.Core.Rooms.RoomBuilder;
using static BibleStudy.Core.Rooms.RoomParts;

namespace BibleStudy.Core.Rooms;

static partial class RoomPlans
{
    // ---- the temple in the days of Jesus (Gospels, Acts; Josephus and the Mishnah for the measures) --------------------------

    static (Sky, (Vector3, float, float), float) Herod(RoomBuilder b)
    {
        Land(b, new Look(Stuff.Rock, Rgb(0xE6DAC4)), -80, -80, 150, 80, 420);
        var pale = Marble with { Tint = Rgb(0xFFFAF0), Cell = 2 }; var stone = Stone with { Tint = Rgb(0xFFF6E6), Cell = 1.5f };
        b.Shape(); b.Flat(new Look(Stuff.Paving, Rgb(0xFFF4E2), Cell: 1.5f), V(-76, 0.02f, -70), V(-76, 0.02f, 70), V(140, 0.02f, 70), V(140, 0.02f, -70));
        b.Box(stone, -77, 0, -71, 141, 7, -70); b.Box(stone, -77, 0, -70, -76, 7, 70); b.Box(stone, 140, 0, -70, 141, 9, 70);
        b.Block(-77, 69, 141, 71, 0, 9);
        // Solomon's porch: two rows of columns along the east side
        b.Thing("porch", () =>
        {
            for (var i = 0; i < 18; i++) foreach (var x in new[] { 126f, 133f }) b.Column(pale, V(x, 0, -66 + i * 7.6f), 0.75f, 8.4f);
            b.Box(pale, 125, 8.4f, -70, 140, 9.4f, 70, "", false);
            b.Box(new Look(Stuff.Cedar, Rgb(0xFFE0B8), Cell: 2), 125.1f, 8.3f, -69.9f, 139.9f, 8.42f, 69.9f, "t", false);
            b.Roof(() => { b.Shape(); var tile = new Look(Stuff.Planks, Rgb(0xD98E62), Cell: 2); b.Flat(tile, V(124.4f, 9.4f, -70.5f), V(124.4f, 9.4f, 70.5f), V(132.5f, 12, 70.5f), V(132.5f, 12, -70.5f)); b.Flat(tile, V(132.5f, 12, -70.5f), V(132.5f, 12, 70.5f), V(141, 9.4f, 70.5f), V(141, 9.4f, -70.5f)); b.Flat(pale, V(124.4f, 9.4f, 70.5f), V(141, 9.4f, 70.5f), V(132.5f, 12, 70.5f)); b.Flat(pale, V(141, 9.4f, -70.5f), V(124.4f, 9.4f, -70.5f), V(132.5f, 12, -70.5f)); });
        });
        // the royal porch along the south
        for (var i = 0; i < 26; i++) foreach (var z in new[] { 58f, 65f }) b.Column(pale, V(-72 + i * 7.6f, 0, z), 0.8f, 9.4f, 10);
        b.Box(pale, -76, 9.4f, 56.5f, 122, 10.6f, 70, "", false); b.Box(pale, -76, 10.6f, 59.5f, 122, 15, 67, "b", false);
        b.Thing("traders", () =>
        {
            foreach (var (x, z) in new[] { (104f, 47f), (99f, 50.5f), (94f, 46.5f) })
            {
                b.Table(V(x, 0, z), Wood, false, 1.8f, 0.8f, 0.8f);
                for (var i = 0; i < 9; i++) b.Turned(i % 3 == 0 ? Gold : Silver, V(x - 0.7f + i * 0.17f, 0.8f, z + (i % 2) * 0.22f - 0.1f), 8, false, (0.055f, 0), (0.055f, 0.03f + i % 4 * 0.03f), (0, 0.031f + i % 4 * 0.03f));
                b.Person(V(x + 0.2f, 0, z + 1.1f), 0, new Look(Stuff.Linen, Rgb(0x9A6A46)), new Look(Stuff.Linen, Rgb(0xC9A878)), new Look(Stuff.Linen, Rgb(0xE9DFC9)));
            }
            for (var i = 0; i < 5; i++) b.Animal(Sheep, V(88 + i * 1.5f, 0, 50 + i % 2 * 1.4f), 40 + i * 63);
            foreach (var (x, y) in new[] { (100.8f, 0f), (102f, 0f), (101.4f, 0.55f) }) { b.Box(new Look(Stuff.Woven, Rgb(0xC8A878)) with { Stuff = Stuff.Straw }, x - 0.5f, y, 52.6f, x + 0.5f, y + 0.5f, 53.3f, "", false); b.Ball(new Look(Stuff.Plain, Rgb(0xF4F1EC)), V(x, y + 0.6f, 52.9f), V(0.09f, 0.08f, 0.15f), 8); }
            b.Block(100, 52.4f, 102.8f, 53.5f, 0, 1.2f);
        });
        // the low fence no stranger might pass
        b.Thing("fence", () =>
        {
            void Rail(float x0, float z0, float x1, float z1)
            {
                var a = V(x0, 0, z0); var c = V(x1, 0, z1); var n = (int)((c - a).Length() / 3);
                b.Box(pale, Math.Min(x0, x1) - 0.12f, 1.2f, Math.Min(z0, z1) - 0.12f, Math.Max(x0, x1) + 0.12f, 1.4f, Math.Max(z0, z1) + 0.12f, "", false); b.Box(pale, Math.Min(x0, x1) - 0.12f, 0, Math.Min(z0, z1) - 0.12f, Math.Max(x0, x1) + 0.12f, 0.2f, Math.Max(z0, z1) + 0.12f);
                for (var i = 0; i <= n; i++) { var p = Vector3.Lerp(a, c, (float)i / n); b.Box(pale, p.X - 0.2f, 0, p.Z - 0.2f, p.X + 0.2f, 1.5f, p.Z + 0.2f, "b", false); }
                b.Block(Math.Min(x0, x1) - 0.12f, Math.Min(z0, z1) - 0.12f, Math.Max(x0, x1) + 0.12f, Math.Max(z0, z1) + 0.12f, 0, 1.4f);
            }
            Rail(98, -43, 98, -3); Rail(98, 3, 98, 43); Rail(-73.5f, -43, 98, -43); Rail(-73.5f, 43, 98, 43); Rail(-73.5f, -43, -73.5f, 43);
            foreach (var z in new[] { -4.4f, 4.4f }) { b.Box(pale, 97.6f, 0, z - 0.7f, 98.4f, 2.3f, z + 0.7f); b.Shape(); b.Panel(new Look(Stuff.Bricks, Rgb(0xC9A080)), V(98.42f, 2.0f, z + 0.5f), V(98.42f, 0.7f, z + 0.5f), V(98.42f, 0.7f, z - 0.5f), V(98.42f, 2.0f, z - 0.5f), 0.5f, 1.6f); }
        });
        // the court of the women: 135 cubits square, three steps... up to the inner court fifteen
        const float wy = 1.5f, iy = 5.25f, hy = 8.25f;
        const float g = 24, ge = 91.5f, wz = 33.75f;     // x of the gate of Nicanor and of the outer gate
        b.Box(stone, g, 0, -wz, ge, wy, wz, "b", false); b.Floor(g, -wz, ge, wz, wy);
        b.Shape(); b.Flat(new Look(Stuff.Paving, Vector3.One, Cell: 1.5f), V(g, wy + 0.01f, -wz), V(g, wy + 0.01f, wz), V(ge, wy + 0.01f, wz), V(ge, wy + 0.01f, -wz));
        b.Steps(pale, ge, -6, ge + 3, 6, 0, wy, 6, falling: true);
        void Wall(float x0, float z0, float x1, float z1, float h) { b.Box(stone, x0, 0, z0, x1, h, z1); b.Box(pale, x0 - 0.15f, h, z0 - 0.15f, x1 + 0.15f, h + 0.6f, z1 + 0.15f, "b", false); }
        Wall(ge - 1.5f, -wz, ge, -3.2f, 12); Wall(ge - 1.5f, 3.2f, ge, wz, 12); Wall(g, -wz - 1.5f, ge, -wz, 12); Wall(g, wz, ge, wz + 1.5f, 12);
        b.Thing("beautiful", () =>
        {
            foreach (var z in new[] { -1, 1 }) { b.Box(pale, ge - 1.9f, wy, z * 3.2f, ge + 0.4f, 13.6f, z * 5.2f); b.Column(pale, V(ge + 0.9f, 0.02f, z * 4.2f) + V(0, 1.2f, 0), 0.5f, 9, 10, Gold); b.Box(Gold with { Stuff = Stuff.Carved }, ge - 4.4f, wy + 0.03f, z * 3.2f, ge - 1.6f, wy + 9.2f, z * 3.35f, "", false); }
            b.Box(pale, ge - 1.9f, wy + 9.4f, -3.2f, ge + 0.4f, 13.6f, 3.2f, ""); b.Box(Gold with { Stuff = Stuff.Carved }, ge + 0.4f, wy + 9.4f, -3.2f, ge + 0.45f, 12.8f, 3.2f, "", false);
            b.Person(V(ge + 2.1f, 0.45f, 5.0f), 60, new Look(Stuff.Linen, Rgb(0x8C6E52)), new Look(Stuff.Linen, Rgb(0xA98C68)), new Look(Stuff.Linen, Rgb(0xBFAE92)), 1.25f);
        });
        foreach (var x in new[] { g + 0.02f, ge - 21.5f }) foreach (var z in new[] { -wz, wz - 14 }) { Wall(x + (x < 50 ? 0 : 0), z, x + 20, z + 14, 9); }
        b.Thing("treasury", () =>
        {
            // thirteen chests with funnels like trumpets; columns along the walls
            for (var i = 0; i < 7; i++) b.Column(pale, V(47.4f + i * 3.5f, wy, -29.5f), 0.45f, 6.5f, 10);
            b.Box(pale, 46.4f, wy + 6.5f, -wz, 69.8f, wy + 7.3f, -28.8f, "", false);
            for (var i = 0; i < 7; i++) { var x = 49.1f + i * 3.5f; b.Box(Wood, x - 0.4f, wy, -32.2f, x + 0.4f, wy + 0.9f, -31.5f); b.Turned(Bronze, V(x, wy + 0.9f, -31.85f), 12, false, (0.10f, 0), (0.08f, 0.15f), (0.30f, 0.42f), (0.25f, 0.40f)); }
            b.Person(V(59.6f, wy, -30.75f), 0, new Look(Stuff.Linen, Rgb(0x4A4650)), new Look(Stuff.Linen, Rgb(0x4A4650)), new Look(Stuff.Linen, Rgb(0x6A6470)), 1.55f);
            b.Person(V(63.6f, wy, -30.4f), 335, new Look(Stuff.Woven, Rgb(0xFFFFFF)), new Look(Stuff.Linen, Rgb(0x8A2F3A)), new Look(Stuff.Linen, Rgb(0xF0E6D2)));
        });
        b.Thing("lights", () =>
        {
            // the great lampstands of the feast of booths
            foreach (var z in new[] { -13f, 13f })
            {
                b.Turned(Gold, V(66, wy, z), 12, true, (1.3f, 0), (1.2f, 0.4f), (0.35f, 0.9f), (0.22f, 1.4f), (0.16f, 11));
                foreach (var a in new[] { 0, 90, 180, 270 }) { var (s, c) = MathF.SinCos(a * MathF.PI / 180); b.Rod(Gold, 0.09f, 6, V(66, wy + 10, z), V(66 + c * 1.1f, wy + 10.4f, z + s * 1.1f), V(66 + c * 1.5f, wy + 11.6f, z + s * 1.5f)); b.Turned(Gold, V(66 + c * 1.5f, wy + 11.6f, z + s * 1.5f), 10, false, (0.1f, 0), (0.55f, 0.35f), (0.6f, 0.5f), (0, 0.45f)); b.Flame(V(66 + c * 1.5f, wy + 12.8f, z + s * 1.5f), 0.9f, a * 0.013f + z); }
            }
        });
        // fifteen round steps up to the gate of Nicanor
        b.Thing("nicanor", () =>
        {
            for (var i = 0; i < 15; i++)
            {
                var r = 12.2f - i * 0.55f; var y = wy + (i + 1) * 0.25f; b.Shape(); const int n = 18;
                Vector3 P(int k, float h) { var (s, c) = MathF.SinCos(-MathF.PI / 2 + k * MathF.PI / n); return V(g + c * r, h, s * r); }
                for (var k = 0; k < n; k++) b.Flat(pale, P(k + 1, y), P(k + 1, y - 0.25f), P(k, y - 0.25f), P(k, y));
                b.Flat(pale, [V(g, y, 0), .. Enumerable.Range(0, n + 1).Select(k => P(n - k, y))]);
                for (var k = -6; k <= 6; k++) { var half = r * MathF.Cos(k * MathF.PI / 14); b.Floor(g, k * r / 7 - r / 14, g + half, k * r / 7 + r / 14, y); }
            }
            foreach (var z in new[] { -1, 1 }) { b.Box(stone, g - 2, iy, z * 3.4f, g, 17, z * 7.5f); b.Box(pale, g - 2.1f, 17, z * 3.4f, g + 0.1f, 17.6f, z * 7.6f, "", false); Wall(g - 1.5f, z * 7.5f, g, z * wz, 14); b.Box(Bronze with { Stuff = Stuff.Carved }, g - 4.6f, iy + 0.03f, z * 3.4f, g - 1.8f, iy + 8.4f, z * 3.56f, "", false); }
            b.Box(stone, g - 2, iy + 8.6f, -3.4f, g, 17, 3.4f, ""); b.Box(Bronze with { Stuff = Stuff.Carved }, g, iy + 8.6f, -3.4f, g + 0.05f, 15.8f, 3.4f, "", false);
        });
        // the inner court with altar and house: 187 by 135 cubits (Middot 5:1)
        b.Box(stone, -69.5f, 0, -wz, g, iy, wz, "b", false); b.Floor(-69.5f, -wz, g, wz, iy);
        b.Shape(); b.Flat(new Look(Stuff.Marble, Rgb(0xF4ECDD), Cell: 1.5f), V(-69.5f, iy + 0.01f, -wz), V(-69.5f, iy + 0.01f, wz), V(g, iy + 0.01f, wz), V(g, iy + 0.01f, -wz));
        Wall(-71, -wz - 1.5f, g, -wz, 14); Wall(-71, wz, g, wz + 1.5f, 14); Wall(-71, -wz, -69.5f, wz, 14);
        b.Thing("altar", () =>
        {
            var rough = new Look(Stuff.Rock, Rgb(0xFFF8EC), Cell: 1);
            b.Box(rough, -4, iy, -8, 12, iy + 0.5f, 8); b.Box(rough, -3.5f, iy + 0.5f, -7.5f, 11.5f, iy + 3, 7.5f); b.Box(rough, -3, iy + 3, -7, 11, iy + 5, 7);
            b.Shape(); b.Panel(new Look(Stuff.Plain, Rgb(0xA8323A)), V(-3.52f, iy + 2.2f, 7.52f), V(-3.52f, iy + 2.0f, 7.52f), V(11.52f, iy + 2.0f, 7.52f), V(11.52f, iy + 2.2f, 7.52f)); b.Panel(new Look(Stuff.Plain, Rgb(0xA8323A)), V(11.52f, iy + 2.2f, 7.52f), V(11.52f, iy + 2.0f, 7.52f), V(11.52f, iy + 2.0f, -7.52f), V(11.52f, iy + 2.2f, -7.52f));
            foreach (var x in new[] { -2.5f, 10.5f }) foreach (var z in new[] { -6.5f, 6.5f }) b.Box(rough, x - 0.5f, iy + 5, z - 0.5f, x + 0.5f, iy + 5.6f, z + 0.5f, "b", false);
            b.Shape(); // the ramp on the south side
            b.Flat(rough, V(0, iy + 5, 7), V(0, iy, 23), V(8, iy, 23), V(8, iy + 5, 7)); b.Flat(rough, V(8, iy + 5, 7), V(8, iy, 23), V(8, iy, 7)); b.Flat(rough, V(0, iy, 7), V(0, iy, 23), V(0, iy + 5, 7));
            b.Block(0, 7, 8, 21, iy, iy + 5);
            b.AltarFire(V(4, iy + 5, 0), 2.6f, 1.8f);
            b.Person(V(14.6f, iy, 5), 285, Linen, Linen, Linen); b.Person(V(9.6f, iy, 15), 280, Linen, Linen, Linen);
        });
        // the house: the front a hundred cubits high and wide
        const float fx = -8;
        b.Steps(pale, fx - 6, -10, fx, 10, iy, hy, 12, falling: true);
        b.Thing("front", () =>
        {
            var c = pale with { Cell = 2.5f };
            foreach (var z in new[] { -1, 1 }) { b.Box(c, fx - 11, iy, z * 5, fx - 6, hy + 46, z * 25); foreach (var k in new[] { 6.6f, 23.4f }) b.Box(pale, fx - 6, hy, z * (k - 0.9f), fx - 5.5f, hy + 40, z * (k + 0.9f), "b", false); }
            b.Box(c, fx - 11, hy + 20, -5, fx - 6, hy + 46, 5, "");
            b.Box(Gold, fx - 11.3f, hy + 46, -25.3f, fx - 5.4f, hy + 47, 25.3f, "", false); b.Box(Gold, fx - 6, hy + 40, -25.1f, fx - 5.4f, hy + 40.8f, 25.1f, "", false); b.Box(Gold, fx - 6, hy + 20, -5.6f, fx - 5.7f, hy + 20.8f, 5.6f, "", false);
            for (var i = -12; i <= 12; i++) b.Turned(Gold, V(fx - 8.5f, hy + 47, i * 2), 4, false, (0.35f, 0), (0, 1.4f));
            // inside the porch: the golden vine over the door
            b.Box(GoldWall, fx - 17.02f, hy, -12, fx - 17, hy + 24, -5, "", false); b.Box(GoldWall, fx - 17.02f, hy, 5, fx - 17, hy + 24, 12, "", false);
            for (var k = 0; k < 3; k++) { var pts = Enumerable.Range(0, 15).Select(i => V(fx - 16.7f, hy + 12.6f + k * 1.3f + MathF.Sin(i * 0.9f + k) * 0.55f, -5 + i * 0.714f)).ToArray(); b.Rod(Gold, 0.09f, 6, pts); foreach (var p in pts.Where((_, i) => i % 2 == k % 2)) for (var j = 0; j < 4; j++) b.Ball(Gold, p + V(0.1f, -0.25f - j * 0.17f, (j % 2 - 0.5f) * 0.2f), V(0.13f, 0.13f, 0.13f), 6); }
        });
        // hall 40 x 20 x 40 cubits, then the empty room behind the curtain
        const float x1 = fx - 17, cur = x1 - 20, x2 = cur - 10, hh = 20;
        b.Box(stone, x2 - 2, iy, -25 + 7, fx - 11, hy, 18, "b", false); b.Floor(x2, -18, fx - 6, 18, hy);
        foreach (var z in new[] { -1, 1 }) { b.Box(pale with { Cell = 2.5f }, x2 - 2, hy, z * 5, x1, hy + 40, z * 17.5f); b.Box(pale with { Cell = 2.5f }, x1, hy, z * 14, fx - 11, hy + 40, z * 17.5f); b.Box(stone, x1, hy, z * 2.8f, x1 + 1.2f - 1.2f + 0.01f, hy + hh, z * 5, "", true); }
        b.Box(pale, x2 - 2, hy, -5, x2, hy + 40, 5); b.Roof(() => { b.Box(pale, x2 - 2, hy + 40, -17.5f, fx - 11, hy + 41, 17.5f, "", false); b.Box(Cedar with { Cell = 2 }, x2, hy + hh, -5, x1, hy + hh + 0.3f, 5, "", false); });
        b.Box(pale, x1 - 0.02f, hy + 10, -5, x1, hy + 40, 5, "", false);
        b.Thing("hall", () =>
        {
            var gold = GoldWall with { Cell = 1.2f };
            b.Shape(); b.Panel(new Look(Stuff.Inlay, Rgb(0xF6E7CC), 0.2f), V(cur, hy + 0.012f, -5), V(cur, hy + 0.012f, 5), V(fx - 6, hy + 0.012f, 5), V(fx - 6, hy + 0.012f, -5), 8, 3);
            Lining(b, gold, V(x1, hy, 4.98f), V(cur, hy, 4.98f), hh); Lining(b, gold, V(cur, hy, -4.98f), V(x1, hy, -4.98f), hh);
            foreach (var z in new[] { -1, 1 }) b.Box(gold, x1 - 2.6f, hy + 0.03f, z * 2.8f, x1 - 0.05f, hy + 10, z * 2.95f, "", false);
            b.Lampstand(V(x1 - 10, hy, 3.2f), 1.75f, 0, 1.9f, 14); b.Table(V(x1 - 10, hy, -3.2f), Gold, l: 1.1f, w: 0.6f, h: 0.75f);
        });
        b.Thing("incense", () => { b.Incense(V(x1 - 14.5f, hy, 0), 0.6f, 1.1f); b.Person(V(x1 - 12.7f, hy, -0.9f), 300, Linen, Linen, Linen); });
        b.Lamps.Add(new Lamp(V(x1 - 5, hy + 8, 0), V(1.3f, 1.1f, 0.8f), 16)); b.Lamps.Add(new Lamp(V(x1 - 15, hy + 6, 0), V(1.0f, 0.82f, 0.55f), 14)); b.Lamps.Add(new Lamp(V(fx - 13, hy + 14, 0), V(1.3f, 1.15f, 0.9f), 20));
        b.Thing("curtain", () =>
        {
            foreach (var i in new[] { -1, 0 }) b.Cloth(new Look(Stuff.Veil, Vector3.One, Cell: 0.6f), V(cur, 0, i * 5 + (i < 0 ? 0 : 1.7f)), V(cur, 0, i * 5 + 5 - (i < 0 ? 1.7f : 0)), hy + 0.03f, hy + hh, 0.55f, 0.08f, 1, 5);
            foreach (var z in new[] { -1, 1 }) b.Cloth(new Look(Stuff.Woven, Vector3.One), V(cur, 0, z * 1.7f), V(cur, 0, z * 1.05f), hy + 0.03f, hy + hh, 0.2f, 0.14f);
            foreach (var z in new[] { -1, 1 }) b.Block(cur - 0.1f, z * 1.1f, cur + 0.1f, z * 5, hy, hy + hh);
        });
        b.Thing("empty", () =>
        {
            var gold = GoldWall with { Cell = 1.2f };
            b.Shape(); b.Panel(new Look(Stuff.Inlay, Rgb(0xF6E7CC), 0.2f), V(x2, hy + 0.012f, -5), V(x2, hy + 0.012f, 5), V(cur, hy + 0.012f, 5), V(cur, hy + 0.012f, -5), 3, 3);
            Lining(b, gold, V(cur, hy, 4.98f), V(x2, hy, 4.98f), hh); Lining(b, gold, V(x2, hy, -4.98f), V(cur, hy, -4.98f), hh); Lining(b, gold, V(x2 + 0.02f, hy, 5), V(x2 + 0.02f, hy, -5), hh);
            b.Box(Stone, x2 + 4.4f, hy, -0.75f, x2 + 5.6f, hy + 0.08f, 0.75f, "b", false);
        });
        b.Lamps.Add(new Lamp(V(cur - 3, hy + 6, 0), V(0.8f, 0.68f, 0.5f), 12));

        b.See("porch", V(129.5f, 0, 12), V(127, 3.2f, -30), V(129.5f, 7, -3));
        b.See("traders", V(97.4f, 0, 45.6f), V(99.8f, 0.9f, 50.6f), V(99, 3.2f, 49), V(120, 0, 36));
        b.See("fence", V(103.5f, 0, 6.8f), V(97.4f, 1.6f, 3.6f), V(98, 3.1f, 4.4f), V(108, 0, 30));
        b.See("beautiful", V(99.4f, 0, 1.2f), V(91, 5.4f, 0), V(ge, 11.6f, 0), V(100, 0, 0));
        b.See("lights", V(82, wy, 0), V(60, 8.5f, -7), V(66, 15.6f, -13), V(94, 0, 0), V(88, wy, 0));
        b.See("treasury", V(60.0f, wy, -26.3f), V(59.3f, 2.5f, -31.5f), V(58, 5.4f, -31), V(74, wy, -6));
        b.See("nicanor", V(43.5f, wy, 2), V(22, 7.6f, 0), V(g, 16.4f, 0), V(52, wy, -8));
        b.See("altar", V(20.6f, iy, 21), V(2, 9.6f, 1), V(4, 14, 0), V(37.5f, wy, 0), V(23, iy, 0), V(20, iy, 6));
        b.See("front", V(12, iy, -23), V(-14, 24, 0), V(fx - 6, 32, 0), V(18, iy, 4), V(17.5f, iy, -6), V(15, iy, -14));
        b.See("hall", V(x1 + 2.2f, hy, 0.3f), V(x1 - 10, 11.6f, -0.2f), V(x1, hy + 11, 0), V(2, iy, -12), V(-6.5f, iy, -9), V(-7.4f, iy, 0), V(-15, hy, 0));
        b.See("incense", V(x1 - 10.6f, hy, 0.8f), V(x1 - 14.3f, hy + 1.2f, -0.4f), V(x1 - 14.5f, hy + 2.3f, 0), V(x1 - 3, hy, 0));
        b.See("curtain", V(x1 - 13.2f, hy, 1.9f), V(cur, hy + 4.6f, -0.6f), V(cur, hy + 7, 0));
        b.See("empty", V(cur - 1.4f, hy, 0.3f), V(x2 + 3, hy + 1.3f, 0), V(x2 + 5, hy + 1.6f, 0), V(cur + 2, hy, 1.2f), V(cur + 0.8f, hy, 0));
        return (Day with { Sun = Vector3.Normalize(V(0.70f, 0.66f, 0.36f)), Hills = Rgb(0x9FA37E), HillHeight = 0.06f }, (V(112, 82, 88), 306, -33), 6f);
    }

    // ---- the temple Ezekiel saw (Ezekiel 40-47) ------------------------------------------------------------------------------

    static (Sky, (Vector3, float, float), float) Ezekiel(RoomBuilder b)
    {
        const float c = 0.525f;   // a cubit and a handbreadth (40:5)
        Land(b, new Look(Stuff.Grass, Rgb(0xE9E6C8)), -140, -136, 145, 136, 460);
        var stone = Stone with { Tint = Rgb(0xFFF3DD), Cell = 1.5f }; var pale = Marble with { Tint = Rgb(0xFFFAF0), Cell = 2 };
        var palm = new Look(Stuff.Carved, Rgb(0xEBD9BC), Cell: 1.2f);
        const float R = 250 * c, oy = 7 * 0.25f, iy = oy + 8 * 0.25f, hy = iy + 10 * 0.25f, I = 50 * c, G = 50 * c;
        // the outer court lies seven steps up, the inner eight more, the house ten more
        var paving = new Look(Stuff.Paving, Rgb(0xFFF6E8), Cell: 3);
        void Ground(float x0, float z0, float x1, float z1, float y) { b.Shape(); b.Flat(paving, V(x0, y, z0), V(x0, y, z1), V(x1, y, z1), V(x1, y, z0)); }
        Ground(-R, -R, R, -I - G, oy); Ground(-R, I + G, R, R, oy); Ground(I + G, -I - G, R, I + G, oy); Ground(-R, -I - G, -I - 104 * c, I + G, oy);
        foreach (var (x, z) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) }) Ground(x > 0 ? I : -I - 104 * c, z > 0 ? I : -I - G, x > 0 ? I + G : -I, z > 0 ? I + G : -I, oy);
        Ground(I, -I, I + G, -6.6f, oy); Ground(I, 6.6f, I + G, I, oy); Ground(-I, I, -6.6f, I + G, oy); Ground(6.6f, I, I, I + G, oy); Ground(-I, -I - G, -6.6f, -I, oy); Ground(6.6f, -I - G, I, -I, oy);
        b.Floor(-R, -R, R, R, oy); b.Box(paving, -I - 104 * c, oy, -I, I, iy, I, "b", false); b.Floor(-I - 104 * c, -I, I, I, iy);
        b.Thing("wall", () =>
        {
            foreach (var z in new[] { -1, 1 }) foreach (var (x0, x1) in new[] { (-R, -6.6f), (6.6f, R) }) b.Box(stone, x0, 0, z * R, x1, oy + 3.15f, z * (R - 3.15f));
            b.Box(stone, -R, 0, -R + 3.15f, -R + 3.15f, oy + 3.15f, R - 3.15f); foreach (var z in new[] { -1, 1 }) b.Box(stone, R - 3.15f, 0, z * 6.6f, R, oy + 3.15f, z * (R - 3.15f));
        });
        // thirty chambers along the wall (40:17)
        for (var i = 0; i < 10; i++)
        {
            var k = 14 + i % 5 * 21.5f; var s = i < 5 ? 1 : -1;
            b.Box(stone, s * k, oy, R - 3.15f, s * (k + 13), oy + 4.2f, R - 9.5f); b.Box(stone, s * k, oy, -R + 3.15f, s * (k + 13), oy + 4.2f, -R + 9.5f); b.Box(stone, R - 3.15f, oy, s * k, R - 9.5f, oy + 4.2f, s * (k + 13));
            foreach (var z in new[] { -1, 1 }) for (var j = 0; j < 3; j++) b.Box(new Look(Stuff.Plain, Rgb(0x4A3A2C)), s * (k + 2 + j * 4), oy, z * (R - 9.5f), s * (k + 3.2f + j * 4), oy + 2.3f, z * (R - 9.53f), "b", false);
            for (var j = 0; j < 3; j++) b.Box(new Look(Stuff.Plain, Rgb(0x4A3A2C)), R - 9.53f, oy, s * (k + 2 + j * 4), R - 9.5f, oy + 2.3f, s * (k + 3.2f + j * 4), "b", false);
        }
        // a gate: 50 by 25 cubits, three guardrooms on each side, a porch, palm trees on the pillars (40:6-16)
        void Gate(Vector3 at, float yaw, float y, float below, int steps, bool porchOut, bool rich)
        {
            // built along +x (outwards), then turned: only quarter turns, so the walls can be told to the walker
            var (s, co) = (yaw == 90 ? 0 : yaw == 180 ? 1 : yaw == 0 ? -1 : 0, yaw == 90 ? 1 : 0);
            Vector3 T(float x, float h, float z) => V(at.X + x * co - z * s, h, at.Z + x * s + z * co);
            void B(Look l, float x0, float y0, float z0, float x1, float y1, float z1, string open = "b", bool solid = true) { var p = T(x0, y0, z0); var q = T(x1, y1, z1); b.Box(l, p.X, p.Y, p.Z, q.X, q.Y, q.Z, open == "b" || open == "" ? open : "", solid); }
            const float len = 26.25f, h = 9.5f;
            var p0 = T(0, y, -6.56f); var p1 = T(len, y, 6.56f); b.Shape(); var (x0, z0, x1, z1) = (Math.Min(p0.X, p1.X), Math.Min(p0.Z, p1.Z), Math.Max(p0.X, p1.X), Math.Max(p0.Z, p1.Z));
            b.Box(paving, x0, 0, z0, x1, y + 0.01f, z1, "b", false); b.Floor(x0, z0, x1, z1, y);
            foreach (var z in new[] { -1, 1 })
            {
                B(stone, 0, y, z * 5.6f, len, y + h, z * 6.56f);
                for (var i = 0; i < 4; i++) { var x = 1.2f + i * 5.6f; B(stone, x, y, z * 2.6f, x + 2.6f, y + h, z * 5.6f); B(palm, x + 0.17f, y + 0.6f, z * 2.6f, x + 2.43f, y + 5.1f, z * 2.585f, "b", false); }
                B(stone, 21.8f, y, z * 2.6f, 23.0f, y + h, z * 5.6f); B(stone, 24.6f, y, z * 3.6f, len, y + h + 3, z * 6.56f); B(palm, len, y + 0.6f, z * 3.9f, len + 0.015f, y + 5.1f, z * 6.15f, "b", false); B(palm, len, y + 5.2f, z * 3.9f, len + 0.015f, y + 9.7f, z * 6.15f, "b", false);
                for (var i = 0; i < 3; i++) { B(stone, 3.8f + i * 5.6f, y, z * 2.75f, 6.8f + i * 5.6f, y + 0.5f, z * 2.95f); B(new Look(Stuff.Glow, Rgb(0xFFF2D6), Glow: 1), 5.0f + i * 5.6f, y + 3, z * 5.58f, 5.5f + i * 5.6f, y + 5.4f, z * 5.6f, "b", false); }
            }
            B(stone, 24.6f, y + 7, -3.6f, len, y + h + 3, 3.6f, ""); B(stone, 1.2f, y + 7, -2.6f, 3.8f, y + h, 2.6f, "");
            b.Roof(() => { B(Cedar with { Cell = 2 }, 0, y + h, -6.56f, 24.6f, y + h + 0.5f, 6.56f, "", false); B(pale, 24.4f, y + h + 3, -6.8f, len + 0.2f, y + h + 3.6f, 6.8f, "", false); });
            // the steps before it
            var depth = steps * 0.42f; var a = T(porchOut ? len : len, below, -4.2f); var e = T(len + depth, y, 4.2f); var alongZ = co == 0;
            b.Steps(pale, Math.Min(a.X, e.X), Math.Min(a.Z, e.Z), Math.Max(a.X, e.X), Math.Max(a.Z, e.Z), below, y, steps, alongZ, alongZ ? e.Z > a.Z : e.X > a.X);
        }
        b.Thing("gate", () => Gate(V(R - G, 0, 0), 90, oy, 0, 7, true, true));
        Gate(V(0, 0, -R + G), 0, oy, 0, 7, true, false); Gate(V(0, 0, R - G), 180, oy, 0, 7, true, false);
        b.Thing("innergate", () => Gate(V(I, 0, 0), 90, iy, oy, 8, true, true));
        Gate(V(0, 0, -I), 0, iy, oy, 8, true, false); Gate(V(0, 0, I), 180, iy, oy, 8, true, false);
        foreach (var z in new[] { -1, 1 }) { b.Block(I - 0.2f, z * 6.5f, I + 0.6f, z * I, 0, 9); b.Block(-I - 104 * c, z * (I - 0.2f), -6.5f, z * (I + 0.6f), 0, 9); b.Block(6.5f, z * (I - 0.2f), I, z * (I + 0.6f), 0, 9);
            b.Box(pale, I - 0.5f, iy, z * 6.6f, I, iy + 0.9f, z * I, "b", false); b.Box(pale, -I, iy, z * (I - 0.5f), -6.6f, iy + 0.9f, z * I, "b", false); b.Box(pale, 6.6f, iy, z * (I - 0.5f), I, iy + 0.9f, z * I, "b", false); }
        b.Thing("altar", () =>
        {
            // ledges one above the other, a hearth with four horns, steps to the east (43:13-17)
            float[] half = [9 * c, 8 * c, 7 * c, 6 * c]; float[] top = [0.52f, 1.57f, 3.67f, 5.77f]; var rock = new Look(Stuff.Ashlar, Rgb(0xEADBC2), Cell: 1);
            for (var i = 0; i < 4; i++) b.Box(rock, -half[i], iy + (i == 0 ? 0 : top[i - 1]), -half[i], half[i], iy + top[i], half[i]);
            b.At(V(0, 0, 0), 0, () => b.Horns(rock, 6 * c, iy + 5.77f, 0.75f));
            for (var i = 0; i < 12; i++) b.Box(rock, half[3] + (11 - i) * 0.42f, iy, -1.3f, half[3] + (12 - i) * 0.42f, iy + (i + 1) * 0.44f, 1.3f, "b", false);
            b.Block(half[3], -1.3f, half[3] + 5, 1.3f, iy, iy + 5);
            b.AltarFire(V(0, iy + 5.77f, 0), 2.0f, 1.4f);
        });
        // the house (41)
        const float fx = -I - 2.6f, in0 = fx - 11 * c - 3.15f, in1 = in0 - 40 * c, in2 = in1 - 1.05f, in3 = in2 - 20 * c, hh = 14, hz = 10 * c;
        b.Box(paving, in3 - 6, iy, -18, fx, hy, 18, "b", false); b.Floor(in3 - 6, -18, fx, 18, hy); b.Steps(pale, fx, -7, fx + 4.2f, 7, iy, hy, 10, falling: true);
        b.Thing("house", () =>
        {
            foreach (var z in new[] { -1, 1 })
            {
                b.Box(stone, in3 - 3.15f, hy, z * hz, in0 + 3.15f, hy + hh + 1, z * (hz + 3.15f)); b.Box(stone, in0, hy, z * 2.6f, in0 + 3.15f, hy + hh, z * hz); b.Box(stone, in0 + 3.15f, hy, z * 5.25f, fx - 0.2f, hy + hh + 1, z * 8.4f); b.Box(stone, fx - 2.8f, hy, z * 3.7f, fx - 0.2f, hy + hh + 1, z * 5.25f);
                b.Column(pale, V(fx + 0.4f, iy + 2.2f, z * 5.4f), 0.55f, 11.2f, 12, Bronze);
                for (var k = 0; k < 3; k++) b.Box(stone with { Tint = Rgb(0xF6E6CC) }, in3 - 5.4f, hy + k * 2.7f, z * (hz + 3.15f), in0 + 1, hy + (k + 1) * 2.7f, z * (hz + 5.6f + k * 0.4f), k == 2 ? "" : "t");
                b.Box(palm, fx - 0.2f, hy + 0.6f, z * 5.9f, fx - 0.185f, hy + 5.1f, z * 8.15f, "b", false); b.Box(palm, fx - 0.2f, hy + 5.1f, z * 5.9f, fx - 0.185f, hy + 9.6f, z * 8.15f, "b", false);
            }
            b.Box(stone, in3 - 3.15f, hy, -hz, in3, hy + hh + 1, hz); b.Box(stone, in0, hy + 7.5f, -2.6f, in0 + 3.15f, hy + hh, 2.6f, ""); b.Box(stone, fx - 2.8f, hy + 8, -3.7f, fx - 0.2f, hy + hh + 1, 3.7f, "");
            b.Roof(() => { b.Box(Cedar with { Cell = 2 }, in3 - 3.15f, hy + hh, -8.4f, fx - 0.2f, hy + hh + 0.6f, 8.4f, "", false); b.Box(pale, in3 - 3.4f, hy + hh + 1, -8.7f, fx + 1.3f, hy + hh + 1.7f, 8.7f, "", false); });
        });
        b.Thing("hall", () =>
        {
            // paneled all around: a cherub, a palm tree, a cherub (41:17-20)
            var wood = new Look(Stuff.Carved, Rgb(0xDDA76C), 0.15f, Cell: 1.1f); b.Shape(); b.Panel(new Look(Stuff.Cedar, Rgb(0xFFE6C6)), V(in1, hy + 0.012f, -hz), V(in1, hy + 0.012f, hz), V(fx - 0.2f, hy + 0.012f, hz), V(fx - 0.2f, hy + 0.012f, -hz), 14, 5);
            Lining(b, wood, V(in0, hy, hz - 0.02f), V(in1, hy, hz - 0.02f), 9); Lining(b, wood, V(in1, hy, -hz + 0.02f), V(in0, hy, -hz + 0.02f), 9);
            foreach (var z in new[] { -1, 1 }) for (var i = 0; i < 4; i++) { float x = in1 + 3 + i * 5; b.Box(new Look(Stuff.Glow, Rgb(0xFFF2D6), Glow: 1), x, hy + 10, z * (hz - 0.03f), x + 0.9f, hy + 11.8f, z * hz, "b", false); }
        });
        b.Thing("table", () => { var wood = new Look(Stuff.Cedar, Rgb(0xE8B98A)); b.Box(wood, in1 + 2.6f, hy, -0.7f, in1 + 4.0f, hy + 0.2f, 0.7f); b.Box(wood, in1 + 2.7f, hy + 0.2f, -0.6f, in1 + 3.9f, hy + 1.45f, 0.6f, "bt"); b.Box(wood, in1 + 2.55f, hy + 1.45f, -0.75f, in1 + 4.05f, hy + 1.6f, 0.75f, "", false); });
        b.Thing("holiest", () =>
        {
            var wood = new Look(Stuff.Carved, Rgb(0xEBC07E), 0.25f, Cell: 1.1f);
            foreach (var z in new[] { -1, 1 }) { b.Box(wood, in2, hy, z * 1.6f, in1, hy + hh, z * hz); b.Box(wood, in1, hy + 0.03f, z * 1.6f, in1 + 1.5f, hy + 6, z * 1.72f, "", false); }
            b.Box(wood, in2, hy + 6.2f, -1.6f, in1, hy + hh, 1.6f, "");
            b.Shape(); b.Panel(new Look(Stuff.Cedar, Rgb(0xFFE6C6)), V(in3, hy + 0.012f, -hz), V(in3, hy + 0.012f, hz), V(in1, hy + 0.012f, hz), V(in1, hy + 0.012f, -hz), 6, 5);
            Lining(b, wood, V(in2, hy, hz - 0.02f), V(in3, hy, hz - 0.02f), 9); Lining(b, wood, V(in3, hy, -hz + 0.02f), V(in2, hy, -hz + 0.02f), 9); Lining(b, wood, V(in3 + 0.02f, hy, hz), V(in3 + 0.02f, hy, -hz), 9);
        });
        b.Lamps.Add(new Lamp(V((in0 + in1) / 2 + 4, hy + 9, 0), V(1.5f, 1.35f, 1.05f), 17)); b.Lamps.Add(new Lamp(V(in1 + 4, hy + 8, 0), V(1.2f, 1.05f, 0.8f), 14)); b.Lamps.Add(new Lamp(V(in2 - 6, hy + 5, 0), V(2.2f, 1.9f, 1.35f), 15)); b.Lamps.Add(new Lamp(V(fx - 5.5f, hy + 8, 0), V(1.1f, 1.0f, 0.8f), 14));
        b.Puffs.Add(new Puff(PuffKind.Glow, V(in3 + 2, hy + 3, 0), 9, Rgb(0xFFF0C8), 0.75f, 0));
        for (var i = 0; i < 9; i++) b.Puffs.Add(new Puff(PuffKind.Cloud, V(in3 + 2.5f + i % 3 * 0.8f, hy + 1 + i * 0.75f, MathF.Sin(i * 2.4f) * 2.2f), 3.2f, Rgb(0xFFF3D8), 0.35f, i * 0.13f));
        b.Box(stone, -R + 6, oy, -16, -I - 106 * c, oy + 8, 16);
        // the water from under the threshold, south of the altar, to the east (47:1-12)
        b.Thing("river", () =>
        {
            var water = new Look(Stuff.Water, Rgb(0xCDEBF2), 0.35f, Cell: 1.5f);
            void Run(float x0, float z0, float x1, float z1, float y) { b.Shape(); b.Flat(water, V(x0, y + 0.03f, z0), V(x0, y + 0.03f, z1), V(x1, y + 0.03f, z1), V(x1, y + 0.03f, z0)); foreach (var z in new[] { z0, z1 }) b.Box(pale, x0, y, z - 0.09f, x1, y + 0.07f, z + 0.09f, "b", false); }
            Run(fx + 0.2f, 8.2f, I, 9.6f, iy); Run(I, 8.0f, R - 9.5f, 9.9f, oy); 
            b.Shape(); b.Flat(water, V(R, 0.03f, 8), V(R, 0.03f, 10), V(R + 60, 0.03f, 17), V(R + 60, 0.03f, 6)); b.Flat(water, V(R + 60, 0.03f, 6), V(R + 60, 0.03f, 17), V(R + 260, 0.03f, 60), V(R + 260, 0.03f, 10));
            b.Box(new Look(Stuff.Plain, Rgb(0x2E3A3E)), R, 0, 7.9f, R + 0.02f, 1.1f, 10.1f, "b", false); b.Box(water, R - 9.52f, oy, 8.0f, R - 9.5f + 0.02f, oy + 0.02f, 9.9f, "b", false);
            for (var i = 0; i < 14; i++) { var x = R + 8 + i * 11; Tree(b, V(x, 0, 2 + x % 3 - (x - R) * 0.012f), i); Tree(b, V(x + 4, 0, 15 + (x - R) * 0.17f), i + 5); }
        });
        // the glory that comes from the east (43:1-5)
        b.Puffs.Add(new Puff(PuffKind.Glow, V(R + 150, 26, -10), 130, Rgb(0xFFE9B0), 0.9f, 0));

        b.See("wall", V(R + 34, 0, -14), V(R, 4.5f, 4), V(R, 7.4f, -22));
        b.See("river", V(R + 14, 0, 4.6f), V(R + 40, 0.2f, 12), V(R + 16, 1.8f, 9.6f), V(R + 24, 0, 0));
        b.See("gate", V(R + 9, 0, 0.6f), V(R - 8, 4.6f, 0), V(R, 10.5f, 0));
        b.See("glory", V(R - G + 1, oy, 0), V(R + 40, 7.0f, -1), V(R - G + 4, 7.2f, 0), V(R + 4, 0, 0), V(R - 8, oy, 0));
        b.See("innergate", V(I + G + 14, oy, -4.5f), V(I + 14, 6.8f, 0), V(I + G, 12.6f, 0), V(I + G + 20, oy, 0));
        b.See("altar", V(I - 9, iy, -7.5f), V(0, 6.2f, 0), V(0, 12.2f, 0), V(I + G + 6, oy, 0), V(I + G - 6, iy, 0), V(I + 1, iy, 0));
        b.See("house", V(-9.5f, iy, -9.5f), V(-34, 10, 0), V(fx, 17, 0), V(9, iy, -9));
        b.See("hall", V(in0 - 1.2f, hy, 0.4f), V(in1, 8.6f, -0.6f), V(in0 - 8, 11.5f, 0), V(-17, iy, 0), V(fx, hy, 0));
        b.See("table", V(in1 + 7.6f, hy, 1.0f), V(in1 + 3.3f, hy + 1, 0), V(in1 + 3.3f, hy + 2.4f, 0));
        b.See("holiest", V(in1 + 0.6f, hy, 0), V(in3, hy + 3, 0), V(in2 - 4, hy + 5, 0), V(in1 + 4.6f, hy, 2.0f), V(in1 + 2, hy, 1.0f));
        return (Day with { Sun = Vector3.Normalize(V(0.66f, 0.70f, 0.30f)), Hills = Rgb(0x8FA37C), HillHeight = 0.08f }, (V(150, 104, 108), 306, -34), 7f);
    }

    static void Tree(RoomBuilder b, Vector3 at, int seed)
    {
        var h = 3.6f + seed * 7 % 5 * 0.4f;
        b.Rod(new Look(Stuff.Planks, Rgb(0x8A6A4C)), 0.17f, 6, at, at + V(0.1f, h * 0.55f, 0.05f));
        foreach (var (x, y, z, r) in new[] { (0f, 0.80f, 0f, 1.35f), (0.8f, 0.62f, 0.4f, 0.95f), (-0.75f, 0.66f, -0.3f, 1.0f) }) b.Ball(new Look(Stuff.Grass, Rgb(seed % 2 == 0 ? 0x9CC07Au : 0x86B26Au)), at + V(x, h * y, z), V(r, r * 0.8f, r), 8);
        b.Pillar(at.X, at.Z, 0.25f, 0, h);
    }

    // ---- Noah's ark (Genesis 6-8) ---------------------------------------------------------------------------------------------

    static (Sky, (Vector3, float, float), float) NoahsArk(RoomBuilder b)
    {
        Land(b, new Look(Stuff.Grass, Rgb(0xDAD7B0)), -80, -20, 80, 45, 320);
        const float L = 67.5f, W = 11.25f, base_ = 1.2f, d = 4.3f, wall = 0.35f, top = base_ + 3 * d;
        var hull = new Look(Stuff.Planks, Rgb(0xE6CDB0), Cell: 1); var inner = new Look(Stuff.Planks, Rgb(0xFFF2DE), Cell: 1); var beam = new Look(Stuff.Planks, Rgb(0xC09A78), Cell: 1); var straw = new Look(Stuff.Straw, Vector3.One);
        // props under it, as in a yard
        for (var i = 0; i < 24; i++) { var x = -L + 3 + i * 5.6f; b.Box(beam, x - 0.3f, 0, -W + 0.6f, x + 0.3f, base_, W - 0.6f, "bt", false); foreach (var z in new[] { -1, 1 }) if (!(z > 0 && Math.Abs(x) < 6)) b.Rod(beam, 0.14f, 6, V(x, 0, z * (W + 3.4f)), V(x, base_ + 4.6f, z * (W + 0.1f))); }
        b.Block(-L, -W - 0.4f, L, W - 0.2f, 0, base_ - 0.3f);
        const float dx = 2.0f, dh = 3.4f;   // half the width of the door, its height
        b.Thing("whole", () =>
        {
            b.Box(hull, -L, base_, -W, L, top, -W + wall); b.Box(hull, -L, base_, -W + wall, -L + wall, top, W - wall); b.Box(hull, L - wall, base_, -W + wall, L, top, W - wall);
            b.Box(hull, -L, base_, W - wall, -dx, top, W); b.Box(hull, dx, base_, W - wall, L, top, W); b.Box(hull, -dx, base_ + dh, W - wall, dx, top, W, "");
            foreach (var y in new[] { base_ + d, base_ + 2 * d, top - 0.3f }) foreach (var z in new[] { -1, 1 }) b.Box(beam, -L - 0.1f, y - 0.15f, z * W, L + 0.1f, y + 0.15f, z * (W + 0.12f), "", false);
            for (var i = 0; i <= 24; i++) { var x = -L + i * 5.625f; foreach (var z in new[] { -1, 1 }) if (z < 0 || Math.Abs(x) > 3) b.Box(beam, x - 0.15f, base_, z * W, x + 0.15f, top, z * (W + 0.10f), "bt", false); }
            b.Box(hull, -L, base_ - 0.25f, -W, L, base_, W, "t", false);
        });
        // the opening of a cubit all around under the roof (6:16)
        b.Thing("window", () =>
        {
            for (var i = 0; i <= 48; i++) { var x = -L + 0.2f + i * 2.8f; foreach (var z in new[] { -1, 1 }) b.Box(beam, x - 0.12f, top, z * (W - 0.05f), x + 0.12f, top + 0.6f, z * (W - 0.3f), "bt", false); }
            b.Table(V(-29, base_ + 2 * d, 9.8f), Wood, false, 1.2f, 0.6f, 0.9f); 
            foreach (var (x, y, z, c) in new[] { (-29.2f, 0.98f, 9.8f, 0xF6F4F0u), (-28.7f, 0.98f, 9.7f, 0x25262Cu) }) { var at = V(x, base_ + 2 * d + y, z); var l = new Look(Stuff.Plain, Rgb(c)); b.Ball(l, at, V(0.16f, 0.09f, 0.08f), 10); b.Ball(l, at + V(0.14f, 0.09f, 0), V(0.05f, 0.05f, 0.045f), 8); b.Rod(new Look(Stuff.Plain, Rgb(0xD9A03C)), 0.012f, 4, at + V(0.18f, 0.09f, 0), at + V(0.23f, 0.08f, 0)); b.Ball(l, at + V(-0.2f, 0.0f, 0), V(0.12f, 0.025f, 0.05f), 6); }
        });
        b.Roof(() =>
        {
            b.Shape(); var r = hull with { Cell = 2, Both = true };
            b.Flat(r, V(-L - 1, top + 0.6f, W + 1), V(L + 1, top + 0.6f, W + 1), V(L + 1, top + 2.6f, 0), V(-L - 1, top + 2.6f, 0)); b.Flat(r, V(-L - 1, top + 2.6f, 0), V(L + 1, top + 2.6f, 0), V(L + 1, top + 0.6f, -W - 1), V(-L - 1, top + 0.6f, -W - 1));
            foreach (var x in new[] { -1, 1 }) { var p = new[] { V(x * L, top + 0.6f, x * W), V(x * L, top + 0.6f, -x * W), V(x * L, top + 2.4f, 0) }; b.Flat(hull, p); }
        });
        // three decks; ramps in the middle aisle lead up
        const float aisle = 2.3f;
        (float X0, float X1) hole1 = (14, 25), hole2 = (-25, -14);
        void Deck(int k, (float X0, float X1)? hole)
        {
            var y = base_ + k * d; var th = k == 0 ? 0 : 0.22f; var x0 = -L + wall; var x1 = L - wall;
            void Plate(float a, float z0, float c, float z1) { b.Box(inner with { Stuff = Stuff.Planks }, a, y - th, z0, c, y, z1, k == 0 ? "b" : "", false); b.Floor(a, z0, c, z1, y); }
            if (hole is not { } o) { Plate(x0, -W + wall, x1, W - wall); return; }
            Plate(x0, -W + wall, x1, -0.1f); Plate(x0, -0.1f, o.X0, W - wall); Plate(o.X1, -0.1f, x1, W - wall); Plate(o.X0, aisle - 0.1f, o.X1, W - wall);
            foreach (var z in new[] { -0.15f, aisle - 0.05f }) { b.Rod(beam, 0.05f, 6, V(o.X0, y + 1, z), V(o.X1, y + 1, z)); for (var i = 0; i <= 5; i++) b.Rod(beam, 0.04f, 6, V(o.X0 + i * (o.X1 - o.X0) / 5, y, z), V(o.X0 + i * (o.X1 - o.X0) / 5, y + 1, z)); b.Block(o.X0, z - 0.03f, o.X1, z + 0.03f, y - 0.1f, y + 1.1f); }
        }
        Deck(0, null); Deck(1, hole1); Deck(2, hole2);
        void Ramp((float X0, float X1) o, int k, bool east)
        {
            // rises to the east or the west; its foot lies in the aisle below
            float y0 = base_ + k * d, y1 = y0 + d, z0 = 0, z1 = aisle - 0.2f; var (a, c) = east ? (y0, y1) : (y1, y0); b.Shape();
            b.Flat(inner with { Both = true }, V(o.X0, a, z0), V(o.X0, a, z1), V(o.X1, c, z1), V(o.X1, c, z0));
            for (var i = 1; i < 18; i++) { var t = i / 18f; b.Box(beam, o.X0 + (o.X1 - o.X0) * t - 0.03f, a + (c - a) * t - 0.02f, z0, o.X0 + (o.X1 - o.X0) * t + 0.03f, a + (c - a) * t + 0.05f, z1, "b", false); }
            b.Grounds.Add(new Ground(o.X0, z0, o.X1, z1, a, c));
            // no one walks into it from the side or under its high end
            b.Block(o.X0, z0 - 0.06f, o.X1, z0, y0, y1 - 0.2f); b.Block(o.X0, z1, o.X1, z1 + 0.06f, y0, y1 - 0.2f); if (east) b.Block(o.X1, z0, o.X1 + 0.05f, z1, y0, y1 - 0.6f); else b.Block(o.X0 - 0.05f, z0, o.X0, z1, y0, y1 - 0.6f);
        }
        Ramp(hole1, 0, true); Ramp(hole2, 1, false);
        // posts, beams and the "nests" (rooms, 6:14) on both sides of the aisle
        const float cell = 5.625f;
        for (var k = 0; k < 3; k++)
        {
            var y = base_ + k * d; var h = d - 0.25f;
            for (var i = 0; i <= 23; i++)
            {
                var x = -L + (i + 0.5f) * cell; if (i == 0) continue;
                foreach (var z in new[] { -1, 1 })
                {
                    b.Box(beam, x - 0.14f, y, z * aisle, x + 0.14f, y + h, z * (aisle + 0.28f), "bt");
                    var door = k == 0 && z > 0 && Math.Abs(x) < 6; var open = k == 2 && x is > -34 and < -20;
                    if (!door && !open) b.Box(inner, x - 0.05f, y, z * (aisle + 0.28f), x + 0.05f, y + (k == 2 ? 2.6f : 1.9f), z * (W - wall), "b");
                    if (i < 23 && !open && !(k == 0 && z > 0 && x is > -6 and < 5) && !(k == 2 && x > 2))
                    {
                        foreach (var r in new[] { 0.5f, 0.95f, 1.4f }) b.Box(beam, x + 0.14f, y + r - 0.05f, z * (aisle + 0.1f), x + cell - 0.14f, y + r + 0.05f, z * (aisle + 0.18f), "", false);
                        b.Block(x, z * (aisle + 0.08f), x + cell, z * (aisle + 0.2f), y, y + 1.4f);
                        if (k < 2) { b.Shape(); b.Flat(straw, V(x + 0.1f, y + 0.02f, z > 0 ? aisle + 0.3f : -W + wall), V(x + 0.1f, y + 0.02f, z > 0 ? W - wall : -aisle - 0.3f), V(x + cell - 0.1f, y + 0.02f, z > 0 ? W - wall : -aisle - 0.3f), V(x + cell - 0.1f, y + 0.02f, z > 0 ? aisle + 0.3f : -W + wall)); }
                    }
                }
                if (k < 2 && i % 2 == 0) b.Box(beam, x - 0.16f, y + h - 0.3f, -W + wall, x + 0.16f, y + h + 0.02f, W - wall, "t", false);
                if (i % 3 == 1)
                {
                    var at = V(x + 1.2f, y + 2.75f, -1.9f);
                    b.Rod(Bronze, 0.012f, 4, at + V(0, h - 2.75f, 0), at + V(0, 0.12f, 0)); b.Turned(new Look(Stuff.Plain, Rgb(0xB5764A)), at, 8, false, (0.05f, -0.03f), (0.12f, 0.02f), (0.08f, 0.07f)); b.Flame(at + V(0, 0.14f, 0), 0.11f, i * 0.3f + k);
                    b.Lamps.Add(new Lamp(at + V(0, 0.2f, 0.3f), Fire * 1.35f, 13));
                }
            }
        }
        void Pair(Beast a, int k, int i, int side) { var x = -L + (i + 1) * cell; var y = base_ + k * d + 0.02f; b.Animal(a, V(x - 1.05f, y, side * (3.9f + a.Height * 0.62f)), side > 0 ? 18 : 165); b.Animal(a, V(x + 1.1f, y, side * (4.6f + a.Height * 0.72f)), side > 0 ? 335 : 205); }
        b.Thing("lower", () => { Pair(Elephant, 0, 14, -1); Pair(Giraffe, 0, 13, -1); Pair(Camel, 0, 12, -1); Pair(Lion, 0, 13, 1); Pair(Bear, 0, 14, 1); Pair(Ox, 0, 11, -1); Pair(Horse, 0, 15, -1); Pair(Donkey, 0, 9, 1); Pair(Horse, 0, 9, -1); });
        b.Thing("middle", () => { Pair(Sheep, 1, 13, -1); Pair(Goat, 1, 14, -1); Pair(Deer, 1, 12, -1); Pair(Sheep, 1, 12, 1); Pair(Donkey, 1, 11, 1); Pair(Goat, 1, 10, -1); Pair(Deer, 1, 9, 1); });
        b.Thing("food", () =>
        {
            var y = base_ + d; foreach (var (i, side) in new[] { (7, -1), (7, 1), (6, -1), (6, 1), (5, -1) })
            {
                var x = -L + (i + 0.5f) * cell;
                for (var n = 0; n < 6; n++) { var sack = V(x + 0.8f + n % 3 * 1.1f, y, side * (4.0f + n / 3 * 1.2f)); b.Ball(new Look(Stuff.Goat, Rgb(0xE6CFA6)), sack + V(0, 0.42f, 0), V(0.42f, 0.5f, 0.36f), 10); b.Turned(new Look(Stuff.Goat, Rgb(0xE6CFA6)), sack, 8, false, (0.10f, 0.86f), (0.17f, 1.0f)); }
                for (var n = 0; n < 4; n++) b.Turned(new Look(Stuff.Plain, Rgb(n % 2 == 0 ? 0xC07A4Au : 0xA9683Fu)), V(x + 0.8f + n * 1.15f, y, side * 7.4f), 12, false, (0.16f, 0), (0.4f, 0.4f), (0.42f, 0.75f), (0.2f, 1.1f), (0.24f, 1.25f), (0.18f, 1.24f));
                b.Box(straw, x + 0.5f, y, side * 8.6f, x + 4.9f, y + 1.7f, side * 10.6f, "b", false);
            }
        });
        b.Thing("family", () =>
        {
            var y = base_ + 2 * d;
            b.Shape(); b.Flat(new Look(Stuff.Woven, Rgb(0xE8D8C8)), V(-33, y + 0.02f, 3.2f), V(-33, y + 0.02f, 7.6f), V(-26, y + 0.02f, 7.6f), V(-26, y + 0.02f, 3.2f));
            b.Table(V(-29.5f, y, 5.4f), Wood, true, 2.6f, 1.0f, 0.55f);
            uint[] robes = [0xB9A27E, 0x7A8FA6, 0xA66B52, 0x7E8B5E, 0xC7A25A, 0x8C5E78, 0x5E7E86, 0xB98A6A]; Vector3[] at = [V(-31.4f, y, 5.4f), V(-30.4f, y, 6.6f), V(-29.2f, y, 6.7f), V(-28.0f, y, 6.5f), V(-27.6f, y, 5.3f), V(-28.4f, y, -4.6f), V(-24.9f, y, -5.4f), V(-23.9f, y, -4.6f)]; float[] yaw = [90, 20, 0, 335, 270, 200, 60, 280];
            for (var i = 0; i < 8; i++) b.Person(at[i], yaw[i], new Look(Stuff.Linen, Rgb(robes[i])), new Look(Stuff.Linen, Rgb(robes[(i + 3) % 8])), new Look(Stuff.Linen, Rgb(i == 0 ? 0xF0ECE4u : 0xDDCDB2u)), i % 2 == 0 ? 1.72f : 1.6f);
            for (var i = 0; i < 4; i++) { b.Box(Wood, -33.4f + i * 2.4f, y, -W + 0.6f, -32.2f + i * 2.4f, y + 0.4f, -W + 2.7f); b.Box(new Look(Stuff.Linen, Rgb(i % 2 == 0 ? 0xC9B08Au : 0x9FB0B8u)), -33.35f + i * 2.4f, y + 0.4f, -W + 0.65f, -32.25f + i * 2.4f, y + 0.55f, -W + 2.65f, "b", false); }
        });
        b.Lamps.Add(new Lamp(V(-29.5f, base_ + 2 * d + 2.6f, 5), Fire * 1.5f, 12));
        // the door in the side and the way up to it (6:16)
        b.Thing("door", () =>
        {
            foreach (var x in new[] { -1, 1 }) b.Box(beam, x * dx, base_, W - 0.05f, x * (dx + 0.35f), base_ + dh + 0.3f, W + 0.25f, "b"); b.Box(beam, -dx - 0.35f, base_ + dh, W - 0.05f, dx + 0.35f, base_ + dh + 0.35f, W + 0.25f, "", false);
            b.Shape(); b.Flat(inner with { Both = true }, V(-dx, base_, W - 0.05f), V(-dx, 0.02f, W + 7), V(dx, 0.02f, W + 7), V(dx, base_, W - 0.05f));
            for (var i = 1; i < 12; i++) { var z = W + i * 0.58f; b.Box(beam, -dx, base_ * (1 - i / 12f) + 0.01f, z - 0.03f, dx, base_ * (1 - i / 12f) + 0.07f, z + 0.03f, "b", false); }
            b.Grounds.Add(new Ground(-dx, W - 0.4f, dx, W + 7, base_ + 0.07f, 0, true));
            for (var i = 0; i < 2; i++) { b.Animal(Sheep, V(-0.8f + i * 1.5f, 0, W + 10.6f + i), 10 - i * 20); b.Animal(Camel, V(-3.8f - i * 2.2f, 0, W + 14 + i * 2.4f), 40); b.Animal(Ox, V(5.4f + i * 3.4f, 0, W + 11 - i * 2.6f), 320); }
        });
        b.Thing("pitch", () =>
        {
            foreach (var x in new[] { 30f, 31.4f }) { b.Turned(new Look(Stuff.Plain, Rgb(0x3A322E)), V(x, 0, W + 4.6f), 14, true, (0.45f, 0), (0.55f, 0.3f), (0.5f, 0.7f), (0.42f, 0.68f)); b.Turned(new Look(Stuff.Plain, Rgb(0x14110F), 0.6f), V(x, 0.6f, W + 4.6f), 14, false, (0.47f, 0), (0, 0.001f)); }
            for (var i = 0; i < 9; i++) b.Rod(inner, 0.22f, 8, V(33.5f, 0.24f + i / 4 * 0.4f - (i == 8 ? 0 : 0), W + 5 + i % 4 * 0.46f + i / 4 * 0.23f), V(41, 0.24f + i / 4 * 0.4f, W + 5 + i % 4 * 0.46f + i / 4 * 0.23f));
            b.Block(33.4f, W + 4.7f, 41.1f, W + 7, 0, 1.2f);
            b.Person(V(29.6f, 0, W + 2.7f), 0, new Look(Stuff.Linen, Rgb(0x9A7E5E)), new Look(Stuff.Linen, Rgb(0xB9A27E)), new Look(Stuff.Linen, Rgb(0xF0ECE4)));
        });

        b.See("whole", V(38, 0, 62), V(2, 5, 0), V(24, top + 3.4f, W));
        b.See("pitch", V(26.2f, 0, W + 7.4f), V(31, 1.5f, W + 3), V(31, 2.4f, W + 4.4f));
        b.See("door", V(7.0f, 0, W + 18.5f), V(-0.5f, 2.0f, W + 4), V(0, base_ + 4.3f, W), V(18, 0, W + 12), V(10, 0, W + 17.6f));
        b.See("lower", V(3.0f, base_, 1.2f), V(8.5f, 2.6f, -7), V(7, base_ + 3.2f, -3), V(2.6f, 0, W + 13.5f), V(1.5f, 0, W + 8.4f), V(0, base_, W - 1), V(0, base_, 4));
        b.See("middle", V(11.2f, base_ + d, -1.0f), V(6.5f, base_ + d + 0.7f, -6), V(8, base_ + d + 2.4f, -3), V(12.4f, base_, 0.9f), V(14.2f, base_ + 0.1f, 0.95f), V(24.8f, base_ + d, 0.95f), V(26, base_ + d, 0.9f), V(26.4f, base_ + d, -1.2f));
        b.See("food", V(-21.4f, base_ + d, -1.0f), V(-25.6f, base_ + d + 0.8f, -6), V(-25, base_ + d + 2.3f, -3.4f));
        b.See("family", V(-26.4f, base_ + 2 * d, 1.4f), V(-29.8f, base_ + 2 * d + 0.9f, 5.6f), V(-29.5f, base_ + 2 * d + 2.5f, 5.4f), V(-12.6f, base_ + d, -1.0f), V(-12.4f, base_ + d, 0.95f), V(-14.2f, base_ + d + 0.1f, 0.95f), V(-24.8f, base_ + 2 * d, 0.95f));
        b.See("window", V(-26.9f, base_ + 2 * d, 7.9f), V(-29.4f, base_ + 2 * d + 1.5f, 10.4f), V(-29, base_ + 2 * d + 1.7f, 9.8f), V(-25.9f, base_ + 2 * d, 4));
        return (new Sky(Vector3.Normalize(V(0.35f, 0.62f, 0.70f)), V(0.72f, 0.68f, 0.60f), V(0.30f, 0.35f, 0.42f), V(0.46f, 0.47f, 0.48f), V(0.42f, 0.34f, 0.25f), Rgb(0x8E9A86), 0.10f, 0.95f),
            (V(62, 44, 66), 316, -30), 4.5f);
    }
}
