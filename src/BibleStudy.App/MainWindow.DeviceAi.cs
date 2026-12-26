using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core;
using BibleStudy.Core.Ai;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;
using BibleStudy.Core.Search.Meaning;

namespace BibleStudy.App;

/// <summary>
/// The AI window with the AI that is built into the phone (Apple Intelligence, Gemini Nano): free, without a key, on the device. A stored key
/// goes first unless the user turns that round. The model is small and has no Bible tools; the program looks up the passages for it
/// (<see cref="DeviceAiPrompt"/>). Also here: what an empty conversation shows while there is no AI at all.
/// </summary>
public partial class MainWindow
{
    DeviceAiState _deviceAi = DeviceAiState.None;
    CancellationTokenSource? _deviceAiLoading;

    void InitDeviceAi()
    {
        if (!AppPlatform.IsMobile) return;
        AiDeviceFirstBox.SelectedIndex = _settings.AiDeviceFirst ? 1 : 0;
        AiDeviceFirstBox.SelectionChanged += (_, _) =>
        {
            _settings.AiDeviceFirst = AiDeviceFirstBox.SelectedIndex == 1;
            SaveSettings();
            ShowDeviceAi();
            RefreshEmptyChats();
        };
        AiDeviceAdultCheck.IsChecked = _settings.AiDeviceAdult;
        AiDeviceAdultCheck.IsCheckedChanged += (_, _) =>
        {
            _settings.AiDeviceAdult = AiDeviceAdultCheck.IsChecked == true;
            SaveSettings();
            ShowDeviceAi();
            RefreshEmptyChats();
        };
        AiDeviceLoadBtn.Click += async (_, _) => await LoadDeviceAiAsync();
        if (CommentaryTranslateBox.Items[2] is ComboBoxItem withAi) withAi.Content = L("Mit der KI (dieses Handys oder eigener Schlüssel)");   // no Claude Code here
        ShowDeviceAi();
        _ = CheckDeviceAiAsync();
    }

    /// <summary>Asks the phone how its AI stands: at the start, when the app comes back to the front (it may have been switched on meanwhile), before a question.</summary>
    internal async Task CheckDeviceAiAsync()
    {
        if (DeviceAi.Current is not { } ai) return;
        try
        {
            var state = await ai.StateAsync();
            if (state == _deviceAi) return;
            _deviceAi = state;
            ShowDeviceAi();
            RefreshEmptyChats();
        }
        catch (Exception ex) { ErrorLog.Write(ex); }
    }

    /// <summary>The AI of this phone is only for adults, and the user has not said yet that they are one.</summary>
    bool MustConfirmAge => DeviceAi.Current is { AdultsOnly: true } && !_settings.AiDeviceAdult;

    /// <summary>Whether the next question goes to the AI of this phone: when it is ready, and no key is stored or the user wants it first.</summary>
    bool UsesDeviceAi() => DeviceAi.Current is not null && _deviceAi == DeviceAiState.Ready && !MustConfirmAge && (_settings.AiDeviceFirst || !ApiKeyStore.Has(ApiProvider));

