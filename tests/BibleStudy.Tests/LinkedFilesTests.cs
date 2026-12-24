using BibleStudy.Core;
using Xunit;

namespace BibleStudy.Tests;

public class LinkedFilesTests
{
    [Theory]
    [InlineData(@"C:\Kreis\Römer 8.pdf", false)]
    [InlineData(@"C:\Kreis\Notizen.docx", false)]
    [InlineData(@"C:\Kreis\setup.exe", true)]
    [InlineData(@"C:\Kreis\setup.EXE", true)]
    [InlineData(@"C:\Kreis\setup.exe.", true)]          // Windows opens setup.exe
    [InlineData(@"C:\Kreis\setup.exe ", true)]
    [InlineData(@"C:\Kreis\setup.exe::$DATA", true)]    // an alternate data stream
    [InlineData(@"C:\Kreis\hilfe.chm", true)]
    [InlineData(@"C:\Kreis\suche.search-ms", true)]
    [InlineData(@"C:\Kreis\bild.iso", true)]
    [InlineData(@"\\server\share\Römer 8.pdf", true)]   // another computer
    [InlineData(@"//server/share/Römer 8.pdf", true)]
    [InlineData("", true)]
    public void Windows(string path, bool ask) => Assert.Equal(ask, LinkedFiles.NeedsConfirmation(path, windows: true));

    [Fact]
    public void Mac_and_Linux_ask_for_executable_files_without_an_ending()
    {
        Assert.True(LinkedFiles.NeedsConfirmation("/home/a/run", false, _ => true));
        Assert.False(LinkedFiles.NeedsConfirmation("/home/a/README", false, _ => false));
        Assert.False(LinkedFiles.NeedsConfirmation("/home/a/notes.txt", false, _ => true));   // the ending decides
        Assert.True(LinkedFiles.NeedsConfirmation("/home/a/tool.sh", false, _ => false));
        Assert.True(LinkedFiles.NeedsConfirmation("/home/a/gone", false, _ => throw new FileNotFoundException()));
        Assert.False(LinkedFiles.NeedsConfirmation("/home/a/gone", false));   // a phone: no executable files
    }
}
