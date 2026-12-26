using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Threading;
using BibleStudy.Core.Ai;

namespace BibleStudy.App;

/// <summary>
/// The AI window with the user's own API key (Claude, Gemini or ChatGPT): on a phone beside the AI built into it (MainWindow.DeviceAi.cs), on a computer a choice beside the AI
/// programs (Claude Code stays the default there). The Bible tools run inside the app, exactly the ones the MCP server offers.
/// </summary>
public partial class MainWindow
{
    AiApiClient? _aiApi;

    /// <summary>The providers in the order of the entries in AiApiProviderBox.</summary>
    static readonly string[] ApiProviderOrder = [AiApi.Anthropic, AiApi.Gemini, AiApi.OpenAi];

    string ApiProvider => Array.IndexOf(ApiProviderOrder, _settings.AiApiProvider) >= 0 ? _settings.AiApiProvider : AiApi.Anthropic;

    void InitAiApi()
    {
        AiApiProviderBox.SelectedIndex = Array.IndexOf(ApiProviderOrder, ApiProvider);
        AiApiProviderBox.SelectionChanged += (_, _) =>
        {
            _settings.AiApiProvider = ApiProviderOrder[Math.Clamp(AiApiProviderBox.SelectedIndex, 0, ApiProviderOrder.Length - 1)];
            // a model name belongs to one provider: a Claude model does not exist at Google
            _settings.AiApiModel = ""; AiApiModelBox.Text = "";
            SaveSettings();
            ShowApiKeyState();
            if (AppPlatform.IsMobile) RefreshEmptyChats();   // a key for one provider and none for the other: another AI may answer now
        };
        AiApiModelBox.Text = _settings.AiApiModel;
        TreeSafe.OnLeave(AiApiModelBox, () => { _settings.AiApiModel = AiApiModelBox.Text?.Trim() ?? ""; SaveSettings(); });
        AiApiKeySaveBtn.Click += async (_, _) => await SaveApiKeyAsync();
        AiApiKeyRemoveBtn.Click += (_, _) =>
        {
            ApiKeyStore.Remove(ApiProvider);
            ShowApiKeyState();
            ShowDeviceAi();
            RefreshEmptyChats();
        };
        AiApiKeyPageBtn.Click += (_, _) => OpenUrl(AiApi.KeyPage(ApiProvider));
        // after the handler in InitOllama has stored the new engine
        AiEngineBox.SelectionChanged += (_, _) => Dispatcher.UIThread.Post(() => { ShowApiKeyState(); RefreshEmptyChats(); });

        if (AppPlatform.IsMobile)
        {
            // a phone has no AI programs, no Ollama and no MCP server: the card shows the phone's own AI, the own key and the instruction for the AI
            if (AiApiPanel.Parent is StackPanel card)
            {
                var from = card.Children.IndexOf(AiContextBox) - 1;
                var to = card.Children.IndexOf(AiContextResetBtn.Parent as Control ?? AiContextResetBtn);
                for (var i = 1; i < card.Children.Count; i++)
                    card.Children[i].IsVisible = card.Children[i] == AiApiPanel || (i >= from && i <= to);
                if (card.Children[0] is TextBlock eyebrow) eyebrow.Text = L("KI").ToUpperInvariant();   // there is no MCP on a phone
                // who answers comes first
                card.Children.Remove(AiApiPanel);
                card.Children.Insert(1, AiApiPanel);
                card.Children.Remove(AiDevicePanel);
                card.Children.Insert(1, AiDevicePanel);
                AiDevicePanel.IsVisible = true;
            }
        }
        ShowApiKeyState();
        InitDeviceAi();
    }

    /// <summary>The line under the key field: whether a key is stored (only its last four characters), and which model answers.</summary>
    void ShowApiKeyState()
    {
        var provider = ApiProvider;
        var key = ApiKeyStore.Get(provider);
        var name = AiApi.DisplayName(provider);
        AiApiKeyRemoveBtn.IsEnabled = key is not null;
        AiApiKeyBox.PlaceholderText = key is null ? L("API-Schlüssel für {0} einfügen", name) : L("Neuen Schlüssel einfügen, um ihn zu ersetzen");
        AiApiModelBox.PlaceholderText = L("Modell (leer = {0})", AiApi.DefaultModel(provider));
        AiApiInfo.Text = key is null
            ? L("Noch kein Schlüssel für {0} gespeichert.", name)
            : L("Schlüssel für {0} gespeichert ({1}).", name, AiApi.Masked(key)) + (AppPlatform.IsMobile || _settings.AiEngine == AgentCli.Api ? ""
                : " " + L("Am PC antwortet weiter das gewählte KI-Programm; der Schlüssel springt ein, wenn es fehlt. Wähle oben „Eigener API-Schlüssel“, um immer ihn zu nutzen."));
    }