    /// <summary>The lines in the settings: what this phone has, and who answers.</summary>
    void ShowDeviceAi()
    {
        if (!AppPlatform.IsMobile) return;
        var name = DeviceAi.Current?.Name ?? "";
        var text = _deviceAi switch
        {
            DeviceAiState.Ready => L("{0} ist bereit: kostenlos, ohne Schlüssel und ohne Internet. Deine Fragen bleiben auf dem Handy.", name) + " "
                + (MustConfirmAge ? "" : UsesDeviceAi() ? L("Sie antwortet jetzt.") : L("Jetzt antwortet dein eigener Schlüssel ({0}).", AiApi.DisplayName(ApiProvider))),
            DeviceAiState.TurnedOff => L("Dein iPhone hat {0}, sie ist aber ausgeschaltet. Schalte sie in den iPhone-Einstellungen unter „Apple Intelligence & Siri“ ein.", name),
            DeviceAiState.Preparing => L("Dein Handy lädt {0} gerade. Lass es eine Weile im WLAN, dann geht es von selbst.", name),
            DeviceAiState.Downloadable => L("Dein Handy kann {0} laden, danach antwortet sie kostenlos und ohne Internet. Am besten im WLAN.", name),
            _ => L("Dieses Handy hat keine eingebaute KI für andere Apps. Das können bisher vor allem iPhones ab dem 15 Pro (mit iOS 26) und neue Android-Handys wie Pixel 9 oder Galaxy S26. Mit einem eigenen Schlüssel geht es auf jedem Handy."),
        };
        if (_deviceAi == DeviceAiState.Ready && DeviceAi.Current?.Speaks(Loc.Code) == false) text += " " + L("Deine Sprache spricht sie leider nicht; dafür brauchst du einen eigenen Schlüssel.");
        var usable = _deviceAi is DeviceAiState.Ready or DeviceAiState.Downloadable or DeviceAiState.Preparing;
        if (usable && MustConfirmAge) text = text.TrimEnd() + " " + L("Google erlaubt sie nur Erwachsenen. Bestätige das einmal:");
        AiDeviceInfo.Text = text;
        AiDeviceAdultCheck.IsVisible = usable && DeviceAi.Current is { AdultsOnly: true };
        AiDeviceLoadBtn.IsVisible = _deviceAi == DeviceAiState.Downloadable && !MustConfirmAge;
        AiDeviceFirstFrame.IsVisible = _deviceAi == DeviceAiState.Ready && !MustConfirmAge;
    }

    async Task LoadDeviceAiAsync()
    {
        if (DeviceAi.Current is not { } ai || _deviceAiLoading is not null) return;
        _deviceAiLoading = new CancellationTokenSource();
        AiDeviceLoadBtn.IsEnabled = false;
        try
        {
            AiDeviceInfo.Text = L("Wird geladen …");
            await ai.DownloadAsync(bytes => Dispatcher.UIThread.Post(() => { if (bytes > 0 && _deviceAiLoading is not null) AiDeviceInfo.Text = L("Wird geladen …") + " " + SizeText(bytes); }), _deviceAiLoading.Token);
            await CheckDeviceAiAsync();
        }
        catch (DeviceAiException ex) { AiDeviceInfo.Text = DeviceAi.Describe(ex.Problem); }
        catch (Exception ex) { ErrorLog.Write(ex); AiDeviceInfo.Text = L("Fehler: ") + NetError.Describe(ex); }
        finally { _deviceAiLoading = null; AiDeviceLoadBtn.IsEnabled = true; }
    }

