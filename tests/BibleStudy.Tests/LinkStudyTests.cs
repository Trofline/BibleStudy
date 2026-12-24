using BibleStudy.Core.Canvas;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;

namespace BibleStudy.Tests;

/// <summary>The verses behind the lines of the graphs.</summary>
public class LinkStudyTests
{
    /// <summary>Genesis (2 chapters), Isaiah (2), Romans (2): nodes 0..5.</summary>
    static CrossRefGraph Graph(params RawLink[] links)
    {
        var graph = new CrossRefGraph([("GEN", 2), ("ISA", 2), ("ROM", 2)], links.GroupBy(l => (l.SrcNode, l.TgtNode)).Select(g => new GraphEdge(g.Key.SrcNode, g.Key.TgtNode, g.Count())));
        // the last verse of every chapter is 20, so that no number is cut
        graph.Links = new VerseLinkSet(graph, [.. links, .. Enumerable.Range(0, 6).Select(n => new RawLink(n, 20, n, 20, 0, -99))]);
        return graph;
    }

    static string Text(VerseSpan s) => $"{s.First.Book} {s.First.Chapter}:{s.First.Verse}-{s.Last}";
    static string[] Lines(IEnumerable<StudyPair> pairs) => [.. pairs.Select(p => Text(p.A) + " " + (p.B is { } b ? Text(b) : "") + " " + p.Votes)];

    [Fact]
    public void TheChosenBookStandsFirstWhicheverWayTheReferencePoints()
    {
        var graph = Graph(new RawLink(4, 3, 2, 5, 7, 10), new RawLink(3, 1, 5, 2, 0, 30), new RawLink(0, 1, 2, 1, 0, 50));
        Assert.Equal(["ROM 2:2-2 ISA 2:1-1 30", "ROM 1:3-3 ISA 1:5-7 10"], Lines(LinkStudy.Find(graph, LinkScope.Of("ROM"), LinkScope.Of("ISA"))));
        Assert.Equal(["ISA 2:1-1 ROM 2:2-2 30", "ISA 1:5-7 ROM 1:3-3 10"], Lines(LinkStudy.Find(graph, LinkScope.Of("ISA"), LinkScope.Of("ROM"))));
    }

    [Fact]
    public void TwoVersesThatPointToEachOtherAreOnePair()
    {
        var graph = Graph(new RawLink(4, 3, 2, 5, 0, 10), new RawLink(2, 5, 4, 3, 0, 40));
        Assert.Equal(["ROM 1:3-3 ISA 1:5-5 40"], Lines(LinkStudy.Find(graph, LinkScope.Of("ROM"), null)));
    }

    [Fact]
    public void WithoutASecondSideEverythingOutsideOfTheFirst()
    {
        var graph = Graph(new RawLink(4, 1, 5, 1, 0, 90), new RawLink(4, 1, 0, 1, 0, 5), new RawLink(2, 1, 4, 2, 0, 7), new RawLink(2, 1, 4, 9, 0, 6));
        var book = LinkStudy.Find(graph, LinkScope.Of("ROM"), null);
        Assert.Equal(["ROM 1:2-2 ISA 1:1-1 7", "ROM 1:9-9 ISA 1:1-1 6", "ROM 1:1-1 GEN 1:1-1 5"], Lines(book));
        Assert.Equal([("ISA", 2), ("GEN", 1)], LinkStudy.Partners(book));
        // a chapter also has the other chapters of its own book
        Assert.Equal(4, LinkStudy.Find(graph, LinkScope.Of("ROM", 1), null).Count);
        Assert.Equal(["ROM 1:1-1 GEN 1:1-1 5", "ROM 1:2-2 ISA 1:1-1 7", "ROM 1:9-9 ISA 1:1-1 6"], Lines(LinkStudy.InBibleOrder(book)));
    }

    [Fact]
    public void PassagesAndWordsNarrowTheList()
    {
        var pair = new StudyPair(new(new VerseRef("ROM", 1, 17)), new(new VerseRef("HAB", 2, 3), 5), 1);
        string Words(VerseSpan s) => s.First.Book == "ROM" ? "Römer\nDer Gerechte wird aus Glauben leben" : "Habakuk\nseines Glaubens leben";
        bool Finds(string typed) => LinkStudy.Matches(pair, PassageParser.Parse(typed, out _), typed.Split(' '), Words);
        Assert.True(Finds("Hab 2,4")); Assert.True(Finds("Röm 1")); Assert.False(Finds("Hab 2,6")); Assert.False(Finds("Hab 3"));
        Assert.True(Finds("glaube")); Assert.True(Finds("gerechte habakuk")); Assert.False(Finds("gerechte jona"));
    }

    [Fact]
    public void PairsLieBesideEachOtherOnACanvasAndAPassageHasOneCard()
    {
        var board = CanvasBoard.Empty.WithPairs([(("ROM 1:17", "a"), ("HAB 2:4", "b")), (("ROM 1:17", "a"), ("GAL 3:11", "c")), (("HEB 10:38", "d"), ("HAB 2:4", "b")), (("GEN 1:1", "e"), null)]);
        Assert.Equal(5, board.Cards.Count); Assert.Equal(3, board.Arrows.Count);
        var again = board.WithPairs([(("ROM 1:17", "a"), ("HAB 2:4", "b"))]);
        Assert.Equal((5, 3), (again.Cards.Count, again.Arrows.Count));
        var cards = board.WithPairs([(("JHN 1:1", "f"), ("GEN 1:2", "g"))]).Cards.Values.ToList();
        for (var i = 0; i < cards.Count; i++) for (var j = i + 1; j < cards.Count; j++)
            Assert.False(cards[i].X < cards[j].Right && cards[j].X < cards[i].Right && cards[i].Y < cards[j].Bottom && cards[j].Y < cards[i].Bottom, "two cards cover each other");
    }
}
