using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace BibleStudy.Core;

/// <summary>What a report is: a bug, an idea or general feedback.</summary>
public enum FeedbackKind { Bug, Idea, Feedback }

/// <summary>How sending went.</summary>
public enum FeedbackOutcome { Sent, NotSetUp, TooMany, Refused, Offline, Failed }

public sealed record FeedbackResult(FeedbackOutcome Outcome, int Number = 0, string? Url = null);

/// <summary>What the relay said about one report: the developer's replies, and the answers the user wrote back from the program.</summary>
public sealed record FeedbackStatusItem(int Number, FeedbackState State, string Title, string? Url, IReadOnlyList<FeedbackReply> Replies)
{
    public IReadOnlyList<FeedbackReply> Yours { get; init; } = [];
}

/// <summary>Why an answer was not taken: too many links, the report is not (or no longer) this device's, or the issue is locked.</summary>
public enum FeedbackReplyProblem { None, Links, Long, Gone, Locked }

/// <summary>How sending an answer went: the comment's id and time when it was sent.</summary>
public sealed record FeedbackReplyResult(FeedbackOutcome Outcome, FeedbackReplyProblem Problem = FeedbackReplyProblem.None, long Id = 0, DateTimeOffset At = default);

/// <summary>The answer to "how are my reports?": the found ones, and the numbers that are not (or no longer) this device's reports.</summary>
public sealed record FeedbackStatus(FeedbackOutcome Outcome, IReadOnlyList<FeedbackStatusItem> Items, IReadOnlyList<int> Gone)
{
    public static FeedbackStatus Failed(FeedbackOutcome o) => new(o, [], []);
}

/// <summary>
/// Feedback without a GitHub account: the report goes to the BibleStudy relay (relay/ in the repository), which opens the issue on GitHub
/// with a token it keeps as a secret. The program itself never holds a token.
/// </summary>
public static class FeedbackClient
{
    /// <summary>The built-in relay. Always this one, also when somebody uses an own relay for studying together (that one has no token).</summary>
    public const string Relay = "https://biblestudy-relay.troflineblack.workers.dev";

