using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Core.Ai;

/// <summary>
/// Which of the program's languages a text is written in, from its most common little words (no network, no AI).
/// A commentary note that is already in the reader's language is not sent to be translated.
/// </summary>
public static class TextLanguage
{
    static readonly Dictionary<string, HashSet<string>> Words = new()
    {
        ["en"] = ["the", "and", "of", "to", "is", "that", "in", "he", "his", "it", "was", "not", "with", "for", "this", "which", "be", "as", "are", "they"],
        ["de"] = ["der", "die", "und", "das", "ist", "nicht", "zu", "den", "er", "sich", "mit", "ein", "auf", "dem", "des", "es", "sie", "wir", "auch", "eine"],
        ["es"] = ["el", "la", "de", "que", "y", "los", "en", "las", "por", "se", "del", "una", "con", "su", "para", "es", "no", "al", "lo", "como"],
        ["fr"] = ["le", "la", "les", "et", "des", "est", "que", "qui", "une", "dans", "il", "ne", "pas", "du", "au", "sur", "pour", "nous", "sont", "son"],
    };

    /// <summary>"en", "de", "es", "fr", "ru", or null when the text is too short or mixed to tell.</summary>
    public static string? Guess(string text)
    {
        var letters = 0; var cyrillic = 0;
        foreach (var ch in text)
        {
            if (!char.IsLetter(ch)) continue;
            letters++;
            if (ch is >= 'Ѐ' and <= 'ӿ') cyrillic++;
        }
        if (letters < 20) return null;
        if (cyrillic > letters / 2) return "ru";
        var counts = Words.Keys.ToDictionary(k => k, _ => 0);
        var total = 0;
        foreach (var raw in text.Split([' ', '\n', '\r', '\t', ',', '.', ';', ':', '!', '?', '(', ')', '"', '“', '”', '„', '«', '»', '\''], StringSplitOptions.RemoveEmptyEntries))
        {
            var w = raw.ToLowerInvariant();
            total++;
            foreach (var (lang, set) in Words) if (set.Contains(w)) counts[lang]++;
        }
        var best = counts.OrderByDescending(c => c.Value).ToList();
        // a clear lead: enough little words, and clearly more than the next language (Spanish and French share "la", "de" …)
        return best[0].Value >= Math.Max(3, total / 12) && best[0].Value > best[1].Value * 1.5 ? best[0].Key : null;
    }

    public static string EnglishName(string code) => code switch
    {
        "de" => "German", "es" => "Spanish", "fr" => "French", "ru" => "Russian", _ => "English",
    };
}

/// <summary>
/// The translations of commentary notes, kept for good: one row per text and language. The same text is never translated twice,
/// also not when it stands in two volumes. Holds a running count of what was translated and the tokens it took.
/// </summary>
public sealed class CommentaryTranslationCache
{
    readonly string _path;

    public CommentaryTranslationCache(string path)
    {
        _path = path;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var con = Open();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "CREATE TABLE IF NOT EXISTS translations(lang TEXT NOT NULL, hash TEXT NOT NULL, text TEXT NOT NULL, engine TEXT, tokens INTEGER NOT NULL DEFAULT 0, made TEXT, PRIMARY KEY(lang, hash));";
        cmd.ExecuteNonQuery();
    }

    SqliteConnection Open() { var con = new SqliteConnection($"Data Source={_path}"); con.Open(); return con; }

    /// <summary>The key of a text: its SHA-256, so the cache holds no copy of the original.</summary>
    public static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.Trim())))[..32];

    public string? Get(string lang, string text)
    {
        using var con = Open();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT text FROM translations WHERE lang=$l AND hash=$h";
        cmd.Parameters.AddWithValue("$l", lang); cmd.Parameters.AddWithValue("$h", Hash(text));
        return cmd.ExecuteScalar() as string;
    }

    public void Put(string lang, string text, string translation, string engine, int tokens)
    {
        using var con = Open();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO translations(lang,hash,text,engine,tokens,made) VALUES($l,$h,$t,$e,$k,$d)";
        cmd.Parameters.AddWithValue("$l", lang); cmd.Parameters.AddWithValue("$h", Hash(text)); cmd.Parameters.AddWithValue("$t", translation);
        cmd.Parameters.AddWithValue("$e", engine); cmd.Parameters.AddWithValue("$k", tokens); cmd.Parameters.AddWithValue("$d", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    /// <summary>How many notes were translated into this language, and the tokens counted for them (input and output).</summary>
    public (int Notes, long Tokens) Stats(string lang)
    {
        using var con = Open();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*), COALESCE(SUM(tokens),0) FROM translations WHERE lang=$l";
        cmd.Parameters.AddWithValue("$l", lang);
        using var r = cmd.ExecuteReader();
        return r.Read() ? (r.GetInt32(0), r.GetInt64(1)) : (0, 0);
    }
}

