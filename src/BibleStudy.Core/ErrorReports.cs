using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace BibleStudy.Core;

/// <summary>
/// One error as it is sent automatically (only with the user's consent). It is put together from single parts that are words of the program
/// (names of errors, methods, source files and buttons), never from a text: the message of an error is left out, because it can name a file, a
/// search or a word of the user. What does not look like such a word is dropped here, and refused by the relay once more.
/// </summary>
public sealed partial class ErrorReport
{
    /// <summary>"error", "crash" (it ended the program) or "freeze" (the window did not answer).</summary>
    [JsonPropertyName("kind")] public string Kind { get; set; } = "error";
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    /// <summary>The name and version of the system and the processor ("Windows 10.0.22631 x64"), nothing about the device itself.</summary>
    [JsonPropertyName("system")] public string System { get; set; } = "";
    /// <summary>The place in the program that caught it ("MainWindow.Study.cs:346 ApplyImportedSettings").</summary>
    [JsonPropertyName("place")] public string Place { get; set; } = "";
    /// <summary>The kinds of the error and of those inside it, with the error number of the system ("System.IO.IOException 0x80070020").</summary>
    [JsonPropertyName("types")] public List<string> Types { get; set; } = [];
    /// <summary>The methods it went through.</summary>
    [JsonPropertyName("stack")] public List<string> Stack { get; set; } = [];
    /// <summary>The last buttons, menus and tabs before it, by their names in the program.</summary>
    [JsonPropertyName("before")] public List<string> Before { get; set; } = [];
    /// <summary>How often it happened on this device before it was sent.</summary>
    [JsonPropertyName("times")] public int Times { get; set; } = 1;

    public const int MaxStack = 24, MaxBefore = 8, MaxTypes = 4;
    public const string OtherCode = "(other)";

    public static ErrorReport From(Exception ex, bool crash, string version, string member, string file, int line, IEnumerable<string> steps)
    {
        var chain = new List<Exception>();
        for (var e = ex is AggregateException { InnerException: { } first } ? first : ex; e is not null && chain.Count < MaxTypes; e = e.InnerException) chain.Add(e);
        var stack = Frames(chain[^1]);
        // the innermost error is where it began; when none of its methods is the program's, those around it tell the way there
        for (var i = chain.Count - 2; i >= 0 && !stack.Any(IsOwn); i--) stack.AddRange(Frames(chain[i]));
        return new()
        {
            Kind = crash ? "crash" : "error", Version = SafeVersion(version), System = SystemName(), Place = SafePlace(file, line, member),
            Types = [.. chain.Select(TypeOf)], Stack = Shorten(stack), Before = SafeSteps(steps),
        };
    }

    public static ErrorReport Freeze(string version, IEnumerable<string> steps) =>
        new() { Kind = "freeze", Version = SafeVersion(version), System = SystemName(), Before = SafeSteps(steps) };

    /// <summary>What makes two reports the same error: not the line numbers and not the numbers the compiler gives, which change with every version.</summary>
    [JsonIgnore]
    public string Key
    {
        get
        {
            var own = Stack.Where(IsOwn).Take(3).Select(s => CompilerNumber().Replace(s, "$1"));
            var parts = new[] { Kind, Types.LastOrDefault() ?? "", LineNumber().Replace(Place, "") }.Concat(own);
            if (Kind == "freeze") parts = parts.Append(Before.LastOrDefault() ?? "");
            return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", parts))))[..16];
        }
    }

    // ---- only words of the program -----------------------------------------------------------------------------------------

    static string TypeOf(Exception ex)
    {
        var name = ex.GetType().FullName ?? "";
        if (!Known(name) || !Code().IsMatch(name)) return OtherCode;
        // the number says what an IOException or a database error is about (locked, disk full), without its words
        return ex is Microsoft.Data.Sqlite.SqliteException sql ? $"{name} {sql.SqliteExtendedErrorCode}" : $"{name} 0x{ex.HResult:x8}";
    }

    static List<string> Frames(Exception ex)
    {
        var result = new List<string>();
        foreach (var f in new StackTrace(ex, false).GetFrames())
        {
            if (f.GetMethod() is not { } m) continue;
            var type = m.DeclaringType?.FullName ?? "";
            if (type.IndexOf("[[", StringComparison.Ordinal) is var generic and >= 0) type = type[..generic];
            if (type.StartsWith("System.Runtime.ExceptionServices.", StringComparison.Ordinal) || type.StartsWith("System.Runtime.CompilerServices.", StringComparison.Ordinal)) continue;
            var name = AsyncMethod().Replace($"{type}.{m.Name}", ".$1");
            result.Add(Known(name) && Code().IsMatch(name) ? name : OtherCode);
        }
        return result;
    }

