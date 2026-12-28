using BibleStudy.Core.Models;
using BibleStudy.Core.Search;

namespace BibleStudy.Tests;

public class EchoIndexTests
{
    static VerseRef R(string book, int chapter, int verse) => new(book, chapter, verse);

    static Echo? Find(VerseRef from, VerseRef to, int within) => EchoIndex.Bible.Of(from, within).FirstOrDefault(e => e.Place == to);

    [Fact]
    public void The_whole_Bible_is_there()
    {
        Assert.InRange(EchoIndex.Bible.Verses, 31_000, 31_300);
        var first = EchoIndex.Bible.WordsOf(R("GEN", 1, 1));
        Assert.Equal(7, first.Count);
        Assert.Equal("H7225", EchoIndex.Bible.StrongOf(first[0], false));
        Assert.Equal("G746", EchoIndex.Bible.StrongOf(first[0], true));   // "in the beginning" as the Septuagint has it, and John 1:1
        Assert.Empty(EchoIndex.Bible.WordsOf(R("GEN", 99, 1)));
    }

    [Theory]
    [InlineData("GEN", 1, 2, "JER", 4, 23, 1)]     // without form and void
    [InlineData("RUT", 3, 11, "PRO", 31, 10, 8)]   // a worthy woman
    [InlineData("EXO", 34, 6, "JON", 4, 2, 6)]     // gracious and merciful, slow to anger
    [InlineData("ISA", 53, 7, "ACT", 8, 32, 1)]    // Old to New Testament, by way of the Septuagint
    [InlineData("ACT", 8, 32, "ISA", 53, 7, 1)]    // and back
    [InlineData("1TH", 5, 8, "ISA", 59, 17, 2)]    // breastplate and helmet
    [InlineData("REV", 1, 7, "MAT", 24, 30, 1)]    // within the New Testament
    [InlineData("ROM", 1, 17, "HAB", 2, 4, 4)]     // the righteous shall live by faith
    public void Finds_what_belongs_together(string book, int chapter, int verse, string toBook, int toChapter, int toVerse, int within) =>
        Assert.NotNull(Find(R(book, chapter, verse), R(toBook, toChapter, toVerse), within));

    [Fact]
    public void Names_the_words_they_share_the_rarest_first()
    {
        var e = Find(R("GEN", 1, 2), R("JER", 4, 23), 1)!;
        Assert.Equal(["H922", "H8414"], e.Shared.Take(2).Select(l => l.Strong));   // bohu, tohu
        Assert.Equal(EchoStrength.Strong, e.Strength);
        Assert.False(e.ThroughGreek);
        Assert.True(Find(R("ISA", 53, 7), R("ACT", 8, 32), 1)!.ThroughGreek);
    }

    [Fact]
    public void Neighbours_and_the_verse_itself_are_left_out()
    {
        Assert.DoesNotContain(EchoIndex.Bible.Of(R("JHN", 3, 16), 200, 0), e => e.Place.Book == "JHN" && e.Place.Chapter == 3 && e.Place.Verse is >= 14 and <= 18);
    }

    [Fact]
    public void A_passage_lists_every_verse_once_and_nothing_from_its_own_chapter()
    {
        var found = EchoIndex.Bible.OfPassage([.. Enumerable.Range(1, 12).Select(v => R("ISA", 53, v))], 60);
        Assert.Equal(found.Count, found.Select(e => e.Place).Distinct().Count());
        Assert.DoesNotContain(found, e => e.Place is { Book: "ISA", Chapter: 53 });
        Assert.Contains(found.Take(10), e => e.Place.Book is "ACT" or "1PE" or "MAT");
        Assert.True(found.Zip(found.Skip(1)).All(p => p.First.Score >= p.Second.Score));
    }

    [Fact]
    public void A_verse_that_is_not_there_has_no_echo() => Assert.Empty(EchoIndex.Bible.Of(R("ACT", 8, 37)));

    [Fact]
    public void Everyday_words_alone_are_no_echo()
    {
        // two verses share only words that every verse has; the pair in the third is rare
        var lines = new List<string> { "L\tH1\tאב\tfather\t", "L\tH2\tבן\tson\t", "L\tH3\tגד\trare\t", "L\tH4\tדג\talso rare\t" };
        for (var v = 1; v <= 400; v++) lines.Add($"V\tGEN\t{1 + v / 40}\t{1 + v % 40}\ta|0 b|1" + (v is 10 or 300 ? " c|2 d|3" : ""));
        var index = new EchoIndex(lines);
        var echo = Assert.Single(index.Of(R("GEN", 1, 11)));
        Assert.Equal(R("GEN", 8, 21), echo.Place);
        Assert.Equal(1 + 2 + 2 + 1, echo.Phrases);
        Assert.Empty(index.Of(R("GEN", 2, 5)));
    }
}
