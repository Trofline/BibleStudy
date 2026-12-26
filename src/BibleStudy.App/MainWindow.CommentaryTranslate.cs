using System.Diagnostics;
using System.Text;
using System.Text.Json;
using BibleStudy.Core;
using BibleStudy.Core.Ai;

namespace BibleStudy.App;

/// <summary>
/// Commentary notes in the reader's language (setting "Kommentare übersetzen"): with Ollama (local, free) or with the AI (Claude Code or the
/// user's own API key). Made to cost little: a note is translated only when it comes into view, each text once for good (cache by text and
/// language), not when it is already in the reader's language, with a short prompt and the small model of the provider.
/// </summary>
public partial class MainWindow
{
    static readonly string[] CommentaryTranslateModes = ["", "ollama", "ai"];

    CommentaryTranslationCache? _ctCache;
    CommentaryTranslationCache CtCache => _ctCache ??= new CommentaryTranslationCache(Path.Combine(_root, "cache", "commentary-translations.db"));
    /// <summary>What is being translated right now, by language and text: a note shown twice (reading text and verse overview) costs once.</summary>
    readonly Dictionary<string, Task<string?>> _ctRunning = [];
    /// <summary>Texts that failed in this session are not sent again at every scroll (after a restart they are tried again).</summary>
    readonly HashSet<string> _ctFailed = [];

    bool CommentaryTranslateOn => _settings.CommentaryTranslate is "ollama" or "ai";

    /// <summary>Whether this note needs a translation at all: the setting is on and the text is not already in the reader's language.</summary>
    bool NeedsCommentaryTranslation(string text)
    {
        if (!CommentaryTranslateOn || text.Trim().Length == 0) return false;
        var lang = TextLanguage.Guess(text);
        return lang is not null ? lang != Loc.Code : Loc.Code != "en";   // can't tell: most commentaries read in are English
    }

    /// <summary>The cached translation, without asking anyone.</summary>
    string? CachedCommentaryTranslation(string text)
    {
        try { return CtCache.Get(Loc.Code, text); } catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { return null; }
    }

    /// <summary>The translation of a note into the program language: from the cache, or asked once. Null when it could not be had (the original stays).</summary>
    Task<string?> TranslateCommentaryAsync(string text)
    {
        var lang = Loc.Code;
        var key = lang + ":" + CommentaryTranslationCache.Hash(text);
        if (_ctFailed.Contains(key)) return Task.FromResult<string?>(null);
        if (_ctRunning.TryGetValue(key, out var running)) return running;
        if (CachedCommentaryTranslation(text) is { } hit) return Task.FromResult<string?>(hit);
        var task = Run();
        _ctRunning[key] = task;
        return task;

        async Task<string?> Run()
        {
            try
            {
                var (translation, tokens, engine) = await AskTranslationAsync(text.Trim(), lang);
                if (string.IsNullOrWhiteSpace(translation)) { _ctFailed.Add(key); return null; }
                translation = translation.Trim();
                try { await Task.Run(() => CtCache.Put(lang, text, translation, engine, tokens)); } catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { }
                ShowCommentaryTranslateStats();
                return translation;
            }
            catch (Exception ex)   // also the end of the waiting time: the caption would say "wird übersetzt …" for ever
            {
                _ctFailed.Add(key);
                StatusText.Text = L("Kommentar nicht übersetzt: ") + (ex is AiApiException ? ex.Message : NetError.Describe(ex));
                return null;
            }
            finally { _ctRunning.Remove(key); }
        }
    }

