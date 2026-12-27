#if !MOBILE
using System.Diagnostics;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// What the program enters for this user on a Mac and under Linux: starting at login and, under Linux, the entry in the application menu with its
/// icon and the links "biblestudy://" (on a Mac the app itself declares them). No administrator is needed, and nothing is entered unasked.
/// </summary>
static class DesktopFiles
{
    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static string Menu => DesktopEntry.MenuFile(Home, Environment.GetEnvironmentVariable("XDG_DATA_HOME"));

    /// <summary>The program file to enter; null when started through "dotnet run".</summary>
    public static string? Program => Environment.ProcessPath is { } exe && !Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase) ? exe : null;

    public static string Autostart => OperatingSystem.IsMacOS() ? DesktopEntry.AgentFile(Home) : DesktopEntry.AutostartFile(Home, Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"));

    public static bool InMenu => File.Exists(Menu);

    public static void SetAutostart(bool on)
    {
        if (!on) { File.Delete(Autostart); return; }
        if (Program is { } exe) Write(Autostart, OperatingSystem.IsMacOS() ? DesktopEntry.MacAgent(exe) : Entry(exe, links: false));
    }

    public static void AddToMenu()
    {
        if (Program is not { } exe) return;
        Write(Menu, Entry(exe, links: true));
        // both only speed things up or settle which program takes the links; a system without them reads the entry all the same
        Try("update-desktop-database", Path.GetDirectoryName(Menu)!);
        Try("xdg-mime", "default", DesktopEntry.FileName, "x-scheme-handler/biblestudy");
    }

    /// <summary>At every start: entries whose program file is gone (the folder was moved or replaced) point to this one again.</summary>
    public static void Follow()
    {
        if (Program is not { } exe) return;
        try
        {
            foreach (var (file, links) in new[] { (Menu, true), (Autostart, false) })
                if (File.Exists(file) && DesktopEntry.ProgramOf(File.ReadAllText(file)) is { } old && old != exe && !File.Exists(old)) Write(file, Entry(exe, links));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ErrorLog.Write(ex); }
    }

    static string Entry(string exe, bool links)
    {
        var icon = Path.Combine(AppPaths.Root, "app-icon.png");
        if (!File.Exists(icon))
        {
            Directory.CreateDirectory(AppPaths.Root);
            using var from = Avalonia.Platform.AssetLoader.Open(new Uri("avares://BibleStudy.App/Assets/app.png"));
            using var to = File.Create(icon);
            from.CopyTo(to);
        }
        return DesktopEntry.Linux(exe, icon, Loc.L("Bibel lesen und studieren"), "BibleStudy.App", links);
    }

    static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    static void Try(string program, params string[] args)
    {
        try { using var _ = Process.Start(new ProcessStartInfo(program, args) { UseShellExecute = false }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { /* not installed */ }
    }
}
#endif
