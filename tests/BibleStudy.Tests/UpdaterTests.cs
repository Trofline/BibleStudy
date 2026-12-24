using BibleStudy.Core;

namespace BibleStudy.Tests;

public class UpdaterTests
{
    [Theory]
    [InlineData("v1.2.0", "1.2.0")]
    [InlineData("1.10.3-beta", "1.10.3")]
    [InlineData("V2.0.0+abc", "2.0.0")]
    public void Parses_tags(string tag, string expected) => Assert.Equal(Version.Parse(expected), Updater.Parse(tag));

    [Fact]
    public void Newer_versions_compare_numerically() => Assert.True(Updater.Parse("v1.10.0")! > Updater.Parse("1.9.9")!);

    [Fact]
    public void Garbage_is_rejected() => Assert.Null(Updater.Parse("nightly"));

    /// <summary>A bugfix update (.github/workflows/bugfixes.yml): a pre-release "v2.0.1.1" with lists and packs only, next to the full releases.</summary>
    static string Releases(params string[] tags) => "[" + string.Join(",", tags.Select(t =>
    {
        var (v, fix) = (t[1..], t.Count(c => c == '.') == 3);
        string Asset(string name) => $$"""{"name":"{{name}}","size":1,"browser_download_url":"https://example.org/{{t}}/{{name}}"}""";
        var assets = Asset($"BibleStudy-Update-win-x64-{v}.json") + (fix ? "" : "," + Asset($"BibleStudy-Setup-{v}.exe"));
        return $$"""{"tag_name":"{{t}}","draft":false,"prerelease":{{(fix ? "true" : "false")}},"html_url":"https://example.org/{{t}}","body":"","assets":[{{assets}}]}""";
    })) + "]";

    [Theory]
    [InlineData("2.0.1", "2.0.1.2")]      // the newest one, whatever was skipped
    [InlineData("2.0.1.1", "2.0.1.2")]
    [InlineData("2.0.0", "2.0.1.2")]
    [InlineData("2.0.1.2", null)]
    public void Bugfix_updates_reach_everybody(string current, string? expected)
    {
        var info = Updater.ParseUpdate(Releases("v2.0.1.2", "v2.0.1.1", "v2.0.1", "v2.0.0"), current, portable: false, "win-x64");
        Assert.Equal(expected, info?.Version);
        if (expected is not null) Assert.EndsWith($"BibleStudy-Update-win-x64-{expected}.json", info!.ManifestUrl);
    }

    [Theory]
    [InlineData("2.0.1.12")]
    [InlineData("2.0.1")]
    public void The_next_release_is_above_every_bugfix_update(string current) =>
        Assert.Equal("2.0.2", Updater.ParseUpdate(Releases("v2.0.1.12", "v2.0.2", "v2.0.1"), current, portable: false, "win-x64")?.Version);
}
