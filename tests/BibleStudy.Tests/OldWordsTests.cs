using BibleStudy.Core;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;

namespace BibleStudy.Tests;

/// <summary>Old words of the KJV: explained where they have the old meaning, left alone everywhere else.</summary>
public class OldWordsTests
{
    static List<string> Found(string book, int chapter, int verse, string text) =>
        [.. OldWords.In(book, chapter, verse, text).Select(p => $"{text[p.Start..p.End]} = {p.Word.Then}")];

    [Fact]
    public void A_word_is_explained_only_where_it_has_the_old_meaning()
    {
        Assert.Equal(["let = hold back, hinder"], Found("ROM", 1, 13, "that oftentimes I purposed to come unto you, (but was let hitherto,) that I might have some fruit"));
        Assert.Empty(Found("GEN", 1, 3, "And God said, Let there be light: and there was light."));
        Assert.Equal(["prevent = go before, come before, meet"], Found("1TH", 4, 15, "shall not prevent them which are asleep."));
    }

    [Fact]
    public void One_verse_can_hold_several_and_the_same_word_in_two_forms() =>
        Assert.Equal(["letteth = holds back, restrains", "let = hold back, hinder"],
            Found("2TH", 2, 7, "For the mystery of iniquity doth already work: only he who now letteth will let, until he be taken out of the way."));

    [Fact]
    public void The_longer_form_wins()
    {
        var found = Found("MAT", 6, 25, "Therefore I say unto you, Take no thought for your life, what ye shall eat. Is not the life more than meat, and the body than raiment?");
        Assert.Equal(["Take no thought = do not worry", "meat = food of any kind"], found);
        // with "no" in it and without it: never the opposite of what is meant
        Assert.Equal(["Take therefore no thought = do not worry", "take thought = worry, be anxious"],
            Found("MAT", 6, 34, "Take therefore no thought for the morrow: for the morrow shall take thought for the things of itself."));
        Assert.StartsWith("meat\noffering = grain", Assert.Single(Found("LEV", 2, 6, "and pour oil thereon: it is a meat\noffering.")));
    }

    [Fact]
    public void Only_the_named_time_counts_when_a_word_stands_twice_in_a_verse()
    {
        const string text = "For then must he often have suffered since the foundation of the world: but now once in the end of the world hath he appeared";
        Assert.Equal(text.LastIndexOf("world", StringComparison.Ordinal), Assert.Single(OldWords.In("HEB", 9, 26, text)).Start);
    }

    [Fact]
    public void Parts_of_other_words_are_no_hit()
    {
        Assert.Empty(Found("1TH", 4, 15, "preventing, unprevented and prevent-them"));
        Assert.Empty(Found("1TH", 4, 15, ""));
    }

    [Fact]
    public void The_list_is_sound()
    {
        Assert.True(OldWords.All.Count > 300);
        Assert.All(OldWords.All, w => { Assert.NotEmpty(w.Then); Assert.All(w.Forms, f => Assert.Equal(f.Trim(), f)); Assert.DoesNotContain("", w.Forms); });
        Assert.All(OldWords.Verses, v => Assert.True(BookData.IsBook(v.Book) && v.Chapter is > 0 and <= 150 && v.Verse is > 0 and <= 176, $"{v}"));
    }

    [Theory]
    [InlineData("eng_kjv", "King James Version", "eng", true)]
    [InlineData("local:a", "King James Version 1769", "en", true)]
    [InlineData("local:b", "New King James Version", "en", false)]
    [InlineData("local:c", "King James", "de", false)]
    [InlineData("BSB", "Berean Standard Bible", "eng", false)]
    public void Only_the_old_King_James_Bible_is_meant(string id, string name, string language, bool covered) =>
        Assert.Equal(covered, OldWords.Covers(new(id, name, name, "", language, "", "ltr", null, null, null!, 66)));
}
