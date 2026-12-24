using System.Numerics;
using static BibleStudy.Core.Rooms.RoomBuilder;
using static BibleStudy.Core.Rooms.RoomParts;

namespace BibleStudy.Core.Rooms;

/// <summary>
/// The buildings, from the measures the Bible gives (a cubit = 45 cm; Ezekiel's long cubit = 52.5 cm). East is where one enters, as the Bible
/// says of all of them; what is not handed down is kept simple, and the texts say so.
/// </summary>
static partial class RoomPlans
{
    public static (Sky Sky, (Vector3, float, float) Above, float Pace) Plan(string id, RoomBuilder b) => id switch
    {
        "tabernacle" => Tabernacle(b), "solomon" => Solomon(b), "ezekiel" => Ezekiel(b), "herod" => Herod(b), "ark" => NoahsArk(b),
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
    };

    static readonly Sky Day = new(Vector3.Normalize(V(0.62f, 0.74f, 0.42f)), V(0.80f, 0.73f, 0.60f), V(0.27f, 0.38f, 0.56f), V(0.44f, 0.46f, 0.48f), V(0.36f, 0.31f, 0.25f), Rgb(0xB99A78));

    /// <summary>Open ground: fine near the building, coarse far away.</summary>
    static void Land(RoomBuilder b, Look look, float x0, float z0, float x1, float z1, float far = 260)
    {
        b.Shape();
        void G(float a, float c, float d, float e, float cell) => b.Flat(look with { Cell = cell }, V(a, 0, c), V(a, 0, e), V(d, 0, e), V(d, 0, c));
        G(x0, z0, x1, z1, 1);
        var m = 25f;
        G(x0 - m, z0 - m, x1 + m, z0, 2.5f); G(x0 - m, z1, x1 + m, z1 + m, 2.5f); G(x0 - m, z0, x0, z1, 2.5f); G(x1, z0, x1 + m, z1, 2.5f);
        var wide = look with { Cell = 5 };
        x0 -= m; z0 -= m; x1 += m; z1 += m;
        b.Flat(wide, V(-far, 0, -far), V(-far, 0, z0), V(far, 0, z0), V(far, 0, -far)); b.Flat(wide, V(-far, 0, z1), V(-far, 0, far), V(far, 0, far), V(far, 0, z1));
        b.Flat(wide, V(-far, 0, z0), V(-far, 0, z1), V(x0, 0, z1), V(x0, 0, z0)); b.Flat(wide, V(x1, 0, z0), V(x1, 0, z1), V(far, 0, z1), V(far, 0, z0));
    }

    // ---- the tabernacle (Exodus 25-30, 36-40) -----------------------------------------------------------------------------

