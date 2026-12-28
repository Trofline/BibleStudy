using BibleStudy.Core;

namespace BibleStudy.Tests;

public class ReadingReminderTests
{
    static readonly DateTime Noon = new(2026, 11, 22, 12, 0, 0);

    [Fact]
    public void Time_is_read_as_hours_and_minutes_only()
    {
        Assert.Equal(new TimeSpan(19, 30, 0), ReadingReminder.ParseTime("19:30"));
        Assert.Equal(new TimeSpan(7, 5, 0), ReadingReminder.ParseTime("7:05"));
        Assert.Null(ReadingReminder.ParseTime("25:00"));
        Assert.Null(ReadingReminder.ParseTime("abends"));
        Assert.Null(ReadingReminder.ParseTime(""));
    }

    [Fact]
    public void Not_before_the_time_and_only_while_nothing_was_read_today()
    {
        Assert.False(ReadingReminder.Due(Noon, "19:00", [], null));
        var evening = Noon.AddHours(8);
        Assert.True(ReadingReminder.Due(evening, "19:00", [], null));
        Assert.False(ReadingReminder.Due(evening, "19:00", [new DateTime(2026, 11, 22, 8, 0, 0)], null));
        Assert.True(ReadingReminder.Due(evening, "19:00", [new DateTime(2026, 11, 21, 8, 0, 0)], null));   // yesterday does not count
    }

    [Fact]
    public void The_phone_is_told_the_next_days_and_leaves_out_a_day_that_is_done()
    {
        var time = new TimeSpan(23, 30, 0);
        var today = DateOnly.FromDateTime(Noon);
        Assert.Equal([Noon.Date.AddHours(23.5), Noon.Date.AddDays(1).AddHours(23.5)], ReadingReminder.Next(Noon, time, null, 2));
        Assert.Equal(Noon.Date.AddHours(23.5), ReadingReminder.Next(Noon, time, today.AddDays(-1), 1)[0]);
        Assert.Equal(Noon.Date.AddDays(1).AddHours(23.5), ReadingReminder.Next(Noon, time, today, 1)[0]);                  // read today
        Assert.Equal(Noon.Date.AddDays(1).AddHours(23.5), ReadingReminder.Next(Noon.Date.AddHours(23.5), time, null, 1)[0]);   // just reminded
        Assert.Equal(60, ReadingReminder.Next(Noon, time, null, 60).Distinct().Count());
    }

    [Fact]
    public void The_receiver_of_the_phone_reminds_only_when_nothing_was_read_that_day()
    {
        var evening = Noon.Date.AddHours(23.5);
        var today = DateOnly.FromDateTime(evening);
        Assert.True(ReadingReminder.Due(evening, "23:30", null));
        Assert.True(ReadingReminder.Due(evening, "23:30", today.AddDays(-1)));
        Assert.False(ReadingReminder.Due(evening, "23:30", today));
        Assert.False(ReadingReminder.Due(evening.AddHours(1), "23:30", null));   // came too late, the next day has begun
    }

    [Fact]
    public void Once_a_day_unless_it_was_put_off()
    {
        var evening = Noon.AddHours(8);
        Assert.False(ReadingReminder.Due(evening, "19:00", [], DateOnly.FromDateTime(evening)));
        Assert.True(ReadingReminder.Due(evening, "19:00", [], DateOnly.FromDateTime(evening.AddDays(-1))));
        Assert.False(ReadingReminder.Due(evening, "19:00", [], DateOnly.FromDateTime(evening), evening.AddMinutes(30)));   // pause not over
        Assert.True(ReadingReminder.Due(evening, "19:00", [], DateOnly.FromDateTime(evening), evening.AddMinutes(-1)));    // pause over
    }
}
