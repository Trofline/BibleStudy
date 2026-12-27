using BibleStudy.Core;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

public class HomeLayoutTests
{
    static readonly List<string> Usual = [HomeLayout.Hero, HomeLayout.Devotion, HomeLayout.Daily, HomeLayout.Journey, HomeLayout.Discover, HomeLayout.Recent];

    [Fact]
    public void Nothing_saved_shows_everything_in_the_usual_order()
    {
        var s = new AppSettings();
        Assert.Equal(Usual, HomeLayout.Order(s.HomeOrder));
        var leftOut = HomeLayout.LeftOut(s.HomeHidden, s.HomeAdded);
        Assert.All(HomeLayout.Blocks, b => Assert.True(HomeLayout.Shows(leftOut, b.Id) && b.Parts.All(p => HomeLayout.Shows(leftOut, p) != HomeLayout.Extras.Contains(p))));
        Assert.False(s.HomeHintSeen);
    }

    [Fact]
    public void A_block_moves_one_place_and_stops_at_the_ends()
    {
        var order = HomeLayout.Move(null, HomeLayout.Devotion, -1);
        Assert.Equal([HomeLayout.Devotion, HomeLayout.Hero, HomeLayout.Daily, HomeLayout.Journey, HomeLayout.Discover, HomeLayout.Recent], order);
        Assert.Equal(order, HomeLayout.Move(order, HomeLayout.Devotion, -1));
        Assert.Equal(order, HomeLayout.Move(order, HomeLayout.Recent, 1));
        Assert.Equal(Usual, HomeLayout.Move(order, HomeLayout.Devotion, 1));
    }

    [Fact]
    public void Unknown_and_doubled_names_go_and_missing_blocks_come_after_their_neighbour()
    {
        Assert.Equal([HomeLayout.Recent, HomeLayout.Hero, HomeLayout.Devotion, HomeLayout.Daily, HomeLayout.Journey, HomeLayout.Discover],
            HomeLayout.Order([HomeLayout.Recent, "future", HomeLayout.Hero, HomeLayout.Hero, HomeLayout.Journey]));
    }

    [Fact]
    public void Hiding_a_block_hides_its_parts_and_a_block_without_parts_goes()
    {
        Assert.False(HomeLayout.Shows([HomeLayout.Discover], HomeLayout.Globe));
        Assert.True(HomeLayout.Shows([HomeLayout.Globe], HomeLayout.Discover));
        Assert.False(HomeLayout.Shows([HomeLayout.Globe, HomeLayout.Lineage, HomeLayout.Art, HomeLayout.Rooms, .. HomeLayout.Extras], HomeLayout.Discover));
    }

    [Fact]
    public void A_further_view_is_there_once_it_was_added()
    {
        Assert.False(HomeLayout.Shows(HomeLayout.LeftOut([], []), HomeLayout.Family));
        Assert.True(HomeLayout.Shows(HomeLayout.LeftOut([], [HomeLayout.Family]), HomeLayout.Family));
        Assert.False(HomeLayout.Shows(HomeLayout.LeftOut([HomeLayout.Discover], [HomeLayout.Family]), HomeLayout.Family));
        // the usual four left out: the block stays as long as something was added to it
        List<string> four = [HomeLayout.Globe, HomeLayout.Lineage, HomeLayout.Art, HomeLayout.Rooms];
        Assert.False(HomeLayout.Shows(HomeLayout.LeftOut(four, []), HomeLayout.Discover));
        Assert.True(HomeLayout.Shows(HomeLayout.LeftOut(four, [HomeLayout.Canvas]), HomeLayout.Discover));
    }
}