    /// <summary>Only the program itself, .NET and the libraries it is built with: a plugin or a driver of this computer stays unnamed.</summary>
    static bool Known(string name) => Prefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal));
    static readonly string[] Prefixes = ["BibleStudy.", "System.", "Microsoft.", "Avalonia.", "SkiaSharp.", "HarfBuzzSharp.", "SQLitePCL.", "LiquidGlassAvaloniaUI.", "UglyToad.", "Java.", "Android.", "AndroidX.", "Foundation.", "UIKit.", "ObjCRuntime."];

    static bool IsOwn(string frame) => frame.StartsWith("BibleStudy.", StringComparison.Ordinal);

    /// <summary>Of each run of methods that are not the program's, the first two stay.</summary>
    static List<string> Shorten(List<string> frames)
    {
        var result = new List<string>();
        var foreign = 0;
        foreach (var f in frames)
        {
            foreign = IsOwn(f) ? 0 : foreign + 1;
            if (foreign <= 2 && (result.Count == 0 || result[^1] != f)) result.Add(f);
            if (result.Count == MaxStack) break;
        }
        return result;
    }

    static string SafePlace(string file, int line, string member)
    {
        var place = $"{AnyPath.FileName(file)}:{line} {member}";
        return PlaceForm().IsMatch(place) ? place : "";
    }

    /// <summary>The steps of the log ("12:01:07 click SearchGoBtn"): only buttons, menus and tabs by name. Keys stay out, and so does the time.</summary>
    static List<string> SafeSteps(IEnumerable<string> steps) =>
        [.. steps.Select(s => s.Length > 9 ? s[9..] : "").Where(s => StepForm().IsMatch(s)).TakeLast(MaxBefore)];

    static string SafeVersion(string version) => VersionForm().Match(version) is { Success: true } m ? m.Value : "0.0";

    static string SystemName()
    {
        var name = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsAndroid() ? "Android" : OperatingSystem.IsIOS() ? "iOS" : OperatingSystem.IsMacOS() ? "macOS" : "Linux";
        var v = Environment.OSVersion.Version;
        var number = name == "Windows" && v.Build >= 0 ? v.ToString(3) : v.ToString(2);
        return $"{name} {number} {RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}";
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_.+<>`$,|=-]{0,199}\z")] private static partial Regex Code();
    [GeneratedRegex(@"\+<(.+)>d(?:__\d+)?(?:`\d+)?\.MoveNext\z")] private static partial Regex AsyncMethod();
    [GeneratedRegex(@"(__|\||DisplayClass)\d+(?:_\d+)?")] private static partial Regex CompilerNumber();
    [GeneratedRegex(@":\d+")] private static partial Regex LineNumber();
    [GeneratedRegex(@"^[A-Za-z0-9_.]{1,80}\.cs:\d{1,6} \.?[A-Za-z0-9_]{1,80}\z")] private static partial Regex PlaceForm();
    [GeneratedRegex(@"^(?:(?:click|menu) [A-Za-z][A-Za-z0-9_]{0,50}(?: in [A-Za-z][A-Za-z0-9_]{0,50})?|tab \d{1,3} of [A-Za-z][A-Za-z0-9_]{0,50})\z")] private static partial Regex StepForm();
    [GeneratedRegex(@"\d+(?:\.\d+){1,3}(?:-[a-z]{1,8})?\z")] private static partial Regex VersionForm();
}

/// <summary>
/// The errors that wait to be sent, and the last ones that were (so that the user can look at them), in one file next to the settings. Without
/// consent nothing is collected at all. The same error goes out once per version of the program.
/// </summary>
public sealed class ErrorReportStore
{
    public const int MaxWaiting = 20, MaxSent = 20, MaxKnown = 300, MaxBatch = 10;

    sealed class Data
    {
        /// <summary>The consent, kept here as well: an error of the start happens before the settings are read.</summary>
        public bool On { get; set; }
        public List<ErrorReport> Waiting { get; set; } = [];
        public List<SentReport> Sent { get; set; } = [];
        /// <summary>Version and key of what was sent already.</summary>
        public List<string> Known { get; set; } = [];
        public DateTimeOffset? NotBefore { get; set; }
    }

    public sealed record SentReport(DateTimeOffset At, ErrorReport Report);

    readonly string _path;
    readonly object _gate = new();
    readonly Data _data;

