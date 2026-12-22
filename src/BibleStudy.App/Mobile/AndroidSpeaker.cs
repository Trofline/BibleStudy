#if ANDROID
using Android.Media;

namespace BibleStudy.App;

/// <summary>The loudspeaker on Android for sound that is calculated while it plays (AudioTrack). It does not take the sound away from other apps.</summary>
sealed class AndroidSpeaker : IDisposable
{
    readonly CancellationTokenSource _cts = new();
    readonly Thread _loop;

    public AndroidSpeaker(Func<short[]> next, int rate, int frame)
    {
        var size = Math.Max(AudioTrack.GetMinBufferSize(rate, ChannelOut.Mono, Encoding.Pcm16bit), frame * 2 * 4);
        var track = new AudioTrack(
            new AudioAttributes.Builder().SetUsage(AudioUsageKind.Media)!.SetContentType(AudioContentType.Music)!.Build()!,
            new AudioFormat.Builder().SetSampleRate(rate)!.SetEncoding(Encoding.Pcm16bit)!.SetChannelMask(ChannelOut.Mono)!.Build()!,
            size, AudioTrackMode.Stream, AudioManager.AudioSessionIdGenerate);
        if (track.State != AudioTrackState.Initialized) { track.Release(); throw new InvalidOperationException("speaker"); }
        track.Play();
        _loop = new Thread(() =>
        {
            // an error on this thread would end the whole program: whatever goes wrong only ends the playing
            try { while (!_cts.IsCancellationRequested) { var pcm = next(); if (track.Write(pcm, 0, pcm.Length) < 0) break; } }
            catch (Exception) { }
            finally { try { track.Stop(); } catch (Exception) { } track.Release(); }
        }) { IsBackground = true, Name = "sound-out" };
        _loop.Start();
    }

    public void Dispose() { _cts.Cancel(); _loop.Join(1000); }
}
#endif
