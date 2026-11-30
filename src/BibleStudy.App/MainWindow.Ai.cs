using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>Chat panel that talks to the user's local Claude Code (no API key) with the Bible tools of this app.</summary>
public partial class MainWindow
{
    /// <summary>One conversation. Several can be open and even answer at the same time; the panel shows the active one.</summary>
    sealed class AiChat
    {
        public string Title = "";
        public string? Session;
        /// <summary>The program the session belongs to: a Claude session cannot be continued by Gemini.</summary>
        public string Engine = "";
        public CancellationTokenSource? Cts;
        public bool Busy, Streamed, HasHint;
        public AiAnswer? Current;
        /// <summary>The three rising dots while the answer has not begun yet.</summary>
        public Control? Typing;
        public string Status = "";
        public string Draft = "";
        public readonly StackPanel Messages = new() { Spacing = 10, Margin = new(0, 0, 8, 0) };
        public readonly List<BibleStudy.Core.OllamaMessage> History = [];
    }

    readonly List<AiChat> _chats = [];
    AiChat _chat = new();
    int _chatCounter;

    static string McpExe => Path.Combine(AppContext.BaseDirectory, "mcp", OperatingSystem.IsWindows() ? "BibleStudy.Mcp.exe" : "BibleStudy.Mcp");

    string AiSystemPrompt() =>
        L("Du bist der Assistent in der Bibelstudien-Software BibleStudy. Du hast Werkzeuge (mcp__biblestudy__*), um Bibeltexte zu lesen und zu durchsuchen, ") +
        L("Querverweise und Strong-Nummern nachzuschlagen und die App zu steuern (anzeigen, markieren, Notizen, Warteschlange, To-dos). ") +
        L("Nutze die Werkzeuge, statt Verse aus dem Gedächtnis zu zitieren, und zitiere nur, was die Werkzeuge liefern. Prüfe Aussagen am Text. ") +
        L("Wenn der Nutzer sich auf \"diesen Vers\" oder \"hier\" bezieht, frage get_app_state ab. ") +
        L("Für Zahlen und Aufbau hast du Wortstatistik, Satzdiagramm, Perikopen-Analyse und den Lese-Verlauf; mit show_tab, open_workspace und show_word_chart zeigst du dem Nutzer die passende Ansicht in der App. ") +
        L("Wenn du in der App etwas änderst (markieren, Notiz, Warteschlange), sage kurz, was du getan hast. Antworte auf Deutsch, klar und knapp. ") +
        L("Hintergrund des Nutzers: ") + _settings.AiContext;

    void InitAi()
    {
        AiSendBtn.Click += async (_, _) => await AiSendOrStopAsync();
        // Tunnel: the multi-line TextBox would otherwise consume Enter as a line break before we see it.
        AiInput.AddHandler(KeyDownEvent, async (object? _, KeyEventArgs e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
            e.Handled = true;
            await AiSendOrStopAsync();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AiNewBtn.Click += (_, _) => NewChat();
        InitAiSave();

        AiContextBox.Text = _settings.AiContext;
        AiContextBox.LostFocus += (_, _) => { _settings.AiContext = AiContextBox.Text ?? ""; SaveSettings(); };
        AiContextResetBtn.Click += (_, _) => { AiContextBox.Text = _settings.AiContext = BibleStudy.Core.Storage.AppSettings.DefaultAiContext; SaveSettings(); };
        AiContextNeutralBtn.Click += (_, _) => { AiContextBox.Text = _settings.AiContext = BibleStudy.Core.Storage.AppSettings.NeutralAiContext; SaveSettings(); };
        AiModelBox.Text = _settings.AiModel;
        AiModelBox.LostFocus += (_, _) => { _settings.AiModel = AiModelBox.Text?.Trim() ?? ""; SaveSettings(); };

        ShowAiPrograms();
        McpCommandBox.Text = string.Join("\n", new[] { AgentCli.Claude, AgentCli.Gemini, AgentCli.Codex }.Select(e => AgentCli.McpAddCommand(e, McpExe)));
        McpCopyBtn.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard) await clipboard.SetTextAsync(McpCommandBox.Text);
        };
        InitApiInfo();
        NewChat();
    }

    /// <summary>Which of the AI programs are installed (they answer with the user's own login; nothing is installed by BibleStudy).</summary>
    void ShowAiPrograms()
    {
        string Line(string engine, string missing) => AgentCli.FindExecutable(engine) is { } p ? L("{0} gefunden: {1}", AgentCli.DisplayName(engine), p) : missing;
        AiCliInfo.Text = string.Join("\n",
            Line(AgentCli.Claude, L("Claude Code wurde nicht gefunden. Installiere es (claude.com/claude-code) und melde dich einmal an.")),
            Line(AgentCli.Gemini, L("Gemini CLI wurde nicht gefunden. Installiere es (npm install -g @google/gemini-cli), starte einmal „gemini“ und melde dich mit deinem Google-Konto an.")),
            Line(AgentCli.Codex, L("Codex (für ChatGPT) wurde nicht gefunden. Installiere es (npm install -g @openai/codex), starte einmal „codex“ und melde dich mit deinem ChatGPT-Konto an.")));
    }

