using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace BibleStudy.App;

/// <summary>
/// The AI programs that can answer in the AI window besides Claude Code: Gemini CLI (Google account) and Codex (ChatGPT account).
/// Like Claude Code they run with the user's own login, so BibleStudy needs no API key and creates no API costs.
/// Each gets only our MCP server; the answer comes back as the same events as from Claude Code.
/// </summary>
public static class AgentCli
{
    public const string Claude = "claude", Gemini = "gemini", Codex = "codex", Ollama = "ollama";
    /// <summary>Not a program: the user's own API key answers (see MainWindow.AiApi).</summary>
    public const string Api = "api";

    /// <summary>The name shown to the user.</summary>
    public static string DisplayName(string engine) => engine switch
    {
        Gemini => "Gemini",
        Codex => "ChatGPT (Codex)",
        Ollama => "Ollama",
        _ => "Claude",
    };

    /// <summary>Finds a command line program on PATH and in the usual install folders (npm, Homebrew, ~/.local/bin).</summary>
    public static string? Find(string name)
    {
        var names = OperatingSystem.IsWindows() ? new[] { name + ".exe", name + ".cmd" } : [name];
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(d => d.Trim('"')).ToList();
        if (OperatingSystem.IsWindows()) dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm"));
        else dirs.AddRange([Path.Combine(home, ".local", "bin"), Path.Combine(home, ".npm-global", "bin"), "/usr/local/bin", "/opt/homebrew/bin"]);
        foreach (var dir in dirs)
            foreach (var n in names)
            {
                try { var p = Path.Combine(dir, n); if (File.Exists(p)) return p; } catch (ArgumentException) { /* odd PATH entry */ }
            }
        return null;
    }

    public static string? FindExecutable(string engine) => engine switch
    {
        Gemini => Find("gemini"),
        Codex => Find("codex"),
        _ => ClaudeCli.FindExecutable(),
    };

    /// <summary>The command that registers our MCP server in the program, for people who use it outside BibleStudy.</summary>
    public static string McpAddCommand(string engine, string mcpExe) => engine switch
    {
        Gemini => $"gemini mcp add --scope user --trust biblestudy \"{mcpExe}\"",
        Codex => $"codex mcp add biblestudy -- \"{mcpExe}\"",
        _ => $"claude mcp add --scope user biblestudy -- \"{mcpExe}\"",
    };

    // ---- Gemini CLI -------------------------------------------------------------------------------------------------------

    /// <summary>Built-in tools of Gemini CLI that are switched off: it should only use the Bible tools, not the computer.</summary>
    static readonly string[] GeminiBuiltIns =
    [
        "run_shell_command", "write_file", "replace", "read_file", "read_many_files", "glob", "grep_search", "list_directory",
        "web_fetch", "google_web_search", "save_memory", "write_todos",
    ];

