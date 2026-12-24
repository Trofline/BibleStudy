using System.Globalization;
using System.Numerics;
using BibleStudy.Core.Models;
using static BibleStudy.Core.Rooms.RoomBuilder;

namespace BibleStudy.Core.Rooms;

/// <summary>A box cut out of a building, so that one looks into it.</summary>
public readonly record struct RoomCut(Vector3 Min, Vector3 Max)
{
    public bool Holds(Vector3 p) => p.X >= Min.X && p.Y >= Min.Y && p.Z >= Min.Z && p.X <= Max.X && p.Y <= Max.Y && p.Z <= Max.Z;
    public bool Meets(Vector3 center, float reach) => Vector3.DistanceSquared(Vector3.Clamp(center, Min, Max), center) <= reach * reach;
}

/// <summary>A word at a thing in a picture; <paramref name="Word"/> is a station of the place or a word of Data/roompictures.txt.</summary>
public readonly record struct RoomMark(string Word, Vector3 At);

/// <summary>A measure the Bible gives, drawn as a line between two points.</summary>
public readonly record struct RoomSize(Vector3 From, Vector3 To, float Cubits);

/// <summary>
/// A picture of a place, drawn from the same building one walks through: cut open, as a plan from above, or one thing close by.
/// <paramref name="Eye"/> looks at <paramref name="At"/>; <paramref name="Wide"/> and <paramref name="High"/> meters there fit into the picture.
/// </summary>
public sealed record RoomPicture(string Id, Vector3 Eye, Vector3 At, float Wide, float High)
{
    /// <summary>The station whose name, words and verses belong to it; null where the picture has its own (Data/roompictures.txt).</summary>
    public string? Station { get; init; }
    public bool Plan { get; init; }
    public bool NoRoof { get; init; }
    public bool Open { get; init; }
    public IReadOnlyList<RoomCut> Cuts { get; init; } = [];
    public IReadOnlyList<RoomMark> Marks { get; init; } = [];
    public IReadOnlyList<RoomSize> Sizes { get; init; } = [];
}

/// <summary>What is written under a picture.</summary>
public sealed record RoomPictureText(string Name, string Text, IReadOnlyList<VerseRef> Verses);

/// <summary>The pictures of each place and their words.</summary>
public static class RoomPictures
{
    const float C = 0.45f, E = 0.525f;   // the cubit, and the longer one of Ezekiel
    const float HouseFloor = 8.25f;          // of the temple in the days of Jesus
    static RoomCut Cut(float x0, float y0, float z0, float x1, float y1, float z1) => new(V(x0, y0, z0), V(x1, y1, z1));
    static RoomPicture Plan(float x, float z, float wide, float high) => new("plan", V(x, 700, z), V(x, 0, z), wide, high) { Plan = true, NoRoof = true };

    public static IReadOnlyList<RoomPicture> Of(string place) => place switch { "tabernacle" => Tabernacle, "solomon" => Solomon, "herod" => Herod, "ezekiel" => Ezekiel, "ark" => NoahsArk, _ => [] };

