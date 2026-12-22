using BibleStudy.Core;

namespace BibleStudy.Tests;

public class ReleaseHighlightsTests
{
    [Fact]
    public void ReadsKindTitleAndText()
    {
        var list = ReleaseHighlights.Parse("**Kind of update:** New feature\n\nSome words.\n### New\n- **[New feature]** **Several tabs:** like tabs in a `browser`. More.\n- **[Improvement]** **Faster:** less waiting.\n- **[Bug fix]** The app no longer closes.\n- **[Mini-Feature]** **Knopf:** neu.\n- plain line");
        Assert.Equal([ChangeKind.Feature, ChangeKind.Improvement, ChangeKind.Fix, ChangeKind.MiniFeature], list.Select(h => h.Kind));
        Assert.Equal(("Several tabs", "Like tabs in a browser. More."), (list[0].Title, list[0].Text));
        Assert.Equal(("", "The app no longer closes."), (list[2].Title, list[2].Text));
    }

    [Fact]
    public void ShortEndsAtASentenceOrAWord()
    {
        Assert.Equal("One two.", ReleaseHighlights.Short("One two. Three four five.", 12));
        Assert.Equal("One two …", ReleaseHighlights.Short("One two three four", 9));
        Assert.Equal("One", ReleaseHighlights.Short("One", 9));
    }

    /// <summary>Every item of the release notes in the repository is understood, in both languages.</summary>
    [Fact]
    public void ReadsTheRealNotes()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "release-notes"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var notes = File.ReadAllText(Path.Combine(dir, "release-notes", "2.0.0.md"));
        foreach (var lang in new[] { "de", "en" })
        {
            var list = ReleaseHighlights.Parse(Updater.NotesFor(notes, lang));
            Assert.Equal(10, list.Count);
            Assert.Equal(6, list.Count(h => h.Kind == ChangeKind.Feature));
            Assert.All(list.Where(h => h.Kind != ChangeKind.Fix), h => Assert.True(h.Title.Length > 0 && h.Text.Length > 0));
        }
    }
}
