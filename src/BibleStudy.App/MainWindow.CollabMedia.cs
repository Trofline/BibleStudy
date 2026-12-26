using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using BibleStudy.Core.Collab.Media;

namespace BibleStudy.App;

/// <summary>
/// Studying together with voice and camera: hold a button to talk (push to talk), switch the microphone on for a call, send a voice message,
/// switch the camera on. Sound goes as 40 ms pieces of 48 kHz (voice messages as 16 kHz μ-law), the camera as a video stream (H.264, see MainWindow.CollabVideo.cs;
/// single JPEG pictures when the FFmpeg there cannot make H.264); everything through the same
/// encrypted connections as the rest. Received sound is mixed and played only while "Hear the others" is on; nothing is recorded or saved,
/// except a voice message the person sends on purpose.
/// </summary>
public partial class MainWindow
{
    IDisposable? _mic, _speaker, _camera;
    readonly AudioMixer _mixer = new(AudioFormat.CallFrameSamples);   // plays at 48 kHz
    bool _callMic, _pttHeld, _camOn, _micOpening;
    readonly WrapPanel _videoTiles = new();
    readonly Dictionary<string, (Border Tile, Image Image, DateTime Last)> _tiles = [];
    readonly TextBlock _speaking = new() { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _mediaInfo = new() { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
    DispatcherTimer? _mediaTimer;
    Window? _bigVideo;
    UniformGrid? _bigGrid;
    double _myLevel;
    AudioPlayer? _voicePlayer;

    void InitMedia()
    {
        Ffmpeg.ToolsDir = FfmpegDownload.Dir(_root);
        _mixer.Volume = Math.Clamp(_settings.CollabVolume, 0, 200) / 100.0;
        if (_mediaTimer is not null) return;
        // the lines and the pictures take no room while they have nothing to show
        void HideEmpty(TextBlock t) => t.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) t.IsVisible = !string.IsNullOrEmpty(t.Text); };
        HideEmpty(_speaking); HideEmpty(_mediaInfo);
        _speaking.IsVisible = !string.IsNullOrEmpty(_speaking.Text); _mediaInfo.IsVisible = !string.IsNullOrEmpty(_mediaInfo.Text);
        _videoTiles.IsVisible = _videoTiles.Children.Count > 0;
        _videoTiles.Children.CollectionChanged += (_, _) => _videoTiles.IsVisible = _videoTiles.Children.Count > 0;
        _mediaTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _mediaTimer.Tick += (_, _) => UpdateSpeaking();
        _mediaTimer.Start();
    }

    // ---- the card --------------------------------------------------------------------------------------------------------

    Control BuildMediaBox()
    {
        InitMedia();
        Detach(_videoTiles); Detach(_speaking); Detach(_mediaInfo);
        if (AppPlatform.IsMobile && !PhoneCalls)   // Android shows the others' cameras and screens and plays voice messages; its own microphone and camera come later
        {
            var pinPhone = PinButton();
            return new StackPanel { Spacing = 8, Children = { _speaking, _videoTiles, new WrapPanel { Children = { pinPhone } }, _mediaInfo } };
        }
        // talking while held: a wide capsule, the quickest way to say something
        var ptt = new Button
        {
            Classes = { "ptt" },
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { new Icon { Data = MicShape, IconSize = 17, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = L("Gedrückt halten zum Sprechen"), VerticalAlignment = VerticalAlignment.Center } },
            },
        };
        Avalonia.Automation.AutomationProperties.SetName(ptt, L("Gedrückt halten zum Sprechen"));
        if (!AppPlatform.IsMobile) ToolTip.SetTip(ptt, L("Solange du drückst, hören dich die anderen (Leertaste geht auch, wenn der Knopf gewählt ist)."));   // (a phone has no keyboard, and a tip would cover the finger)
        void Hold(bool on) { ptt.Classes.Set("on", on); SetPtt(on); }
        ptt.AddHandler(PointerPressedEvent, (_, e) => { e.Pointer.Capture(ptt); Hold(true); }, handledEventsToo: true);
        ptt.AddHandler(PointerReleasedEvent, (_, _) => Hold(false), handledEventsToo: true);
        ptt.AddHandler(PointerCaptureLostEvent, (_, _) => Hold(false), handledEventsToo: true);
        ptt.KeyDown += (_, e) => { if (e.Key == Key.Space) { Hold(true); e.Handled = true; } };
        ptt.KeyUp += (_, e) => { if (e.Key == Key.Space) { Hold(false); e.Handled = true; } };

