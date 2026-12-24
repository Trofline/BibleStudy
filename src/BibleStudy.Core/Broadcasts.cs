using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace BibleStudy.Core;

/// <summary>A message in one language. Button: the words on the button, null for none.</summary>
public sealed record BroadcastText(string Title, string Body, string? Button);

/// <summary>A message of the developer to everybody. Link: an https address, "beta" (the beta switch in the settings) or null.</summary>
public sealed record Broadcast(string Id, IReadOnlyDictionary<string, BroadcastText> Texts, IReadOnlySet<string> For, DateOnly? Until, string? Link)
{
    /// <summary>The text in the language of the program, English when there is none.</summary>
    public BroadcastText In(string lang) => Texts.TryGetValue(lang, out var t) ? t : Texts["en"];

    /// <summary>Meant for this system (an empty list means everybody) and not run out.</summary>
    public bool Fits(string system, DateOnly today) =>
        (Until is not { } end || today <= end)
        && (For.Count == 0 || For.Contains(system) || For.Contains(system is "android" or "iphone" ? "phone" : "pc"));
}

/// <summary>
/// Messages to everybody without an update: MESSAGES.md on the main branch, which the program reads from GitHub. The owner writes them on the
/// GitHub page; how is explained at the top of that file. A message with a mistake in its settings is left out (better not shown than shown
/// to the wrong people) and named in <c>problems</c>, which a test checks for the file in the repository.
/// </summary>
public static partial class Broadcasts
{
    public const string Url = "https://raw.githubusercontent.com/Trofline/BibleStudy/main/MESSAGES.md";
    public const string BetaLink = "beta";
    const int MaxBytes = 256 * 1024;

    static readonly string[] Systems = ["windows", "mac", "linux", "android", "iphone", "pc", "phone"];

    public static string ThisSystem =>
        OperatingSystem.IsAndroid() ? "android" : OperatingSystem.IsIOS() ? "iphone" : OperatingSystem.IsMacOS() ? "mac" : OperatingSystem.IsLinux() ? "linux" : "windows";

    /// <summary>Reads the messages from GitHub; nothing is sent. Throws without internet.</summary>
    public static async Task<List<Broadcast>> LoadAsync(HttpClient http, CancellationToken ct = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        using var answer = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        answer.EnsureSuccessStatusCode();
        await using var stream = await answer.Content.ReadAsStreamAsync(limit.Token);
        var buffer = new byte[MaxBytes];
        var n = await stream.ReadAtLeastAsync(buffer, MaxBytes, throwOnEndOfStream: false, limit.Token);
        return n == MaxBytes ? [] : Parse(Encoding.UTF8.GetString(buffer, 0, n), out _);
    }

    [GeneratedRegex("<!--.*?(-->|\\z)", RegexOptions.Singleline)] private static partial Regex Comment();
    [GeneratedRegex(@"^#[ \t]+(?=\S)", RegexOptions.Multiline)] private static partial Regex MessageStart();
    [GeneratedRegex(@"^##[ \t]*([A-Za-z]{2})[ \t]*:[ \t]*(.*)$")] private static partial Regex LanguageHead();
    [GeneratedRegex(@"^([A-Za-z]+):(?:[ \t]+(.*))?$")] private static partial Regex Setting();

    /// <summary>The messages of the file, in its order (the newest is written at the top).</summary>
    public static List<Broadcast> Parse(string file, out List<string> problems)
    {
        problems = [];
        var list = new List<Broadcast>();
        var text = Comment().Replace(file.TrimStart('\uFEFF').ReplaceLineEndings("\n"), "");
        foreach (var part in MessageStart().Split(text).Skip(1))   // (what stands before the first title belongs to no message)
        {
            var wrong = new List<string>();
            var message = ParseOne(part, wrong);
            if (message is not null && list.Any(m => m.Id == message.Id)) wrong.Add($"the id \"{message.Id}\" is used twice");
            if (wrong.Count == 0 && message is not null) list.Add(message);
            else problems.Add($"\"{part.Split('\n')[0].Trim()}\": {string.Join("; ", wrong)}");
        }
        return list;
    }

    static Broadcast? ParseOne(string part, List<string> wrong)
    {
        var sections = new List<(string Lang, string Title, List<string> Lines)>();
        var lines = part.Split('\n');
        sections.Add(("en", lines[0].Trim(), []));
        foreach (var line in lines.Skip(1))
        {
            if (LanguageHead().Match(line) is { Success: true } head) sections.Add((head.Groups[1].Value.ToLowerInvariant(), head.Groups[2].Value.Trim(), []));
            else sections[^1].Lines.Add(line);
        }

        string? id = null, link = null, button = null;
        DateOnly? until = null;
        var systems = new HashSet<string>();
        var texts = new Dictionary<string, BroadcastText>();
        foreach (var (lang, title, body) in sections)
        {
            // the settings: the lines right under the title, up to the first empty line
            string? ownButton = null;
            var at = 0;
            for (; at < body.Count && Setting().Match(body[at].TrimEnd()) is { Success: true } m; at++)
            {
                var value = m.Groups[2].Value.Trim();
                var name = m.Groups[1].Value.ToLowerInvariant();
                if (lang != "en" && name != "button") { wrong.Add($"\"{name}:\" belongs under the English title"); continue; }
                switch (name)
                {
                    case "id" when value.Length > 0: id = value; break;
                    case "for":
                        foreach (var s in value.ToLowerInvariant().Split([',', ' '], StringSplitOptions.RemoveEmptyEntries))
                            if (Systems.Contains(s)) systems.Add(s); else wrong.Add($"\"for: {s}\" is unknown (possible: {string.Join(", ", Systems)})");
                        break;
                    case "until":
                        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) until = day;
                        else wrong.Add($"\"until: {value}\" is no date like 2027-01-31");
                        break;
                    case "button" when value.Length > 0: ownButton = value; break;
                    case "link":
                        if (value.Equals(BetaLink, StringComparison.OrdinalIgnoreCase)) link = BetaLink;
                        else if (IsWebLink(value)) link = value;
                        else wrong.Add($"\"link: {value}\" is neither \"beta\" nor an address with https://");
                        break;
                    default: wrong.Add($"\"{m.Value}\" is no setting (possible: id, for, until, button, link)"); break;
                }
            }
            if (lang == "en") button = ownButton;
            if (title.Length == 0) wrong.Add($"the title in \"{lang}\" is missing");
            if (!texts.TryAdd(lang, new(title, string.Join("\n", body.Skip(at)).Trim(), ownButton ?? button))) wrong.Add($"the language \"{lang}\" is there twice");
        }
        if ((button is null) != (link is null)) wrong.Add("\"button:\" and \"link:\" only work together");
        return new Broadcast(id ?? texts["en"].Title.ToLowerInvariant(), texts, systems, until, link);
    }

    /// <summary>Only web pages are opened from a message, never a file or a program.</summary>
    public static bool IsWebLink(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps;
}
