using Avalonia.Automation;

namespace BibleStudy.App;

/// <summary>Screen readers: the name of the window. What is in it gets its names when it appears, see <see cref="Spoken"/>.</summary>
public partial class MainWindow
{
    void InitAutomation() => AutomationProperties.SetName(this, "BibleStudy");
}
