using BibleStudy.Core;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using Xunit;

namespace BibleStudy.Tests;

/// <summary>The lists behind the globe and the line from Adam to Jesus: complete in every language and true to the lists of the Bible.</summary>
public class JourneysAndLineageTests
{
    static void RealVerse(VerseRef r)
    {
        Assert.Contains(r.Book, BookData.UsfmIds);
        Assert.InRange(r.Chapter, 1, AudioBible.Chapters(r.Book));
        Assert.True(r.Verse >= 1);
    }

    [Fact]
    public void EveryRowHasAllLanguages()
    {
        foreach (var file in new[] { "data/journeys.txt", "data/lineage.txt" })
            foreach (var group in NamedLists.Rows(file).GroupBy(r => r[0]))
            {
                Assert.Single(group.Select(r => r.Length).Distinct());   // as many columns as the others of its kind
                if (group.Key is "D" or "E") Assert.All(group, r => Assert.All(r.Skip(1), x => Assert.NotEqual("", x.Trim())));
            }
    }

    [Fact]
    public void JourneysStandOnTheGlobe()
    {
        var journeys = Journey.Load();
        Assert.Equal(6, journeys.Count);
        Assert.Equal(journeys.Count, journeys.Select(j => j.Id).Distinct().Count());
        foreach (var j in journeys)
        {
            Assert.True(j.Stops.Count >= 5, j.Name);
            foreach (var s in j.Stops)
            {
                RealVerse(s.Verse);
                Assert.NotEqual("", s.Name); Assert.NotEqual("", s.Text);
                Assert.InRange(s.Longitude, 10, 50); Assert.InRange(s.Latitude, 24, 46);   // from Rome to Ur
                Assert.NotEmpty(s.Way);
            }
        }
    }

    [Fact]
    public void TheLineIsUnbroken()
    {
        var people = Lineage.Load();
        Assert.Equal("adam", people[0].Id); Assert.Equal("jesus", people[^1].Id);
        var known = new HashSet<string>();
        foreach (var p in people)
        {
            RealVerse(p.Verse); Assert.NotEqual("", p.Name);
            Assert.True(p.Id == "adam" || p.Fathers.Count > 0, p.Id);
            Assert.All(p.Fathers, f => Assert.Contains(f, known));   // the father stands before the child
            Assert.True(known.Add(p.Id), p.Id);
            Assert.All(p.Kin, k => RealVerse(k.Verse));
        }
        // everyone in it leads to Jesus
        Assert.All(people, p => Assert.Contains("jesus", Lineage.Through(people, p.Id)));
        Assert.All(people, p => Assert.Contains("adam", Lineage.Through(people, p.Id)));
    }

    [Fact]
    public void MatthewCountsThreeTimesFourteen()
    {
        // Matthew 1:17: Abraham to David, David to the exile, the exile to the Christ (Jeconiah stands at the turn)
        var people = Lineage.Load();
        var matthew = people.Where(p => p.Lane is LineageLane.Both or LineageLane.Matthew && p.Id != "cainan").Select(p => p.Id).ToList();
        int At(string id) => matthew.IndexOf(id);
        Assert.Equal(14, At("david") - At("abraham") + 1);
        Assert.Equal(14, At("jechoniah") - At("david"));
        Assert.Equal(13, At("jesus") - At("jechoniah"));   // fourteen with Jeconiah himself
    }

    [Fact]
    public void ThroughAPersonOfOneListLeavesTheOtherOut()
    {
        var people = Lineage.Load();
        var on = Lineage.Through(people, "nathan");
        Assert.Contains("david", on); Assert.Contains("shealtiel", on); Assert.DoesNotContain("solomon", on);
    }
}
