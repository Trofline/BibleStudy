using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using BibleStudy.Core.Ai;

namespace BibleStudy.Tests;

/// <summary>Translating commentary notes: what is already in the reader's language is not sent, each text is kept once, and the request is lean.</summary>
public class CommentaryTranslationTests
{
    [Theory]
    [InlineData("And the children of Israel were fruitful, and increased abundantly, and multiplied. This was the fulfilment of the promise that God had made to Abraham.", "en")]
    [InlineData("Und die Kinder Israel wuchsen und mehrten sich. Das ist die Erfüllung der Verheißung, die Gott dem Abraham gegeben hatte, und er hielt sie auch.", "de")]
    [InlineData("Y los hijos de Israel fructificaron y se multiplicaron. Es el cumplimiento de la promesa que Dios había hecho a Abraham, y la cumplió por su gracia.", "es")]
    [InlineData("Et les enfants d’Israël furent féconds et se multiplièrent. C’est l’accomplissement de la promesse que Dieu avait faite à Abraham, et il la tient pour nous.", "fr")]
    [InlineData("И сыны Израилевы расплодились и размножились. Это исполнение обетования, данного Богом Аврааму.", "ru")]
    public void GuessesTheLanguage(string text, string lang) => Assert.Equal(lang, TextLanguage.Guess(text));

    [Fact]
    public void ShortTextIsNotGuessed() => Assert.Null(TextLanguage.Guess("1-3."));

    [Fact]
    public void CacheKeepsATranslationOnceAndCounts()
    {
        var path = Path.Combine(Path.GetTempPath(), "bs-ct-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            var cache = new CommentaryTranslationCache(path);
            Assert.Null(cache.Get("de", "The Lord is my shepherd."));
            cache.Put("de", "The Lord is my shepherd.", "Der Herr ist mein Hirte.", "anthropic", 120);
            cache.Put("de", "  The Lord is my shepherd.  ", "Der Herr ist mein Hirte.", "anthropic", 120);   // same text: one row
            Assert.Equal("Der Herr ist mein Hirte.", new CommentaryTranslationCache(path).Get("de", "The Lord is my shepherd."));
            Assert.Null(cache.Get("fr", "The Lord is my shepherd."));
            Assert.Equal((1, 120L), cache.Stats("de"));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); File.Delete(path); }
    }

    sealed class Fake(string answer) : HttpMessageHandler
    {
        public JsonNode? Body; public HttpRequestMessage? Request;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request; Body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task ClaudeRequestIsSmallWithoutToolsOrThinking()
    {
        var fake = new Fake("""{"content":[{"type":"text","text":"Der Herr ist mein Hirte."}],"usage":{"input_tokens":40,"output_tokens":12}}""");
        var (text, tokens) = await AiApiOneShot.AskAsync(new HttpClient(fake), AiApi.Anthropic, "k", CommentaryPrompt.Model(AiApi.Anthropic), CommentaryPrompt.System("de"), "The Lord is my shepherd.", CancellationToken.None);
        Assert.Equal("Der Herr ist mein Hirte.", text);
        Assert.Equal(52, tokens);
        Assert.Equal("claude-haiku-5-5", (string?)fake.Body!["model"]);
        Assert.Equal("disabled", (string?)fake.Body["thinking"]!["type"]);
        Assert.Null(fake.Body["tools"]);
        Assert.Contains("German", (string?)fake.Body["system"]);
    }

    [Fact]
    public async Task GeminiAndChatGptAnswersAreRead()
    {
        var g = new Fake("""{"candidates":[{"content":{"parts":[{"text":"Hallo"}]}}],"usageMetadata":{"totalTokenCount":30}}""");
        Assert.Equal(("Hallo", 30), await AiApiOneShot.AskAsync(new HttpClient(g), AiApi.Gemini, "k", "m", "s", "Hello", CancellationToken.None));
        var o = new Fake("""{"choices":[{"message":{"content":"Hallo"}}],"usage":{"total_tokens":25}}""");
        Assert.Equal(("Hallo", 25), await AiApiOneShot.AskAsync(new HttpClient(o), AiApi.OpenAi, "k", "m", "s", "Hello", CancellationToken.None));
    }
}
