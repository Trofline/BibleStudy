using BibleStudy.Core.Sound;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

public class SoundscapeTests
{
    static double Rms(short[] a) => Math.Sqrt(a.Average(x => (double)x * x)) / 32768;

    [Theory]
    [InlineData("GEN", false), InlineData("EXO", false), InlineData("PSA", false), InlineData("JHN", false), InlineData("ACT", true), InlineData("ROM", false), InlineData("REV", false), InlineData("JOB", false), InlineData("XYZ", false)]
    public void ABackgroundIsQuietNeverCracksAndHasNoSeam(string book, bool rain)
    {
        var loop = Soundscape.Loop(book, rain, seconds: 12);
        Assert.Equal(12 * Soundscape.Rate, loop.Length);
        Assert.InRange(Rms(loop), 0.008, 0.08);
        Assert.True(loop.Max(x => Math.Abs((int)x)) < 30000);
        // the step from the end to the beginning is no larger than the largest one inside
        var inside = 0; for (var i = 1; i < loop.Length; i++) inside = Math.Max(inside, Math.Abs(loop[i] - loop[i - 1]));
        Assert.True(Math.Abs(loop[0] - loop[^1]) <= inside);
    }

    [Fact]
    public void EveryBookHasItsOwnSoundAndAlwaysTheSame()
    {
        Assert.Equal(Soundscape.Loop("MAT", seconds: 4), Soundscape.Loop("MAT", seconds: 4));
        Assert.NotEqual(Soundscape.Loop("MAT", seconds: 4), Soundscape.Loop("MRK", seconds: 4));
        Assert.Equal(Soundscape.Kind.Rain, Soundscape.Of("PSA", rain: true)[0].Kind);
        Assert.DoesNotContain(Soundscape.Of("PSA", rain: true), l => l.Kind == Soundscape.Kind.Birds);
    }

    [Fact]
    public void TheBackgroundFadesInAndOutAndThenTheSpeakerMayClose()
    {
        var mixer = new SoundMixer(); var loop = Enumerable.Repeat((short)10000, Soundscape.Rate).ToArray();
        Assert.True(mixer.Silent);
        mixer.Background(loop, fadeSeconds: 0.4);
        Assert.True(mixer.Next()[0] < 100);
        for (var i = 0; i < 10; i++) mixer.Next();
        Assert.InRange(mixer.Next()[5], 9990, 10000);
        mixer.Background(null, fadeSeconds: 0.4);
        for (var i = 0; i < 12; i++) mixer.Next();
        Assert.True(mixer.Silent);
    }

    [Fact]
    public void TheTonesEndByThemselves()
    {
        var mixer = new SoundMixer();
        mixer.Play(Soundscape.Tick()); mixer.Play(Soundscape.BookDone());
        for (var i = 0; i < 120; i++) mixer.Next();   // 4.8 s: a little longer than the longest of the two
        Assert.True(mixer.Silent);
        Assert.InRange(Soundscape.Tick()[^1], -40, 40);
        Assert.True(Soundscape.BookDone().Max(x => Math.Abs((int)x)) < 26000);
    }

    public static TheoryData<string> Tones => ["Tick", "BookDone", "TimerDone", "NextPart"];

    static short[] Tone(string name) => name switch { "Tick" => Soundscape.Tick(), "BookDone" => Soundscape.BookDone(), "TimerDone" => Soundscape.TimerDone(), _ => Soundscape.NextPart() };

    [Theory, MemberData(nameof(Tones))]
    public void AToneIsSoftNeverABeep(string name)
    {
        var a = Tone(name);
        Assert.InRange(a.Max(x => Math.Abs((int)x)) / 32768.0, 0.05, 0.27);
        // it swells: the first 3 ms are nearly silent, and it ends in silence
        Assert.True(a.Take(Soundscape.Rate * 3 / 1000).Max(x => Math.Abs((int)x)) < 1000);
        Assert.InRange(a[^1], -10, 10);
        // nothing shrill: what is left above about 2 kHz is a small part of the whole
        double low = 0, high = 0; var k = 1 - Math.Exp(-Math.Tau * 2000 / Soundscape.Rate); double y = 0, z = 0;
        foreach (var x in a) { y += k * (x - y); z += k * (y - z); low += z * z; high += (x - y) * (x - y); }
        Assert.True(high < low * 0.12, $"{high / low:0.000}");
    }

    [Fact]
    public void TheBackgroundIsOffUntilItIsWantedTheRestIsOn()
    {
        var s = new AppSettings();
        Assert.False(s.BookAmbience);
        Assert.True(s.SoundTones && s.QuietMode && s.SceneSeasons && s.SceneWeather);
    }

    [Fact]
    public void TheFirstInstalledPlayerIsTakenOnLinux()
    {
        Assert.Equal("aplay", PipeSpeaker.Find(32000, exe => exe == "aplay")!.Value.Exe);
        Assert.Null(PipeSpeaker.Find(32000, _ => false));
    }

    [Fact]
    public void TheSpeakerOfAMacAsksForSound()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var asked = 0;
        try
        {
            using var speaker = new AppleSpeaker(() => { Interlocked.Increment(ref asked); return new short[SoundMixer.Frame]; }, Soundscape.Rate, SoundMixer.Frame);
            Thread.Sleep(300);
        }
        catch (InvalidOperationException) { /* a build machine without a sound device */ }
        Assert.True(asked > 0);
    }
}
