using BibleStudy.Core.Storage;
using Xunit;

namespace BibleStudy.Tests;

public class AutoInstallDefaultTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), "bs_" + Guid.NewGuid().ToString("N") + ".json");
    public void Dispose() { try { File.Delete(_file); } catch (IOException) { } }

    [Fact]
    public void NewInstallation_InstallsUpdatesAutomatically() => Assert.True(AppSettings.Load(_file).AutoInstallUpdates);

    [Fact]
    public void SavedWhileDefaultWasOff_NeverTouched_TurnsOn()
    {
        File.WriteAllText(_file, """{"AutoUpdate":true,"AutoInstallUpdates":false}""");
        Assert.True(AppSettings.Load(_file).AutoInstallUpdates);
    }

    [Fact]
    public void SwitchedOffByHand_StaysOff()
    {
        var s = AppSettings.Load(_file);
        s.AutoInstallUpdates = false; s.AutoInstallChosen = true; s.Save(_file);
        Assert.False(AppSettings.Load(_file).AutoInstallUpdates);
    }

    [Fact]
    public void WithoutUpdateSearch_StaysOff()
    {
        File.WriteAllText(_file, """{"AutoUpdate":false,"AutoInstallUpdates":false}""");
        Assert.False(AppSettings.Load(_file).AutoInstallUpdates);
    }
}
