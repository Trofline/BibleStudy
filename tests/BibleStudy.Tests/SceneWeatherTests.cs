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
        var days = Enumerable.Range(0, 2000).Select(i => SceneWeather.Of("ROM", 1 + i % 16, winter, Day.AddDays(i / 16))).ToList();
        Assert.InRange(days.Count(w => w == Weather.Snow), 120, 290);
        Assert.DoesNotContain(Weather.Rain, days);
        Assert.Contains(Weather.Rain, Enumerable.Range(0, 200).Select(i => SceneWeather.Of("ROM", 8, spring, Day.AddDays(i))));
        Assert.Equal(SceneWeather.Of("ROM", 8, spring, Day), SceneWeather.Of("ROM", 8, spring, Day.AddHours(5)));
    }
}
