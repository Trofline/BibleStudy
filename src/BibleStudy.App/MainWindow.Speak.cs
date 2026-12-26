using System.Globalization;
using System.Speech.Synthesis;
using Avalonia.Controls;
using BibleStudy.Core;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// Reading aloud (the Windows voice or a natural voice made by Piper) and the speed buttons of the bar at the bottom, which serves
/// reading aloud and the audio Bible alike.
/// </summary>
public partial class MainWindow
{
    static readonly double[] NaturalSpeeds = [0.5, 0.75, 1, 1.25, 1.5, 1.75, 2, 2.5];

    readonly AudioPlayer _voice = new();
    CancellationTokenSource? _voiceCts;
    CancellationTokenSource? _speakRestartCts;
    bool _speechMode, _speakNatural, _speakRestart;
    int _speakStopped;   // stopped readings whose "finished" is still on its way
    string _speakFull = "";
    List<(int Verse, int Length)> _speakVerses = [];
    DateTime _speakStartedAt;
    int _speakOffset, _speakAbs;

    // ---- the bar -------------------------------------------------------------------------------------------------------

    /// <summary>The bar shows chapter buttons and position for the recording, only speed and stop for reading aloud.</summary>
    void ShowBarMode(bool speech)
    {
        _speechMode = speech;
        AudioPrevBtn.IsVisible = AudioPlayBtn.IsVisible = AudioNextBtn.IsVisible = AudioSlider.IsVisible = AudioTime.IsVisible = !speech;
        if (speech) AudioTitle.Text = L("Vorlesen");
        ShowSpeed();
    }

    void ShowSpeed()
    {
        var value = _speechMode && !_speakNatural
            ? (_settings.SpeakRate == 0 ? "±0" : _settings.SpeakRate.ToString("+0;−0"))
            : (_speechMode ? _settings.NaturalSpeed : _audio.Speed).ToString("0.##", CultureInfo.CurrentCulture) + "×";
        AudioSpeedBtn.Content = L("Tempo") + " " + value;
    }

    static double StepIn(double[] list, double current, int dir)
    {
        var i = Array.FindIndex(list, v => v >= current - 0.01);
        return list[Math.Clamp((i < 0 ? list.Length - 1 : i) + dir, 0, list.Length - 1)];
    }

    /// <summary>One step slower (-1) or faster (+1); 0 goes back to the normal speed.</summary>
    void StepSpeed(int dir)
    {
        if (_speechMode && !_speakNatural)
        {
            _settings.SpeakRate = dir == 0 ? 0 : Math.Clamp(_settings.SpeakRate + dir, -5, 8);
            SpeakSlider.Value = _settings.SpeakRate;
            RestartSpeakSoon();
        }
        else if (_speechMode)
        {
            _settings.NaturalSpeed = dir == 0 ? 1 : StepIn(NaturalSpeeds, _settings.NaturalSpeed, dir);
            _voice.SetSpeed(_settings.NaturalSpeed);
        }
        else
        {
            _settings.AudioSpeed = dir == 0 ? 1 : StepIn(AudioSpeeds, _settings.AudioSpeed, dir);
            _audio.SetSpeed(_settings.AudioSpeed);
        }
        SaveSettings(); ShowSpeed();
    }

    void InitSpeed()
    {
        AudioSlowerBtn.Click += (_, _) => StepSpeed(-1);
        AudioFasterBtn.Click += (_, _) => StepSpeed(1);
        AudioSpeedBtn.Click += (_, _) => StepSpeed(0);
        _voice.SetSpeed(_settings.NaturalSpeed);
        ShowSpeed();
    }

    // ---- settings ------------------------------------------------------------------------------------------------------

