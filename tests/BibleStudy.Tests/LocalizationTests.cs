using BibleStudy.Core;
using BibleStudy.L10n;

namespace BibleStudy.Tests;

/// <summary>Every text the program asks for must exist in every shipped language, with the same {0} placeholders.</summary>
public class LocalizationTests
{
    static string SrcRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "BibleStudy.slnx"))) d = d.Parent;
        return Path.Combine(d!.FullName, "src");
    }

    static readonly Lazy<HashSet<string>> Keys = new(() => Extractor.AllKeys(SrcRoot()));

    public static IEnumerable<object[]> Languages => [["en"], ["es"], ["fr"], ["ru"]];

    [Theory, MemberData(nameof(Languages))]
    public void Every_text_is_translated(string code)
    {
        var map = Loc.Texts(code);
        var missing = Keys.Value.Where(k => !map.TryGetValue(k, out var v) || v.Length == 0).Order().ToList();
        Assert.True(missing.Count == 0, $"{missing.Count} texts missing in {code}, e.g.:\n" + string.Join("\n", missing.Take(15)));
    }

    /// <summary>The icon rail on the right is about 64 px wide: a group name longer than this is cut off. Pick a shorter word instead of resizing.</summary>
    const int MaxRailLabel = 10;

    [Theory, MemberData(nameof(Languages))]
    public void Rail_group_names_fit_the_rail(string code)
    {
        var nav = File.ReadAllText(Path.Combine(SrcRoot(), "BibleStudy.App", "MainWindow.Nav.cs"));
        var names = System.Text.RegularExpressions.Regex.Matches(nav, @"new\(K\(""([^""]+)""\), ""M").Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(names);
        var map = Loc.Texts(code);
        var tooLong = names.Select(n => (n, t: map.TryGetValue(n, out var v) && v.Length > 0 ? v : n)).Where(x => x.t.Length > MaxRailLabel).Select(x => $"{x.n} -> {x.t} ({x.t.Length})").ToList();
        Assert.True(tooLong.Count == 0, "Rail names too long in " + code + ": " + string.Join(", ", tooLong));
    }

    [Theory, MemberData(nameof(Languages))]
    public void Placeholders_match_the_source(string code)
    {
        var bad = Loc.Texts(code).Where(p => Keys.Value.Contains(p.Key) && Extractor.Placeholders(p.Key) != Extractor.Placeholders(p.Value)).Select(p => p.Key).ToList();
        Assert.True(bad.Count == 0, "different placeholders in " + code + ":\n" + string.Join("\n", bad.Take(15)));
    }

    [Theory, MemberData(nameof(Languages))]
    public void No_unused_texts(string code)
    {
        var unused = Loc.Texts(code).Keys.Where(k => !Keys.Value.Contains(k)).Order().ToList();
        Assert.True(unused.Count == 0, "texts that the program no longer uses in " + code + ":\n" + string.Join("\n", unused.Take(15)));
    }

}

/// <summary>
/// Tests that switch the language of the whole program. The language is global: while one of them runs, other tests would get English messages
/// (an import test that expects "kopiergeschützt" failed now and then). So they run alone, after all others, and always switch back.
/// </summary>
[CollectionDefinition("Language", DisableParallelization = true)]
public class LanguageCollection;

[Collection("Language")]
public class LanguageSwitchTests
{
    [Fact]
    public void Unknown_language_falls_back_to_the_default()
    {
        try
        {
            Loc.Use("xx");
            Assert.Equal(Loc.DefaultCode, Loc.Code);
            Loc.Use("de");
            Assert.Equal("Suchen", Loc.L("Suchen"));
            Assert.Equal("1 Vers fällig", Loc.L("{0} Verse fällig", 1));
            Assert.Equal("vor 1 Tag", Loc.L("vor {0} Tagen", 1));
            Assert.Equal("21 Verse fällig", Loc.L("{0} Verse fällig", 21));
            Loc.Use("en");
            Assert.Equal("Search", Loc.L("Suchen"));
            Assert.Equal("1 verse", Loc.L("{0} Verse", 1));         // one is singular in English
            Assert.Equal("11 verses", Loc.L("{0} Verse", 11));
            Assert.Equal("2 verses", Loc.L("{0} Verse", 2));
            Assert.Equal("1 note", Loc.L("{0} Notizen", 1));
            Assert.Equal("1 folder, 3 items", Loc.L("{0} Ordner, {1} Einträge", 1, 3));
            Assert.Equal("3 folders, 1 item", Loc.L("{0} Ordner, {1} Einträge", 3, 1));
        }
        finally { Loc.Use("de"); }
    }

