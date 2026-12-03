using BibleStudy.Core;

namespace BibleStudy.Tests;

public class TapTargetsTests
{
    // a footnote letter as the phone draws it: about 7 × 20 points
    static readonly (double, double, double, double) Letter = (100, 40, 7, 20);

    [Fact]
    public void ATapBesideASmallLetterStillHitsIt()
    {
        Assert.Equal(0, TapTargets.Nearest([Letter], 103, 50));        // on it
        Assert.Equal(0, TapTargets.Nearest([Letter], 85, 50));         // 15 points to the left
        Assert.Equal(0, TapTargets.Nearest([Letter], 120, 33));        // right and above
    }

    [Fact]
    public void TheTapBoxIsAbout44PointsAcross()
    {
        // 7 wide: 18.5 points to spare on each side; 20 high: 12 above and below
        Assert.Equal(0, TapTargets.Nearest([Letter], 100 - 18, 50));
        Assert.Equal(-1, TapTargets.Nearest([Letter], 100 - 19, 50));
        Assert.Equal(0, TapTargets.Nearest([Letter], 103, 40 + 20 + 11));
        Assert.Equal(-1, TapTargets.Nearest([Letter], 103, 40 + 20 + 13));
    }

    [Fact]
    public void TwoLettersCloseTogetherSplitTheSpaceBetweenThem()
    {
        var second = (130.0, 40.0, 7.0, 20.0);
        Assert.Equal(0, TapTargets.Nearest([Letter, second], 112, 50));
        Assert.Equal(1, TapTargets.Nearest([Letter, second], 125, 50));
    }

    [Fact]
    public void NoTargetsNoHit() => Assert.Equal(-1, TapTargets.Nearest([], 0, 0));
}
