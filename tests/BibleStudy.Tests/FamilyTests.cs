using BibleStudy.Core;
using BibleStudy.Core.Models;

namespace BibleStudy.Tests;

/// <summary>The family tree: who stands around a person, and the names in the language of the program.</summary>
public class FamilyTests
{
    static PersonNode P(string id, string gender, string parents = "", string children = "", string partners = "", params VerseRef[] at)
    {
        static List<(string, string)> L(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => (x, x)).ToList();
        return new PersonNode(id, id, gender, null, null, L(parents), L(children), L(partners)) { References = at };
    }

    static readonly Dictionary<string, PersonNode> People = new[]
    {
        P("obed", "Male", children: "jesse"),
        P("jesse", "Male", "obed", "eliab david"),
        P("eliab", "Male", "jesse"),
        P("david", "Male", "jesse", "solomon amnon nathan", "ahinoam bathsheba"),
        P("ahinoam", "Female"), P("bathsheba", "Female"),
        P("solomon", "Male", "david bathsheba", "", "", new VerseRef("2SA", 5, 14)),
        P("nathan", "Male", "david bathsheba", "", "", new VerseRef("2SA", 5, 14), new VerseRef("LUK", 3, 31)),
        P("amnon", "Male", "david ahinoam", "", "", new VerseRef("2SA", 3, 2)),
        P("round", "Male", "about"), P("about", "Male", "round", "round"),
        P("adam", "Male", "god_1324", "", "eve"), P("eve", "Female", "god_1324", "", "adam"), P("god_1324", "Male", children: "adam eve"),
        P("chileab", "Male", "david gone"),
    }.ToDictionary(p => p.Id);

    static Task<PersonNode?> Get(string id) => Task.FromResult(People.GetValueOrDefault(id));

    [Fact]
    public async Task ThePersonStandsBetweenTheOlderAndTheYounger()
    {
        var f = (await Family.LoadAsync("david", 5, Get))!;
        Assert.Equal(["obed", "jesse"], f.Ancestors.Select(a => a.Person.Id));   // the oldest first
        Assert.False(f.HasOlder);
        Assert.Equal(["eliab"], f.Siblings.Select(s => s.Person.Id));
        Assert.Equal(["ahinoam", "bathsheba"], f.Partners.Select(p => p.Id));
        // in the order the Bible names them first; the mothers, as there are two
        Assert.Equal([("amnon", "ahinoam"), ("nathan", "bathsheba"), ("solomon", "bathsheba")], f.Children.Select(c => (c.Person.Id, c.OtherParent!.Id)));
    }

    [Fact]
    public async Task OlderGenerationsComeOnRequest()
    {
        var f = (await Family.LoadAsync("david", 1, Get))!;
        Assert.Equal("jesse", Assert.Single(f.Ancestors).Person.Id);
        Assert.True(f.HasOlder);
        // one mother for all: she is the partner on the card, not said again at every child
        Assert.All((await Family.LoadAsync("bathsheba", 1, Get))!.Children, c => Assert.Null(c.OtherParent));
    }

    [Fact]
    public async Task ACircleOrAMissingPersonDoesNoHarm()
    {
        Assert.Equal(["about"], (await Family.LoadAsync("round", 50, Get))!.Ancestors.Select(a => a.Person.Id));
        Assert.Null(await Family.LoadAsync("nobody", 3, Get));
        Assert.Null((await Family.LoadAsync("chileab", 1, Get))!.Ancestors[0].Partner);   // his mother could not be loaded
    }

    [Fact]
    public async Task TheTreeEndsWithAdam()
    {
        var f = (await Family.LoadAsync("adam", 5, Get))!;
        Assert.Empty(f.Ancestors); Assert.False(f.HasOlder); Assert.Empty(f.Siblings);
        Assert.Equal(["eve"], f.Partners.Select(p => p.Id));
    }

    [Theory]
    [InlineData("de", "jesse_903", "Isai")]
    [InlineData("de", "rehoboam_2412", "Rehabeam")]
    [InlineData("es", "solomon_2762", "Salomón")]
    [InlineData("fr", "isaac_616", "Isaac")]
    [InlineData("ru", "david_994", "Давид")]
    [InlineData("en", "david_994", "")]
    [InlineData("de", "nobody_0", "")]
    public void NamesComeInEveryLanguage(string code, string id, string name) => Assert.Equal(name, PersonNames.In(code, id));

    [Fact]
    public void TheSearchKnowsBothNames()
    {
        LexiconItem[] items = [new("people", "jesse_903", "Jesse", 47), new("people", "isaiah_617", "Isaiah", 53), new("people", "isaac_616", "Isaac", 127), new("people", "judah_1751", "Judah (patriarch)", 800),
            new("people", "queen_of_sheba_2379", "Queen of Sheba", 9), new("places", "judah_1", "Judah", 700)];
        List<string> Ids(string typed) => PersonNames.Find(items, typed).Select(i => i.Id).ToList();
        Assert.Equal("jesse_903", Ids("Isai")[0]);   // the German name, whatever the language of the program
        Assert.Equal(["judah_1751"], Ids("Judah"));
        Assert.Equal(["queen_of_sheba_2379"], Ids("Sheba"));
        Assert.Equal("isaac_616", Ids("Isa")[0]);
        Assert.Empty(Ids("  "));
    }
}
