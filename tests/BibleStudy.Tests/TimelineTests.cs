using BibleStudy.Core;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;
using Xunit;

namespace BibleStudy.Tests;

/// <summary>The timeline: complete in every language, real passages, in order, and an axis that runs forward without a jump.</summary>
public class TimelineTests
{
    static readonly Timeline Line = Timeline.Load();
    static TimelineItem Item(string id) => Line.Items.Single(i => i.Id.StartsWith(id, StringComparison.Ordinal));

    [Fact]
    public void EveryRowHasAllLanguages()
    {
        foreach (var group in NamedLists.Rows("data/timeline.txt").GroupBy(r => r[0]))
        {
            Assert.Single(group.Select(r => r.Length).Distinct());
            foreach (var r in group)
            {
                var names = r[^5..];
                Assert.True(names.All(n => n.Length > 0) || group.Key == "E" && r[2] is not ("event" or "period") && names.All(n => n.Length == 0), r[1]);
            }
        }
        Assert.Equal(Line.Items.Count, Line.Items.Select(i => i.Id).Distinct().Count());
        Assert.All(Line.Items, i => Assert.NotEqual("", i.Name));
    }

    [Fact]
    public void PassagesAreReal()
    {
        foreach (var i in Line.Items)
        {
            Assert.NotEmpty(i.Passages);
            foreach (var p in i.Passages)
            {
                Assert.Contains(p.Ref.Book, BookData.UsfmIds);
                Assert.InRange(p.Ref.Chapter, 1, AudioBible.Chapters(p.Ref.Book));
                Assert.True(p.End >= p.Ref.Verse, i.Id);
            }
        }
    }

    [Fact]
    public void EventsThatTheDataDatesToTheDayAreThere()
    {
        // "0030-04-04" was no number: crucifixion, Pentecost and Paul's journeys were missing
        Assert.Equal(30, Item("crucifixion-and-burial").Year);
        Assert.Equal(30, Item("the-holy-spirit-comes").Year);
        Assert.Equal(45, Item("barnabas-and-saul-go-to-cyprus").Year);
    }

    [Fact]
    public void EventsStandInTheirOrder()
    {
        string[] order = ["exodus-from-egypt", "ten-commandments-given", "own-golden-calf", "tabernacle-built", "triumphal-entry", "the-last-supper", "crucifixion-and-burial", "resurrection-and-ascension", "jesus-ascends-to-heaven", "the-holy-spirit-comes", "stephen-is-stoned", "saul-is-converted"];
        var at = order.Select(o => Item(o).At).ToList();
        Assert.Equal(at.Order(), at);
        Assert.Equal("jesus", Line.EpochAt(Item("resurrection-and-ascension").At).Id);
        Assert.Equal("jesus", Line.EpochAt(Item("jesus-ascends-to-heaven").At).Id);
        Assert.Equal("church", Line.EpochAt(Item("the-holy-spirit-comes").At).Id);
    }

    [Fact]
    public void YearsAreCountedWithoutAYearZero()
    {
        Assert.Equal("4004 v. Chr.", Timeline.YearText(Item("creation-of-all-things").Year));   // Ussher
        Assert.Equal("1 v. Chr.", Timeline.YearText(0));
        Assert.Equal("1 n. Chr.", Timeline.YearText(1));
    }

    [Fact]
    public void LivesAreAsLongAsTheBibleSays()
    {
        foreach (var (id, years) in new[] { ("adam", 930), ("methuselah", 969), ("noah", 950), ("abraham", 175), ("isaac", 180), ("jacob", 147), ("joseph", 110), ("moses", 120), ("joshua", 110) })
            Assert.Equal(years, Item("lifetime-of-" + id).Years);
    }

    [Fact]
    public void TheAxisRunsForward()
    {
        var a = Line.Axis; double before = -1;
        for (var t = a.First; t <= a.Last; t += 0.25)
        {
            var x = a.X(t);
            Assert.True(x >= before); before = x;
            Assert.InRange(a.T(x), t - 0.01, t + 0.01);
        }
        Assert.Equal(Line.Epochs.Sum(e => e.Width), a.Length, 3);
        Assert.All(Line.Items, i => Assert.InRange(i.At, a.First, a.Last));
    }

    [Theory, InlineData(12), InlineData(3), InlineData(0.6)]
    public void WrittenYearsKeepTheirDistance(double gap)
    {
        var ticks = Line.Axis.Ticks(0, Line.Axis.Length, gap).ToList();
        Assert.True(ticks.Count > 3);
        foreach (var (a, b) in ticks.Zip(ticks.Skip(1))) Assert.True(Line.Axis.X(b) - Line.Axis.X(a) >= gap * 0.97, $"{a} {b}");
    }

    [Fact]
    public void NoStretchLiesOnAnother()
    {
        var bars = Line.Bars(_ => true);
        foreach (var row in bars.GroupBy(b => b.Row))
        {
            var sorted = row.OrderBy(b => b.From).ToList();
            foreach (var (a, b) in sorted.Zip(sorted.Skip(1))) Assert.True(b.From >= a.To, $"{a.Item.Id} / {b.Item.Id}");
        }
        Assert.All(bars, b => Assert.True(b.To >= b.From, b.Item.Id));
        Assert.All(bars.Where(b => b.Item.Kind == TimelineKind.Judah), b => Assert.Equal(0, b.Row));
        Assert.Equal(Line.Items.Count(i => !i.IsEvent), bars.Count);
        Assert.InRange(bars.Max(b => b.Row), 5, 13);
    }

    [Fact]
    public void EventsAreFoundInAnyLanguage()
    {
        foreach (var term in new[] { "Taufe", "Baptism", "Bautismo", "Крещение" })
            Assert.Contains(Line.Named(term, OriginalSearch.NameMatches), i => i.Id.StartsWith("john-baptizes-jesus", StringComparison.Ordinal));
        Assert.NotEmpty(Line.Named("Exodus", OriginalSearch.NameMatches)); Assert.NotEmpty(Line.Named("Crucifixion", OriginalSearch.NameMatches));
    }
}