    static (Sky, (Vector3, float, float), float) Tabernacle(RoomBuilder b)
    {
        Land(b, new Look(Stuff.Sand, Vector3.One), -30, -20, 30, 20);
        // the court: 100 by 50 cubits, posts every 5 cubits, white hangings 5 cubits high
        const float hx = 22.5f, hz = 11.25f, h = 2.25f; var cord = new Look(Stuff.Plain, Rgb(0xC9B48F));
        void Post(float x, float z)
        {
            b.Box(Bronze, x - 0.13f, 0, z - 0.13f, x + 0.13f, 0.14f, z + 0.13f, "b", false);
            b.Turned(Wood, V(x, 0, z), 8, false, (0.06f, 0.14f), (0.06f, h + 0.02f));
            b.Turned(Silver, V(x, h, z), 8, false, (0.065f, 0), (0.095f, 0.05f), (0.085f, 0.13f), (0, 0.17f));
            // cords to pegs of bronze outside (27:19, 35:18)
            var way = Math.Abs(x) > hx - 0.1f && Math.Abs(z) < hz - 0.1f ? V(MathF.Sign(x), 0, 0) : V(0, 0, MathF.Sign(z));
            if (x > hx - 0.1f && Math.Abs(z) < 4.6f) return;   // none before the gate
            b.Rod(cord, 0.009f, 4, V(x, h, z), V(x, 0.10f, z) + way * 1.35f); b.Rod(Bronze, 0.018f, 4, V(x, 0.16f, z) + way * 1.40f, V(x, 0, z) + way * 1.32f);
        }
        void Fence(float x0, float z0, float x1, float z1, int n)
        {
            var (a, c) = (V(x0, 0, z0), V(x1, 0, z1));
            for (var i = 0; i < n; i++) { b.Cloth(Linen with { Cell = 1 }, Vector3.Lerp(a, c, (i + 0.03f) / n), Vector3.Lerp(a, c, (i + 0.97f) / n), 0.06f, h - 0.03f, 0.55f, 0.035f); b.Rod(Silver, 0.018f, 6, Vector3.Lerp(a, c, (float)i / n) + V(0, h, 0), Vector3.Lerp(a, c, (i + 1f) / n) + V(0, h, 0)); }
            b.Block(Math.Min(x0, x1) - 0.08f, Math.Min(z0, z1) - 0.08f, Math.Max(x0, x1) + 0.08f, Math.Max(z0, z1) + 0.08f, 0, h);
        }
        b.Thing("court", () =>
        {
            // sixty in all: twenty to the south and the north, ten to the west and the east, four of them at the gate (27:10-16); each side counts one corner
            for (var i = 0; i < 20; i++) { Post(-hx + i * 2.25f, hz); Post(hx - i * 2.25f, -hz); }
            for (var i = 0; i < 10; i++) { Post(-hx, -hz + i * 2.25f); if (i is < 4 or > 6) Post(hx, hz - i * 2.25f); }
            Fence(-hx, -hz, hx, -hz, 20); Fence(-hx, hz, hx, hz, 20); Fence(-hx, -hz, -hx, hz, 10); Fence(hx, -hz, hx, -4.5f, 3); Fence(hx, 4.5f, hx, hz, 3);
        });
        b.Thing("gate", () =>
        {
            foreach (var z in new[] { 4.5f, 2.25f, 0, -2.25f }) { if (z < 4) Post(hx, z); b.Pillar(hx, z, 0.08f, 0, h); }
            // twenty cubits of woven work; it is drawn aside between two posts
            foreach (var (z0, z1) in new[] { (-4.4f, -0.08f), (2.33f, 4.4f) }) { b.Cloth(Woven with { Cell = 0.5f }, V(hx, 0, z0), V(hx, 0, z1), 0.06f, h - 0.03f, 0.4f, 0.05f); b.Block(hx - 0.06f, z0, hx + 0.06f, z1, 0, h); }
            foreach (var (z0, z1) in new[] { (0.10f, 0.46f), (1.79f, 2.15f) }) b.Cloth(Woven, V(hx, 0, z0), V(hx, 0, z1), 0.06f, h - 0.03f, 0.10f, 0.07f);
            b.Rod(Silver, 0.02f, 6, V(hx, h, -4.5f), V(hx, h, 4.5f));
        });
        // the altar of burnt offering: 5 x 5 x 3 cubits, bronze, horns, a grating around it from the ground to half its height, rings on its corners, poles (27:1-8)
        b.Thing("altar", () =>
        {
            b.Box(Bronze with { Cell = 0.25f }, 7.875f, 0, -1.125f, 10.125f, 1.35f, 1.125f);
            b.Box(Bronze, 7.77f, 0.675f, -1.23f, 10.23f, 0.735f, 1.23f, "", false);
            b.Box(Bronze, 7.84f, 1.27f, -1.16f, 10.16f, 1.352f, 1.16f, "", false);
            b.At(V(9, 0, 0), 0, () =>
            {
                foreach (var side in new[] { -1, 1 })
                {
                    for (var i = 0; i <= 10; i++) { var t = -1.17f + i * 0.234f; b.Rod(Bronze, 0.013f, 5, V(t, 0.03f, side * 1.17f), V(t, 0.675f, side * 1.17f)); b.Rod(Bronze, 0.013f, 5, V(side * 1.17f, 0.03f, t), V(side * 1.17f, 0.675f, t)); }
                    for (var i = 1; i < 4; i++) { b.Rod(Bronze, 0.013f, 5, V(-1.17f, i * 0.165f, side * 1.17f), V(1.17f, i * 0.165f, side * 1.17f)); b.Rod(Bronze, 0.013f, 5, V(side * 1.17f, i * 0.165f, -1.17f), V(side * 1.17f, i * 0.165f, 1.17f)); }
                    foreach (var x in new[] { -1, 1 }) Ring(b, Bronze, V(x * 1.06f, 0.60f, side * 1.25f), 0.062f, false, 0.017f);
                    b.Rod(Bronze, 0.04f, 8, V(-1.95f, 0.60f, side * 1.25f), V(1.95f, 0.60f, side * 1.25f));
                }
                b.Horns(Bronze, 1.16f, 1.352f, 0.26f);
            });
            // the ashes lie on its east side (Leviticus 1:16); pots, bowls, shovel and fork of bronze (27:3)
            foreach (var (x, z, r) in new[] { (11.35f, -0.75f, 0.5f), (11.75f, -0.35f, 0.34f), (11.2f, -0.25f, 0.3f) }) b.Ball(new Look(Stuff.Plain, Rgb(0x9A948C), Cell: 0.2f), V(x, 0, z), V(r, r * 0.42f, r), 12);
            foreach (var (x, z) in new[] { (8.1f, 1.95f), (8.75f, 2.1f) }) b.Turned(Bronze, V(x, 0, z), 12, false, (0.12f, 0), (0.22f, 0.12f), (0.20f, 0.30f), (0.23f, 0.34f), (0.17f, 0.30f), (0, 0.06f));
            foreach (var (x, z) in new[] { (9.4f, 1.85f), (9.75f, 2.1f), (9.35f, 2.25f) }) b.Turned(Bronze, V(x, 0, z), 12, false, (0.06f, 0), (0.15f, 0.09f), (0.13f, 0.09f), (0, 0.02f));
            b.Rod(Bronze, 0.014f, 5, V(10.2f, 0.03f, 2.5f), V(10.35f, 0.03f, 1.7f)); b.Box(Bronze, 10.24f, 0.01f, 1.42f, 10.50f, 0.04f, 1.72f, "b", false);
            b.Rod(Bronze, 0.012f, 5, V(10.65f, 0.02f, 2.5f), V(10.75f, 0.02f, 1.75f)); foreach (var x in new[] { -0.06f, 0, 0.06f }) b.Rod(Bronze, 0.008f, 4, V(10.75f + x * 0.3f, 0.02f, 1.76f), V(10.75f + x, 0.02f, 1.68f), V(10.77f + x, 0.02f, 1.52f));
            b.AltarFire(V(9, 1.352f, 0), 0.8f, 0.55f);
        });
        b.Thing("priest", () => b.HighPriest(V(5.2f, 0, -4.2f), 128));
        b.Thing("laver", () =>
        {
            b.Turned(Bronze, V(1.2f, 0, 0), 18, true, (0.62f, 0), (0.6f, 0.08f), (0.2f, 0.16f), (0.16f, 0.6f), (0.3f, 0.72f), (0.68f, 0.86f), (0.8f, 1.08f), (0.82f, 1.14f), (0.74f, 1.12f));
            b.Turned(new Look(Stuff.Water, Rgb(0xBFE3EE), 0.5f), V(1.2f, 1.09f, 0), 18, false, (0.76f, 0), (0, 0.001f));
        });
        // the tent: 30 x 10 x 10 cubits, upright boards overlaid with gold in silver sockets, four coverings
        const float e = -4.5f, w = -18f, th = 4.5f, s = 2.25f, veil = -13.5f;
        b.Thing("tent", () =>
        {
            for (var i = 0; i < 20; i++)
            {
                float x0 = w + i * 0.675f, x1 = x0 + 0.655f;
                foreach (var z in new[] { -1, 1 })
                {
                    b.Box(Gold with { Cell = 0.5f }, x0, 0.22f, z * s, x1, th, z * (s + 0.12f), "bt", false);
                    foreach (var k in new[] { 0, 0.3375f }) b.Box(Silver, x0 + k, 0, z * (s - 0.03f), x0 + k + 0.325f, 0.22f, z * (s + 0.15f), "b", false);   // two sockets under each board
                }
            }
            // at the back six boards and the two of the corners, doubled against the others (26:22-25)
            for (var i = 0; i < 8; i++)
            {
                var corner = i > 5; float z0 = corner ? (i == 6 ? -2.37f : 1.70f) : -2.025f + i * 0.675f, x0 = corner ? w - 0.10f : w;
                b.Box(Gold with { Cell = 0.5f }, x0 - (corner ? 0.07f : 0.10f), 0.22f, z0, x0, th, z0 + (corner ? 0.67f : 0.655f), "bt", false);
                foreach (var k in new[] { 0, 0.3375f }) b.Box(Silver, x0 - (corner ? 0.09f : 0.10f), 0, z0 + k, corner ? x0 : x0 + 0.03f, 0.22f, z0 + k + 0.325f, "b", false);
            }
            // five bars to each side in rings of gold, the middle one at half the height from end to end (26:26-29)
            foreach (var y in new[] { 0.75f, 1.5f, 2.25f, 3.0f, 3.75f })
            {
                foreach (var z in new[] { -1, 1 }) { b.Rod(Gold, 0.03f, 6, V(w, y, z * (s + 0.165f)), V(e, y, z * (s + 0.165f))); for (var i = 0; i < 20; i += 2) b.Box(Gold, w + 0.29f + i * 0.675f, y - 0.05f, z * (s + 0.12f), w + 0.35f + i * 0.675f, y + 0.05f, z * (s + 0.205f), "", false); }
                b.Rod(Gold, 0.03f, 6, V(w - 0.205f, y, -2.35f), V(w - 0.205f, y, 2.35f));
            }
            b.Block(w, s, e, s + 0.2f, 0, th); b.Block(w, -s - 0.2f, e, -s, 0, th); b.Block(w - 0.2f, -s, w, s, 0, th);
            Land2(b, w, -s, e, s);
        });
        b.Thing("covers", () => b.Roof(() =>
        {
            // inside: the linen with cherubim as the ceiling
            // curtains of four cubits, five as far as the veil; there fifty clasps of gold in loops of blue hold them to the other five (26:1-6, 26:33)
            for (var i = 0; i < 8; i++) { float x1 = e - i * 1.8f, x0 = MathF.Max(w, x1 - 1.8f); b.Shape(); b.Panel(new Look(Stuff.Veil, Rgb(0xF4ECE4), Cell: 0.5f), V(x0, th + 0.01f, -s), V(x1, th + 0.01f, -s), V(x1, th + 0.01f, s), V(x0, th + 0.01f, s), 2, (x1 - x0) / 1.8f); }
            for (var i = 0; i < 18; i++) { var z = -s + 0.125f + i * 0.25f; b.Box(Gold, veil - 0.12f, th - 0.02f, z - 0.02f, veil - 0.04f, th + 0.005f, z + 0.02f, "t", false); foreach (var x in new[] { -0.16f, -0.04f }) b.Box(new Look(Stuff.Plain, Rgb(0x34489A)), veil + x, th - 0.012f, z - 0.03f, veil + x + 0.04f, th + 0.006f, z + 0.03f, "t", false); }
            void Cover(Look look, float y, float side, float low, float back, float front)
            {
                b.Shape(); var d = side; float x0 = w - d, x1 = e + front;
                b.Flat(look, V(x0, y, -s - d), V(x0, y, s + d), V(x1, y, s + d), V(x1, y, -s - d));
                b.Cloth(look, V(x0, 0, s + d), V(x1, 0, s + d), low, y, 0.9f, 0.05f); b.Cloth(look, V(x1, 0, -s - d), V(x0, 0, -s - d), low, y, 0.9f, 0.05f);
                b.Cloth(look, V(x0, 0, -s - d), V(x0, 0, s + d), back, y, 0.9f, 0.05f);
            }
            // goat hair, a cubit longer on each side than the linen and so down to the ground, behind too; at the front the sixth curtain hangs over it doubled (26:7-13)
            var goat = new Look(Stuff.Goat, Rgb(0x8E7C70));
            Cover(goat, th + 0.06f, 0.26f, 0.03f, 0.03f, 0.42f); b.Cloth(goat, V(e + 0.42f, 0, s + 0.26f), V(e + 0.42f, 0, -s - 0.26f), th - 0.84f, th + 0.06f, 0.9f, 0.04f);
            Cover(new Look(Stuff.Hide, Rgb(0xB5483A)), th + 0.14f, 0.36f, 1.5f, 1.6f, 0.28f);
            Cover(new Look(Stuff.Hide, Rgb(0x5E6470)), th + 0.22f, 0.46f, 2.6f, 2.8f, 0.14f);
            foreach (var z in new[] { -1, 1 }) for (var i = 0; i < 7; i++) { var x = w + 0.6f + i * 2.1f; b.Rod(cord, 0.015f, 4, V(x, 2.6f, z * (s + 0.48f)), V(x, 0.08f, z * (s + 1.9f))); b.Rod(Bronze, 0.022f, 4, V(x, 0.17f, z * (s + 1.95f)), V(x, 0, z * (s + 1.86f))); }
        }));
        b.Thing("holy", () =>
        {
            foreach (var z in new[] { -2.05f, -1.03f, 0, 1.03f, 2.05f })
            {
                b.Turned(Gold, V(e, 0, z), 10, true, (0.085f, 0.18f), (0.085f, th)); b.Box(Bronze, e - 0.15f, 0, z - 0.15f, e + 0.15f, 0.18f, z + 0.15f, "b", false);
            }
            foreach (var (z0, z1) in new[] { (-2.2f, -1.1f), (-0.95f, -0.08f), (1.1f, 2.2f) }) { b.Cloth(Woven with { Cell = 0.5f }, V(e - 0.12f, 0, z0), V(e - 0.12f, 0, z1), 0.05f, th - 0.05f, 0.36f, 0.05f); b.Block(e - 0.18f, z0, e - 0.06f, z1, 0, th); }
            b.Cloth(Woven, V(e - 0.12f, 0, 0.10f), V(e - 0.12f, 0, 0.28f), 0.05f, th - 0.05f, 0.09f, 0.06f);
        });
        b.Thing("table", () => b.Table(V(-9.6f, 0, -1.65f), Gold, holy: true));
        b.Thing("lampstand", () =>
        {
            b.Lampstand(V(-9.6f, 0, 1.5f), light: 2.3f, reach: 12);
            // snuffers and trays of gold (25:38)
            b.Turned(Gold, V(-9.05f, 0, 1.75f), 12, false, (0.10f, 0.005f), (0.13f, 0.025f), (0.10f, 0.015f), (0, 0.014f)); foreach (var x in new[] { -0.012f, 0.012f }) b.Rod(Gold, 0.006f, 4, V(-9.13f, 0.035f, 1.75f + x * 2), V(-9.05f, 0.03f, 1.75f), V(-8.95f, 0.035f, 1.75f - x));
        });
        b.Thing("incense", () => b.Incense(V(-12.5f, 0, 0), poles: true));
        b.Thing("veil", () =>
        {
            foreach (var z in new[] { -1.95f, -0.65f, 0.65f, 1.95f }) { b.Turned(Gold, V(veil + 0.12f, 0, z), 10, false, (0.08f, 0.18f), (0.08f, th)); b.Box(Silver, veil - 0.02f, 0, z - 0.14f, veil + 0.26f, 0.18f, z + 0.14f, "b", false); }
            foreach (var i in new[] { 0, 1 }) b.Cloth(new Look(Stuff.Veil, Vector3.One, Cell: 0.35f), V(veil, 0, -s + i * s), V(veil, 0, i * s), 0.03f, th - 0.02f, 0.56f, 0.05f, 1, 2);
        });
        // the book of the law lies beside the ark (Deuteronomy 31:26)
        b.Thing("ark", () => { b.Ark(V(-16.1f, 0, 0), all: true); b.Scroll(V(-15.72f, 0.014f, -1.0f), 68); });
        b.Lamps.Add(new Lamp(V(-16.1f, 2.0f, 0), V(1.5f, 1.25f, 0.85f), 7));
        b.Puffs.Add(new Puff(PuffKind.Glow, V(-16.1f, 1.45f, 0), 2.3f, Rgb(0xFFE3A6), 0.55f, 0));
        // the cloud over the tent (Exodus 40:34-38)
        for (var i = 0; i < 26; i++)
        {
            var y = 6.5f + i * 0.95f; var a = i * 2.4f; var r = 0.5f + i * 0.045f;
            b.Puffs.Add(new Puff(PuffKind.Cloud, V(-16 + MathF.Cos(a) * r, y, MathF.Sin(a) * r), 3.4f + i * 0.14f, i % 3 == 0 ? Rgb(0xFFF6E6) : Rgb(0xE9EDF3), 0.55f, i * 0.17f));
        }

        b.See("gate", V(29, 0, 2.4f), V(20, 1.6f, 0.5f), V(hx, 2.75f, 0));
        b.See("court", V(19.5f, 0, 6.2f), V(-4, 2.3f, -1.5f), V(12, 2.8f, -hz), V(24, 0, 1.12f), V(20.5f, 0, 1.12f));
        b.See("altar", V(12.9f, 0, 3.0f), V(9.2f, 1.2f, 0), V(9, 2.9f, 0));
        b.See("priest", V(7.3f, 0, -2.6f), V(5.2f, 1.25f, -4.2f), V(5.2f, 2.2f, -4.2f), V(11.8f, 0, -2.4f));
        b.See("laver", V(3.7f, 0, 1.7f), V(1.2f, 0.9f, 0), V(1.2f, 1.7f, 0), V(5.5f, 0, -1.0f));
        b.See("covers", V(-1.2f, 0, 8.6f), V(-9.5f, 2.6f, 2), V(-10, 5.3f, 2.6f));
        b.See("holy", V(-1.0f, 0, 0.6f), V(-8, 2.2f, -0.1f), V(e, 3.3f, 0), V(0.5f, 0, 4.5f));
        b.See("table", V(-8.2f, 0, -0.1f), V(-9.7f, 0.75f, -1.7f), V(-9.6f, 1.45f, -1.65f), V(-4.5f, 0, 0.55f), V(-6.4f, 0, 0.3f));
        b.See("lampstand", V(-8.3f, 0, -0.3f), V(-9.7f, 1.1f, 1.6f), V(-9.6f, 2.1f, 1.5f));
        b.See("incense", V(-10.6f, 0, -0.35f), V(-12.6f, 1.1f, 0.05f), V(-12.5f, 1.75f, 0));
        b.See("veil", V(-10.4f, 0, 0.15f), V(-13.5f, 2.7f, -0.3f), V(veil, 3.3f, 0));
        b.See("ark", V(-13.95f, 0, 0.35f), V(-16.1f, 0.85f, 0), V(-16.1f, 1.9f, 0), V(-11.7f, 0, 1.15f), V(-13.2f, 0, 1.25f), V(-13.75f, 0, 1.25f));
        b.See("inside", V(-15.44f, 0, 0), V(-16.02f, 0.26f, 0), V(-15.74f, 0.46f, 0));
        return (Day, (V(20, 17, 21), 312, -33), 2.4f);
    }