    async Task SaveApiKeyAsync()
    {
        var key = AiApiKeyBox.Text?.Trim() ?? "";
        if (key.Length == 0) { AiApiInfo.Text = L("Füge zuerst den Schlüssel ein."); return; }
        var provider = ApiProvider;
        AiApiKeySaveBtn.IsEnabled = false;
        AiApiInfo.Text = L("Prüfe den Schlüssel bei {0} …", AiApi.DisplayName(provider));
        try
        {
            _aiApi ??= new AiApiClient(_http);
            if (await _aiApi.CheckKeyAsync(provider, key) is { } problem) { AiApiInfo.Text = problem; return; }
            ApiKeyStore.Set(provider, key);
            AiApiKeyBox.Text = "";   // the key does not stay in the field (nor in the clipboard history of the field)
            ShowApiKeyState();
            AiApiInfo.Text = L("Der Schlüssel funktioniert und ist sicher auf diesem Gerät gespeichert.") + " " + AiApiInfo.Text;
            ShowDeviceAi();
            RefreshEmptyChats();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            AiApiInfo.Text = L("Der Schlüssel konnte nicht gespeichert werden: ") + NetError.Describe(ex);
        }
        finally { AiApiKeySaveBtn.IsEnabled = true; }
    }

    /// <summary>
    /// Whether the next question goes to the API: always on a phone; on a computer when chosen, or when the chosen AI program is missing
    /// and a key is stored (the program stays preferred).
    /// </summary>
    bool UsesApi()
    {
        if (AppPlatform.IsMobile || _settings.AiEngine == AgentCli.Api) return true;
        if (_settings.AiEngine == AgentCli.Ollama) return false;
        var engine = _settings.AiEngine is AgentCli.Gemini or AgentCli.Codex ? _settings.AiEngine : AgentCli.Claude;
        return AgentCli.FindExecutable(engine) is null && ApiKeyStore.Has(ApiProvider);
    }

    /// <summary>Empty conversations show the welcome again (it names who answers and, without a key, how to get one).</summary>
    void RefreshEmptyChats()
    {
        foreach (var chat in _chats.Where(c => c.HasHint))
        {
            chat.Messages.Children.Clear();
            ShowAiHint(chat);
        }
    }

    async Task AiSendApiAsync(AiChat chat, string text)
    {
        if (AppPlatform.IsMobile)
        {
            if (!UsesDeviceAi()) await CheckDeviceAiAsync();   // it may have become ready meanwhile
            if (chat.Busy) return;   // a second tap while the phone was asked
            if (UsesDeviceAi()) { await AiSendDeviceAsync(chat, text); return; }
        }
        var provider = ApiProvider;
        var key = ApiKeyStore.Get(provider);
        if (key is null)
        {
            SetChatStatus(chat, L("Für die KI brauchst du einen eigenen API-Schlüssel (Einstellungen → KI)."));
            RefreshEmptyChats();
            ShowSetting(AiApiPanel);
            return;
        }
        _aiApi ??= new AiApiClient(_http);
        if (chat.HasHint) { chat.Messages.Children.Clear(); chat.HasHint = false; }
        if (chat.Messages.Children.Count == 0) chat.Title = text.Length > 22 ? text[..22] + "…" : text;
        AiInput.Text = ""; chat.Draft = "";
        var ask = AddQuestion(chat, text);
        AddAnswerHead(chat, AiApi.DisplayName(provider), _settings.AiApiModel);
        chat.Busy = true; chat.Streamed = false; chat.Current = null;
        chat.Typing = TypingDots.Make(); chat.Messages.Children.Add(chat.Typing);
        SetChatStatus(chat, "");
        // a conversation that was started with another provider (or an AI program) starts over (its history belongs there)
        if (chat.Api?.Provider != provider) chat.Api = new AiApiConversation(provider);
        UpdateSendButton();
        RebuildChatBar();
        chat.Cts = new CancellationTokenSource();
        try
        {
            void OnEvent(AiApiEvent ev) => Dispatcher.UIThread.Post(() =>
            {
                switch (ev)
                {
                    case AiApiText t: OnClaudeEvent(chat, new ClaudeTextDelta(t.Text)); break;
                    case AiApiTool t: OnClaudeEvent(chat, new ClaudeToolUse(t.Name)); break;
                    case AiApiBlockEnd: OnClaudeEvent(chat, new ClaudeBlockEnd()); break;
                }
            });
            await _aiApi.AskAsync(chat.Api, key, _settings.AiApiModel, AiSystemPrompt(), ask.Prompt, RunAiToolAsync, OnEvent, chat.Cts.Token, ask.Images);
            SetChatStatus(chat, "");
        }
        catch (OperationCanceledException) { SetChatStatus(chat, L("Abgebrochen.")); }
        catch (AiApiException ex) { SetChatStatus(chat, ex.Message); }
        catch (Exception ex) { SetChatStatus(chat, L("Fehler: ") + NetError.Describe(ex)); }
        finally
        {
            chat.Busy = false; StopTyping(chat); FinishAnswer(chat);
            if (chat == _chat) UpdateSendButton();
            RebuildChatBar();
        }
    }

    static readonly JsonSerializerOptions ToolJson = new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    /// <summary>A tool the AI calls: it runs on the UI thread like a call through the MCP server, and its answer goes back as JSON.</summary>
    async Task<string> RunAiToolAsync(string tool, JsonElement args)
    {
        var result = await Dispatcher.UIThread.InvokeAsync(() => RunToolAsync(tool, args));
        return JsonSerializer.Serialize(result ?? new { ok = true }, ToolJson);
    }
}