/// <summary>The short prompt for a commentary note: kept small on purpose, it is sent with every note.</summary>
public static class CommentaryPrompt
{
    public static string System(string lang) =>
        $"Translate the user's Bible commentary text into {TextLanguage.EnglishName(lang)}. Keep verse numbers and Bible references. Reply with the translation only.";

    /// <summary>The cheapest model of each provider that translates well (the chat model the user chose may be a large one).</summary>
    public static string Model(string provider) => provider switch
    {
        AiApi.Anthropic => "claude-haiku-5-5",
        _ => AiApi.DefaultModel(provider),
    };
}

/// <summary>A plain one-shot request (no tools, no history, no thinking): for translating, where every token counts.</summary>
public static class AiApiOneShot
{
    /// <summary>Sends <paramref name="text"/> with a short system line; returns the answer and the tokens the provider counted.</summary>
    public static async Task<(string Text, int Tokens)> AskAsync(HttpClient http, string provider, string key, string model, string system, string text, CancellationToken ct)
    {
        HttpRequestMessage request;
        switch (provider)
        {
            case AiApi.Gemini:
                request = new HttpRequestMessage(HttpMethod.Post, $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent")
                {
                    Content = Json(new JsonObject
                    {
                        ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = system }) },
                        ["contents"] = new JsonArray(new JsonObject { ["role"] = "user", ["parts"] = new JsonArray(new JsonObject { ["text"] = text }) }),
                    }),
                };
                request.Headers.TryAddWithoutValidation("x-goog-api-key", key);
                break;
            case AiApi.OpenAi:
                request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/chat/completions")
                {
                    Content = Json(new JsonObject
                    {
                        ["model"] = model,
                        ["messages"] = new JsonArray(new JsonObject { ["role"] = "developer", ["content"] = system }, new JsonObject { ["role"] = "user", ["content"] = text }),
                    }),
                };
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
                break;
            default:
                request = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
                {
                    Content = Json(new JsonObject
                    {
                        // no thinking: a translation needs none, and thinking tokens would cost as much as the translation itself
                        ["model"] = model, ["max_tokens"] = Math.Clamp(text.Length, 8000, 60000), ["system"] = system, ["thinking"] = new JsonObject { ["type"] = "disabled" },
                        ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = text }),
                    }),
                };
                request.Headers.TryAddWithoutValidation("x-api-key", key);
                request.Headers.TryAddWithoutValidation("anthropic-version", AiApiClient.AnthropicVersion);
                break;
        }
        using (request)
        {
            HttpResponseMessage response;
            try { response = await http.SendAsync(request, ct); }
            catch (HttpRequestException ex) { throw new AiApiException(NetError.IsNetwork(ex) ? NetError.Describe(ex) : Loc.L("Keine Verbindung: ") + ex.Message); }
            using (response)
            {
                if (!response.IsSuccessStatusCode) throw new AiApiException(await AiApiClient.ErrorTextAsync(provider, response, ct));
                var node = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));
                // an answer that was cut off must not be kept as the translation
                if ((string?)node?["stop_reason"] == "max_tokens" || (string?)node?["choices"]?[0]?["finish_reason"] == "length" || (string?)node?["candidates"]?[0]?["finishReason"] == "MAX_TOKENS")
                    throw new AiApiException(Loc.L("Die Antwort war zu lang und wurde abgeschnitten."));
                return provider switch
                {
                    AiApi.Gemini => (string.Concat((node?["candidates"]?[0]?["content"]?["parts"] as JsonArray ?? []).Where(p => p?["thought"] is null).Select(p => (string?)p?["text"] ?? "")),
                                     Int(node?["usageMetadata"]?["totalTokenCount"])),
                    AiApi.OpenAi => ((string?)node?["choices"]?[0]?["message"]?["content"] ?? "", Int(node?["usage"]?["total_tokens"])),
                    _ => (string.Concat((node?["content"] as JsonArray ?? []).Where(b => (string?)b?["type"] == "text").Select(b => (string?)b?["text"] ?? "")),
                          Int(node?["usage"]?["input_tokens"]) + Int(node?["usage"]?["output_tokens"])),
                };
            }
        }
    }

    static int Int(JsonNode? n) => n is JsonValue v && v.TryGetValue<int>(out var i) ? i : 0;

    static StringContent Json(JsonNode body) => new(body.ToJsonString(), Encoding.UTF8, "application/json");
}
