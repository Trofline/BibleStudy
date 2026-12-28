using BibleStudy.Core.Models;

namespace BibleStudy.Core.Sound;

/// <summary>
/// The quiet background of a book (wind over the desert, a lake, a brook, rain ...) and the small tones of the program. Nothing is recorded or
/// loaded: every sound is calculated here from noise and sines, so there is no file and no license. A background is one loop without a seam.
/// </summary>
public static class Soundscape
{
    public const int Rate = 32000;
    public const int LoopSeconds = 48;

    public enum Kind { Wind, Leaves, Lake, Sea, Brook, Fire, Crickets, Birds, Doves, Rain, Thunder, Light }

    /// <summary>One sound of a background and how much of it there is (1 = the main one).</summary>
    public readonly record struct Layer(Kind Kind, double Gain);

    // what each book sounds like: its place, not a picture of every scene in it
    static readonly Dictionary<string, Layer[]> Books = Build();

    static Dictionary<string, Layer[]> Build()
    {
        var d = new Dictionary<string, Layer[]>();
        void Add(string ids, params (Kind, double)[] layers) { foreach (var id in ids.Split(' ')) d[id] = [.. layers.Select(l => new Layer(l.Item1, l.Item2))]; }
        Add("GEN", (Kind.Brook, 0.7), (Kind.Birds, 0.6), (Kind.Leaves, 0.4));                    // the garden
        Add("EXO", (Kind.Wind, 1), (Kind.Fire, 0.35));                                           // the desert and the fire
        Add("LEV", (Kind.Fire, 0.8), (Kind.Wind, 0.4));                                          // the altar
        Add("NUM DEU", (Kind.Wind, 1), (Kind.Crickets, 0.25));                                   // on the way through the desert
        Add("JOS JDG", (Kind.Wind, 0.8), (Kind.Leaves, 0.4));
        Add("RUT", (Kind.Crickets, 0.5), (Kind.Leaves, 0.7), (Kind.Birds, 0.4));                 // the field at harvest
        Add("1SA 2SA 1KI 2KI 1CH 2CH", (Kind.Doves, 0.6), (Kind.Wind, 0.6));                     // on the walls of the city
        Add("EZR NEH EST", (Kind.Doves, 0.5), (Kind.Fire, 0.5));
        Add("JOB", (Kind.Wind, 1), (Kind.Thunder, 0.7));                                         // out of the storm
        Add("PSA", (Kind.Brook, 0.8), (Kind.Birds, 0.5));                                        // the still waters
        Add("PRO ECC", (Kind.Leaves, 0.7), (Kind.Doves, 0.4));
        Add("SNG", (Kind.Birds, 0.8), (Kind.Leaves, 0.5), (Kind.Doves, 0.4));                    // "the voice of the turtledove"
        Add("ISA JER EZK DAN", (Kind.Wind, 0.9), (Kind.Thunder, 0.4));
        Add("LAM", (Kind.Wind, 0.7), (Kind.Rain, 0.35));
        Add("HOS AMO MIC HAG MAL", (Kind.Crickets, 0.4), (Kind.Wind, 0.6));                      // the fields and the watchtower at night
        Add("JOL OBA NAM HAB ZEP ZEC", (Kind.Wind, 0.9), (Kind.Crickets, 0.25));
        Add("JON", (Kind.Sea, 1), (Kind.Wind, 0.3));
        Add("MAT MRK LUK JHN", (Kind.Lake, 1), (Kind.Birds, 0.3));                               // the Sea of Galilee
        Add("ACT", (Kind.Sea, 1), (Kind.Wind, 0.35));
        Add("ROM 1CO 2CO GAL EPH PHP COL 1TH 2TH 1TI 2TI TIT PHM", (Kind.Fire, 0.7), (Kind.Crickets, 0.3));   // letters written at night
        Add("HEB JAS 1PE 2PE 1JN 2JN 3JN JUD", (Kind.Leaves, 0.8), (Kind.Birds, 0.35));
        Add("REV", (Kind.Light, 1), (Kind.Sea, 0.35));                                           // the sea of glass
        return d;
    }

