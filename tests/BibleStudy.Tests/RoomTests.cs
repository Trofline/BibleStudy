using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Rooms;
using Xunit;

namespace BibleStudy.Tests;

/// <summary>The places in 3D: every station has its words in every language, stands free, and can be reached on foot.</summary>
public class RoomTests
{
    public static IEnumerable<object[]> Places => Ids.Select(id => new object[] { id });
    static readonly string[] Ids = ["tabernacle", "solomon", "herod", "ezekiel", "ark"];

    [Fact]
    public void EveryRowHasAllLanguages()
    {
        foreach (var group in NamedLists.Rows("data/rooms.txt").GroupBy(r => r[0]))
        {
            Assert.All(group, r => Assert.Equal(group.Key == "R" ? 18 : 13, r.Length));
            Assert.All(group, r => Assert.All(r, x => Assert.NotEqual("", x)));
        }
        foreach (var verse in RoomInfo.Load().SelectMany(p => p.Stations.SelectMany(s => s.Verses).Append(p.Verse)))
        {
            Assert.Contains(verse.Book, BookData.UsfmIds);
            Assert.InRange(verse.Chapter, 1, BibleStudy.Core.AudioBible.Chapters(verse.Book)); Assert.True(verse.Verse >= 1);
        }
    }

    [Fact]
    public void ListAndPlansNameTheSamePlaces() => Assert.Equal(Ids.Order(), RoomInfo.Load().Select(p => p.Id).Order());

    [Theory, MemberData(nameof(Places))]
    public void StationsMatchAndCanBeWalkedTo(string id)
    {
        var room = Room.Build(id, light: false);
        Assert.Equal(RoomInfo.Load().Single(p => p.Id == id).Stations.Select(s => s.Id), room.Spots.Select(s => s.Id));
        foreach (var s in room.Spots)
        {
            Assert.True((room.Free(s.At) - s.At).Length() < 0.05f, $"{s.Id}: stands in something");
            Assert.True(MathF.Abs(room.FloorAt(s.At.X, s.At.Z, s.At.Y) - s.At.Y) < 0.1f, $"{s.Id}: not on the floor");
        }
        var (line, _) = room.Line();
        for (var i = 1; i < line.Count; i++) Assert.True(room.Clear(line[i - 1], line[i]), $"something stands between {line[i - 1]} and {line[i]}");
        for (var i = 1; i < room.Spots.Count; i++)
        {
            Assert.True(room.WayTo(room.Spots[i - 1].At, i).Count > 1, $"no way {room.Spots[i - 1].Id} > {room.Spots[i].Id}");
            Assert.True(room.WayTo(room.Spots[i].At, 0).Count > 1, $"no way back from {room.Spots[i].Id}");
        }
    }

    /// <summary>The ark can be looked into in the tabernacle and in Solomon's temple; the later temple had none.</summary>
    [Theory, InlineData("tabernacle", true), InlineData("solomon", true), InlineData("herod", false), InlineData("ezekiel", false), InlineData("ark", false)]
    public void TheArkOpens(string id, bool opens)
    {
        var room = Room.Build(id, light: false);
        Assert.Equal(opens, room.Opens >= 0);
        if (!opens) return;
        var spot = room.Spots[room.Opens]; var eye = spot.At + new System.Numerics.Vector3(0, Room.Eye, 0); var tablets = room.Tree.All.First(f => f.Look.Stuff == Stuff.LawOne);
        Assert.Equal("ark", room.Spots[room.Opens - 1].Id);
        Assert.True(room.Tree.Hit(eye, tablets.Corners.Aggregate(System.Numerics.Vector3.Zero, (s, c) => s + c.P) / tablets.Corners.Length, out _)!.Lid);
        Assert.Contains(room.Tree.Hit(eye, eye + (tablets.Corners.Aggregate(System.Numerics.Vector3.Zero, (s, c) => s + c.P) / tablets.Corners.Length - eye) * 1.1f, out _, false, true)!.Look.Stuff, new[] { Stuff.LawOne, Stuff.LawTwo });
    }

    [Fact]
    public void WallsHold()
    {
        var room = Room.Build("tabernacle", light: false);
        var from = room.Spots[1].At;
        // straight to the north, through the hangings of the court
        var to = room.Walk(from, new System.Numerics.Vector2(0, -60));
        Assert.True(from.Z - to.Z < 30, $"walked out: {to}");
    }
}
