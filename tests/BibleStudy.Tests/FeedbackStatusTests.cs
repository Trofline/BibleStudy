using System.Net;
using System.Text;
using System.Text.Json;
using BibleStudy.Core;
using Xunit;

namespace BibleStudy.Tests;

/// <summary>"My feedback": the device's secret, the list on the device, and what the relay says about the reports.</summary>
public class FeedbackStatusTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs-feedback-" + Guid.NewGuid().ToString("N"));
    string FilePath => Path.Combine(_dir, "feedback.json");
    static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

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

    [Fact]
    public void The_device_secret_is_long_random_and_kept()
    {
        var a = new FeedbackStore(FilePath).Device;
        Assert.True(FeedbackStore.IsDevice(a));
        Assert.Equal(a, new FeedbackStore(FilePath).Device);
        Assert.NotEqual(a, new FeedbackStore(Path.Combine(_dir, "other.json")).Device);
    }

    [Fact]
    public async Task A_report_carries_the_device_secret_to_the_relay()
    {
        var fake = new Fake(HttpStatusCode.OK, """{"ok":true,"number":3}""");
        var device = new FeedbackStore(FilePath).Device;
        await FeedbackClient.SendAsync(new HttpClient(fake), FeedbackKind.Idea, "Farben", "Mehr Farben bitte", "1.9.99", "Linux", null, "https://relay.test", device: device);
        Assert.Equal(device, JsonDocument.Parse(fake.Body).RootElement.GetProperty("device").GetString());
    }

    [Fact]
    public async Task The_status_is_asked_with_secret_and_numbers_and_read_back()
    {
        var fake = new Fake(HttpStatusCode.OK, """
            {"items":[{"number":7,"state":"closed","reason":"completed","title":"Bug: Absturz","url":"https://github.com/x/y/issues/7",
                       "replies":[{"id":11,"at":"2026-12-18T09:00:00Z","body":"Danke, ist behoben."}]},
                      {"number":8,"state":"closed","reason":"not_planned","title":"Idee","url":null,"replies":[]},
                      {"number":9,"state":"open","reason":null,"title":"Feedback","replies":[]}],
             "gone":[12]}
            """);
        var device = new string('a', 64);
        var s = await FeedbackClient.StatusAsync(new HttpClient(fake), device, [7, 8, 9, 12], "https://relay.test/");
        Assert.Equal("https://relay.test/feedback/status", fake.Seen!.RequestUri!.ToString());
        Assert.Equal("1", fake.Seen.Headers.GetValues("x-biblestudy").Single());
        var sent = JsonDocument.Parse(fake.Body).RootElement;
        Assert.Equal(device, sent.GetProperty("device").GetString());
        Assert.Equal(4, sent.GetProperty("numbers").GetArrayLength());
        Assert.Equal(FeedbackOutcome.Sent, s.Outcome);
        Assert.Equal([FeedbackState.Done, FeedbackState.Closed, FeedbackState.Open], s.Items.Select(i => i.State));
        Assert.Equal("Danke, ist behoben.", s.Items[0].Replies.Single().Body);
        Assert.Equal([12], s.Gone);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, FeedbackOutcome.NotSetUp)]
    [InlineData(HttpStatusCode.TooManyRequests, FeedbackOutcome.TooMany)]
    [InlineData(HttpStatusCode.BadGateway, FeedbackOutcome.Failed)]
    public async Task A_failed_question_says_why(HttpStatusCode code, FeedbackOutcome outcome) =>
        Assert.Equal(outcome, (await FeedbackClient.StatusAsync(new HttpClient(new Fake(code)), new string('a', 64), [1], "https://relay.test")).Outcome);

    [Fact]
    public async Task Without_network_the_status_says_offline() =>
        Assert.Equal(FeedbackOutcome.Offline, (await FeedbackClient.StatusAsync(new HttpClient(new Fake(HttpStatusCode.OK, offline: true)), new string('a', 64), [1], "https://relay.test")).Outcome);

    static FeedbackStatus Status(params FeedbackStatusItem[] items) => new(FeedbackOutcome.Sent, items, []);
    static FeedbackStatusItem Item(int n, FeedbackState s, params long[] replies) =>
        new(n, s, "T", null, replies.Select(id => new FeedbackReply { Id = id, Body = "r" + id, At = Now }).ToList());

    [Fact]
    public void A_new_reply_marks_the_report_unread_once()
    {
        var store = new FeedbackStore(FilePath);
        store.Add(5, FeedbackKind.Bug, "Absturz", "Beim Teilen", null, Now);
        Assert.Empty(store.Apply(Status(Item(5, FeedbackState.Open)), Now));
        Assert.Equal(0, store.UnreadCount);

        var news = store.Apply(Status(Item(5, FeedbackState.Open, 100)), Now);
        Assert.Single(news);
        Assert.Equal(1, store.UnreadCount);
        store.MarkRead(5);
        Assert.Empty(store.Apply(Status(Item(5, FeedbackState.Open, 100)), Now));   // the same reply again is not new
        Assert.Equal(0, store.UnreadCount);

        Assert.Single(store.Apply(Status(Item(5, FeedbackState.Done, 100)), Now));  // closing is news too
        var again = new FeedbackStore(FilePath);                                    // and all of it is kept on the device
        Assert.Equal(FeedbackState.Done, again.Items.Single().State);
        Assert.Equal("r100", again.Items.Single().Replies.Single().Body);
        Assert.True(again.Items.Single().Unread);
    }

    [Fact]
    public void Settled_and_gone_reports_are_not_asked_about_any_more()
    {
        var store = new FeedbackStore(FilePath);
        store.Add(1, FeedbackKind.Bug, "a", "b", null, Now);
        store.Add(2, FeedbackKind.Bug, "a", "b", null, Now);
        store.Add(3, FeedbackKind.Bug, "a", "b", null, Now);
        store.Apply(new FeedbackStatus(FeedbackOutcome.Sent, [Item(1, FeedbackState.Done)], [3]), Now);
        Assert.Equal([1, 2], store.ToAsk(Now).Order());
        Assert.Equal([2], store.ToAsk(Now + FeedbackStore.SettledAfter + TimeSpan.FromDays(1)));
        Assert.Equal(FeedbackState.Gone, store.Items.Single(i => i.Number == 3).State);
    }

    [Fact]
    public void It_asks_on_its_own_only_every_few_hours_and_only_with_something_sent()
    {
        var store = new FeedbackStore(FilePath);
        Assert.False(store.Due(Now));
        store.Add(1, FeedbackKind.Idea, "a", "b", null, Now);
        Assert.True(store.Due(Now));
        store.Checked(Now);
        Assert.False(store.Due(Now + TimeSpan.FromHours(1)));
        Assert.True(store.Due(Now + FeedbackStore.CheckEvery));
    }

    [Fact]
    public void At_most_twenty_numbers_newest_first()
    {
        var store = new FeedbackStore(FilePath);
        for (var i = 1; i <= 25; i++) store.Add(i, FeedbackKind.Bug, "a", "b", null, Now.AddMinutes(i));
        var ask = store.ToAsk(Now);
        Assert.Equal(FeedbackStore.MaxAsk, ask.Count);
        Assert.Equal(25, ask[0]);
    }

    [Fact]
    public async Task An_answer_goes_to_the_relay_with_secret_and_number()
    {
        var fake = new Fake(HttpStatusCode.OK, """{"ok":true,"id":555,"at":"2026-12-18T11:00:00Z"}""");
        var device = new string('a', 64);
        var r = await FeedbackClient.ReplyAsync(new HttpClient(fake), device, 7, "  Geht jetzt, danke!  ", "https://relay.test/");
        Assert.Equal("https://relay.test/feedback/reply", fake.Seen!.RequestUri!.ToString());
        Assert.Equal("1", fake.Seen.Headers.GetValues("x-biblestudy").Single());
        var sent = JsonDocument.Parse(fake.Body).RootElement;
        Assert.Equal(device, sent.GetProperty("device").GetString());
        Assert.Equal(7, sent.GetProperty("number").GetInt32());
        Assert.Equal("Geht jetzt, danke!", sent.GetProperty("body").GetString());
        Assert.Equal(FeedbackOutcome.Sent, r.Outcome);
        Assert.Equal(555, r.Id);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"links"}""", FeedbackOutcome.Refused, FeedbackReplyProblem.Links)]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"long"}""", FeedbackOutcome.Refused, FeedbackReplyProblem.Long)]
    [InlineData(HttpStatusCode.NotFound, """{"error":"gone"}""", FeedbackOutcome.Refused, FeedbackReplyProblem.Gone)]
    [InlineData(HttpStatusCode.NotFound, "not found", FeedbackOutcome.Failed, FeedbackReplyProblem.None)]   // an older relay without answers
    [InlineData(HttpStatusCode.Conflict, """{"error":"locked"}""", FeedbackOutcome.Refused, FeedbackReplyProblem.Locked)]
    [InlineData(HttpStatusCode.TooManyRequests, "{}", FeedbackOutcome.TooMany, FeedbackReplyProblem.None)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}", FeedbackOutcome.NotSetUp, FeedbackReplyProblem.None)]
    public async Task A_refused_answer_says_why(HttpStatusCode code, string answer, FeedbackOutcome outcome, FeedbackReplyProblem problem)
    {
        var r = await FeedbackClient.ReplyAsync(new HttpClient(new Fake(code, answer)), new string('a', 64), 7, "Hallo", "https://relay.test");
        Assert.Equal(outcome, r.Outcome);
        Assert.Equal(problem, r.Problem);
    }

    [Fact]
    public async Task The_own_answers_come_back_apart_and_are_no_news()
    {
        var fake = new Fake(HttpStatusCode.OK, """
            {"items":[{"number":7,"state":"open","title":"Bug","replies":[{"id":11,"at":"2026-12-18T09:00:00Z","body":"Geht es jetzt?"}],
                       "yours":[{"id":12,"at":"2026-12-18T10:00:00Z","body":"Ja, `https://x.example` danke"}]}],"gone":[]}
            """);
        var status = await FeedbackClient.StatusAsync(new HttpClient(fake), new string('a', 64), [7], "https://relay.test");
        Assert.True(status.Items[0].Yours.Single().Mine);

        var store = new FeedbackStore(FilePath);
        store.Add(7, FeedbackKind.Bug, "Bug", "Absturz", null, Now);
        store.Apply(Status(Item(7, FeedbackState.Open, 11)), Now);
        store.MarkRead(7);
        store.AddMine(7, 12, "Ja, https://x.example danke", Now.AddMinutes(1));
        Assert.Equal(1, store.Items[0].ReplyCount);
        Assert.Empty(store.Apply(status, Now.AddMinutes(2)));                       // the own answer is no new reply
        var replies = store.Items[0].Replies;
        Assert.Equal([11L, 12L], replies.Select(r => r.Id));
        Assert.Equal("Ja, https://x.example danke", replies[1].Body);              // as typed, not as the relay shows it on GitHub
        Assert.Equal(0, store.UnreadCount);
    }

    [Fact]
    public void An_answer_just_sent_stays_until_the_relay_knows_it()
    {
        var store = new FeedbackStore(FilePath);
        store.Add(7, FeedbackKind.Bug, "Bug", "Absturz", null, Now);
        store.AddMine(7, 12, "Danke", Now);
        store.Apply(Status(Item(7, FeedbackState.Open)), Now.AddMinutes(1));
        Assert.Single(store.Items[0].Replies, r => r.Mine);
        store.Apply(Status(Item(7, FeedbackState.Open)), Now.AddDays(2));
        Assert.DoesNotContain(store.Items[0].Replies, r => r.Mine);
    }
}
