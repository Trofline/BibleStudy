using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using BibleStudy.Core.Models;
using BibleStudy.Core.Sound;

namespace BibleStudy.App;

/// <summary>
/// The sounds of the program: a small tone when something is ticked off or a book is finished, and (only when switched on) the quiet
/// background of the book that is open. The background steps aside for everything else that is heard: the audio Bible, reading aloud, a call.
/// </summary>
public partial class MainWindow
{
    DispatcherTimer? _soundWatch;
    string _soundKey = "";
    (string Key, short[] Loop)? _soundLoop;   // the last one, made again only for another book
    long _bookToneAt = -10_000;
    bool _appAway;   // the app on a phone is not in front

    static readonly Lazy<short[]> TickTone = new(Soundscape.Tick), BookTone = new(Soundscape.BookDone), TimerEndTone = new(Soundscape.TimerDone), PartTone = new(Soundscape.NextPart);

    void InitSounds()
    {
        SoundOut.Muted = NoShell;
        SoundOut.Mixer.Volume = LoudnessOf(_settings.SoundVolume);
        SoundTonesCheck.IsChecked = _settings.SoundTones; AmbienceCheck.IsChecked = _settings.BookAmbience; SoundVolumeSlider.Value = _settings.SoundVolume;
        SoundTonesCheck.IsCheckedChanged += (_, _) => { _settings.SoundTones = SoundTonesCheck.IsChecked == true; SaveSettings(); if (_settings.SoundTones) TickSound(); };
        AmbienceCheck.IsCheckedChanged += (_, _) => { _settings.BookAmbience = AmbienceCheck.IsChecked == true; SaveSettings(); WatchSounds(); };
        SoundVolumeSlider.ValueChanged += (_, e) =>
        {
            _settings.SoundVolume = (int)Math.Round(e.NewValue); SoundOut.Mixer.Volume = LoudnessOf(_settings.SoundVolume); SaveSettings();
            if (!_settings.BookAmbience) TickSound();   // else the background itself shows how loud it is
        };
        if (Avalonia.Application.Current?.TryGetFeature<IActivatableLifetime>() is { } life)
        {
            life.Deactivated += (_, e) => { if (e.Kind == ActivationKind.Background) { _appAway = true; _soundKey = ""; SoundOut.Stop(); } };
            life.Activated += (_, e) => { if (e.Kind == ActivationKind.Background) { _appAway = false; _lastInput = Environment.TickCount64; } };
        }
        Closed += (_, _) => { _soundWatch?.Stop(); SoundOut.Stop(); };
        WatchSounds();
    }

    /// <summary>The ear hears in steps, not in amounts: half the slider is half as loud.</summary>
    static double LoudnessOf(int percent) => Math.Pow(Math.Clamp(percent, 0, 100) / 100.0, 1.6);

    /// <summary>Once a second it is looked whether the background still fits; nothing runs while it is switched off.</summary>
    void WatchSounds()
    {
        if (_soundWatch is null)
        {
            _soundWatch = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            _soundWatch.Tick += (_, _) => UpdateAmbience();
        }
        if (_settings.BookAmbience) _soundWatch.Start(); else _soundWatch.Stop();
        UpdateAmbience();
    }

    /// <summary>Whether something plays that must be heard by itself.</summary>
    bool OtherSound => _audio.State == AudioPlayer.PlayState.Playing || _speechMode || _speaker is not null || _mic is not null || _voiceRecording is not null;

    /// <summary>Which background belongs here now: "" = none.</summary>
    string WantedAmbience()
    {
        if (!_settings.BookAmbience || _appAway || OtherSound) return "";
        if (!AppPlatform.IsMobile && (!IsVisible || WindowState == WindowState.Minimized)) return "";
        var (book, chapter) = _quietPlace ?? (_curBook, _curChapter);
        if (book == "") return "";
        return _settings.BookScenes && WeatherOf(book, chapter) == BibleStudy.Core.Weather.Rain ? book + "+" : book;
    }

    void UpdateAmbience()
    {
        SoundOut.Borrowed = OtherSound;
        var key = WantedAmbience();
        if (key == _soundKey) return;
        _soundKey = key;
        if (key == "") { SoundOut.Background(null, 1.2); return; }
        if (_soundLoop is { } ready && ready.Key == key) { SoundOut.Background(ready.Loop); return; }
        _ = MakeAsync();
        async Task MakeAsync()
        {
            try
            {
                var loop = await Task.Run(() => Soundscape.Loop(key.TrimEnd('+'), rain: key.EndsWith('+')));
                if (_soundKey != key) return;   // another book was opened meanwhile
                _soundLoop = (key, loop);
                SoundOut.Background(loop);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { ErrorLog.Write(ex); }
        }
    }

    /// <summary>The small tone when the user ticks something off (not for what the program marks by itself).</summary>
    void TickSound()
    {
        if (!_settings.SoundTones || OtherSound || Environment.TickCount64 - _bookToneAt < 400) return;   // the chord of the finished book says it already
        SoundOut.Tone(TickTone.Value, 1.1 * LoudnessOf(_settings.SoundVolume));
    }

    void BookDoneSound()
    {
        if (!_settings.SoundTones || OtherSound) return;
        _bookToneAt = Environment.TickCount64;
        SoundOut.Tone(BookTone.Value, 1.1 * LoudnessOf(_settings.SoundVolume));
    }
}
