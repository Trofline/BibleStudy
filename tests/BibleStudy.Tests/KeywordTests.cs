using BibleStudy.Core.Models;
using BibleStudy.Core.Search;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

/// <summary>Key words: found in the text by their forms and Strong's numbers, kept in the vault, merged between devices.</summary>
public class KeywordTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs_key_" + Guid.NewGuid().ToString("N"));
    public KeywordTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    VaultStore New(string name) => new(Path.Combine(_dir, name + ".db"), name);
    string CopyOf(VaultStore s) { var c = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".db"); s.BackupTo(c); return c; }

    static Keyword Key(string word, string book = "GEN", string[]? forms = null, string[]? strongs = null, long id = 0) => new(id, word, forms ?? [word], strongs ?? [], book, "heart", "#FFD54F");
    static string[] Found(string text, params Keyword[] words) => [.. new KeywordFinder(words, "GEN").Find(text).Select(h => text[h.Start..h.End])];

    [Fact]
    public void Whole_words_are_found_in_any_case()
    {
        Assert.Equal(["Bund", "bundes"], Found("Mein Bund, die Bundeslade, des bundes; verbunden.", Key("Bund", forms: ["Bund", "Bundes"])));
        Assert.Equal(["Lord"], Found("the Lord's house", Key("LORD")));
        Assert.Equal(["alliance"], Found("C’est l’alliance", Key("alliance")));
        Assert.Equal(["Gu\u0308te"], Found("seine Gu\u0308te", Key("G\u00FCte")));   // ü written as two characters in the text
    }

    [Fact]
    public void Several_words_are_one_key_word_and_come_before_a_single_one()
    {
        Assert.Equal(["Heilige Geist", "Geist"], Found("Der Heilige Geist und ein Geist. Heilige, Geist", Key("Geist"), Key("Heiliger Geist", forms: ["Heilige Geist"]))[..2]);
        Assert.Equal(["Geist"], Found("die Heilige, Geist", Key("Geist"), Key("Heiliger Geist", forms: ["Heilige Geist"])));
    }

    [Fact] public void Languages_without_spaces() => Assert.Equal(["恩典", "恩典"], Found("恩典和真理,恩典", Key("恩典")));

    [Fact]
    public void Only_in_its_book_or_in_the_whole_Bible()
    {
        Assert.Empty(new KeywordFinder([Key("Bund", "EXO")], "GEN").Find("Bund"));
        Assert.Single(new KeywordFinder([Key("Bund", "")], "GEN").Find("Bund"));
        var here = Key("Bund", id: 5);
        Assert.Same(here, new KeywordFinder([Key("Bund", "", id: 1), here], "GEN").Find("Bund").Single().Word);   // the one of the book counts
    }

    [Fact]
    public void Strongs_numbers_find_other_renderings_once()
    {
        Segment[] segments = [new("I made "), new("my covenant ", Strongs: ["H1285"]), new("a", NoteId: 1), new("and a "), new("league,", Strongs: ["H1285"])];
        var raw = MarkLogic.RawText(segments);
        var hits = new KeywordFinder([Key("covenant", strongs: ["H1285"])], "GEN").Find(segments, raw);
        Assert.Equal(["covenant", "league"], hits.Select(h => raw[h.Start..h.End]));
    }

    [Fact]
    public void Likely_forms_are_offered_first()
    {
        var forms = KeywordFinder.FormsOf("Bund", ["Bund Bund Bundes", "Bundeslade bunt Hund"]);
        Assert.Equal(["Bund", "Bundes"], forms.Where(f => f.Likely).Select(f => f.Text));
        Assert.Equal(2, forms[0].Count);
        Assert.Contains(forms, f => f is { Text: "Bundeslade", Likely: false });
        Assert.DoesNotContain(forms, f => f.Text == "Hund");
        Assert.Equal(["Rat"], KeywordFinder.FormsOf("Rat", ["Rat Rate Ratten"]).Where(f => f.Likely).Select(f => f.Text));
        Assert.Empty(KeywordFinder.FormsOf("", ["Rat"]));
    }

    [Fact]
    public void Saved_changed_and_only_once_for_a_book()
    {
        var v = New("a");
        var id = v.SaveKeyword(Key("Bund", forms: ["Bund", "Bundes"], strongs: ["H1285"]));
        var saved = v.GetKeywords().Single();
        Assert.Equal((id, "Bund", "GEN", "heart", "#FFD54F"), (saved.Id, saved.Word, saved.Book, saved.Symbol, saved.Color));
        Assert.Equal(["Bund", "Bundes"], saved.Forms); Assert.Equal(["H1285"], saved.Strongs);
        Assert.Equal(id, v.SaveKeyword(Key("Bund") with { Symbol = "ring" }));
        Assert.Equal("ring", v.GetKeywords().Single().Symbol);
        v.SaveKeyword(Key("Bund", ""));
        Assert.Equal(2, v.GetKeywords().Count);
        v.DeleteKeyword(id);
        Assert.Equal("", v.GetKeywords().Single().Book);
        v.Wipe();
        Assert.Empty(v.GetKeywords());
    }

    [Fact]
    public void Merged_in_three_ways()
    {
        var pc = New("pc");
        pc.SaveKeyword(Key("Bund")); pc.SaveKeyword(Key("Gnade")); pc.SaveKeyword(Key("Same"));
        var bas = CopyOf(pc);
        var phone = new VaultStore(CopyOf(pc), "phone");
        long Of(VaultStore s, string w) => s.GetKeywords().Single(k => k.Word == w).Id;
        pc.SaveKeyword(Key("Bund", forms: ["Bund", "Bundes"], id: Of(pc, "Bund")));
        phone.SaveKeyword(Key("Bund", forms: ["Bund", "Bünde"], id: Of(phone, "Bund")) with { Color = "#7ACB7A" });
        phone.DeleteKeyword(Of(phone, "Gnade"));
        phone.SaveKeyword(Key("Licht", ""));
        pc.MergeFrom(CopyOf(phone), "phone", bas);
        var now = pc.GetKeywords();
        Assert.Equal(["Bund", "Licht", "Same"], now.Select(k => k.Word));
        Assert.Equal(["Bund", "Bundes", "Bünde"], now[0].Forms.Order(StringComparer.Ordinal));
        Assert.Equal("#7ACB7A", now[0].Color);
    }
}
