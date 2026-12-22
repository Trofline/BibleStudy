using System.Globalization;

namespace BibleStudy.Core.Models;

/// <summary>The bundled lists with a text in every language of the program (German | English | Spanish | French | Russian).</summary>
public static class NamedLists
{
    static readonly string[] Codes = ["de", "en", "es", "fr", "ru"];

    public static IEnumerable<string[]> Rows(string resource)
    {
        using var reader = new StreamReader(typeof(NamedLists).Assembly.GetManifestResourceStream(resource)!);
        while (reader.ReadLine() is { } line)
            if (line.Length > 0 && line[0] != '#') yield return line.Split('|').Select(p => p.Trim()).ToArray();
    }

    /// <summary>The text in the language of the program out of the five that start at <paramref name="from"/> (another language: English).</summary>
    public static string Text(string[] row, int from) => row[from + Math.Max(0, Array.IndexOf(Codes, Array.IndexOf(Codes, Loc.Code) < 0 ? "en" : Loc.Code))];

    public static VerseRef Verse(string text)
    {
        var p = text.Split(' ', ':');
        return new VerseRef(p[0], int.Parse(p[1], CultureInfo.InvariantCulture), int.Parse(p[2], CultureInfo.InvariantCulture));
    }
}

/// <summary>How well the place of a stop is known.</summary>
public enum PlaceCertainty { Sure, Area, Disputed, Tradition }

/// <summary>A stop of a journey. <paramref name="Way"/>: the points from the stop before to this one (longitude, latitude), this one included.</summary>
public sealed record JourneyStop(string PlaceId, string Name, double Longitude, double Latitude, PlaceCertainty Certainty, VerseRef Verse, bool BySea,
    IReadOnlyList<(double Lon, double Lat)> Way, string Text);

/// <summary>
/// The journeys of Abraham, Moses and Paul for the globe (Data/journeys.txt, compiled for this program). The Bible names the places, not the ways
/// between them: these are drawn along the usual routes and are approximate; so are places whose <see cref="PlaceCertainty"/> is not Sure.
/// </summary>
public sealed record Journey(string Id, string Name, IReadOnlyList<JourneyStop> Stops)
{
    public static IReadOnlyList<Journey> Load()
    {
        var places = new Dictionary<string, (double Lon, double Lat, PlaceCertainty Sure, string Name)>();
        var all = new List<Journey>();
        List<JourneyStop> stops = [];
        static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);
        foreach (var r in NamedLists.Rows("data/journeys.txt"))
            switch (r[0])
            {
                case "P": places[r[1]] = (D(r[2]), D(r[3]), Enum.Parse<PlaceCertainty>(r[4], true), NamedLists.Text(r, 5)); break;
                case "J": all.Add(new Journey(r[1], NamedLists.Text(r, 2), stops = [])); break;
                case "S":
                    var p = places[r[1]];
                    var way = r[4].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(',')).Select(x => (D(x[0]), D(x[1]))).Append((p.Lon, p.Lat)).ToList();
                    stops.Add(new JourneyStop(r[1], p.Name, p.Lon, p.Lat, p.Sure, NamedLists.Verse(r[2]), r[3] == "sea", way, NamedLists.Text(r, 5)));
                    break;
            }
        return all;
    }
}
