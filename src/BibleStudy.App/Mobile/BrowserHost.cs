#if BROWSER
using System.Runtime.InteropServices.JavaScript;

namespace BibleStudy.App;

/// <summary>What the page around the program does for it (docs/web/host.js): open an address, hand over a file, play sound, speak, keep the data.</summary>
static partial class BrowserHost
{
    const string Module = "bsweb";

    [JSImport("open", Module)] public static partial bool Open(string address);
    [JSImport("download", Module)] public static partial void Download(string name, byte[] data);
    [JSImport("reload", Module)] public static partial void Reload();
    [JSImport("leave", Module)] public static partial void Leave();
    [JSImport("keepAwake", Module)] public static partial void KeepAwake(bool on);
    [JSImport("save", Module)] public static partial Task Save();

    [JSImport("audioPlay", Module)] public static partial int AudioPlay(byte[] data, double speed);
    [JSImport("audioPause", Module)] public static partial void AudioPause(int id, bool pause);
    [JSImport("audioSpeed", Module)] public static partial void AudioSpeed(int id, double speed);
    [JSImport("audioSeek", Module)] public static partial void AudioSeek(int id, double seconds);
    [JSImport("audioStop", Module)] public static partial void AudioStop(int id);
    [JSImport("audioTime", Module)] public static partial double AudioTime(int id);
    [JSImport("audioLength", Module)] public static partial double AudioLength(int id);
    /// <summary>0 = plays or waits, 1 = at its end, 2 = cannot be played.</summary>
    [JSImport("audioState", Module)] public static partial int AudioState(int id);

    [JSImport("speak", Module)] public static partial void Speak(string text, string language, double rate, [JSMarshalAs<JSType.Function<JSType.Number>>] Action<int> word, [JSMarshalAs<JSType.Function>] Action done);
    [JSImport("speakStop", Module)] public static partial void SpeakStop();
    [JSImport("speaking", Module)] public static partial bool Speaking();

    [JSImport("soundOpen", Module)] public static partial void SoundOpen(int rate);
    /// <summary>How many milliseconds of sound are still waiting to be heard; -1 while the browser does not let the page sound yet.</summary>
    [JSImport("soundAhead", Module)] public static partial double SoundAhead();
    [JSImport("soundPush", Module)] public static partial void SoundPush(byte[] pcm);
    [JSImport("soundClose", Module)] public static partial void SoundClose();
}
#endif