    public ErrorReportStore(string path)
    {
        _path = path;
        try { _data = File.Exists(path) ? JsonSerializer.Deserialize<Data>(File.ReadAllText(path)) ?? new() : new(); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { _data = new(); }
    }

    public bool On { get { lock (_gate) return _data.On; } }

    public IReadOnlyList<ErrorReport> Waiting { get { lock (_gate) return [.. _data.Waiting]; } }
    public IReadOnlyList<SentReport> Sent { get { lock (_gate) return [.. _data.Sent]; } }

    /// <summary>The answer of the user. Switched off, everything collected is gone at once.</summary>
    public void Switch(bool on)
    {
        lock (_gate)
        {
            if (_data.On == on) return;
            _data.On = on;
            _data.NotBefore = null;
            if (!on) { _data.Waiting.Clear(); _data.Sent.Clear(); _data.Known.Clear(); }
            Save();
        }
    }

    /// <summary>Takes an error in; never fails, since it runs while something else already did.</summary>
    public void Add(Func<ErrorReport> make)
    {
        if (!On) return;
        try
        {
            var report = make();
            var key = report.Key;
            lock (_gate)
            {
                if (!_data.On) return;
                if (_data.Waiting.FirstOrDefault(w => w.Version == report.Version && w.Key == key) is { } same)
                {
                    if (same.Times < 1_000_000) same.Times++;   // saved with the next change: an error that repeats many times a second must not write each time
                    return;
                }
                if (_data.Waiting.Count >= MaxWaiting || _data.Known.Contains(report.Version + " " + key)) return;
                _data.Waiting.Add(report);
                Save();
            }
        }
        catch (Exception) { /* a report that cannot be made is no second error */ }
    }

    /// <summary>What to send now; empty while the relay asked for a pause.</summary>
    public IReadOnlyList<ErrorReport> Due(DateTimeOffset now)
    {
        lock (_gate) return !_data.On || _data.NotBefore is { } wait && now < wait && wait - now < TimeSpan.FromDays(2) ? [] : [.. _data.Waiting.Take(MaxBatch)];
    }

    /// <summary>They are gone from this device: arrived, or refused for good (then the same one would be refused again).</summary>
    public void Done(IReadOnlyList<ErrorReport> reports, bool arrived, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_data.On) return;
            foreach (var r in reports)
            {
                _data.Waiting.Remove(r);
                _data.Known.Add(r.Version + " " + r.Key);
                if (arrived) _data.Sent.Insert(0, new(now, r));
            }
            if (_data.Sent.Count > MaxSent) _data.Sent.RemoveRange(MaxSent, _data.Sent.Count - MaxSent);
            if (_data.Known.Count > MaxKnown) _data.Known.RemoveRange(0, _data.Known.Count - MaxKnown);
            Save();
        }
    }

    public void PauseUntil(DateTimeOffset time) { lock (_gate) { _data.NotBefore = time; Save(); } }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var next = _path + ".tmp";
            File.WriteAllText(next, JsonSerializer.Serialize(_data));
            File.Move(next, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { /* then they live as long as the program */ }
    }
}

/// <summary>Brings the waiting reports to the relay (relay/ in the repository), which keeps them where only the developer can read them.</summary>
public static class ErrorReportClient
{
    static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>A report exactly as it is sent, in lines, to be looked at.</summary>
    public static string Show(ErrorReport report) => JsonSerializer.Serialize(report, Readable);

    /// <returns>How many arrived.</returns>
    public static async Task<int> SendAsync(HttpClient http, ErrorReportStore store, Func<DateTimeOffset>? clock = null, string relay = FeedbackClient.Relay, CancellationToken ct = default)
    {
        DateTimeOffset Now() => clock?.Invoke() ?? DateTimeOffset.Now;
        var reports = store.Due(Now());
        if (reports.Count == 0) return 0;
        using var request = new HttpRequestMessage(HttpMethod.Post, relay.TrimEnd('/') + "/errors") { Content = JsonContent.Create(new { reports }) };
        request.Headers.Add("x-biblestudy", "1");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var response = await http.SendAsync(request, timeout.Token);
            if (response.StatusCode == HttpStatusCode.OK) { store.Done(reports, arrived: true, Now()); return reports.Count; }
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge) { store.Done(reports, arrived: false, Now()); return 0; }
            store.PauseUntil(Now() + TimeSpan.FromHours(6));   // too many, or the relay does not know this yet
        }
        catch (OperationCanceledException) { }
        catch (HttpRequestException) { }   // no internet: another time
        return 0;
    }
}
