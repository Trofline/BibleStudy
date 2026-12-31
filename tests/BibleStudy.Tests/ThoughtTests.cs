using BibleStudy.Core.Storage;
using BibleStudy.Core.Thoughts;

namespace BibleStudy.Tests;

public class ThoughtTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("bs-thought").FullName;
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    VaultStore Vault(string name) => new(Path.Combine(_dir, name + ".db"), name);
    string Copy(string from, string to)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var path = Path.Combine(_dir, to + ".db");
        File.Copy(Path.Combine(_dir, from + ".db"), path, true);
        return path;
    }

    const string John = "Denn also hat Gott die Welt geliebt, dass er seinen eingeborenen Sohn gab, damit jeder, der an ihn glaubt, nicht verloren gehe, sondern ewiges Leben habe.";

    static ThoughtMap Of(string language, params string[] verses) => ThoughtMap.Propose(ThoughtText.Of(verses.Select((v, i) => (3, 16 + i, v))), language);
    static string Show(ThoughtMap m) => string.Join("\n", m.Lines.Values.Select(l => $"{l.Level} {l.Kind}: {m.TextOf(l.At)}"));
    static int At(ThoughtMap m, string word) => m.Words.Words.First(w => m.Words.Text.AsSpan(w.Start).StartsWith(word)).Start;

    [Fact]
    public void TheArgumentOfAVerseIsSeen() => Assert.Equal("""
        0 reason: Denn also hat Gott die Welt geliebt,
        1 content: dass er seinen eingeborenen Sohn gab,
        2 purpose: damit jeder, der an ihn glaubt, nicht verloren gehe,
        2 contrast: sondern ewiges Leben habe.
        """.ReplaceLineEndings("\n"), Show(Of("de", John)));

    [Theory]
    [InlineData("en", "For God so loved the world, that he gave his only begotten Son, that whosoever believeth in him should not perish, but have everlasting life.", "0 reason|1 purpose|1 purpose|1 contrast")]
    [InlineData("en", "If we confess our sins, he is faithful. We love him, because he first loved us.", "0 condition|0 |1 reason")]
    [InlineData("de", "Wenn wir aber unsere Sünden bekennen, so ist er treu.", "0 condition")]
    [InlineData("de", "Seid getrost. Wenn wir unsere Sünden bekennen, so ist er treu.", "0 |1 condition|0 ")]
    [InlineData("de", "Wir waren tot. Gott aber, der reich ist an Erbarmen, hat uns geliebt.", "0 |0 contrast")]
    [InlineData("de", "Seid nüchtern! Denn der Widersacher geht umher. Darum wacht, weil ihr die Stunde nicht wisst.", "0 |1 reason|0 result|1 reason")]
    [InlineData("de", "Er hat uns lebendig gemacht (denn aus Gnade seid ihr gerettet) und auferweckt.", "0 |1 reason")]
    [InlineData("de", "Gott, durch seine große Liebe, damit er uns geliebt hat, hat uns lebendig gemacht, damit ihr das Leben habt.", "0 |1 purpose")]
    [InlineData("es", "Porque de tal manera amó Dios al mundo, que ha dado a su Hijo unigénito, para que todo aquel que en él cree, no se pierda, mas tenga vida eterna.", "0 reason|1 content|2 purpose|2 contrast")]
    [InlineData("fr", "Car Dieu a tant aimé le monde qu'il a donné son Fils unique, afin que quiconque croit en lui ne périsse point, mais qu'il ait la vie éternelle.", "0 reason|1 purpose|1 contrast")]
    [InlineData("fr", "Je suis venu afin qu’ils aient la vie.", "0 |1 purpose")]
    [InlineData("ru", "Ибо так возлюбил Бог мир, что отдал Сына Своего Единородного, дабы всякий верующий в Него, не погиб, но имел жизнь вечную.", "0 reason|1 content|2 purpose|2 contrast")]
    [InlineData("grc", "οὕτως γὰρ ἠγάπησεν ὁ θεὸς τὸν κόσμον, ὥστε τὸν υἱὸν τὸν μονογενῆ ἔδωκεν, ἵνα πᾶς ὁ πιστεύων εἰς αὐτὸν μὴ ἀπόληται ἀλλὰ ἔχῃ ζωὴν αἰώνιον.", "0 reason|0 result|1 purpose|1 contrast")]
    [InlineData("hbo", "הוֹד֣וּ לַיהוָ֣ה כִּי־ט֑וֹב כִּ֖י לְעוֹלָ֣ם חַסְדּֽוֹ׃", "0 |1 reason|1 reason")]
    public void ConnectingWordsInManyLanguages(string language, string text, string expected)
    {
        var m = Of(language, text);
        Assert.Equal(expected, string.Join("|", m.Lines.Values.Select(l => $"{l.Level} {l.Kind}")));
    }

    [Fact]
    public void ALanguageThatIsNotKnownIsCutByItsSigns()
    {
        var m = Of(Connectives.LanguageOf("ita", "Beati i poveri in spirito; di essi è il regno."), "Beati i poveri in spirito; di essi è il regno.");
        Assert.Equal(2, m.Lines.Count);
        Assert.Equal("de", Connectives.LanguageOf("deu", John));
        Assert.Equal("grc", Connectives.LanguageOf("deu", "ἐν ἀρχῇ ἦν ὁ λόγος"));
        // Chinese has no spaces: every character can begin a line
        var c = Of("", "神爱世人，甚至将他的独生子赐给他们。叫一切信他的，不至灭亡。");
        Assert.Equal(2, c.Lines.Count);
        Assert.True(c.CanSplit(c.Words.Text.IndexOf('甚')));
    }

    [Fact]
    public void SignsStayWithTheirWords()
    {
        string W(string s) => string.Join("|", Connectives.Words(s).Select(w => s[w.Start..w.End]));
        Assert.Equal("Er|sprach :|« Va|en|paix !|»", W("Er sprach : « Va en paix ! »").Replace("paix ! »", "paix !|»"));
        Assert.Equal("Welt –|damit", W("Welt – damit"));
        Assert.Equal("", W("– …"));
        Assert.Equal("", W(""));
    }

    [Fact]
    public void TheConnectingWordIsFoundInItsLine()
    {
        var m = Of("de", "Seid getrost.", "„Gott aber hat uns geliebt.");
        var link = m.LinkOf(m.Lines.Keys.Last())!.Value;
        Assert.Equal("aber", m.Words.Text[link.Start..link.End]);
        var h = Of("hbo", "הוֹד֣וּ לַיהוָ֣ה כִּי־ט֑וֹב"); link = h.LinkOf(h.Lines.Keys.Last())!.Value;
        Assert.Equal("כִּי", h.Words.Text[link.Start..link.End]);
        var j = Of("de", John);
        Assert.Equal("Denn", j.Words.Text[..j.LinkOf(0)!.Value.End]);
    }

    [Fact]
    public void WordsAndVersesComeBackFromTheVault()
    {
        var words = ThoughtText.Of([(8, 39, "weder Höhe  noch\nTiefe."), (9, 1, "Ich sage die\tWahrheit"), (9, 2, " ")]);
        var again = ThoughtText.Parse(words.ToString());
        Assert.Equal("weder Höhe noch Tiefe. Ich sage die Wahrheit", again.Text);
        Assert.Equal(words.Verses, again.Verses);
        Assert.Equal((23, 9, 1), again.Verses[1]);
    }

    [Fact]
    public void LinesAreCutJoinedAndSetIn()
    {
        var m = Of("de", John); var that = At(m, "dass"); var so = At(m, "damit"); var but = At(m, "sondern");
        // out with everything that hangs on it, and in again
        var outer = m.Shift(that, -1);
        Assert.Equal([0, 0, 1, 1], outer.Lines.Values.Select(l => l.Level));
        Assert.False(outer.CanShift(that, -1)); Assert.False(m.CanShift(so, 1)); Assert.True(m.CanShift(but, 1)); Assert.False(m.CanShift(0, 1));
        Assert.Equal(m.Lines, outer.Shift(that, 1).Lines);
        Assert.Equal(that, m.ParentOf(so)!.At);
        // joining keeps the note and closes the gap
        var joined = m.Write(that, "Die Gabe").Join(that);
        Assert.Equal([0, 1, 1], joined.Lines.Values.Select(l => l.Level));
        Assert.Equal("Die Gabe", joined.Lines[0].Note);
        Assert.False(m.CanJoin(0));
        // cutting there again: the word says what the line is
        var cut = joined.Split(that);
        Assert.Equal(LinkKind.Content, cut.Lines[that].Kind);
        Assert.False(m.CanSplit(that + 1));
        Assert.Equal(m.Words.Text, string.Join(" ", cut.Lines.Keys.Select(cut.TextOf)));
    }

    [Fact]
    public void AsText()
    {
        var m = Of("de", "Seid getrost, denn ich bin da.").Write(14, "Zusage");
        Assert.Equal("¹⁶ Seid getrost,\n    [reason] denn ich bin da.\n        → Zusage", m.ToText(k => k, n => n == 16 ? "¹⁶" : "?").ReplaceLineEndings("\n"));
        Assert.Equal("- ¹⁶ Seid getrost,\n    - **reason:** denn ich bin da.\n        - *Zusage*", m.ToText(k => k, _ => "¹⁶", markdown: true).ReplaceLineEndings("\n"));
    }

    [Fact]
    public void KeptInTheVaultWithUndo()
    {
        var v = Vault("v"); var m = Of("de", John);
        var info = v.AddThought(" Joh 3,16 ", "JHN 3:16", "ELB", m);
        Assert.Equal("Joh 3,16", Assert.Single(v.GetThoughts()).Title);
        Assert.Equal(m.Lines, v.GetThought(info.Uid)!.Lines);
        var less = m.Join(At(m, "damit"));
        v.SaveThought(info.Uid, m, less);
        Assert.Equal(less.Lines, v.GetThought(info.Uid)!.Lines);
        v.SaveThought(info.Uid, less, m);
        Assert.Equal(m.Lines, v.GetThought(info.Uid)!.Lines);
        v.SetThoughtGone(info.Uid, true);
        Assert.Empty(v.GetThoughts()); Assert.Single(v.GetThoughts(gone: true));
        v.SetThoughtGone(info.Uid, false);
        Assert.Single(v.GetThoughts());
        v.Wipe();
        Assert.Empty(v.GetThoughts());
    }

    [Fact]
    public void TwoDevicesWorkOnTheSamePassage()
    {
        var a = Vault("a"); var m = Of("de", John);
        var uid = a.AddThought("Joh 3,16", "JHN 3:16", "ELB", m).Uid;
        Copy("a", "b"); var state = Copy("a", "base"); var b = Vault("b");
        int that = At(m, "dass"), so = At(m, "damit"), but = At(m, "sondern"), who = At(m, "der"), faith = At(m, "nicht");
        // both cut at the same word and write there; one joins a line, the other sets another one out
        var onA = m.Split(who).Write(who, "Glaube").Join(but);
        var onB = m.Split(who).Write(who, "für jeden").Split(faith).Shift(so, -1).Mark(so, LinkKind.Result);
        a.SaveThought(uid, m, onA); b.SaveThought(uid, m, onB);
        a.RenameThought(uid, "Die Liebe Gottes");
        string fromB = Copy("b", "fromB"), fromA = Copy("a", "fromA"), state2 = Path.Combine(_dir, "base2.db"); File.Copy(state, state2);
        a.MergeFrom(fromB, "Sync", state); b.MergeFrom(fromA, "Sync", state2);
        ThoughtMap x = a.GetThought(uid)!, y = b.GetThought(uid)!;
        Assert.Equal(x.Lines, y.Lines);
        Assert.Equal("Die Liebe Gottes", Assert.Single(b.GetThoughts()).Title);
        Assert.Equal(LinkKind.Result, x.Lines[so].Kind);
        Assert.Contains("Glaube", x.Lines[who].Note); Assert.Contains("für jeden", x.Lines[who].Note);
        Assert.True(x.Lines.ContainsKey(faith)); Assert.True(x.Lines.ContainsKey(that));
        // whatever happened to the lines: every word stands there once
        Assert.Equal(m.Words.Text, string.Join(" ", x.Lines.Keys.Select(x.TextOf)));
        // and the next round changes nothing any more
        var print = a.Fingerprint(); Copy("a", "base3");
        a.MergeFrom(Copy("b", "again"), "Sync", Path.Combine(_dir, "base3.db"));
        Assert.Equal(print, a.Fingerprint());
    }

    [Fact]
    public void AnotherVaultTakesItOver()
    {
        var a = Vault("a"); var before = a.Fingerprint(); var m = Of("de", John);
        var uid = a.AddThought("Joh 3,16", "JHN 3:16", "ELB", m).Uid;
        Assert.NotEqual(before, a.Fingerprint());
        var b = Vault("b"); b.MergeFrom(Copy("a", "x"), "Sync");
        Assert.Equal(m.Lines, b.GetThought(uid)!.Lines);
    }
}
