using System.Text.Json;
using BibleStudy.Core;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

/// <summary>Reading with assigned roles: who speaks where, the text cut at the right places, a fair distribution.</summary>
public class RoleReadingTests
{
    static string Name(int role) => role == RoleReading.Narrator ? "-" : RoleReading.Roles[role].Name("en");
    static List<string> Script(string book, int chapter, int last, params (int, int, string)[] verses) =>
        [.. RoleReading.Divide(book, chapter, last, verses).Select(p => $"{p.Verse} {Name(p.Role)}: {p.Text}")];

    [Fact]
    public void A_text_without_quotation_marks_is_cut_at_the_colons()
    {
        Assert.Equal(
        [
            "5 -: Sie antworteten ihm:", "5 Soldiers: Jesum von Nazareth.", "5 -: Jesus spricht zu ihnen:", "5 Jesus: Ich bin's!", "5 -: Judas aber, der ihn verriet, stand auch bei ihnen.",
            "29 -: Da ging Pilatus zu ihnen heraus und sprach:", "29 Pilate: Was bringet ihr für Klage wider diesen Menschen?",
        ], Script("JHN", 18, 40,
            (5, 0, "Sie antworteten ihm: Jesum von Nazareth. Jesus spricht zu ihnen: Ich bin's! Judas aber, der ihn verriet, stand auch bei ihnen."),
            (29, 0, "Da ging Pilatus zu ihnen heraus und sprach: Was bringet ihr für Klage wider diesen Menschen?")));
    }

    [Theory]
    [InlineData("“Go,” said Jesus. “Your son will live.” The man took Jesus at His word and departed.", "“Go,”", "said Jesus.", "“Your son will live.”", "The man took Jesus at His word and departed.")]
    [InlineData("„Geh“, sagte Jesus, „dein Sohn lebt.“ Der Mann glaubte dem Wort und ging.", "„Geh“,", "sagte Jesus,", "„dein Sohn lebt.“", "Der Mann glaubte dem Wort und ging.")]
    [InlineData("»Geh«, sagte Jesus, »dein Sohn lebt.« Der Mann glaubte dem Wort und ging.", "»Geh«,", "sagte Jesus,", "»dein Sohn lebt.«", "Der Mann glaubte dem Wort und ging.")]
    public void Quotation_marks_say_exactly_who_speaks_in_any_order(string text, string a, string b, string c, string d)
    {
        var parts = RoleReading.Divide("JHN", 4, 54, [(50, 0, text)]);
        Assert.Equal(["Jesus", "-", "Jesus", "-"], parts.Select(p => Name(p.Role)));
        // a comma after the closing mark may stand on either side; no word is lost or changes sides
        string Letters(string s) => string.Concat(s.Where(char.IsLetter));
        Assert.Equal(new[] { a, b, c, d }.Select(Letters), parts.Select(p => Letters(p.Text)));
    }

    [Fact]
    public void Both_ways_of_numbering_find_the_right_verse()
    {
        const string text = "Und er sprach: Laß mich gehen, denn die Morgenröte bricht an. Aber er antwortete: Ich lasse dich nicht, du segnest mich denn.";
        string[] roles = ["-", "Angel", "-", "Jacob"];
        Assert.Equal(roles, RoleReading.Divide("GEN", 32, 32, [(26, 0, text)]).Select(p => Name(p.Role)));
        Assert.Equal(roles, RoleReading.Divide("GEN", 32, 33, [(27, 0, text)]).Select(p => Name(p.Role)));
    }

