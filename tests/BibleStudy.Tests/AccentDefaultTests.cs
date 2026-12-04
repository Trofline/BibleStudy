using BibleStudy.Core.Storage;
using Xunit;

namespace BibleStudy.Tests;

public class AccentDefaultTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), "bs_" + Guid.NewGuid().ToString("N") + ".json");
    public void Dispose() { try { File.Delete(_file); } catch (IOException) { } }

    [Fact]
    public void NewInstallation_StartsWithSapphire() => Assert.Equal("Saphir", AppSettings.Load(_file).Accent);

    [Fact]
    public void OldDefault_MovesToSapphireOnce_OtherChoicesStay()
    {
        File.WriteAllText(_file, """{"Accent":"Messing"}""");
        var s = AppSettings.Load(_file);
        Assert.Equal("Saphir", s.Accent);

        // chosen again after the move: stays
        s.Accent = "Messing"; s.Save(_file);
        Assert.Equal("Messing", AppSettings.Load(_file).Accent);

        File.WriteAllText(_file, """{"Accent":"Schiefer"}""");
        Assert.Equal("Schiefer", AppSettings.Load(_file).Accent);
        File.WriteAllText(_file, """{"Accent":"#123456"}""");
        Assert.Equal("#123456", AppSettings.Load(_file).Accent);
    }
}
