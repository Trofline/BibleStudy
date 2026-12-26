using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core.Collab;
using BibleStudy.Core.Collab.Media;

namespace BibleStudy.App;

/// <summary>
/// Sound while studying together: how loud the own microphone is sent, how loud the others play (all of them and each one alone), a
/// loudspeaker sign beside whoever speaks right now, and voice messages, recorded with the microphone button in the chat or in the panel
/// (on the computer and on the phones alike). Also the screen of a computer shared as a video stream.
/// </summary>
public partial class MainWindow
{
    VoiceRecording? _voiceRecording;
    bool _voiceStarting;
    DateTime _recStart;
    DispatcherTimer? _recTimer;
    readonly List<(Button Button, bool Small)> _voiceButtons = [];
    Button? _chatVoice, _chatVoiceCancel;
    readonly Dictionary<string, Control> _speakerMarks = [];
    HashSet<string> _speakingNow = [];
    IDisposable? _screen;
    bool _screenOn;
    Button? _screenBtn;

    static readonly Geometry SpeakerShape = Geometry.Parse("M11 5L6 9H2v6h4l5 4z M15.5 8.5a5 5 0 0 1 0 7 M19 5a10 10 0 0 1 0 14");
    static readonly Geometry MicShape = Geometry.Parse("M9 5a3 3 0 0 1 6 0v6a3 3 0 0 1-6 0z M5 10v1a7 7 0 0 0 14 0v-1 M12 18v3");
    static readonly Geometry PinShape = Geometry.Parse("M12 17v5 M9 10.8V4h6v6.8l3 3.2H6z");

    double MicGain => Math.Clamp(_settings.CollabMicGain, 0, 300) / 100.0;

    // ---- how loud --------------------------------------------------------------------------------------------------------------