    void NewChat()
    {
        var chat = new AiChat { Title = L("Gespräch {0}", ++_chatCounter) };
        _chats.Add(chat);
        ShowAiHint(chat);
        SwitchChat(chat);
    }

    void SwitchChat(AiChat chat)
    {
        _chat.Draft = AiInput.Text ?? "";
        _chat = chat;
        AiScroll.Content = chat.Messages;
        AiInput.Text = chat.Draft;
        AiStatus.Text = chat.Status;
        AiSendBtn.Content = chat.Busy ? L("Stopp") : L("Senden");
        RebuildChatBar();
        AiScroll.ScrollToEnd();
    }

    void CloseChat(AiChat chat)
    {
        chat.Cts?.Cancel();
        _chats.Remove(chat);
        // closing the last conversation leaves a fresh empty one; numbering starts over, otherwise every ✕ on it counted one up
        if (_chats.Count == 0) { _chatCounter = 0; NewChat(); return; }
        if (chat == _chat) SwitchChat(_chats[^1]); else RebuildChatBar();
    }

    void RebuildChatBar()
    {
        AiChatBar.Children.Clear();
        foreach (var chat in _chats)
        {
            var c = chat;
            var title = new Button { Classes = { "seg" }, Content = (c.Busy ? "● " : "") + c.Title, Padding = new(10, 4), FontSize = 12 };
            title.Classes.Set("active", c == _chat);
            title.Click += (_, _) => SwitchChat(c);
            var close = new Button { Content = "✕", Classes = { "tool" }, Width = 22, Height = 22, FontSize = 10 };
            ToolTip.SetTip(close, L("Gespräch schließen"));
            close.Click += (_, _) => CloseChat(c);
            AiChatBar.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 6, 4), Children = { title, close } });
        }
    }

    void ShowAiHint(AiChat chat)
    {
        chat.HasHint = true;
        // the examples are one text ("Beispiele:" and one line per example); each example becomes a card that asks it at once
        var lines = L("Beispiele:\n• Was sagt Johannes 1:1 im Grundtext, und wie wird λόγος sonst übersetzt?\n• Markiere in Johannes 3:16 das Wort „Liebe“ gelb und lege einen Ordner „Heil“ an.\n• Suche alle Verse zum Thema Sabbat und setze sie in die Warteschlange.")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var head = new TextBlock { Text = lines[0].TrimEnd(':').ToUpperInvariant(), Classes = { "eyebrow" }, Margin = new(0, 4, 0, 2) };
        chat.Messages.Children.Add(head);
        foreach (var example in lines.Skip(1).Select(l => l.TrimStart('•', ' ')))
        {
            var card = new Button
            {
                Classes = { "aiexample" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = new TextBlock { Text = example, TextWrapping = TextWrapping.Wrap, FontSize = 13 },
            };
            ToolTip.SetTip(card, L("Senden"));
            card.Click += async (_, _) => { if (_chat.Busy) return; AiInput.Text = example; await AiSendOrStopAsync(); };
            chat.Messages.Children.Add(card);
        }
    }

    /// <summary>The answer that was streaming is complete: show it formatted, and the next text starts a new block.</summary>
    void FinishAnswer(AiChat chat)
    {
        chat.Current?.Render();
        chat.Current = null;
    }

    AiAnswer AddAssistantText(AiChat chat)
    {
        var tb = new AiAnswer { TextWrapping = TextWrapping.Wrap, LineHeight = 21 };
        tb.ContextMenu = ChatMenu(chat, tb);
        chat.Messages.Children.Add(tb);
        return tb;
    }

    void AddUserMessage(AiChat chat, string text)
    {
        var userText = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        userText.ContextMenu = ChatMenu(chat, userText);
        var bubble = new Border
        {
            Padding = new(12, 8), CornerRadius = new(12), Margin = new(28, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Right,
            Child = userText,
        };
        bubble.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccentSoft"));
        bubble.CornerRadius = new(16, 16, 6, 16);   // a speech bubble: the corner towards the writer stays small
        chat.Messages.Children.Add(bubble);
        Motion.Enter(bubble, 12, 6, 0, 0.94);
    }

    void AddToolNote(AiChat chat, string tool)
    {
        var text = new TextBlock { Text = "⚙  " + tool.Replace("mcp__biblestudy__", "").Replace('_', ' '), FontSize = 11.5 };
        text.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        var chip = new Border { Child = text, Padding = new(8, 2), CornerRadius = new(10), HorizontalAlignment = HorizontalAlignment.Left, BorderThickness = new(1) };
        chip.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        chat.Messages.Children.Add(chip);
    }

    async Task AiSendOrStopAsync()
    {
        var chat = _chat;
        if (chat.Busy) { chat.Cts?.Cancel(); return; }
        var text = AiInput.Text?.Trim();
        if (AppPlatform.IsMobile && !string.IsNullOrEmpty(text)) { AiStatus.Text = L("Die KI-Programme (Claude Code, Gemini, ChatGPT, Ollama) gibt es nur am PC. Auf dem Handy ist die KI noch nicht verfügbar."); return; }
        if (_settings.AiEngine == AgentCli.Ollama && !string.IsNullOrEmpty(text)) { await AiSendOllamaAsync(chat, text); return; }
        if (string.IsNullOrEmpty(text)) return;
        var engine = _settings.AiEngine is AgentCli.Gemini or AgentCli.Codex ? _settings.AiEngine : AgentCli.Claude;
        var name = AgentCli.DisplayName(engine);
        var exe = AgentCli.FindExecutable(engine);
        if (exe is null) { AiStatus.Text = L("{0} wurde nicht gefunden (siehe Einstellungen → KI).", name); return; }
        if (!File.Exists(McpExe)) { AiStatus.Text = L("Der MCP-Server fehlt: ") + McpExe; return; }
        if (_control is null || _control.Port == 0) { AiStatus.Text = L("Die lokale Steuer-Schnittstelle läuft nicht."); return; }

        if (chat.HasHint) { chat.Messages.Children.Clear(); chat.HasHint = false; }   // remove the hint
        if (chat.Messages.Children.Count == 0) chat.Title = text.Length > 22 ? text[..22] + "…" : text;
        AiInput.Text = ""; chat.Draft = "";
        AddUserMessage(chat, text);
        chat.Busy = true; chat.Streamed = false; chat.Current = null;
        chat.Typing = TypingDots.Make(); chat.Messages.Children.Add(chat.Typing);
        SetChatStatus(chat, L("{0} arbeitet …", name));
        // a conversation that was started with another program starts over there (its session belongs to that program)
        if (chat.Engine != engine) { chat.Session = null; chat.Engine = engine; }
        AiSendBtn.Content = L("Stopp");
        RebuildChatBar();
        chat.Cts = new CancellationTokenSource();
        // every conversation gets its own working folder, so two answers at the same time never share files
        var workDir = Path.Combine(_root, "ai", chat.GetHashCode().ToString("x"));
        try
        {
            var model = string.IsNullOrWhiteSpace(_settings.AiModel) ? null : _settings.AiModel;
            void OnEvent(ClaudeEvent ev) => Dispatcher.UIThread.Post(() => OnClaudeEvent(chat, ev));
            switch (engine)
            {
                case AgentCli.Gemini: await AgentCli.RunGeminiAsync(exe, workDir, text, chat.Session, AiSystemPrompt(), McpExe, model, OnEvent, chat.Cts.Token); break;
                case AgentCli.Codex: await AgentCli.RunCodexAsync(exe, workDir, text, chat.Session, AiSystemPrompt(), McpExe, model, OnEvent, chat.Cts.Token); break;
                default: await ClaudeCli.RunAsync(exe, workDir, text, chat.Session, AiSystemPrompt(), ClaudeCli.WriteMcpConfig(workDir, McpExe), model, OnEvent, chat.Cts.Token); break;
            }
        }
        catch (OperationCanceledException) { SetChatStatus(chat, L("Abgebrochen.")); }
        catch (Exception ex) { SetChatStatus(chat, L("Fehler: ") + ex.Message); }
        finally
        {
            chat.Busy = false;
            StopTyping(chat);
            FinishAnswer(chat);
            if (chat == _chat) AiSendBtn.Content = L("Senden");
            RebuildChatBar();
        }
    }

    static void StopTyping(AiChat chat)
    {
        if (chat.Typing is { } t) chat.Messages.Children.Remove(t);
        chat.Typing = null;
    }

    void SetChatStatus(AiChat chat, string text)
    {
        chat.Status = text;
        if (chat == _chat) AiStatus.Text = text;
    }

    void OnClaudeEvent(AiChat chat, ClaudeEvent ev)
    {
        switch (ev)
        {
            case ClaudeTextDelta d:
                StopTyping(chat);
                chat.Current ??= AddAssistantText(chat);
                chat.Current.Append(d.Text);
                chat.Streamed = true;
                break;
            case ClaudeToolUse t:
                FinishAnswer(chat);
                AddToolNote(chat, t.Name);
                if (chat.Typing is { } dots) { chat.Messages.Children.Remove(dots); chat.Messages.Children.Add(dots); }   // the dots stay at the foot
                SetChatStatus(chat, L("{0} nutzt: {1}", AgentCli.DisplayName(chat.Engine), t.Name.Replace("mcp__biblestudy__", "")));
                break;
            case ClaudeBlockEnd:
                FinishAnswer(chat);
                break;
            case ClaudeResult r:
                StopTyping(chat);
                chat.Session = r.SessionId ?? chat.Session;
                // an error is shown in the status line only, not a second time as an answer
                if (!chat.Streamed && r.Text.Length > 0 && !r.IsError) { chat.Current = AddAssistantText(chat); chat.Current.SetText(r.Text); }
                SetChatStatus(chat, r.IsError ? L("Fehler: ") + r.Text : "");
                FinishAnswer(chat);
                break;
        }
        if (chat == _chat) AiScroll.ScrollToEnd();
    }}