    static readonly RoomPicture[] Tabernacle =
    [
        new("open", V(4, 14, 21), V(-3.6f, 1.2f, 0), 34, 16)
        {
            // the south side from the second board on, and the coverings over it
            Cuts = [Cut(-17.2f, 0.225f, 2.2f, -6.0f, 9, 2.41f), Cut(-17.2f, 0.02f, 2.405f, -6.0f, 9, 5), Cut(-17.2f, 4.45f, -0.9f, -6.0f, 9, 5)],
            Marks = [new("altar", V(9, 1.5f, 0)), new("laver", V(1.2f, 1.1f, 0)), new("holy", V(-4.5f, 2.6f, 1.6f)), new("table", V(-9.6f, 0.8f, -1.65f)), new("lampstand", V(-9.6f, 1.4f, 1.5f)), new("incense", V(-12.5f, 0.9f, 0)), new("veil", V(-13.5f, 3.2f, 0.8f)), new("ark", V(-16.1f, 0.9f, 0.3f)), new("covers", V(-10, 4.8f, -1.6f)), new("priest", V(5.2f, 1.6f, -4.2f))],
        },
        Plan(0, 0, 52, 28) with
        {
            Marks = [new("gate", V(22.5f, 0, 0)), new("altar", V(9, 1.3f, 0)), new("laver", V(1.2f, 1, 0)), new("holyplace", V(-7, 0, 0.2f)), new("table", V(-9.6f, 0.7f, -1.65f)), new("lampstand", V(-9.6f, 1.4f, 1.5f)), new("incense", V(-12.5f, 0.9f, 0)), new("veil", V(-13.5f, 3, -1.2f)), new("holiest", V(-15.0f, 0, 1.5f)), new("ark", V(-16.1f, 0.9f, 0)), new("court", V(14.5f, 0, 6.5f))],
            Sizes = [new(V(-22.5f, 0, 12.4f), V(22.5f, 0, 12.4f), 100), new(V(-23.7f, 0, 11.25f), V(-23.7f, 0, -11.25f), 50), new(V(-18, 0, 4.4f), V(-4.5f, 0, 4.4f), 30), new(V(23.7f, 0, 4.5f), V(23.7f, 0, -4.5f), 20)],
        },
        new("ark", V(-13.6f, 1.75f, 1.9f), V(-16.0f, 0.66f, 0), 3.3f, 2.3f)
        {
            Station = "ark", Cuts = [Cut(-14.4f, 0.02f, -3, -12, 9, 3)],
            Marks = [new("cherubs", V(-16.1f, 1.22f, 0.42f)), new("mercyseat", V(-15.76f, 0.71f, -0.1f)), new("poles", V(-14.9f, 0.2f, -0.61f)), new("lawbook", V(-15.72f, 0.05f, -1.0f))],
            Sizes = [new(V(-15.70f, 0.0f, 0.5625f), V(-15.70f, 0.0f, -0.5625f), 2.5f), new(V(-15.74f, 0.0f, 0.66f), V(-15.74f, 0.675f, 0.66f), 1.5f), new(V(-15.76f, 0.02f, 0.72f), V(-16.44f, 0.02f, 0.72f), 1.5f)],
        },
        new("inside", V(-15.1f, 1.75f, 0.32f), V(-16.08f, 0.3f, 0), 1.5f, 1.05f)
        {
            Station = "inside", Open = true, Cuts = [Cut(-14.4f, 0.02f, -3, -12, 9, 3)],
            Marks = [new("tablets", V(-16.2f, 0.45f, -0.06f)), new("staff", V(-15.95f, 0.18f, 0.0f)), new("manna", V(-16.0f, 0.36f, 0.39f))],
        },
        new("covers", V(4.2f, 5.2f, 9.5f), V(-6.2f, 2.5f, 1), 12, 6.4f)
        {
            Station = "covers", Cuts = [Cut(-9.5f, 0.02f, 2.661f, -7.0f, 9, 5), Cut(-7.0f, 0.02f, 2.561f, -4, 9, 5), Cut(-9.5f, 4.70f, -5, -7.0f, 9, 5), Cut(-7.0f, 4.62f, -5, -4, 9, 5)],
            Marks = [new("tachash", V(-11.5f, 3.6f, 2.75f)), new("ramskins", V(-8.2f, 3.6f, 2.62f)), new("goathair", V(-6.0f, 2.0f, 2.52f)), new("linen", V(-4.4f, 4.46f, 0.4f))],
        },
        new("altar", V(12.6f, 2.7f, 3.9f), V(9.2f, 0.75f, 0.2f), 6.2f, 3.5f)
        {
            Station = "altar", Marks = [new("horns", V(10.05f, 1.6f, -1.05f)), new("grating", V(10.17f, 0.35f, 0.3f)), new("poles", V(10.8f, 0.6f, 1.25f)), new("ashes", V(11.4f, 0.15f, -0.7f)), new("vessels", V(8.5f, 0.3f, 2.05f))],
            Sizes = [new(V(10.32f, 0.0f, 1.125f), V(10.32f, 0.0f, -1.125f), 5), new(V(7.77f, 0.0f, 1.2f), V(7.77f, 1.35f, 1.2f), 3)],
        },
        new("table", V(-8.0f, 1.55f, 0.35f), V(-9.55f, 0.55f, -1.6f), 2.6f, 1.75f)
        {
            Station = "table", Marks = [new("bread", V(-9.4f, 0.95f, -1.6f)), new("poles", V(-8.95f, 0.56f, -1.38f))],
            Sizes = [new(V(-10.05f, 0, -1.36f), V(-9.15f, 0, -1.36f), 2), new(V(-9.05f, 0, -1.4f), V(-9.05f, 0.675f, -1.4f), 1.5f), new(V(-9.1f, 0.01f, -1.425f), V(-9.1f, 0.01f, -1.875f), 1)],
        },
        new("lampstand", V(-8.35f, 1.35f, -0.75f), V(-9.6f, 0.8f, 1.5f), 2.3f, 1.75f) { Station = "lampstand", Marks = [new("lamps", V(-9.6f, 1.45f, 1.5f)), new("blossoms", V(-9.35f, 0.95f, 1.45f)), new("shaft", V(-9.6f, 0.35f, 1.48f))] },
        new("incense", V(-10.7f, 1.5f, 1.05f), V(-12.45f, 0.5f, 0), 2.2f, 1.45f)
        {
            Station = "incense", Marks = [new("horns", V(-12.28f, 0.95f, 0.2f)), new("poles", V(-11.95f, 0.78f, 0.25f)), new("veil", V(-13.45f, 1.0f, -0.7f))],
            Sizes = [new(V(-12.2f, 0, 0.30f), V(-12.2f, 0.9f, 0.30f), 2), new(V(-12.725f, 0.01f, 0.30f), V(-12.275f, 0.01f, 0.30f), 1)],
        },
        new("priest", V(7.1f, 1.55f, -2.7f), V(5.2f, 0.9f, -4.2f), 1.7f, 2.2f) { Station = "priest", Marks = [new("plate", V(5.32f, 1.72f, -4.10f)), new("breastpiece", V(5.36f, 1.27f, -4.07f)), new("ephod", V(5.40f, 0.95f, -4.07f)), new("robe", V(5.42f, 0.45f, -4.05f)), new("bells", V(5.45f, 0.16f, -3.98f))] },
    ];

