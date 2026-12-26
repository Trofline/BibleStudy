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
        /// <summary>Who answered in this conversation, in this order (a saved conversation names them as its source).</summary>
        public readonly List<string> Sources = [];
        public readonly StackPanel Messages = new() { Spacing = 12, Margin = new(2, 2, 10, 8) };
        public readonly List<BibleStudy.Core.OllamaMessage> History = [];
        /// <summary>What was asked and answered with the AI of the phone.</summary>
        public readonly List<BibleStudy.Core.Ai.DeviceAiTurn> DeviceTurns = [];
        /// <summary>The files that go along with the next question.</summary>
        public readonly List<BibleStudy.Core.Ai.AiAttachment> Files = [];
        /// <summary>The conversation with the own API key, in the form of its provider.</summary>
        public BibleStudy.Core.Ai.AiApiConversation? Api;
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
        InitAiAttach();
        AiInput.TextChanged += (_, _) => UpdateSendButton();
        AiStatus.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) AiStatus.IsVisible = !string.IsNullOrEmpty(AiStatus.Text); };
        AiStatus.IsVisible = false;
        AddGlide(AiChatTrack, AiChatBar, "chatthumb");
        // a narrower or wider panel shows more or fewer conversations
        var lastWidth = 0.0;
        if (AiChatTrack.Parent is Control head) head.SizeChanged += (_, e) => { if (Math.Abs(e.NewSize.Width - lastWidth) > 8) { lastWidth = e.NewSize.Width; RebuildChatBar(); } };

        AiContextBox.Text = _settings.AiContext;
        TreeSafe.OnLeave(AiContextBox, () => { _settings.AiContext = AiContextBox.Text ?? ""; SaveSettings(); });
        AiContextResetBtn.Click += (_, _) => { AiContextBox.Text = _settings.AiContext = BibleStudy.Core.Storage.AppSettings.DefaultAiContext; SaveSettings(); };
        AiContextNeutralBtn.Click += (_, _) => { AiContextBox.Text = _settings.AiContext = BibleStudy.Core.Storage.AppSettings.NeutralAiContext; SaveSettings(); };
        AiModelBox.Text = _settings.AiModel;
        TreeSafe.OnLeave(AiModelBox, () => { _settings.AiModel = AiModelBox.Text?.Trim() ?? ""; SaveSettings(); });

        ShowAiPrograms();
        McpCommandBox.Text = string.Join("\n", new[] { AgentCli.Claude, AgentCli.Gemini, AgentCli.Codex }.Select(e => AgentCli.McpAddCommand(e, McpExe)));
        McpCopyBtn.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard) await clipboard.SetTextAsync(McpCommandBox.Text);
        };
        InitApiInfo();
        InitAiApi();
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
        var changed = chat != _chat;
        _chat.Draft = AiInput.Text ?? "";
        _chat = chat;
        AiScroll.Content = chat.Messages;
        AiInput.Text = chat.Draft;
        ShowAiFiles();
        AiStatus.Text = chat.Status;
        UpdateSendButton();
        RebuildChatBar();
        AiScroll.ScrollToEnd();
        // the other conversation comes in as one piece (its messages do not each fade in again)
        if (changed && IsLoaded) Motion.Enter(chat.Messages, 0, 8);
    }

    static readonly Geometry SendIcon = Geometry.Parse("M12 19V5 M5 12l7-7 7 7"), StopIcon = Geometry.Parse("M8.5 8.5h7v7h-7z");

    /// <summary>The round button in the field: an arrow that sends (faint while there is nothing to send), a square that stops a running answer.</summary>
    void UpdateSendButton()
    {
        var busy = _chat.Busy;
        AiSendIcon.Data = busy ? StopIcon : SendIcon;
        AiSendBtn.Classes.Set("busy", busy);
        AiSendBtn.Classes.Set("idle", !busy && string.IsNullOrWhiteSpace(AiInput.Text) && _chat.Files.Count == 0);
        ToolTip.SetTip(AiSendBtn, busy ? L("Stopp") : L("Senden"));
    }

    void CloseChat(AiChat chat)
    {
        chat.Cts?.Cancel();
        _chats.Remove(chat);
        // closing the last conversation leaves a fresh empty one; numbering starts over, otherwise every ✕ on it counted one up
        if (_chats.Count == 0) { _chatCounter = 0; NewChat(); return; }
        if (chat == _chat) SwitchChat(_chats[^1]); else RebuildChatBar();
    }

    /// <summary>
    /// The conversations as quiet tabs: one flat pill (no track around it, no rim) slides to the chosen one, which carries a small ✕; one that
    /// is still answering shows a softly pulsing dot. A single conversation is only its title: there is nothing to choose, so nothing looks like a button.
    /// </summary>
    void RebuildChatBar()
    {
        AiChatBar.Children.Clear();
        AiChatTrack.Classes.Set("single", _chats.Count == 1);
        var tabs = _chats.Select(c => (Chat: c, Tab: ChatTab(c))).ToList();
        // more conversations than fit: the chosen one and as many others as fit stay, the rest wait behind "+N" (no title is cut off)
        var room = AiChatTrack.Parent is Grid head ? head.ColumnDefinitions[0].ActualWidth - 8 : 0;
        // measured in the bar, so their styles (padding, font) count
        foreach (var t in tabs) AiChatBar.Children.Add(t.Tab);
        double Want(Control c) { c.Measure(Size.Infinity); return c.DesiredSize.Width + AiChatBar.Spacing; }
        var wants = tabs.ToDictionary(t => t.Chat, t => Want(t.Tab));   // all measured while they are in the bar (out of it they lose their styles)
        if (room > 40 && wants.Values.Sum() > room)
        {
            var hidden = tabs.Where(t => t.Chat != _chat).ToList();
            var more = new Button { Classes = { "seg", "chattab" }, Content = "+" + hidden.Count };
            AiChatBar.Children.Add(more);
            var used = wants[_chat];
            var moreWidth = Want(more);
            AiChatBar.Children.Clear();
            // the newest others first, as long as they and "+N" fit
            foreach (var t in hidden.AsEnumerable().Reverse().ToList())
            {
                var w = wants[t.Chat];
                if (used + w + moreWidth > room) break;
                used += w;
                hidden.Remove(t);
            }
            // new buttons for the ones that stay (one taken out of the bar and put back can keep the look of a plain button)
            foreach (var t in tabs.Where(t => !hidden.Contains(t))) AiChatBar.Children.Add(ChatTab(t.Chat));
            more = new Button { Classes = { "seg", "chattab" } };
            if (hidden.Count > 0)
            {
                more.Content = "+" + hidden.Count;
                ToolTip.SetTip(more, L("Weitere Gespräche"));
                var menu = new MenuFlyout();
                foreach (var (chat, _) in hidden)
                {
                    var item = new MenuItem { Header = (chat.Busy ? "● " : "") + chat.Title };
                    item.Click += (_, _) => SwitchChat(chat);
                    menu.Items.Add(item);
                }
                more.Flyout = menu;
                AiChatBar.Children.Add(more);
            }
        }
        UpdateGlide(AiChatBar);
    }

    /// <summary>One conversation in the bar: its title, a pulsing dot while it answers, and a small ✕ on the chosen one.</summary>
    Button ChatTab(AiChat c)
    {
        var active = c == _chat;
        var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };   // the title takes what is left and ends in "…" if it must
        if (active && (_chats.Count > 1 || !c.HasHint))
        {
            var close = new Button { Classes = { "aichatx" }, Content = new Icon { Data = CloseIcon, IconSize = 11 } };
            ToolTip.SetTip(close, L("Gespräch schließen"));
            close.Click += (_, e) => { e.Handled = true; CloseChat(c); };
            DockPanel.SetDock(close, Dock.Right);
            row.Children.Add(close);
        }
        if (c.Busy) { var dot = new Avalonia.Controls.Shapes.Ellipse { Classes = { "aibusy" } }; DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot); }
        row.Children.Add(new TextBlock { Text = c.Title, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 150, VerticalAlignment = VerticalAlignment.Center });
        var tab = new Button { Classes = { "seg", "chattab" }, Content = row };
        tab.Classes.Set("active", active);
        ToolTip.SetTip(tab, c.Title);
        tab.Click += (_, _) => { if (c != _chat) SwitchChat(c); };
        return tab;
    }

    static readonly Geometry CloseIcon = Geometry.Parse("M18 6L6 18 M6 6l12 12");
    const string SparklePath = "M12 3l1.9 5.1L19 10l-5.1 1.9L12 17l-1.9-5.1L5 10l5.1-1.9z M19 3v4 M17 5h4 M5 17v4 M3 19h4";
    static readonly Geometry SparkleIcon = Geometry.Parse(SparklePath);
    static readonly Geometry ToolIcon = Geometry.Parse("M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.8-3.8a6 6 0 0 1-7.9 7.9l-6.9 6.9a2.1 2.1 0 0 1-3-3l6.9-6.9a6 6 0 0 1 7.9-7.9l-3.8 3.8z");
    static readonly Geometry AskIcon = Geometry.Parse("M7 17L17 7 M8 7h9v9");

    /// <summary>The name of the AI that answers now (the setting can change between two questions).</summary>
    string AiEngineName() => UsesDeviceAi() ? DeviceAi.Current!.Name : UsesApi() ? BibleStudy.Core.Ai.AiApi.DisplayName(ApiProvider) : AgentCli.DisplayName(_settings.AiEngine is AgentCli.Gemini or AgentCli.Codex or AgentCli.Ollama ? _settings.AiEngine : AgentCli.Claude);

    /// <summary>
    /// An empty conversation: a short welcome (as the empty states of the design system) and the examples as cards that ask at once.
    /// All of it is one piece and comes in as one motion.
    /// </summary>
    void ShowAiHint(AiChat chat)
    {
        chat.HasHint = true;
        // the examples are one text ("Beispiele:" and one line per example); each example becomes a card that asks it at once
        var device = UsesDeviceAi();
        var lines = (device ? L("Beispiele:\n• Erkläre mir den angetippten Vers.\n• Fasse dieses Kapitel kurz zusammen.\n• Was sagt die Bibel über Vergebung?") : L("Beispiele:\n• Was sagt Johannes 1:1 im Grundtext, und wie wird λόγος sonst übersetzt?\n• Markiere in Johannes 3:16 das Wort „Liebe“ gelb und lege einen Ordner „Heil“ an.\n• Suche alle Verse zum Thema Sabbat und setze sie in die Warteschlange."))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var examples = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Stretch };
        examples.Children.Add(new TextBlock { Text = lines[0].TrimEnd(':').ToUpperInvariant(), Classes = { "eyebrow" }, Margin = new(4, 0, 0, 0) });
        foreach (var example in lines.Skip(1).Select(l => l.TrimStart('•', ' ')))
        {
            var text = new TextBlock { Text = example, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 18, VerticalAlignment = VerticalAlignment.Center };
            var arrow = new Icon { Data = AskIcon, IconSize = 14, Margin = new(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(arrow, 1);
            var card = new Button { Classes = { "aiexample" }, Content = new Grid { ColumnDefinitions = new("*,Auto"), Children = { text, arrow } } };
            ToolTip.SetTip(card, L("Senden"));
            card.Click += async (_, _) => { if (_chat.Busy) return; AiInput.Text = example; await AiSendOrStopAsync(); };
            examples.Children.Add(card);
        }
        var api = UsesApi();
        var ollama = !api && _settings.AiEngine == AgentCli.Ollama;
        var none = NoAiYet();
        if (none)
        {
            // without an AI there is nothing to ask yet: the ways to one instead of the examples
            examples.Children.Clear();
            AddWaysToAi(examples);
        }
        var welcome = EmptyState.Make(SparklePath, none ? L("Noch keine KI eingerichtet") : L("Frag {0} zur Bibel", AiEngineName()),
            none ? L("Such dir einen Weg aus. Es geht auch kostenlos.")
            : device ? L("Diese KI läuft auf deinem Handy: kostenlos, ohne Schlüssel und ohne Internet. BibleStudy gibt ihr passende Verse mit. Sie ist kleiner als Claude, Gemini oder ChatGPT und irrt sich öfter. Prüfe die Antwort am Text.")
            : ollama ? L("Das lokale Modell antwortet ohne Werkzeuge. Den angeklickten Vers bekommt es mit.")
                   : L("Die KI schlägt in den Bibeln, Grundtexten und Querverweisen dieses Programms nach und kann für dich markieren, Notizen anlegen und mehr."),
            examples);
        examples.HorizontalAlignment = HorizontalAlignment.Stretch;
        examples.Margin = new(0, 18, 0, 0);
        welcome.HorizontalAlignment = HorizontalAlignment.Stretch;
        welcome.Margin = new(0, 20, 0, 12);
        chat.Messages.Children.Add(welcome);
    }

    /// <summary>The answer that was streaming is complete: show it formatted, and the next text starts a new block.</summary>
    void FinishAnswer(AiChat chat)
    {
        chat.Current?.Render();
        chat.Current = null;
    }

    AiAnswer AddAssistantText(AiChat chat)
    {
        var tb = new AiAnswer { TextWrapping = TextWrapping.Wrap, LineHeight = 22, FontSize = 14, Margin = new(2, 0, 4, 0) };
        tb.ContextMenu = ChatMenu(chat, tb);
        chat.Messages.Children.Add(tb);
        Motion.Enter(tb, 0, 6);
        return tb;
    }

    Border AddUserMessage(AiChat chat, string text)
    {
        var userText = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        userText.ContextMenu = ChatMenu(chat, userText);
        // a speech bubble in the accent (style "aiquestion"): the corner towards the writer stays small
        var bubble = new Border { Classes = { "aiquestion" }, Child = userText };
        chat.Messages.Children.Add(bubble);
        Motion.Enter(bubble, 12, 6, 0, 0.94);
        return bubble;
    }

    /// <summary>Who answers below: a small round symbol and the name, above the dots and the answer (they come in together, as one).</summary>
    void AddAnswerHead(AiChat chat, string name, string? model = null)
    {
        var source = string.IsNullOrWhiteSpace(model) ? name : $"{name} ({model})";
        if (!chat.Sources.Contains(source)) chat.Sources.Add(source);
        var avatar = new Border { Classes = { "aiavatar" }, Child = new Icon { Data = SparkleIcon, IconSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        var label = new TextBlock { Text = name, FontSize = 12.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        label.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(0, 6, 0, -4), Children = { avatar, label } };
        chat.Messages.Children.Add(head);
        Motion.Enter(head, 0, 8, 0, 0.9);
    }

    /// <summary>A tool the assistant used: a small chip. Tools used one after the other sit side by side in one row, not each on its own line.</summary>
    void AddToolNote(AiChat chat, string tool)
    {
        var text = new TextBlock { Text = tool.Replace("mcp__biblestudy__", "").Replace('_', ' '), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        var chip = new Border
        {
            Classes = { "aitool" },
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { new Icon { Data = ToolIcon, IconSize = 11, VerticalAlignment = VerticalAlignment.Center }, text } },
        };
        var items = chat.Messages.Children;
        var last = items.Count == 0 ? null : items[^1] == chat.Typing && items.Count > 1 ? items[^2] : items[^1];
        if (last is not WrapPanel { Tag: "aitools" } row)
        {
            row = new WrapPanel { Tag = "aitools", Margin = new(0, 0, 0, -6) };
            var at = chat.Typing is { } dots && items.IndexOf(dots) is >= 0 and var i ? i : items.Count;
            items.Insert(at, row);
        }
        row.Children.Add(chip);
        Motion.Enter(chip, 0, 4, 0, 0.9);
    }

    async Task AiSendOrStopAsync()
    {
        var chat = _chat;
        if (chat.Busy) { chat.Cts?.Cancel(); return; }
        var text = AiInput.Text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            if (chat.Files.Count == 0) return;
            text = L("Erkläre mir, was darin steht.");   // only a file: that is what is meant
        }
        if (chat.Files.Any(f => f.Images.Count > 0) && await NoPicturesAsync() is { } why) { SetChatStatus(chat, why); return; }
        if (chat.Busy) return;   // a second tap while the AI was asked about pictures
        if (UsesApi()) { await AiSendApiAsync(chat, text); return; }
        if (_settings.AiEngine == AgentCli.Ollama) { await AiSendOllamaAsync(chat, text); return; }
        var engine = _settings.AiEngine is AgentCli.Gemini or AgentCli.Codex ? _settings.AiEngine : AgentCli.Claude;
        var name = AgentCli.DisplayName(engine);
        var exe = AgentCli.FindExecutable(engine);
        if (exe is null) { AiStatus.Text = L("{0} wurde nicht gefunden (siehe Einstellungen → KI). Dort kannst du auch einen eigenen API-Schlüssel eintragen.", name); RefreshEmptyChats(); return; }
        if (!File.Exists(McpExe)) { AiStatus.Text = L("Der MCP-Server fehlt: ") + McpExe; return; }
        if (_control is null || _control.Port == 0) { AiStatus.Text = L("Die lokale Steuer-Schnittstelle läuft nicht."); return; }

        if (chat.HasHint) { chat.Messages.Children.Clear(); chat.HasHint = false; }   // remove the hint
        if (chat.Messages.Children.Count == 0) chat.Title = text.Length > 22 ? text[..22] + "…" : text;
        AiInput.Text = ""; chat.Draft = "";
        var ask = AddQuestion(chat, text);
        AddAnswerHead(chat, name, engine == AgentCli.Claude ? _settings.AiModel : null);
        chat.Busy = true; chat.Streamed = false; chat.Current = null;
        chat.Typing = TypingDots.Make(); chat.Messages.Children.Add(chat.Typing);
        SetChatStatus(chat, "");   // the dots under the name say that it works; the line below only names errors
        // a conversation that was started with another program starts over there (its session belongs to that program)
        if (chat.Engine != engine) { chat.Session = null; chat.Engine = engine; }
        UpdateSendButton();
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
                case AgentCli.Gemini: await AgentCli.RunGeminiAsync(exe, workDir, ask.Prompt, chat.Session, AiSystemPrompt(), McpExe, model, OnEvent, chat.Cts.Token); break;
                case AgentCli.Codex: await AgentCli.RunCodexAsync(exe, workDir, ask.Prompt, chat.Session, AiSystemPrompt(), McpExe, model, OnEvent, chat.Cts.Token, ask.Images); break;
                default: await ClaudeCli.RunAsync(exe, workDir, ask.Prompt, chat.Session, AiSystemPrompt(), ClaudeCli.WriteMcpConfig(workDir, McpExe), model, OnEvent, chat.Cts.Token, ask.Images); break;
            }
        }
        catch (OperationCanceledException) { SetChatStatus(chat, L("Abgebrochen.")); }
        catch (Exception ex) { SetChatStatus(chat, L("Fehler: ") + NetError.Describe(ex)); }
        finally
        {
            chat.Busy = false;
            StopTyping(chat);
            FinishAnswer(chat);
            if (chat == _chat) UpdateSendButton();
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
