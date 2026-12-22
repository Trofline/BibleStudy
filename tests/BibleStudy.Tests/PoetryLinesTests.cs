using System.Reflection;
using System.Text.Json;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;

namespace BibleStudy.Tests;

public class PoetryLinesTests
{
    static string[] Lines(string text)
    {
        var cuts = PoetryLines.Find(text).Select(s => s.Offset).Prepend(0).Append(text.Length).ToList();
        return [.. cuts.Zip(cuts.Skip(1), (a, b) => text[a..b].Trim())];
    }

    [Fact]
    public void A_verse_breaks_at_its_thoughts() =>
        Assert.Equal(["Er weidet mich auf einer grünen Aue", "und führet mich zum frischen Wasser."],
            Lines("Er weidet mich auf einer grünen Aue und führet mich zum frischen Wasser.".Replace(" und", "; und")).Select(l => l.TrimEnd(';')));

    [Fact]
    public void One_long_sentence_breaks_at_the_comma_in_the_middle()
    {
        const string text = "Wohl dem, der nicht wandelt im Rat der Gottlosen, noch tritt auf den Weg der Sünder";
        var start = Assert.Single(PoetryLines.Find(text));
        Assert.Equal(2, start.Level);
        Assert.StartsWith("noch tritt", text[start.Offset..]);
    }

    [Theory]
    [InlineData("Lobet den HERRN!")]
    [InlineData("Ein Psalm Davids. Amen.")]
    [InlineData("יְהוָה רֹעִי לֹא אֶחְסָר; בִּנְאוֹת דֶּשֶׁא יַרְבִּיצֵנִי עַל מֵי מְנֻחוֹת")]
    [InlineData("")]
    public void Short_verses_and_scripts_from_the_right_stay_whole(string text) => Assert.Empty(PoetryLines.Find(text));

    [Fact]
    public void Nothing_of_the_text_is_lost_and_no_line_is_tiny()
    {
        foreach (var text in new[]
                 {
                     "Und ob ich schon wanderte im finstern Tal, fürchte ich kein Unglück; denn du bist bei mir, dein Stecken und Stab trösten mich.",
                     "„Warum toben die Heiden?“ sprach er: Und die Leute reden so vergeblich! 3,5 Ellen.",
                 })
        {
            var starts = PoetryLines.Find(text);
            Assert.True(starts.Count > 0);
            Assert.Equal(starts.Select(s => s.Offset).Distinct().Order(), starts.Select(s => s.Offset));
            Assert.All(starts, s => { Assert.InRange(s.Offset, 1, text.Length - 1); Assert.True(char.IsWhiteSpace(text[s.Offset - 1])); Assert.False(char.IsWhiteSpace(text[s.Offset])); });
            Assert.All(Lines(text), l => Assert.True(l.Length >= 12, l));
        }
    }

    [Theory]
    [InlineData("PSA", 23, true)]
    [InlineData("JOB", 1, false)]
    [InlineData("JOB", 38, true)]
    [InlineData("JHN", 1, false)]
    public void Poetry_is_known_by_its_book(string book, int chapter, bool poetic) => Assert.Equal(poetic, PoetryLines.IsPoetic(book, chapter));

    [Fact]
    public void The_lines_of_a_translation_are_kept()
    {
        using var doc = JsonDocument.Parse("""{"content":[{"type":"verse","number":1,"content":[{"text":"The LORD is my shepherd;","poem":1},{"lineBreak":true},{"text":"I shall not want.","poem":2}]}]}""");
        var parse = typeof(HelloAoProvider).GetMethod("ParseVerses", BindingFlags.NonPublic | BindingFlags.Static)!;
        var verse = ((System.Collections.IEnumerable)parse.Invoke(null, [doc.RootElement, null])!).Cast<Verse>().Single();
        var start = Assert.Single(PoetryLines.Marked(verse.Segments));
        Assert.Equal(2, start.Level);
        Assert.StartsWith("I shall", string.Concat(verse.Segments.Select(s => s.Text))[start.Offset..]);
    }
}