    /// <summary>Two sliders: the others (everything that plays here) and the own microphone, with a small meter that shows how loud it goes out.</summary>
    Control BuildVolumeBox()
    {
        var others = Percent(L("Lautstärke der anderen"), _settings.CollabVolume, 200, v =>
        {
            _settings.CollabVolume = v; _mixer.Volume = v / 100.0; SaveSettings();
        });
        ToolTip.SetTip(others, L("Wie laut du alle anderen und Sprachnachrichten hörst. Einzelne Personen stellst du in der Liste oben ein."));
        var meter = new ProgressBar { Minimum = 0, Maximum = 1, Height = 6, MinHeight = 6, Margin = new(0, 2, 0, 0) };
        var mic = Percent(L("Lautstärke meines Mikrofons"), _settings.CollabMicGain, 300, v => { _settings.CollabMicGain = v; SaveSettings(); });
        ToolTip.SetTip(mic, L("So laut hören dich die anderen. Hören sie dich zu leise, schiebe nach rechts; rauscht oder übersteuert es, nach links."));
        var hint = new TextBlock { Text = L("Der Balken zeigt, wie laut du gerade bei den anderen ankommst (nur, wenn dein Mikrofon an ist)."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        var box = new StackPanel { Spacing = 4, Children = { others, mic, meter, hint } };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => meter.Value = _mic is null ? 0 : Math.Min(1, Math.Sqrt(_myLevel * 5));
        box.AttachedToVisualTree += (_, _) => timer.Start();
        box.DetachedFromVisualTree += (_, _) => timer.Stop();
        return box;
    }

    /// <summary>A slider from 0 to <paramref name="max"/> percent with its name and the value beside it.</summary>
    static Control Percent(string label, int value, int max, Action<int> changed)
    {
        var shown = new TextBlock { Text = $"{value} %", Classes = { "caption" }, MinWidth = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider { Minimum = 0, Maximum = max, Value = Math.Clamp(value, 0, max), SmallChange = 5, LargeChange = 25, TickFrequency = 5, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        slider.ValueChanged += (_, e) => { var v = (int)Math.Round(e.NewValue); shown.Text = $"{v} %"; changed(v); };
        Avalonia.Automation.AutomationProperties.SetName(slider, label);
        var name = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 8, 0) };
        var head = new DockPanel();
        DockPanel.SetDock(shown, Dock.Right);
        head.Children.Add(shown); head.Children.Add(name);
        return new StackPanel { Spacing = 0, Children = { head, slider } };
    }

    /// <summary>How loud one person plays (kept by their lasting id, so it stays the next time).</summary>
    Control PersonVolume(CollabPerson p)
    {
        var v = _settings.CollabPeopleVolume.TryGetValue(p.Id, out var kept) ? Math.Clamp(kept, 0, 200) : 100;
        _mixer.SetGain(p.Id, v / 100.0);
        var id = p.Id;
        // one quiet line: a loudspeaker, the slider, the value (no word needed beside the person's name)
        var shown = new TextBlock { Text = $"{v} %", Classes = { "caption" }, MinWidth = 40, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider { Minimum = 0, Maximum = 200, Value = v, SmallChange = 5, LargeChange = 25, TickFrequency = 5, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, Margin = new(8, -6, 0, -6) };
        Avalonia.Automation.AutomationProperties.SetName(slider, L("Lautstärke"));
        slider.ValueChanged += (_, e) =>
        {
            var nv = (int)Math.Round(e.NewValue); shown.Text = $"{nv} %";
            if (nv == 100) _settings.CollabPeopleVolume.Remove(id); else _settings.CollabPeopleVolume[id] = nv;
            _mixer.SetGain(id, nv / 100.0);
            SaveSettings();
        };
        var icon = new Icon { Data = SpeakerShape, IconSize = 15, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 };
        var line = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left); DockPanel.SetDock(shown, Dock.Right);
        line.Children.Add(icon); line.Children.Add(shown); line.Children.Add(slider);
        ToolTip.SetTip(line, L("Nur wie laut du {0} hörst. Bei 0 % ist die Person für dich stumm.", p.Name));
        return line;
    }

    // ---- who speaks ---------------------------------------------------------------------------------------------------------------

    /// <summary>A loudspeaker beside a name, shown while that person speaks.</summary>
    Control SpeakerMark(string id, Color ink)
    {
        var icon = new Icon { Data = SpeakerShape, IconSize = 15, VerticalAlignment = VerticalAlignment.Center, IsVisible = _speakingNow.Contains(id) };
        TextElement.SetForeground(icon, new SolidColorBrush(ink));
        ToolTip.SetTip(icon, L("spricht gerade"));
        _speakerMarks[id] = icon;
        return icon;
    }

    /// <summary>Who is heard right now: their loudspeaker shows in the list, their picture gets a glowing frame (every 200 ms).</summary>
    void ShowWhoSpeaks()
    {
        var now = _mixer.Active.Where(_people.ContainsKey).ToHashSet();
        if (_mic is not null && (_pttHeld || _callMic) && _myLevel > 0.03) now.Add("me");
        if (now.SetEquals(_speakingNow)) return;
        _speakingNow = now;
        foreach (var (id, mark) in _speakerMarks) mark.IsVisible = now.Contains(id);
        foreach (var box in AllVideoBoxes()) MarkSpeaking(box, now.Contains(box.Tag as string ?? ""));
    }

    IEnumerable<Border> AllVideoBoxes() =>
        _tiles.Values.Select(t => t.Tile)
            .Concat(_dockTiles?.Children.OfType<Border>() ?? [])
            .Concat(_bigGrid?.Children.OfType<Border>() ?? []);

    /// <summary>The name on a picture, with a loudspeaker in front while the person speaks.</summary>
    static Border TileLabel(string name, Color ink, double size)
    {
        var icon = new Icon { Data = SpeakerShape, IconSize = size + 2, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        TextElement.SetForeground(icon, Brushes.White);
        return new Border
        {
            Background = new SolidColorBrush(ink), CornerRadius = new(4), Padding = new(5, 1), Margin = new(4),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { icon, new TextBlock { Text = name, Foreground = Brushes.White, FontSize = size, VerticalAlignment = VerticalAlignment.Center } } },
        };
    }

    static void MarkSpeaking(Border box, bool on)
    {
        if (box.Child is not Grid g) return;
        var label = g.Children.OfType<Border>().FirstOrDefault(b => b.Child is StackPanel);
        if (label?.Child is StackPanel sp && sp.Children.Count > 0) sp.Children[0].IsVisible = on;
        var ink = (box.BorderBrush as ISolidColorBrush)?.Color ?? Colors.Green;
        box.BorderThickness = new(on ? 3 : 2);
        box.BoxShadow = on ? new BoxShadows(new BoxShadow { Blur = 14, Spread = 1, Color = Color.FromArgb(200, ink.R, ink.G, ink.B) }) : default;
    }

    // ---- voice messages ---------------------------------------------------------------------------------------------------------

    /// <summary>The microphone button of the chat: tap to record, tap again to send; the little ✕ beside it throws the recording away.</summary>
    Control VoiceMessageButtons()
    {
        var rec = new Button { Margin = new(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Stretch, MinWidth = 0, Padding = new(10, 0) };
        ToolTip.SetTip(rec, L("Sprachnachricht: antippen zum Aufnehmen, noch einmal zum Senden (höchstens 2 Minuten)."));
        rec.Click += async (_, _) => await ToggleVoiceMessageAsync();
        _chatVoice = rec;   // the chat tile is made once
        var cancel = new Button { Content = "✕", Classes = { "ghost" }, Margin = new(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Stretch, MinWidth = 0, Padding = new(8, 0) };
        ToolTip.SetTip(cancel, L("Aufnahme verwerfen"));
        cancel.Click += (_, _) => CancelVoiceMessage();
        _chatVoiceCancel = cancel;
        RefreshVoiceButtons();
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { cancel, rec } };
    }

    /// <summary>Remembers a button of a page that is built anew now and then: only the newest few, the older ones are gone from the screen.</summary>
    static void KeepLast<T>(List<T> list, T item, int keep = 4) { list.Add(item); if (list.Count > keep) list.RemoveRange(0, list.Count - keep); }

    void RefreshVoiceButtons()
    {
        var on = _voiceRecording is not null;
        var time = on ? Duration((int)(DateTime.UtcNow - _recStart).TotalSeconds) : "";
        foreach (var (b, small) in _chatVoice is { } cv ? _voiceButtons.Append((cv, true)) : _voiceButtons)
        {
            if (!small) { SetCall(b, on, on ? L("Senden") + " " + time : L("Sprachnachricht"), on ? L("■ Senden") : L("Sprachnachricht"), on ? StopShape : WaveShape, rec: on); continue; }
            b.Classes.Set("primary", on);
            if (small)
            {
                var icon = new Icon { Data = MicShape, IconSize = 16, VerticalAlignment = VerticalAlignment.Center };
                b.Content = on ? new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { new TextBlock { Text = "■", VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = time, VerticalAlignment = VerticalAlignment.Center } } } : icon;
            }
        }
        if (_chatVoiceCancel is { } c) c.IsVisible = on;
    }

    async Task ToggleVoiceMessageAsync()
    {
        if (_voiceRecording is { } running)
        {
            _voiceRecording = null; StopRecTimer();
            RefreshVoiceButtons();
            var pcm = await Task.Run(running.Stop);
            await SendVoiceMessageAsync(pcm);
            return;
        }
        if (_voiceStarting) return;   // a second tap while the microphone opens: two recordings would run, one of them for ever
        _voiceStarting = true;
        try
        {
            var mic = AppPlatform.IsMobile ? null : await PickAsync(false);
            _voiceRecording = await VoiceRecorder.StartAsync(120, mic);
            _recStart = DateTime.UtcNow;
            _recTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _recTimer.Tick += async (_, _) =>
            {
                if (_voiceRecording is null) { StopRecTimer(); return; }
                RefreshVoiceButtons();
                if ((DateTime.UtcNow - _recStart).TotalSeconds >= 120) await ToggleVoiceMessageAsync();   // at most 2 minutes: then it is sent
            };
            _recTimer.Start();
        }
        catch (Exception ex) { _voiceRecording = null; _mediaInfo.Text = ex.Message; AddCollabLog(ex.Message, system: true); }
        finally { _voiceStarting = false; }
        RefreshVoiceButtons();
        UpdateSpeaking();
    }

    void CancelVoiceMessage()
    {
        var r = _voiceRecording; _voiceRecording = null; StopRecTimer();
        try { r?.Stop(); } catch { /* the device is gone */ }
        RefreshVoiceButtons();
    }

    void StopRecTimer() { _recTimer?.Stop(); _recTimer = null; }

    /// <summary>Sends a recording (16 kHz) as a voice message: 16 kHz μ-law, as every version plays it.</summary>
    async Task SendVoiceMessageAsync(short[] pcm)
    {
        UpdateSpeaking();
        if (pcm.Length < AudioFormat.Rate / 4) return;   // a tap by mistake
        var data = MuLaw.Encode(MuLaw.Scale(pcm, MicGain));
        var secs = (pcm.Length + AudioFormat.Rate / 2) / AudioFormat.Rate;
        ShowVoiceMessage(_settings.CollabName, secs.ToString(), data, true);
        await SendBlobAsync("voice", secs.ToString(), data, L("Sprachnachricht gesendet ({0})", Duration(secs)));
    }

    // ---- the screen --------------------------------------------------------------------------------------------------------------

    static string ScreenTile(string id) => id + "/s";
    static bool IsScreenTile(string id) => id.EndsWith("/s", StringComparison.Ordinal);
    static string PersonOfTile(string id) => IsScreenTile(id) ? id[..^2] : id;

    async Task SetScreenAsync(bool on)
    {
        if (on == _screenOn) return;
        if (!on)
        {
            _screen?.Dispose(); _screen = null; _screenOn = false; _sharedScreen = null;
            HideShareMarks();
            CollabSend(new { t = "vs", off = true });
            _mediaInfo.Text = "";
            RefreshScreenButton();
            return;
        }
        if (Ffmpeg.Find() is null) { _mediaInfo.Text = FfmpegHint(); return; }
        if (!await Task.Run(Ffmpeg.CanH264)) { _mediaInfo.Text = L("Dieses FFmpeg kann kein H.264. Lade FFmpeg im Download-Manager unter „Kamera und Ton“ neu herunter."); return; }
        // first the choice: which screen (with a picture of each), nothing goes out before
        if (await PickScreenAsync() is not { } pick) return;
        if (_screenOn) return;   // started from somewhere else while the choice was open
        _screenOn = true;   // while it starts: a second tap does not start it twice
        RefreshScreenButton();
        try
        {
            var s = await MediaIO.StartScreenAsync(OnOwnScreenUnit, pick.Source, OnScreenEnded);
            if (!_screenOn || _screen is not null) { s.Dispose(); return; }   // switched off (or left) while it started
            _screen = s; _sharedScreen = pick.Source; _sharedName = pick.Name;
            _mediaInfo.Text = SharingText();
            ShowShareMarks();
        }
        catch (Exception ex) { _screenOn = false; _mediaInfo.Text = L("Der Bildschirm ließ sich nicht teilen: {0}", NetError.Describe(ex)); }
        RefreshScreenButton();
    }

    void RefreshScreenButton()
    {
        if (_screenBtn is not { } b) return;
        SetCall(b, _screenOn, L("Bildschirm"), _screenOn ? L("Bildschirm nicht mehr teilen") : L("Bildschirm teilen"));
    }

    /// <summary>A picture of the own screen (on a background thread): only to the others, the own screen needs no preview.</summary>
    void OnOwnScreenUnit(byte[] au)
    {
        if (au.Length > MaxVideoUnit || !_screenOn) return;
        var d = Convert.ToBase64String(au);
        if (_group is { Any: true } g)
            try { g.Send(H264.IsKeyframe(au) ? new { t = "vs", k = 1, d } : (object)new { t = "vs", d }); } catch { }
    }

    /// <summary>A picture of someone's screen, straight from the connection: its own decoder and tile, beside the person's camera.</summary>
    void OnScreenUnit(ICollabLink link, string fid, string fn, string raw)
    {
        if (raw.Contains("\"off\":true", StringComparison.Ordinal)) { OnUi(() => RemoveTile(ScreenTile(fid))); return; }
        OnVideoUnit(link, fid, fn, raw, ScreenTile(fid));
    }
}