    [Fact]
    public void No_word_is_lost_whatever_the_text_looks_like()
    {
        string[] texts = ["x", "Wort", "„", "a b", "Ja: „Nein“ – ›doch‹ …", "神说：「要有光。」就有了光。", "« Va », dit-il : « ton fils vit. »", "He said “never closed and more words follow here", "ended” he said and went away",
            string.Join(" ", Enumerable.Range(1, 60).Select(i => "wort" + i))];
        static string Bare(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c)));
        foreach (var (book, last) in new[] { ("GEN", 3), ("JHN", 18), ("ACT", 9), ("PSA", 2), ("REV", 22), ("MAT", 27) })
            foreach (var text in texts)
                for (var v = 1; v <= 70; v++)
                    Assert.Equal(Bare(text), Bare(string.Concat(RoleReading.Divide(book, last, 40, [(v, 0, text)]).Select(p => p.Text))));
    }

    [Fact]
    public void Verses_that_stand_together_and_chapters_without_speakers_work()
    {
        Assert.All(RoleReading.Divide("MAT", 5, 48, [(3, 5, "Selig sind drei Verse in einem.")]), p => Assert.Equal("Jesus", Name(p.Role)));
        Assert.Equal("-", Name(Assert.Single(RoleReading.Divide("1CH", 1, 54, [(1, 0, "Adam, Seth, Enosch")])).Role));
        Assert.Empty(RoleReading.Divide("JHN", 18, 40, [(1, 0, " ")]));
        Assert.True(RoleReading.HasSpeakers("JHN", 18));
    }

    [Fact]
    public void Every_role_has_a_name_in_every_language()
    {
        Assert.True(RoleReading.Roles.Count > 200);
        Assert.All(RoleReading.Roles, r => { Assert.Equal(5, r.Names.Count); Assert.All(r.Names, n => Assert.False(string.IsNullOrWhiteSpace(n))); });
        Assert.Equal("Petrus", RoleReading.Roles.Single(r => r.Name("en") == "Peter").Name("de"));
        Assert.Equal("Peter", RoleReading.Roles.Single(r => r.Name("en") == "Peter").Name("pt"));   // a language of one's own: English
        Assert.True(RoleReading.Roles.Single(r => r.Name("en") == "Crowd").Several);
        Assert.False(RoleReading.Roles.Single(r => r.Name("en") == "Jesus").Several);
    }

    static List<RolePart> Passage()
    {
        int R(string n) => RoleReading.Roles.Single(r => r.Name("en") == n).Id;
        static string W(int n) => string.Join(" ", Enumerable.Repeat("w", n));
        return [new(1, true, -1, W(40)), new(2, true, R("Jesus"), W(50)), new(3, true, -1, W(5)), new(3, false, R("Pilate"), W(30)), new(4, true, -1, W(35)), new(5, true, R("Crowd"), W(8)), new(6, true, R("Pilate"), W(10)), new(7, true, -1, W(30))];
    }

    [Fact]
    public void Everybody_reads_and_nobody_much_more_than_the_others()
    {
        var parts = Passage();
        for (var n = 1; n <= 7; n++)
        {
            var (tasks, of) = RoleReading.Tasks(parts, n);
            Assert.Equal(parts.Count, of.Length);
            Assert.Equal(208, tasks.Sum(t => t.Words));
            var readers = RoleReading.Distribute(tasks, of, n);
            Assert.Equal(Enumerable.Range(0, n), readers.Distinct().Order());
            Assert.Equal(readers.Select(r => (r + 1) % n), RoleReading.Distribute(tasks, of, n, turn: 1));
        }
        // more people than there are pieces: some listen, nothing breaks
        var many = RoleReading.Tasks(parts, 30);
        Assert.All(RoleReading.Distribute(many.Tasks, many.TaskOf, 30), r => Assert.InRange(r, 0, 29));
        // two who talk with each other are two people, when there are enough
        var (three, to) = RoleReading.Tasks(parts, 3);
        var who = RoleReading.Distribute(three, to, 3);
        int Of(string name) => who[three.FindIndex(t => Name(t.Role) == name)];
        Assert.NotEqual(Of("Jesus"), Of("Pilate"));
    }

    [Fact]
    public void The_crowd_can_be_read_by_all_together()
    {
        var (tasks, of) = RoleReading.Tasks(Passage(), 3, severalByAll: true);
        var readers = RoleReading.Distribute(tasks, of, 3, severalByAll: true);
        for (var i = 0; i < tasks.Count; i++) Assert.Equal(Name(tasks[i].Role) == "Crowd", readers[i] == -1);
    }

    [Fact]
    public void Names_are_read_as_they_are_typed_and_kept()
    {
        Assert.Equal(["Anna", "Ben", "Clara"], RoleReading.People(" Anna, Ben;Clara\nanna,, "));
        Assert.Empty(RoleReading.People(null));
        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(new AppSettings { RolePeople = "Anna, Ben", RoleCrowdByAll = true }))!;
        Assert.Equal(("Anna, Ben", true), (back.RolePeople, back.RoleCrowdByAll));
    }
}
