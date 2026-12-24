using System.Globalization;
using BibleStudy.Core.Models;

namespace BibleStudy.Core;

/// <summary>How much of each season a day holds (together 1): between two seasons the one runs over into the next for some weeks.</summary>
public readonly record struct Season(float Spring, float Summer, float Autumn, float Winter)
{
    // the seasons of the calendar in their middle: the middle of April, of July, of October, of January
    static readonly double[] Middle = [104, 196, 288, 380];

    /// <summary>The season of a day; <paramref name="south"/> = south of the equator, half a year apart.</summary>
    public static Season At(DateTime day, bool south = false)
    {
        var d = (day.DayOfYear + (south ? 182 : 0)) % 365;
        var w = new float[4];
        for (var i = 0; i < 4; i++)
        {
            var off = Math.Abs(d - Middle[i] % 365); off = Math.Min(off, 365 - off);
            var t = Math.Clamp((58 - off) / 24, 0, 1);   // full until about a month from the middle, gone after two
            w[i] = (float)(t * t * (3 - 2 * t));
        }
        var sum = w.Sum();
        return new(w[0] / sum, w[1] / sum, w[2] / sum, w[3] / sum);
    }

    /// <summary>Countries south of the equator with seasons, as far as the program can tell from the region set on the device (it does not ask where it is).</summary>
    public static bool IsSouth(string region) => region is "AU" or "NZ" or "ZA" or "AR" or "CL" or "UY" or "PY" or "BO" or "NA" or "BW" or "ZW" or "MZ" or "LS" or "SZ" or "MG" or "BR";

    public static Season Now
    {
        get
        {
            if (FixedSeason.Value is { } f) return f;
            var region = ""; try { region = RegionInfo.CurrentRegion.TwoLetterISORegionName; } catch (ArgumentException) { /* no region set */ }
            return At(DateTime.Today, IsSouth(region));
        }
    }
}

/// <summary>
/// A fixed season for pictures and tests (environment variable BIBLESTUDY_SEASON: spring, summer, autumn, winter); null = the calendar.
/// Not a member of <see cref="Season"/>: Mono (Android, iPhone) cannot load a struct with a static field of its own nullable type
/// ("Recursive type definition detected"), and no chapter could be opened there.
/// </summary>
static class FixedSeason
{
    public static readonly Season? Value = Environment.GetEnvironmentVariable("BIBLESTUDY_SEASON") switch
    {
        "spring" => new(1, 0, 0, 0), "summer" => new(0, 1, 0, 0), "autumn" => new(0, 0, 1, 0), "winter" => new(0, 0, 0, 1), _ => null,
    };
}

public enum Weather { None, Rain, Snow }

/// <summary>
/// The weather in the landscape of a chapter: where the text itself tells of rain or snow it rains or snows, always; elsewhere only now and
/// then, another chapter every day, as often and as white as the place in the picture has it (<see cref="ClimateOf"/>).
/// </summary>
public static class SceneWeather
{
    static readonly HashSet<(string, int)> Rain = Build(
        "GEN 7|EXO 9|DEU 11 28 32|JDG 5|1SA 12|2SA 21|1KI 18|EZR 10|JOB 36 38|PSA 29 65 68 72 77 135|PRO 26|ECC 11|ISA 30 55|JER 5|EZK 34 38|HOS 6|JOL 2|JON 1|ZEC 10|MAT 7 8|MRK 4|LUK 8|ACT 27 28|HEB 6|JAS 5");
    static readonly HashSet<(string, int)> Snow = Build("2SA 23|1CH 11|JOB 37|PSA 51 147 148|PRO 31|ISA 1");
    // the sky is shut (Elijah, the great drought, "I also withheld the rain"), the thirsty land, and the city that needs no sun
    static readonly HashSet<(string, int)> Dry = Build("GEN 1 2|EXO 17|1KI 17|PSA 63|JER 14|AMO 4|HAG 1");

    static HashSet<(string, int)> Build(string places) =>
        [.. places.Split('|').SelectMany(p => { var w = p.Split(' '); return w.Skip(1).Select(c => (w[0], int.Parse(c, CultureInfo.InvariantCulture))); })];

    /// <summary>What the place shown for a group of books is like: how often a day there is wet, how many of its wet winter days bring snow, and how much snow lies there all winter (0..1).</summary>
    public readonly record struct Climate(double Wet, double Snow, float Lying);

    /// <summary>
    /// The climate of the landscape in the picture, not of the reader's home. Mount Sinai: a desert with some 20 mm of rain a year, where snow falls
    /// now and then in December to February and does not stay. Jerusalem and its hills: wet winters, snow on a few days at most. Around the
    /// Sea of Galilee, on the open sea and in the dry steppe it does not snow, in Rome once in several years. High mountains (Lebanon, Hermon)
    /// and the uplands of Asia Minor are white in winter.
    /// </summary>
    public static Climate ClimateOf(BookCategory kind) => kind switch
    {
        BookCategory.Law => new(0.02, 0.5, 0),              // Mount Sinai
        BookCategory.History => new(0.10, 0.15, 0),         // the walled city
        BookCategory.Poetry => new(0.10, 0.10, 0),          // hills by still waters
        BookCategory.MajorProphets => new(0.10, 0.6, 0.8f), // the high mountains
        BookCategory.MinorProphets => new(0.04, 0, 0),      // the watchtower in the steppe
        BookCategory.Gospels => new(0.10, 0, 0),            // the Sea of Galilee, 200 m below the sea
        BookCategory.Acts => new(0.10, 0, 0),               // the Mediterranean
        BookCategory.Paul => new(0.10, 0.03, 0),            // the Roman aqueduct
        BookCategory.Revelation => new(0, 0, 0),            // the city that needs no sun
        _ => new(0.10, 0.5, 0.6f),                          // cypresses on the hills of Asia Minor (1 Peter 1:1)
    };

    /// <summary>A fixed weather for pictures and tests (environment variable BIBLESTUDY_WEATHER: none, rain, snow).</summary>
    public static Weather? Fixed { get; set; } = Environment.GetEnvironmentVariable("BIBLESTUDY_WEATHER") switch { "none" => Weather.None, "rain" => Weather.Rain, "snow" => Weather.Snow, _ => null };

    public static Weather Of(string book, int chapter, Season season, DateTime day)
    {
        if (Fixed is { } f) return f;
        if (Rain.Contains((book, chapter))) return Weather.Rain;
        if (Snow.Contains((book, chapter))) return Weather.Snow;
        var climate = ClimateOf(BookCategories.Of(book));
        if (Dry.Contains((book, chapter)) || climate.Wet <= 0) return Weather.None;
        if (Roll($"{book}{chapter}|{day:yyyyMMdd}") >= climate.Wet * (1 - 0.6 * season.Summer)) return Weather.None;
        return season.Winter > 0.5f && Roll($"{day:yyyyMMdd}|{book}{chapter}|snow") < climate.Snow ? Weather.Snow : Weather.Rain;
    }

    /// <summary>A number from 0 to 1 that is always the same for the same words (not GetHashCode: that one is different in every run of the program).</summary>
    static double Roll(string of)
    {
        uint h = 2166136261; foreach (var c in of) h = (h ^ c) * 16777619; h ^= h >> 15; h *= 2246822519; h ^= h >> 13;
        return h / (double)uint.MaxValue;
    }
}
