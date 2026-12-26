using BibleStudy.Core.Ai;

namespace BibleStudy.Tests;

/// <summary>What the AI built into a phone gets to read: it must fit, and the most important must be in it.</summary>
public class DeviceAiTests
{
    static DeviceAiPassage P(string r, int letters) => new(r, string.Concat(Enumerable.Repeat("Wort ", letters / 5)));

    static int Size(DeviceAiRequest r) => DeviceAiPrompt.EstimateTokens(DeviceAiPrompt.Flat(r)) + r.MaxAnswerTokens;

    [Fact]
    public void QuestionPassagesAndStanceAreInIt()
    {
        var r = DeviceAiPrompt.Build("Mein Standpunkt.", "de", [], [new("Johannes 3:16", "Denn so sehr hat Gott die Welt geliebt")], "Was heißt das?", 4096);
        Assert.Contains("Mein Standpunkt.", r.Instructions);
        Assert.Contains("German", r.Instructions);
        Assert.Contains("[Johannes 3:16] Denn so sehr", r.Prompt);
        Assert.EndsWith("Was heißt das?", r.Prompt);
        Assert.Single(r.Passages);
    }

    [Theory]
    [InlineData(4096)]
    [InlineData(8192)]
    public void EverythingFitsIntoWhatThePhoneReads(int context)
    {
        var history = Enumerable.Range(1, 30).Select(i => new DeviceAiTurn($"Frage {i}", new string('a', 900))).ToList();
        var passages = Enumerable.Range(1, 40).Select(i => P($"Psalm {i}", 700)).ToList();
        var r = DeviceAiPrompt.Build(BibleStudy.Core.Storage.AppSettings.DefaultAiContext, "de", history, passages, "Und was bedeutet das?", context);
        Assert.True(Size(r) <= context, $"{Size(r)} of {context}");
        Assert.NotEmpty(r.Passages);
        Assert.Equal("Psalm 1", r.Passages[0].Reference);        // the most important passage
        Assert.Equal("Frage 30", r.History[^1].Question);        // the latest question
    }

    [Fact]
    public void ALongChapterIsGivenAsFarAsItFits()
    {
        var r = DeviceAiPrompt.Build("", "de", [], [P("Psalm 119", 60_000)], "Fasse dieses Kapitel zusammen", 4096);
        Assert.EndsWith("…", Assert.Single(r.Passages).Text);
        Assert.True(Size(r) <= 4096);
    }

    [Fact]
    public void AQuestionThatIsTooLongSaysSo() =>
        Assert.Throws<AiApiException>(() => DeviceAiPrompt.Build("", "de", [], [], new string('a', 20_000), 4096));

    [Fact]
    public void OtherScriptsCountMoreTokens()
    {
        Assert.True(DeviceAiPrompt.EstimateTokens("λόγος") > DeviceAiPrompt.EstimateTokens("logos"));
        Assert.True(DeviceAiPrompt.EstimateTokens("слово") > DeviceAiPrompt.EstimateTokens("slovo"));
    }

    [Fact]
    public void ALongNoteIsCutIntoPartsWithoutLosingAWord()
    {
        var text = string.Join("\n\n", Enumerable.Range(1, 40).Select(i => $"Absatz {i}. " + string.Concat(Enumerable.Repeat($"Satz {i} sagt etwas. ", 12)).Trim()));
        var parts = DeviceAiPrompt.Split(text, 4096);
        Assert.True(parts.Count > 1);
        Assert.All(parts, p => Assert.True(DeviceAiPrompt.EstimateTokens(p) <= 4096 / 3));
        static string[] Words(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(Words(text), Words(string.Join(" ", parts)));
        Assert.Equal(["kurz"], DeviceAiPrompt.Split("kurz", 4096));
    }

    [Fact]
    public void SplittingEndsEvenWithoutSpaces() => Assert.Equal(20_000, DeviceAiPrompt.Split(new string('ж', 20_000), 4096).Sum(p => p.Length));
}