    public static IReadOnlyList<Layer> Of(string book, bool rain = false)
    {
        IReadOnlyList<Layer> layers = Books.GetValueOrDefault(book) ?? [new(Kind.Leaves, 0.8), new(Kind.Birds, 0.3)];
        // in the rain birds and crickets are silent and everything else steps back
        return rain ? [new(Kind.Rain, 1), .. layers.Where(l => l.Kind is not (Kind.Birds or Kind.Doves or Kind.Crickets or Kind.Rain)).Select(l => l with { Gain = l.Gain * 0.45 })] : layers;
    }

    /// <summary>The background of a book as one loop (16 bit, mono, <see cref="Rate"/>); every book gets its own turn of the same place.</summary>
    public static short[] Loop(string book, bool rain = false, int seconds = LoopSeconds)
    {
        var seed = 17; foreach (var c in book) seed = seed * 31 + c;
        var n = seconds * Rate;
        var mix = new float[n];
        var i = 0;
        foreach (var layer in Of(book, rain))
        {
            var sound = Render(layer.Kind, n, new Random(seed + 101 * i++));
            var gain = (float)(layer.Gain * Level(layer.Kind) / Math.Max(1e-6, Rms(sound)));
            for (var s = 0; s < n; s++) mix[s] += sound[s] * gain;
        }
        return Pcm(mix);
    }

    /// <summary>How loud a sound stands by itself: single calls are mostly silence between them, steady noise covers everything.</summary>
    static double Level(Kind kind) => kind switch { Kind.Birds => 0.016, Kind.Doves => 0.018, Kind.Crickets => 0.010, Kind.Thunder => 0.035, Kind.Fire => 0.030, Kind.Light => 0.045, _ => 0.045 };

    static double Rms(float[] a) { double sum = 0; foreach (var v in a) sum += v * v; return Math.Sqrt(sum / a.Length); }

    static short[] Pcm(float[] mix)
    {
        var o = new short[mix.Length];
        for (var i = 0; i < o.Length; i++) o[i] = (short)(MathF.Tanh(mix[i]) * 32767);   // (soft at the top: never a crack)
        return o;
    }

    static float[] Render(Kind kind, int n, Random r) => kind switch
    {
        Kind.Wind => Seamless(n, m => Wind(m, r, 190, 420, 0.9f)),
        Kind.Leaves => Seamless(n, m => Wind(m, r, 900, 2600, 0.7f)),
        Kind.Lake => Seamless(n, m => Water(m, r, 3.4, 420, 1500, 0.25f)),
        Kind.Sea => Seamless(n, m => Water(m, r, 7.5, 260, 1900, 0.18f)),
        Kind.Rain => Rain(n, r),
        Kind.Brook => Brook(n, r),
        Kind.Fire => Fire(n, r),
        Kind.Crickets => Crickets(n, r),
        Kind.Birds => Birds(n, r),
        Kind.Doves => Doves(n, r),
        Kind.Thunder => Thunder(n, r),
        _ => Light(n, r),
    };

    /// <summary>Makes a loop of a steady sound: a little more is made, and its end runs over into the beginning.</summary>
    static float[] Seamless(int n, Func<int, float[]> make)
    {
        var over = Math.Min(3 * Rate, n / 3);
        var a = make(n + over);
        for (var i = 0; i < over; i++)
        {
            var t = (i + 0.5f) / over * MathF.PI / 2;
            a[i] = a[i] * MathF.Sin(t) + a[n + i] * MathF.Cos(t);
        }
        return a[..n];
    }

    static float White(Random r) => r.NextSingle() * 2 - 1;

