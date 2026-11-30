using System.Text.Json;
using BibleStudy.Core.Api;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

/// <summary>One tool of the app's catalog as an MCP tool: the arguments go unchanged to the app, its JSON answer comes back as text.</summary>
public sealed class CatalogTool(ApiTool tool, AppClient app) : McpServerTool
{
    readonly Tool _protocol = new()
    {
        Name = tool.Name,
        Description = tool.Description,
        InputSchema = JsonSerializer.SerializeToElement(ApiTools.InputSchema(tool)),
        // read-only tools may run without asking (Codex and Gemini ask before tools that change something unless the server is trusted)
        Annotations = new ToolAnnotations { ReadOnlyHint = tool.ReadOnly, DestructiveHint = tool.Name.StartsWith("delete_") || tool.Name.EndsWith("_delete"), OpenWorldHint = false },
    };

    public override Tool ProtocolTool => _protocol;

    public override IReadOnlyList<object> Metadata => [];

    public override async ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken = default)
    {
        var args = request.Params?.Arguments is { } a ? a.ToDictionary(p => p.Key, p => p.Value) : new Dictionary<string, JsonElement>();
        var json = await app.CallAsync(tool.Name, args);
        // an error stays a normal answer ({"error": "…"}): some clients (Gemini CLI) hide the text of results marked as errors,
        // and the model needs it to correct itself ("Unknown book, use list_books")
        return new CallToolResult { Content = [new TextContentBlock { Text = json }] };
    }
}
