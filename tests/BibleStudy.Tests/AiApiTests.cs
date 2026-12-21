using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BibleStudy.Core.Ai;

namespace BibleStudy.Tests;

/// <summary>The AI with the user's own key: the tool loop of each provider, against recorded-style answers (no network, no key).</summary>
public class AiApiTests
{
    /// <summary>Answers the requests one after the other with the given event streams and keeps what was sent.</summary>
    sealed class Fake(params string[] streams) : HttpMessageHandler
    {
        int _next;
        public readonly List<(HttpRequestMessage Request, JsonNode Body)> Sent = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent.Add((request, JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(streams[_next++], Encoding.UTF8, "text/event-stream") };
        }
    }

    static string Sse(params string[] data) => string.Concat(data.Select(d => "data: " + d + "\n\n"));

    static async Task<(List<AiApiEvent> Events, List<string> Tools)> Ask(Fake fake, string provider, AiApiConversation? c = null)
    {
        var events = new List<AiApiEvent>();
        var tools = new List<string>();
        await new AiApiClient(new HttpClient(fake)).AskAsync(c ?? new AiApiConversation(provider), "test-key", null, "system", "Was steht in Joh 3,16?",
            (name, args) => { tools.Add(name + " " + args.GetRawText()); return Task.FromResult("""{"text":"Denn also hat Gott die Welt geliebt"}"""); },
            events.Add, CancellationToken.None);
        return (events, tools);
    }

    [Fact]
    public async Task ClaudeRunsTheToolAndSendsThinkingBack()
    {
        var fake = new Fake(
            Sse("""{"type":"message_start","message":{}}""",
                """{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":""}}""",
                """{"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"sig"}}""",
                """{"type":"content_block_stop","index":0}""",
                """{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"tu1","name":"get_passage","input":{}}}""",
                """{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"book\":\"JHN\","}}""",
                """{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"\"chapter\":3}"}}""",
                """{"type":"content_block_stop","index":1}""",
                """{"type":"message_delta","delta":{"stop_reason":"tool_use"}}"""),
            Sse("""{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
                """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Gott liebt "}}""",
                """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"die Welt."}}""",
                """{"type":"content_block_stop","index":0}""",
                """{"type":"message_delta","delta":{"stop_reason":"end_turn"}}"""));
        var (events, tools) = await Ask(fake, AiApi.Anthropic);

        Assert.Equal(["get_passage {\"book\":\"JHN\",\"chapter\":3}"], tools);
        Assert.Equal("Gott liebt die Welt.", string.Concat(events.OfType<AiApiText>().Select(t => t.Text)));
        var (request, second) = fake.Sent[1];
        Assert.Equal("https://api.anthropic.com/v1/messages", request.RequestUri!.ToString());
        Assert.Equal("test-key", request.Headers.GetValues("x-api-key").Single());
        Assert.Equal("claude-opus-5-5", (string?)second["model"]);
        var messages = second["messages"]!.AsArray();
        Assert.Equal(3, messages.Count);
        // the thinking block goes back unchanged, with its signature
        Assert.Equal("sig", (string?)messages[1]!["content"]![0]!["signature"]);
        Assert.Equal("tu1", (string?)messages[2]!["content"]![0]!["tool_use_id"]);
    }

    static readonly string Answer = Sse("""{"type":"content_block_start","index":0,"content_block":{"type":"text","text":"Ja."}}""", """{"type":"message_delta","delta":{"stop_reason":"end_turn"}}""");

    /// <summary>Every tool call of the history must be answered in the next message, or the provider refuses all later questions.</summary>
    static void AssertAnswered(JsonNode body)
    {
        var messages = body["messages"]!.AsArray();
        for (var i = 0; i < messages.Count; i++)
        {
            if (messages[i]!["content"] is not JsonArray content) continue;
            Assert.NotEmpty(content);
            foreach (var call in content.Where(b => (string?)b!["type"] == "tool_use"))
                Assert.Contains(messages[i + 1]!["content"]!.AsArray(), r => (string?)r!["tool_use_id"] == (string?)call!["id"]);
        }
    }

    [Fact]
    public async Task AfterStoppingInTheMiddleOfAToolTheConversationGoesOn()
    {
        var c = new AiApiConversation(AiApi.Anthropic);
        var fake = new Fake(
            Sse("""{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
                """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Ich schaue nach."}}""",
                """{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"tu1","name":"get_passage","input":{}}}""",
                """{"type":"content_block_stop","index":1}""",
                """{"type":"message_delta","delta":{"stop_reason":"tool_use"}}"""), Answer);
        await Assert.ThrowsAsync<OperationCanceledException>(() => new AiApiClient(new HttpClient(fake)).AskAsync(c, "k", null, "s", "Erste Frage",
            (_, _) => throw new OperationCanceledException(), _ => { }, CancellationToken.None));
        await Ask(fake, AiApi.Anthropic, c);
        AssertAnswered(fake.Sent[1].Body);
        var sent = fake.Sent[1].Body["messages"]!.AsArray();
        Assert.Equal(["Erste Frage", "Ich schaue nach.", "Was steht in Joh 3,16?"], sent.Select(m => (string?)m!["content"]));
    }

