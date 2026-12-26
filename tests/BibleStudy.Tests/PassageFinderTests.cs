using BibleStudy.Core.Models;
using BibleStudy.Core.Search;

namespace BibleStudy.Tests;

/// <summary>The search for what was only half remembered: misspelt words, described passages, half a sentence. Without the language model, which is no part of the program.</summary>
public class PassageFinderTests
{
    static CorpusVerse V(string book, int chapter, int verse, string text) => new(new(book, chapter, verse), text);

    static readonly List<CorpusVerse> German =
    [
        V("GEN", 1, 1, "Am Anfang schuf Gott Himmel und Erde."),
        V("GEN", 1, 2, "Und die Erde war wüst und leer, und es war finster auf der Tiefe."),
        V("GEN", 6, 14, "Mache dir einen Kasten von Tannenholz."),
        V("PSA", 23, 1, "Der HERR ist mein Hirte, mir wird nichts mangeln."),
        V("PSA", 23, 2, "Er weidet mich auf einer grünen Aue."),
        V("PRO", 14, 34, "Gerechtigkeit erhöht ein Volk; aber die Sünde ist der Leute Verderben."),
        V("DAN", 1, 1, "Da kam Nebukadnezar, der König zu Babel, vor Jerusalem."),
        V("MAT", 5, 7, "Selig sind die Barmherzigen; denn sie werden Barmherzigkeit erlangen."),
        V("LUK", 15, 13, "Und nicht lange danach sammelte der jüngere Sohn alles zusammen und zog ferne über Land."),
        V("LUK", 15, 20, "Und er machte sich auf und kam zu seinem Vater."),
        V("JHN", 10, 11, "Ich bin der gute Hirte. Der gute Hirte lässt sein Leben für die Schafe."),
        V("JHN", 10, 12, "Der Mietling aber sieht den Wolf kommen und verlässt die Schafe."),
        V("MAT", 14, 29, "Und Petrus wandelte auf den Wassern, um zu Jesus zu kommen."),
        V("JHN", 18, 4, "Jesus nun, der alles wusste, was über ihn kommen würde, ging hinaus."),
        V("ROM", 13, 1, "Jedermann sei untertan der Obrigkeit, die Gewalt über ihn hat."),
    ];
    static readonly PassageFinder Finder = new(German, "deu");
    static string First(string question) => Finder.Find(question, 5).Verses[0].Ref is var r ? $"{r.Book} {r.Chapter}:{r.Verse}" : "";

    [Theory]
    [InlineData("der Vers mit dem guten Hirten", "JHN 10:11")]
    [InlineData("wo steht das mit dem guten hirten?", "JHN 10:11")]
    [InlineData("der her ist mein hirte", "PSA 23:1")]
    [InlineData("gerechtigkeit erhöt ein Folk", "PRO 14:34")]
    [InlineData("Am anfang schuff got himel und Erde", "GEN 1:1")]
    [InlineData("Jesus Wasser", "MAT 14:29")]           // Wassern, and not the little word was
    [InlineData("the good shepherd", "JHN 10:11")]      // the name of a passage in another language than the Bible
    [InlineData("el buen pastor", "JHN 10:11")]
    public void FindsWhatIsOnlyNearlyRight(string question, string expected) => Assert.Equal(expected, First(question));

    [Fact]
    public void FindsAPassageByItsNameThoughTheTextNeverSaysIt() => Assert.StartsWith("LUK 15:", First("der verlorene Sohn"));

    [Theory]
    [InlineData("Nebukadnezer", "Nebukadnezar")]
    [InlineData("barmherzichkeit", "Barmherzigkeit")]
    [InlineData("Hirte", null)]                         // right as it is
    [InlineData("Bergpredigt", null)]                   // not in the text, but the name of a passage: no mistake
    public void SaysWhatAMisspeltWordWasTakenFor(string typed, string? meant) => Assert.Equal(meant, Finder.Find(typed, 5).Corrected);

    [Fact]
    public void NothingAtAllIsBetterThanSomethingUnrelated()
    {
        Assert.Empty(Finder.Find("xyzzy qwertz", 5).Close(false));
        Assert.Empty(Finder.Find("  ", 5).Verses);
        Assert.NotEmpty(Finder.Find("guter Hirte", 5).Close(false));
    }

