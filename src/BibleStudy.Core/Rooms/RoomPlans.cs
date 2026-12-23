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
        const float hx = 22.5f, hz = 11.25f, h = 2.25f;
        void Post(float x, float z)
        {
            b.Box(Bronze, x - 0.13f, 0, z - 0.13f, x + 0.13f, 0.14f, z + 0.13f, "b", false);
            b.Turned(Wood, V(x, 0, z), 8, false, (0.06f, 0.14f), (0.06f, h + 0.02f));
            b.Turned(Silver, V(x, h, z), 8, false, (0.065f, 0), (0.095f, 0.05f), (0.085f, 0.13f), (0, 0.17f));
        }
        void Fence(float x0, float z0, float x1, float z1, int n)
        {
            var (a, c) = (V(x0, 0, z0), V(x1, 0, z1));
            for (var i = 0; i < n; i++) { b.Cloth(Linen with { Cell = 1 }, Vector3.Lerp(a, c, (i + 0.03f) / n), Vector3.Lerp(a, c, (i + 0.97f) / n), 0.06f, h - 0.03f, 0.55f, 0.035f); b.Rod(Silver, 0.018f, 6, Vector3.Lerp(a, c, (float)i / n) + V(0, h, 0), Vector3.Lerp(a, c, (i + 1f) / n) + V(0, h, 0)); }
            b.Block(Math.Min(x0, x1) - 0.08f, Math.Min(z0, z1) - 0.08f, Math.Max(x0, x1) + 0.08f, Math.Max(z0, z1) + 0.08f, 0, h);
        }
        b.Thing("court", () =>
        {
            for (var i = 0; i <= 20; i++) { Post(-hx + i * 2.25f, -hz); Post(-hx + i * 2.25f, hz); }
            for (var i = 1; i < 10; i++) { Post(-hx, -hz + i * 2.25f); if (i is < 4 or > 6) Post(hx, -hz + i * 2.25f); }
            Fence(-hx, -hz, hx, -hz, 20); Fence(-hx, hz, hx, hz, 20); Fence(-hx, -hz, -hx, hz, 10); Fence(hx, -hz, hx, -4.5f, 3); Fence(hx, 4.5f, hx, hz, 3);
        });
        b.Thing("gate", () =>
        {
            foreach (var z in new[] { -4.5f, -1.5f, 1.5f, 4.5f }) { Post(hx, z); b.Pillar(hx, z, 0.08f, 0, h); }
            foreach (var (z0, z1) in new[] { (-4.4f, -1.55f), (1.55f, 4.4f) }) { b.Cloth(Woven with { Cell = 0.5f }, V(hx, 0, z0), V(hx, 0, z1), 0.06f, h - 0.03f, 0.4f, 0.05f); b.Block(hx - 0.06f, z0, hx + 0.06f, z1, 0, h); }
            foreach (var s in new[] { -1, 1 }) b.Cloth(Woven, V(hx, 0, s * 1.42f), V(hx, 0, s * 1.0f), 0.06f, h - 0.03f, 0.11f, 0.07f);
            b.Rod(Silver, 0.02f, 6, V(hx, h, -4.5f), V(hx, h, 4.5f));
        });
        // the altar of burnt offering: 5 x 5 x 3 cubits, bronze, a grating, horns, poles
        b.Thing("altar", () =>
        {
            b.Box(Bronze with { Cell = 0.25f }, 7.9f, 0, -1.12f, 10.1f, 1.35f, 1.12f);
            b.Box(Bronze, 7.8f, 0.60f, -1.22f, 10.2f, 0.68f, 1.22f, "", false);
            b.Box(Bronze, 7.84f, 1.27f, -1.18f, 10.16f, 1.36f, 1.18f, "", false);
            for (var i = 0; i <= 10; i++) { var t = -1.1f + i * 0.22f; b.Rod(Bronze, 0.013f, 5, V(9 + t, 0.05f, 1.16f), V(9 + t, 0.62f, 1.16f)); b.Rod(Bronze, 0.013f, 5, V(10.13f, 0.05f, t), V(10.13f, 0.62f, t)); }
            for (var i = 1; i < 4; i++) { b.Rod(Bronze, 0.013f, 5, V(7.9f, i * 0.15f, 1.16f), V(10.13f, i * 0.15f, 1.16f)); b.Rod(Bronze, 0.013f, 5, V(10.13f, i * 0.15f, -1.12f), V(10.13f, i * 0.15f, 1.16f)); }
            b.At(V(9, 0, 0), 0, () => b.Horns(Bronze, 1.16f, 1.36f, 0.26f));
            foreach (var z in new[] { -1.3f, 1.3f }) b.Rod(Bronze, 0.04f, 8, V(7.1f, 0.78f, z), V(10.9f, 0.78f, z));
            b.AltarFire(V(9, 1.36f, 0), 0.8f, 0.55f);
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
                foreach (var z in new[] { -1, 1 }) { b.Box(Gold with { Cell = 0.5f }, x0, 0.22f, z * s, x1, th, z * (s + 0.12f), "bt", false); b.Box(Silver, x0, 0, z * (s - 0.03f), x1, 0.22f, z * (s + 0.15f), "b", false); }
            }
            // eight at the back, the two of the corners among them (26:22-25)
            for (var i = 0; i < 8; i++) { var z0 = -2.4f + i * 0.6f; b.Box(Gold with { Cell = 0.5f }, w - 0.12f, 0.22f, z0, w, th, z0 + 0.585f, "bt", false); b.Box(Silver, w - 0.15f, 0, z0, w + 0.03f, 0.22f, z0 + 0.585f, "b", false); }
            // five bars to each side (26:26-28)
            foreach (var y in new[] { 0.75f, 1.5f, 2.25f, 3.0f, 3.75f }) { foreach (var z in new[] { -1, 1 }) b.Rod(Gold, 0.035f, 6, V(w, y, z * (s + 0.17f)), V(e, y, z * (s + 0.17f))); b.Rod(Gold, 0.035f, 6, V(w - 0.17f, y, -2.35f), V(w - 0.17f, y, 2.35f)); }
            b.Block(w, s, e, s + 0.2f, 0, th); b.Block(w, -s - 0.2f, e, -s, 0, th); b.Block(w - 0.2f, -s, w, s, 0, th);
            Land2(b, w, -s, e, s);
        });
        b.Thing("covers", () => b.Roof(() =>
        {
            // inside: the linen with cherubim as the ceiling
            for (var i = 0; i < 6; i++) { var x0 = w + i * 2.25f; b.Shape(); b.Panel(new Look(Stuff.Veil, Rgb(0xF4ECE4), Cell: 0.5f), V(x0, th + 0.01f, -s), V(x0 + 2.25f, th + 0.01f, -s), V(x0 + 2.25f, th + 0.01f, s), V(x0, th + 0.01f, s), 2, 1); }
            void Cover(Look look, float y, float side, float low, float back, float front)
            {
                b.Shape(); var d = side; float x0 = w - d, x1 = e + front;
                b.Flat(look, V(x0, y, -s - d), V(x0, y, s + d), V(x1, y, s + d), V(x1, y, -s - d));
                b.Cloth(look, V(x0, 0, s + d), V(x1, 0, s + d), low, y, 0.9f, 0.05f); b.Cloth(look, V(x1, 0, -s - d), V(x0, 0, -s - d), low, y, 0.9f, 0.05f);
                b.Cloth(look, V(x0, 0, -s - d), V(x0, 0, s + d), back, y, 0.9f, 0.05f);
            }
            Cover(new Look(Stuff.Goat, Rgb(0xD8CEC0)), th + 0.06f, 0.26f, 0.45f, 0.5f, 0.42f);
            Cover(new Look(Stuff.Hide, Rgb(0xB5483A)), th + 0.14f, 0.36f, 1.5f, 1.6f, 0.28f);
            Cover(new Look(Stuff.Hide, Rgb(0x5E6470)), th + 0.22f, 0.46f, 2.6f, 2.8f, 0.14f);
            foreach (var z in new[] { -1, 1 }) for (var i = 0; i < 7; i++) b.Rod(new Look(Stuff.Plain, Rgb(0xC9B48F)), 0.015f, 4, V(w + 0.6f + i * 2.1f, 2.6f, z * (s + 0.48f)), V(w + 0.6f + i * 2.1f, 0.02f, z * (s + 1.9f)));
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
        b.Thing("table", () => { b.Table(V(-9.6f, 0, -1.65f), Gold); foreach (var z in new[] { -1.88f, -1.42f }) b.Rod(Gold, 0.02f, 6, V(-10.5f, 0.52f, z), V(-8.7f, 0.52f, z)); });
        b.Thing("lampstand", () => b.Lampstand(V(-9.6f, 0, 1.5f), light: 2.3f, reach: 12));
        b.Thing("incense", () => b.Incense(V(-12.5f, 0, 0)));
        b.Thing("veil", () =>
        {
            foreach (var z in new[] { -1.95f, -0.65f, 0.65f, 1.95f }) { b.Turned(Gold, V(veil + 0.12f, 0, z), 10, false, (0.08f, 0.18f), (0.08f, th)); b.Box(Silver, veil - 0.02f, 0, z - 0.14f, veil + 0.26f, 0.18f, z + 0.14f, "b", false); }
            foreach (var i in new[] { 0, 1 }) b.Cloth(new Look(Stuff.Veil, Vector3.One, Cell: 0.35f), V(veil, 0, -s + i * s), V(veil, 0, i * s), 0.03f, th - 0.02f, 0.56f, 0.05f, 1, 2);
        });
        b.Thing("ark", () => b.Ark(V(-16.1f, 0, 0), all: true));
        b.Lamps.Add(new Lamp(V(-16.1f, 2.0f, 0), V(1.5f, 1.25f, 0.85f), 7));
        b.Puffs.Add(new Puff(PuffKind.Glow, V(-16.1f, 1.45f, 0), 2.3f, Rgb(0xFFE3A6), 0.55f, 0));
        // the cloud over the tent (Exodus 40:34-38)
        for (var i = 0; i < 26; i++)
        {
            var y = 6.5f + i * 0.95f; var a = i * 2.4f; var r = 0.5f + i * 0.045f;
            b.Puffs.Add(new Puff(PuffKind.Cloud, V(-16 + MathF.Cos(a) * r, y, MathF.Sin(a) * r), 3.4f + i * 0.14f, i % 3 == 0 ? Rgb(0xFFF6E6) : Rgb(0xE9EDF3), 0.55f, i * 0.17f));
        }

        b.See("gate", V(29, 0, 2.2f), V(20, 1.7f, 0), V(hx, 2.75f, 0));
        b.See("court", V(19.5f, 0, 6.2f), V(-4, 2.3f, -1.5f), V(12, 2.8f, -hz), V(24, 0, 0), V(20.5f, 0, 0.6f));
        b.See("altar", V(12.9f, 0, 3.0f), V(9.2f, 1.2f, 0), V(9, 2.9f, 0));
        b.See("priest", V(7.3f, 0, -2.6f), V(5.2f, 1.25f, -4.2f), V(5.2f, 2.2f, -4.2f), V(11.8f, 0, -2.4f));
        b.See("laver", V(3.7f, 0, 1.7f), V(1.2f, 0.9f, 0), V(1.2f, 1.7f, 0), V(5.5f, 0, -1.0f));
        b.See("covers", V(-1.2f, 0, 8.6f), V(-9.5f, 2.6f, 2), V(-10, 5.3f, 2.6f));
        b.See("holy", V(-1.0f, 0, 0.6f), V(-8, 2.2f, -0.1f), V(e, 4.0f, 0), V(0.5f, 0, 4.5f));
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
            foreach (var z in new[] { -3.4f, 3.4f }) { b.Box(Stone, 41.4f, 0, z - 0.9f, 43.6f, 4.8f, z + 0.9f); b.Box(Bronze, 41.2f, 4.8f, z - 1.1f, 43.8f, 5.05f, z + 1.1f, "", false); }
            b.Box(Cedar, 41.7f, 4.0f, -2.5f, 43.3f, 4.6f, 2.5f, "", false);
        });
        b.Thing("altar", () =>
        {
            b.Box(Bronze, 21.5f, 0, -4.5f, 30.5f, 1.4f, 4.5f); b.Box(Bronze, 22.2f, 1.4f, -3.8f, 29.8f, 2.9f, 3.8f); b.Box(Bronze, 22.9f, 2.9f, -3.1f, 29.1f, 4.4f, 3.1f);
            b.At(V(26, 0, 0), 0, () => b.Horns(Bronze, 3.1f, 4.4f, 0.7f));
            b.AltarFire(V(26, 4.4f, 0), 2.2f, 1.5f);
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
            b.Turned(Bronze, V(x, 1.42f, z), 28, false, (0, 0), (1.3f, 0.02f), (1.95f, 0.45f), (2.12f, 1.2f), (2.1f, 1.85f), (2.32f, 2.2f), (2.36f, 2.28f), (2.1f, 2.2f), (2.05f, 2.0f));
            b.Turned(new Look(Stuff.Water, Rgb(0xBFE3EE), 0.5f), V(x, 3.45f, z), 28, false, (2.1f, 0), (0, 0.001f));
            for (var i = 0; i < 28; i++) { var a = i * MathF.Tau / 28; b.Ball(Bronze, V(x + MathF.Cos(a) * 2.15f, 3.2f, z + MathF.Sin(a) * 2.15f), V(0.08f, 0.10f, 0.08f), 6); }
            b.Pillar(x, z, 2.9f, 0, 4);
        });
        b.Thing("lavers", () =>
        {
            foreach (var side in new[] { -1, 1 })
                for (var i = 0; i < 5; i++)
                {
                    float x = 5.5f - i * 6.2f, z = side * 15.2f; if (side > 0 && i == 0) x = 3.5f;
                    b.Box(Bronze, x - 0.9f, 0.55f, z - 0.9f, x + 0.9f, 1.75f, z + 0.9f, "", false);
                    foreach (var dz in new[] { -0.95f, 0.95f }) foreach (var dx in new[] { -0.55f, 0.55f }) Wheel(b, V(x + dx, 0.36f, z + dz));
                    b.Turned(Bronze, V(x, 1.75f, z), 16, false, (0.35f, 0), (0.4f, 0.25f), (0.9f, 0.55f), (0.95f, 0.8f), (0.88f, 0.76f)); b.Turned(new Look(Stuff.Water, Rgb(0xBFE3EE), 0.5f), V(x, 2.48f, z), 16, false, (0.89f, 0), (0, 0.001f));
                    b.Block(x - 0.95f, z - 1, x + 0.95f, z + 1, 0, 2.5f);
                }
        });
        // the house: 60 x 20 x 30 cubits inside, the porch 10 cubits deep before it
        const float hz = 4.5f, wall = 1.2f, e = 4.5f, deb = -13.5f, w = -22.5f, top = f + 13.5f, porch = e + wall + 4.5f;
        var gold = GoldWall with { Cell = 1.2f }; var floor = new Look(Stuff.Inlay, Rgb(0xFFDFA0), 0.35f);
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
                foreach (var z in new[] { -1, 1 }) for (var i = 0; i < 9; i++) { float x = w + 0.6f + i * 3; b.Box(new Look(Stuff.Plain, Rgb(0x3B2E25)), x, y0 + 0.9f, z * (hz + wall + o), x + 0.45f, y0 + 1.7f, z * (hz + wall + o + 0.015f), "b", false); }
            }
            foreach (var z in new[] { -1, 1 }) for (var i = 0; i < 6; i++) { float x = deb + 1.5f + i * 2.8f; b.Box(new Look(Stuff.Plain, Rgb(0x2D241E)), x, top - 3.2f, z * (hz + wall), x + 1.0f, top - 1.6f, z * (hz + wall + 0.015f), "b", false); }
        });
        b.Roof(() =>
        {
            b.Box(Cedar, w - wall, top, -hz - wall, porch, top + 0.5f, hz + wall, "", false);
            b.Box(Stone, w - wall - 0.2f, top + 0.5f, -hz - wall - 0.2f, porch + 0.2f, top + 1.1f, hz + wall + 0.2f, "b", false);
        });
        b.Thing("pillars", () =>
        {
            // eighteen cubits high, capitals of five with nets, pomegranates and lilies (1 Kings 7:15-22)
            foreach (var z in new[] { -3.3f, 3.3f })
            {
                b.Turned(Bronze, V(porch + 0.1f, f, z), 20, true, (1.05f, 0), (1.05f, 0.25f), (0.86f, 0.45f), (0.82f, 8.1f));
                b.Turned(Bronze, V(porch + 0.1f, f + 8.1f, z), 20, false, (0.95f, 0), (0.95f, 0.15f), (1.12f, 0.6f), (1.1f, 1.1f), (0.9f, 1.4f), (1.25f, 2.05f), (0.9f, 2.0f));
                for (var r = 0; r < 2; r++) for (var i = 0; i < 20; i++) { var a = (i + r * 0.5f) * MathF.Tau / 20; b.Ball(Bronze, V(porch + 0.1f + MathF.Cos(a) * 1.13f, f + 8.55f + r * 0.35f, z + MathF.Sin(a) * 1.13f), V(0.09f, 0.11f, 0.09f), 6); }
            }
        });
        b.Thing("porch", () =>
        {
            b.Shape(); b.Panel(floor, V(e, f, -hz), V(e, f, hz), V(porch, f, hz), V(porch, f, -hz), 2, 4);
            foreach (var z in new[] { -1, 1 }) Lining(b, gold, z > 0 ? V(porch, f, hz - 0.02f) : V(e + wall, f, -hz + 0.02f), z > 0 ? V(e + wall, f, hz - 0.02f) : V(porch, f, -hz + 0.02f), 13.5f);
            // doors of cypress with cherubim, palms and flowers in gold, standing open
            foreach (var z in new[] { -1, 1 }) b.Box(gold, e + wall, f + 0.03f, z * 2.25f, e + wall + 2.15f, f + 6.1f, z * 2.37f, "", false);
            b.Roof(() => { b.Shape(); b.Panel(new Look(Stuff.Cedar, Vector3.One), V(e, top - 0.01f, -hz), V(porch, top - 0.01f, -hz), V(porch, top - 0.01f, hz), V(e, top - 0.01f, hz), 4, 2); });
        });
        b.Thing("hall", () =>
        {
            b.Shape(); b.Panel(floor, V(deb, f, -hz), V(deb, f, hz), V(e, f, hz), V(e, f, -hz), 5, 4);
            b.Shape(); b.Panel(floor, V(e, f + 0.004f, -2.25f), V(e, f + 0.004f, 2.25f), V(e + wall, f + 0.004f, 2.25f), V(e + wall, f + 0.004f, -2.25f), 1, 2);
            Lining(b, gold, V(e, f, hz - 0.02f), V(deb, f, hz - 0.02f), 13.5f); Lining(b, gold, V(deb, f, -hz + 0.02f), V(e, f, -hz + 0.02f), 13.5f);
            foreach (var z in new[] { -1, 1 }) for (var i = 0; i < 5; i++)
                { float x = deb + 2 + i * 3.3f; b.Shape(); var y = top - 3.4f; var win = new Look(Stuff.Glow, Rgb(0xFFF2D6), Glow: 1); if (z > 0) b.Panel(win, V(x + 0.9f, y + 1.7f, hz - 0.04f), V(x + 0.9f, y, hz - 0.04f), V(x, y, hz - 0.04f), V(x, y + 1.7f, hz - 0.04f)); else b.Panel(win, V(x, y + 1.7f, -hz + 0.04f), V(x, y, -hz + 0.04f), V(x + 0.9f, y, -hz + 0.04f), V(x + 0.9f, y + 1.7f, -hz + 0.04f)); }
            b.Roof(() => { b.Shape(); b.Panel(new Look(Stuff.Cedar, Rgb(0xFFE8C8)), V(w, top - 0.01f, -hz), V(e, top - 0.01f, -hz), V(e, top - 0.01f, hz), V(w, top - 0.01f, hz), 12, 4); });
        });
        for (var i = 0; i < 3; i++) b.Lamps.Add(new Lamp(V(deb + 3 + i * 6, top - 3, 0), V(0.9f, 0.8f, 0.62f), 14));
        b.Thing("lampstands", () => { for (var i = 0; i < 5; i++) foreach (var z in new[] { -1, 1 }) b.Lampstand(V(deb + 2.4f + i * 3.1f, f, z * 3.4f), 2.1f, 0, 0.75f, 6.5f, 6); });
        b.Thing("table", () => { b.Table(V(-3.3f, f, -1.9f), Gold, l: 1.5f, w: 0.7f, h: 0.8f); b.Incense(V(deb + 1.9f, f, 0), 0.55f, 1.0f); });
        // the inner room: a cube of twenty cubits
        const float dt = f + 9;
        b.Thing("inner", () =>
        {
            foreach (var z in new[] { -1, 1 }) b.Box(gold, deb - 0.5f, f, z * 1.6f, deb, top, z * hz, "bt");
            b.Box(gold, deb - 0.5f, f + 5.4f, -1.6f, deb, top, 1.6f, "t");
            foreach (var z in new[] { -1, 1 }) b.Box(new Look(Stuff.Carved, Rgb(0xE0A860), 0.35f), deb, f + 0.03f, z * 1.6f, deb + 1.55f, f + 5.3f, z * 1.7f, "", false);
            foreach (var z in new[] { -1, 1 }) b.Cloth(new Look(Stuff.Veil, Vector3.One, Cell: 0.35f), V(deb - 0.62f, 0, z * 1.75f), V(deb - 0.62f, 0, z * 1.05f), f + 0.03f, f + 5.4f, 0.24f, 0.09f, 1, 2);
        });
        b.Thing("cherubim", () =>
        {
            b.Shape(); b.Panel(floor, V(w, f, -hz), V(w, f, hz), V(deb, f, hz), V(deb, f, -hz), 2, 2);
            Lining(b, gold, V(deb - 0.5f, f, hz - 0.02f), V(w, f, hz - 0.02f), 9); Lining(b, gold, V(w + 0.02f, f, hz), V(w + 0.02f, f, -hz), 9); Lining(b, gold, V(w, f, -hz + 0.02f), V(deb - 0.5f, f, -hz + 0.02f), 9);
            b.Roof(() => { b.Shape(); b.Panel(gold, V(w, dt, -hz), V(deb - 0.5f, dt, -hz), V(deb - 0.5f, dt, hz), V(w, dt, hz), 4, 4); });
            foreach (var z in new[] { -1, 1 }) { b.At(V(-19.2f, f, z * 2.25f), 90, () => b.Cherub(Gold), 4.5f); b.Pillar(-19.2f, z * 2.25f, 0.6f, f, f + 4); }
        });
        b.Thing("ark", () => b.Ark(V(-18.3f, f, 0), all: false));
        b.Lamps.Add(new Lamp(V(-15.6f, f + 5.5f, 0), V(1.5f, 1.2f, 0.75f), 11)); b.Lamps.Add(new Lamp(V(-17.0f, f + 1.9f, 0), V(0.7f, 0.58f, 0.4f), 5));
        b.Puffs.Add(new Puff(PuffKind.Glow, V(-18.3f, f + 1.4f, 0), 2.6f, Rgb(0xFFE3A6), 0.5f, 0));
        b.Thing("priest", () => { b.Person(V(19, 0, -5.2f), 100, Linen, Linen, Linen); b.Person(V(12, 0, 9.5f), 190, Linen, Linen, Linen); b.Person(V(33.5f, 0, 6.2f), 280, Linen, Linen, Linen); });

        b.See("court", V(46.5f, 0, 0), V(20, 5.5f, -1), V(42.5f, 5.5f, 0));
        b.See("altar", V(35.5f, 0, 6.5f), V(26, 3, 0), V(26, 7.2f, 0), V(40, 0, 0));
        b.See("sea", V(20.4f, 0, 11.2f), V(14.5f, 2.1f, 15), V(14.5f, 4.6f, 15), V(31.5f, 0, 9));
        b.See("lavers", V(9.2f, 0, 12.2f), V(-3, 1.4f, 15.6f), V(3.5f, 3.2f, 15.2f), V(18.5f, 0, 10), V(12.0f, 0, 10.8f));
        b.See("house", V(18.6f, 0, 7.6f), V(0, 6.8f, 0), V(porch, 13, 0), V(12.6f, 0, 8.4f));
        b.See("pillars", V(14.6f, 0, 0), V(8.6f, 5.6f, -2.0f), V(porch, 11.8f, -3.3f), V(16.4f, 0, 3));
        b.See("hall", V(3.6f, f, 0), V(-12, 3.6f, 0), V(-2, 6.5f, 0), V(9.0f, f, 0));
        b.See("table", V(-1.2f, f, 0.1f), V(-3.6f, 1.6f, -2.0f), V(-3.3f, 2.5f, -1.9f));
        b.See("lampstands", V(-5.6f, f, -0.4f), V(-9, 2.2f, 3.6f), V(-8, 3.6f, 3.4f));
        b.See("inner", V(-8.6f, f, 0.5f), V(-13.5f, 3.6f, 0), V(deb, 6.8f, 0));
        b.See("cherubim", V(-14.4f, f, 0.3f), V(-19.3f, 3.6f, -0.3f), V(-19.2f, 5.9f, -2.25f), V(-10.6f, f, 1.0f), V(-12.6f, f, 0.95f));
        b.See("ark", V(-15.9f, f, 0.5f), V(-18.3f, 1.7f, 0), V(-18.3f, 2.8f, 0));
        b.See("inside", V(-17.64f, f, 0), V(-18.22f, f + 0.26f, 0), V(-17.94f, f + 0.46f, 0));
        return (Day with { Hills = Rgb(0x9FA37E), HillHeight = 0.07f }, (V(38, 30, 34), 312, -34), 3.4f);
    }

    static void Wheel(RoomBuilder b, Vector3 at)
    {
        var rim = Enumerable.Range(0, 13).Select(i => at + V(MathF.Cos(i * MathF.Tau / 12) * 0.31f, MathF.Sin(i * MathF.Tau / 12) * 0.31f, 0)).ToArray();
        b.Rod(Bronze, 0.045f, 5, rim);
        for (var i = 0; i < 3; i++) { var d = V(MathF.Cos(i * MathF.PI / 3), MathF.Sin(i * MathF.PI / 3), 0) * 0.31f; b.Rod(Bronze, 0.022f, 4, at - d, at + d); }
    }

    /// <summary>The inside of a wall, as one stands before it from the left to the right: carved panels in rows.</summary>
    static void Lining(RoomBuilder b, Look look, Vector3 left, Vector3 right, float height, float panel = 2.25f)
    {
        b.Shape();
        var run = (right - left).Length(); var n = MathF.Max(1, MathF.Round(run / panel)); var m = MathF.Max(1, MathF.Round(height / panel)); var up = V(0, height, 0);
        b.Panel(look, left + up, left, right, right + up, n, m);
    }
}