    /// <summary>Spanish, French and Russian put the noun behind a number into the right form, too.</summary>
    [Theory]
    [InlineData("fr", "{0} Verse", 1, "1 verset")]
    [InlineData("fr", "{0} Verse", 11, "11 versets")]
    [InlineData("es", "{0} Verse", 1, "1 versículo")]
    [InlineData("es", "{0} Verse", 21, "21 versículos")]
    [InlineData("ru", "{0} Kapitel", 1, "1 глава")]
    [InlineData("ru", "{0} Kapitel", 3, "3 главы")]
    [InlineData("ru", "{0} Kapitel", 5, "5 глав")]
    [InlineData("ru", "{0} Kapitel", 12, "12 глав")]
    [InlineData("ru", "{0} Kapitel", 21, "21 глава")]
    public void Counts_take_the_right_form(string code, string key, int n, string expected)
    {
        try { Loc.Use(code); Assert.Equal(expected, Loc.L(key, n)); }
        finally { Loc.Use("de"); }
    }

    [Fact]
    public void Russian_counts_follow_the_case()
    {
        try
        {
            Loc.Use("ru");
            Assert.Equal("Поиск: 1 из 3 файлов …", Loc.L("Durchsuche {0} von {1} Dateien …", 1, 3));   // "из 3 файлов", not "из 3 файла"
            Assert.Equal("Вы отправили 1 заметку из Ин 3.", Loc.L("Du hast {0} Notizen aus {1} gesendet.", 1, "Ин 3"));
        }
        finally { Loc.Use("de"); }
    }

    /// <summary>One way to speak to the user per language: formal in French and Russian, informal in Spanish. Both were mixed before.</summary>
    [Theory]
    [InlineData("fr", @"\b(tu|ton(?! change)|ta|tes|toi)\b")]
    [InlineData("ru", @"\b(ты|тебя|тебе|тобой|тво(й|я|ё|и|его|ей|ему|им|ими|их|ю|ём))\b")]
    [InlineData("es", @"\b(usted|ustedes)\b")]
    public void The_user_is_addressed_the_same_way_everywhere(string code, string other)
    {
        var bad = Loc.Texts(code).Where(p => System.Text.RegularExpressions.Regex.IsMatch(p.Value, other, System.Text.RegularExpressions.RegexOptions.IgnoreCase)).Select(p => p.Value).ToList();
        Assert.True(bad.Count == 0, "mixed forms of address in " + code + ":\n" + string.Join("\n", bad.Take(15)));
    }

    [Theory]
    [InlineData("en"), InlineData("es"), InlineData("fr"), InlineData("ru")]
    public void The_example_for_searching_in_passages_works_as_written(string code)
    {
        const string key = "Nur in einer Stelle oder einem Buch suchen: in:\"Mt 5-7\", in:Joh, in:\"Röm 1-8; Gal\"";
        var text = Loc.Texts(code)[key];
        BibleStudy.Core.Search.ScopeFilter.Extract(text[text.IndexOf("in:", StringComparison.Ordinal)..], out var passages, out var error);
        Assert.Null(error);
        Assert.Equal(["MAT", "JHN", "ROM", "GAL"], passages!.Select(p => p.Book).Distinct());
    }

    [Theory]
    [InlineData("en", "3:16")]
    [InlineData("de", "3,16")]
    [InlineData("fr", "3,16")]
    public void Places_are_written_the_way_of_the_language(string code, string expected)
    {
        try { Loc.Use(code); Assert.Equal(expected, Loc.Place(3, 16)); }
        finally { Loc.Use("de"); }
    }

    /// <summary>The list of languages does not open the files, so the names it knows must be the ones in them.</summary>
    [Fact]
    public void The_list_of_languages_names_every_shipped_file()
    {
        var asm = typeof(Loc).Assembly;
        var files = asm.GetManifestResourceNames().Where(n => n.StartsWith("lang/")).ToList();
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            using var s = asm.GetManifestResourceStream(file)!;
            var name = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(s)!["@name"];
            Assert.Equal(name, Loc.Languages.Single(l => l.Code == Path.GetFileNameWithoutExtension(file)).Name);
        }
    }

    [Theory]
    [InlineData("de-AT", "de")]
    [InlineData("es-MX", "es")]
    [InlineData("en-GB", "en")]
    [InlineData("pt-BR", "en")]   // not shipped: English
    [InlineData("ja-JP", "en")]
    public void A_new_installation_starts_in_the_system_language_or_English(string culture, string code) =>
        Assert.Equal(code, Loc.FromSystem(System.Globalization.CultureInfo.GetCultureInfo(culture)));
}
