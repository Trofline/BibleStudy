using System.Reflection;
using System.Text.Json;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

public class HelloAoPoetryTests
{
    static string Text(string contentJson)
    {
        using var doc = JsonDocument.Parse($$"""{"content":[{"type":"verse","number":36,"content":{{contentJson}}}]}""");
        var parse = typeof(HelloAoProvider).GetMethod("ParseVerses", BindingFlags.NonPublic | BindingFlags.Static)!;
        var verses = (System.Collections.IEnumerable)parse.Invoke(null, [doc.RootElement, null])!;
        var v = verses.Cast<Verse>().Single();
        return string.Concat(v.Segments.Select(s => s.Text));
    }

    [Fact]
    public void Lines_of_poetry_keep_a_space_between_them() =>
        Assert.Equal("As it is written: “For Your sake we face death all day long",
            Text("""["As it is written:",{"text":"“For Your sake","poem":1},{"lineBreak":true},{"text":"we face death all day long","poem":2}]"""));

    [Fact]
    public void Plain_parts_are_left_as_they_are() =>
        Assert.Equal("In the beginning God", Text("""["In the beginning ",{"text":"God"}]"""));

    [Theory]
    [InlineData("“Nothing evil,” said Jesus,", "“and I say", "“Nothing evil,” said Jesus, “and I say")]
    [InlineData("And Jesus answering said unto him,", "Suffer it", "And Jesus answering said unto him, Suffer it")]
    [InlineData("right at", "the door.", "right at the door.")]
    [InlineData("„Folge mir nach!“", "sagte er", "„Folge mir nach!“ sagte er")]
    [InlineData("Jésus dit: “", "Suis-moi", "Jésus dit: “Suis-moi")]
    [InlineData("auf ewig", "; und der Herr", "auf ewig; und der Herr")]
    [InlineData("a ti nah", ".", "a ti nah.")]
    [InlineData("l’", "homme", "l’homme")]
    [InlineData("耶穌對他說：", "「你往西羅亞池子裡去洗。」", "耶穌對他說：「你往西羅亞池子裡去洗。」")]
    [InlineData("เรา", "บอก", "เราบอก")]
    [InlineData("पोक।”", "ये बातें", "पोक।” ये बातें")]
    public void The_words_of_Jesus_have_their_spaces(string before, string after, string whole)
    {
        Assert.Equal(whole, Text($$"""["{{before}}",{"text":"{{after}}","wordsOfJesus":true}]"""));
        Assert.Equal(whole, Text($$"""["{{before}}",{"noteId":1},"{{after}}"]"""));   // and so around a footnote
    }

    static Mark MarkOf(string text, int start, int end, int last = 0) => new(1, "BSB", new VerseRef("MRK", 1, 1), start, end, text, "#FFFF00", "", null, [], last);

    [Fact]
    public void Marks_stay_at_their_words_when_a_space_is_added()
    {
        const string now = "said Jesus, “and I say and I go";
        Mark Settled(Mark m) => MarkLogic.Settle(m, v => v == 1 ? now : "He went, “home at once");
        var behind = Settled(MarkOf("I say", 16, 21));
        Assert.Equal("I say", now[behind.Start..behind.End]);
        var over = Settled(MarkOf("Jesus,“and", 5, 15));
        Assert.Equal("Jesus, “and", now[over.Start..over.End]);
        var untouched = MarkOf("said", 0, 4);
        Assert.Same(untouched, Settled(untouched));
        var other = MarkOf("something else", 3, 9);
        Assert.Same(other, Settled(other));
        var several = Settled(MarkOf("I go He went,“home", 26, 13, 2));
        Assert.Equal("I go", now[several.Start..]);
        Assert.Equal("He went, “home", "He went, “home at once"[..several.End]);
    }
}
