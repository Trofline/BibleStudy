namespace BibleStudy.App;

/// <summary>What kind of device the program runs on. A phone (Android, iPhone) has one screen view instead of windows, no keyboard shortcuts and no PC tools.</summary>
static class AppPlatform
{
    public static bool IsMobile { get; } = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || Environment.GetEnvironmentVariable("BIBLESTUDY_PHONE") == "1";   // the variable is for trying the phone layout on a PC

    /// <summary>Whether other programs and a file system of the person's own are there (AI command lines, local API, folders to watch). Not on a phone and not in the browser.</summary>
    public static bool IsPc { get; } = !IsMobile && !OperatingSystem.IsBrowser();

    /// <summary>Whether the system shows the reminder to read by itself while the program is closed (the notifications of a phone, see ReadingAlarm.cs).</summary>
    public static bool ReminderWhenClosed { get; } = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
}
