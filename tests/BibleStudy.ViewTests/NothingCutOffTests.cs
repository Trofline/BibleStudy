using System.Reflection;
using Avalonia.Media;
using BibleStudy.App;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;

namespace BibleStudy.ViewTests;

/// <summary>Elias: "the arc ran out of the monitor, we have to watch out everywhere". Every graph is drawn in many window sizes and at several scalings of the screen, and must stay inside.</summary>
public class NothingCutOffTests
{
    static object? Field(object of, string name) => of.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(of);

    [Fact]
    public void Arcs() => Stage.FitsEverywhere("arcs", () => { var v = new ArcCanvas(); v.Configure(Stage.Graph, 20_000, -1, Stage.Name); return v; }, v => Field(v, "_bmp") is not null,
        // the crisp arcs of the first chapter on top, the largest arc of all among them
        v => { v.GetType().GetField("_selectedNode", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(v, 0); v.InvalidateVisual(); });

    [Theory]
    [InlineData(1856, 741)] [InlineData(3376, 1000)] [InlineData(326, 480)] [InlineData(700, 160)]
    public void TheLargestArcReachesTheTopAlone(int width, int room)
    {
        var half = width / 2.0;
        foreach (var zoom in new[] { 1, 1.25, 3, 20, 150 })
        {
            var last = 0.0;
            for (var share = 0.01; share <= zoom; share += zoom / 200.0)
            {
                var height = ArcShape.Height(share * half, half, room, zoom);
                Assert.InRange(height, 0, room + 1e-6);
                Assert.True(height > last, $"zoom {zoom}: an arc {share:0.00} long is no higher than a shorter one ({height:0.0}): a flat line, as if it was cut off");
                last = height;
            }
        }
        Assert.Equal(Math.Min(half, room), ArcShape.Height(half, half, room, 1), 3);   // and the room is used
    }

    /// <summary>The glow itself (a picture of its own, cut to its size): only the middle of the longest arcs touches the highest row, not a line along the whole top.</summary>
    [Fact]
    public void TheGlowOfTheArcsHasNoFlatTop()
    {
        var links = Stage.Graph.Links!;
        foreach (var (w, h) in Stage.Sizes)
        {
            var layout = new ArcRenderer.Layout(w, h, 1);
            var pixels = ArcRenderer.Render(links, links.ByVotes, 0, links.VerseCount, layout, CancellationToken.None);
            var rows = Enumerable.Range(0, h).Select(y => Enumerable.Range(0, w).Count(x => pixels[(y * w + x) * 4] > 16 || pixels[(y * w + x) * 4 + 1] > 16 || pixels[(y * w + x) * 4 + 2] > 16)).ToList();
            var highest = rows.FindIndex(n => n > 0);
            Assert.True(highest >= 14, $"{w}x{h}: arcs up to row {highest}");
            Assert.True(rows[highest] < w * 0.15, $"{w}x{h}: the top row is {rows[highest]} wide, a flat line");
        }
    }

    [Fact]
    public void Network() => Stage.FitsEverywhere("network", () => { var v = new NetworkCanvas(); v.Layout(Stage.Graph, 400, EdgeDirection.Both, 26, Stage.Name); return v; });

    [Fact]
    public void OldAndNewTestament() => Stage.FitsEverywhere("ot-nt", () =>
    {
        var v = new RefNetView(); var pairs = Pairs();
        List<(string, string)> Of(bool ot) => BookData.UsfmIds.Where(b => BookCategories.IsOldTestament(BookCategories.Of(b)) == ot).Select(b => (b, Stage.Name(b))).ToList();
        v.SetData(Of(true), Of(false), pairs.Where(p => BookCategories.IsOldTestament(BookCategories.Of(p.Key.A)) && BookCategories.IsNewTestament(BookCategories.Of(p.Key.B))).ToDictionary(p => (p.Key.B, p.Key.A), p => p.Value));
        return v;
    });

    [Fact]
    public void Circle() => Stage.FitsEverywhere("circle", () => { var v = new ChordView(); v.SetData(BookData.UsfmIds.Select(b => (b, Stage.Name(b))).ToList(), Pairs()); return v; });

    static Dictionary<(string A, string B), int> Pairs()
    {
        var sums = new Dictionary<(string, string), int>(); var g = Stage.Graph;
        foreach (var e in g.Edges)
        {
            int a = g.BookIndexOf(e.From), b = g.BookIndexOf(e.To); if (a == b) continue;
            var key = (g.Books[Math.Min(a, b)].Book, g.Books[Math.Max(a, b)].Book);
            sums[key] = sums.GetValueOrDefault(key) + e.Weight;
        }
        return sums;
    }

    [Fact]
    public void WordsPeopleTopicsAndWriters() => Stage.FitsEverywhere("net", () =>
    {
        var data = new NetData();
        for (var i = 0; i < 22; i++) data.Nodes.Add(new NetNode("n" + i, "Knoten Nummer " + i, i % 4 == 0 ? "Römer, 1. Korinther, 2. Korinther, Galater, Epheser, Philipper, Kolosser, 1. Thessalonicher" : null, Colors.Teal, i % 5 * 8));
        for (var i = 1; i < 22; i++) { data.Edges.Add(("n0", "n" + i, i)); if (i % 3 == 0) data.Edges.Add(("n" + i, "n" + (i - 1), 4)); }
        var v = new ForceGraphView(); v.SetData(data, "n0");
        return v;
    }, null, v => { for (var i = 0; i < 640; i++) v.GetType().GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(v, null); });

    [Fact]
    public void Knowledge() => Stage.FitsEverywhere("knowledge", () =>
    {
        var v = new ForceCanvas();
        var nodes = Enumerable.Range(0, 24).Select(i => new KnowledgeNode(i % 3 == 0 ? "doc" : "verse", i % 3 == 0 ? $"Ein ziemlich langer Titel für ein Dokument zum Ausprobieren, Nummer {i}" : $"1. Thessalonicher {i},12", "k" + i, Colors.Olive)).ToList();
        v.SetData(nodes, Enumerable.Range(1, 23).Select(i => (i, i / 3)).ToList());
        return v;
    });

    /// <summary>A map goes on beyond its window; the places of the text and their names must be inside.</summary>
    [Fact]
    public void PlacesOnTheMap() => Stage.FitsEverywhere("map", () =>
    {
        var v = new MapCanvas();
        MapPlace P(string name, double lat, double lon) => new(name, name, "City", lat, lon, [1]);
        v.SetPlaces([P("Jerusalem", 31.78, 35.23), P("Antiochia in Pisidien", 38.3, 31.19), P("Rom", 41.9, 12.5), P("Babylon in Mesopotamien", 32.54, 44.42), P("Alexandria", 31.2, 29.9)]);
        return v;
    });
}
