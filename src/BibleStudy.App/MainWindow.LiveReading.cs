#if IOS
using System.Text.Json;
using Avalonia.Threading;
using BibleStudy.Core;
#endif

namespace BibleStudy.App;

/// <summary>
/// The reading time and the chapter on the lock screen and in the Dynamic Island of the iPhone (a Live Activity). It begins after some seconds of
/// reading; when the app is left it stays with the time read so far, or goes on counting while a chapter is read aloud. Tapping it opens the app.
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
            RefreshLiveReading();
        };
        IosLiveActivity.End();   // one left over from a run that iOS ended
        _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _liveTimer.Tick += (_, _) => RefreshLiveReading();
        _liveTimer.Start();
#endif
    }

#if IOS
    readonly ReadingSession _session = new();
    DispatcherTimer? _liveTimer;
    bool _liveShown, _liveAway, _liveDismissed;
    string? _liveKey;

    /// <summary>The app is left or in front again: told at once, for iOS stops the app a moment later.</summary>
    internal void LiveReadingAway(bool away)
    {
        _liveAway = away;
        if (_liveTimer is not null) RefreshLiveReading();
    }

    /// <summary>Looks at what is open now and tells the activity when something it shows has changed. Cheap when nothing did; the running clock ticks by itself.</summary>
    void RefreshLiveReading()
    {
        var now = DateTime.UtcNow;
        var playing = _audioBook != "" && _audio.State == AudioPlayer.PlayState.Playing;
        var listening = playing || _speechMode;
        var (book, chapter) = playing ? (_audioBook, _audioChapter) : (_curBook, _curChapter);
        var reading = book != "" && (listening || !_liveAway && ReaderBrowsing());
        if (_session.Over(now) || _session.Set(reading, now) || !_settings.LiveReading) EndLiveReading();
        if (!_settings.LiveReading || _liveDismissed || book == "" || _session.Elapsed(now) < ReadingSession.Settled) return;
        if (!_liveShown && (_liveAway || !reading)) return;   // iOS lets it begin only while the app is in front

        var info = _books.FirstOrDefault(b => b.Id == book);
        var total = info?.NumberOfChapters ?? 0;
        var read = _read.Count(r => r.Book == book);
        var minutes = Math.Max(1, (int)_session.Elapsed(now).TotalMinutes);
        var running = _session.Running;
        var key = string.Join("|", book, chapter, read, total, running, listening, running ? 0 : minutes, _settings.Accent);
        if (_liveShown && key == _liveKey) return;
        var state = new LiveState(
            $"{BookName(book)} {chapter}",
            listening ? L("Wird vorgelesen") : running ? L("Du liest gerade") : L("Tippen zum Weiterlesen"),
            running, new DateTimeOffset(_session.StartedAt(now)).ToUnixTimeMilliseconds() / 1000.0,
            L("{0} Min.", minutes),
            total > 0 ? (double)read / total : 0,
            total > 0 ? L("{0} von {1} Kapiteln gelesen", read, total) : "",
            AccentOf(_settings.Accent).Dark);
        _liveShown = IosLiveActivity.Show(JsonSerializer.Serialize(state, WidgetJson));
        _liveKey = key;
        _liveDismissed = !_liveShown;   // swiped away, or not allowed in the iPhone's settings: left alone until the next sitting
    }

    void EndLiveReading()
    {
        _liveDismissed = false;
        if (!_liveShown) return;
        _liveShown = false; _liveKey = null;
        IosLiveActivity.End();
    }

    sealed record LiveState(string Title, string Status, bool Running, double StartedAt, string Minutes, double Progress, string ProgressLabel, string Accent);
#endif
}
