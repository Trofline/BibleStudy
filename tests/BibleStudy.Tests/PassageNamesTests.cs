using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;

namespace BibleStudy.Tests;

/// <summary>Places as people type them, in the five languages of the program.</summary>
public class PassageNamesTests
{
    static string Read(string text) =>
        PassageParser.Parse(text, out _) is { } p ? string.Join("; ", p.Select(x => $"{x.Book} {x.Chapter}{(x.FromVerse is int f ? ":" + f : "")}{(x.ToChapter is int c ? $"-{c}:{x.ToVerse}" : x.ToVerse is int t && t != x.FromVerse ? "-" + t : "")}")) : "";

    [Theory]
    [InlineData("Song of Solomon 2:1", "SNG 2:1")]
    [InlineData("Song of Songs 2", "SNG 2")]
    [InlineData("Exod 3:14", "EXO 3:14")]
    [InlineData("Judg 6", "JDG 6")]
    [InlineData("II Samuel 7", "2SA 7")]
    [InlineData("1st John 4:8", "1JN 4:8")]
    [InlineData("Juan 3:16", "JHN 3:16")]
    [InlineData("San Juan 3:16", "JHN 3:16")]
    [InlineData("1 Corintios 13", "1CO 13")]
    [InlineData("Jean 3:16", "JHN 3:16")]
    [InlineData("Pr 3:5", "PRO 3:5")]
    [InlineData("Ésaïe 53", "ISA 53")]
    [InlineData("Иоанна 3:16", "JHN 3:16")]
    [InlineData("1 Кор 13", "1CO 13")]
    [InlineData("3 Царств 3", "1KI 3")]
    public void NamesInEveryLanguage(string text, string place) => Assert.Equal(place, Read(text));

    [Theory]
    [InlineData("John 3 16", "JHN 3:16")]
    [InlineData("John 3.16", "JHN 3:16")]
    [InlineData("John 3:16a", "JHN 3:16")]
    [InlineData("Joh 3,16f.", "JHN 3:16-17")]
    [InlineData("Joh 3,16.18-20", "JHN 3:16; JHN 3:18-20")]
    [InlineData("John 3:16, 18", "JHN 3:16; JHN 3:18")]
    [InlineData("Mt 5,1-7,29", "MAT 5:1-7:29")]
    [InlineData("Jude 5", "JUD 1:5")]
    [InlineData("Jude 1", "JUD 1")]
    [InlineData("Jude 1:5", "JUD 1:5")]
    [InlineData("Obadja 3-5", "OBA 1:3-5")]
    [InlineData("the love 3", "")]
    [InlineData("123 456", "")]
    [InlineData("1 2 3", "")]
    public void WaysToWriteAPlace(string text, string place) => Assert.Equal(place, Read(text));

    [Fact]
    public void EveryNameOfTheProgramIsRead()
    {
        for (var i = 0; i < BookData.UsfmIds.Length; i++)
        {
            foreach (var name in new[] { BookData.EnglishNames[i], BookData.EnglishAbbreviations[i], BookData.GermanNames[i], BookData.GermanAbbreviations[i] })
            {
                Assert.Equal(BookData.UsfmIds[i], PassageParser.Parse(name + " 1:1", out _)?[0].Book);
                Assert.Equal(BookData.UsfmIds[i], Assert.Single(DocumentLinks.Spans($"({name} 1:1)")).Ref.Book);
            }
            foreach (var list in new[] { BookData.SpanishNames, BookData.FrenchNames, BookData.RussianNames })
            {
                var books = list.Split(',');
                Assert.Equal(66, books.Length);
                foreach (var name in books[i].Split('|')) Assert.Equal(BookData.UsfmIds[i], PassageParser.Parse(name + " 1:1", out _)?[0].Book);
            }
        }
    }

    [Theory]
    [InlineData("The pH 7,4 and Ag 3,5")]
    [InlineData("числа 3,5 и исход 3:2")]
    public void OrdinaryWordsAreNoLinks(string text) => Assert.Empty(DocumentLinks.Spans(text));