    static readonly RoomPicture[] Solomon =
    [
        new("open", V(14, 25, 38), V(-6.5f, 5.2f, 0), 42, 22)
        {
            NoRoof = true, Cuts = [Cut(-28, 0.93f, 4.46f, 10.6f, 30, 10)],
            Marks = [new("pillars", V(10.3f, 9, 3.3f)), new("porch", V(8, 1, 0)), new("hall", V(-3, 1, 0.5f)), new("lampstands", V(-1.7f, 3, -3.4f)), new("tables", V(-6.45f, 1.7f, -3.4f)), new("incense", V(-11.6f, 1.9f, 0)), new("holiest", V(-16, 1, 1.8f)), new("cherubim", V(-19.2f, 5, -2.25f)), new("ark", V(-18.9f, 1.7f, 0))],
        },
        Plan(3, 0, 84, 58) with
        {
            Marks = [new("court", V(8, 0, -20)), new("platform", V(35.1f, 1.4f, 0)), new("altar", V(26, 4.5f, 0)), new("sea", V(14.5f, 3.4f, 15)), new("lavers", V(-8, 2.4f, 15.2f)), new("lavers", V(-8, 2.4f, -15.2f)), new("pillars", V(10.3f, 10, -3.3f)), new("hall", V(-4, 1, 0)), new("holiest", V(-18, 1, 0)), new("siderooms", V(-10, 7.6f, 7.5f))],
            Sizes = [new(V(-22.5f, 14.5f, -10.6f), V(4.5f, 14.5f, -10.6f), 60), new(V(-29, 14.5f, 4.5f), V(-29, 14.5f, -4.5f), 20), new(V(21.5f, 0, 6), V(30.5f, 0, 6), 20)],
        },
        new("sea", V(21.5f, 4.6f, 22.5f), V(14.5f, 1.75f, 15), 9, 5) { Station = "sea", Marks = [new("brim", V(16.0f, 3.65f, 16.6f)), new("buds", V(16.0f, 2.9f, 16.4f)), new("oxen", V(15.9f, 1.25f, 18.0f))], Sizes = [new(V(12.25f, 3.75f, 15), V(16.75f, 3.75f, 15), 10), new(V(11.6f, 1.42f, 16.4f), V(11.6f, 3.67f, 16.4f), 5)] },
        new("lavers", V(7.6f, 2.6f, 18.9f), V(3.4f, 1.15f, 15.2f), 5.6f, 3.9f) { Station = "lavers", Marks = [new("basin", V(3.9f, 2.45f, 15.8f)), new("panels", V(3.6f, 1.2f, 16.12f)), new("wheels", V(4.0f, 0.3f, 16.2f))], Sizes = [new(V(2.6f, 0.02f, 16.5f), V(4.4f, 0.02f, 16.5f), 4), new(V(2.35f, 0.40f, 16.2f), V(2.35f, 1.75f, 16.2f), 3)] },
        new("pillars", V(27, 6.5f, 6.5f), V(9.8f, 6.9f, 0), 13, 14.5f) { Station = "pillars", Cuts = [Cut(19, 0.03f, -8, 32, 20, 8)], Marks = [new("boaz", V(10.9f, 5, -3.0f)), new("jachin", V(10.9f, 5, 3.5f)), new("nets", V(11.2f, 9.55f, 3.6f)), new("lilies", V(11.2f, 11.1f, -3.0f))], Sizes = [new(V(10.6f, 0.9f, 4.7f), V(10.6f, 9.0f, 4.7f), 18), new(V(10.6f, 9.0f, 4.7f), V(10.6f, 11.25f, 4.7f), 5)] },
        new("cherubim", V(-7.6f, 4.6f, 0.4f), V(-19.2f, 4.5f, 0), 9.6f, 8.4f) { Station = "cherubim", Cuts = [Cut(-14.6f, 0.93f, -4.6f, -4, 30, 4.6f)], Marks = [new("cherubim", V(-19.1f, 5.0f, -2.25f)), new("ark", V(-18.9f, 1.8f, 0))], Sizes = [new(V(-19.0f, 6.0f, 4.45f), V(-19.0f, 6.0f, -4.45f), 20), new(V(-18.6f, 0.9f, 3.2f), V(-18.6f, 5.4f, 3.2f), 10)] },
        new("ark", V(-16.2f, 2.75f, 1.9f), V(-18.85f, 1.68f, 0), 3.1f, 2.1f) { Station = "ark", Marks = [new("cherubs", V(-18.9f, 2.12f, 0.42f)), new("mercyseat", V(-18.56f, 1.61f, -0.1f)), new("poles", V(-17.7f, 1.1f, -0.61f))], Sizes = [new(V(-18.5f, 0.92f, 0.5625f), V(-18.5f, 0.92f, -0.5625f), 2.5f)] },
    ];

