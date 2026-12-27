#if BROWSER
using System.Globalization;
using Avalonia.Threading;

namespace BibleStudy.App
{
    /// <summary>The audio Bible in the browser: the browser's own player, with the same members as the desktop player.</summary>
    sealed class AudioPlayer : IDisposable
    {
        public enum PlayState { Idle, Playing, Paused, Ended, Failed }

        int _id;

        public PlayState State { get; private set; } = PlayState.Idle;
        public bool Sounding => State == PlayState.Playing;
        public string? Error { get; private set; }
        public TimeSpan Position { get; private set; }
        public TimeSpan Length { get; private set; }
        public bool CanSeek => true;
        public double Speed { get; private set; } = 1;
        public static bool HasPlayer => true;

        public void SetSpeed(double speed) { Speed = Math.Clamp(speed, 0.5, 3); if (_id != 0) BrowserHost.AudioSpeed(_id, Speed); }

        public bool Play(string path)
        {
            Stop();
            Error = null; Length = TimeSpan.Zero;
            try { _id = BrowserHost.AudioPlay(File.ReadAllBytes(path), Speed); State = PlayState.Playing; return true; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Error = ex.Message; State = PlayState.Failed; return false; }
        }

        public void Pause() { if (State != PlayState.Playing) return; BrowserHost.AudioPause(_id, true); State = PlayState.Paused; }
        public void Resume() { if (State != PlayState.Paused) return; BrowserHost.AudioPause(_id, false); State = PlayState.Playing; }

        public void Seek(TimeSpan to) { if (_id == 0) return; BrowserHost.AudioSeek(_id, Math.Clamp(to.TotalSeconds, 0, Length.TotalSeconds)); Position = to; }

        public void Poll()
        {
            if (_id == 0 || State is not (PlayState.Playing or PlayState.Paused)) return;
            Position = TimeSpan.FromSeconds(BrowserHost.AudioTime(_id));
            Length = TimeSpan.FromSeconds(BrowserHost.AudioLength(_id));
            State = BrowserHost.AudioState(_id) switch { 1 => PlayState.Ended, 2 => PlayState.Failed, _ => State };
        }

        public void Stop()
        {
            if (_id != 0) BrowserHost.AudioStop(_id);
            _id = 0; Position = TimeSpan.Zero;
            if (State is PlayState.Playing or PlayState.Paused) State = PlayState.Idle;
        }

        public void Dispose() => Stop();
    }

    /// <summary>The program's own sounds in the browser: pieces of 40 ms are handed to the page a little ahead of time.</summary>
    sealed class BrowserSpeaker : IDisposable
    {
        readonly DispatcherTimer _timer;

        public BrowserSpeaker(Func<short[]> next, int rate)
        {
            BrowserHost.SoundOpen(rate);
            _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Normal, (_, _) =>
            {
                for (var i = 0; i < 8 && BrowserHost.SoundAhead() is >= 0 and < 200; i++)
                    BrowserHost.SoundPush(System.Runtime.InteropServices.MemoryMarshal.AsBytes(next().AsSpan()).ToArray());
            });
            _timer.Start();
        }

        public void Dispose() { _timer.Stop(); BrowserHost.SoundClose(); }
    }
}

namespace System.Speech.Synthesis
{
    /// <summary>Reading aloud in the browser: the voices of the browser (speechSynthesis), with the members of the Windows class that the program uses.</summary>
    public sealed class SpeechSynthesizer : IDisposable
    {
        CultureInfo? _culture;
        int _run;   // the end of a reading that was stopped can be reported late: only the current one counts

        public event EventHandler<SpeakCompletedEventArgs>? SpeakCompleted;
        public event EventHandler<SpeakProgressEventArgs>? SpeakProgress;

        /// <summary>-10 (slow) … 10 (fast), as on Windows.</summary>
        public int Rate { get; set; }
        public bool Paused => false;
        public SynthesizerState State { get; private set; } = SynthesizerState.Ready;
        public bool Sounding => BibleStudy.App.BrowserHost.Speaking();

        public void SelectVoiceByHints(VoiceGender gender, VoiceAge age, int position, CultureInfo culture) => _culture = culture;

        public void SpeakAsync(string text)
        {
            var run = ++_run;
            State = SynthesizerState.Speaking;
            BibleStudy.App.BrowserHost.Speak(text, _culture?.Name ?? "", Math.Pow(2, Rate / 10.0),
                at => { if (run == _run) SpeakProgress?.Invoke(this, new SpeakProgressEventArgs(at)); },
                () => { if (run == _run) Finished(); });
        }

        public void SpeakAsyncCancelAll() { _run++; BibleStudy.App.BrowserHost.SpeakStop(); Finished(); }

        void Finished()
        {
            if (State == SynthesizerState.Ready) return;
            State = SynthesizerState.Ready;
            SpeakCompleted?.Invoke(this, new SpeakCompletedEventArgs());
        }

        public void Dispose() { _run++; BibleStudy.App.BrowserHost.SpeakStop(); }
    }
}
#endif
