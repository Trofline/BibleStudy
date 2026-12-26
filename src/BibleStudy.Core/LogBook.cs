using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace BibleStudy.Core;

/// <summary>
/// The program's log (errors.log): unexpected errors, each with the place that caught it and what was done just before. It is written so that one
/// entry alone explains a bug report, and stays small: the same error again is one line, a missing internet connection is one line, and a
/// full file moves aside instead of being lost. Nothing the user writes or names goes in: only names of views and buttons of the program.
/// </summary>
public sealed partial class LogBook(string path, string version, Func<DateTime>? clock = null)
{
    /// <summary>The log of the running program; parts without a window (sync, study together) write to it as well.</summary>
    public static LogBook? Current { get; set; }

    /// <summary>A bigger file is moved to <see cref="OldPath"/> and a new one begun.</summary>
    public const int MaxBytes = 1_000_000;
    const int MaxSteps = 20;
    const string EntryMark = "[error]", CrashMark = "[crash]", StartMark = "[start]", EndMark = "[end]";

    readonly object _gate = new();
    readonly Queue<string> _steps = new();
    readonly Dictionary<string, int> _seen = [];
    string _lastStep = "";
    int _lastStepTimes;

    public string FilePath { get; } = path;
    /// <summary>The log before the current one.</summary>
    public string OldPath { get; } = System.IO.Path.ChangeExtension(path, ".old.log");

    DateTime Now => (clock ?? (() => DateTime.Now))();

    // ---- what happened before an error -------------------------------------------------------------------------------------

    /// <summary>
    /// Remembers one step ("click SearchGoBtn", "view Explorer") for the next error. Kept in memory only. Never pass text the user wrote.
    /// </summary>
    public void Step(string what)
    {
        lock (_gate)
        {
            if (what == _lastStep && _steps.Count > 0) { _lastStepTimes++; return; }
            FlushRepeats();
            _lastStep = what; _lastStepTimes = 1;
            _steps.Enqueue($"{Now:HH:mm:ss} {what}");
            while (_steps.Count > MaxSteps) _steps.Dequeue();
        }
    }

    void FlushRepeats()
    {
        if (_lastStepTimes > 1) _steps.Enqueue($"         … {_lastStepTimes}×");
        _lastStepTimes = 0;
    }

    /// <summary>Where errors also go when the user agreed to send them (see <see cref="ErrorReport"/>); a missing internet connection never does.</summary>
    public ErrorReportStore? Reports { get; set; }

    List<string> StepList() { lock (_gate) return [.. _steps]; }

    // ---- entries ---------------------------------------------------------------------------------------------------------------

    /// <summary>The first line of a run: the system and the version. Says so when the run before did not end in order (closed by force, or a crash without a message).</summary>
    public void Start(string system, bool endsInOrder = true)
    {
        lock (_gate) _running = true;
        var broken = endsInOrder && LastRunBrokeOff();
        Append($"{Stamp()} {StartMark} {version} · {system}{(broken ? " · the run before did not end in order" : "")}\n");
    }

    /// <summary>
    /// The last line of a run; only once. A quick update starts the new version before this process is gone, so the end is written before that:
    /// otherwise the new run is told that the one before broke off, and a crash of the new run hides behind the end of the old one.
    /// </summary>
    public void End()
    {
        lock (_gate) { if (!_running) return; _running = false; }
        Append($"{Stamp()} {EndMark}\n");
    }

    bool _running;

    /// <summary>One line about something worth knowing that is no error (for example a window that did not answer for a while).</summary>
    public void Note(string text) => Append($"{Stamp()} [note] {text}{Steps()}\n");

    /// <summary>The window does not answer: a note, and for a report the steps before it.</summary>
    public void Freeze(string text)
    {
        Note(text);
        Reports?.Add(() => ErrorReport.Freeze(version, StepList()));
    }

    /// <summary>One short line that is on the disk at once: where the system ends the program from outside (a crash in the graphics part of a phone), nothing else is left to tell how far it came.</summary>
    public void Trace(string text) => Append($"{Stamp()} [step] {text}\n");

