using Avalonia.Threading;
using BibleStudy.Core.Collab.Media;
using BibleStudy.Core.Sound;

namespace BibleStudy.App;

/// <summary>
/// The sounds of the program itself (small tones, the background of a book): the loudspeaker is opened only while something sounds and
/// closed again shortly after. Opening and closing happen beside the UI thread, one after the other. Without a loudspeaker it is simply quiet.
/// </summary>
static class SoundOut
{
    public static readonly SoundMixer Mixer = new();

    /// <summary>No sound at all (tests).</summary>
    public static bool Muted { get; set; }
    /// <summary>Something else holds the sound of the phone (a call, the audio Bible): its settings are left alone then.</summary>
    public static bool Borrowed { get; set; }

    static readonly SemaphoreSlim Gate = new(1);
    static IDisposable? _speaker;
    static DispatcherTimer? _watch;
    static int _quiet;
    static long _retry;   // no loudspeaker: not asked again for a while

    public static void Tone(short[] tone, double loud) { if (Muted) return; Mixer.Play(tone, loud); Wake(); }

    public static void Background(short[]? loop, double fadeSeconds = 3)
    {
        if (Muted) return;
        Mixer.Background(loop, fadeSeconds);
        if (loop is not null) Wake();
    }

    /// <summary>Everything off at once (the app goes to the background, the program ends).</summary>
    public static void Stop() { Mixer.Clear(); _watch?.Stop(); _ = SwitchAsync(false); }

    static void Wake()
    {
        _quiet = 0;
        if (_watch is null)
        {
            _watch = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
            _watch.Tick += (_, _) => { if (!Mixer.Silent) { _quiet = 0; return; } if (++_quiet < 3) return; _watch.Stop(); _ = SwitchAsync(false); };
        }
        if (!_watch.IsEnabled) _watch.Start();
        if (_speaker is null) _ = SwitchAsync(true);
    }

    static async Task SwitchAsync(bool on)
    {
        await Gate.WaitAsync();
        try
        {
            if (on == (_speaker is not null)) return;
            if (!on)
            {
                // something was asked for while this waited for its turn
                if (!Mixer.Silent) return;
                var old = _speaker!; _speaker = null;
                await Task.Run(old.Dispose);
                After();
                return;
            }
            if (Environment.TickCount64 < _retry) { Mixer.Clear(); return; }
            Before();
            _speaker = await Task.Run(Open);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_retry == 0) ErrorLog.Write(ex);   // once: a computer without a loudspeaker stays without one
            _retry = Environment.TickCount64 + 30_000; Mixer.Clear();
        }
        finally { Gate.Release(); }
    }

    static IDisposable Open()
    {
#if ANDROID
        return new AndroidSpeaker(Mixer.Next, Soundscape.Rate, SoundMixer.Frame);
#elif BROWSER
        return new BrowserSpeaker(Mixer.Next, Soundscape.Rate);
#else
        if (OperatingSystem.IsWindows()) return WinAudio.StartSpeaker(Mixer.Next, Soundscape.Rate);
        if (OperatingSystem.IsMacOS() || OperatingSystem.IsIOS()) return new AppleSpeaker(Mixer.Next, Soundscape.Rate, SoundMixer.Frame);
        return new PipeSpeaker(Mixer.Next, Soundscape.Rate);
#endif
    }

    static void Before()
    {
#if IOS
        // beside the music of other apps, and silent with the switch at the side of the phone
        if (Borrowed || IosCallAudio.Running) return;
        var session = AVFoundation.AVAudioSession.SharedInstance();
        session.SetCategory(AVFoundation.AVAudioSession.CategoryAmbient, out _);
        session.SetActive(true, out _);
#endif
    }

    static void After()
    {
#if IOS
        if (Borrowed || IosCallAudio.Running) return;
        AVFoundation.AVAudioSession.SharedInstance().SetCategory(AVFoundation.AVAudioSession.CategoryPlayback, out _);   // as reading aloud expects it
#endif
    }
}
