namespace BibleStudy.Core;

/// <summary>
/// How long somebody has been reading (or listening) in one sitting. Only the time counts in which a chapter was really open or was read aloud.
/// A short break (another app, the phone locked) keeps the sitting; after a longer one a new sitting begins at zero.
/// </summary>
public sealed class ReadingSession
{
    /// <summary>A break longer than this ends the sitting.</summary>
    public static readonly TimeSpan LongestBreak = TimeSpan.FromMinutes(30);
    /// <summary>Who only looks something up is not "reading" yet.</summary>
    public static readonly TimeSpan Settled = TimeSpan.FromSeconds(20);

    TimeSpan _before;          // of the stretches that are over
    DateTime? _since;          // the stretch that runs now
    DateTime? _stoppedAt;

    public bool Running => _since is not null;

    public TimeSpan Elapsed(DateTime now) => _before + (_since is { } s && now > s ? now - s : TimeSpan.Zero);

    /// <summary>The moment at which a clock that never paused would have started: shows the same time as <see cref="Elapsed"/>.</summary>
    public DateTime StartedAt(DateTime now) => now - Elapsed(now);

    /// <summary>Tells whether somebody reads at this moment. True when a new sitting began (the last one was too long ago).</summary>
    public bool Set(bool reading, DateTime now)
    {
        if (reading == Running) return false;
        if (!reading)
        {
            _before = Elapsed(now); _since = null; _stoppedAt = now;
            return false;
        }
        var fresh = _stoppedAt is { } stopped && now - stopped > LongestBreak;
        if (fresh) _before = TimeSpan.Zero;
        _since = now;
        return fresh;
    }

    /// <summary>Whether the sitting is over: nobody reads, and the break is a long one.</summary>
    public bool Over(DateTime now) => _since is null && _stoppedAt is { } stopped && now - stopped > LongestBreak;
}