    static readonly RoomPicture[] Herod =
    [
        new("open", V(0, 40, 62), V(-31, 16, 0), 58, 40)
        {
            NoRoof = true, Cuts = [Cut(-58, HouseFloor + 0.02f, 4.9f, -18.9f, 90, 19), Cut(-19.1f, HouseFloor + 0.02f, 4.9f, -13.2f, 90, 26)],
            Marks = [new("front", V(-14, 35, -10)), new("porch2", V(-21, 8.3f, 1)), new("hall", V(-31, 8.3f, 0)), new("lampstand", V(-35, 9.9f, 3.2f)), new("bread", V(-35, 9.2f, -3.2f)), new("incensealtar", V(-39.5f, 9.3f, 0)), new("curtain", V(-45, 20, -2)), new("empty", V(-50, 8.3f, 0))],
        },
        Plan(31, 6, 222, 140) with { Marks = [new("porch", V(129, 0, -30)), new("traders", V(99.8f, 0, 50)), new("fence", V(97.5f, 0, 0)), new("beautiful", V(91, 13, 0)), new("lights", V(66, 0, 0)), new("treasury", V(58, 0, -30)), new("nicanor", V(22, 17, 0)), new("altar", V(4, 8, 0)), new("hall", V(-35, 6, 0)), new("empty", V(-50, 6, 0)), new("gentiles", V(108, 0, -40))] },
        new("curtain", V(-29.5f, 10.4f, 2.4f), V(-45, 15.5f, 0), 11, 17) { Station = "curtain", NoRoof = true, Marks = [new("incensealtar", V(-39.5f, 9.4f, 0)), new("curtain", V(-45, 18, -3)), new("empty", V(-49, 8.3f, 0))] },
    ];