    /// <summary>The bare ground inside the tent, a little higher so that it is lit on its own.</summary>
    static void Land2(RoomBuilder b, float x0, float z0, float x1, float z1) { b.Shape(); b.Flat(new Look(Stuff.Sand, Vector3.One, Cell: 0.25f), V(x0, 0.012f, z0), V(x0, 0.012f, z1), V(x1, 0.012f, z1), V(x1, 0.012f, z0)); }

    // ---- Solomon's temple (1 Kings 6-7, 2 Chronicles 3-4) -----------------------------------------------------------------

    static (Sky, (Vector3, float, float), float) Solomon(RoomBuilder b)
    {
        Land(b, new Look(Stuff.Rock, Rgb(0xE6DAC4)), -45, -32, 50, 32);
        const float f = 0.9f;   // the floor of the house
        b.Shape(); b.Flat(new Look(Stuff.Paving, Rgb(0xFFF1DC)), V(-36, 0.02f, -26), V(-36, 0.02f, 26), V(42, 0.02f, 26), V(42, 0.02f, -26));
        b.Thing("court", () =>
        {
            // three courses of hewn stone and one of cedar beams (1 Kings 6:36)
            void Wall(float x0, float z0, float x1, float z1)
            {
                b.Box(Stone, x0, 0, z0, x1, 2.2f, z1); b.Box(Cedar, x0 - 0.08f, 2.2f, z0 - 0.08f, x1 + 0.08f, 2.6f, z1 + 0.08f, "", false);
            }
            Wall(-37, -27, 43, -26); Wall(-37, 26, 43, 27); Wall(-37, -26, -36, 26); Wall(42, -26, 43, -3.4f); Wall(42, 3.4f, 43, 26);
            // doors overlaid with bronze (2 Chronicles 4:9), standing open
            foreach (var z in new[] { -1, 1 }) b.Box(Bronze, 38.9f, 0.04f, z * 2.5f, 41.4f, 3.95f, z * 2.6f, "", false);
            foreach (var z in new[] { -3.4f, 3.4f }) { b.Box(Stone, 41.4f, 0, z - 0.9f, 43.6f, 4.8f, z + 0.9f); b.Box(Bronze, 41.2f, 4.8f, z - 1.1f, 43.8f, 5.05f, z + 1.1f, "", false); }
            b.Box(Cedar, 41.7f, 4.0f, -2.5f, 43.3f, 4.6f, 2.5f, "", false);
        });
        // the platform on which Solomon knelt: five by five by three cubits (2 Chronicles 6:13)
        b.Thing("platform", () =>
        {
            b.Box(Bronze with { Cell = 0.3f }, 34.0f, 0, -1.125f, 36.25f, 1.35f, 1.125f); foreach (var y in new[] { 0.05f, 1.27f }) b.Box(Bronze, 33.96f, y, -1.165f, 36.29f, y + 0.07f, 1.165f, "", false);
        });
        // twenty by twenty by ten cubits (2 Chronicles 4:1)
        b.Thing("altar", () =>
        {
            b.Box(Bronze, 21.5f, 0, -4.5f, 30.5f, 1.5f, 4.5f); b.Box(Bronze, 22.2f, 1.5f, -3.8f, 29.8f, 3.0f, 3.8f); b.Box(Bronze, 22.9f, 3.0f, -3.1f, 29.1f, 4.5f, 3.1f);
            b.At(V(26, 0, 0), 0, () => b.Horns(Bronze, 3.1f, 4.5f, 0.7f));
            b.AltarFire(V(26, 4.5f, 0), 2.2f, 1.5f);
        });
        b.Thing("sea", () =>
        {
            // ten cubits across, five high, on twelve oxen, three to each side (1 Kings 7:23-26)
            const float x = 14.5f, z = 15f;
            for (var i = 0; i < 12; i++)
            {
                var side = i / 3 * 90; var k = (i % 3 - 1) * 1.25f; var (sn, cs) = MathF.SinCos(side * MathF.PI / 180);
                b.Animal(Bronze12, V(x + sn * 1.75f + cs * k, 0, z - cs * 1.75f + sn * k), side + (i % 3 - 1) * 14, true);
            }
            b.Turned(Bronze, V(x, 1.42f, z), 28, false, (0, 0), (1.3f, 0.02f), (1.85f, 0.40f), (2.02f, 1.1f), (2.02f, 1.75f), (2.20f, 2.17f), (2.25f, 2.25f), (2.175f, 2.24f), (1.95f, 2.0f));
            b.Turned(new Look(Stuff.Water, Rgb(0xBFE3EE), 0.5f), V(x, 3.43f, z), 28, false, (1.96f, 0), (0, 0.001f));
            // under the brim two rows of knobs, ten to a cubit all around: three hundred in each (7:24)
            b.Band(Bronze with { Stuff = Stuff.Knobs }, V(x, 0, z), 2.045f, 2.84f, 2.97f, 30, 30);
            b.Pillar(x, z, 2.9f, 0, 4);
        });
        b.Thing("lavers", () =>
        {
            foreach (var side in new[] { -1, 1 })
                for (var i = 0; i < 5; i++)
                {
                    float x = 5.5f - i * 6.2f, z = side * 15.2f; if (side > 0 && i == 0) x = 3.5f;
                    // four by four by three cubits, on wheels of a cubit and a half, with carved panels, a round band on top and a basin of four cubits (7:27-38)
                    b.Box(Bronze, x - 0.9f, 0.40f, z - 0.9f, x + 0.9f, 1.75f, z + 0.9f, "", false);
                    var carved = Bronze with { Stuff = Stuff.Carved, Cell = 0.5f }; const float q = 0.915f, m = 0.78f, y0 = 0.62f, y1 = 1.66f;
                    b.Shape(); b.Panel(carved, V(x - m, y1, z + q), V(x - m, y0, z + q), V(x + m, y0, z + q), V(x + m, y1, z + q)); b.Panel(carved, V(x + m, y1, z - q), V(x + m, y0, z - q), V(x - m, y0, z - q), V(x - m, y1, z - q));
                    b.Panel(carved, V(x + q, y1, z + m), V(x + q, y0, z + m), V(x + q, y0, z - m), V(x + q, y1, z - m)); b.Panel(carved, V(x - q, y1, z - m), V(x - q, y0, z - m), V(x - q, y0, z + m), V(x - q, y1, z + m));
                    foreach (var dx in new[] { -1, 1 }) foreach (var dz in new[] { -1, 1 }) b.Rod(Bronze, 0.04f, 6, V(x + dx * 0.88f, 1.55f, z + dz * 0.88f), V(x + dx * 1.04f, 1.60f, z + dz * 1.04f), V(x + dx * 1.04f, 1.80f, z + dz * 1.04f), V(x + dx * 0.70f, 1.98f, z + dz * 0.70f));
                    foreach (var dz in new[] { -0.97f, 0.97f }) foreach (var dx in new[] { -0.52f, 0.52f }) Wheel(b, V(x + dx, 0.3375f, z + dz));
                    b.Turned(Bronze, V(x, 1.75f, z), 16, false, (0.3375f, 0), (0.3375f, 0.225f), (0.85f, 0.50f), (0.90f, 0.78f), (0.84f, 0.75f)); b.Turned(new Look(Stuff.Water, Rgb(0xBFE3EE), 0.5f), V(x, 2.47f, z), 16, false, (0.85f, 0), (0, 0.001f));
                    b.Block(x - 0.95f, z - 1, x + 0.95f, z + 1, 0, 2.5f);
                }
        });
        // the house: 60 x 20 x 30 cubits inside, the porch 10 cubits deep before it
        const float hz = 4.5f, wall = 1.2f, e = 4.5f, deb = -13.5f, w = -22.5f, top = f + 13.5f, porch = e + wall + 4.5f;
        var gold = GoldWall with { Cell = 1.2f }; var plain = Gold with { Cell = 1.2f }; var floor = new Look(Stuff.Planks, new Vector3(1.36f, 1.46f, 0.98f), 0.6f);   // boards overlaid with gold (6:15, 6:30)
        b.Thing("house", () =>
        {
            b.Box(Stone, w - wall - 3.4f, 0, -hz - wall - 3.4f, porch + 0.6f, f - 0.02f, hz + wall + 3.4f, "b", false);
            b.Floor(w - wall - 3.4f, -hz - wall - 3.4f, porch + 0.6f, hz + wall + 3.4f, f);
            b.Steps(Stone, porch + 0.6f, -5, porch + 3.0f, 5, 0, f, 5, falling: true);
            foreach (var z in new[] { -1, 1 }) b.Box(Stone, w - wall, f, z * hz, porch, top + 0.7f, z * (hz + wall));
            b.Box(Stone, w - wall, f, -hz, w, top + 0.7f, hz);
            // the wall between porch and hall, with its door
            foreach (var z in new[] { -1, 1 }) b.Box(Stone, e, f, z * 2.25f, e + wall, top, z * hz);
            b.Box(Stone, e, f + 6.2f, -2.25f, e + wall, top, 2.25f, "");
            // chambers in three stories of five cubits around it; the upper ones are wider inwards, where the wall of the house steps back (1 Kings 6:5-10)
            for (var k = 0; k < 3; k++)
            {
                const float o = 3.2f; float y0 = f + k * 2.25f, y1 = y0 + 2.25f;
                foreach (var z in new[] { -1, 1 }) b.Box(Stone with { Tint = Rgb(0xF3E8D6) }, w - wall - o, y0, z * (hz + wall), e + wall, y1, z * (hz + wall + o), k == 2 ? "b" : "bt");
                b.Box(Stone with { Tint = Rgb(0xF3E8D6) }, w - wall - o, y0, -hz - wall, w - wall, y1, hz + wall, k == 2 ? "b" : "bt");
            }
            // the entrance to them on the south side (6:8)
            const float side = hz + wall + 3.2f;
            b.Box(new Look(Stuff.Plain, Rgb(0x2D241E)), -9.5f, f, side, -8.5f, f + 1.9f, side + 0.015f, "b", false); foreach (var (x0, x1, y0, y1) in new[] { (-9.66f, -9.5f, 0f, 2.05f), (-8.5f, -8.34f, 0f, 2.05f), (-9.5f, -8.5f, 1.9f, 2.05f) }) b.Box(Cedar, x0, f + y0, side, x1, f + y1, side + 0.06f, "", false);
            b.Steps(Stone, -10, side + 0.2f, -8, side + 1.7f, 0, f, 5, alongZ: true, falling: true);
            foreach (var z in new[] { -1, 1 }) for (var i = 0; i < 6; i++) { float x = deb + 1.5f + i * 2.8f; b.Box(new Look(Stuff.Plain, Rgb(0x2D241E)), x, top - 3.2f, z * (hz + wall), x + 1.0f, top - 1.6f, z * (hz + wall + 0.015f), "b", false); }
        });
        b.Roof(() =>
        {
            b.Box(Cedar, w - wall, top, -hz - wall, porch, top + 0.5f, hz + wall, "", false);
            b.Box(Stone, w - wall - 0.2f, top + 0.5f, -hz - wall - 0.2f, porch + 0.2f, top + 1.1f, hz + wall + 0.2f, "b", false);
        });
        b.Thing("pillars", () =>
        {
            // eighteen cubits high and twelve around, capitals of five with nets of seven chains, two rows of a hundred pomegranates each, and lilies (1 Kings 7:15-22, 7:42)
            foreach (var z in new[] { -3.3f, 3.3f })
            {
                b.Turned(Bronze, V(porch + 0.1f, f, z), 24, true, (0.86f, 0), (0.86f, 8.1f));
                b.Turned(Bronze, V(porch + 0.1f, f + 8.1f, z), 24, false, (0.92f, 0), (0.92f, 0.12f), (1.06f, 0.35f), (1.06f, 0.75f), (0.84f, 1.05f), (0.90f, 1.55f), (1.28f, 2.25f), (0.92f, 2.15f));
                var cap = V(porch + 0.1f, f + 8.1f, z);
                b.Band(Bronze with { Stuff = Stuff.Net }, cap, 1.085f, 0.37f, 0.73f, 24, 24); foreach (var y in new[] { 0.25f, 0.73f }) b.Band(Bronze with { Stuff = Stuff.Knobs }, cap, 1.10f, y, y + 0.12f, 20, 10, 0.5f);
            }
        });
        b.Thing("porch", () =>
        {
            b.Shape(); b.Panel(floor, V(e, f, -hz), V(e, f, hz), V(porch, f, hz), V(porch, f, -hz), 2, 4);
            foreach (var z in new[] { -1, 1 }) Lining(b, gold, z > 0 ? V(porch, f, hz - 0.02f) : V(e + wall, f, -hz + 0.02f), z > 0 ? V(e + wall, f, hz - 0.02f) : V(porch, f, -hz + 0.02f), 13.5f);
            foreach (var z in new[] { -1, 1 }) b.Box(plain, e + wall, f, z * 2.25f, e + wall + 0.02f, top, z * hz, "b", false); b.Box(plain, e + wall, f + 6.2f, -2.25f, e + wall + 0.02f, top, 2.25f, "", false);   // gold inside (2 Chronicles 3:4)
            // two doors of cypress, each of two folding panels, with cherubim, palms and flowers in gold, standing open between posts of olive wood (6:33-35)
            foreach (var z in new[] { -1, 1 })
            {
                Leaf(b, gold, V(e + wall + 0.05f, f + 0.03f, z * 2.27f), V(e + wall + 1.15f, f + 0.03f, z * 2.36f), 6.05f, 0.05f); Leaf(b, gold, V(e + wall + 1.15f, f + 0.03f, z * 2.46f), V(e + wall + 0.05f, f + 0.03f, z * 2.55f), 6.05f, 0.05f);
                b.Box(olive, e - 0.03f, f, z * 2.13f, e + wall + 0.06f, f + 6.2f, z * 2.25f, "b", false);
            }
            b.Roof(() => { b.Shape(); b.Panel(plain, V(e, top - 0.01f, -hz), V(porch, top - 0.01f, -hz), V(porch, top - 0.01f, hz), V(e, top - 0.01f, hz), 4, 2); });
        });
        b.Thing("hall", () =>
        {
            b.Shape(); b.Panel(floor, V(deb, f, -hz), V(deb, f, hz), V(e, f, hz), V(e, f, -hz), 5, 4);
            b.Shape(); b.Panel(floor, V(e, f + 0.004f, -2.25f), V(e, f + 0.004f, 2.25f), V(e + wall, f + 0.004f, 2.25f), V(e + wall, f + 0.004f, -2.25f), 1, 2);
            Lining(b, gold, V(e, f, hz - 0.02f), V(deb, f, hz - 0.02f), 13.5f); Lining(b, gold, V(deb, f, -hz + 0.02f), V(e, f, -hz + 0.02f), 13.5f);
            foreach (var z in new[] { -1, 1 }) for (var i = 0; i < 5; i++)
                { float x = deb + 2 + i * 3.3f; b.Shape(); var y = top - 3.4f; var win = new Look(Stuff.Glow, Rgb(0xFFF2D6), Glow: 1); if (z > 0) b.Panel(win, V(x + 0.9f, y + 1.7f, hz - 0.04f), V(x + 0.9f, y, hz - 0.04f), V(x, y, hz - 0.04f), V(x, y + 1.7f, hz - 0.04f)); else b.Panel(win, V(x, y + 1.7f, -hz + 0.04f), V(x, y, -hz + 0.04f), V(x + 0.9f, y, -hz + 0.04f), V(x + 0.9f, y + 1.7f, -hz + 0.04f)); }
            b.Roof(() => { b.Shape(); b.Panel(plain, V(w, top - 0.01f, -hz), V(e, top - 0.01f, -hz), V(e, top - 0.01f, hz), V(w, top - 0.01f, hz), 12, 4); for (var i = 0; i < 8; i++) b.Box(plain, deb + 0.9f + i * 2.25f, top - 0.35f, -hz, deb + 1.25f + i * 2.25f, top - 0.02f, hz, "ns", false); });   // the beams too (2 Chronicles 3:7)
            // no stone was to be seen (6:18), so gold over the door too
            foreach (var z in new[] { -1, 1 }) b.Box(plain, e - 0.02f, f, z * 2.25f, e, top, z * hz, "b", false); b.Box(plain, e - 0.02f, f + 6.2f, -2.25f, e, top, 2.25f, "", false); b.Box(plain, e - 0.02f, f + 6.18f, -2.25f, e + wall, f + 6.2f, 2.25f, "t", false);
            // precious stones for beauty (2 Chronicles 3:6)
            uint[] gems = [0x274E9C, 0xB3242E, 0x2E8B57, 0xCFE6EE, 0x7A3E9D, 0xE3A03A];
            for (var i = 0; i < 9; i++) foreach (var z in new[] { -1, 1 }) for (var k = 1; k < 3; k++) b.Ball(new Look(Stuff.Plain, Rgb(gems[(i + k * 2 + (z > 0 ? 3 : 0)) % 6]), 0.8f), V(Math.Clamp(deb + i * 2.25f, deb + 0.1f, e - 0.1f), f + k * 2.25f, z * (hz - 0.03f)), V(0.075f, 0.075f, 0.035f), 8);
        });
        for (var i = 0; i < 3; i++) b.Lamps.Add(new Lamp(V(deb + 3 + i * 6, top - 3, 0), V(0.9f, 0.8f, 0.62f), 14));
        b.Thing("lampstands", () => { for (var i = 0; i < 5; i++) foreach (var z in new[] { -1, 1 }) b.Lampstand(V(deb + 2.4f + i * 3.1f, f, z * 3.4f), 2.1f, 0, 0.75f, 6.5f, 6); });
        // ten tables, five on each side (2 Chronicles 4:8, 4:19), between the lampstands
        b.Thing("table", () => { for (var i = 0; i < 5; i++) foreach (var z in new[] { -1, 1 }) b.Table(V(deb + 3.95f + i * 3.1f, f, z * 3.4f), Gold); b.Incense(V(deb + 1.9f, f, 0), 0.55f, 1.0f); });
        // the inner room: a cube of twenty cubits
        const float dt = f + 9;
        b.Thing("inner", () =>
        {
            foreach (var z in new[] { -1, 1 }) b.Box(gold, deb - 0.5f, f, z * 1.6f, deb, top, z * hz, "bt");
            b.Box(gold, deb - 0.5f, f + 5.4f, -1.6f, deb, top, 1.6f, "t");
            // doors and posts of olive wood, the doors overlaid with gold (6:31-32); chains of gold drawn across before the room (6:21)
            foreach (var z in new[] { -1, 1 }) { Leaf(b, gold, V(deb, f + 0.03f, z * 1.62f), V(deb + 1.5f, f + 0.03f, z * 1.72f), 5.27f, 0.05f); b.Box(olive, deb - 0.53f, f, z * 1.5f, deb + 0.03f, f + 5.4f, z * 1.6f, "b", false); }
            for (var k = 0; k < 2; k++) b.Rod(Gold, 0.028f, 6, [.. Enumerable.Range(0, 17).Select(i => V(deb + 0.10f + k * 0.03f, f + 7.0f - k * 0.45f - MathF.Sin(i * MathF.PI / 16) * (0.7f + k * 0.1f) + (i % 2) * 0.05f, -hz + 0.05f + i * (hz - 0.05f) / 8))]);
            foreach (var z in new[] { -1, 1 }) b.Cloth(new Look(Stuff.Veil, Vector3.One, Cell: 0.35f), V(deb - 0.62f, 0, z * 1.75f), V(deb - 0.62f, 0, z * 1.05f), f + 0.03f, f + 5.4f, 0.24f, 0.09f, 1, 2);
        });
        b.Thing("cherubim", () =>
        {
            b.Shape(); b.Panel(floor, V(w, f, -hz), V(w, f, hz), V(deb, f, hz), V(deb, f, -hz), 2, 2);
            Lining(b, gold, V(deb - 0.5f, f, hz - 0.02f), V(w, f, hz - 0.02f), 9); Lining(b, gold, V(w + 0.02f, f, hz), V(w + 0.02f, f, -hz), 9); Lining(b, gold, V(w, f, -hz + 0.02f), V(deb - 0.5f, f, -hz + 0.02f), 9);
            b.Roof(() => { b.Shape(); b.Panel(gold, V(w, dt, -hz), V(deb - 0.5f, dt, -hz), V(deb - 0.5f, dt, hz), V(w, dt, hz), 4, 4); });
            foreach (var z in new[] { -1, 1 }) { b.At(V(-19.2f, f, z * 2.25f), 90, () => b.Cherub(Gold), 4.5f); b.Pillar(-19.2f, z * 2.25f, 0.6f, f, f + 4); }
        });
        b.Thing("ark", () => b.Ark(V(-18.9f, f, 0), all: false));
        b.Lamps.Add(new Lamp(V(-15.6f, f + 5.5f, 0), V(1.5f, 1.2f, 0.75f), 11)); b.Lamps.Add(new Lamp(V(-17.0f, f + 1.9f, 0), V(0.7f, 0.58f, 0.4f), 5));
        b.Puffs.Add(new Puff(PuffKind.Glow, V(-18.9f, f + 1.4f, 0), 2.6f, Rgb(0xFFE3A6), 0.5f, 0));
        b.Thing("priest", () => { b.Person(V(19, 0, -5.2f), 100, Linen, Linen, Linen); b.Person(V(12, 0, 9.5f), 190, Linen, Linen, Linen); b.Person(V(31.6f, 0, 2.6f), 280, Linen, Linen, Linen); });

        b.See("court", V(46.5f, 0, 0), V(20, 5.5f, -1), V(42.5f, 5.5f, 0));
        b.See("platform", V(38.6f, 0, 2.6f), V(33.5f, 1.3f, -0.4f), V(35.1f, 2.1f, 0), V(41, 0, 0));
        b.See("altar", V(33.0f, 0, 9.4f), V(26, 3, 0), V(26, 7.2f, 0));
        b.See("sea", V(20.4f, 0, 11.2f), V(14.5f, 2.1f, 15), V(14.5f, 4.6f, 15), V(31.5f, 0, 9));
        b.See("lavers", V(9.2f, 0, 12.2f), V(-3, 1.4f, 15.6f), V(3.5f, 3.2f, 15.2f), V(18.5f, 0, 10), V(12.0f, 0, 10.8f));
        b.See("house", V(18.6f, 0, 7.6f), V(0, 6.8f, 0), V(porch, 13, 0), V(12.6f, 0, 8.4f));
        b.See("pillars", V(14.6f, 0, 0), V(8.6f, 5.6f, -2.0f), V(porch, 11.8f, -3.3f), V(16.4f, 0, 3));
        b.See("hall", V(3.6f, f, 0), V(-12, 3.6f, 0), V(-2, 6.5f, 0), V(9.0f, f, 0));
        b.See("table", V(-1.5f, f, -1.3f), V(-3.5f, 1.5f, -3.5f), V(-3.35f, 2.5f, -3.4f));
        b.See("lampstands", V(-5.6f, f, -0.4f), V(-9, 2.2f, 3.6f), V(-8, 3.6f, 3.4f));
        b.See("inner", V(-8.6f, f, 0.5f), V(-13.5f, 3.6f, 0), V(deb, 6.8f, 0));
        b.See("cherubim", V(-14.4f, f, 0.3f), V(-19.3f, 3.6f, -0.3f), V(-19.2f, 5.9f, -2.25f), V(-10.6f, f, 1.0f), V(-12.6f, f, 0.95f));
        b.See("ark", V(-16.5f, f, 0.45f), V(-18.9f, 1.7f, 0), V(-18.9f, 2.8f, 0));
        b.See("inside", V(-18.24f, f, 0), V(-18.82f, f + 0.26f, 0), V(-18.54f, f + 0.46f, 0));
        return (Day with { Hills = Rgb(0x9FA37E), HillHeight = 0.07f }, (V(38, 30, 34), 312, -34), 3.4f);
    }

