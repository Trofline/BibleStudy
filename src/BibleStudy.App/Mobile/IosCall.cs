#if IOS
using System.Runtime.InteropServices;
using AVFoundation;
using BibleStudy.Core.Collab.Media;
using CoreFoundation;
using CoreMedia;
using CoreVideo;
using Foundation;
using UIKit;
using VideoToolbox;

namespace BibleStudy.App;

/// <summary>
/// The iPhone in a call: one audio engine (AVAudioEngine) plays the others and, while the microphone is on, records the own voice, with the
/// phone's echo cancellation (voice processing), so the others do not hear themselves from the loudspeaker. Sound goes in and out as 40 ms
/// pieces of 48 kHz, as on the computer. Only listening, the phone plays like music (the best sound, also on Bluetooth headphones); with the
/// microphone it switches to a call (the loudspeaker, or the headset).
/// </summary>
static class IosCallAudio
{
    static readonly object Gate = new();
    static AVAudioEngine? _engine;
    static AVAudioPlayerNode? _player;
    static bool _engineMic;
    static volatile int _generation;
    static Func<short[]>? _next;
    static readonly List<Action<short[]>> _listeners = [];
    static NSObject? _configObserver, _interruptObserver;
    static readonly short[] Silence = new short[AudioFormat.CallFrameSamples];

    // the microphone, gathered into pieces of 40 ms at 48 kHz (the phone may record at another rate)
    static readonly short[] _piece = new short[AudioFormat.CallFrameSamples];
    static int _filled;
    static double _t;
    static float _prev;

    /// <summary>True while the engine runs (someone hears or speaks).</summary>
    public static bool Running { get { lock (Gate) return _engine is not null; } }

    /// <summary>Plays what <paramref name="next"/> gives, 40 ms at a time, until disposed.</summary>
    public static IDisposable StartSpeaker(Func<short[]> next)
    {
        lock (Gate) { _next = next; Apply(force: false); }
        return new Stopper(() => { lock (Gate) { if (_next == next) { _next = null; Apply(force: false); } } });
    }

    /// <summary>The microphone: <paramref name="onPiece"/> gets every 40 ms at 48 kHz (on the audio thread). Asks for the permission first.</summary>
    public static async Task<IDisposable> StartMicrophoneAsync(Action<short[]> onPiece)
    {
        await AskMicrophoneAsync();
        lock (Gate) { _listeners.Add(onPiece); Apply(force: false); }
        return new Stopper(() => { lock (Gate) { if (_listeners.Remove(onPiece)) Apply(force: false); } });
    }

    public static async Task AskMicrophoneAsync()
    {
        var asked = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        AVAudioSession.SharedInstance().RequestRecordPermission(granted => asked.TrySetResult(granted));
        if (!await asked.Task)
            throw new InvalidOperationException(Loc.L("Ohne Erlaubnis für das Mikrofon kann BibleStudy nichts aufnehmen. Du kannst sie in den Einstellungen des iPhones unter BibleStudy geben."));
    }

    /// <summary>Brings the engine in line with what is wanted (inside the lock): off, only playing, or playing and recording.</summary>
    static void Apply(bool force)
    {
        var mic = _listeners.Count > 0;
        var want = mic || _next is not null;
        if (!want) { TearDown(); RestoreSession(); return; }
        if (!force && _engine is not null && _engineMic == mic) return;
        TearDown();
        try { Build(mic); }
        catch (Exception) { TearDown(); throw; }
    }