    [Fact]
    public void OnlyAllowedVersesAreFoundAndTheWordsAreMarked()
    {
        var hit = Finder.Find("guter Hirte", 5, allowed: r => r.Book == "PSA").Verses[0];
        Assert.Equal("PSA", hit.Ref.Book);
        Assert.Equal("Hirte", hit.Text.Substring(hit.Spans[0].Start, hit.Spans[0].Len));
    }

    [Theory]
    [InlineData("der Vers mit dem guten Hirten", true)]
    [InlineData("Wo steht das?", true)]
    [InlineData("Gnade -Wahrheit", false)]
    [InlineData("\"Ich bin\"", false)]
    [InlineData("Gnade / Wahrheit", false)]
    [InlineData("L=gehen", false)]
    [InlineData("G3056", false)]
    [InlineData("M?nn", false)]
    [InlineData("Haus*", false)]
    [InlineData("Gnade NAH5 Wahrheit", false)]
    [InlineData("Person:Abraham", false)]
    [InlineData("耶稣", false)]
    public void TheSignsOfTheSearchMeanWhatTheySay(string text, bool plain) => Assert.Equal(plain, PassageFinder.IsPlain(text));

    [Theory]
    [InlineData("der Vers mit dem Hirten", false)]
    [InlineData("the verse about grace", false)]
    [InlineData("guter Hirte", true)]
    public void TheWrappingOfAQuestionSaysNothing(string text, bool more) => Assert.Equal(more, PassageFinder.SaysMoreThanAWord(text));

    [Fact]
    public void ThePsalmsAreFoundInTheGreekCountingToo()
    {
        // the 9th psalm of the Septuagint holds the 9th and the 10th: the psalm of the shepherd is the 22nd there
        var synodal = new List<CorpusVerse>(Enumerable.Range(1, 39).Select(v => V("PSA", 9, v, "стих")));
        synodal.AddRange([V("PSA", 22, 1, "Господь — Пастырь мой"), V("PSA", 23, 1, "Господня земля и что наполняет ее")]);
        Assert.Equal(22, new PassageFinder(synodal, "rus").Find("псалом о пастыре", 1).Verses[0].Ref.Chapter);
    }

    [Fact]
    public void EveryNamedPassageCanBeRead()
    {
        Assert.True(KnownPassages.All.Count > 500);
        Assert.All(KnownPassages.All, p => { Assert.NotEmpty(p.Names); Assert.All(p.Ranges, r => Assert.True(BibleStudy.Core.Import.BookData.UsfmIds.Contains(r.Book) && r.To >= r.From && r.Chapter is > 0 and <= 150, r.ToString())); });
        Assert.Equal(["de", "en", "es", "fr", "ru"], KnownPassages.All[0].Names.Select(n => n.Language).Distinct());
    }

    [Theory]
    [InlineData("haus", "hasu", 1)]     // two letters swapped are one slip
    [InlineData("haus", "maus", 1)]
    [InlineData("haus", "hausen", 2)]
    [InlineData("haus", "himmel", 3)]   // more than was asked for: one above
    public void CountsSlips(string a, string b, int slips) => Assert.Equal(slips, WordKeys.Distance(a, b, 2));

    [Fact]
    public void WordsOfOneFamilyHaveOneStem()
    {
        string Stem(string w, string l) => WordKeys.Stem(WordKeys.Sound(w, l), l);
        Assert.Equal(Stem("Hirte", "de"), Stem("Hirten", "de"));
        Assert.Equal(Stem("gehen", "de"), Stem("ging", "de"));
        Assert.Equal(Stem("loved", "en"), Stem("loving", "en"));
        Assert.Equal(Stem("go", "en"), Stem("went", "en"));
        Assert.Equal(WordKeys.Sound("Himmel", "de"), WordKeys.Sound("himel", "de"));
        Assert.Equal(WordKeys.Sound("sehr", "de"), WordKeys.Sound("ser", "de"));
    }
}
