using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace BibleStudy.Core;

/// <summary>
/// The voice of a Mac ("say") or of Linux (espeak-ng, or the speech service of the desktop through "spd-say"): the program reads aloud with what the
/// system has. Windows has a voice interface of its own and does not come here.
/// </summary>
public static partial class SystemVoice
{
    public enum Kind { Say, Espeak, SpeechDispatcher }

    public sealed record Engine(Kind Kind, string Exe);

    /// <summary>A voice and its language as the system writes it ("de_DE", "de", "en-us").</summary>
    public sealed record Voice(string Name, string Language);

    /// <summary>What this computer can read with; null when nothing is installed.</summary>
    public static Engine? Find() => Find(OperatingSystem.IsMacOS(), OnPath);

    public static Engine? Find(bool mac, Func<string, string?> onPath)
    {
        if (mac) return onPath("say") is { } say ? new(Kind.Say, say) : null;
        foreach (var name in new[] { "espeak-ng", "espeak" }) if (onPath(name) is { } exe) return new(Kind.Espeak, exe);
        return onPath("spd-say") is { } spd ? new(Kind.SpeechDispatcher, spd) : null;
    }

    static string? OnPath(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Concat(["/usr/bin", "/usr/local/bin", "/opt/homebrew/bin"]).Select(d => Path.Combine(d, name)).FirstOrDefault(File.Exists);

    /// <summary>The voices in the list of "say -v ?" (name, language, # a sentence).</summary>
    public static List<Voice> ParseSay(string list) =>
        [.. list.Split('\n').Select(l => SayLine().Match(l)).Where(m => m.Success).Select(m => new Voice(m.Groups[1].Value, m.Groups[2].Value))];

    [GeneratedRegex(@"^(.+?)\s+([a-z]{2,3}[_-][A-Za-z0-9_]+)\s+#")]
    private static partial Regex SayLine();

    /// <summary>The languages in the table of "espeak-ng --voices"; there the language itself is the name of the voice.</summary>
    public static List<Voice> ParseEspeak(string table) =>
        [.. table.Split('\n').Skip(1).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(p => p.Length > 3).Select(p => new Voice(p[1], p[1]))];

    // the plain good voices of the common languages: a Mac also has joke voices ("Bad News"), and they come first in its list
    static readonly string[] Good = ["Samantha", "Alex", "Daniel", "Anna", "Mónica", "Monica", "Paulina", "Thomas", "Amélie", "Amelie", "Milena", "Yuri"];

    /// <summary>The best voice for a language ("de", or "grc" where there are only three letters); null when there is none.</summary>
    public static Voice? Choose(IEnumerable<Voice> voices, string? language)
    {
        if (string.IsNullOrEmpty(language)) return null;
        return voices.Where(v => v.Language.Split('_', '-')[0].Equals(language, StringComparison.OrdinalIgnoreCase))
            .OrderBy(v => v.Name.Contains("(Premium)") ? 0 : v.Name.Contains("(Enhanced)") ? 1 : Good.Contains(v.Name) ? 2 : v.Name.Contains('(') ? 4 : 3)
            .ThenBy(v => v.Language.Length).FirstOrDefault();
    }

    /// <summary>Words a minute for a step of the speed control (-5 to 8, 0 = normal).</summary>
    public static int WordsPerMinute(int rate) => (int)Math.Round(170 * Math.Pow(1.12, Math.Clamp(rate, -10, 10)));

    /// <summary>How the program is started for one piece of text; the text itself goes to its standard input, except with spd-say.</summary>
    public static (string[] Args, bool Stdin) Command(Kind kind, string? voice, string? language, int rate, string text)
    {
        var wpm = WordsPerMinute(rate).ToString(CultureInfo.InvariantCulture);
        return kind switch
        {
            Kind.Say => (voice is null ? ["-r", wpm, "-f", "-"] : ["-v", voice, "-r", wpm, "-f", "-"], true),
            Kind.Espeak => (voice is null ? ["-s", wpm, "--stdin"] : ["-v", voice, "-s", wpm, "--stdin"], true),
            _ => ([.. language is { Length: 2 } ? new[] { "-l", language } : [], "-w", "-r", (Math.Clamp(rate, -10, 10) * 10).ToString(CultureInfo.InvariantCulture), "--", text], false),
        };
    }

    /// <summary>The voices of this system (empty for spd-say: it chooses by the language itself).</summary>
    public static async Task<List<Voice>> VoicesAsync(Engine engine, CancellationToken ct = default)
    {
        if (engine.Kind == Kind.SpeechDispatcher) return [];
        using var p = Process.Start(new ProcessStartInfo(engine.Exe, engine.Kind == Kind.Say ? ["-v", "?"] : ["--voices"]) { UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 });
        if (p is null) return [];
        var text = await p.StandardOutput.ReadToEndAsync(ct);
        return engine.Kind == Kind.Say ? ParseSay(text) : ParseEspeak(text);
    }

    /// <summary>Speaks one piece and comes back when it is over; cancelling stops the voice at once.</summary>
    public static async Task SpeakAsync(Engine engine, string? voice, string? language, int rate, string text, CancellationToken ct)
    {
        var (args, stdin) = Command(engine.Kind, voice, language, rate, text);
        using var p = Process.Start(new ProcessStartInfo(engine.Exe, args) { UseShellExecute = false, RedirectStandardInput = stdin, RedirectStandardError = true }) ?? throw new InvalidOperationException(engine.Exe);
        var errors = p.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            if (stdin)
            {
                await p.StandardInput.BaseStream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(text), ct);
                p.StandardInput.Close();
            }
            await p.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { p.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { /* just ended */ }
            // the service goes on speaking without the program that asked for it
            if (engine.Kind == Kind.SpeechDispatcher) try { using var stop = Process.Start(new ProcessStartInfo(engine.Exe, ["-S"]) { UseShellExecute = false }); } catch (System.ComponentModel.Win32Exception) { }
            throw;
        }
        if (p.ExitCode != 0) throw new IOException((await errors).Trim() is { Length: > 0 } said ? said : $"{Path.GetFileName(engine.Exe)}: {p.ExitCode}");
    }
}
