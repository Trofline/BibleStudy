using BibleStudy.Core;
using Xunit;

namespace BibleStudy.Tests;

public class ReadingSessionTests
{
    static readonly DateTime T = new(2026, 12, 22, 20, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Only_the_time_spent_reading_counts()
    {
        var s = new ReadingSession();
        s.Set(true, T);
        s.Set(false, T.AddMinutes(5));
        Assert.Equal(TimeSpan.FromMinutes(5), s.Elapsed(T.AddMinutes(15)));
        Assert.False(s.Set(true, T.AddMinutes(15)));   // a short break: the same sitting
        Assert.Equal(TimeSpan.FromMinutes(7), s.Elapsed(T.AddMinutes(17)));
        Assert.Equal(T.AddMinutes(10), s.StartedAt(T.AddMinutes(17)));
    }

    [Fact]
    public void A_long_break_begins_a_new_sitting()
    {
        var s = new ReadingSession();
        s.Set(true, T);
        s.Set(false, T.AddMinutes(5));
        Assert.False(s.Over(T.AddMinutes(20)));
        Assert.True(s.Over(T.AddMinutes(40)));
        Assert.True(s.Set(true, T.AddMinutes(40)));
        Assert.Equal(TimeSpan.FromMinutes(1), s.Elapsed(T.AddMinutes(41)));
    }

    [Fact]
    public void Saying_the_same_twice_changes_nothing()
    {
        var s = new ReadingSession();
        Assert.False(s.Over(T));
        s.Set(true, T);
        s.Set(true, T.AddMinutes(3));
        Assert.Equal(TimeSpan.FromMinutes(4), s.Elapsed(T.AddMinutes(4)));
    }
}
