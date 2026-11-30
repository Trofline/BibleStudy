using System.Text.RegularExpressions;
using BibleStudy.Core.Api;

namespace BibleStudy.Tests;

/// <summary>The tool catalog drives the HTTP API, the OpenAPI description and the MCP server: it must match what the app really handles.</summary>
public class ApiToolsTests
{
    static string SrcRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "BibleStudy.slnx"))) d = d.Parent;
        return Path.Combine(d!.FullName, "src");
    }

    static HashSet<string> HandledTools()
    {
        var app = Path.Combine(SrcRoot(), "BibleStudy.App");
        var text = string.Concat(new[] { "MainWindow.Control.cs", "MainWindow.ControlMore.cs" }.Select(f => File.ReadAllText(Path.Combine(app, f))));
        return Regex.Matches(text, @"case ""([a-z_]+)""").Select(m => m.Groups[1].Value).ToHashSet();
    }

    [Fact]
    public void Every_tool_in_the_catalog_is_handled_by_the_app()
    {
        var handled = HandledTools();
        var missing = ApiTools.All.Select(t => t.Name).Where(n => !handled.Contains(n)).ToList();
        Assert.True(missing.Count == 0, "not handled: " + string.Join(", ", missing));
    }

    [Fact]
    public void Every_tool_of_the_app_is_in_the_catalog_except_test_helpers()
    {
        var internalOnly = new HashSet<string> { "scan_ui", "open_tab" };
        var missing = HandledTools().Where(n => !internalOnly.Contains(n) && ApiTools.Find(n) is null).ToList();
        Assert.True(missing.Count == 0, "missing in ApiTools: " + string.Join(", ", missing));
    }

    [Fact]
    public void Names_are_unique_and_parameters_typed()
    {
        Assert.Equal(ApiTools.All.Length, ApiTools.All.Select(t => t.Name).Distinct().Count());
        var types = new HashSet<string> { "string", "integer", "boolean", "string[]", "object[]" };
        foreach (var t in ApiTools.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(t.Description), t.Name);
            Assert.All(t.Params, p => Assert.Contains(p.Type, types));
            Assert.Equal(t.Params.Length, t.Params.Select(p => p.Name).Distinct().Count());
        }
    }

    [Fact]
    public void Schema_lists_required_arguments()
    {
        var schema = ApiTools.InputSchema(ApiTools.Find("get_passage")!);
        Assert.Equal("object", (string?)schema["type"]);
        Assert.Equal("integer", (string?)schema["properties"]!["chapter"]!["type"]);
        Assert.Contains("book", schema["required"]!.AsArray().Select(n => (string?)n));
        Assert.Equal("array", (string?)ApiTools.InputSchema(ApiTools.Find("queue_add")!)["properties"]!["references"]!["type"]);
    }

    [Fact]
    public void OpenApi_has_a_path_per_tool_and_get_only_for_reading()
    {
        var spec = ApiTools.OpenApi("http://127.0.0.1:49200", "1.0.0");
        Assert.Equal("3.1.0", (string?)spec["openapi"]);
        var paths = spec["paths"]!.AsObject();
        foreach (var t in ApiTools.All) Assert.True(paths.ContainsKey("/api/" + t.Name), t.Name);
        Assert.NotNull(paths["/api/get_passage"]!["get"]);
        Assert.Null(paths["/api/add_mark"]!["get"]);
        // operation ids must be unique for code generators
        var ids = paths.SelectMany(p => p.Value!.AsObject().Select(o => (string?)o.Value!["operationId"])).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }
}
