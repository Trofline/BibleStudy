using BibleStudy.Core;

namespace BibleStudy.Tests;

public class LoadMeterTests
{
    static readonly DateTime T0 = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("594/1188 Kapitel", 0.5)]
    [InlineData("FFmpeg 43 %", 0.43)]
    [InlineData("27/27", 1)]
    public void ReadsTheShareFromAMessage(string message, double share) => Assert.Equal(share, LoadMeter.PartOf(message)!.Value, 3);

    [Theory]
    [InlineData("wird geladen …")]
    [InlineData("12 MB")]
    [InlineData("0/0")]
    public void AMessageWithoutAShareSaysNothing(string message) => Assert.Null(LoadMeter.PartOf(message));

    [Fact]
    public void PartsCountByTheirSizeAndTheBarNeverGoesBack()
    {
        var m = new LoadMeter(400, T0);
        m.Begin(300); m.Report("1/2");
        Assert.Equal(0.375, m.Share, 3);
        m.Report("10 %");
        Assert.Equal(0.375, m.Share, 3);
        m.End();
        Assert.Equal(0.75, m.Share, 3);
        m.Begin(100); m.End();
        Assert.Equal(1, m.Share, 3);
    }

    [Fact]
    public void WhatDidNotComeDoesNotCount()
    {
        var m = new LoadMeter(100, T0);
        m.Begin(50); m.Report("90 %"); m.Skip();
        Assert.Equal(0, m.Share, 3);
    }

    [Fact]
    public void TheRestTakesAsLongAsTheSpeedSoFarSays()
    {
        var m = new LoadMeter(400, T0);
        Assert.Null(m.Left(T0.AddSeconds(10)));   // nothing loaded yet
        m.Begin(100); m.End();
        Assert.Null(m.Left(T0.AddSeconds(1)));
        Assert.Equal(60, m.Left(T0.AddSeconds(20))!.Value.TotalSeconds, 1);
    }
}