        // the four switches as round buttons with their name under them, filled while on (as in a FaceTime call)
        var call = _callBtn = CallButton(MicShape, L("Mikrofon"));
        ToolTip.SetTip(call, L("Wie ein Anruf: Die anderen hören dich, bis du es wieder ausschaltest. Mit Kopfhörern gibt es kein Echo."));
        call.Click += (_, _) => PanelCallClick();

        var cam = _camBtn = CallButton(CamShape, L("Kamera"));
        cam.Click += async (_, _) => { cam.IsEnabled = false; await PanelCameraClickAsync(); cam.IsEnabled = true; };
        RefreshMediaButtons();

        var screen = _screenBtn = CallButton(ScreenShape, L("Bildschirm"));
        ToolTip.SetTip(screen, L("Zeigt den anderen einen deiner Bildschirme, zum Beispiel ein Dokument oder eine Seite im Browser. Vorher wählst du, welchen."));
        screen.Click += async (_, _) => { screen.IsEnabled = false; await SetScreenAsync(!_screenOn); screen.IsEnabled = true; };
        RefreshScreenButton();

        var voice = CallButton(WaveShape, L("Sprachnachricht"));
        ToolTip.SetTip(voice, L("Antippen zum Aufnehmen, noch einmal zum Senden (höchstens 2 Minuten)."));
        voice.Click += async (_, _) => await ToggleVoiceMessageAsync();
        KeepLast(_voiceButtons, (voice, false));
        RefreshVoiceButtons();

        // the phone shares no screen (an iPhone allows that only to a separate screen-recording extension)
        var controls = AppPlatform.IsMobile
            ? new Avalonia.Controls.Primitives.UniformGrid { Columns = 3, Margin = new(0, 4, 0, 2), Children = { call, cam, voice } }
            : new Avalonia.Controls.Primitives.UniformGrid { Columns = 4, Margin = new(0, 4, 0, 2), Children = { call, cam, screen, voice } };

        // the pictures: hold them over the text while reading, or show them large (in a window of their own: not on the phone)
        var pin = PinButton();
        var pictures = new WrapPanel { ItemSpacing = 6, LineSpacing = 6, Children = { pin } };
        if (!AppPlatform.IsMobile)
        {
            var big = SoftPill(ExpandShape, L("Videos groß"));
            big.Click += (_, _) => ShowBigVideo();
            pictures.Children.Add(big);
        }

        // what one hears, and how loud: one grouped card
        var hear = SwitchRow(IcoSpeaker, L("Die anderen hören"), null, _settings.CollabHear, on => { _settings.CollabHear = on; SaveSettings(); if (!on) _mixer.ClearAll(); });
        var volumes = BuildVolumeBox();
        volumes.Margin = new(12, 8, 12, 10);