    /// <summary>A slow wandering between 0 and 1 (a new aim every few seconds, softly reached).</summary>
    sealed class Drift(Random r, double seconds)
    {
        float _from = r.NextSingle(), _to = r.NextSingle(); int _at, _len = (int)(seconds * Rate * (0.6 + 0.8 * r.NextDouble()));
        public float Next()
        {
            if (++_at >= _len) { _at = 0; _from = _to; _to = r.NextSingle(); _len = (int)(seconds * Rate * (0.6 + 0.8 * r.NextDouble())); }
            var t = (float)_at / _len;
            return _from + (_to - _from) * t * t * (3 - 2 * t);
        }
    }

    /// <summary>A filter that lets through what lies around a pitch (and gives the low part as well).</summary>
    struct Band
    {
        float _low, _band;
        public float Low => _low;
        public float Next(float x, float freq, float damp)
        {
            var f = 2 * MathF.Sin(MathF.PI * MathF.Min(freq, Rate / 7f) / Rate);
            _low += f * _band; var high = x - _low - damp * _band; _band += f * high;
            return _band;
        }
    }

    static float[] Wind(int n, Random r, float low, float high, float damp)
    {
        var a = new float[n]; var pitch = new Drift(r, 4.5); var gust = new Drift(r, 3.2); var band = new Band(); var second = new Band();
        for (var i = 0; i < n; i++)
        {
            var p = pitch.Next(); var g = gust.Next();
            var f = low + (high - low) * (0.6f * p + 0.4f * g);
            var x = White(r);
            a[i] = (band.Next(x, f, damp) + 0.35f * second.Next(x, f * 2.3f, 0.8f)) * (0.28f + 0.72f * g * g);
        }
        return a;
    }

    /// <summary>Waves that come in, break softly and run out.</summary>
    static float[] Water(int n, Random r, double every, float low, float high, float ground)
    {
        var a = new float[n]; var swell = new float[n];
        for (double t = -every; t * Rate < n; t += every * (0.75 + 0.5 * r.NextDouble()))
        {
            var rise = every * (0.30 + 0.1 * r.NextDouble()); var fall = every * (0.75 + 0.3 * r.NextDouble()); var size = 0.55f + 0.45f * r.NextSingle();
            for (var i = Math.Max(0, (int)(t * Rate)); i < Math.Min(n, (int)((t + rise + fall) * Rate)); i++)
            {
                var u = i / (double)Rate - t;
                var e = u < rise ? Math.Pow(Math.Sin(Math.PI / 2 * u / rise), 2) : Math.Pow(Math.Cos(Math.PI / 2 * (u - rise) / fall), 2.6);
                swell[i] = Math.Max(swell[i], size * (float)e);
            }
        }
        var body = new Band(); var foam = new Band(); float s = 0;
        for (var i = 0; i < n; i++)
        {
            s += (swell[i] - s) * 0.0006f;   // two waves that meet leave no edge
            var x = White(r);
            a[i] = body.Next(x, low + 380 * s, 1.1f) * (ground + s) + 0.55f * foam.Next(x, high + 1400 * s, 1.3f) * s * s;
        }
        return a;
    }

    static float[] Rain(int n, Random r)
    {
        var a = Seamless(n, m =>
        {
            var b = new float[m]; var band = new Band(); var soft = new Drift(r, 6);
            for (var i = 0; i < m; i++) b[i] = band.Next(White(r), 2600, 1.6f) * (0.75f + 0.25f * soft.Next());
            return b;
        });
        Scale(a, 0.10);
        // single drops, close by
        for (var i = 0; i < n / (double)Rate * 34; i++) Tone(a, r.Next(n), 0.012 + 0.02 * r.NextDouble(), 900 + 2600 * r.NextDouble(), -0.25, 0.10 * r.NextDouble() * r.NextDouble());
        return a;
    }

