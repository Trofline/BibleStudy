using BibleStudy.Core;
using BibleStudy.Core.Features;

namespace BibleStudy.Tests;

/// <summary>The collection of all features on the help page: complete entries, ways that name real buttons, and a search that finds them.</summary>
public class FeatureGuideTests
{
    [Fact]
    public void Every_entry_is_complete_and_has_an_id_of_its_own()
    {
        Assert.True(FeatureGuide.All.Count > 280, $"only {FeatureGuide.All.Count} features");
        Assert.Empty(FeatureGuide.All.GroupBy(f => f.Id).Where(g => g.Count() > 1).Select(g => g.Key));
        Assert.Empty(FeatureGuide.All.GroupBy(f => f.Title).Where(g => g.Count() > 1).Select(g => g.Key));
        Assert.All(FeatureGuide.All, f =>
        {
            Assert.False(string.IsNullOrWhiteSpace(f.Category), f.Id);
            Assert.True(f.Text.Length is > 20 and < 320, $"{f.Id}: {f.Text.Length} letters");
        });
    }

    /// <summary>A button that is renamed takes its key along: then the way to the feature has to be changed too.</summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public void Every_step_of_a_way_is_a_text_of_the_program(bool phone)
    {
        var known = Loc.Texts("en");
        var unknown = FeatureGuide.All.SelectMany(f => FeatureGuide.Way(f, phone).Where(s => !known.ContainsKey(s)).Select(s => $"{f.Id}: {s}")).ToList();
        Assert.True(unknown.Count == 0, string.Join("\n", unknown));
    }

    [Theory]
    [InlineData("search", "Leiste rechts › Suchen", "Suche")]
    [InlineData("parallel", "Leiste über dem Text › Parallel", "Werkzeuge › Parallel")]
    [InlineData("palette", "Leiste oben › Gehe zu", "Mehr › Gehe zu und Befehle")]
    [InlineData("line-height", "Einstellungen › Text und Schrift › Zeilenabstand", "Mehr › Einstellungen › Text und Schrift › Zeilenabstand")]
    [InlineData("quick-editor", "Leiste rechts › Explorer › Quick Editor", "Notizen › Quick Editor")]
    [InlineData("open-passage", "Leiste oben › Buch", "Titel oben")]
    public void The_way_begins_at_the_bar_of_the_device(string id, string pc, string phone)
    {
        var f = FeatureGuide.All.Single(x => x.Id == id);
        Assert.Equal(pc, string.Join(" › ", FeatureGuide.Way(f, false)));
        Assert.Equal(phone, string.Join(" › ", FeatureGuide.Way(f, true)));
    }

    [Theory]
    [InlineData("timer", "timer")]
    [InlineData("TIMER", "timer")]
    [InlineData("eigene übersetzung", "my-translation")]
    [InlineData("dunkelmodus", "theme")]      // only among the extra words
    [InlineData("beamer", "present")]
    [InlineData("qr", "live")]
    public void The_search_finds_a_feature_by_its_name_and_by_other_words(string typed, string id) =>
        Assert.Contains(id, FeatureGuide.Find(typed, false).Take(6).Select(f => f.Id));

    [Fact]
    public void A_hit_in_the_title_comes_first_and_all_words_must_occur()
    {
        Assert.Equal("timer", FeatureGuide.Find("Timer", false)[0].Id);
        Assert.Equal("xrefs", FeatureGuide.Find("Querverweise", false)[0].Id);
        Assert.Empty(FeatureGuide.Find("Timer Hebräisch", false));
        Assert.Equal(FeatureGuide.All.Count, FeatureGuide.Find("  ", false).Count);
    }

    /// <summary>On a phone the hints about keys go (Loc.ForPhone), and with them whole sentences about arrows: a feature must not lose what it is about.</summary>
    [Theory]
    [InlineData("de"), InlineData("en"), InlineData("es"), InlineData("fr"), InlineData("ru")]
    public void The_texts_stay_whole_on_a_phone(string code)
    {
        var texts = code == "de" ? null : Loc.Texts(code);
        foreach (var f in FeatureGuide.All.Where(f => f.On != FeatureOn.Computer))
            foreach (var key in new[] { f.Title, f.Text })
            {
                var pc = texts is null ? key : texts[key];
                var phone = Loc.ForPhone(pc);
                Assert.True(phone.Length > pc.Length * 0.85 - 6, $"{f.Id} ({code}): {pc} → {phone}");
                Assert.DoesNotMatch("(?i)rechtsklick|right.click|clic derecho|clic droit|правой кнопкой", phone);
            }
    }
}
