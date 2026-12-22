namespace BibleStudy.Core.Sound;

/// <summary>
/// Puts the background of a book and the small tones together, 40 ms at a time. A background never starts or ends abruptly: a new one fades in
/// while the old one fades out. Asked by the thread of the loudspeaker, changed by the program.
/// </summary>
public sealed class SoundMixer
{
    public const int Frame = Soundscape.Rate / 25;

    sealed class Voice { public required short[] Loop; public int At; public float Level, Aim, Step; }

    readonly object _gate = new();
    readonly List<Voice> _voices = [];
    readonly List<(short[] Tone, int At, float Loud)> _tones = [];
    float _volume = 1, _shownVolume = 1;

    /// <summary>How loud the background plays, 0..1.</summary>
    public double Volume { get => _volume; set { lock (_gate) _volume = (float)Math.Clamp(value, 0, 1); } }

    /// <summary>Whether nothing sounds any more.</summary>
    public bool Silent { get { lock (_gate) return _voices.Count == 0 && _tones.Count == 0; } }

    /// <summary>The background from now on (null = none).</summary>
    public void Background(short[]? loop, double fadeSeconds = 3)
    {
        lock (_gate)
        {
            var step = (float)(1 / Math.Max(0.01, fadeSeconds) / Soundscape.Rate);
            foreach (var v in _voices) { v.Aim = ReferenceEquals(v.Loop, loop) ? 1 : 0; v.Step = step; }
            if (loop is { Length: > 0 } && !_voices.Any(v => ReferenceEquals(v.Loop, loop))) _voices.Add(new Voice { Loop = loop, Aim = 1, Step = step });
        }
    }

    public void Play(short[] tone, double loud = 1) { lock (_gate) { if (_tones.Count < 6) _tones.Add((tone, 0, (float)loud)); } }

    public void Clear() { lock (_gate) { _voices.Clear(); _tones.Clear(); } }

    /// <summary>The next 40 ms.</summary>
    public short[] Next()
    {
        var o = new short[Frame];
        lock (_gate)
        {
            for (var i = 0; i < Frame; i++)
            {
                _shownVolume += (_volume - _shownVolume) * 0.0008f;   // the slider makes no steps
                float sum = 0;
                foreach (var v in _voices)
                {
                    v.Level = v.Level < v.Aim ? Math.Min(v.Aim, v.Level + v.Step) : Math.Max(v.Aim, v.Level - v.Step);
                    sum += v.Loop[v.At] * v.Level * v.Level * (3 - 2 * v.Level) * _shownVolume;
                    if (++v.At == v.Loop.Length) v.At = 0;
                }
                for (var t = 0; t < _tones.Count; t++)
                {
                    var (tone, at, loud) = _tones[t];
                    if (at + i < tone.Length) sum += tone[at + i] * loud;
                }
                o[i] = (short)Math.Clamp(sum, short.MinValue, short.MaxValue);
            }
            _voices.RemoveAll(v => v is { Aim: 0, Level: 0 });
            for (var t = _tones.Count - 1; t >= 0; t--)
            {
                var (tone, at, loud) = _tones[t];
                if (at + Frame >= tone.Length) _tones.RemoveAt(t); else _tones[t] = (tone, at + Frame, loud);
            }
        }
        return o;
    }
}
