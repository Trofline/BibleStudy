using BibleStudy.Core.Storage;
using Xunit;

namespace BibleStudy.Tests;

public class ReaderWidthTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), "bs_" + Guid.NewGuid().ToString("N") + ".json");
    public void Dispose() { try { File.Delete(_file); } catch (IOException) { } }

    [Fact]
    public void NewInstallation_UsesTheWiderText() => Assert.Equal(AppSettings.DefaultReaderWidth, AppSettings.Load(_file).ReaderWidth);

    [Fact]
    public void NarrowOldWidth_WidensOnce_LaterChoicesStay()
    {
        File.WriteAllText(_file, """{"ReaderWidth":540}""");
        var s = AppSettings.Load(_file);
        Assert.Equal(AppSettings.DefaultReaderWidth, s.ReaderWidth);

        // made narrow again after the widening: stays
        s.ReaderWidth = 600; s.Save(_file);
        Assert.Equal(600, AppSettings.Load(_file).ReaderWidth);

        // an old width that was already wider stays as it was
        File.WriteAllText(_file, """{"ReaderWidth":1100}""");
        Assert.Equal(1100, AppSettings.Load(_file).ReaderWidth);
    }
}
