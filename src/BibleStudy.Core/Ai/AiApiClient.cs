using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BibleStudy.Core.Api;

namespace BibleStudy.Core.Ai;

/// <summary>
/// The AI window with the user's own API key (Claude, Gemini or ChatGPT), for phones and for computers without Claude Code.
/// The key belongs to the user and is billed by the provider; it goes only to the provider's own address, never anywhere else.
/// The same Bible tools as in the MCP server (ApiTools) run inside the app, so the answers can look things up and change things.
/// </summary>
public static class AiApi
{
    public const string Anthropic = "anthropic", Gemini = "gemini", OpenAi = "openai";

    public static readonly string[] Providers = [Anthropic, Gemini, OpenAi];

    public static string DisplayName(string provider) => provider switch
    {
        Gemini => "Gemini",
        OpenAi => "ChatGPT",
        _ => "Claude",
    };

    /// <summary>The model used when the user names none: the current one of each provider (Gemini Flash has a free quota).</summary>
    public static string DefaultModel(string provider) => provider switch
    {
        Gemini => "gemini-3.8-flash",
        OpenAi => "gpt-6.2-astra",
        _ => "claude-opus-5-5",
    };

    /// <summary>Where the user gets a key.</summary>
    public static string KeyPage(string provider) => provider switch
    {
        Gemini => "https://aistudio.google.com/apikey",
        OpenAi => "https://platform.openai.com/api-keys",
        _ => "https://platform.claude.com/settings/keys",
    };

    /// <summary>The key shortened for display: only its last four characters.</summary>
    public static string Masked(string key) => key.Length <= 8 ? "••••" : "••••" + key[^4..];
}

/// <summary>What the answer did: text that streams in, a tool that ran.</summary>
public abstract record AiApiEvent;
public sealed record AiApiText(string Text) : AiApiEvent;
public sealed record AiApiTool(string Name) : AiApiEvent;
/// <summary>A block of text is complete (a tool comes next): the next text starts a new block.</summary>
public sealed record AiApiBlockEnd : AiApiEvent;

/// <summary>An error the provider reported (wrong key, no credit, unknown model …), already in words for the user.</summary>
public sealed class AiApiException(string message) : Exception(message);

/// <summary>
/// One conversation with one provider. The history is kept in the provider's own form (thinking blocks and signatures included, which
/// must come back unchanged), so a conversation cannot move to another provider: it starts over there.
/// </summary>
public sealed class AiApiConversation(string provider)
{
    public string Provider { get; } = provider;
    internal readonly List<JsonNode> History = [];
    public int Turns => History.Count;

    /// <summary>Adds a question and its answer as plain text.</summary>
    internal void Remember(string question, string answer)
    {
        JsonObject Turn(string role, string text) => Provider == AiApi.Gemini
            ? new() { ["role"] = role, ["parts"] = new JsonArray(new JsonObject { ["text"] = text }) }
            : new() { ["role"] = role, ["content"] = text };
        History.Add(Turn("user", question));
        History.Add(Turn(Provider == AiApi.Gemini ? "model" : "assistant", answer));
    }
}

public sealed class AiApiClient(HttpClient http)
{
    /// <summary>How long one tool answer may be: a huge search result would only cost money and push the question out of view.</summary>
    const int MaxToolResult = 60_000;
    /// <summary>Tool calls per question; a model that keeps calling tools stops here.</summary>
    const int MaxRounds = 24;

    static readonly JsonSerializerOptions Compact = new() { WriteIndented = false };

    /// <summary>The tools as the AI sees them: every tool of the catalog that is meant for AI clients.</summary>
    public static IEnumerable<ApiTool> Tools => ApiTools.All.Where(t => t.Ai);

