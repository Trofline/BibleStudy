using Avalonia;
using System;

namespace BibleStudy.App;

class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Contains(DeltaFinish.CheckArgument)) { Environment.Exit(DeltaFinish.CheckAndExit()); return; }   // a new version tried out after installing, no window
        if (args.Contains(UpdateWindow.Argument)) { BuildAvaloniaApp().With(new MacOSPlatformOptions { ShowInDock = false }).StartWithClassicDesktopLifetime(args); return; }   // only the small window that stays while the program updates itself
        // a click on a link biblestudy://Joh3,16 while the program already runs: the open program shows the passage, this start ends
        // (before the update check: a start without a window must not count as a failed try of a new version)
        if (LinkInbox.FromArgs(args) is { } link && LinkInbox.SendToRunning(link)) return;
        DeltaFinish.AtStart();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        if (DeltaFinish.Run()) Environment.Exit(0);   // a quick update waited for the program to end
    }

    /// <summary>How Windows puts the frames on the screen. BIBLESTUDY_COMPOSITION / BIBLESTUDY_RENDER pick one by hand (to compare frame rates
    /// on fast monitors); otherwise Avalonia's own order.</summary>
    static Win32PlatformOptions Win32Options()
    {
        var o = new Win32PlatformOptions();
        if (Enum.TryParse<Win32CompositionMode>(Environment.GetEnvironmentVariable("BIBLESTUDY_COMPOSITION"), true, out var c)) o.CompositionMode = [c];
        if (Enum.TryParse<Win32RenderingMode>(Environment.GetEnvironmentVariable("BIBLESTUDY_RENDER"), true, out var r)) o.RenderingMode = [r];
        return o;
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(Win32Options())
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
