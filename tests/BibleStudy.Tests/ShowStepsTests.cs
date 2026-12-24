using System.Text.Json;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

/// <summary>What comes next in a presentation (MainWindow.Projector).</summary>
public class ShowStepsTests
{
    [Fact]
    public void As_many_verses_follow_as_were_shown()
    {
        Assert.Equal((17, 17), ShowSteps.Next([16], 1, 1, 36));
        Assert.Equal((19, 21), ShowSteps.Next([16, 17, 18], 1, 3, 36));
        Assert.Equal((13, 15), ShowSteps.Next([16, 17, 18], -1, 3, 36));
        // single verses picked here and there: on from the last one, back from the first one
        Assert.Equal((19, 21), ShowSteps.Next([14, 16, 18], 1, 3, 36));
        Assert.Equal((11, 13), ShowSteps.Next([14, 16, 18], -1, 3, 36));
    }

    [Fact]
    public void The_edges_of_a_chapter_are_cut_and_then_left()
    {
        Assert.Equal((35, 36), ShowSteps.Next([32, 33, 34], 1, 3, 36));
        Assert.Equal((1, 2), ShowSteps.Next([3, 4, 5], -1, 3, 36));
        Assert.Null(ShowSteps.Next([36], 1, 1, 36));
        Assert.Null(ShowSteps.Next([1, 2], -1, 2, 36));
        Assert.Equal((1, 3), ShowSteps.Enter(1, 3, 54));
        Assert.Equal((52, 54), ShowSteps.Enter(-1, 3, 54));
        Assert.Equal((1, 2), ShowSteps.Enter(-1, 5, 2));   // Psalm 117 is shorter than the span
    }

    [Fact]
    public void The_own_slides_keep_their_place_when_something_is_shown_in_between()
    {
        Assert.Equal(2, ShowSteps.InList(1, 4, 1, aside: false));
        Assert.Equal(2, ShowSteps.InList(1, 4, 1, aside: true));
        Assert.Equal(1, ShowSteps.InList(1, 4, -1, aside: true));
        Assert.Equal(0, ShowSteps.InList(1, 4, -1, aside: false));
        Assert.Null(ShowSteps.InList(3, 4, 1, aside: false));
        Assert.Null(ShowSteps.InList(0, 4, -1, aside: false));
        Assert.Equal(0, ShowSteps.InList(-1, 4, 1, aside: true));   // the list was opened, none of it shown yet
        Assert.Null(ShowSteps.InList(-1, 0, 1, aside: true));
    }

    [Fact]
    public void The_own_slides_are_kept_in_the_settings()
    {
        var s = new AppSettings();
        Assert.True(s.ShowFollows && s.SpeakerView);
        s.ShowSlides.Add(new ShowSlide { Book = "JHN", Chapter = 3, Verses = [16, 18], Translation = "x", Title = "Joh 3,16.18", Note = "Frage" });
        s.ShowSlides.Add(new ShowSlide { Title = "Lied", Text = "Text" });
        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s))!.ShowSlides;
        Assert.Equal([16, 18], back[0].Verses);
        Assert.True(back[0] is { IsVerses: true, Note: "Frage" } && !back[1].IsVerses);
    }
}