        // the devices, folded away (as a row that opens below itself)
        var devices = new StackPanel { Spacing = 6, Margin = new(12, 0, 12, 12), IsVisible = false };
        var chevron = new Icon { Data = Geo(IcoChevron), IconSize = 14, Opacity = 0.5, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = RelativePoint.Center };
        var devHead = new Grid { ColumnDefinitions = new("Auto,*,Auto"), Margin = new(12, 9) };
        devHead.Children.Add(IconBadge(IcoSliders, 26));
        var devTitle = new TextBlock { Text = AppPlatform.IsMobile ? L("Kamera wählen") : L("Mikrofon und Kamera wählen"), FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center, Margin = new(10, 0, 8, 0), TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(devTitle, 1); devHead.Children.Add(devTitle);
        Grid.SetColumn(chevron, 2); devHead.Children.Add(chevron);
        var devRow = new Button { Classes = { "listrow" }, Padding = new(0), Content = devHead };
        devRow.Click += async (_, _) =>
        {
            devices.IsVisible = !devices.IsVisible;
            chevron.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse(devices.IsVisible ? "rotate(90deg)" : "rotate(0deg)");
            if (devices.IsVisible) await FillDevicesAsync(devices);
        };

        return Section(L("Sprechen und Kamera"), IcoMic, new StackPanel
        {
            Spacing = 10,
            Children =
            {
                controls, ptt, _speaking, _mediaInfo, _videoTiles, pictures,
                Grouped(hear, volumes, new StackPanel { Children = { devRow, devices } }),
                new TextBlock { Text = L("Mit Kopfhörern klingt es am besten. Nichts wird aufgezeichnet, außer einer Sprachnachricht, die du selbst sendest."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
            },
        }, open: _callMic || _micMuted || _camOn || _camPaused || _screenOn || _tiles.Count > 0, key: "collab-media").Root;
    }

    async Task FillDevicesAsync(StackPanel to)
    {
        to.Children.Clear();
        List<MediaDevice> mics = [], cams = [];
        if (AppPlatform.IsMobile)
            // the phone: the front or the back camera (the microphone is the phone's own, or the headset's)
            cams = [new MediaDevice(L("Vordere Kamera"), "", true), new MediaDevice(L("Rückkamera"), BackCamera, true)];
        else
        {
            to.Children.Add(new TextBlock { Text = L("Suche Geräte …"), Classes = { "caption" } });
            try { mics = await MediaIO.MicrophonesAsync(); cams = await MediaIO.CamerasAsync(); } catch (Exception ex) { _mediaInfo.Text = ex.Message; }
            to.Children.Clear();
        }
        ComboBox Box(List<MediaDevice> list, string chosen, Action<string> save)
        {
            var box = new ComboBox { ItemsSource = new[] { L("Standard") }.Concat(list.Select(d => d.Name)).ToList(), HorizontalAlignment = HorizontalAlignment.Stretch };
            box.SelectedIndex = Math.Max(0, list.FindIndex(d => d.Name == chosen) + 1);
            box.SelectionChanged += (_, _) => { save(box.SelectedIndex <= 0 ? "" : list[box.SelectedIndex - 1].Name); SaveSettings(); };
            return box;
        }
        if (!AppPlatform.IsMobile)
        {
            to.Children.Add(new TextBlock { Text = L("Mikrofon"), FontWeight = FontWeight.SemiBold });
            to.Children.Add(Box(mics, _settings.CollabMic, v => _settings.CollabMic = v));
        }
        to.Children.Add(new TextBlock { Text = L("Kamera"), FontWeight = FontWeight.SemiBold });
        if (AppPlatform.IsMobile)
        {
            var side = new ComboBox { ItemsSource = cams.Select(c => c.Name).ToList(), SelectedIndex = _settings.CollabCamera == BackCamera ? 1 : 0, HorizontalAlignment = HorizontalAlignment.Stretch };
            side.SelectionChanged += async (_, _) =>
            {
                _settings.CollabCamera = side.SelectedIndex == 1 ? BackCamera : "";
                SaveSettings();
                if (_camOn && _camera is not null) { await SetCameraAsync(false); await SetCameraAsync(true); }   // turns at once
            };
            to.Children.Add(side);
        }
        if (cams.Count > 0)
        {
            if (!AppPlatform.IsMobile) to.Children.Add(Box(cams, _settings.CollabCamera, v => _settings.CollabCamera = v));
            var quality = new ComboBox
            {
                ItemsSource = new[] { L("Bildqualität: niedrig (für langsames Internet)"), L("Bildqualität: mittel"), L("Bildqualität: HD (720p)"), L("Bildqualität: Full HD (1080p)") },
                SelectedIndex = Math.Clamp(_settings.CollabCameraQuality, 0, 3), HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            var fps = new ComboBox
            {
                ItemsSource = new[] { L("30 Bilder pro Sekunde"), L("60 Bilder pro Sekunde (flüssiger)") },
                SelectedIndex = _settings.CollabCameraFps >= 60 ? 1 : 0, HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            async Task Apply()
            {
                _settings.CollabCameraQuality = Math.Max(0, quality.SelectedIndex);
                _settings.CollabCameraFps = fps.SelectedIndex == 1 ? 60 : 30;
                SaveSettings();
                if (_camOn && _camera is not null) { await SetCameraAsync(false); await SetCameraAsync(true); }   // takes effect at once
            }
            quality.SelectionChanged += async (_, _) => await Apply();
            fps.SelectionChanged += async (_, _) => await Apply();
            to.Children.Add(quality);
            to.Children.Add(fps);
            to.Children.Add(new TextBlock { Text = L("Ruckelt das Bild oder kommt es spät an, wähle eine niedrigere Qualität. Jede Person mit Kamera braucht zum Senden etwa: HD 2,5 Mbit/s, Full HD 5 Mbit/s, mit 60 Bildern pro Sekunde die Hälfte mehr. Die anderen brauchen ebenso viel zum Empfangen."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
        }
        else to.Children.Add(new TextBlock { Text = Ffmpeg.Find() is null ? FfmpegHint() : L("Keine Kamera gefunden."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
    }

    string FfmpegHint() => OperatingSystem.IsWindows()
        ? L("Für die Kamera braucht BibleStudy das kostenlose FFmpeg. Lade es im Download-Manager unter „Kamera und Ton“ herunter.")
        : OperatingSystem.IsMacOS() ? L("Für Ton und Kamera braucht BibleStudy das kostenlose FFmpeg. Installiere es im Terminal mit „brew install ffmpeg“.")
        : L("Für Ton und Kamera braucht BibleStudy das kostenlose FFmpeg. Installiere es mit der Paketverwaltung, zum Beispiel „sudo apt install ffmpeg“.");

    async Task<MediaDevice?> PickAsync(bool video)
    {
        var list = video ? await MediaIO.CamerasAsync() : await MediaIO.MicrophonesAsync();
        var chosen = video ? _settings.CollabCamera : _settings.CollabMic;
        return list.FirstOrDefault(d => d.Name == chosen) ?? list.FirstOrDefault();
    }

    // ---- microphone ------------------------------------------------------------------------------------------------------

    void SetPtt(bool on) { if (_pttHeld == on) return; _pttHeld = on; UpdateMic(); }

    /// <summary>The microphone runs while it is needed: talking button held, call on, or a voice message being recorded.</summary>
    async void UpdateMic()
    {
        var need = CollabOpen && (_pttHeld || _callMic);
        if (need && _mic is null)
        {
#if IOS
            if (_micOpening) return;
            _micOpening = true;
            try
            {
                var m = await IosCallAudio.StartMicrophoneAsync(OnMicPiece);
                // asked for the permission meanwhile, or let go of the button: only kept while still needed
                if (_mic is null && CollabOpen && (_pttHeld || _callMic)) { _mic = m; _mediaInfo.Text = ""; } else m.Dispose();
            }
            catch (InvalidOperationException ex) { _mediaInfo.Text = ex.Message; _callMic = false; RefreshMediaButtons(); }
            catch (Exception ex) { _mediaInfo.Text = L("Das Mikrofon ließ sich nicht öffnen: {0}", NetError.Describe(ex)); }
            finally { _micOpening = false; }
#else
            if (MediaIO.SoundNeedsFfmpeg && Ffmpeg.Find() is null) { _mediaInfo.Text = FfmpegHint(); return; }
            try { var device = await PickAsync(false); _mic ??= MediaIO.StartMicrophone(device, OnMicPiece, AudioFormat.CallRate); _mediaInfo.Text = ""; }
            catch (Exception ex) { _mediaInfo.Text = L("Das Mikrofon ließ sich nicht öffnen: {0}", NetError.Describe(ex)); }
            // let go of the button (or left) while the device was looked for: the microphone does not stay open
            if (_mic is not null && !(CollabOpen && (_pttHeld || _callMic))) { _mic.Dispose(); _mic = null; _myLevel = 0; }
#endif
        }
        else if (!need && _mic is not null) { _mic.Dispose(); _mic = null; _myLevel = 0; }
        UpdateSpeaking();
    }

    /// <summary>Every 40 ms of the microphone (on a background thread): into the voice message, and to the others while talking.</summary>
    void OnMicPiece(short[] pcm)
    {
        pcm = MuLaw.Scale(pcm, MicGain);
        _myLevel = MuLaw.Level(pcm);
        if ((_pttHeld || _callMic) && _group is { Any: true } g)
            try { g.Send(new { t = "a2", d = Convert.ToBase64String(MuLaw.ToBytes(pcm)) }); } catch { }   // 48 kHz, 16 bit: the full voice
    }

    static string Duration(int secs) => $"{secs / 60}:{secs % 60:00}";

    /// <summary>A voice message in the chat with a button to play it.</summary>
    void ShowVoiceMessage(string who, string name, byte[] mulaw, bool mine)
    {
        var secs = int.TryParse(name, out var s) ? Math.Clamp(s, 0, 600) : mulaw.Length / AudioFormat.Rate;
        var play = new Button { Content = L("▶ Abspielen"), Classes = { "tool" }, Width = double.NaN, Padding = new(10, 0), HorizontalAlignment = HorizontalAlignment.Left };
        play.Click += (_, _) =>
        {
            if (OperatingSystem.IsAndroid())
            {
                // Android plays files: the message as a WAV file in the temporary folder
                var wav = Path.Combine(Path.GetTempPath(), "bs_voice.wav");
                try { Wav.Write(wav, MuLaw.Decode(mulaw)); (_voicePlayer ??= new AudioPlayer()).Play(wav); } catch (Exception ex) { _mediaInfo.Text = ex.Message; }
            }
            else if (EnsureSpeaker()) _mixer.Add("vm" + Guid.NewGuid().ToString("N"), AudioFormat.Up3(MuLaw.Decode(mulaw)));
        };
        var card = Card(new StackPanel
        {
            Spacing = 4,
            Children = { new TextBlock { Text = L("{0}: Sprachnachricht ({1})", who, Duration(secs)), FontWeight = FontWeight.SemiBold }, play },
        });
        card.HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        AddCollabItem(card);
        _meeting.Add((DateTime.Now, who, L("Sprachnachricht ({0})", Duration(secs))));
        if (!mine) NotifyChat(L("Sprachnachricht ({0})", Duration(secs)));
    }

    // ---- speaker ---------------------------------------------------------------------------------------------------------

    bool EnsureSpeaker()
    {
        if (_speaker is not null) return true;
#if IOS
        try { _speaker = IosCallAudio.StartSpeaker(_mixer.Next); return true; }
#else
        if (MediaIO.SoundNeedsFfmpeg && Ffmpeg.Find() is null) { _mediaInfo.Text = FfmpegHint(); return false; }
        try { _speaker = MediaIO.StartSpeaker(_mixer.Next, AudioFormat.CallRate); return true; }
#endif
        catch (Exception ex) { _mediaInfo.Text = L("Der Lautsprecher ließ sich nicht öffnen: {0}", NetError.Describe(ex)); return false; }
    }

    const int MaxPicture = 400_000;   // one camera picture (the picture-by-picture way); an HD picture is about 60 to 150 KB
    volatile byte[]? _ownFrame;
    int _ownFramePosted;

    // ---- camera ----------------------------------------------------------------------------------------------------------

    async Task SetCameraAsync(bool on)
    {
        if (on == _camOn) return;
        if (!on) { _camera?.Dispose(); _camera = null; _camOn = false; CollabSend(new { t = "vf", off = true }); RemoveTile("me"); return; }
        try
        {
            _camOn = true;   // while it opens: a second tap does not start it twice
            var quality = CameraQuality.Of(_settings.CollabCameraQuality, _settings.CollabCameraFps);
            var camera = await OpenCameraAsync(quality);
            if (camera is null) { _camOn = false; return; }
            if (!_camOn || _camera is not null) { camera.Dispose(); return; }   // switched off (or left) while it opened; or off and on again, and the other one was quicker
            _camera = camera;
            _mediaInfo.Text = "";
        }
        catch (InvalidOperationException ex) when (AppPlatform.IsMobile) { _camOn = false; _mediaInfo.Text = ex.Message; }   // no permission, no camera: said in full
        catch (Exception ex) { _camOn = false; _mediaInfo.Text = L("Die Kamera ließ sich nicht öffnen: {0}", NetError.Describe(ex)); }
    }

    /// <summary>The setting value of the phone's back camera (empty: the front one, which shows the face).</summary>
    const string BackCamera = "back";

    /// <summary>The phone's microphone and camera work here (the iPhone; Android still only shows and plays what the others send).</summary>
    static bool PhoneCalls => !OperatingSystem.IsAndroid();

    /// <summary>Opens the camera as a video stream: the iPhone's own camera and encoder, or FFmpeg on a computer (null with the reason shown).</summary>
    async Task<IDisposable?> OpenCameraAsync(CameraQuality quality)
    {
#if IOS
        return await IosCamera.StartAsync(_settings.CollabCamera == BackCamera, quality, OnOwnVideoUnit);
#else
        if (Ffmpeg.Find() is null) { _mediaInfo.Text = FfmpegHint(); return null; }
        var cam = await PickAsync(true);
        if (cam is null) { _mediaInfo.Text = L("Keine Kamera gefunden."); return null; }
        var h264 = await Task.Run(Ffmpeg.CanH264);
        return await MediaIO.StartCameraAsync(cam, quality, h264 ? OnOwnVideoUnit : OnOwnJpeg, h264);
#endif
    }

    /// <summary>A picture of the own video stream (on a background thread): to the others, and into the own preview (decoded small, so it shows what the others see).</summary>
    void OnOwnVideoUnit(byte[] au)
    {
        if (au.Length > MaxVideoUnit || !_camOn) return;
        var d = Convert.ToBase64String(au);
        if (_group is { Any: true } g)
            try { g.Send(H264.IsKeyframe(au) ? new { t = "vc", k = 1, d } : (object)new { t = "vc", d }); } catch { }
        VideoInOf("me", 640).Decoder?.Push(au);
    }

    void OnOwnJpeg(byte[] jpeg)
    {
        if (jpeg.Length > MaxPicture) return;
        if (_group is { Any: true } g) try { g.Send(new { t = "vf", d = Convert.ToBase64String(jpeg) }); } catch { }
        _ownFrame = jpeg;
        if (Interlocked.Exchange(ref _ownFramePosted, 1) == 0)   // only the newest picture is shown: a busy screen never falls behind
            OnUi(() => { Interlocked.Exchange(ref _ownFramePosted, 0); if (_ownFrame is { } f && _camOn) ShowFrame("me", L("Du"), PeopleInkOf(null), f); });
    }

    Color PeopleInkOf(CollabPerson? p) => p?.Ink ?? Color.Parse("#30A46C");

    void ShowFrame(string id, string name, Color ink, byte[] jpeg)
    {
        Bitmap bmp;
        try { using var ms = new MemoryStream(jpeg); bmp = new Bitmap(ms); } catch { return; }
        ShowPicture(id, name, ink, bmp);
    }

    /// <summary>Shows a picture in the person's tile, the field and the large window. A JPEG picture belongs to the tile (and goes with the next
    /// one); the bitmaps of a video stream belong to its decoder (<see cref="VideoSurface"/>).</summary>
    void ShowPicture(string id, string name, Color ink, Bitmap bmp)
    {
        if (!_tiles.TryGetValue(id, out var t))
        {
            var image = new Image { Width = 160, Height = 120, Stretch = IsScreenTile(id) ? Stretch.Uniform : Stretch.UniformToFill };
            var tile = new Border
            {
                Tag = id, CornerRadius = new(8), ClipToBounds = true, Margin = new(0, 0, 6, 6), BorderThickness = new(2), BorderBrush = new SolidColorBrush(ink), Background = Brushes.Black,
                Child = new Grid { Children = { image, TileLabel(name, ink, 11), TilePin(id) } },
            };
            t = (tile, image, DateTime.UtcNow);
            _videoTiles.Children.Add(tile);
            AnimateIn(tile, 0, 6);
        }
        var old = t.Image.Source as Bitmap;
        t.Image.Source = bmp;
        _tiles[id] = (t.Tile, t.Image, DateTime.UtcNow);
        _tileInfo[id] = (name, ink);
        UpdateBigVideo(id, name, ink, bmp);
        UpdateDock(id, bmp);
        if (old is not null && old is not WriteableBitmap && old != bmp) old.Dispose();
    }

    void RemoveTile(string id)
    {
        if (_bigGrid?.Children.FirstOrDefault(c => c.Tag as string == id) is { } b) _bigGrid.Children.Remove(b);
        _tileInfo.Remove(id);
        if (_tiles.Remove(id, out var t))
        {
            _videoTiles.Children.Remove(t.Tile); RefreshDock();   // the field no longer shows it before the picture goes
            if (t.Image.Source is Bitmap shown and not WriteableBitmap) shown.Dispose();
        }
        StopVideoIn(id);
    }

    // ---- the line "who speaks" and old pictures ----------------------------------------------------------------------------

    void UpdateSpeaking()
    {
        var names = _mixer.Active.Select(id => _people.TryGetValue(id, out var p) ? p.Name : null).OfType<string>().ToList();
        if (_mic is not null && (_pttHeld || _callMic) && _myLevel > 0.03) names.Insert(0, L("Du"));
        _speaking.Text = names.Count > 0 ? L("Es spricht: {0}", string.Join(", ", names))
            : _voiceRecording is not null ? L("Aufnahme läuft … {0}", Duration((int)(DateTime.UtcNow - _recStart).TotalSeconds))
            : _callMic ? L("Dein Mikrofon ist an.") : _micMuted ? L("Dein Mikrofon ist stummgeschaltet.") : "";
        foreach (var (id, t) in _tiles.ToList())
            if (id != "me" && (DateTime.UtcNow - t.Last).TotalSeconds > 5) RemoveTile(id);   // the camera of someone who left or stopped
        ShowWhoSpeaks();
        if (!CollabOpen && (_mic is not null || _camOn || _screenOn || _speaker is not null || _voiceRecording is not null)) StopMedia();
    }

    void StopMedia()
    {
        _pttHeld = false; _callMic = false; _micMuted = false; _camPaused = false;
        CancelVoiceMessage();
        _screen?.Dispose(); _screen = null; _screenOn = false; _sharedScreen = null;
        HideShareMarks();
        _mic?.Dispose(); _mic = null;
        _camera?.Dispose(); _camera = null; _camOn = false;
        _speaker?.Dispose(); _speaker = null;
        _mixer.ClearAll();
        foreach (var id in _tiles.Keys.ToList()) RemoveTile(id);
        List<string> decoding;
        lock (_videoIn) decoding = [.. _videoIn.Keys];
        foreach (var id in decoding) StopVideoIn(id);
    }

    // ---- receiving --------------------------------------------------------------------------------------------------------

    bool HandleCollabMedia(string type, JsonElement root)
    {
        var p = _from!;
        switch (type)
        {
            case "au":
            {
                if (OperatingSystem.IsAndroid() || !_settings.CollabHear || !root.TryGetProperty("d", out var d) || d.ValueKind != JsonValueKind.String) return true;
                byte[] data;
                try { data = Convert.FromBase64String(d.GetString()!); } catch (FormatException) { return true; }
                if (data.Length is 0 or > 4 * AudioFormat.FrameSamples) return true;
                if (EnsureSpeaker()) _mixer.Add(p.Id, AudioFormat.Up3(MuLaw.Decode(data)));   // an older version: 16 kHz μ-law
                return true;
            }
            case "a2":
            {
                if (OperatingSystem.IsAndroid() || !_settings.CollabHear || !root.TryGetProperty("d", out var d) || d.ValueKind != JsonValueKind.String) return true;
                byte[] data;
                try { data = Convert.FromBase64String(d.GetString()!); } catch (FormatException) { return true; }
                if (data.Length is < 2 or > 4 * AudioFormat.CallFrameSamples * 2) return true;
                if (EnsureSpeaker()) _mixer.Add(p.Id, MuLaw.FromBytes(data));
                return true;
            }
            case "vf":
            {
                if (root.TryGetProperty("off", out var off) && off.ValueKind == JsonValueKind.True) { RemoveTile(p.Id); return true; }
                if (!root.TryGetProperty("d", out var d) || d.ValueKind != JsonValueKind.String) return true;
                byte[] jpeg;
                try { jpeg = Convert.FromBase64String(d.GetString()!); } catch (FormatException) { return true; }
                if (jpeg.Length is < 4 or > MaxPicture || jpeg[0] != 0xFF || jpeg[1] != 0xD8) return true;   // only a JPEG picture
                ShowFrame(p.Id, p.Name, p.Ink, jpeg);
                return true;
            }
        }
        return false;
    }
}