    /// <param name="device">The secret of this device (FeedbackStore.Device): the relay puts only a hash of it into the issue, so the device
    /// can later ask for its reports. Null sends the report without it.</param>
    public static async Task<FeedbackResult> SendAsync(HttpClient http, FeedbackKind kind, string title, string body, string version, string os, string? log,
        string relay = Relay, CancellationToken ct = default, string? device = null)
    {
        var report = new
        {
            kind = kind switch { FeedbackKind.Bug => "bug", FeedbackKind.Idea => "idea", _ => "feedback" },
            title = title.Trim(), body = body.Trim(), version, os, log = log ?? "", device = device ?? "",
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, relay.TrimEnd('/') + "/feedback") { Content = JsonContent.Create(report) };
        request.Headers.Add("x-biblestudy", "1");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var response = await http.SendAsync(request, timeout.Token);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    using (var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token)))
                    {
                        var root = doc.RootElement;
                        return new(FeedbackOutcome.Sent,
                            root.TryGetProperty("number", out var n) && n.TryGetInt32(out var num) ? num : 0,
                            root.TryGetProperty("url", out var u) ? u.GetString() : null);
                    }
                case HttpStatusCode.ServiceUnavailable: return new(FeedbackOutcome.NotSetUp);
                case HttpStatusCode.TooManyRequests: return new(FeedbackOutcome.TooMany);
                case HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge: return new(FeedbackOutcome.Refused);
                default: return new(FeedbackOutcome.Failed);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(FeedbackOutcome.Offline); }
        catch (HttpRequestException) { return new(FeedbackOutcome.Offline); }
        catch (JsonException) { return new(FeedbackOutcome.Failed); }
    }

    /// <summary>Asks the relay how the reports with these numbers stand and what the developer replied. Only reports of this device come back.</summary>
    public static async Task<FeedbackStatus> StatusAsync(HttpClient http, string device, IReadOnlyList<int> numbers, string relay = Relay, CancellationToken ct = default)
    {
        if (numbers.Count == 0) return new(FeedbackOutcome.Sent, [], []);
        using var request = new HttpRequestMessage(HttpMethod.Post, relay.TrimEnd('/') + "/feedback/status")
        {
            Content = JsonContent.Create(new { device, numbers = numbers.Take(FeedbackStore.MaxAsk).ToArray() }),
        };
        request.Headers.Add("x-biblestudy", "1");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var response = await http.SendAsync(request, timeout.Token);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK: break;
                case HttpStatusCode.ServiceUnavailable: return FeedbackStatus.Failed(FeedbackOutcome.NotSetUp);
                case HttpStatusCode.TooManyRequests: return FeedbackStatus.Failed(FeedbackOutcome.TooMany);
                case HttpStatusCode.BadRequest: return FeedbackStatus.Failed(FeedbackOutcome.Refused);
                default: return FeedbackStatus.Failed(FeedbackOutcome.Failed);
            }
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
            var root = doc.RootElement;
            var items = new List<FeedbackStatusItem>();
            if (root.TryGetProperty("items", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var i in list.EnumerateArray())
                {
                    if (!i.TryGetProperty("number", out var n) || !n.TryGetInt32(out var number)) continue;
                    var closed = Str(i, "state") == "closed";
                    var state = !closed ? FeedbackState.Open : Str(i, "reason") is "not_planned" or "duplicate" ? FeedbackState.Closed : FeedbackState.Done;
                    items.Add(new(number, state, Str(i, "title") ?? "", Str(i, "url"), Replies(i, "replies", mine: false))
                    {
                        Yours = Replies(i, "yours", mine: true),
                    });
                }
            var gone = new List<int>();
            if (root.TryGetProperty("gone", out var g) && g.ValueKind == JsonValueKind.Array)
                foreach (var n in g.EnumerateArray()) if (n.TryGetInt32(out var v)) gone.Add(v);
            return new(FeedbackOutcome.Sent, items, gone);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return FeedbackStatus.Failed(FeedbackOutcome.Offline); }
        catch (HttpRequestException) { return FeedbackStatus.Failed(FeedbackOutcome.Offline); }
        catch (JsonException) { return FeedbackStatus.Failed(FeedbackOutcome.Failed); }
    }

    static List<FeedbackReply> Replies(JsonElement item, string name, bool mine)
    {
        var replies = new List<FeedbackReply>();
        if (item.TryGetProperty(name, out var rs) && rs.ValueKind == JsonValueKind.Array)
            foreach (var r in rs.EnumerateArray())
                if (r.TryGetProperty("id", out var id) && id.TryGetInt64(out var rid))
                    replies.Add(new FeedbackReply
                    {
                        Id = rid, Body = Str(r, "body") ?? "", Mine = mine,
                        At = DateTimeOffset.TryParse(Str(r, "at"), out var at) ? at : DateTimeOffset.MinValue,
                    });
        return replies;
    }

    /// <summary>The longest answer the relay takes.</summary>
    public const int MaxReply = 2000;

    /// <summary>Sends the user's answer to one of this device's reports; the relay adds it as a comment to the issue.</summary>
    public static async Task<FeedbackReplyResult> ReplyAsync(HttpClient http, string device, int number, string body, string relay = Relay, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, relay.TrimEnd('/') + "/feedback/reply")
        {
            Content = JsonContent.Create(new { device, number, body = body.Trim() }),
        };
        request.Headers.Add("x-biblestudy", "1");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var response = await http.SendAsync(request, timeout.Token);
            var text = await response.Content.ReadAsStringAsync(timeout.Token);
            string? error = null;
            try { using var e = JsonDocument.Parse(text); error = Str(e.RootElement, "error"); } catch (JsonException) { }
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    using (var doc = JsonDocument.Parse(text))
                    {
                        var root = doc.RootElement;
                        return new(FeedbackOutcome.Sent, Id: root.TryGetProperty("id", out var id) && id.TryGetInt64(out var cid) ? cid : 0,
                            At: DateTimeOffset.TryParse(Str(root, "at"), out var at) ? at : DateTimeOffset.Now);
                    }
                case HttpStatusCode.ServiceUnavailable: return new(FeedbackOutcome.NotSetUp);
                case HttpStatusCode.TooManyRequests: return new(FeedbackOutcome.TooMany);
                case HttpStatusCode.NotFound when error == "gone": return new(FeedbackOutcome.Refused, FeedbackReplyProblem.Gone);
                case HttpStatusCode.Conflict: return new(FeedbackOutcome.Refused, FeedbackReplyProblem.Locked);
                case HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge:
                    return new(FeedbackOutcome.Refused, error switch { "links" => FeedbackReplyProblem.Links, "long" => FeedbackReplyProblem.Long, _ => FeedbackReplyProblem.None });
                default: return new(FeedbackOutcome.Failed);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(FeedbackOutcome.Offline); }
        catch (HttpRequestException) { return new(FeedbackOutcome.Offline); }
        catch (JsonException) { return new(FeedbackOutcome.Failed); }
    }

    static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
