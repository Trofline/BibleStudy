using BibleStudy.Core.Api;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// MCP server (stdio) that lets an MCP client (Claude Code, Gemini CLI, Codex / ChatGPT, …) read and control a running BibleStudy app.
// The tools come from the app's tool catalog (ApiTools) and forward to its local control API (see AppClient); nothing is stored here.
var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace); // stdout belongs to the protocol
var app = new AppClient();
builder.Services.AddMcpServer().WithStdioServerTransport().WithTools(ApiTools.All.Where(t => t.Ai).Select(t => new CatalogTool(t, app)));
await builder.Build().RunAsync();
