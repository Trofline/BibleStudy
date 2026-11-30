using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Avalonia.Threading;
using BibleStudy.Core.Api;

namespace BibleStudy.App;

/// <summary>
/// Local API of the app on 127.0.0.1 only, protected by a random token that is written to control.json (readable by the current user only,
/// because it lives in their profile). The tools are those of <see cref="ApiTools"/>:
///   POST /call {"tool","args"}          the original form (MCP server, plugins); always answers 200
///   POST /api/{tool} {args}             REST form for other programs; a tool error answers 400, an unknown tool 404
///   GET  /api/{tool}?arg=…              the same for tools that only read
///   GET  /api/tools                     the catalog with argument schemas
///   GET  /openapi.json                  OpenAPI 3.1 description (no token needed, it contains no data)
///   GET  /health                        {"app":"BibleStudy","api":1} (no token needed)
/// The token goes as header "X-Token: …" or "Authorization: Bearer …". No CORS headers: web pages cannot read the answers.
/// Tools run on the UI thread, so they see and change the same state as the user.
/// </summary>
public sealed class ControlServer : IDisposable
{
    static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    HttpListener _listener = new();
    readonly Func<string, JsonElement, Task<object?>> _handler;
    readonly string _infoPath;
    readonly string _token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public int Port { get; private set; }
    public string BaseUrl => $"http://127.0.0.1:{Port}";
    /// <summary>The secret that goes with every call (header X-Token). Plugins the user has allowed receive it, nothing else does.</summary>
    public string Token => _token;

    public ControlServer(Func<string, JsonElement, Task<object?>> handler, string infoPath)
    {
        _handler = handler;
        _infoPath = infoPath;
    }

    public bool Start()
    {
        for (var port = 49200; port < 49300 && Port == 0; port++)
        {
            try
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
                _listener.Start();
                Port = port;
            }
            catch (HttpListenerException) { _listener.Close(); /* port taken, try the next */ }
        }
        if (Port == 0) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(_infoPath)!);
        File.WriteAllText(_infoPath, JsonSerializer.Serialize(new { port = Port, token = _token, pid = Environment.ProcessId, api = BaseUrl + "/api/", openapi = BaseUrl + "/openapi.json" }));
        _ = Task.Run(LoopAsync);
        return true;
    }

    async Task LoopAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException) { break; }
            _ = Task.Run(() => HandleAsync(ctx));
        }
    }

    async Task HandleAsync(HttpListenerContext ctx)
    {
        try
        {
            var path = ctx.Request.Url?.AbsolutePath.TrimEnd('/') ?? "";
            var method = ctx.Request.HttpMethod;
            if (method == "GET" && path == "/health") { Respond(ctx, 200, JsonSerializer.Serialize(new { app = "BibleStudy", api = ApiTools.Version, version = BibleStudy.Core.AppPaths.Version })); return; }
            if (method == "GET" && path == "/openapi.json") { Respond(ctx, 200, ApiTools.OpenApi(BaseUrl, BibleStudy.Core.AppPaths.Version).ToJsonString()); return; }
            if (!Authorized(ctx.Request)) { Respond(ctx, 401, """{"error":"unauthorized: send the token from control.json as X-Token or Authorization: Bearer"}"""); return; }

            if (method == "POST" && path == "/call")
            {
                using var doc = await JsonDocument.ParseAsync(ctx.Request.InputStream);
                var tool = doc.RootElement.GetProperty("tool").GetString() ?? "";
                var args = doc.RootElement.TryGetProperty("args", out var a) ? a.Clone() : default;
                Respond(ctx, 200, await RunAsync(tool, args));
                return;
            }
            if (method == "GET" && path == "/api/tools") { Respond(ctx, 200, ApiTools.ToJson().ToJsonString()); return; }
            if (path.StartsWith("/api/", StringComparison.Ordinal))
            {
                var tool = ApiTools.Find(path["/api/".Length..]);
                if (tool is null) { Respond(ctx, 404, """{"error":"unknown tool, see GET /api/tools"}"""); return; }
                JsonElement args;
                if (method == "POST") args = await ReadBodyAsync(ctx.Request);
                else if (method == "GET" && tool.ReadOnly) args = QueryArgs(tool, ctx.Request.QueryString);
                else { Respond(ctx, 405, """{"error":"use POST (GET only for tools that only read)"}"""); return; }
                var body = await RunAsync(tool.Name, args);
                Respond(ctx, IsError(body) ? 400 : 200, body);
                return;
            }
            Respond(ctx, 404, """{"error":"not found, see /openapi.json"}""");
        }
        catch (Exception ex)
        {
            try { Respond(ctx, ex is JsonException ? 400 : 500, JsonSerializer.Serialize(new { error = ex.Message })); } catch { /* client gone */ }
        }
    }

    bool Authorized(HttpListenerRequest request)
    {
        var given = request.Headers["X-Token"];
        if (given is null && request.Headers["Authorization"] is { } auth && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) given = auth[7..].Trim();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given ?? ""), Encoding.UTF8.GetBytes(_token));
    }

    async Task<string> RunAsync(string tool, JsonElement args)
    {
        var result = await Dispatcher.UIThread.InvokeAsync(() => _handler(tool, args));
        return JsonSerializer.Serialize(result ?? new { ok = true }, Json);
    }

    static async Task<JsonElement> ReadBodyAsync(HttpListenerRequest request)
    {
        using var reader = new StreamReader(request.InputStream, Encoding.UTF8);
        var text = await reader.ReadToEndAsync();
        if (string.IsNullOrWhiteSpace(text)) return default;
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    /// <summary>Query parameters as tool arguments, typed by the catalog (?book=JHN&amp;chapter=3 gives {"book":"JHN","chapter":3}).</summary>
    internal static JsonElement QueryArgs(ApiTool tool, System.Collections.Specialized.NameValueCollection query)
    {
        var args = new System.Text.Json.Nodes.JsonObject();
        foreach (var p in tool.Params)
        {
            if (query[p.Name] is not { } value) continue;
            args[p.Name] = p.Type switch
            {
                "integer" => long.TryParse(value, out var n) ? n : throw new JsonException($"{p.Name} must be a whole number"),
                "boolean" => bool.TryParse(value, out var b) ? b : value == "1",
                _ => value,
            };
        }
        return JsonSerializer.SerializeToElement(args);
    }

    static bool IsError(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out _);
        }
        catch (JsonException) { return false; }
    }

    static void Respond(HttpListenerContext ctx, int status, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.ContentLength64 = bytes.Length;
        ctx.Response.OutputStream.Write(bytes);
        ctx.Response.Close();
    }

    public void Dispose()
    {
        try { if (_listener.IsListening) _listener.Stop(); _listener.Close(); } catch { /* shutting down */ }
        try { if (File.Exists(_infoPath) && File.ReadAllText(_infoPath).Contains($"\"pid\":{Environment.ProcessId}")) File.Delete(_infoPath); } catch { /* best effort */ }
    }
}