    /// <summary>Asks Gemini CLI (headless, stream-json). The conversation folder holds the settings with our MCP server; sessions continue with --resume.</summary>
    public static Task RunGeminiAsync(string exe, string workDir, string prompt, string? sessionId, string systemPrompt, string mcpExe,
        string? model, Action<ClaudeEvent> onEvent, CancellationToken ct)
    {
        var settingsDir = Path.Combine(workDir, ".gemini");
        Directory.CreateDirectory(settingsDir);
        File.WriteAllText(Path.Combine(settingsDir, "settings.json"), JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["mcpServers"] = new { biblestudy = new { command = mcpExe, args = Array.Empty<string>(), trust = true } },
            ["tools"] = new { exclude = GeminiBuiltIns },
        }));
        var args = new List<string> { "--output-format", "stream-json", "--skip-trust", "--allowed-mcp-server-names", "biblestudy" };
        if (!string.IsNullOrWhiteSpace(sessionId)) args.AddRange(["--resume", sessionId]);
        if (!string.IsNullOrWhiteSpace(model)) args.AddRange(["--model", model]);
        // the instruction goes with the first question; a resumed session already has it
        var input = string.IsNullOrWhiteSpace(sessionId) ? WithInstruction(systemPrompt, prompt) : prompt;
        string? session = sessionId, lastError = null;
        var sawResult = false;
        return RunAsync(exe, workDir, args, input, new() { ["GEMINI_CLI_TRUST_WORKSPACE"] = "true", ["NO_COLOR"] = "1" }, line =>
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            switch (Str(root, "type"))
            {
                case "init": session = Str(root, "session_id") ?? session; break;
                case "message" when Str(root, "role") == "assistant": onEvent(new ClaudeTextDelta(Str(root, "content") ?? "")); break;
                case "tool_use": onEvent(new ClaudeToolUse(ToolName(Str(root, "tool_name")))); break;
                case "error": lastError = Str(root, "message") ?? lastError; break;
                case "result":
                    sawResult = true;
                    var failed = Str(root, "status") == "error";
                    onEvent(new ClaudeResult(failed ? lastError ?? L("Gemini meldet einen Fehler.") : "", session, failed));
                    break;
            }
        }, err => sawResult ? null : new ClaudeResult(err.Length > 0 ? err : lastError ?? L("Gemini wurde ohne Antwort beendet."), session, true), onEvent, ct);
    }

    // ---- Codex (ChatGPT) --------------------------------------------------------------------------------------------------

    /// <summary>Asks Codex (codex exec --json) with the user's ChatGPT login. Read-only sandbox, only our MCP server added; sessions continue with exec resume.</summary>
    public static Task RunCodexAsync(string exe, string workDir, string prompt, string? sessionId, string systemPrompt, string mcpExe,
        string? model, Action<ClaudeEvent> onEvent, CancellationToken ct, IReadOnlyList<BibleStudy.Core.Ai.AiImage>? images = null)
    {
        Directory.CreateDirectory(workDir);
        var args = new List<string>
        {
            "exec", "--json", "--skip-git-repo-check", "--sandbox", "read-only", "--cd", workDir,
            // TOML literal strings ('…'): no escaping of backslashes in Windows paths
            "-c", $"mcp_servers.biblestudy.command='{mcpExe}'",
            "-c", "mcp_servers.biblestudy.default_tools_approval_mode='approve'",
        };
        if (!string.IsNullOrWhiteSpace(model)) args.AddRange(["--model", model]);
        if (!string.IsNullOrWhiteSpace(sessionId)) args.AddRange(["resume", sessionId]);
        // pictures come as files, named from its working folder; "=" because the option would otherwise swallow what follows
        foreach (var old in Directory.GetFiles(workDir, "picture*")) File.Delete(old);
        for (var i = 0; i < (images?.Count ?? 0); i++)
        {
            var file = $"picture{i + 1}." + images![i].Mime.Split('/')[^1];
            File.WriteAllBytes(Path.Combine(workDir, file), images[i].Data);
            args.Add("--image=" + file);
        }
        args.Add("-");   // the question comes on stdin
        var input = string.IsNullOrWhiteSpace(sessionId) ? WithInstruction(systemPrompt, prompt) : prompt;
        string? session = sessionId, lastError = null;
        var sawResult = false;
        return RunAsync(exe, workDir, args, input, [], line =>
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            switch (Str(root, "type"))
            {
                case "thread.started": session = Str(root, "thread_id") ?? session; break;
                case "item.started" when root.TryGetProperty("item", out var item) && Str(item, "type") == "mcp_tool_call":
                    onEvent(new ClaudeToolUse(ToolName(Str(item, "tool")))); break;
                case "item.completed" when root.TryGetProperty("item", out var item) && Str(item, "type") == "agent_message":
                    // Codex sends a whole message at once; the next text after a tool call starts a new block
                    onEvent(new ClaudeTextDelta(Str(item, "text") ?? ""));
                    onEvent(new ClaudeBlockEnd());
                    break;
                case "error": lastError = Str(root, "message") ?? lastError; break;
                case "turn.failed":
                    sawResult = true;
                    onEvent(new ClaudeResult(root.TryGetProperty("error", out var e) ? Str(e, "message") ?? lastError ?? "" : lastError ?? "", session, true));
                    break;
                case "turn.completed": sawResult = true; onEvent(new ClaudeResult("", session, false)); break;
            }
        }, err => sawResult ? null : new ClaudeResult(err.Length > 0 ? err : lastError ?? L("ChatGPT (Codex) wurde ohne Antwort beendet."), session, true), onEvent, ct);
    }

    // ---- shared -----------------------------------------------------------------------------------------------------------

    static string WithInstruction(string systemPrompt, string prompt) =>
        "<instructions>\n" + systemPrompt + "\n</instructions>\n\n" + prompt;

    /// <summary>"mcp_biblestudy_get_passage" (Gemini) and "get_passage" (Codex) both become "get_passage".</summary>
    static string ToolName(string? name) => (name ?? "").Replace("mcp_biblestudy_", "").Replace("mcp__biblestudy__", "");

    static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>Starts the program, writes the question to stdin and hands every JSON line to <paramref name="onLine"/>.</summary>
    static async Task RunAsync(string exe, string workDir, IEnumerable<string> args, string input, Dictionary<string, string> env,
        Action<string> onLine, Func<string, ClaudeResult?> onEnd, Action<ClaudeEvent> onEvent, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = workDir, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        foreach (var (k, v) in env) psi.Environment[k] = v;

        using var process = Process.Start(psi) ?? throw new InvalidOperationException(L("{0} konnte nicht gestartet werden.", Path.GetFileNameWithoutExtension(exe)));
        using var kill = ct.Register(() => { try { process.Kill(entireProcessTree: true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { /* it has just ended by itself, or a part of it may not be stopped */ } });
        var stderr = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(input);
        process.StandardInput.Close();

        string? line;
        while ((line = await process.StandardOutput.ReadLineAsync(ct)) is not null)
        {
            if (!line.StartsWith('{')) continue;   // progress text and warnings are not events
            try { onLine(line); }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException) { /* a line we do not understand */ }
        }
        await process.WaitForExitAsync(ct);
        // only the end of the error output: the programs print long warnings first
        var err = (await stderr).Trim();
        if (err.Length > 600) err = "…" + err[^600..];
        if (onEnd(err) is { } final) onEvent(final);
    }
}