    static void Build(bool mic)
    {
        var session = AVAudioSession.SharedInstance();
        if (mic) session.SetCategory(AVAudioSessionCategory.PlayAndRecord.GetConstant()!, AVAudioSessionMode.VoiceChat.GetConstant()!,
            AVAudioSessionCategoryOptions.DefaultToSpeaker | AVAudioSessionCategoryOptions.AllowBluetooth, out _);
        else session.SetCategory(AVAudioSessionCategory.Playback.GetConstant()!, AVAudioSessionMode.Default.GetConstant()!, 0, out _);
        session.SetPreferredSampleRate(AudioFormat.CallRate, out _);
        session.SetPreferredIOBufferDuration(0.02, out _);
        session.SetActive(true, out _);

        var gen = ++_generation;
        var engine = new AVAudioEngine();
        if (mic) VoiceProcessing(engine.InputNode, true);
        var format = new AVAudioFormat(AudioFormat.CallRate, 1);   // 32-bit float, one channel
        var player = new AVAudioPlayerNode();
        engine.AttachNode(player);
        engine.Connect(player, engine.MainMixerNode, format);
        if (mic)
        {
            _filled = 0; _t = 0; _prev = 0;
            var input = engine.InputNode;
            input.InstallTapOnBus(0, 2048, input.GetBusOutputFormat(0), (buffer, _) => { if (gen == _generation) OnInput(buffer); });
        }
        engine.Prepare();
        if (!engine.StartAndReturnError(out var error))
            throw new InvalidOperationException(error?.LocalizedDescription ?? "AVAudioEngine");
        player.Play();
        _engine = engine; _player = player; _engineMic = mic;
        for (var i = 0; i < 3; i++) Schedule(gen, player, format);   // 120 ms ahead, as on the computer

        // headphones plugged in or out, a phone call: the engine stops and is made anew
        _configObserver ??= AVAudioEngine.Notifications.ObserveConfigurationChange((_, _) => Restart());
        _interruptObserver ??= AVAudioSession.Notifications.ObserveInterruption((_, e) =>
        {
            if (e.InterruptionType == AVAudioSessionInterruptionType.Ended) Restart();
        });
    }

    static void Restart()
    {
        lock (Gate)
        {
            if (_engine is null) return;
            try { Apply(force: true); } catch (Exception) { /* the next change tries again */ }
        }
    }

    static void TearDown()
    {
        _generation++;   // buffers that still finish no longer schedule new ones, a late microphone piece is dropped
        var engine = _engine; var player = _player;
        _engine = null; _player = null;
        if (engine is null) return;
        try { if (_engineMic) engine.InputNode.RemoveTapOnBus(0); } catch { }
        try { player?.Stop(); } catch { }
        try { engine.Stop(); } catch { }
        try { if (_engineMic) VoiceProcessing(engine.InputNode, false); } catch { }
        engine.Dispose();
    }

    static void RestoreSession()
    {
        try { AVAudioSession.SharedInstance().SetCategory(AVAudioSessionCategory.Playback.GetConstant()!, AVAudioSessionMode.Default.GetConstant()!, 0, out _); } catch { }
    }

    /// <summary>The voice-mode session again, after something else (a voice message, the audio Bible) changed it.</summary>
    public static void Reapply()
    {
        lock (Gate) { if (_engine is not null) try { Apply(force: true); } catch (Exception) { } }
    }

    /// <summary>The next 40 ms into the player; when it has played, the one after (the engine's clock drives the mixer).</summary>
    static unsafe void Schedule(int gen, AVAudioPlayerNode player, AVAudioFormat format)
    {
        short[] pcm;
        try { pcm = _next?.Invoke() ?? Silence; } catch { pcm = Silence; }
        var n = Math.Min(pcm.Length, AudioFormat.CallFrameSamples);
        var buffer = new AVAudioPcmBuffer(format, (uint)AudioFormat.CallFrameSamples) { FrameLength = (uint)n };
        var ch = *(float**)buffer.FloatChannelData;
        for (var i = 0; i < n; i++) ch[i] = pcm[i] / 32768f;
        player.ScheduleBuffer(buffer, () =>
        {
            buffer.Dispose();
            if (gen != _generation) return;
            try { Schedule(gen, player, format); } catch (Exception) { }
        });
    }

    /// <summary>A piece of the microphone (on the audio thread): the first channel, brought to 48 kHz, cut into pieces of 40 ms.</summary>
    static unsafe void OnInput(AVAudioPcmBuffer buffer)
    {
        try
        {
            var n = (int)buffer.FrameLength;
            if (n <= 0 || buffer.FloatChannelData == IntPtr.Zero) return;
            var src = *(float**)buffer.FloatChannelData;
            var step = buffer.Format.SampleRate / AudioFormat.CallRate;
            if (step <= 0) return;
            // on the straight line between two samples (the voice needs no better resampling); sample -1 is the last of the piece before
            while (_t < n - 1)
            {
                var i = (int)Math.Floor(_t);
                var f = _t - i;
                var a = i < 0 ? _prev : src[i];
                var b = src[i + 1];
                Put((float)(a + (b - a) * f));
                _t += step;
            }
            _t -= n;
            _prev = src[n - 1];
        }
        catch (Exception) { /* a broken piece is skipped */ }
        finally { buffer.Dispose(); }
    }