    /// <summary>One request with the engine the user chose. Returns the text, the tokens it took (estimated where the engine does not say) and the engine.</summary>
    async Task<(string Text, int Tokens, string Engine)> AskTranslationAsync(string text, string lang)
    {
        var system = CommentaryPrompt.System(lang);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(180));
        if (_settings.CommentaryTranslate == "ollama")
        {
            _ollama ??= new OllamaClient(_http);
            var answer = await _ollama.ChatAsync(TranslateModel, [new OllamaMessage("system", system), new OllamaMessage("user", text)], _ => { }, timeout.Token);
            return (answer, 0, "ollama");   // local: nothing to count
        }
        if (UsesDeviceAi()) return (await TranslateOnDeviceAsync(system, text), 0, "device");   // on the phone itself: nothing to count
        // the AI: on a phone (and when chosen or without Claude Code) the user's API key, otherwise Claude Code with the small model
        if (UsesApi() || ClaudeCli.FindExecutable() is null)
        {
            var provider = ApiProvider;
            var key = ApiKeyStore.Get(provider) ?? throw new AiApiException(L("Zum Übersetzen mit der KI brauchst du Claude Code oder einen eigenen API-Schlüssel (Einstellungen → KI)."));
            var (t, tokens) = await AiApiOneShot.AskAsync(_http, provider, key, CommentaryPrompt.Model(provider), system, text, timeout.Token);
            return (t, tokens, provider);
        }
        var (cli, cliTokens) = await AskClaudeCliAsync(ClaudeCli.FindExecutable()!, system, text, timeout.Token);
        return (cli, cliTokens, "claude-code");
    }

    /// <summary>Claude Code without the user's plugins, skills and tools (those would cost about 100,000 tokens a call), with Haiku.</summary>
    static async Task<(string Text, int Tokens)> AskClaudeCliAsync(string exe, string system, string text, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetTempPath(), RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true, StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in new[] { "-p", "--output-format", "json", "--tools", "", "--disable-slash-commands", "--strict-mcp-config", "--mcp-config", "{\"mcpServers\":{}}",
                                  "--system-prompt", system, "--setting-sources", "", "--no-session-persistence", "--model", "haiku" }) psi.ArgumentList.Add(a);
        using var process = Process.Start(psi) ?? throw new IOException("Claude Code did not start.");
        using var kill = ct.Register(() => { try { process.Kill(entireProcessTree: true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { } });
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();   // read and dropped: a full pipe would stop the program
        await process.StandardInput.WriteAsync(text);
        process.StandardInput.Close();
        var output = await process.StandardOutput.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        using var doc = JsonDocument.Parse(output);
        var root = doc.RootElement;
        var result = root.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() ?? "" : "";
        if (root.TryGetProperty("is_error", out var err) && err.ValueKind == JsonValueKind.True) throw new AiApiException(result.Length > 0 ? result : "Claude Code");
        var tokens = 0;
        if (root.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Object)
            foreach (var name in new[] { "input_tokens", "output_tokens", "cache_creation_input_tokens", "cache_read_input_tokens" })
                if (u.TryGetProperty(name, out var v) && v.TryGetInt32(out var n)) tokens += n;
        return (result, tokens);
    }

    /// <summary>The line under the setting: how much was translated so far, so that the cost can be seen and not only guessed.</summary>
    void ShowCommentaryTranslateStats()
    {
        if (CommentaryTranslateInfo is null) return;
        if (!CommentaryTranslateOn) { CommentaryTranslateInfo.Text = L("Kommentare bleiben in ihrer Sprache."); return; }
        var how = _settings.CommentaryTranslate == "ollama"
            ? L("Ollama übersetzt auf diesem Computer, kostenlos und ohne Internet (Modell „{0}“).", TranslateModel)
            : L("Nur Anmerkungen, die du wirklich siehst, werden übersetzt, jede nur einmal; das Ergebnis bleibt gespeichert.");
        try
        {
            var (notes, tokens) = CtCache.Stats(Loc.Code);
            CommentaryTranslateInfo.Text = notes == 0 ? how
                : how + " " + (tokens > 0 ? L("Bisher {0} Anmerkungen übersetzt, zusammen {1:N0} Tokens.", notes, tokens) : L("Bisher {0} Anmerkungen übersetzt.", notes));
        }
        catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { CommentaryTranslateInfo.Text = how; }
    }
}