    /// <summary>Writes an error. The place that caught it is added by the compiler.</summary>
    public void Write(Exception ex, bool crash = false, [CallerMemberName] string member = "", [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var place = $"{AnyPath.FileName(file)}:{line} {member}";
        if (!crash && IsNetwork(ex))
        {
            // no internet (or a server that is down) is no bug: one line, and not again for every picture and chapter that was asked for meanwhile
            if (Times("network|" + place) == 1) Append($"{Stamp()} [network] {ex.GetType().Name} in {place}: {OneLine(ex.GetBaseException().Message)}\n");
            return;
        }
        Reports?.Add(() => ErrorReport.From(ex, crash, version, member, file, line, StepList()));
        var times = Times(Fingerprint(ex) + "|" + place);
        if (!crash && times > 1)
        {
            if (times is 2 or 10 or 100 || times % 1000 == 0) Append($"{Stamp()} [again] {times}× {ex.GetType().Name} in {place}\n");
            return;
        }
        var sb = new StringBuilder();
        sb.Append($"\n{Stamp()} {(crash ? CrashMark : EntryMark)} {version} in {place}\n{ex}\n");
        sb.Append(Steps());
        Append(sb.Append('\n').ToString());
    }

    static bool IsNetwork(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if (e is System.Net.Http.HttpRequestException or System.Net.Sockets.SocketException) return true;
        return NetError.IsNetwork(ex);
    }

    int Times(string key)
    {
        lock (_gate)
        {
            if (_seen.Count > 500) _seen.Clear();
            return _seen[key] = _seen.GetValueOrDefault(key) + 1;
        }
    }

    /// <summary>What makes two errors the same: the kind and the first lines of the program in the stack (the message may name another file each time).</summary>
    static string Fingerprint(Exception ex)
    {
        var inner = ex is AggregateException { InnerException: { } i } ? i : ex;
        var own = (inner.StackTrace ?? "").Split('\n').Where(IsOwn).Take(3).ToList();
        return inner.GetType().FullName + "|" + (own.Count > 0 ? string.Join("|", own.Select(o => o.Trim())) : inner.Message);
    }

    static bool IsOwn(string stackLine) => stackLine.Contains(" BibleStudy.", StringComparison.Ordinal);

    string Stamp() => Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

    string Steps()
    {
        lock (_gate)
        {
            if (_steps.Count == 0) return "";
            FlushRepeats();
            _lastStep = "";
            return "\nbefore: " + string.Join("\n        ", _steps) + "\n";
        }
    }

    static string OneLine(string s) => s.ReplaceLineEndings(" ").Trim();

    void Append(string text)
    {
        lock (_gate)
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!);
                if (new FileInfo(FilePath) is { Exists: true, Length: > MaxBytes }) File.Move(FilePath, OldPath, overwrite: true);
                File.AppendAllText(FilePath, WithoutHome(text).ReplaceLineEndings(Environment.NewLine));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException) { /* logging must never fail the program */ }
    }

    /// <summary>No user name in the log: it may go into a public report.</summary>
    static string WithoutHome(string text)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return home.Length > 3 ? text.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase) : text;
    }

    // ---- reading ---------------------------------------------------------------------------------------------------------------

    /// <summary>The newest error (or crash) of the log, shortened for a bug report; null when there was none.</summary>
    public string? Last(int max = 3500)
    {
        try
        {
            foreach (var file in new[] { FilePath, OldPath })
            {
                if (!File.Exists(file)) continue;
                var lines = WithoutHome(File.ReadAllText(file)).ReplaceLineEndings("\n").Split('\n');
                var at = Array.FindLastIndex(lines, l => Entry().IsMatch(l) && (l.Contains(EntryMark) || l.Contains(CrashMark)));
                // (an entry of the log as versions up to 2.0.1 wrote it: "date  BibleStudy version")
                if (at < 0) at = Array.FindLastIndex(lines, l => OldEntry().IsMatch(l));
                if (at < 0) continue;
                var end = Array.FindIndex(lines, at + 1, l => Entry().IsMatch(l) || OldEntry().IsMatch(l));
                var system = Array.FindLastIndex(lines, at, l => Entry().IsMatch(l) && l.Contains(StartMark));
                var entry = Shorten(lines[at..(end < 0 ? lines.Length : end)]);
                if (system >= 0) entry = lines[system] + "\n" + entry;
                return entry.Length > max ? entry[..max] + " …" : entry;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>
    /// The stack without the long runs of lines that belong to .NET and Avalonia: of each run the first two stay. Otherwise a report that is cut
    /// at its longest length ends before the line of the program that matters.
    /// </summary>
    public static string Shorten(IEnumerable<string> lines)
    {
        var result = new List<string>();
        var foreign = 0;
        void Gap() { if (foreign > 2) result.Add($"   … {foreign - 2} more"); foreign = 0; }
        foreach (var line in lines)
        {
            if (line.StartsWith("   at ", StringComparison.Ordinal) && !IsOwn(line)) { if (++foreign <= 2) result.Add(line); continue; }
            Gap();
            result.Add(line);
        }
        Gap();
        return string.Join("\n", result).Trim();
    }

    /// <summary>True when the newest start in the log has no end after it.</summary>
    bool LastRunBrokeOff()
    {
        try
        {
            if (!File.Exists(FilePath)) return false;
            var last = File.ReadLines(FilePath).LastOrDefault(l => Entry().IsMatch(l) && (l.Contains(StartMark) || l.Contains(EndMark)));
            return last?.Contains(StartMark) == true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    [GeneratedRegex(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d \[[a-z]+\]")] private static partial Regex Entry();
    [GeneratedRegex(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d  BibleStudy ")] private static partial Regex OldEntry();
}