    static readonly RoomPicture[] Ezekiel =
    [
        new("open", V(-14, 40, 58), V(-50, 9, 0), 66, 34)
        {
            NoRoof = true, Cuts = [Cut(-76, 6.95f, 5.2f, -26.2f, 40, 14)],
            Marks = [new("porch", V(-32, 7, 0)), new("hall", V(-49, 7, 0)), new("table", V(-59, 8.5f, 0)), new("holiest", V(-67, 7, 0)), new("siderooms", V(-56, 15, -10.5f))],
        },
        Plan(0, 0, 282, 282) with
        {
            Marks = [new("gate", V(118, 10, 0)), new("northgate", V(0, 10, -118)), new("southgate", V(0, 10, 118)), new("innergate", V(39, 12, 0)), new("altar", V(0, 9, 0)), new("house", V(-54, 20, 0)), new("priestrooms", V(-52, 10, -40)), new("priestrooms", V(-52, 10, 40)), new("west", V(-108, 9, 0)), new("kitchen", V(118, 3, -120)), new("kitchen", V(118, 3, 120)), new("outercourt", V(66, 1.8f, 78)), new("innercourt", V(12, 3.8f, 18))],
            Sizes = [new(V(-131.25f, 0, 135.5f), V(131.25f, 0, 135.5f), 500), new(V(-135.5f, 0, 131.25f), V(-135.5f, 0, -131.25f), 500), new(V(-26.25f, 4, 23), V(26.25f, 4, 23), 100)],
        },
        new("gateopen", V(146, 30, 36), V(118.5f, 4, 0), 34, 22.4f) { NoRoof = true, Cuts = [Cut(100, 1.85f, 2.55f, 133, 40, 13)], Marks = [new("steps", V(132.5f, 1, 1)), new("guardrooms", V(126.5f, 2, -4.2f)), new("palms", V(121.5f, 4.5f, -2.6f)), new("gateporch", V(108.5f, 2, 0))], Sizes = [new(V(105, 1.8f, 7.6f), V(131.25f, 1.8f, 7.6f), 50)] },
        new("altar", V(17, 13, 14), V(0.8f, 6, 0), 19, 11.5f) { Station = "altar", Marks = [new("horns", V(2.8f, 10, 2.8f)), new("hearth", V(0, 9.5f, 0)), new("altarsteps", V(6, 6, 0.6f))], Sizes = [new(V(-3.15f, 9.55f, 3.2f), V(3.15f, 9.55f, 3.2f), 12), new(V(-4.725f, 3.8f, 5.0f), V(4.725f, 3.8f, 5.0f), 18)] },
    ];