    static float[] Brook(int n, Random r)
    {
        var a = Seamless(n, m => Wind(m, r, 700, 1100, 1.2f));
        Scale(a, 0.035);
        // many small bubbles, each a short tone that rises a little
        for (var i = 0; i < n / (double)Rate * 95; i++) Tone(a, r.Next(n), 0.02 + 0.05 * r.NextDouble(), 380 + 1500 * Math.Pow(r.NextDouble(), 1.6), 0.12 + 0.2 * r.NextDouble(), 0.055 * r.NextDouble());
        return a;
    }

    static float[] Fire(int n, Random r)
    {
        var a = Seamless(n, m => Wind(m, r, 110, 240, 1.2f));
        Scale(a, 0.05);
        for (double t = 0; t * Rate < n; t += -Math.Log(1 - r.NextDouble()) / 7)
        {
            var at = (int)(t * Rate); var loud = 0.35 * Math.Pow(r.NextDouble(), 3) + 0.02; var len = (int)(Rate * (0.002 + 0.012 * r.NextDouble()));
            var band = new Band(); var f = 900 + 2600 * r.NextSingle();
            for (var i = 0; i < len * 4; i++) a[(at + i) % n] += band.Next(White(r), f, 0.5f) * (float)(loud * Math.Exp(-i / (double)len) * Math.Min(1, i / 12.0));
        }
        return a;
    }

    static float[] Crickets(int n, Random r)
    {
        var a = new float[n];
        for (var voice = 0; voice < 4; voice++)
        {
            var f = 3900 + 700 * r.NextDouble(); var loud = 0.4 + 0.6 * r.NextDouble(); var pause = 0.55 + 0.5 * r.NextDouble();
            var count = (int)(n / (double)Rate / pause);
            for (var c = 0; c < count; c++)
            {
                if (r.NextDouble() < 0.18) continue;
                for (var p = 0; p < 3; p++) Tone(a, (int)((c + 0.04 * r.NextDouble()) * n / count) + (int)(p * 0.045 * Rate), 0.028, f, 0, 0.25 * loud, bell: false);
            }
        }
        return a;
    }

    static float[] Birds(int n, Random r)
    {
        var a = new float[n]; var singers = Enumerable.Range(0, 4).Select(_ => (F: 2300 + 1900 * r.NextDouble(), Loud: 0.25 + 0.75 * r.NextDouble(), Way: r.NextDouble() < 0.5 ? -1 : 1)).ToArray();
        for (double t = 0.5; t < n / (double)Rate - 1; t += 1.4 + 3.6 * r.NextDouble())
        {
            var (f, loud, way) = singers[r.Next(singers.Length)]; var at = t; var notes = r.Next(2, 6); var step = 0.09 + 0.09 * r.NextDouble();
            for (var i = 0; i < notes; i++, at += step * (0.85 + 0.3 * r.NextDouble()))
                Tone(a, (int)(at * Rate), step * 0.7, f * (1 + 0.09 * way * i * (i % 2 == 0 ? 1 : 0.4)), way * (0.10 + 0.14 * r.NextDouble()), 0.4 * loud, bell: false);
        }
        Echo(a);
        return a;
    }

    static float[] Doves(int n, Random r)
    {
        var a = new float[n];
        for (double t = 1; t < n / (double)Rate - 4; t += 5 + 6 * r.NextDouble())
        {
            var f = 420 + 70 * r.NextDouble(); var loud = 0.4 + 0.6 * r.NextDouble();
            foreach (var (at, len, up, l) in ((double, double, double, double)[])[(0, 0.34, 0.06, 0.6), (0.42, 0.62, 0.10, 1), (1.18, 0.40, -0.05, 0.7), (1.66, 0.42, -0.06, 0.55)])
            {
                Tone(a, (int)((t + at) * Rate), len, f * (1 + up / 2), up, 0.4 * loud * l, bell: false);
                Tone(a, (int)((t + at) * Rate), len, 2 * f * (1 + up / 2), up, 0.05 * loud * l, bell: false);
            }
        }
        Echo(a);
        return a;
    }

