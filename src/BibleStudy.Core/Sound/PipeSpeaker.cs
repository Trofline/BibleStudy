using System.Diagnostics;
using BibleStudy.Core.Collab.Media;

namespace BibleStudy.Core.Sound;

/// <summary>The loudspeaker on Linux: a small player that is there on nearly every desktop (PulseAudio, PipeWire, ALSA) gets the sound through a pipe.</summary>
public sealed class PipeSpeaker : IDisposable
{
    readonly Process _p;
    readonly CancellationTokenSource _cts = new();

    /// <summary>The player and its arguments; null when none is installed.</summary>
    public static (string Exe, string[] Args)? Find(int rate, Func<string, bool>? exists = null)
    {
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        exists ??= exe => dirs.Any(d => File.Exists(Path.Combine(d, exe)));
        (string, string[])[] all =
        [
            ("pacat", ["--playback", "--raw", "--format=s16le", $"--rate={rate}", "--channels=1", "--latency-msec=120"]),
            ("pw-cat", ["--playback", "--raw", "--format=s16", $"--rate={rate}", "--channels=1", "-"]),
            ("aplay", ["-q", "-t", "raw", "-f", "S16_LE", "-r", $"{rate}", "-c", "1", "-"]),
        ];
        foreach (var (exe, args) in all) if (exists(exe)) return (exe, args);
        return null;
    }

    public PipeSpeaker(Func<short[]> next, int rate)
    {
        var (exe, args) = Find(rate) ?? throw new FileNotFoundException("no player");
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        _p = Process.Start(info) ?? throw new InvalidOperationException(exe);
        _ = _p.StandardError.ReadToEndAsync();
        new Thread(() =>
        {
            try
            {
                var s = _p.StandardInput.BaseStream; var clock = Stopwatch.StartNew(); long sent = 0;
                while (!_cts.IsCancellationRequested)
                {
                    if (sent * 40 > clock.ElapsedMilliseconds + 160) { Thread.Sleep(10); continue; }
                    s.Write(MuLaw.ToBytes(next())); s.Flush(); sent++;
                }
            }
            catch (Exception) { /* the player is gone: the playing is over */ }
        }) { IsBackground = true, Name = "sound-out" }.Start();
    }

    public void Dispose() { if (_cts.IsCancellationRequested) return; _cts.Cancel(); try { if (!_p.HasExited) _p.Kill(); } catch (Exception) { } _p.Dispose(); }
}