    static void Wheel(RoomBuilder b, Vector3 at)
    {
        var rim = Enumerable.Range(0, 13).Select(i => at + V(MathF.Cos(i * MathF.Tau / 12) * 0.2925f, MathF.Sin(i * MathF.Tau / 12) * 0.2925f, 0)).ToArray();
        b.Rod(Bronze, 0.045f, 5, rim);
        for (var i = 0; i < 3; i++) { var d = V(MathF.Cos(i * MathF.PI / 3), MathF.Sin(i * MathF.PI / 3), 0) * 0.2925f; b.Rod(Bronze, 0.022f, 4, at - d, at + d); }
    }

    static readonly Look olive = new(Stuff.Planks, new Vector3(1.15f, 1.2f, 1.05f));

    /// <summary>A carved panel of a door from one lower corner to the other, seen from both sides.</summary>
    static void Leaf(RoomBuilder b, Look look, Vector3 from, Vector3 to, float height, float thick)
    {
        var side = Vector3.Normalize(Vector3.Cross(to - from, Vector3.UnitY)) * (thick / 2); var up = V(0, height, 0); var down = MathF.Max(1, MathF.Round(height / (to - from).Length()));
        b.Shape(); b.Panel(look, from + side + up, from + side, to + side, to + side + up, 1, down); b.Panel(look, to - side + up, to - side, from - side, from - side + up, 1, down);
        b.Flat(Gold, from - side + up, from - side, from + side, from + side + up); b.Flat(Gold, to + side + up, to + side, to - side, to - side + up); b.Flat(Gold, from + side + up, to + side + up, to - side + up, from - side + up);
    }

    /// <summary>The inside of a wall, as one stands before it from the left to the right: carved panels in rows.</summary>
    static void Lining(RoomBuilder b, Look look, Vector3 left, Vector3 right, float height, float panel = 2.25f)
    {
        b.Shape();
        var run = (right - left).Length(); var n = MathF.Max(1, MathF.Round(run / panel)); var m = MathF.Max(1, MathF.Round(height / panel)); var up = V(0, height, 0);
        b.Panel(look, left + up, left, right, right + up, n, m);
    }
}
