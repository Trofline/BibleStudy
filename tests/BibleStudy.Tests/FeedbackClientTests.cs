using System.Net;
using System.Text;
using System.Text.Json;
using BibleStudy.Core;
using Xunit;

namespace BibleStudy.Tests;

public class FeedbackClientTests
{
    sealed class Fake(HttpStatusCode code, string answer = "{}", bool offline = false) : HttpMessageHandler
    {
        public HttpRequestMessage? Seen;
        public string Body = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen = request;
            Body = await request.Content!.ReadAsStringAsync(ct);
            if (offline) throw new HttpRequestException("no network");
            return new HttpResponseMessage(code) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        }
    }

    static Task<FeedbackResult> Send(Fake fake, FeedbackKind kind = FeedbackKind.Bug, string? log = null) =>
        FeedbackClient.SendAsync(new HttpClient(fake), kind, " Absturz ", " Beim Teilen ", "1.9.40", "Android 15", log, "https://relay.test/");

    [Fact]
    public async Task A_report_goes_to_the_relay_without_any_token()
    {
        var fake = new Fake(HttpStatusCode.OK, """{"ok":true,"number":77,"url":"https://github.com/Trofline/BibleStudy/issues/77"}""");
        var r = await Send(fake, log: "boom");
        Assert.Equal(FeedbackOutcome.Sent, r.Outcome);
        Assert.Equal(77, r.Number);
        Assert.EndsWith("/issues/77", r.Url);
        Assert.Equal("https://relay.test/feedback", fake.Seen!.RequestUri!.ToString());
        Assert.Equal(HttpMethod.Post, fake.Seen.Method);
        Assert.Equal("1", fake.Seen.Headers.GetValues("x-biblestudy").Single());
        Assert.Null(fake.Seen.Headers.Authorization);
        var sent = JsonDocument.Parse(fake.Body).RootElement;
        Assert.Equal("bug", sent.GetProperty("kind").GetString());
        Assert.Equal("Absturz", sent.GetProperty("title").GetString());
        Assert.Equal("Beim Teilen", sent.GetProperty("body").GetString());
        Assert.Equal("boom", sent.GetProperty("log").GetString());
    }

    [Theory]
    [InlineData(FeedbackKind.Idea, "idea")]
    [InlineData(FeedbackKind.Feedback, "feedback")]
    public async Task The_kind_is_named_as_the_relay_expects(FeedbackKind kind, string name)
    {
        var fake = new Fake(HttpStatusCode.OK, """{"ok":true,"number":1}""");
        await Send(fake, kind);
        Assert.Equal(name, JsonDocument.Parse(fake.Body).RootElement.GetProperty("kind").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, FeedbackOutcome.NotSetUp)]
    [InlineData(HttpStatusCode.TooManyRequests, FeedbackOutcome.TooMany)]
    [InlineData(HttpStatusCode.BadRequest, FeedbackOutcome.Refused)]
    [InlineData(HttpStatusCode.BadGateway, FeedbackOutcome.Failed)]
    public async Task Each_answer_of_the_relay_is_told_apart(HttpStatusCode code, FeedbackOutcome outcome) =>
        Assert.Equal(outcome, (await Send(new Fake(code))).Outcome);

    [Fact]
    public async Task Without_network_it_says_so() =>
        Assert.Equal(FeedbackOutcome.Offline, (await Send(new Fake(HttpStatusCode.OK, offline: true))).Outcome);
}