    /// <summary>Thunder far away: a low rolling, now and then.</summary>
    static float[] Thunder(int n, Random r)
    {
        var a = new float[n];
        for (double t = 6 + 6 * r.NextDouble(); t < n / (double)Rate - 9; t += 15 + 9 * r.NextDouble())
        {
            var len = (int)((5 + 3 * r.NextDouble()) * Rate); var band = new Band(); var roll = new Drift(r, 0.5); var at = (int)(t * Rate);
            for (var i = 0; i < len && at + i < n; i++)
            {
                var u = i / (double)len; band.Next(White(r), 75, 1.2f);
                a[at + i] += band.Low * roll.Next() * (float)(Math.Min(1, u * 7) * Math.Pow(1 - u, 1.6));
            }
        }
        return a;
    }

    /// <summary>A quiet, wide sound of light: a few pure notes that swell and fade past each other.</summary>
    static float[] Light(int n, Random r)
    {
        var a = new float[n]; var seconds = n / (double)Rate;
        foreach (var (f, l) in ((double, double)[])[(146.83, 0.8), (220, 0.9), (293.66, 0.7), (369.99, 0.45), (440, 0.4), (587.33, 0.22), (880, 0.08)])
            for (var twin = 0; twin < 2; twin++)
            {
                // whole turns in the loop: the end meets the beginning
                var turns = Math.Round((f + (twin == 0 ? -0.35 : 0.35)) * seconds); var slow = r.Next(2, 6); var phase = r.NextDouble() * Math.Tau; var start = r.NextDouble() * Math.Tau;
                for (var i = 0; i < n; i++)
                {
                    var u = i / (double)n;
                    var swell = 0.5 + 0.5 * Math.Sin(Math.Tau * slow * u + phase);
                    a[i] += (float)(l * swell * swell * Math.Sin(Math.Tau * turns * u + start));
                }
            }
        return a;
    }

    /// <summary>One short tone, placed around the end of the loop if need be. <paramref name="bend"/>: how far its pitch moves (0.1 = 10 % up).</summary>
    static void Tone(float[] a, int at, double seconds, double freq, double bend, double loud, bool bell = true)
    {
        var len = (int)(seconds * Rate * (bell ? 3 : 1)); double phase = 0;
        for (var i = 0; i < len; i++)
        {
            var u = i / (double)len;
            phase += Math.Tau * freq * (1 + bend * u) / Rate;
            var env = bell ? Math.Min(1, i / 40.0) * Math.Exp(-4.5 * u) * (1 - u) : Math.Pow(Math.Sin(Math.PI * u), 1.3);
            a[(at + i) % a.Length] += (float)(loud * env * Math.Sin(phase));
        }
    }

    static void Scale(float[] a, double rms) { var g = (float)(rms / Math.Max(1e-6, Rms(a))); for (var i = 0; i < a.Length; i++) a[i] *= g; }

    /// <summary>A little room around single calls, so that they stand outside and not in the ear.</summary>
    static void Echo(float[] a)
    {
        var dry = (float[])a.Clone();
        foreach (var (ms, g) in ((int, float)[])[(83, 0.30f), (149, 0.22f), (263, 0.14f), (419, 0.08f)])
        {
            var d = ms * Rate / 1000; float low = 0;
            for (var i = 0; i < a.Length; i++) { low += (dry[(i - d + a.Length) % a.Length] - low) * 0.35f; a[i] += g * low; }
        }
    }

    // ---- the small tones ----------------------------------------------------------------------------------------------

    // All of them are warm, low notes that swell instead of being struck: no hard beginning, hardly any high overtones, nothing above 700 Hz.

    /// <summary>Something is ticked off: two quiet notes, soon gone.</summary>
    public static short[] Tick() => Notes(1.3, 0.12, 0.35, (0, 440, 0.7), (0.09, 587.33, 1));

    /// <summary>A whole book is read: a chord that opens upwards.</summary>
    public static short[] BookDone() => Notes(4.6, 0.24, 1.3, (0, 146.83, 0.7), (0.05, 293.66, 1), (0.24, 369.99, 0.8), (0.44, 440, 0.8), (0.66, 587.33, 0.75));