    static void Put(float v)
    {
        _piece[_filled++] = (short)Math.Clamp(v * 32767f, short.MinValue, short.MaxValue);
        if (_filled < _piece.Length) return;
        _filled = 0;
        Action<short[]>[] listeners;
        lock (Gate) listeners = [.. _listeners];
        foreach (var l in listeners) try { l((short[])_piece.Clone()); } catch { }
    }

    // AVAudioIONode.setVoiceProcessingEnabled:error: (iOS 13) has no binding: called directly
    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    static extern bool SendBoolOut(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool value, out IntPtr error);

    static void VoiceProcessing(AVAudioInputNode node, bool on)
    {
        try { SendBoolOut(node.Handle, ObjCRuntime.Selector.GetHandle("setVoiceProcessingEnabled:error:"), on, out _); }
        catch (Exception) { /* without echo cancellation it still works, best with headphones */ }
    }

    sealed class Stopper(Action stop) : IDisposable
    {
        int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) stop(); }
    }
}

/// <summary>
/// The iPhone's camera in a call: the pictures come from AVCaptureSession and go through the phone's own H.264 encoder (VideoToolbox, in the
/// chip), as the same video stream a computer sends (a delimiter before every picture, a key picture with SPS and PPS every two seconds).
/// The picture turns with the phone: upright when it is held upright, wide when it lies sideways.
/// </summary>
sealed class IosCamera : IDisposable
{
    readonly AVCaptureSession _session;
    readonly AVCaptureConnection? _connection;
    readonly Encoder _encoder;
    readonly Delegate _delegate;
    readonly DispatchQueue _queue;
    NSObject? _turn;

    IosCamera(AVCaptureSession session, AVCaptureConnection? connection, Encoder encoder, Delegate d, DispatchQueue queue)
    {
        _session = session; _connection = connection; _encoder = encoder; _delegate = d; _queue = queue;
    }

    /// <summary>Opens the front camera (or the back one), asks for the permission first. <paramref name="onUnit"/> gets every access unit on a background thread.</summary>
    public static async Task<IosCamera> StartAsync(bool back, CameraQuality quality, Action<byte[]> onUnit)
    {
        var status = AVCaptureDevice.GetAuthorizationStatus(AVAuthorizationMediaType.Video);
        var allowed = status == AVAuthorizationStatus.Authorized
            || (status == AVAuthorizationStatus.NotDetermined && await AVCaptureDevice.RequestAccessForMediaTypeAsync(AVAuthorizationMediaType.Video));
        if (!allowed)
            throw new InvalidOperationException(Loc.L("Ohne Erlaubnis für die Kamera sehen dich die anderen nicht. Du kannst sie in den Einstellungen des iPhones unter BibleStudy geben."));

        var device = AVCaptureDevice.GetDefaultDevice(AVCaptureDeviceType.BuiltInWideAngleCamera, AVMediaTypes.Video, back ? AVCaptureDevicePosition.Back : AVCaptureDevicePosition.Front)
            ?? AVCaptureDevice.GetDefaultDevice(AVMediaTypes.Video)
            ?? throw new InvalidOperationException(Loc.L("Keine Kamera gefunden."));
        var input = AVCaptureDeviceInput.FromDevice(device, out var error)
            ?? throw new InvalidOperationException(Loc.L("Die Kamera ließ sich nicht öffnen: {0}", error?.LocalizedDescription ?? ""));

        var session = new AVCaptureSession();
        session.BeginConfiguration();
        var preset = quality.Width >= 1920 ? AVCaptureSession.Preset1920x1080 : quality.Width >= 1280 ? AVCaptureSession.Preset1280x720
            : quality.Width >= 640 ? AVCaptureSession.Preset640x480 : AVCaptureSession.Preset352x288;
        if (!session.CanSetSessionPreset(preset)) preset = AVCaptureSession.Preset640x480;
        session.SessionPreset = preset;
        if (!session.CanAddInput(input)) throw new InvalidOperationException(Loc.L("Die Kamera ließ sich nicht öffnen: {0}", "input"));
        session.AddInput(input);
        var output = new AVCaptureVideoDataOutput
        {
            AlwaysDiscardsLateVideoFrames = true,
            WeakVideoSettings = new CVPixelBufferAttributes { PixelFormatType = CVPixelFormatType.CV420YpCbCr8BiPlanarFullRange }.Dictionary,
        };
        if (!session.CanAddOutput(output)) throw new InvalidOperationException(Loc.L("Die Kamera ließ sich nicht öffnen: {0}", "output"));
        session.AddOutput(output);
        var connection = output.ConnectionFromMediaType(AVMediaTypes.Video.GetConstant()!);
        LimitRate(device, quality.Fps);
        session.CommitConfiguration();

        var encoder = new Encoder(quality, onUnit);
        var d = new Delegate(encoder);
        var queue = new DispatchQueue("biblestudy.camera");
        output.SetSampleBufferDelegate(d, queue);
        var cam = new IosCamera(session, connection, encoder, d, queue);
        await MainThreadAsync(() =>
        {
            UIDevice.CurrentDevice.BeginGeneratingDeviceOrientationNotifications();
            cam.Turn();
            cam._turn = UIDevice.Notifications.ObserveOrientationDidChange((_, _) => cam.Turn());
        });
        await Task.Run(session.StartRunning);   // blocks until the camera runs
        return cam;
    }

