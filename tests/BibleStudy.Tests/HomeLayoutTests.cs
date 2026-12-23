using BibleStudy.Core;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

public class HomeLayoutTests
{
    static readonly List<string> Usual = [HomeLayout.Hero, HomeLayout.Daily, HomeLayout.Journey, HomeLayout.Discover, HomeLayout.Recent];

    [Fact]
    public void Nothing_saved_shows_everything_in_the_usual_order()
    {
        var s = new AppSettings();
        Assert.Equal(Usual, HomeLayout.Order(s.HomeOrder));
        Assert.All(HomeLayout.Blocks, b => Assert.True(HomeLayout.Shows(s.HomeHidden, b.Id) && b.Parts.All(p => HomeLayout.Shows(s.HomeHidden, p))));
        Assert.False(s.HomeHintSeen);
    }

    [Fact]
    public void A_block_moves_one_place_and_stops_at_the_ends()
    {
        var order = HomeLayout.Move(null, HomeLayout.Daily, -1);
        Assert.Equal([HomeLayout.Daily, HomeLayout.Hero, HomeLayout.Journey, HomeLayout.Discover, HomeLayout.Recent], order);
        Assert.Equal(order, HomeLayout.Move(order, HomeLayout.Daily, -1));
        Assert.Equal(order, HomeLayout.Move(order, HomeLayout.Recent, 1));
        Assert.Equal(Usual, HomeLayout.Move(order, HomeLayout.Daily, 1));
    }

    [Fact]
    public void Unknown_and_doubled_names_go_and_missing_blocks_come_after_their_neighbour()
    {
        Assert.Equal([HomeLayout.Recent, HomeLayout.Hero, HomeLayout.Daily, HomeLayout.Journey, HomeLayout.Discover],
            HomeLayout.Order([HomeLayout.Recent, "future", HomeLayout.Hero, HomeLayout.Hero, HomeLayout.Journey]));
    }

    [Fact]
    public void Hiding_a_block_hides_its_parts_and_a_block_without_parts_goes()
    {
        Assert.False(HomeLayout.Shows([HomeLayout.Discover], HomeLayout.Globe));
        Assert.True(HomeLayout.Shows([HomeLayout.Globe], HomeLayout.Discover));
        Assert.False(HomeLayout.Shows([HomeLayout.Globe, HomeLayout.Lineage, HomeLayout.Art, HomeLayout.Rooms], HomeLayout.Discover));
    }
}