    async Task AiSendDeviceAsync(AiChat chat, string text)
    {
        var ai = DeviceAi.Current!;
        if (chat.HasHint) { chat.Messages.Children.Clear(); chat.HasHint = false; }
        if (chat.Messages.Children.Count == 0) chat.Title = text.Length > 22 ? text[..22] + "…" : text;
        AiInput.Text = ""; chat.Draft = "";
        var files = chat.Files.Where(f => f.Text.Length > 0).Select(f => new DeviceAiPassage(f.Name, f.Text, File: true)).ToList();
        AddQuestion(chat, text);
        AddAnswerHead(chat, ai.Name);
        chat.Busy = true; chat.Streamed = false; chat.Current = null;
        chat.Typing = TypingDots.Make(); chat.Messages.Children.Add(chat.Typing);
        SetChatStatus(chat, "");
        UpdateSendButton();
        RebuildChatBar();
        var cts = chat.Cts = new CancellationTokenSource();
        var over = false;
        try
        {
            var passages = files.Concat(await PassagesForAsync(text, chat.DeviceTurns.LastOrDefault()?.Question, cts.Token, namedOnly: files.Count > 0)).ToList();
            var request = DeviceAiPrompt.Build(_settings.AiContext, Loc.Code, chat.DeviceTurns, passages, text, await ai.ContextAsync());
            if (files.Any(f => !request.Passages.Contains(f))) AddFileNote(chat, L("Die KI dieses Handys liest nur wenig Text auf einmal. Sie hat nur einen Teil der Dateien bekommen; mit einem eigenen API-Schlüssel geht mehr."));
            foreach (var p in request.Passages.Where(p => !p.File)) AddToolNote(chat, p.Reference);   // the user sees what the answer rests on
            var answer = await ai.AskAsync(request, soFar => Dispatcher.UIThread.Post(() => { if (!over) Show(soFar); }), cts.Token);
            over = true;
            Show(answer);
            if (answer.Trim().Length > 0) chat.DeviceTurns.Add(new(text, answer.Trim()));
            SetChatStatus(chat, "");
        }
        catch (OperationCanceledException) { SetChatStatus(chat, L("Abgebrochen.")); }
        catch (DeviceAiException ex) { SetChatStatus(chat, DeviceAi.Describe(ex.Problem)); if (ex.Problem == DeviceAiProblem.NotReady) _ = CheckDeviceAiAsync(); }
        catch (AiApiException ex) { SetChatStatus(chat, ex.Message); }
        catch (Exception ex) { ErrorLog.Write(ex); SetChatStatus(chat, L("Fehler: ") + NetError.Describe(ex)); }
        finally
        {
            over = true;
            chat.Busy = false; StopTyping(chat); FinishAnswer(chat);
            if (chat == _chat) UpdateSendButton();
            RebuildChatBar();
        }

        void Show(string soFar)
        {
            if (soFar.Length == 0) return;
            StopTyping(chat);
            chat.Current ??= AddAssistantText(chat);
            chat.Current.SetText(soFar);
            chat.Streamed = true;
            if (chat == _chat) AiScroll.ScrollToEnd();
        }
    }

    /// <summary>"this chapter" in the languages of the program: then the open chapter goes along.</summary>
    [GeneratedRegex(@"\b(kapitel|chapter|cap[ií]tulo|chapitre)\b|глав", RegexOptions.IgnoreCase)]
    private static partial Regex ChapterWord();

    /// <summary>"this verse", "here" in the languages of the program: then the question is about the clicked verse. (Not the "ce" of "qu'est-ce que".)</summary>
    [GeneratedRegex(@"\b(dies\w*|hier|vers|verse|verset|vers[ií]culo|this|here|est[eao]|aqu[ií]|(?<!-)ce(t|tte)?|ici|здесь|это\w*|эти\w*)\b|стих", RegexOptions.IgnoreCase)]
    private static partial Regex HereWord();

