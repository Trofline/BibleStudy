using System.Xml.Linq;
using BibleStudy.Core;

namespace BibleStudy.Tests;

public class DesktopEntryTests
{
    [Theory]
    [InlineData("/opt/BibleStudy/BibleStudy")]
    [InlineData("/home/a b/Bibel 100%/BibleStudy")]
    [InlineData("/home/x/we\"ird $HOME `id` \\ dir/BibleStudy")]
    public void TheEntryStartsExactlyThisProgram(string exe)
    {
        var text = DesktopEntry.Linux(exe, "/i/icon.png", "Bibel lesen", "BibleStudy.App", links: true);
        Assert.Equal(exe, DesktopEntry.ProgramOf(text));
        Assert.Contains("MimeType=x-scheme-handler/biblestudy;\n", text);
        Assert.EndsWith(" %u", text.Split('\n').Single(l => l.StartsWith("Exec=")));
    }

    [Fact]
    public void ALineBreakInAPathMakesNoSecondLine() =>
        Assert.Single(DesktopEntry.Linux("/a\nExec=evil", "/i", "c", "w", false).Split('\n'), l => l.StartsWith("Exec="));

    [Fact]
    public void AutostartTakesNoLinks()
    {
        var text = DesktopEntry.Linux("/opt/b", "/i", "c", "w", links: false);
        Assert.DoesNotContain("%u", text);
        Assert.DoesNotContain("MimeType", text);
    }

    [Fact]
    public void OtherEntriesAreRead()
    {
        Assert.Equal("/usr/bin/x", DesktopEntry.ProgramOf("[Desktop Entry]\nExec=/usr/bin/x %u\n"));
        Assert.Null(DesktopEntry.ProgramOf("[Desktop Entry]\nName=x\n"));
    }

    [Fact]
    public void ThePlacesFollowTheSettingsOfTheSystem()
    {
        Assert.EndsWith(Path.Combine(".local", "share", "applications", DesktopEntry.FileName), DesktopEntry.MenuFile("/home/a", null));
        Assert.EndsWith(Path.Combine(".config", "autostart", DesktopEntry.FileName), DesktopEntry.AutostartFile("/home/a", "relative/is/ignored"));
        var data = Path.GetTempPath();
        Assert.StartsWith(data, DesktopEntry.MenuFile("/home/a", data));
    }

    [Fact]
    public void AMacOpensTheApp()
    {
        const string exe = "/Applications/Bibel & Co/BibleStudy.app/Contents/MacOS/BibleStudy";
        Assert.Equal("/Applications/Bibel & Co/BibleStudy.app", DesktopEntry.BundleOf(exe));
        Assert.Null(DesktopEntry.BundleOf("/opt/BibleStudy"));
        var plist = XDocument.Parse(DesktopEntry.MacAgent(exe));
        Assert.Equal(["/usr/bin/open", "/Applications/Bibel & Co/BibleStudy.app"], plist.Descendants("array").Elements("string").Select(e => e.Value));
        Assert.True(DesktopEntry.IsTranslocated("/private/var/folders/x/AppTranslocation/1/d/BibleStudy.app/Contents/MacOS/BibleStudy"));
    }
}

public class KeyNamesTests
{
    [Fact]
    public void KeysOfTheMacItselfAreNotUsed()
    {
        Assert.Equal("Control+Tab", KeyNames.MacDefault("tabnext", "Ctrl+Tab"));
        Assert.NotEqual("Ctrl+Space", KeyNames.MacDefault("loupe", "Ctrl+Space"));
        Assert.NotEqual("F11", KeyNames.MacDefault("focus", "F11"));
        Assert.Equal("Ctrl+K", KeyNames.MacDefault("quickjump", "Ctrl+K"));
        Assert.False(KeyNames.MacWhenTyping("back", true));
        Assert.True(KeyNames.MacWhenTyping("search", true));
    }

    [Theory]
    [InlineData("Ctrl+Shift+C", "⇧⌘C")]
    [InlineData("Control+Shift+Tab", "⌃⇧⇥")]
    [InlineData("Alt+Left", "⌥←")]
    [InlineData("Ctrl+D0", "⌘0")]
    [InlineData("Ctrl+D", "⌘D")]
    [InlineData("Ctrl", "⌘")]
    [InlineData("", "")]
    public void AMacShowsItsOwnSigns(string gesture, string shown) => Assert.Equal(shown, KeyNames.PrettyMac(gesture));
}