    /// <summary>The time is up: a calm bell figure, and once more like an answer from further away.</summary>
    public static short[] TimerDone() => Notes(6.5, 0.26, 1.2,
        (0, 293.66, 0.7), (0, 440, 0.8), (0.42, 587.33, 0.9), (0.84, 493.88, 0.8), (1.26, 369.99, 0.8),
        (2.7, 293.66, 0.4), (2.7, 440, 0.45), (3.12, 587.33, 0.5), (3.54, 440, 0.45));

    /// <summary>The next part of a program begins: two notes upwards, shorter than the end of a timer.</summary>
    public static short[] NextPart() => Notes(3.2, 0.24, 1.0, (0, 293.66, 0.6), (0, 369.99, 0.8), (0.38, 440, 0.6), (0.38, 554.37, 0.45));

    /// <summary>Notes at their times (seconds) with their pitch and weight; the loudest point of the whole is <paramref name="peak"/>, a note rings for about <paramref name="ring"/> seconds.</summary>
    static short[] Notes(double seconds, double peak, double ring, params (double At, double Freq, double Loud)[] notes)
    {
        var a = new float[(int)(seconds * Rate)];
        foreach (var (at, f, loud) in notes)
        {
            var from = (int)(at * Rate); var r = ring * Math.Sqrt(440 / f);
            for (var i = from; i < a.Length; i++)
            {
                var t = (i - from) / (double)Rate;
                var swell = t < 0.022 ? 0.5 - 0.5 * Math.Cos(Math.PI * t / 0.022) : 1;
                // two strings a hair apart (that makes it warm) and a little of the first overtones, which are gone sooner
                a[i] += (float)(loud * swell * (
                    Math.Exp(-t / r) * (0.6 * Math.Sin(Math.Tau * f * t) + 0.4 * Math.Sin(Math.Tau * f * 1.0016 * t))
                    + 0.14 * Math.Exp(-t / (r * 0.45)) * Math.Sin(Math.Tau * 2 * f * t)
                    + 0.03 * Math.Exp(-t / (r * 0.2)) * Math.Sin(Math.Tau * 3 * f * t)));
            }
        }
        Room(a);
        var fade = Math.Min(a.Length, (int)(Rate * Math.Min(0.8, seconds * 0.3)));
        for (var i = 0; i < fade; i++) { var t = i / (float)fade; a[a.Length - 1 - i] *= t * t * (3 - 2 * t); }
        var top = a.Max(Math.Abs);
        for (var i = 0; i < a.Length; i++) a[i] *= (float)peak / top;
        return Pcm(a);
    }

    /// <summary>A soft room behind the notes: many dull reflections that run into each other, no single echo.</summary>
    static void Room(float[] a)
    {
        var wet = new float[a.Length];
        foreach (var ms in (double[])[37.1, 43.7, 53.3, 61.9])
        {
            var line = new float[(int)(ms * Rate / 1000)]; var g = (float)Math.Pow(0.001, ms / 1000 / 1.6); float dull = 0;   // silent after 1.6 s
            for (int i = 0, k = 0; i < a.Length; i++)
            {
                var o = line[k]; wet[i] += o * 0.25f;
                dull += (o - dull) * 0.4f; line[k] = a[i] + dull * g;
                if (++k == line.Length) k = 0;
            }
        }
        foreach (var ms in (double[])[5.3, 12.7])
        {
            var line = new float[(int)(ms * Rate / 1000)];
            for (int i = 0, k = 0; i < a.Length; i++)
            {
                var o = line[k] - 0.6f * wet[i]; line[k] = wet[i] + 0.6f * o; wet[i] = o;
                if (++k == line.Length) k = 0;
            }
        }
        for (var i = 0; i < a.Length; i++) a[i] += 0.3f * wet[i];
    }
}
