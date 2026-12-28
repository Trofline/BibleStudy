using BibleStudy.Core;

namespace BibleStudy.Tests;

public class SystemVoiceTests
{
    const string Say = """
        Albert              en_US    # Hello! My name is Albert.
        Anna                de_DE    # Hallo! Ich heiße Anna.
        Bad News            en_US    # Hello! My name is Bad News.
        Eddy (German (Germany)) de_DE    # Hallo! Ich heiße Eddy.
        Petra (Premium)     de_DE    # Hallo! Ich heiße Petra.
        Majed               ar_001   # مرحبًا! اسمي ماجد.
        Samantha            en_US    # Hello! My name is Samantha.
        """;

    [Fact]
    public void TheListOfAMacIsRead()
    {
        var v = SystemVoice.ParseSay(Say);
        Assert.Equal(7, v.Count);
        Assert.Contains(new("Eddy (German (Germany))", "de_DE"), v);
        Assert.Equal("Petra (Premium)", SystemVoice.Choose(v, "de")!.Name);
        Assert.Equal("Samantha", SystemVoice.Choose(v, "en")!.Name);   // not "Albert" or "Bad News"
        Assert.Equal("Majed", SystemVoice.Choose(v, "ar")!.Name);
        Assert.Null(SystemVoice.Choose(v, "ru"));
        Assert.Null(SystemVoice.Choose(v, null));
    }

    [Fact]
    public void TheTableOfEspeakIsRead()
    {
        var v = SystemVoice.ParseEspeak("""
            Pty Language       Age/Gender VoiceName          File                 Other Languages
             5  de              --/M      German             gmw/de
             5  en-gb           --/M      English_(Great_Britain) gmw/en               (en 2)
             5  en-gb-scotland  --/M      English_(Scotland) gmw/en-GB-scotland   (en 4)
             5  grc             --/M      Greek_(Ancient)    grk/grc
            """);
        Assert.Equal("de", SystemVoice.Choose(v, "de")!.Name);
        Assert.Equal("en-gb", SystemVoice.Choose(v, "en")!.Name);
        Assert.Equal("grc", SystemVoice.Choose(v, "grc")!.Name);
    }

    [Fact]
    public void TheTextIsNeverTakenForAnOption()
    {
        Assert.True(SystemVoice.Command(SystemVoice.Kind.Say, "Anna", "de", 0, "-x").Stdin);
        var (args, stdin) = SystemVoice.Command(SystemVoice.Kind.SpeechDispatcher, null, "de", 2, "-x");
        Assert.False(stdin);
        Assert.Equal(["--", "-x"], args[^2..]);
        Assert.Equal(["-l", "de"], args[..2]);
    }

    [Fact]
    public void FasterIsFaster() => Assert.True(SystemVoice.WordsPerMinute(-5) < 170 && SystemVoice.WordsPerMinute(0) == 170 && SystemVoice.WordsPerMinute(8) > 170);

    [Fact]
    public void WhatIsInstalledIsUsed()
    {
        Assert.Equal(SystemVoice.Kind.Say, SystemVoice.Find(true, n => "/usr/bin/" + n)!.Kind);
        Assert.Equal(SystemVoice.Kind.Espeak, SystemVoice.Find(false, n => n == "espeak" ? "/usr/bin/espeak" : null)!.Kind);
        Assert.Equal(SystemVoice.Kind.SpeechDispatcher, SystemVoice.Find(false, n => n == "spd-say" ? "/usr/bin/spd-say" : null)!.Kind);
        Assert.Null(SystemVoice.Find(false, _ => null));
    }

    [Fact]
    public async Task ARealMacHasVoices()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var engine = SystemVoice.Find();
        Assert.Equal(SystemVoice.Kind.Say, engine!.Kind);
        var voices = await SystemVoice.VoicesAsync(engine);
        Assert.NotNull(SystemVoice.Choose(voices, "en"));
    }
}