    /// <summary>
    /// The passages for a question, the most important first: those it names, else the open chapter when it speaks of the chapter, else the
    /// verses closest in meaning and the clicked verse (that one first when the question is about it). What cannot be had (no internet, no language file) is left out: the question is asked anyway.
    /// </summary>
    async Task<List<DeviceAiPassage>> PassagesForAsync(string question, string? before, CancellationToken ct, bool namedOnly = false)
    {
        var found = new List<DeviceAiPassage>();
        if (TranslationBox.SelectedItem is not TranslationInfo t) return found;
        try
        {
            var named = PassageParser.Extract(question, out _).Where(p => _books.Any(b => b.Id == p.Book)).Take(5).ToList();
            foreach (var p in named)
            {
                ct.ThrowIfCancellationRequested();
                // (a range over several chapters: its first chapter)
                var last = p.ToChapter is { } c && c != p.Chapter ? int.MaxValue : p.ToVerse ?? p.FromVerse ?? int.MaxValue;
                Add(p.Book, (await _provider.GetChapterAsync(t.Id, p.Book, p.Chapter)).Verses, p.Chapter, p.FromVerse, last);
            }
            if (found.Count > 0 || namedOnly) return found;
            if (ChapterWord().IsMatch(question) && _curChapterData is { } open) { Add(_curBook, open.Verses, _curChapter, null, int.MaxValue); return found; }
            // "what does this verse mean?": the clicked one leads; in a question about something else it comes last, or a small model talks about it
            var aboutHere = HereWord().IsMatch(question);
            if (aboutHere && _selected is { } v && _curChapterData is { } here)
            {
                Add(_curBook, here.Verses, _curChapter, v, v);
                Add(_curBook, here.Verses, _curChapter, Math.Max(1, v - 2), v + 2);   // what stands around it
            }
            // "and what does that mean?" says too little on its own: the question before it helps the search
            var wanted = before is not null && question.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 6 ? before + " " + question : question;
            foreach (var hit in await ClosestVersesAsync(t, wanted, 8)) if (found.All(f => f.Reference != Label(hit.Ref))) found.Add(new(Label(hit.Ref), hit.Text));
            if (!aboutHere && _selected is { } clicked && _curChapterData is { } chapter) Add(_curBook, chapter.Verses, _curChapter, clicked, clicked);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { ErrorLog.Write(ex); }
        return found;

        void Add(string book, IEnumerable<Verse> verses, int chapter, int? from, int to)
        {
            var chosen = verses.Where(x => x.Number >= (from ?? 1) && x.Number <= to).ToList();
            if (chosen.Count == 0) return;
            var one = chosen.Count == 1;
            var name = from is null ? $"{BookName(book)} {chapter}" : Label(new VerseRef(book, chapter, chosen[0].Number)) + (one ? "" : "–" + chosen[^1].Number);
            if (found.Any(f => f.Reference == name)) return;
            var text = new StringBuilder();
            foreach (var x in chosen) { if (text.Length > 0) text.Append(' '); if (!one) text.Append(x.Number).Append(' '); text.Append(x.Text.Trim()); }
            found.Add(new(name, text.ToString()));
        }
    }

    /// <summary>The verses closest to a question in meaning (the search in own words, without touching the search tab); none without its language file.</summary>
    async Task<List<CorpusVerse>> ClosestVersesAsync(TranslationInfo t, string question, int max)
    {
        if (!MeaningPack.IsReady(_root)) return [];
        var corpus = await CorpusForAsync(t);
        _meaning ??= await Task.Run(() => new MeaningSearch(MeaningPack.Load(MeaningPack.FilePath(_root))));
        var meaning = _meaning;
        if (_meaningRows is not { } known || known.Corpus != corpus) _meaningRows = known = (corpus, await Task.Run(() => meaning.Match(corpus.Select(c => c.Ref))));
        return await Task.Run(() =>
        {
            var hits = meaning.Find(question, known.Rows, max);
            var wanted = hits.Select(h => h.Ref).ToHashSet();
            var texts = corpus.Where(c => wanted.Contains(c.Ref)).DistinctBy(c => c.Ref).ToDictionary(c => c.Ref);
            return hits.Where(h => texts.ContainsKey(h.Ref)).Select(h => texts[h.Ref]).ToList();
        });
    }

    /// <summary>The phone writes one answer after the other: several notes in view wait for each other here.</summary>
    readonly SemaphoreSlim _deviceTranslating = new(1, 1);

    /// <summary>A commentary note translated by the AI of the phone, a long one in parts.</summary>
    async Task<string> TranslateOnDeviceAsync(string system, string text)
    {
        var ai = DeviceAi.Current!;
        await _deviceTranslating.WaitAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var context = await ai.ContextAsync();
            var parts = new List<string>();
            foreach (var part in DeviceAiPrompt.Split(text, context))
            {
                var request = new DeviceAiRequest(system, [], part, Math.Clamp(context / 2, 512, 4096), []);
                for (var again = 0; ; again++)
                {
                    try { parts.Add((await ai.AskAsync(request, _ => { }, timeout.Token)).Trim()); break; }
                    catch (DeviceAiException ex) when (ex.Problem == DeviceAiProblem.Busy && again < 3) { await Task.Delay(TimeSpan.FromSeconds(2 << again), timeout.Token); }
                }
            }
            return string.Join("\n\n", parts);
        }
        catch (DeviceAiException ex) { throw new AiApiException(DeviceAi.Describe(ex.Problem)); }
        finally { _deviceTranslating.Release(); }
    }

