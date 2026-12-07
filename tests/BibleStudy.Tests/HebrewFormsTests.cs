using BibleStudy.Core;
using Xunit;

namespace BibleStudy.Tests;

/// <summary>Word for word for the Hebrew New Testament: words looked up among the Old Testament's word forms.</summary>
public class HebrewFormsTests
{
    // Mark 7:19 in Salkinson-Ginsburg, as bible.helloao.org gives it (with the verse number in Hebrew letters in front)
    const string Mark7v19 = "יט כִּי לֹא־יָבֹא אֶל־לִבּוֹ כִּי אִם־אֶל־כְּרֵשׂוֹ וּמִשָּׁם יֵצֵא הַפַּרְשְׁדֹנָה אֲשֶׁר יְזַקֵּק כָּל־מָזוֹן׃";

    [Fact]
    public void VerseNumberIsLeftOutAndMaqafStaysWithItsWord()
    {
        var words = HebrewForms.AnalyzeVerse(Mark7v19, 19);
        Assert.Equal("כִּי", words[0].Text);
        Assert.Equal("לֹא־", words[1].Text);
        Assert.Equal(16, words.Count);
    }

    [Fact]
    public void WordsAreFoundWithMeaningStrongsAndGrammar()
    {
        var words = HebrewForms.AnalyzeVerse(Mark7v19, 19);
        var heart = words.Single(w => w.Text == "לִבּוֹ");
        Assert.Equal(HebrewForms.Match.Exact, heart.How);
        Assert.Equal("H3820", heart.Analysis!.Strongs);
        Assert.Contains("heart", heart.Analysis.Gloss);
        Assert.Contains("Pronominal Suffix", HebrewMorph.Describe(heart.Analysis.Morph));
        Assert.True(words.Count(w => w.Analysis is not null) >= 14);
    }

    [Fact]
    public void PointsAndAccentsInAnotherOrderStillMatch()
    {
        // the same word with cantillation and a meteg, and with dagesh typed after the vowel
        Assert.Equal(HebrewForms.Normalize("אֱלֹהִים"), HebrewForms.Normalize("אֱלֹהִ֑ים"));
        Assert.Equal(HebrewForms.Normalize("כִּי"), HebrewForms.Normalize("כִּי"));
    }

    [Fact]
    public void APrefixIsTakenOffWhenTheWholeFormIsMissing()
    {
        // "the sin": the Old Testament has חֵטְא, but never with the article
        var w = HebrewForms.Analyze("הַחֵטְא");
        Assert.Equal(HebrewForms.Match.Prefix, w.How);
        Assert.StartsWith("the ", w.Analysis!.Gloss);
        Assert.Equal("H2399", w.Analysis.Strongs);
        Assert.StartsWith("ha", w.Analysis.Translit);
        Assert.StartsWith("Article + Noun", HebrewMorph.Describe(w.Analysis.Morph));
    }

    [Fact]
    public void AGreekNameStaysWithoutData()
    {
        var w = HebrewForms.Analyze("פִּילִפּוֹס");
        Assert.Equal(HebrewForms.Match.None, w.How);
        Assert.Null(w.Analysis);
    }

    [Theory]
    [InlineData(19, "יט")]
    [InlineData(15, "טו")]
    [InlineData(16, "טז")]
    [InlineData(1, "א")]
    [InlineData(120, "קכ")]
    public void HebrewNumerals(int n, string letters) => Assert.Equal(letters, HebrewForms.Numeral(n));

    [Theory]
    [InlineData("HC/Vqw3ms", "Conjunction + Verb - Qal - Consecutive Imperfect - 3rd Person Masculine Singular")]
    [InlineData("HNcmpa", "Noun - Masculine Plural")]
    [InlineData("HTd/Ncfsa", "Article + Noun - Feminine Singular")]
    [InlineData("HNp", "Noun - Proper Name")]
    [InlineData("", "")]
    public void MorphologyReadsAsWords(string code, string expected) => Assert.Equal(expected, HebrewMorph.Describe(code));
}
