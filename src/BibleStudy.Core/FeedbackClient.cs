using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace BibleStudy.Core;

/// <summary>What a report is: a bug, an idea or general feedback.</summary>
public enum FeedbackKind { Bug, Idea, Feedback }

/// <summary>How sending went.</summary>
public enum FeedbackOutcome { Sent, NotSetUp, TooMany, Refused, Offline, Failed }

public sealed record FeedbackResult(FeedbackOutcome Outcome, int Number = 0, string? Url = null);

/// <summary>
/// Feedback without a GitHub account: the report goes to the BibleStudy relay (relay/ in the repository), which opens the issue on GitHub
/// with a token it keeps as a secret. The program itself never holds a token.
/// </summary>
public static class FeedbackClient
{
    /// <summary>The built-in relay. Always this one, also when somebody uses an own relay for studying together (that one has no token).</summary>
    public const string Relay = "https://biblestudy-relay.troflineblack.workers.dev";

    public static async Task<FeedbackResult> SendAsync(HttpClient http, FeedbackKind kind, string title, string body, string version, string os, string? log,
        string relay = Relay, CancellationToken ct = default)
    {
        var report = new
        {
            kind = kind switch { FeedbackKind.Bug => "bug", FeedbackKind.Idea => "idea", _ => "feedback" },
            title = title.Trim(), body = body.Trim(), version, os, log = log ?? "",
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
}
