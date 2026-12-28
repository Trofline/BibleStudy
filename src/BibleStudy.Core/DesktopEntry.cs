using System.Security;
using System.Text;

namespace BibleStudy.Core;

/// <summary>
/// The files with which a Linux desktop and a Mac know a program: the entry in the application menu (freedesktop.org "Desktop Entry"), the entry
/// that starts it at login, and the LaunchAgent of a Mac. Only the texts and places; writing them is up to the program.
/// </summary>
public static class DesktopEntry
{
    public const string FileName = "io.github.trofline.biblestudy.desktop";
    public const string AgentName = "io.github.trofline.biblestudy.plist";

    /// <summary>~/.local/share/applications (or where XDG_DATA_HOME points): the application menu of this user.</summary>
    public static string MenuFile(string home, string? xdgData) => Path.Combine(Path.IsPathRooted(xdgData) ? xdgData! : Path.Combine(home, ".local", "share"), "applications", FileName);

    /// <summary>~/.config/autostart (or where XDG_CONFIG_HOME points).</summary>
    public static string AutostartFile(string home, string? xdgConfig) => Path.Combine(Path.IsPathRooted(xdgConfig) ? xdgConfig! : Path.Combine(home, ".config"), "autostart", FileName);

    public static string AgentFile(string home) => Path.Combine(home, "Library", "LaunchAgents", AgentName);

    /// <param name="exe">The program file.</param>
    /// <param name="icon">The picture (a full path).</param>
    /// <param name="comment">One line about the program, in the language of the user.</param>
    /// <param name="wmClass">The class of the program's windows: the dock then shows them under this entry, with its icon.</param>
    /// <param name="links">Also the program for links "biblestudy:".</param>
    public static string Linux(string exe, string icon, string comment, string wmClass, bool links)
    {
        var sb = new StringBuilder("[Desktop Entry]\nType=Application\nVersion=1.0\nName=BibleStudy\n");
        sb.Append("Comment=").Append(Value(comment)).Append('\n');
        sb.Append("Exec=").Append(Value(Quote(exe))).Append(links ? " %u" : "").Append('\n');
        sb.Append("Icon=").Append(Value(icon)).Append("\nTerminal=false\nCategories=Education;Literature;\n");
        sb.Append("StartupWMClass=").Append(Value(wmClass)).Append('\n');
        if (links) sb.Append("MimeType=x-scheme-handler/biblestudy;\n");
        return sb.ToString();
    }

    /// <summary>The program file an entry starts; null when the text holds none.</summary>
    public static string? ProgramOf(string entry)
    {
        var line = entry.Split('\n').Select(l => l.TrimEnd('\r')).FirstOrDefault(l => l.StartsWith("Exec=", StringComparison.Ordinal));
        if (line is null) return null;
        var value = Unescape(line[5..], c => c switch { 's' => ' ', 'n' => '\n', 't' => '\t', 'r' => '\r', _ => c });
        if (!value.StartsWith('"')) return value.Split(' ')[0].Replace("%%", "%") is { Length: > 0 } plain ? plain : null;
        var sb = new StringBuilder();
        for (var i = 1; i < value.Length && value[i] != '"'; i++) sb.Append(value[i] == '\\' && i + 1 < value.Length ? value[++i] : value[i]);
        return sb.Length > 0 ? sb.Replace("%%", "%").ToString() : null;
    }

    static string Unescape(string s, Func<char, char> of)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < s.Length; i++) sb.Append(s[i] == '\\' && i + 1 < s.Length ? of(s[++i]) : s[i]);
        return sb.ToString();
    }

    // an argument in quotes: " ` $ and \ get a backslash, % is doubled (a single one stands for the link)
    static string Quote(string arg)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in arg) { if (c is '"' or '`' or '$' or '\\') sb.Append('\\'); sb.Append(c); if (c == '%') sb.Append('%'); }
        return sb.Append('"').ToString();
    }

    // on top of that every value has the escapes of the file itself
    static string Value(string s) => s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");

    /// <summary>The app ("…/BibleStudy.app") a program file of a Mac lies in; null when it is a bare program file.</summary>
    public static string? BundleOf(string exe)
    {
        const string inside = ".app/Contents/MacOS/";
        var i = exe.LastIndexOf(inside, StringComparison.Ordinal);
        return i > 0 ? exe[..(i + 4)] : null;
    }

    /// <summary>A Mac starts a freshly downloaded app from a random place that is gone after the next login: nothing may point there.</summary>
    public static bool IsTranslocated(string exe) => exe.Contains("/AppTranslocation/", StringComparison.Ordinal);

    /// <summary>The LaunchAgent that opens the program at login.</summary>
    public static string MacAgent(string exe)
    {
        string[] args = BundleOf(exe) is { } app ? ["/usr/bin/open", app] : [exe];
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
            + "<plist version=\"1.0\">\n<dict>\n    <key>Label</key>\n    <string>io.github.trofline.biblestudy</string>\n    <key>ProgramArguments</key>\n    <array>\n"
            + string.Concat(args.Select(a => $"        <string>{SecurityElement.Escape(a)}</string>\n"))
            + "    </array>\n    <key>RunAtLoad</key>\n    <true/>\n</dict>\n</plist>\n";
    }
}
