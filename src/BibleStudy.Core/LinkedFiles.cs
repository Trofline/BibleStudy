namespace BibleStudy.Core;

/// <summary>
/// Whether opening the file linked to a document needs the user's yes first. The link can come from outside (a shared vault, a vault received
/// while studying together, the AI tools), so a program, a script or a file on another computer only opens when the user says so.
/// </summary>
public static class LinkedFiles
{
    /// <summary>Files that run something when they are opened (a program, a script, a shortcut, a help file, a disk image).</summary>
    static readonly HashSet<string> RunnableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".psd1", ".ps1xml", ".vb", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".wsc", ".ws",
        ".msi", ".msp", ".mst", ".scr", ".pif", ".lnk", ".url", ".website", ".hta", ".cpl", ".jar", ".reg", ".sh", ".command", ".app", ".appref-ms",
        ".application", ".xbap", ".msc", ".scf", ".inf", ".chm", ".hlp", ".gadget", ".msh", ".msh1", ".msh2", ".mshxml", ".xll", ".diagcab",
        ".library-ms", ".search-ms", ".searchconnector-ms", ".settingcontent-ms", ".iso", ".img", ".vhd", ".vhdx",
        ".msix", ".msixbundle", ".appx", ".appxbundle", ".appinstaller",
        // macOS and Linux
        ".tool", ".terminal", ".workflow", ".action", ".scpt", ".applescript", ".pkg", ".mpkg", ".dmg", ".desktop", ".appimage", ".run", ".bin",
        ".deb", ".rpm", ".py", ".pl", ".rb", ".bash", ".zsh", ".csh", ".fish",
    };

    /// <summary>
    /// True when the user must confirm before the file opens: a program or script by its ending; a name Windows reads differently from how it is
    /// written ("Bild.exe." or "Bild.exe " opens "Bild.exe", "Bild.exe::$DATA" too), whose ending therefore says nothing; a file on another
    /// computer ("\\server\…"), which Windows fetches from the network; on a Mac or Linux a file without an ending that is marked as executable
    /// (<paramref name="executable"/> is asked only then).
    /// </summary>
    public static bool NeedsConfirmation(string path, bool windows, Func<string, bool>? executable = null)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal)) return true;
        var name = AnyPath.FileName(path);
        if (name.Length == 0 || name.TrimEnd('.', ' ') != name) return true;
        if (windows && name.Contains(':')) return true;   // an alternate data stream
        var ext = Path.GetExtension(name);
        if (RunnableExtensions.Contains(ext)) return true;
        if (windows || ext.Length > 0) return false;
        try { return executable?.Invoke(path) ?? false; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>On a Mac or Linux: the file is marked as executable (a Mac opens such a file in the Terminal and runs it).</summary>
    public static bool IsExecutable(string path) =>
        !OperatingSystem.IsWindows() && (File.GetUnixFileMode(path) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;
}
