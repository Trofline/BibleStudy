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

    /// <summary>A fixed season for pictures and tests (environment variable BIBLESTUDY_SEASON: spring, summer, autumn, winter); null = the calendar.</summary>
    public static Season? Fixed { get; set; } = Environment.GetEnvironmentVariable("BIBLESTUDY_SEASON") switch
    {
        "spring" => new(1, 0, 0, 0), "summer" => new(0, 1, 0, 0), "autumn" => new(0, 0, 1, 0), "winter" => new(0, 0, 0, 1), _ => null,
    };

    public static Season Now
    {
        get
        {
            if (Fixed is { } f) return f;
            var region = ""; try { region = RegionInfo.CurrentRegion.TwoLetterISORegionName; } catch (ArgumentException) { /* no region set */ }
            return At(DateTime.Today, IsSouth(region));
        }
    }
}

public enum Weather { None, Rain, Snow }

/// <summary>
/// The weather in the landscape of a chapter: where the text itself tells of rain or snow it rains or snows, always; elsewhere only now and
/// then, another chapter every day, in winter as snow.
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

    /// <summary>A fixed weather for pictures and tests (environment variable BIBLESTUDY_WEATHER: none, rain, snow).</summary>
    public static Weather? Fixed { get; set; } = Environment.GetEnvironmentVariable("BIBLESTUDY_WEATHER") switch { "none" => Weather.None, "rain" => Weather.Rain, "snow" => Weather.Snow, _ => null };

    public static Weather Of(string book, int chapter, Season season, DateTime day)
    {
        if (Fixed is { } f) return f;
        if (Rain.Contains((book, chapter))) return Weather.Rain;
        if (Snow.Contains((book, chapter))) return Weather.Snow;
        if (Dry.Contains((book, chapter)) || BookCategories.Of(book) == BookCategory.Revelation) return Weather.None;
        // (not GetHashCode: that one is different in every run of the program)
        uint h = 2166136261; foreach (var c in $"{book}{chapter}|{day:yyyyMMdd}") h = (h ^ c) * 16777619; h ^= h >> 15; h *= 2246822519; h ^= h >> 13;
        var chance = 0.10 - 0.06 * season.Summer;
        if (h / (double)uint.MaxValue >= chance) return Weather.None;
        return season.Winter > 0.5f ? Weather.Snow : Weather.Rain;
    }
}
