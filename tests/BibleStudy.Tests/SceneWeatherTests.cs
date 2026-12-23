using BibleStudy.Core;

namespace BibleStudy.Tests;

public class SceneWeatherTests
{
    static readonly DateTime Day = new(2026, 12, 22);

    [Fact]
    public void TheSeasonsFollowTheCalendar()
    {
        Assert.True(Season.At(new(2026, 4, 15)).Spring > 0.99);
        Assert.True(Season.At(new(2026, 7, 15)).Summer > 0.99);
        Assert.True(Season.At(new(2026, 10, 15)).Autumn > 0.99);
        Assert.True(Season.At(new(2026, 1, 15)).Winter > 0.99);
        Assert.True(Season.At(Day).Winter > 0.5);
        Assert.True(Season.At(Day, south: true).Summer > 0.5);
    }

    [Fact]
    public void OneSeasonRunsOverIntoTheNext()
    {
        for (var d = new DateTime(2028, 1, 1); d.Year == 2028; d = d.AddDays(1))
        {
            var s = Season.At(d); var n = Season.At(d.AddDays(1));
            Assert.InRange(s.Spring + s.Summer + s.Autumn + s.Winter, 0.999, 1.001);
            Assert.True(Math.Abs(s.Spring - n.Spring) < 0.12 && Math.Abs(s.Winter - n.Winter) < 0.12, $"{d:d}");
        }
    }

    [Fact]
    public void WhereTheTextTellsOfRainOrSnowThereIsSome()
    {
        var summer = new Season(0, 1, 0, 0);
        Assert.Equal(Weather.Rain, SceneWeather.Of("GEN", 7, summer, Day));
        Assert.Equal(Weather.Rain, SceneWeather.Of("ACT", 27, summer, Day));
        Assert.Equal(Weather.Snow, SceneWeather.Of("PSA", 147, summer, Day));
        for (var i = 0; i < 365; i++)
        {
            Assert.Equal(Weather.None, SceneWeather.Of("1KI", 17, summer, Day.AddDays(i)));   // the great drought
            Assert.Equal(Weather.None, SceneWeather.Of("REV", 21, summer, Day.AddDays(i)));
        }
    }

    [Fact]
    public void ElsewhereOnlyNowAndThenAndTheSameForTheWholeDay()
    {
        var winter = new Season(0, 0, 0, 1); var spring = new Season(1, 0, 0, 0);
        var days = Winter("1PE", 5, 8000);
        Assert.InRange(days.Count(w => w != Weather.None), 600, 1000);
        Assert.Contains(Weather.Snow, days);
        Assert.Contains(Weather.Rain, Enumerable.Range(0, 200).Select(i => SceneWeather.Of("ROM", 8, spring, Day.AddDays(i))));
        Assert.Equal(SceneWeather.Of("ROM", 8, spring, Day), SceneWeather.Of("ROM", 8, spring, Day.AddHours(5)));
    }

    /// <summary>The weather of the chapters of a book over many days of winter.</summary>
    static List<Weather> Winter(string book, int chapters, int count) =>
        [.. Enumerable.Range(0, count).Select(i => SceneWeather.Of(book, 1 + i % chapters, new Season(0, 0, 0, 1), Day.AddDays(i / chapters)))];

    [Fact]
    public void ItSnowsOnlyAsThePlaceInThePictureHasIt()
    {
        // Sinai: a desert, snow only now and then
        var sinai = Winter("NUM", 36, 20000).Count(w => w == Weather.Snow);
        Assert.InRange(sinai, 1, 400);
        Assert.True(Winter("NEH", 13, 20000).Count(w => w == Weather.Snow) is > 0 and < 600);   // Jerusalem
        foreach (var book in new[] { "JHN", "ACT", "MAL" })   // the Sea of Galilee, the open sea, the steppe
            Assert.DoesNotContain(Weather.Snow, Winter(book, 3, 6000));
        Assert.True(Winter("DAN", 12, 20000).Count(w => w == Weather.Snow) > 3 * sinai);   // the high mountains
        // and snow lies all winter only up there
        Assert.Equal(0, SceneWeather.ClimateOf(BibleStudy.Core.Models.BookCategory.Law).Lying);
        Assert.True(SceneWeather.ClimateOf(BibleStudy.Core.Models.BookCategory.MajorProphets).Lying > 0.5);
    }
}