    [Fact]
    public async Task AnAnswerCutOffInAToolCallOrWithoutWordsDoesNotBlockTheConversation()
    {
        var c = new AiApiConversation(AiApi.Anthropic);
        var fake = new Fake(
            Sse("""{"type":"content_block_start","index":0,"content_block":{"type":"tool_use","id":"tu1","name":"get_passage","input":{}}}""", """{"type":"message_delta","delta":{"stop_reason":"max_tokens"}}"""),
            Sse("""{"type":"message_delta","delta":{"stop_reason":"end_turn"}}"""), Answer);
        await Ask(fake, AiApi.Anthropic, c);
        await Ask(fake, AiApi.Anthropic, c);
        await Ask(fake, AiApi.Anthropic, c);
        AssertAnswered(fake.Sent[2].Body);
    }

    [Theory]
    [InlineData(AiApi.Gemini, """{"candidates":[]}""")]
    [InlineData(AiApi.OpenAi, """{"choices":[]}""")]
    public async Task AnEmptyListInTheAnswerIsNoError(string provider, string chunk)
    {
        var (events, _) = await Ask(new Fake(Sse(chunk)), provider);
        Assert.Empty(events.OfType<AiApiText>());
    }

    [Fact]
    public async Task GeminiKeepsThePartsAndAnswersTheFunction()
    {
        var fake = new Fake(
            Sse("""{"candidates":[{"content":{"role":"model","parts":[{"functionCall":{"name":"get_passage","args":{"book":"JHN","chapter":3}},"thoughtSignature":"abc"}]}}]}"""),
            Sse("""{"candidates":[{"content":{"role":"model","parts":[{"text":"Gott liebt "}]}}]}""",
                """{"candidates":[{"content":{"role":"model","parts":[{"text":"die Welt."}]},"finishReason":"STOP"}]}"""));
        var (events, tools) = await Ask(fake, AiApi.Gemini);

        Assert.Single(tools);
        Assert.Equal("Gott liebt die Welt.", string.Concat(events.OfType<AiApiText>().Select(t => t.Text)));
        var (request, second) = fake.Sent[1];
        Assert.Contains(":streamGenerateContent?alt=sse", request.RequestUri!.ToString());
        Assert.Equal("test-key", request.Headers.GetValues("x-goog-api-key").Single());
        var contents = second["contents"]!.AsArray();
        Assert.Equal("abc", (string?)contents[1]!["parts"]![0]!["thoughtSignature"]);
        Assert.Equal("Denn also hat Gott die Welt geliebt", (string?)contents[2]!["parts"]![0]!["functionResponse"]!["response"]!["text"]);
    }

    [Fact]
    public async Task OpenAiCollectsTheToolCallFromPieces()
    {
        var fake = new Fake(
            Sse("""{"choices":[{"delta":{"tool_calls":[{"index":0,"id":"call1","function":{"name":"get_passage","arguments":"{\"book\":"}}]}}]}""",
                """{"choices":[{"delta":{"tool_calls":[{"index":0,"function":{"arguments":"\"JHN\",\"chapter\":3}"}}]}}]}""",
                """{"choices":[{"delta":{},"finish_reason":"tool_calls"}]}""", "[DONE]"),
            Sse("""{"choices":[{"delta":{"content":"Gott liebt die Welt."}}]}""", "[DONE]"));
        var (events, tools) = await Ask(fake, AiApi.OpenAi);

        Assert.Equal(["get_passage {\"book\":\"JHN\",\"chapter\":3}"], tools);
        Assert.Equal("Gott liebt die Welt.", string.Concat(events.OfType<AiApiText>().Select(t => t.Text)));
        var messages = fake.Sent[1].Body["messages"]!.AsArray();
        Assert.Equal("developer", (string?)messages[0]!["role"]);
        Assert.Equal("call1", (string?)messages[2]!["tool_calls"]![0]!["id"]);
        Assert.Equal("tool", (string?)messages[3]!["role"]);
    }

    [Fact]
    public async Task AWrongKeyBecomesASentence()
    {
        var handler = new StatusHandler(HttpStatusCode.Unauthorized, """{"type":"error","error":{"type":"authentication_error","message":"invalid x-api-key"}}""");
        var problem = await new AiApiClient(new HttpClient(handler)).CheckKeyAsync(AiApi.Anthropic, "wrong");
        Assert.NotNull(problem);
        Assert.Contains("invalid x-api-key", problem);
    }

    [Fact]
    public void OnlyTheLastCharactersOfAKeyAreShown()
    {
        Assert.Equal("••••wxyz", AiApi.Masked("sk-ant-api03-abcdefghijklmnopqrstuvwxyz"));
        Assert.DoesNotContain("abc", AiApi.Masked("sk-ant-api03-abcdefghijklmnopqrstuvwxyz"));
    }

    sealed class StatusHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}