    [Theory]
    [InlineData("耶稣", "于是耶稣说:耶稣知道。", 2)]
    [InlineData("\"耶稣说 你们\"", "于是耶稣说:你们要去。", 1)]
    [InlineData("พระเจ้า", "ในเริ่มแรกนั้นพระเจ้าทรงสร้าง", 1)]
    [InlineData("하나님", "태초에 하나님이 천지를 창조하시니라", 1)]
    [InlineData("한국", "태초에 하나님이 천지를 창조하시니라", 0)]
    public void WritingWithoutSpacesAndKoreanAreSearched(string query, string verse, int hits)
    {
        foreach (var accents in new[] { true, false })
            foreach (var match in Enum.GetValues<WordMatch>().Where(m => !verse.Contains(' ') || m is WordMatch.Prefix or WordMatch.Contains))
            {
                var found = SearchEngine.Run([new CorpusVerse(new VerseRef("GEN", 1, 1), verse)], query, null, new SearchOptions(match, Accents: accents)).Results;
                Assert.Equal(hits, found.Sum(r => r.Spans.Count));
            }
    }

    [Fact]
    public void TheOpenBiblesNamesAreRead()
    {
        try
        {
            DocumentLinks.UseBookNames([("JHN", "Евангелие от Иоанна"), ("1JN", "Первое послание Иоанна"), ("ACT", "Matendo Wa Mitume"), ("LUK", "லூக்கா")]);
            Assert.Equal(["1JN", "JHN", "ACT", "LUK"], DocumentLinks.Spans("Первое послание Иоанна 3:16, Евангелие от Иоанна 3:16, Matendo wa Mitume 2:1, லூக்கா 2:1").Select(s => s.Ref.Book));
            Assert.Equal("ACT 2:1", Read("Matendo wa Mitume 2:1"));
        }
        finally { DocumentLinks.UseBookNames([]); }
    }

    static string Links(string text) => string.Join(" | ", DocumentLinks.LinkPieces(text).Select(l =>
        $"[{text.Substring(l.Index, l.Length)}] {l.Ref.Book} {l.Ref.Chapter}:{l.Ref.Verse}{(l.EndInChapter > l.Ref.Verse ? "-" + l.EndInChapter : "")}{string.Concat(l.More.Select(m => "," + m.From + (m.To > m.From ? "-" + m.To : "")))}"));

    [Theory]
    [InlineData("Read I John 4:8.", "[I John 4:8] 1JN 4:8")]
    [InlineData("II Tim 3:16", "[II Tim 3:16] 2TI 3:16")]
    [InlineData("1st John 4:8, First Peter 1:3", "[1st John 4:8] 1JN 4:8 | [First Peter 1:3] 1PE 1:3")]
    [InlineData("I. Korinther 13,4", "[I. Korinther 13,4] 1CO 13:4")]
    [InlineData("he read first John 3:16", "[John 3:16] JHN 3:16")]
    public void TheNumberOfABookIsNotAlwaysADigit(string text, string links) => Assert.Equal(links, Links(text));