    /// <summary>Whether nobody could answer now: no AI in the phone and no key; on a computer the chosen AI program is missing and there is no key.</summary>
    bool NoAiYet()
    {
        if (UsesDeviceAi() || ApiKeyStore.Has(ApiProvider)) return false;
        if (AppPlatform.IsMobile || _settings.AiEngine == AgentCli.Api) return true;
        return _settings.AiEngine != AgentCli.Ollama && AgentCli.FindExecutable(_settings.AiEngine) is null;
    }

    /// <summary>The ways to an AI, each a card that leads to its place in the settings: with a subscription, with a key, for free.</summary>
    void AddWaysToAi(StackPanel ways)
    {
        if (AppPlatform.IsMobile)
        {
            // what the phone itself could do comes first, but only where the user can do something about it
            if (_deviceAi == DeviceAiState.Ready && MustConfirmAge)
                Way(L("KI dieses Handys"), L("Kostenlos und ohne Internet. Bestätige nur einmal, dass du 18 oder älter bist."), () => ShowSetting(AiDevicePanel));
            else if (_deviceAi is DeviceAiState.TurnedOff or DeviceAiState.Downloadable or DeviceAiState.Preparing)
                Way(L("KI dieses Handys"), _deviceAi switch
                {
                    DeviceAiState.TurnedOff => L("Kostenlos und ohne Internet. Schalte dafür Apple Intelligence in den iPhone-Einstellungen ein."),
                    DeviceAiState.Downloadable => L("Kostenlos und ohne Internet. Dein Handy muss sie nur einmal laden."),
                    _ => L("Kostenlos und ohne Internet. Dein Handy lädt sie gerade noch."),
                }, () => ShowSetting(AiDevicePanel));
        }
        else
        {
            var there = new[] { AgentCli.Claude, AgentCli.Codex, AgentCli.Gemini }.FirstOrDefault(e => AgentCli.FindExecutable(e) is not null);
            if (there is not null)
                Way(L("{0} benutzen", AgentCli.DisplayName(there)), L("Das Programm ist schon auf deinem Computer. Ein Klick, und es antwortet hier."),
                    () => AiEngineBox.SelectedIndex = Array.IndexOf(EngineOrder, there));
            else
                Way(L("Mit deinem Abo von Claude oder ChatGPT"), L("Installiere Claude Code oder Codex (von ChatGPT) und melde dich dort einmal an. BibleStudy verbindet sich über seinen MCP-Server von selbst damit."),
                    () => ShowSetting(AiEngineBox));
        }
        Way(L("Kostenlos mit Google AI Studio"), L("Google AI Studio ist die Seite, auf der Google dir einen kostenlosen Schlüssel für seine KI Gemini gibt. Gemini ist eine KI wie Claude oder ChatGPT. Melde dich mit deinem Google-Konto an, erstelle den Schlüssel und füge ihn hier ein. Es gibt eine Tagesgrenze, und Google darf kostenlose Fragen zum Verbessern nutzen."),
            () => { AiApiProviderBox.SelectedIndex = Array.IndexOf(ApiProviderOrder, AiApi.Gemini); ShowSetting(AiApiPanel); });
        Way(L("Eigener API-Schlüssel"), L("Du hast schon einen Schlüssel von Claude, Gemini oder ChatGPT? Trag ihn ein. Abgerechnet wird beim Anbieter nach Nutzung."), () => ShowSetting(AiApiPanel));

        void Way(string title, string text, Action go)
        {
            var words = new StackPanel
            {
                Spacing = 3,
                Children =
                {
                    new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
                },
            };
            var arrow = new Icon { Data = AskIcon, IconSize = 14, Margin = new(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(arrow, 1);
            var card = new Button { Classes = { "aiexample" }, Content = new Grid { ColumnDefinitions = new("*,Auto"), Children = { words, arrow } } };
            card.Click += (_, _) => go();
            ways.Children.Add(card);
        }
    }
}
