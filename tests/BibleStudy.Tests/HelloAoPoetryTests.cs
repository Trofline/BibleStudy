using System.Reflection;
using System.Text.Json;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;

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
}