    static readonly RoomPicture[] NoahsArk =
    [
        new("open", V(-24, 15, 66), V(-29, 7.5f, 8), 92, 26)
        {
            NoRoof = true, Cuts = [Cut(-62, 1.21f, 10.8f, -5, 30, 17)],
            Marks = [new("door", V(0, 3, 11.3f)), new("lower", V(-45, 2.4f, 8)), new("middle", V(-45, 6.8f, 8)), new("upper", V(-45, 11, 8)), new("family", V(-29.8f, 11, 5.6f))],
            Sizes = [new(V(-3.6f, 1.2f, 11.8f), V(-3.6f, 14.7f, 11.8f), 30)],
        },
        Plan(0, 0, 148, 36) with { Marks = [new("family", V(-29.8f, 10, 5.6f)), new("ramp", V(-19.5f, 9, 1)), new("aisle", V(8, 10, 0)), new("nests", V(-48, 10, -7))], Sizes = [new(V(-67.5f, 14, 13), V(67.5f, 14, 13), 300), new(V(-70, 14, 11.25f), V(-70, 14, -11.25f), 50)] },
        new("section", V(-56, 9.5f, 7), V(-12, 8.2f, 0), 31, 20) { Cuts = [Cut(-80, 0.02f, -20, -12.2f, 40, 20)], Marks = [new("lower", V(-12, 3, 5)), new("middle", V(-12, 7.5f, 5)), new("upper", V(-12, 12, 5)), new("opening", V(-12, 14.5f, 11.2f))], Sizes = [new(V(-12.2f, 1.2f, -12.6f), V(-12.2f, 14.7f, -12.6f), 30), new(V(-12.2f, 0.4f, -11.25f), V(-12.2f, 0.4f, 11.25f), 50)] },
        new("door", V(9, 2.6f, 31), V(0, 3.4f, 11), 20, 9.5f) { Station = "door", Marks = [new("door", V(0, 3, 11.2f)), new("pitch", V(6, 6, 11.3f))] },
    ];

    // ---- the words --------------------------------------------------------------------------------------------------------

    static IEnumerable<string[]> Rows(char kind) => NamedLists.Rows("data/roompictures.txt").Where(r => r[0][0] == kind);

    /// <summary>Name, words and verses of a picture: its own, or those of its station.</summary>
    public static RoomPictureText Text(RoomInfo place, RoomPicture picture)
    {
        if (place.Stations.FirstOrDefault(s => s.Id == picture.Station) is { } at) return new(at.Name, at.Text, at.Verses);
        var r = Rows('P').First(r => r[1] == $"{place.Id}/{picture.Id}");
        return new(NamedLists.Text(r, 3), NamedLists.Text(r, 8), [.. r[2].Split(',').Select(v => NamedLists.Verse(v.Trim()))]);
    }

    /// <summary>The word at a mark: from the list, or else the name of the station.</summary>
    public static string Word(RoomInfo place, string word) =>
        Rows('W').FirstOrDefault(r => r[1] == word) is { } r ? NamedLists.Text(r, 2) : place.Stations.First(s => s.Id == word).Name;

    /// <summary>"2½ cubits · 1.13 m"; in Ezekiel the cubit is a handbreadth longer.</summary>
    public static string Measure(string place, float cubits)
    {
        var whole = (int)cubits; var half = cubits - whole > 0.01f; var number = half ? $"{(whole == 0 ? "" : whole)}½" : $"{whole}"; var one = whole == 1 && !half;
        var unit = Loc.Code switch
        {
            "de" => one ? "Elle" : "Ellen", "es" => one ? "codo" : "codos", "fr" => cubits < 2 ? "coudée" : "coudées",
            "ru" => half || whole % 10 is > 1 and < 5 && whole % 100 is < 11 or > 14 ? "локтя" : whole % 10 == 1 && whole % 100 != 11 ? "локоть" : "локтей",
            _ => one ? "cubit" : "cubits",
        };
        var meters = cubits * (place == "ezekiel" ? E : C); var culture = CultureInfo.GetCultureInfo(Loc.Code is "de" or "es" or "fr" or "ru" ? Loc.Code : "en");
        return $"{number} {unit} · {meters.ToString(meters < 10 ? "0.##" : "0.#", culture)} m";
    }
}