    void InitSpeak()
    {
        // the natural voices (Piper) run only on Windows (64 bit): elsewhere (iPhone, Android, Mac, Linux) the voice of the device reads,
        // so there is nothing to choose and nothing to load; the choice and the voices with their sizes are left out there
        if (!NaturalVoice.IsAvailable)
        {
            SpeakVoiceBox.IsVisible = SpeakVoicePanel.IsVisible = SpeakVoiceInfo.IsVisible = false;
            if (SpeakVoiceBox.Parent is Panel parent && parent.Children.IndexOf(SpeakVoiceBox) is > 0 and var at && parent.Children[at - 1] is TextBlock label) label.IsVisible = false;
            return;
        }
        SpeakVoiceBox.ItemsSource = new[]
        {
            L("Windows-Stimme (technisch, ohne Download)"),
            L("Natürliche Stimme (Piper; lädt beim ersten Mal ca. 85 MB)"),
        };
        SpeakVoiceBox.SelectedIndex = _settings.SpeakVoice == "natural" ? 1 : 0;
        SpeakVoiceBox.SelectionChanged += (_, _) =>
        {
            _settings.SpeakVoice = SpeakVoiceBox.SelectedIndex == 1 ? "natural" : "windows";
            SaveSettings();
        };
        // one voice per language
        foreach (var lang in NaturalVoice.Voices.Select(v => v.Language).Distinct())
        {
            var voices = NaturalVoice.Voices.Where(v => v.Language == lang).ToArray();
            var name = CultureInfo.GetCultureInfo(lang).NativeName;
            var box = new ComboBox { MinWidth = 320, ItemsSource = voices.Select(v => $"{v.Name} · {v.License} · {v.SizeMb} MB").ToArray() };
            box.SelectedIndex = Math.Max(0, Array.IndexOf(voices, NaturalVoice.For(lang, _settings.SpeakVoiceIds.GetValueOrDefault(lang))));
            box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) { _settings.SpeakVoiceIds[lang] = voices[box.SelectedIndex].Id; SaveSettings(); } };
            SpeakVoicePanel.Children.Add(new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 10, Children = { new TextBlock { Text = char.ToUpper(name[0]) + name[1..], Width = 90, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }, box } });
        }
        SpeakVoiceInfo.Text = L("Piper läuft offline auf deinem Computer (nur Windows, 64 Bit). Jede Stimme wird beim ersten Benutzen geladen (60 bis 115 MB); alle sind frei lizenziert. Für andere Sprachen bleibt die Windows-Stimme.");
    }

    // ---- reading aloud ------------------------------------------------------------------------------------------------

    /// <summary>
    /// Reads from the chosen verse to the end of the chapter, or the whole chapter. <paramref name="only"/>: just these verses
    /// (the verse menu on several chosen verses reads those and stops).
    /// </summary>
    async Task ToggleSpeakAsync(IReadOnlyCollection<int>? only = null)
    {
        if (!OperatingSystem.IsWindows() && !AppPlatform.IsMobile) { StatusText.Text = L("Vorlesen ist derzeit nur unter Windows verfügbar."); SpeakBtn.IsChecked = false; return; }
        if (_speechMode) { StopSpeak(); return; }
        if (_curChapterData is null || TranslationBox.SelectedItem is not TranslationInfo t) { SpeakBtn.IsChecked = false; return; }
        await SpeakVersesAsync(only is { Count: > 0 } ? [.. _curChapterData.Verses.Where(x => only.Contains(x.Number))]
            : _selected is int v ? [.. _curChapterData.Verses.Where(x => x.Number >= v)] : _curChapterData.Verses, t, mainText: true);
    }

    /// <summary>Reads verses aloud in the voice of their translation. <paramref name="mainText"/>: they are verses of the main text (the others in a Bible study see which one is read).</summary>
    async Task SpeakVersesAsync(IReadOnlyList<Verse> verses, TranslationInfo t, bool mainText = false)
    {
        var text = string.Join(" ", verses.Select(x => x.Text));
        _speakVerses = mainText ? verses.Select(x => (x.Number, x.Text.Length + 1)).ToList() : []; _speakStartedAt = DateTime.UtcNow; _speakAbs = 0;   // which verse is read now (studying together)
        if (string.IsNullOrWhiteSpace(text)) { SpeakBtn.IsChecked = false; return; }
        StopAudio();
        StartReadAlong();
        var culture = CultureInfo.GetCultures(CultureTypes.NeutralCultures).FirstOrDefault(c => c.ThreeLetterISOLanguageName == t.Language || c.Name == t.Language);
        if (_settings.SpeakVoice == "natural" && NaturalVoice.IsAvailable)
        {
            if (NaturalVoice.For(culture?.TwoLetterISOLanguageName, _settings.SpeakVoiceIds.GetValueOrDefault(culture?.TwoLetterISOLanguageName ?? "")) is { } voice) { await SpeakNaturalAsync(text, voice); return; }
            StatusText.Text = L("Für {0} gibt es keine natürliche Stimme; es wird die Windows-Stimme genutzt.", LangLabel(t.LanguageName));
        }
        SpeakWindows(text, culture, t);
    }

    void SpeakWindows(string text, CultureInfo? culture, TranslationInfo t)
    {
        try
        {
            if (_speech is null)
            {
                _speech = new SpeechSynthesizer();
                _speech.SpeakCompleted += OnSpeakCompleted;
                _speech.SpeakProgress += (_, e) => { _speakAbs = _speakOffset + e.CharacterPosition; Avalonia.Threading.Dispatcher.UIThread.Post(ReadAlong); };
            }
            _speech.Rate = Math.Clamp(_settings.SpeakRate, -10, 10);
            if (culture is not null)
                try { _speech.SelectVoiceByHints(VoiceGender.NotSet, VoiceAge.NotSet, 0, culture); }
                catch (ArgumentException) { StatusText.Text = L("Keine Windows-Stimme für {0} installiert; es wird die Standardstimme genutzt.", LangLabel(t.LanguageName)); }
            _speakFull = text; _speakOffset = 0; _speakAbs = 0; _speakNatural = false;
            _speech.SpeakAsync(text);
            SpeakBtn.IsChecked = true;
            ShowBarMode(true); AudioBar.IsVisible = true;
        }
        catch (Exception ex) { StatusText.Text = L("Vorlesen nicht möglich: ") + NetError.Describe(ex); SpeakBtn.IsChecked = false; }
    }

    void OnSpeakCompleted(object? sender, SpeakCompletedEventArgs e) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        // the end of a reading that was stopped comes in when the next one may be speaking already: it must not take the bar (and the way to stop it) away
        if (_speakStopped > 0) { _speakStopped--; return; }
        if (_speakRestart)
        {
            // the speed changed: go on at the word where it was
            _speakRestart = false;
            _speakOffset = Math.Clamp(_speakAbs, 0, _speakFull.Length);
            _speech!.Rate = Math.Clamp(_settings.SpeakRate, -10, 10);
            if (_speakOffset < _speakFull.Length) { _speech.SpeakAsync(_speakFull[_speakOffset..]); return; }
        }
        if (_speakNatural) return;
        SpeakBtn.IsChecked = false;
        if (_speechMode) { AudioBar.IsVisible = false; _speechMode = false; LiveReadingSoon(); }
    });

    /// <summary>Several clicks on the speed buttons make one restart, after the last click.</summary>
    async void RestartSpeakSoon()
    {
        _speakRestartCts?.Cancel();
        var cts = _speakRestartCts = new CancellationTokenSource();
        try { await Task.Delay(500, cts.Token); } catch (TaskCanceledException) { return; }
        if (_speech is { State: SynthesizerState.Speaking }) { _speakRestart = true; _speech.SpeakAsyncCancelAll(); }
    }

    async Task SpeakNaturalAsync(string text, NaturalVoice.Voice voice)
    {
        _speakNatural = true;
        ShowBarMode(true); AudioBar.IsVisible = true; SpeakBtn.IsChecked = true;
        var cts = _voiceCts = new CancellationTokenSource();
        var ct = cts.Token;
        var dir = Path.Combine(_root, "cache", "voice", "tmp");
        try
        {
            if (!NaturalVoice.IsReady(_root, voice))
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("BibleStudy");
                await NaturalVoice.EnsureAsync(http, _root, voice, new Progress<string>(m => AudioTitle.Text = L("Natürliche Stimme wird geladen: {0}", m)), ct);
            }
            AudioTitle.Text = $"{L("Vorlesen")} · {voice.Name}";
            if (Directory.Exists(dir)) try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            Directory.CreateDirectory(dir);
            var chunks = NaturalVoice.Chunks(text);
            var starts = ChunkStarts(text, chunks);
            var ready = chunks.Select(_ => new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
            // the next pieces are made while one is played, so there is hardly a wait
            _ = Task.Run(async () =>
            {
                for (var i = 0; i < chunks.Count; i++)
                {
                    try
                    {
                        var wav = Path.Combine(dir, $"{i}.wav");
                        await NaturalVoice.SynthesizeAsync(_root, voice, chunks[i], wav, ct);
                        ready[i].TrySetResult(wav);
                    }
                    catch (Exception ex)
                    {
                        // only the piece being played is waited for; the others are cancelled so that no unobserved error is left
                        if (ex is OperationCanceledException) ready[i].TrySetCanceled(); else ready[i].TrySetException(ex);
                        for (var j = i + 1; j < ready.Length; j++) ready[j].TrySetCanceled();
                        return;
                    }
                }
            }, ct);
            for (var i = 0; i < chunks.Count; i++)
            {
                var wav = await ready[i].Task.WaitAsync(ct);
                _voice.SetSpeed(_settings.NaturalSpeed);
                if (!_voice.Play(wav)) throw new IOException(_voice.Error ?? "");
                while (true)
                {
                    await Task.Delay(100, ct);
                    _voice.Poll();
                    // where the voice is in the text: the piece, and how much of its recording has been played
                    _speakAbs = starts[i] + (_voice.Length > TimeSpan.Zero ? (int)(chunks[i].Length * Math.Clamp(_voice.Position / _voice.Length, 0, 1)) : 0);
                    if (_voice.State != AudioPlayer.PlayState.Playing) break;
                }
                try { File.Delete(wav); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or HttpRequestException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            StatusText.Text = L("Vorlesen nicht möglich: ") + NetError.Describe(ex);
        }
        finally
        {
            if (_voiceCts == cts)
            {
                _voiceCts = null; _voice.Stop();
                SpeakBtn.IsChecked = false; AudioBar.IsVisible = false; _speechMode = false; _speakNatural = false;
            }
        }
    }

    void StopSpeak()
    {
        if (!_speechMode) return;
        _speakRestart = false; _speakRestartCts?.Cancel();
        var c = _voiceCts; _voiceCts = null; c?.Cancel();
        _voice.Stop();
        // always, also when the voice says that it is not speaking: whoever presses stop must have silence
        if (_speech is { State: SynthesizerState.Speaking }) _speakStopped++;
        _speech?.SpeakAsyncCancelAll();
        SpeakBtn.IsChecked = false; AudioBar.IsVisible = false; _speechMode = false; _speakNatural = false;
        LiveReadingSoon();
    }
}
