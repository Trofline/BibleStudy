#if IOS
using System.Text.Json;
using Avalonia.Threading;
using BibleStudy.Core;
#endif

namespace BibleStudy.App;

/// <summary>
/// The chapter and the reading time on the lock screen and in the Dynamic Island of the iPhone (a Live Activity), only while a chapter is read aloud.
/// iOS puts an app that is left to sleep, and swiping a sleeping app away tells it nothing: whatever it had left in the island stayed there for hours.
/// Read aloud, the app stays awake and can take the activity away itself: when the voice pauses or ends, and when the app is closed.
/// </summary>
public partial class MainWindow
{
    void InitPhoneFeel()
    {
        Haptics.Enabled = _settings.Haptics;
        HapticsCheck.IsVisible = Haptics.Supported;
        HapticsCheck.IsChecked = _settings.Haptics;
        HapticsCheck.IsCheckedChanged += (_, _) =>
        {
            _settings.Haptics = Haptics.Enabled = HapticsCheck.IsChecked == true; SaveSettings();
            Haptics.Tap();   // felt at once when it is switched on
        };
        LiveReadingCheck.IsVisible = false;
        LiveReadingCheck.IsChecked = _settings.LiveReading;
#if IOS
        if (!IosLiveActivity.Supported) return;
        LiveReadingCheck.IsVisible = true;
        LiveReadingCheck.IsCheckedChanged += (_, _) =>
        {
            _settings.LiveReading = LiveReadingCheck.IsChecked == true; SaveSettings();
            _liveDismissed = false;
            RefreshLiveReading();
        };
        IosLiveActivity.Interrupted += silent => { _liveSilent = silent; LiveReadingSoon(); };
        IosLiveActivity.End();   // one left over from a run that iOS ended
        _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _liveTimer.Tick += (_, _) => RefreshLiveReading();
        _liveTimer.Start();
#endif
    }

#if IOS
    readonly ReadingSession _session = new();
    DispatcherTimer? _liveTimer;
    bool _liveShown, _liveAway, _liveDismissed, _liveSilent;
    string? _liveKey;

    /// <summary>The app is left or in front again: told at once, for iOS stops the app a moment later.</summary>
    internal void LiveReadingAway(bool away)
    {
        _liveAway = away;
        if (!away) _liveSilent = false;   // iOS does not always tell that an interruption is over
        if (_liveTimer is not null) RefreshLiveReading();
    }

    /// <summary>The app is being closed: nothing may stay behind, and iOS waits only for this call.</summary>
    internal void LiveReadingQuit()
    {
        if (!_liveShown) return;
        _liveShown = false; _liveKey = null;
        IosLiveActivity.EndNow();
    }

    /// <summary>Whether a voice is heard now. The moment between two chapters counts too: an activity ended there could not begin again while the app is not in front.</summary>
    bool LiveListening()
    {
        if (_liveSilent) return false;
        if (_audioBook == "") return _speechMode && _speech?.Paused != true;
        return _audioLoading > 0 || _audio.Sounding || _audio.State == AudioPlayer.PlayState.Ended && _audioTimer?.IsEnabled == true;
    }

    /// <summary>Looks at what is open now and tells the activity when something it shows has changed. Cheap when nothing did; the clock ticks by itself.</summary>
    void RefreshLiveReading()
    {
        var now = DateTime.UtcNow;
        var listening = LiveListening();
        var (book, chapter) = _audioBook != "" ? (_audioBook, _audioChapter) : (_curBook, _curChapter);
        var reading = book != "" && (listening || !_liveAway && ReaderBrowsing());
        if (_session.Set(reading, now) || _session.Over(now)) _liveDismissed = false;
        if (!listening || !_settings.LiveReading) { EndLiveReading(); return; }
        if (_liveDismissed || book == "") return;
        if (!_liveShown && _liveAway) return;   // iOS lets it begin only while the app is in front

        var info = _books.FirstOrDefault(b => b.Id == book);
        var total = info?.NumberOfChapters ?? 0;
        var read = _read.Count(r => r.Book == book);
        var key = string.Join("|", book, chapter, read, total, _settings.Accent);
        if (_liveShown && key == _liveKey) return;
        var state = new LiveState(
            $"{BookName(book)} {chapter}",
            L("Wird vorgelesen"),
            new DateTimeOffset(_session.StartedAt(now)).ToUnixTimeMilliseconds() / 1000.0,
            total > 0 ? (double)read / total : 0,
            total > 0 ? L("{0} von {1} Kapiteln gelesen", read, total) : "",
            AccentOf(_settings.Accent).Dark);
        _liveShown = IosLiveActivity.Show(JsonSerializer.Serialize(state, WidgetJson));
        _liveKey = key;
        _liveDismissed = !_liveShown;   // swiped away, or not allowed in the iPhone's settings: left alone until the next sitting
    }

    void EndLiveReading()
    {
        if (!_liveShown) return;
        _liveShown = false; _liveKey = null;
        IosLiveActivity.End();
    }

    sealed record LiveState(string Title, string Status, double StartedAt, double Progress, string ProgressLabel, string Accent);
#endif

    /// <summary>The voice began, stopped or paused: told without waiting for the timer (in the background iOS stops a silent app soon).</summary>
    void LiveReadingSoon()
    {
#if IOS
        if (_liveTimer is not null && _liveShown != LiveListening()) RefreshLiveReading();
#endif
    }
}
