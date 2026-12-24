using System.Net;
using BibleStudy.Core;

namespace BibleStudy.Tests;

/// <summary>The messages to everybody (MESSAGES.md): written by hand on GitHub, so mistakes must never reach the wrong people.</summary>
public class BroadcastsTests
{
    const string Beta = """
        <!-- how to
        # Not a message
        -->
        # Try the beta
        until: 2027-01-31
        for: pc
        button: Open the settings
        link: beta

        Every change **at once**.
        Note: it can have bugs.

        ## de: Teste die Beta
        button: Einstellungen öffnen

        Jede Änderung sofort.

        # Hello

        Only English.
        """;

    static readonly DateOnly Day = new(2027, 1, 31);

    [Theory, InlineData("\n"), InlineData("\r\n")]
    public void Messages_are_read_with_settings_and_languages(string lineEnd)
    {
        var list = Broadcasts.Parse(Beta.ReplaceLineEndings(lineEnd), out var problems);
        Assert.Empty(problems);
        Assert.Equal(["try the beta", "hello"], list.Select(m => m.Id));
        var m = list[0];
        Assert.Equal(Broadcasts.BetaLink, m.Link);
        Assert.Equal(new BroadcastText("Teste die Beta", "Jede Änderung sofort.", "Einstellungen öffnen"), m.In("de"));
        Assert.Equal(new BroadcastText("Try the beta", "Every change **at once**.\nNote: it can have bugs.", "Open the settings"), m.In("fr"));
        Assert.Equal("Hello", list[1].In("de").Title);
    }

    [Fact]
    public void Shown_only_on_the_named_systems_and_until_the_last_day()
    {
        var list = Broadcasts.Parse(Beta, out _);
        Assert.True(list[0].Fits("windows", Day));
        Assert.True(list[0].Fits("linux", Day));
        Assert.False(list[0].Fits("iphone", Day));
        Assert.False(list[0].Fits("windows", Day.AddDays(1)));
        Assert.True(list[1].Fits("android", Day.AddYears(5)));
    }

    [Theory]
    [InlineData("for: iphnoe")]
    [InlineData("until: 31.01.2027")]
    [InlineData("untill: 2027-01-31")]
    [InlineData("button: Open\nlink: file:///C:/Windows/notepad.exe")]
    [InlineData("button: Open\nlink: http://example.com")]
    [InlineData("button: Open")]
    [InlineData("link: beta")]
    public void A_mistake_leaves_only_that_message_out(string settings)
    {
        var list = Broadcasts.Parse($"# Wrong\n{settings}\n\nText\n\n# Right\n\nText", out var problems);
        Assert.Equal("right", Assert.Single(list).Id);
        Assert.Contains("Wrong", Assert.Single(problems));
    }

    [Fact]
    public void An_own_id_survives_a_new_title_and_must_be_unique()
    {
        Assert.Equal("x1", Assert.Single(Broadcasts.Parse("# New title\nid: x1\n\nText", out _)).Id);
        Assert.Single(Broadcasts.Parse("# A\nid: x1\n\nText\n\n# B\nid: x1\n\nText", out var problems));
        Assert.Single(problems);
    }

    [Theory, InlineData(""), InlineData("404: Not Found"), InlineData("<!-- # never closed")]
    public void Nothing_to_show(string file) => Assert.Empty(Broadcasts.Parse(file, out _));

    /// <summary>The real file: this fails when a message on GitHub has a mistake (the program leaves such a message out).</summary>
    [Fact]
    public void The_file_in_the_repository_has_no_mistakes()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "BibleStudy.slnx"))) d = d.Parent;
        Broadcasts.Parse(File.ReadAllText(Path.Combine(d!.FullName, "MESSAGES.md")), out var problems);
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    sealed class Answer(HttpStatusCode code, string text) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(text) });
    }

    [Fact]
    public async Task Loads_from_GitHub()
    {
        Assert.Equal(2, (await Broadcasts.LoadAsync(new HttpClient(new Answer(HttpStatusCode.OK, Beta)))).Count);
        await Assert.ThrowsAsync<HttpRequestException>(() => Broadcasts.LoadAsync(new HttpClient(new Answer(HttpStatusCode.NotFound, "no"))));
    }
}
