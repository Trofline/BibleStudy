using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The light of the landscapes (<see cref="BookScene"/>) at an hour of the day: warm in the morning, clear at noon, glowing at dusk, blue with
/// stars at night. Between the hours below everything runs over softly. It follows the clock of the device, not the real sunrise of a
/// place: the program does not know (and does not ask) where it is.
/// </summary>
/// <param name="High">The sky overhead and how much of it is mixed in.</param>
/// <param name="Low">The sky at the horizon and how much of the color of the book gives way to it.</param>
/// <param name="Glow">The light of the sun or the moon and how much of it is mixed in.</param>
/// <param name="Land">How far the land goes into the blue of the night (seen in the light look; the dark one is dark already).</param>
/// <param name="Stars">How bright the stars are (0 = none).</param>
/// <param name="Height">How high the light stands (0 = on the horizon, 1 = as high as it goes).</param>
readonly record struct DayLight(Color High, double HighMix, Color Low, double LowMix, Color Glow, double GlowMix, double Land, double Stars, double Height)
{
    static readonly (double Hour, DayLight Light)[] Hours = Build();

    static (double, DayLight)[] Build()
    {
        static Color C(string hex) => Color.Parse(hex);
        var night = new DayLight(C("#1B2A5A"), 0.40, C("#3A4E8C"), 0.60, C("#DCE6FF"), 0.85, 0.55, 1, 0.8);
        var dawn = new DayLight(C("#8C93C8"), 0.26, C("#F2977A"), 0.78, C("#FFC79B"), 0.85, 0.12, 0.2, 0.08);
        var day = new DayLight(C("#8FB8E8"), 0.16, C("#BFD8F2"), 0.12, C("#FFF0C8"), 0.55, 0, 0, 1);
        var dusk = new DayLight(C("#5B4A8F"), 0.32, C("#EE7657"), 0.82, C("#FFB27A"), 0.88, 0.22, 0.15, 0.04);
        var late = new DayLight(C("#2C2C6A"), 0.38, C("#9A5680"), 0.72, C("#F0CBD6"), 0.85, 0.45, 0.6, 0.45);
        return [(0, night), (4.75, night), (6.75, dawn), (9.5, day), (16, day), (18.5, dusk), (20.25, late), (22, night), (24, night)];
    }

    /// <summary>The light at an hour (0..24).</summary>
    public static DayLight At(double hour)
    {
        hour = (hour % 24 + 24) % 24;
        var i = Array.FindLastIndex(Hours, h => h.Hour <= hour);
        var (from, a) = Hours[i]; var (to, b) = Hours[Math.Min(i + 1, Hours.Length - 1)];
        var t = to > from ? (hour - from) / (to - from) : 0;
        t = t * t * (3 - 2 * t);
        double M(double x, double y) => x + (y - x) * t;
        Color Mix(Color x, Color y) => Color.FromRgb((byte)M(x.R, y.R), (byte)M(x.G, y.G), (byte)M(x.B, y.B));
        return new(Mix(a.High, b.High), M(a.HighMix, b.HighMix), Mix(a.Low, b.Low), M(a.LowMix, b.LowMix), Mix(a.Glow, b.Glow), M(a.GlowMix, b.GlowMix), M(a.Land, b.Land), M(a.Stars, b.Stars), M(a.Height, b.Height));
    }

    /// <summary>Whether the moon stands in the sky at that hour instead of the sun.</summary>
    public static bool IsMoon(double hour) => hour is < 5.5 or >= 19.75;

    /// <summary>A fixed hour for pictures and tests (environment variable BIBLESTUDY_HOUR, e.g. 18.5); null = the clock.</summary>
    public static double? Fixed { get; set; } = double.TryParse(Environment.GetEnvironmentVariable("BIBLESTUDY_HOUR"), System.Globalization.CultureInfo.InvariantCulture, out var h) ? h : null;

    /// <summary>The hour now, in steps of a quarter: the pictures are drawn again when it changes, so not for every minute.</summary>
    public static double Now => Fixed ?? Math.Floor(DateTime.Now.TimeOfDay.TotalHours * 4) / 4;
}