    /// <summary>Checks a key without costs: the provider lists its models. Returns null when the key works, otherwise the reason.</summary>
    public async Task<string?> CheckKeyAsync(string provider, string key, CancellationToken ct = default)
    {
        using var request = provider switch
        {
            AiApi.Gemini => Get("https://generativelanguage.googleapis.com/v1beta/models?pageSize=1", ("x-goog-api-key", key)),
            AiApi.OpenAi => Get("https://api.openai.com/v1/models", ("Authorization", "Bearer " + key)),
            _ => Get("https://api.anthropic.com/v1/models?limit=1", ("x-api-key", key), ("anthropic-version", AnthropicVersion)),
        };
        try
        {
            using var response = await http.SendAsync(request, ct);
            return response.IsSuccessStatusCode ? null : await ErrorTextAsync(provider, response, ct);
        }
        catch (HttpRequestException ex) { return NetError.IsNetwork(ex) ? NetError.Describe(ex) : L("Keine Verbindung: ") + ex.Message; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return NetError.NoAnswerText; }   // the time ran out, nobody cancelled
    }

    static HttpRequestMessage Get(string url, params (string Name, string Value)[] headers)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        foreach (var (name, value) in headers) request.Headers.TryAddWithoutValidation(name, value);
        return request;
    }

    /// <summary>
    /// Asks one question and runs the tools the model calls until it has answered. <paramref name="runTool"/> gets a tool name and its
    /// arguments and returns the tool's JSON answer.
    /// </summary>
    public async Task AskAsync(AiApiConversation conversation, string key, string? model, string systemPrompt, string question,
        Func<string, JsonElement, Task<string>> runTool, Action<AiApiEvent> onEvent, CancellationToken ct, IReadOnlyList<AiImage>? images = null)
    {
        images ??= [];
        var m = string.IsNullOrWhiteSpace(model) ? AiApi.DefaultModel(conversation.Provider) : model.Trim();
        var before = conversation.History.Count;
        var said = new StringBuilder();
        void Heard(AiApiEvent e)
        {
            if (e is AiApiText t) said.Append(t.Text);
            else if (e is AiApiBlockEnd && said.Length > 0 && said[^1] != '\n') said.Append('\n');
            onEvent(e);
        }
        try
        {
            await (conversation.Provider switch
            {
                AiApi.Gemini => AskGeminiAsync(conversation, key, m, systemPrompt, question, images, runTool, Heard, ct),
                AiApi.OpenAi => AskOpenAiAsync(conversation, key, m, systemPrompt, question, images, runTool, Heard, ct),
                _ => AskClaudeAsync(conversation, key, m, systemPrompt, question, images, runTool, Heard, ct),
            });
        }
        catch
        {
            // Stopped or failed in the middle: a tool call without its answer may be left in the history, and the provider would refuse
            // every later question of this conversation. Only the question and the words that did arrive are kept.
            conversation.History.RemoveRange(before, conversation.History.Count - before);
            if (said.ToString().Trim() is { Length: > 0 } text) conversation.Remember(question, text);
            throw;
        }
    }

    /// <summary>The first entry of a list in an answer; null when the list is missing or empty.</summary>
    static JsonNode? First(JsonNode? list) => list is JsonArray { Count: > 0 } a ? a[0] : null;

    // ---- Claude (Anthropic Messages API) ------------------------------------------------------------------------------------

    internal const string AnthropicVersion = "2026-10-21";

    /// <summary>Models that can hand a declined answer to another model on the server (beta "server-side fallback").</summary>
    static bool HasServerFallback(string model) =>
        model.StartsWith("claude-opus-5", StringComparison.Ordinal) || model.StartsWith("claude-sonnet-5-5", StringComparison.Ordinal) || model.StartsWith("claude-fable-5", StringComparison.Ordinal);

    async Task AskClaudeAsync(AiApiConversation c, string key, string model, string system, string question, IReadOnlyList<AiImage> images,
        Func<string, JsonElement, Task<string>> runTool, Action<AiApiEvent> onEvent, CancellationToken ct)
    {
        var tools = new JsonArray(Tools.Select(t => (JsonNode)new JsonObject
        {
            ["name"] = t.Name, ["description"] = t.Description, ["input_schema"] = ApiTools.InputSchema(t), ["eager_input_streaming"] = true,
        }).ToArray());
        c.History.Add(new JsonObject { ["role"] = "user", ["content"] = images.Count == 0 ? question : ClaudeContent(question, images) });
        for (var round = 0; round < MaxRounds; round++)
        {
            var body = new JsonObject
            {
                ["model"] = model, ["max_tokens"] = 64000, ["stream"] = true, ["system"] = system,
                ["tools"] = tools.DeepClone(), ["messages"] = new JsonArray(c.History.Select(h => h.DeepClone()).ToArray()),
            };
            var fallback = HasServerFallback(model);
            if (fallback) body["fallbacks"] = "default";
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages") { Content = Json(body) };
            request.Headers.TryAddWithoutValidation("x-api-key", key);
            request.Headers.TryAddWithoutValidation("anthropic-version", AnthropicVersion);
            if (fallback) request.Headers.TryAddWithoutValidation("anthropic-beta", "server-side-fallback-2026-07-01");

            // the answer's blocks are put together from the stream exactly as the API sends them back (thinking with its signature)
            var blocks = new SortedDictionary<int, JsonObject>();
            var partialJson = new Dictionary<int, StringBuilder>();
            string? stop = null;
            await foreach (var data in SseAsync(AiApi.Anthropic, request, ct))
            {
                var ev = JsonNode.Parse(data) as JsonObject;
                switch ((string?)ev?["type"])
                {
                    case "content_block_start":
                    {
                        var index = (int)ev!["index"]!;
                        var block = (JsonObject)ev["content_block"]!.DeepClone();
                        blocks[index] = block;
                        if ((string?)block["type"] == "tool_use") { partialJson[index] = new StringBuilder(); onEvent(new AiApiBlockEnd()); onEvent(new AiApiTool((string?)block["name"] ?? "")); }
                        break;
                    }
                    case "content_block_delta":
                    {
                        var index = (int)ev!["index"]!;
                        var delta = ev["delta"]!;
                        if (!blocks.TryGetValue(index, out var block)) break;
                        switch ((string?)delta["type"])
                        {
                            case "text_delta":
                                var text = (string?)delta["text"] ?? "";
                                block["text"] = ((string?)block["text"] ?? "") + text;
                                onEvent(new AiApiText(text));
                                break;
                            case "thinking_delta": block["thinking"] = ((string?)block["thinking"] ?? "") + (string?)delta["thinking"]; break;
                            case "signature_delta": block["signature"] = ((string?)block["signature"] ?? "") + (string?)delta["signature"]; break;
                            case "input_json_delta": if (partialJson.TryGetValue(index, out var sb)) sb.Append((string?)delta["partial_json"]); break;
                        }
                        break;
                    }
                    case "content_block_stop":
                    {
                        var index = (int)ev!["index"]!;
                        if (partialJson.TryGetValue(index, out var sb) && blocks.TryGetValue(index, out var block))
                        {
                            // eager streaming: the input is not checked by the server, so a broken one is caught here
                            JsonNode? input = null;
                            try { input = sb.Length == 0 ? new JsonObject() : JsonNode.Parse(sb.ToString()); } catch (JsonException) { }
                            block["input"] = input as JsonObject ?? new JsonObject();
                            if (input is not JsonObject) block["bs_invalid"] = true;
                        }
                        break;
                    }
                    case "message_delta": stop = (string?)ev!["delta"]?["stop_reason"] ?? stop; break;
                    case "error": throw new AiApiException((string?)ev!["error"]?["message"] ?? L("Claude meldet einen Fehler."));
                }
            }
            onEvent(new AiApiBlockEnd());
            var invalid = blocks.Values.Where(b => b.Remove("bs_invalid")).Select(b => (string?)b["id"]).ToHashSet();
            // The API takes no empty message and no empty text back, and no tool call that nobody answers (the answer was cut off at its
            // longest length in the middle of a call): only the text stays then.
            var keep = blocks.Values.Where(b => (string?)b["type"] == "text" ? ((string?)b["text"] ?? "").Trim().Length > 0 : stop == "tool_use" || !partialJson.Any()).ToList();
            if (keep.Any(b => (string?)b["type"] is "text" or "tool_use"))
                c.History.Add(new JsonObject { ["role"] = "assistant", ["content"] = new JsonArray(keep.Select(b => (JsonNode)b).ToArray()) });
            if (stop == "refusal") throw new AiApiException(L("Claude hat diese Anfrage abgelehnt."));
            if (stop != "tool_use") return;

            var results = new JsonArray();
            foreach (var call in blocks.Values.Where(b => (string?)b["type"] == "tool_use"))
            {
                var id = (string?)call["id"];
                var output = invalid.Contains(id) ? """{"error":"INVALID_JSON: the tool input was not valid JSON, send it again."}"""
                    : await RunToolSafeAsync(runTool, (string?)call["name"] ?? "", call["input"]);
                results.Add(new JsonObject { ["type"] = "tool_result", ["tool_use_id"] = id, ["content"] = output });
            }
            c.History.Add(new JsonObject { ["role"] = "user", ["content"] = results });
        }
        throw new AiApiException(L("Die KI hat zu viele Werkzeuge nacheinander aufgerufen und wurde angehalten."));
    }

    // ---- Gemini (Google AI Studio) ------------------------------------------------------------------------------------------

    async Task AskGeminiAsync(AiApiConversation c, string key, string model, string system, string question, IReadOnlyList<AiImage> images,
        Func<string, JsonElement, Task<string>> runTool, Action<AiApiEvent> onEvent, CancellationToken ct)
    {
        var declarations = new JsonArray(Tools.Select(t => (JsonNode)new JsonObject
        {
            ["name"] = t.Name, ["description"] = t.Description, ["parametersJsonSchema"] = ApiTools.InputSchema(t),
        }).ToArray());
        c.History.Add(new JsonObject { ["role"] = "user", ["parts"] = Parts(images.Select(i => new JsonObject { ["inlineData"] = new JsonObject { ["mimeType"] = i.Mime, ["data"] = i.Base64 } }), new JsonObject { ["text"] = question }) });
        for (var round = 0; round < MaxRounds; round++)
        {
            var body = new JsonObject
            {
                ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = system }) },
                ["contents"] = new JsonArray(c.History.Select(h => h.DeepClone()).ToArray()),
                ["tools"] = new JsonArray(new JsonObject { ["functionDeclarations"] = declarations.DeepClone() }),
            };
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:streamGenerateContent?alt=sse";
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = Json(body) };
            request.Headers.TryAddWithoutValidation("x-goog-api-key", key);

            // every part comes back unchanged (Gemini needs its thought signatures on the next request)
            var parts = new JsonArray();
            string? finish = null;
            await foreach (var data in SseAsync(AiApi.Gemini, request, ct))
            {
                var chunk = JsonNode.Parse(data);
                if (chunk?["error"] is { } error) throw new AiApiException((string?)error["message"] ?? L("Gemini meldet einen Fehler."));
                var candidate = First(chunk?["candidates"]);
                if (candidate is null) continue;
                finish = (string?)candidate["finishReason"] ?? finish;
                if (candidate["content"]?["parts"] is not JsonArray got) continue;
                foreach (var part in got)
                {
                    if (part is null) continue;
                    if (part["text"] is { } text && part["thought"] is null) onEvent(new AiApiText((string?)text ?? ""));
                    if (part["functionCall"] is { } fc) { onEvent(new AiApiBlockEnd()); onEvent(new AiApiTool((string?)fc["name"] ?? "")); }
                    parts.Add(part.DeepClone());
                }
            }
            onEvent(new AiApiBlockEnd());
            if (parts.Count > 0) c.History.Add(new JsonObject { ["role"] = "model", ["parts"] = parts });
            var calls = parts.Select(p => p?["functionCall"]).OfType<JsonObject>().ToList();
            if (calls.Count == 0)
            {
                if (parts.Count == 0 && finish is "SAFETY" or "PROHIBITED_CONTENT" or "BLOCKLIST" or "RECITATION")
                    throw new AiApiException(L("Gemini hat diese Anfrage abgelehnt."));
                return;
            }
            var responses = new JsonArray();
            foreach (var call in calls)
            {
                var output = await RunToolSafeAsync(runTool, (string?)call["name"] ?? "", call["args"]);
                JsonNode? result;
                try { result = JsonNode.Parse(output); } catch (JsonException) { result = null; }
                var response = new JsonObject { ["name"] = (string?)call["name"], ["response"] = result is JsonObject o ? o : new JsonObject { ["result"] = result ?? output } };
                if (call["id"] is { } id) response["id"] = id.DeepClone();
                responses.Add(new JsonObject { ["functionResponse"] = response });
            }
            c.History.Add(new JsonObject { ["role"] = "user", ["parts"] = responses });
        }
        throw new AiApiException(L("Die KI hat zu viele Werkzeuge nacheinander aufgerufen und wurde angehalten."));
    }

    // ---- ChatGPT (OpenAI Chat Completions) ----------------------------------------------------------------------------------

    async Task AskOpenAiAsync(AiApiConversation c, string key, string model, string system, string question, IReadOnlyList<AiImage> images,
        Func<string, JsonElement, Task<string>> runTool, Action<AiApiEvent> onEvent, CancellationToken ct)
    {
        var tools = new JsonArray(Tools.Select(t => (JsonNode)new JsonObject
        {
            ["type"] = "function",
            ["function"] = new JsonObject { ["name"] = t.Name, ["description"] = t.Description, ["parameters"] = ApiTools.InputSchema(t) },
        }).ToArray());
        c.History.Add(new JsonObject
        {
            ["role"] = "user",
            ["content"] = images.Count == 0 ? question : Parts(images.Select(i => new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = $"data:{i.Mime};base64,{i.Base64}" } }),
                new JsonObject { ["type"] = "text", ["text"] = question }),
        });
        for (var round = 0; round < MaxRounds; round++)
        {
            var messages = new JsonArray(new JsonObject { ["role"] = "developer", ["content"] = system });
            foreach (var h in c.History) messages.Add(h.DeepClone());
            var body = new JsonObject { ["model"] = model, ["stream"] = true, ["messages"] = messages, ["tools"] = tools.DeepClone() };
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/chat/completions") { Content = Json(body) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);

            var text = new StringBuilder();
            var calls = new SortedDictionary<int, (string Id, string Name, StringBuilder Args)>();
            await foreach (var data in SseAsync(AiApi.OpenAi, request, ct))
            {
                if (data == "[DONE]") break;
                var chunk = JsonNode.Parse(data);
                if (chunk?["error"] is { } error) throw new AiApiException((string?)error["message"] ?? L("ChatGPT meldet einen Fehler."));
                var delta = First(chunk?["choices"])?["delta"];   // the last chunk may come with an empty list
                if (delta is null) continue;
                if ((string?)delta["content"] is { Length: > 0 } piece) { text.Append(piece); onEvent(new AiApiText(piece)); }
                if (delta["refusal"] is JsonValue refusal && (string?)refusal is { Length: > 0 } r) { text.Append(r); onEvent(new AiApiText(r)); }
                if (delta["tool_calls"] is JsonArray toolCalls)
                    foreach (var tc in toolCalls)
                    {
                        if (tc is null) continue;
                        var index = (int?)tc["index"] ?? 0;
                        if (!calls.TryGetValue(index, out var call))
                        {
                            call = ((string?)tc["id"] ?? "", (string?)tc["function"]?["name"] ?? "", new StringBuilder());
                            calls[index] = call;
                            onEvent(new AiApiBlockEnd());
                            onEvent(new AiApiTool(call.Name));
                        }
                        call.Args.Append((string?)tc["function"]?["arguments"]);
                    }
            }
            onEvent(new AiApiBlockEnd());
            var assistant = new JsonObject { ["role"] = "assistant", ["content"] = text.Length > 0 ? text.ToString() : null };
            if (calls.Count > 0)
                assistant["tool_calls"] = new JsonArray(calls.Values.Select(call => (JsonNode)new JsonObject
                {
                    ["id"] = call.Id, ["type"] = "function", ["function"] = new JsonObject { ["name"] = call.Name, ["arguments"] = call.Args.ToString() },
                }).ToArray());
            if (text.Length > 0 || calls.Count > 0) c.History.Add(assistant);   // an empty message would be refused with the next question
            if (calls.Count == 0) return;
            foreach (var call in calls.Values)
            {
                JsonNode? args;
                try { args = call.Args.Length == 0 ? new JsonObject() : JsonNode.Parse(call.Args.ToString()); } catch (JsonException) { args = null; }
                var output = args is JsonObject ? await RunToolSafeAsync(runTool, call.Name, args)
                    : """{"error":"the arguments were not valid JSON, send them again."}""";
                c.History.Add(new JsonObject { ["role"] = "tool", ["tool_call_id"] = call.Id, ["content"] = output });
            }
        }
        throw new AiApiException(L("Die KI hat zu viele Werkzeuge nacheinander aufgerufen und wurde angehalten."));
    }

    // ---- shared -------------------------------------------------------------------------------------------------------------

    /// <summary>The pictures first, then the words about them (the providers advise this order).</summary>
    static JsonArray Parts(IEnumerable<JsonNode> pictures, JsonNode text) => new([.. pictures, text]);

    /// <summary>A question with pictures as Claude takes it, in the API and in Claude Code alike.</summary>
    public static JsonArray ClaudeContent(string question, IEnumerable<AiImage> images) =>
        Parts(images.Select(i => new JsonObject { ["type"] = "image", ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = i.Mime, ["data"] = i.Base64 } }),
            new JsonObject { ["type"] = "text", ["text"] = question });

    static StringContent Json(JsonNode body) => new(body.ToJsonString(Compact), Encoding.UTF8, "application/json");

    static async Task<string> RunToolSafeAsync(Func<string, JsonElement, Task<string>> runTool, string name, JsonNode? input)
    {
        string output;
        try
        {
            using var doc = JsonDocument.Parse((input ?? new JsonObject()).ToJsonString());
            output = await runTool(name, doc.RootElement.Clone());
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { output = JsonSerializer.Serialize(new { error = ex.Message }); }
        if (output.Length <= MaxToolResult) return output;
        var cut = char.IsHighSurrogate(output[MaxToolResult - 1]) ? MaxToolResult - 1 : MaxToolResult;   // never half a character
        return output[..cut] + "\n[… cut off, ask for less]";
    }

    /// <summary>Sends the request and yields the data lines of the server-sent events. A refused request becomes an <see cref="AiApiException"/>.</summary>
    async IAsyncEnumerable<string> SseAsync(string provider, HttpRequestMessage request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        HttpResponseMessage response;
        try { response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct); }
        catch (HttpRequestException ex) { throw new AiApiException(NetError.IsNetwork(ex) ? NetError.Describe(ex) : L("Keine Verbindung: ") + ex.Message); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new AiApiException(NetError.NoAnswerText); }   // the time ran out, nobody pressed stop
        using (response)
        {
            if (!response.IsSuccessStatusCode) throw new AiApiException(await ErrorTextAsync(provider, response, ct));
            using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var data = new StringBuilder();
            string? line;
            while ((line = await reader.ReadLineAsync(ct)) is not null)
            {
                if (line.Length == 0)
                {
                    if (data.Length > 0) { yield return data.ToString(); data.Clear(); }
                    continue;
                }
                if (line.StartsWith("data:", StringComparison.Ordinal))
                {
                    if (data.Length > 0) data.Append('\n');
                    data.Append(line.AsSpan(5).TrimStart(' '));
                }
            }
            if (data.Length > 0) yield return data.ToString();
        }
    }

    /// <summary>The provider's error in words for the user; the usual cases (wrong key, no credit, quota) get a clear sentence.</summary>
    internal static async Task<string> ErrorTextAsync(string provider, HttpResponseMessage response, CancellationToken ct)
    {
        string? message = null;
        try
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            var node = JsonNode.Parse(body);
            var error = node is JsonArray arr ? arr[0]?["error"] : node?["error"];
            message = error is JsonValue ? (string?)error : (string?)error?["message"];
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
        var name = AiApi.DisplayName(provider);
        var code = (int)response.StatusCode;
        var reason = code switch
        {
            401 or 403 => L("Der API-Schlüssel für {0} wird nicht angenommen. Prüfe ihn in den Einstellungen → KI.", name),
            429 => L("{0}: Zu viele Anfragen oder das Kontingent ist aufgebraucht. Warte kurz oder prüfe dein Guthaben beim Anbieter.", name),
            404 => L("{0} kennt dieses Modell nicht. Prüfe den Modellnamen in den Einstellungen → KI.", name),
            _ => L("{0} meldet einen Fehler ({1}).", name, code),
        };
        // Google answers a wrong key with 400 "API key not valid"
        if (code == 400 && message?.Contains("API key", StringComparison.OrdinalIgnoreCase) == true)
            reason = L("Der API-Schlüssel für {0} wird nicht angenommen. Prüfe ihn in den Einstellungen → KI.", name);
        return string.IsNullOrWhiteSpace(message) ? reason : reason + " " + message;
    }
}