    [Theory]
    [InlineData("John 3:16,18-20", "[John 3:16,18-20] JHN 3:16,18-20")]
    [InlineData("John 3:16, 18", "[John 3:16, 18] JHN 3:16,18")]
    [InlineData("John 3:16-18,20", "[John 3:16-18,20] JHN 3:16-18,20")]
    [InlineData("John 3:16-4:2,5", "[John 3:16-4:2] JHN 3:16-999 | [5] JHN 4:5")]
    [InlineData("John 3:16, 18 people came", "[John 3:16] JHN 3:16")]
    [InlineData("Mt 5:3, 2 Tim 3:16", "[Mt 5:3] MAT 5:3 | [2 Tim 3:16] 2TI 3:16")]
    [InlineData("Mt 5:3,2 Tim 3:16", "[Mt 5:3] MAT 5:3 | [2 Tim 3:16] 2TI 3:16")]
    [InlineData("Mk 4:5, 1. Mose 2,3", "[Mk 4:5] MRK 4:5 | [1. Mose 2,3] GEN 2:3")]
    [InlineData("1 Sam 17:4-1 Sam 18:2", "[1 Sam 17:4] 1SA 17:4 | [1 Sam 18:2] 1SA 18:2")]
    [InlineData("Joh 3,16-4,2", "[Joh 3,16-4,2] JHN 3:16-999")]
    [InlineData("Joh 3,16f. und Röm 8,28ff", "[Joh 3,16f.] JHN 3:16-17 | [Röm 8,28ff] ROM 8:28-30")]
    [InlineData("Joh 3,16\u201118 Joh 3,16\u221218", "[Joh 3,16\u201118] JHN 3:16-18 | [Joh 3,16\u221218] JHN 3:16-18")]
    [InlineData("im Römerbrief 8,28", "[Römerbrief 8,28] ROM 8:28")]
    [InlineData("Sir 3,5 und Bar 3,5", "")]   // no book of the open Bible
    public void ListsAndRangesInAText(string text, string links) => Assert.Equal(links, Links(text));

    [Theory]
    [InlineData("John 3:16-18, 20", "JHN 3:16-18; JHN 3:20")]
    [InlineData("Johannes 3 Vers 16", "JHN 3:16")]
    [InlineData("Johannes Kapitel 3, Vers 16", "JHN 3:16")]
    [InlineData("John chapter 3 verse 16", "JHN 3:16")]
    [InlineData("Joh 3,16 und 18", "JHN 3:16; JHN 3:18")]
    [InlineData("Röm 3,23 und 6,23", "ROM 3:23; ROM 6:23")]
    [InlineData("Joh 3,16 und 1. Joh 4,8", "JHN 3:16; 1JN 4:8")]
    [InlineData("Mt 5,1 bis 7,29", "MAT 5:1-7:29")]
    [InlineData("Joh 3,18-16", "JHN 3:16-18")]
    [InlineData("Joh 3,16.", "JHN 3:16")]
    [InlineData("Joh 3,16\u201118", "JHN 3:16-18")]
    [InlineData("João 3:16", "JHN 3:16")]
    [InlineData("约翰福音3：16", "JHN 3:16")]
    [InlineData("요한복음 3장 16절", "JHN 3:16")]
    [InlineData("Sir 1,1", "SIR 1:1")]
    [InlineData("Kap 3,5", "")]
    [InlineData("kam 3,5", "")]
    [InlineData("Hand 3", "")]
    [InlineData("Adam und Eva", "")]
    public void PlacesAsTheyAreSpokenAndPasted(string text, string place) => Assert.Equal(place, Read(text));

    [Fact]
    public void ASharedTextGivesAllItsPlaces()
    {
        var found = PassageParser.Extract("Lies mal I John 4:8 und Ps 23 und Song of Solomon 2:1, auch Joh 3,16.18", out var unknown);
        Assert.Empty(unknown);
        Assert.Equal([new("1JN", 4, 8, 8), new("PSA", 23, null, null), new("SNG", 2, 1, 1), new("JHN", 3, 16, 16), new("JHN", 3, 18, 18)], found);
    }

    [Fact]
    public void NamesWithoutSpacesWithSignsAndOfTheLateBooks()
    {
        try
        {
            DocumentLinks.UseBookNames([("JHN", "约翰福音"), ("1JN", "约翰一书"), ("SIR", "Jesus Sirach"), ("2CO", "Korinto 2"), ("JOB", "Mo꞉n")]);
            Assert.Equal("[约翰福音3：16] JHN 3:16 | [约翰一书 4章8节] 1JN 4:8", Links("请看约翰福音3：16和约翰一书 4章8节。"));
            Assert.Equal("[Sir 1,1] SIR 1:1", Links("Sir 1,1"));
            Assert.Equal("2CO 3:16", Read("Korinto 2 3:16"));
            Assert.Equal("JOB 3", Read("Mo꞉n 3"));
        }
        finally { DocumentLinks.UseBookNames([]); }
    }
}