    static Task MainThreadAsync(Action a)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        NSRunLoop.Main.BeginInvokeOnMainThread(() => { try { a(); done.TrySetResult(); } catch (Exception ex) { done.TrySetException(ex); } });
        return done.Task;
    }

    /// <summary>At most as many pictures a second as asked (the camera gives 30; 60 only where it can, else it stays at 30).</summary>
    static void LimitRate(AVCaptureDevice device, int fps)
    {
        try
        {
            var max = device.ActiveFormat.VideoSupportedFrameRateRanges.Max(r => r.MaxFrameRate);
            var want = Math.Min(fps, (int)max);
            if (want <= 0 || !device.LockForConfiguration(out _)) return;
            device.ActiveVideoMinFrameDuration = new CMTime(1, want);
            device.ActiveVideoMaxFrameDuration = new CMTime(1, want);
            device.UnlockForConfiguration();
        }
        catch (Exception) { /* the camera keeps its own rate */ }
    }

    /// <summary>The picture stands as the phone is held (lying flat or unknown: as it was).</summary>
    void Turn()
    {
        if (_connection is not { SupportsVideoOrientation: true } c) return;
        AVCaptureVideoOrientation? o = UIDevice.CurrentDevice.Orientation switch
        {
            UIDeviceOrientation.Portrait => AVCaptureVideoOrientation.Portrait,
            UIDeviceOrientation.PortraitUpsideDown => AVCaptureVideoOrientation.PortraitUpsideDown,
            UIDeviceOrientation.LandscapeLeft => AVCaptureVideoOrientation.LandscapeRight,   // (the device turns one way, the picture the other)
            UIDeviceOrientation.LandscapeRight => AVCaptureVideoOrientation.LandscapeLeft,
            _ => null,
        };
        if (o is null) { if (_turn is not null) return; o = AVCaptureVideoOrientation.Portrait; }   // at the start: upright
        try { c.VideoOrientation = o.Value; } catch (Exception) { }
    }

    public void Dispose()
    {
        _turn?.Dispose(); _turn = null;
        var session = _session;
        _encoder.Stop();
        _ = Task.Run(() =>
        {
            try { session.StopRunning(); } catch { }
            session.Dispose();
            _encoder.Dispose();
            _delegate.Dispose();
            _queue.Dispose();
        });
    }

    sealed class Delegate(Encoder encoder) : AVCaptureVideoDataOutputSampleBufferDelegate
    {
        public override void DidOutputSampleBuffer(AVCaptureOutput captureOutput, CMSampleBuffer sampleBuffer, AVCaptureConnection connection)
        {
            try
            {
                if (sampleBuffer.GetImageBuffer() is CVPixelBuffer pixels)
                    using (pixels) encoder.Encode(pixels, sampleBuffer.PresentationTimeStamp);
            }
            catch (Exception) { /* one picture is lost, the next comes */ }
            finally { sampleBuffer.Dispose(); }   // else the camera stops after a few pictures
        }
    }

    /// <summary>The phone's H.264 encoder; made anew when the picture size changes (the phone turned).</summary>
    sealed class Encoder(CameraQuality quality, Action<byte[]> onUnit) : IDisposable
    {
        static readonly byte[] Delimiter = [0, 0, 0, 1, H264.Aud, 0xF0];
        static readonly byte[] StartCode = [0, 0, 0, 1];
        VTCompressionSession? _session;
        int _w, _h;
        double _lastAt = double.NegativeInfinity;
        volatile bool _stopped;

        public void Encode(CVPixelBuffer pixels, CMTime at)
        {
            if (_stopped) return;
            var secs = at.Seconds;
            if (secs - _lastAt < 0.9 / quality.Fps) return;   // the camera gives more pictures than asked: these are left out
            _lastAt = secs;
            int w = (int)pixels.Width, h = (int)pixels.Height;
            if (_session is null || w != _w || h != _h)
            {
                _session?.Dispose();
                _session = Make(w, h);
                _w = w; _h = h;
            }
            _session.EncodeFrame(pixels, at, CMTime.Invalid, null, IntPtr.Zero, out _);
        }

        VTCompressionSession Make(int w, int h)
        {
            var s = VTCompressionSession.Create(w, h, CMVideoCodecType.H264, OnEncoded, null, (CVPixelBufferAttributes?)null)
                ?? throw new InvalidOperationException("VTCompressionSession");
            // the data rate is meant for the size asked; a smaller or larger picture gets as much more or less
            var kbps = quality.Kbps * Math.Clamp(w * (double)h / (quality.Width * quality.Height), 0.25, 1.5);
            s.SetCompressionProperties(new VTCompressionProperties
            {
                RealTime = true,
                ProfileLevel = VTProfileLevel.H264MainAutoLevel,
                AllowFrameReordering = false,   // no pictures that wait for later ones: the receivers decode at once
                AverageBitRate = (int)(kbps * 1000),
                ExpectedFrameRate = quality.Fps,
                MaxKeyFrameInterval = quality.Fps * 2,
                MaxKeyFrameIntervalDuration = 2,
            });
            s.PrepareToEncodeFrames();
            return s;
        }

        /// <summary>An encoded picture (on the encoder's thread): from lengths before each piece to start codes, with a delimiter in front and,
        /// on a key picture, SPS and PPS.</summary>
        void OnEncoded(IntPtr sourceFrame, VTStatus status, VTEncodeInfoFlags flags, CMSampleBuffer buffer)
        {
            if (_stopped || status != VTStatus.Ok || buffer is null) return;
            try
            {
                using var block = buffer.GetDataBuffer();
                if (block is null) return;
                var data = new byte[(int)block.DataLength];
                if (data.Length == 0 || CopyBytes(block.Handle, 0, (nuint)data.Length, data) != 0) return;
                using var ms = new MemoryStream(data.Length + 64);
                ms.Write(Delimiter);
                var key = false;
                for (var p = 0; p + 4 <= data.Length;)
                {
                    var len = data[p] << 24 | data[p + 1] << 16 | data[p + 2] << 8 | data[p + 3];
                    if (len <= 0 || p + 4 + len > data.Length) break;
                    if ((data[p + 4] & 0x1F) == H264.Idr) key = true;
                    p += 4 + len;
                }
                if (key)
                {
                    using var format = buffer.GetVideoFormatDescription();
                    if (format is null) return;
                    for (nuint i = 0; i < 2; i++)
                    {
                        if (ParameterSet(format.Handle, i, out var ptr, out var size, out _, out _) != 0 || ptr == IntPtr.Zero) return;
                        var set = new byte[(int)size];
                        Marshal.Copy(ptr, set, 0, set.Length);
                        ms.Write(StartCode); ms.Write(set);
                    }
                }
                for (var p = 0; p + 4 <= data.Length;)
                {
                    var len = data[p] << 24 | data[p + 1] << 16 | data[p + 2] << 8 | data[p + 3];
                    if (len <= 0 || p + 4 + len > data.Length) break;
                    ms.Write(StartCode); ms.Write(data, p + 4, len);
                    p += 4 + len;
                }
                onUnit(ms.ToArray());
            }
            catch (Exception) { /* this picture is lost; the decoders wait for the next key picture */ }
        }

        public void Stop() => _stopped = true;

        public void Dispose() { _stopped = true; _session?.Dispose(); _session = null; }

        const string CoreMediaLib = "/System/Library/Frameworks/CoreMedia.framework/CoreMedia";

        [DllImport(CoreMediaLib, EntryPoint = "CMBlockBufferCopyDataBytes")]
        static extern int CopyBytes(IntPtr block, nuint offset, nuint length, byte[] destination);

        [DllImport(CoreMediaLib, EntryPoint = "CMVideoFormatDescriptionGetH264ParameterSetAtIndex")]
        static extern int ParameterSet(IntPtr format, nuint index, out IntPtr pointer, out nuint size, out nuint count, out int nalHeaderLength);
    }
}
#endif
