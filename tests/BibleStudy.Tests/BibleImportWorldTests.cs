using System.IO.Compression;
using System.Net;
using System.Text;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;

namespace BibleStudy.Tests;

/// <summary>
/// Bibles of many languages, scripts and old character sets in every kind of file: each letter has to arrive as it was, at its own place. The verses are from Bibles that are
/// in the public domain, or made up.
/// </summary>
public class BibleImportWorldTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs-world-" + Guid.NewGuid().ToString("N"));
    public BibleImportWorldTests() { Directory.CreateDirectory(_dir); Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); }
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    /// <summary>Genesis 1:1–5 (language, name of the book, verses).</summary>
    static readonly Dictionary<string, (string Book, string[] Verses)> Texts = new()
    {
        ["de"] = ("1. Mose", ["Am Anfang schuf Gott Himmel und Erde.", "Und die Erde war wüst und leer, und es war finster auf der Tiefe; und der Geist Gottes schwebte auf dem Wasser.", "Und Gott sprach: Es werde Licht! Und es ward Licht.", "Und Gott sah, daß das Licht gut war. Da schied Gott das Licht von der Finsternis", "und nannte das Licht Tag und die Finsternis Nacht. Da ward aus Abend und Morgen der erste Tag."]),
        ["fr"] = ("Genèse", ["Au commencement, Dieu créa les cieux et la terre.", "La terre était informe et vide: il y avait des ténèbres à la surface de l'abîme, et l'esprit de Dieu se mouvait au-dessus des eaux.", "Dieu dit: Que la lumière soit! Et la lumière fut.", "Dieu vit que la lumière était bonne; et Dieu sépara la lumière d'avec les ténèbres.", "Dieu appela la lumière jour, et il appela les ténèbres nuit. Ainsi, il y eut un soir, et il y eut un matin: ce fut le premier jour."]),
        ["ru"] = ("Бытие", ["В начале сотворил Бог небо и землю.", "Земля же была безвидна и пуста, и тьма над бездною, и Дух Божий носился над водою.", "И сказал Бог: да будет свет. И стал свет.", "И увидел Бог свет, что он хорош, и отделил Бог свет от тьмы.", "И назвал Бог свет днем, а тьму ночью. И был вечер, и было утро: день один."]),
        ["cs"] = ("Genesis", ["Na počátku stvořil Bůh nebe a zemi.", "Země pak byla nesličná a pustá, a tma byla nad propastí, a Duch Boží vznášel se nad vodami.", "I řekl Bůh: Buď světlo! I bylo světlo.", "A viděl Bůh světlo, že bylo dobré; i oddělil Bůh světlo od tmy.", "A nazval Bůh světlo dnem, a tmu nazval nocí. I byl večer a bylo jitro, den první."]),
        ["el"] = ("Γένεσις", ["Εν αρχή εποίησεν ο Θεός τον ουρανόν και την γην.", "Η δε γη ήτο άμορφος και έρημος· και σκότος επί του προσώπου της αβύσσου. Και πνεύμα Θεού εφέρετο επί της επιφανείας των υδάτων.", "Και είπεν ο Θεός, Γενηθήτω φως· και έγεινε φως·", "και είδεν ο Θεός το φως ότι ήτο καλόν· και διεχώρισεν ο Θεός το φως από του σκότους·", "και εκάλεσεν ο Θεός το φως, Ημέραν· το δε σκότος εκάλεσε, Νύκτα. Και έγεινεν εσπέρα και έγεινε πρωΐ, ημέρα πρώτη."]),
        ["he"] = ("בראשית", ["בראשית ברא אלהים את השמים ואת הארץ", "והארץ היתה תהו ובהו וחשך על פני תהום ורוח אלהים מרחפת על פני המים", "ויאמר אלהים יהי אור ויהי אור", "וירא אלהים את האור כי טוב ויבדל אלהים בין האור ובין החשך", "ויקרא אלהים לאור יום ולחשך קרא לילה ויהי ערב ויהי בקר יום אחד"]),
        ["ar"] = ("تكوين", ["في البدء خلق الله السماوات والارض.", "وكانت الارض خربة وخالية وعلى وجه الغمر ظلمة وروح الله يرف على وجه المياه.", "وقال الله ليكن نور فكان نور.", "ورأى الله النور انه حسن. وفصل الله بين النور والظلمة.", "ودعا الله النور نهارا والظلمة دعاها ليلا. وكان مساء وكان صباح يوما واحدا."]),
        ["zh"] = ("创世记", ["起初，神创造天地。", "地是空虚混沌，渊面黑暗；神的灵运行在水面上。", "神说：“要有光”，就有了光。", "神看光是好的，就把光暗分开了。", "神称光为“昼”，称暗为“夜”。有晚上，有早晨，这是头一日。"]),
        ["zh-Hant"] = ("創世記", ["起初，神創造天地。", "地是空虛混沌，淵面黑暗；神的靈運行在水面上。", "神說：「要有光」，就有了光。", "神看光是好的，就把光暗分開了。", "神稱光為「晝」，稱暗為「夜」。有晚上，有早晨，這是頭一日。"]),
        ["ja"] = ("創世記", ["はじめに神は天と地とを創造された。", "地は形なく、むなしく、やみが淵のおもてにあり、神の霊が水のおもてをおおっていた。", "神は「光あれ」と言われた。すると光があった。", "神はその光を見て、良しとされた。神はその光とやみとを分けられた。", "神は光を昼と名づけ、やみを夜と名づけられた。夕となり、また朝となった。第一日である。"]),
        ["ko"] = ("창세기", ["태초에 하나님이 천지를 창조하시니라", "땅이 혼돈하고 공허하며 흑암이 깊음 위에 있고 하나님의 신은 수면에 운행하시니라", "하나님이 가라사대 빛이 있으라 하시매 빛이 있었고", "그 빛이 하나님의 보시기에 좋았더라 하나님이 빛과 어두움을 나누사", "빛을 낮이라 칭하시고 어두움을 밤이라 칭하시니라 저녁이 되며 아침이 되니 이는 첫째 날이니라"]),
        ["hi"] = ("उत्पत्ति", ["आदि में परमेश्वर ने आकाश और पृथ्वी की सृष्टि की।", "और पृथ्वी बेडौल और सुनसान पड़ी थी; और गहरे जल के ऊपर अन्धियारा था: तथा परमेश्वर का आत्मा जल के ऊपर मण्डलाता था।", "तब परमेश्वर ने कहा, उजियाला हो: तो उजियाला हो गया।", "और परमेश्वर ने उजियाले को देखा कि अच्छा है; और परमेश्वर ने उजियाले को अन्धियारे से अलग किया।", "और परमेश्वर ने उजियाले को दिन और अन्धियारे को रात कहा। तथा सांझ हुई फिर भोर हुआ। इस प्रकार पहिला दिन हो गया॥"]),
        ["ta"] = ("ஆதியாகமம்", ["ஆதியிலே தேவன் வானத்தையும் பூமியையும் சிருஷ்டித்தார்.", "பூமியானது ஒழுங்கின்மையும் வெறுமையுமாய் இருந்தது; ஆழத்தின்மேல் இருள் இருந்தது; தேவ ஆவியானவர் ஜலத்தின்மேல் அசைவாடிக்கொண்டிருந்தார்.", "தேவன் வெளிச்சம் உண்டாகக்கடவது என்றார், வெளிச்சம் உண்டாயிற்று.", "வெளிச்சம் நல்லது என்று தேவன் கண்டார்; வெளிச்சத்தையும் இருளையும் தேவன் வெவ்வேறாகப் பிரித்தார்.", "தேவன் வெளிச்சத்திற்குப் பகல் என்று பேரிட்டார், இருளுக்கு இரவு என்று பேரிட்டார்; சாயங்காலமும் விடியற்காலமுமாகி முதலாம் நாள் ஆயிற்று."]),
    };

    static ParsedVerse[] Bible(string language) =>
        [.. Enumerable.Range(1, 3).SelectMany(c => Texts[language].Verses.Select((t, i) => new ParsedVerse("GEN", c, i + 1, [new Segment(t)])))];

    static string Plain(ParsedVerse v) => string.Concat(v.Segments.Where(s => s.NoteId is null).Select(s => s.Text)).Trim();
    static string All(IEnumerable<ParsedVerse> verses) => string.Join("\n", verses.Select(v => $"{v.Book} {v.Chapter}:{v.Verse} {Plain(v)}"));

    string Write(string name, string text, Encoding? e = null) { var p = Path.Combine(_dir, name); File.WriteAllBytes(p, e is null ? new UTF8Encoding(false).GetBytes(text) : [.. e.GetPreamble(), .. e.GetBytes(text)]); return p; }

    static string Lines(string language) => string.Join("\n", Bible(language).Select(v => $"{Texts[language].Book} {v.Chapter}:{v.Verse} {Plain(v)}")) + "\n";

    // ---- old character sets ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("de", 1252), InlineData("de", 850), InlineData("de", 10000), InlineData("fr", 1252), InlineData("fr", 850)]
    [InlineData("ru", 1251), InlineData("ru", 20866), InlineData("ru", 866), InlineData("ru", 28595), InlineData("cs", 1250), InlineData("cs", 28592), InlineData("cs", 852)]
    [InlineData("el", 1253), InlineData("he", 1255), InlineData("ar", 1256), InlineData("zh", 54936), InlineData("zh", 936), InlineData("zh-Hant", 950), InlineData("ja", 932), InlineData("ja", 51932), InlineData("ko", 949)]
    [InlineData("hi", 1200), InlineData("hi", 1201), InlineData("ta", 65001), InlineData("zh", 1200), InlineData("ar", 1201)]
    public void Text_in_an_old_character_set_keeps_every_letter(string language, int codePage)
    {
        var bible = BibleImporters.Read(Write("bibel.txt", Lines(language), Encoding.GetEncoding(codePage)), "de");
        Assert.Equal(All(Bible(language)), All(bible.Verses));
    }

    [Fact]
    public void UTF8_that_was_stored_as_Windows_text_is_turned_back()
    {
        var broken = Encoding.GetEncoding(1252).GetString(Encoding.UTF8.GetBytes(Lines("de")));
        Assert.Contains("wÃ¼st", broken);
        var bible = BibleImporters.Read(Write("bibel.txt", broken), "de");
        Assert.Equal(All(Bible("de")), All(bible.Verses));
        Assert.Equal(1, bible.Log!.Count(ImportLog.Kind.TextRepaired));
    }

    [Fact]
    public void The_character_set_can_be_named_by_hand()
    {
        var path = Write("bibel.txt", Lines("ru"), Encoding.GetEncoding(1251));
        Assert.Equal(All(Bible("ru")), All(BibleImporters.Read([path], "ru", null, "windows-1251").Verses));
        Assert.Throws<InvalidDataException>(() => BibleImporters.Read([path], "ru", null, "windows-1252"));   // no book of that name
    }

    // ---- languages ------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("de"), InlineData("fr"), InlineData("ru"), InlineData("cs"), InlineData("he"), InlineData("ar"), InlineData("zh"), InlineData("ja"), InlineData("ko"), InlineData("hi"), InlineData("ta")]
    public void The_language_is_told_from_the_text(string language) =>
        Assert.Equal(language, LanguageGuess.Normalize(BibleImporters.Read(Write("bibel.txt", Lines(language)), "de").DetectedLanguage));

    [Theory]
    [InlineData("Johannesevangelium", "JHN"), InlineData("ΚΑΤΑ ΙΩΑΝΝΗΝ", "JHN"), InlineData("От Иоанна", "JHN"), InlineData("إنجيل يوحنا", "JHN"), InlineData("요한복음", "JHN"), InlineData("ヨハネによる福音書", "JHN"), InlineData("约翰福音", "JHN"), InlineData("யோவான்", "JHN")]
    [InlineData("II Samuel", "2SA"), InlineData("1st Kings", "1KI"), InlineData("१ कुरिन्थियों", "1CO"), InlineData("ESAIE", "ISA"), InlineData("LEVİLİLER", "LEV")]
    public void Books_are_known_by_their_names_in_many_languages(string name, string book) => Assert.Equal(book, BibleImporters.BookFromName(name) ?? BookNames.Find(name));

    // ---- kinds of files -------------------------------------------------------------------------------------------------------------

    static string X(string s) => WebUtility.HtmlEncode(s);
    static string PerChapter(string language, Func<int, string> open, Func<ParsedVerse, string> verse, string close = "") =>
        string.Concat(Bible(language).GroupBy(v => v.Chapter).Select(g => open(g.Key) + string.Concat(g.Select(verse)) + close));

    static readonly Dictionary<string, (string File, Func<string, string> Make)> Kinds = new()
    {
        ["usfm"] = ("01-GEN.usfm", l => $"\\id GEN\n\\h {Texts[l].Book}\n\\mt1 {Texts[l].Book}\n" + PerChapter(l, c => $"\\c {c}\n\\p\n", v => $"\\v {v.Verse} {Plain(v)}\n")),
        ["usx"] = ("GEN.usx", l => "<?xml version=\"1.0\"?><usx version=\"3.0\"><book code=\"GEN\" style=\"id\"/>" + PerChapter(l, c => $"<chapter number=\"{c}\" style=\"c\" sid=\"GEN {c}\"/><para style=\"p\">", v => $"<verse number=\"{v.Verse}\" style=\"v\" sid=\"GEN {v.Chapter}:{v.Verse}\"/>{X(Plain(v))}<verse eid=\"GEN {v.Chapter}:{v.Verse}\"/>", "</para>") + "</usx>"),
        ["osis"] = ("b.xml", l => "<osis><osisText osisIDWork=\"T\"><div type=\"book\" osisID=\"Gen\">" + PerChapter(l, c => $"<chapter osisID=\"Gen.{c}\">", v => $"<verse osisID=\"Gen.{v.Chapter}.{v.Verse}\">{X(Plain(v))}</verse>", "</chapter>") + "</div></osisText></osis>"),
        ["osis milestones"] = ("b.osis", l => "<osis><osisText osisIDWork=\"T\"><div type=\"book\" osisID=\"Gen\">" + PerChapter(l, c => $"<chapter sID=\"Gen.{c}\" osisID=\"Gen.{c}\"/>", v => $"<verse sID=\"Gen.{v.Chapter}.{v.Verse}\" osisID=\"Gen.{v.Chapter}.{v.Verse}\"/>{X(Plain(v))}<verse eID=\"Gen.{v.Chapter}.{v.Verse}\"/>") + "</div></osisText></osis>"),
        ["zefania"] = ("b.xml", l => "<XMLBIBLE biblename=\"T\"><BIBLEBOOK bnumber=\"1\">" + PerChapter(l, c => $"<CHAPTER cnumber=\"{c}\">", v => $"<VERS vnumber=\"{v.Verse}\">{X(Plain(v))}</VERS>", "</CHAPTER>") + "</BIBLEBOOK></XMLBIBLE>"),
        ["opensong"] = ("b.xml", l => $"<bible><b n=\"{X(Texts[l].Book)}\">" + PerChapter(l, c => $"<c n=\"{c}\">", v => $"<v n=\"{v.Verse}\">{X(Plain(v))}</v>", "</c>") + "</b></bible>"),
        ["usfx"] = ("b.usfx", l => "<usfx><book id=\"GEN\">" + PerChapter(l, c => $"<c id=\"{c}\"/><p>", v => $"<v id=\"{v.Verse}\"/>{X(Plain(v))}<ve/>", "</p>") + "</book></usfx>"),
        ["csv"] = ("b.csv", l => "book,chapter,verse,text\n" + PerChapter(l, _ => "", v => $"{Texts[l].Book},{v.Chapter},{v.Verse},\"{Plain(v).Replace("\"", "\"\"")}\"\n")),
        ["csv numbers"] = ("n.csv", l => PerChapter(l, _ => "", v => $"010{v.Chapter:00}{v.Verse:000};1;{v.Chapter};{v.Verse};\"{Plain(v).Replace("\"", "\"\"")}\"\n")),
        ["tsv"] = ("b.tsv", l => PerChapter(l, _ => "", v => $"GEN\t{v.Chapter}\t{v.Verse}\t{Plain(v)}\n")),
        ["json"] = ("b.json", l => "{\"books\":[{\"name\":" + System.Text.Json.JsonSerializer.Serialize(Texts[l].Book) + ",\"chapters\":[" + string.Join(",", Bible(l).GroupBy(v => v.Chapter).Select(g => $"{{\"chapter\":{g.Key},\"verses\":[" + string.Join(",", g.Select(v => $"{{\"verse\":{v.Verse},\"text\":{System.Text.Json.JsonSerializer.Serialize(Plain(v))}}}")) + "]}")) + "]}]}"),
        ["markdown"] = ("b.md", l => $"# {Texts[l].Book}\n\n" + PerChapter(l, c => $"## {c}\n\n", v => $"**{v.Verse}** {Plain(v)}\n\n")),
        ["html"] = ("b.html", l => $"<html><body><h1>{X(Texts[l].Book)}</h1>" + PerChapter(l, c => $"<h2>{c}</h2><p>", v => $"<sup>{v.Verse}</sup> {X(Plain(v))} ", "</p>") + "</body></html>"),
        ["text"] = ("b.txt", l => $"{Texts[l].Book}\n\n" + PerChapter(l, c => $"{Texts[l].Book} {c}\n", v => $"{v.Verse} {Plain(v)}\n")),
        ["fb2"] = ("b.fb2", l => $"<FictionBook xmlns=\"http://www.gribuser.ru/xml/fictionbook/2.0\"><body><section><title><p>{X(Texts[l].Book)}</p></title>" + PerChapter(l, c => $"<section><title><p>{c}</p></title>", v => $"<p>{v.Verse} {X(Plain(v))}</p>", "</section>") + "</section></body></FictionBook>"),
    };

    public static TheoryData<string, string> KindsAndLanguages()
    {
        var d = new TheoryData<string, string>();
        foreach (var k in Kinds.Keys) foreach (var l in new[] { "de", "ru", "ar", "he", "zh", "ko", "ta" }) d.Add(k, l);
        return d;
    }

    [Theory, MemberData(nameof(KindsAndLanguages))]
    public void Every_kind_of_file_gives_the_same_verses(string kind, string language)
    {
        var (file, make) = Kinds[kind];
        Assert.Equal(All(Bible(language)), All(BibleImporters.Read(Write(file, make(language)), "de").Verses));
    }

    [Fact]
    public void Several_files_chosen_together_are_one_Bible()
    {
        var gen = Write("01.usfm", Kinds["usfm"].Make("de")); var exo = Write("02.usfm", Kinds["usfm"].Make("de").Replace("\\id GEN", "\\id EXO"));
        var bible = BibleImporters.Read([exo, gen], "de");
        Assert.Equal(["GEN", "EXO"], bible.Verses.Select(v => v.Book).Distinct().OrderBy(BookData.Position));
        Assert.Equal(30, bible.Verses.Count);
    }

    [Fact]
    public void USFM_marks_do_not_get_into_the_text()
    {
        var path = Write("PSA.usfm", "\\id PSA\n\\c 1\n\\s1 Zwei Wege\n\\q1\n\\v 1 Wohl dem,\\f + \\fr 1,1 \\ft Eine Fußnote.\\f* der nicht wandelt \\add im Rat\\add*\n\\q2 der \\w Gottlosen|strong=\"H7563\"\\w*,\\x - \\xo 1,1 \\xt Spr 1,10\\x*\n\\v 2-3 sondern hat \\nd Lust\\nd* am Gesetz.\n"
            + string.Concat(Enumerable.Range(4, 10).Select(n => $"\\v {n} Noch ein Vers.\n")));
        var bible = BibleImporters.Read(path, "de");
        Assert.Equal("Wohl dem, der nicht wandelt im Rat der Gottlosen,", Plain(bible.Verses[0]));
        Assert.Equal("Eine Fußnote.", Assert.Single(bible.Footnotes).Note.Text);
        Assert.Equal((2, 3), (bible.Verses[1].Verse, bible.Verses[1].EndVerse));
        Assert.Contains(bible.Verses[0].Segments, s => s.Line == 2);
        Assert.Contains(bible.Verses[0].Segments, s => s.Strongs?.Contains("H7563") == true);
        Assert.Equal("Zwei Wege", Assert.Single(bible.Headings!).Text);
    }

    [Fact]
    public void A_heading_that_is_called_like_a_book_does_not_end_the_book()
    {
        var html = "<html><body><h1>1. Chronik</h1><h2>2</h2><p><sup>1</sup> Dies sind die Kinder Israels.</p><h3>Juda</h3><h3>Die Nachkommen</h3><p>" + string.Concat(Enumerable.Range(2, 12).Select(n => $"<sup>{n}</sup> Ein weiterer Name. ")) + "</p></body></html>";
        Assert.All(BibleImporters.Read(Write("b.html", html), "de").Verses, v => Assert.Equal(("1CH", 2), (v.Book, v.Chapter)));
    }

    [Fact]
    public void Numbered_sayings_inside_a_chapter_are_no_chapters()
    {
        var html = "<html><body><h1>Sprüche</h1><h2>24</h2>" + string.Concat(Enumerable.Range(1, 14).Select(n => $"<h3>{n + 18}</h3><p><sup>{n}</sup> Ein Spruch der Weisen.</p>")) + "</body></html>";
        Assert.All(BibleImporters.Read(Write("b.html", html), "de").Verses, v => Assert.Equal(("PRO", 24), (v.Book, v.Chapter)));
    }

    [Fact]
    public void A_book_under_a_wrong_number_is_known_by_its_verses()
    {
        // Ruth under the number of a book no one knows
        int[] ruth = [22, 23, 18, 22];
        var xml = "<XMLBIBLE biblename=\"T\"><BIBLEBOOK bnumber=\"99\">" + string.Concat(ruth.Select((n, c) => $"<CHAPTER cnumber=\"{c + 1}\">" + string.Concat(Enumerable.Range(1, n).Select(v => $"<VERS vnumber=\"{v}\">Vers {v} im Kapitel.</VERS>")) + "</CHAPTER>")) + "</BIBLEBOOK></XMLBIBLE>";
        var bible = BibleImporters.Read(Write("b.xml", xml), "de");
        Assert.All(bible.Verses, v => Assert.Equal("RUT", v.Book));
        Assert.Equal(1, bible.Log!.Count(ImportLog.Kind.BookFound));
    }

    static string Book(string name, params int[] chapters) => $"<b n=\"{name}\">" + string.Concat(chapters.Select((n, c) => $"<c n=\"{c + 1}\">" + string.Concat(Enumerable.Range(1, n).Select(v => $"<v n=\"{v}\">Vers {v} von {n}.</v>")) + "</c>")) + "</b>";

    [Fact]
    public void Books_with_the_same_name_are_told_apart()
    {
        // some Bibles call the gospel and all three letters just "John"
        var bible = BibleImporters.Read(Write("b.xml", "<bible>" + Book("Johannes", 51, 25, 36, 54, 47) + Book("Johannes", 10, 29, 24, 21, 21) + Book("Johannes", 13) + Book("Johannes", 15) + "</bible>"), "de");
        Assert.Equal([("JHN", 213), ("1JN", 105), ("2JN", 13), ("3JN", 15)], bible.Verses.GroupBy(v => v.Book).Select(g => (g.Key, g.Count())));
    }

    [Fact]
    public void A_book_whose_title_no_one_knows_does_not_become_chapters_of_the_one_before()
    {
        int[] sizes = [30, 30, 21, 23, 29, 23, 25, 18];
        var html = "<html><body><h1>Philipper</h1>" + string.Concat(sizes.Select((n, c) => (c == 4 ? "<h1>Xyzzy plugh und noch viele andere Worte</h1>" : "") + $"<h2>{(c < 4 ? c + 1 : c - 3)}</h2><p>" + string.Concat(Enumerable.Range(1, n).Select(v => $"<sup>{v}</sup>Ein Satz des Briefes. ")) + "</p>")) + "</body></html>";
        Assert.Equal([("PHP", 104), ("COL", 95)], BibleImporters.Read(Write("b.html", html), "de").Verses.GroupBy(v => v.Book).Select(g => (g.Key, g.Count())));
    }

    [Theory]
    [InlineData("<div class='mt'>5. Mose</div><div class='chapterlabel'>13</div><p><sup>12</sup>Aa bb. <sup>13</sup>Cc dd.</p><div class='chapterlabel'>18</div><p><sup>14</sup>Ee ff. <sup>15</sup>Gg hh. <sup>16</sup>Ii jj.</p>")]
    [InlineData("<p>5. Mose</p><p>5. Mose 13</p><p><sup>12</sup>Aa bb. <sup>13</sup>Cc dd.</p><p>5. Mose 18</p><p><sup>14</sup>Ee ff. <sup>15</sup>Gg hh. <sup>16</sup>Ii jj.</p>")]
    public void Parts_of_a_book_keep_their_chapters_also_when_the_verses_happen_to_count_on(string body) =>
        Assert.Equal(["DEU 13:12", "DEU 13:13", "DEU 18:14", "DEU 18:15", "DEU 18:16"], BibleImporters.Read(Write("b.html", "<html><body>" + body + "<h1>5. Mose</h1><h2>30</h2><p>" + string.Concat(Enumerable.Range(1, 9).Select(n => $"<sup>{n}</sup>Ii jj. ")) + "</p></body></html>"), "de").Verses.Take(5).Select(v => $"{v.Book} {v.Chapter}:{v.Verse}"));

    [Fact]
    public void The_letters_over_Psalm_119_and_names_in_headings_are_no_books()
    {
        string Verses(int from, int to) => "<p>" + string.Concat(Enumerable.Range(from, to - from + 1).Select(n => $"<sup>{n}</sup>Ein Vers. ")) + "</p>";
        var html = "<html><body><h1>Psalmen</h1><h2>119</h2>" + Verses(1, 32) + "<h3>HE</h3><h3>-5-</h3>" + Verses(33, 40) + "<h3>Lob des Herrn (12)</h3>" + Verses(41, 48) + "</body></html>";
        Assert.All(BibleImporters.Read(Write("b.html", html), "de").Verses, v => Assert.Equal(("PSA", 119), (v.Book, v.Chapter)));
    }

    [Fact]
    public void Verses_in_another_order_stay_in_their_chapter()
    {
        var text = "Johannes\n\nJohannes 14\n" + string.Concat(new[] { 3, 4, 5, 6, 1, 2, 7, 8, 9, 10, 11 }.Select(n => $"{n} Ein Vers des Kapitels.\n")) + "\nJohannes 15\n1 Der Weinstock.\n2 Die Reben.\n";
        Assert.Equal([(14, 11), (15, 2)], BibleImporters.Read(Write("b.txt", text), "de").Verses.GroupBy(v => v.Chapter).Select(g => (g.Key, g.Count())));
    }

    [Fact]
    public void Codes_of_USFM_in_a_file_of_another_format_become_what_they_mean()
    {
        // as they stand in Zefania files of the New Testament in Nukna, Zia and Swahili
        var xml = """<bible><b n="Markus"><c n="6"><v n="1">Eins \q und \bd zwei\bd*.</v><v n="2">Zwei ic\is Die Synagoge (Markus 6:2)\ie</v><v n="3">Drei. \v 4 Vier.</v><v n="5">Schluss.”\id LUK NT0018. LUKAS\h LUKAS\mt Das Evangelium</v>""";
        Assert.Equal(["Eins und zwei.", "Zwei", "Drei.", "Vier.", "Schluss.”"], BibleImporters.Read(Write("b.xml", xml + More("b.xml", 6)), "de").Verses.Take(5).Select(Plain));
    }

    [Fact]
    public void Late_books_under_the_names_of_others_find_their_place()
    {
        // an Italian and a Croatian Zefania file: Baruch is called "Judit" there, Judith is called "Baruch"
        int[] baruch = [22, 35, 38, 37, 9, 72], judith = [16, 28, 10, 15, 24, 21, 32, 36, 14, 23, 23, 20, 20, 19, 14, 25];
        Assert.Equal([("BAR", 213), ("JDT", 340)], BibleImporters.Read(Write("b.xml", "<bible>" + Book("Judit", baruch) + Book("Baruch", judith) + "</bible>"), "de").Verses.GroupBy(v => v.Book).Select(g => (g.Key, g.Count())));
    }

    [Fact]
    public void Verses_in_one_paragraph_are_taken_apart_also_where_some_are_missing()
    {
        string Line(params int[] verses) => string.Join(" ", verses.Select(v => $"{v} Und es geschah (30:{v}) in 40 Tagen, sprach er.")) + "\n";
        var text = "1. Mose\n\n1\n" + Line(1, 2, 3, 4) + Line(5, 6, 8, 10) + Line(11, 14, 17, 18) + Line(19, 20, 21, 22) + "\n2\n" + Line(1, 2, 3, 4) + Line(5, 6, 7, 8);
        var verses = BibleImporters.Read(Write("b.txt", text), "de").Verses;
        Assert.Equal([1, 2, 3, 4, 5, 6, 8, 10, 11, 14, 17, 18, 19, 20, 21, 22, 1, 2, 3, 4, 5, 6, 7, 8], verses.Select(v => v.Verse));
        Assert.All(verses, v => Assert.Equal($"Und es geschah (30:{v.Verse}) in 40 Tagen, sprach er.", Plain(v)));
    }

    [Fact]
    public void Single_chapters_and_verses_of_a_book_keep_their_numbers()
    {
        string Verses(int from, int n) => string.Concat(Enumerable.Range(from, n).Select(v => $"{v} Ein Vers.\n"));
        var verses = BibleImporters.Read(Write("b.txt", "Matth\u00E4us\n\nMatth\u00E4us 13\n" + Verses(24, 7) + "\nMatth\u00E4us 26\n" + Verses(14, 9) + "\nMarkus\n\nMarkus 4\n" + Verses(1, 5)), "de").Verses;
        Assert.Equal(["MAT 13", "MAT 26", "MRK 4"], verses.Select(v => $"{v.Book} {v.Chapter}").Distinct());
    }

    /// <summary>The rest of the chapter: a file with only a few verses is no Bible.</summary>
    static string More(string file, int from) => string.Concat(Enumerable.Range(from, 14).Select(n => file switch { "b.usfm" => $"\\v {n} Ein Vers.\n", "b.md" => $"**{n}** Ein Vers.\n", "b.xml" => $"<v n=\"{n}\">Ein Vers.</v>", _ => $"{n} Ein Vers.\n" })) + (file == "b.xml" ? "</c></b></bible>" : "");

    [Theory]
    [InlineData("b.usfm", "\\id 1CH\n\\c 29\n\\v 3 Das Haus.\n\\v 4 \u2013 3 000 Talente Gold.\n\\v 5-6 Und dann.\n")]
    [InlineData("b.txt", "1. Chronik\n\n1. Chronik 29\n3 Das Haus.\n4 \u2013 3 000 Talente Gold.\n5-6 Und dann.\n")]
    public void A_number_behind_a_dash_is_a_span_of_verses_only_when_it_goes_up(string file, string text)
    {
        var verses = BibleImporters.Read(Write(file, text + More(file, 7)), "de").Verses;
        Assert.Equal("\u2013 3 000 Talente Gold.", Plain(verses.Single(v => v.Verse == 4)));
        Assert.Equal(6, verses.Single(v => v.Verse == 5).EndVerse);
    }

    [Theory]
    [InlineData("b.md", "# Matth\u00E4us\n\n## 5\n\n**1** Sagt <<E>> und <<Dai>>.\n**2** Noch ein Vers.\n")]
    [InlineData("b.xml", "<bible><b n=\"Matth\u00E4us\"><c n=\"5\"><v n=\"1\">Sagt &lt;&lt;E&gt;&gt; und &lt;&lt;Dai&gt;&gt;.</v><v n=\"2\">Noch ein Vers.</v>")]
    public void A_letter_in_double_angle_brackets_is_a_quotation(string file, string text) =>
        Assert.Equal("Sagt <<E>> und <<Dai>>.", Plain(BibleImporters.Read(Write(file, text + More(file, 3)), "de").Verses[0]));

    [Fact]
    public void The_second_and_third_letter_of_John_with_one_name_keep_their_order()
    {
        // the Bible in Zapotec of Tabaa calls both "2 Juan"
        string One(int n) => "2 Juan\n\n2 Juan 1\n" + string.Concat(Enumerable.Range(1, n).Select(v => $"{v} Neda' benne' gula wen zrin.\n")) + "\n";
        Assert.Equal([("2JN", 13), ("3JN", 15)], BibleImporters.Read(Write("b.txt", One(13) + One(15)), "zat").Verses.GroupBy(v => v.Book).Select(g => (g.Key, g.Count())));
    }

    [Fact]
    public void Scripts_whose_letters_take_two_characters_are_read()
    {
        // Hanifi Rohingya: "Matthew", "2 Corinthians" and a few words
        string[] books = ["\U00010D14\U00010D21\U00010D03\U00010D1E", "\U00010D13\U00010D1F\U00010D11\U00010D1D\U00010D25\U00010D0F\U00010D22"]; const string word = "\U00010D00\U00010D1E\U00010D0F\U00010D1D\U00010D24";
        var text = string.Concat(books.Select(b => b + "\n\n" + b + " 1\n" + string.Concat(Enumerable.Range(1, 12).Select(n => $"{n} {word} {word}.\n")) + "\n"));
        var bible = BibleImporters.Read(Write("b.txt", text), "");
        Assert.Equal([("MAT", 12), ("LUK", 12)], bible.Verses.GroupBy(v => v.Book).Select(g => (g.Key, g.Count())));
        Assert.All(bible.Verses, v => Assert.Equal($"{word} {word}.", Plain(v)));
    }

    [Fact]
    public void Lone_vowel_signs_do_not_stop_the_reading()
    {
        var text = System.Text.RegularExpressions.Regex.Replace(Lines("ar"), "(?<=:[0-9]+ .+) ", " \u064E ");
        Assert.Equal(Bible("ar").Length, BibleImporters.Read(Write("b.txt", text), "").Verses.Count);
    }

    // ---- the check before a Bible is taken over -------------------------------------------------------------------------------------

    static ParsedBible Ruth(Func<int, int, string?>? change = null)
    {
        int[] sizes = [22, 23, 18, 22]; string[] words = ["Zu", "der", "Zeit", "der", "Richter", "ward", "eine", "Teuerung", "im", "Lande", "und", "ein", "Mann", "zog", "wallen"];
        var verses = new List<ParsedVerse>();
        for (var c = 1; c <= 4; c++)
            for (var v = 1; v <= sizes[c - 1]; v++)
            {
                var text = $"{words[v % 15]} {words[c]} {words[(v + c) % 15]} {words[(v * 7 + c) % 15]} {words[(v * 3) % 15]} {words[v / 15]}, sprach Boas.";
                if (change is not null) { if (change(c, v) is not { } other) continue; if (other.Length > 0) text = other; }
                verses.Add(new ParsedVerse("RUT", c, v, [new Segment(text)]));
            }
        return new ParsedBible("Test", "T", "de", verses, []);
    }

    [Fact]
    public void The_check_finds_nothing_in_a_whole_book() { var r = ImportReview.Of(Ruth()); Assert.Empty(r.Points); Assert.Equal(ImportReview.Verdict.Good, r.Result); }

    [Fact]
    public void The_check_names_every_missing_verse()
    {
        var r = ImportReview.Of(Ruth((c, v) => (c, v) is (2, 5) or (4, 17) ? null : ""));
        Assert.Equal([(2, 5), (4, 17)], Assert.Single(r.Points).Places.Select(p => (p.Chapter, p.Verse)));
        Assert.Equal(2, r.Shelf.Single().Missing);
    }

    [Fact]
    public void The_check_finds_a_chapter_that_is_not_there() => Assert.Contains(ImportReview.Of(Ruth((c, _) => c == 3 ? null : "")).Points, p => p.Places.Any(x => (x.Chapter, x.Verse) == (3, 0)));

    [Theory]
    [InlineData("Und Boas sprach zu ihr. 6 Da antwortete der Knecht und sprach.", true)]
    [InlineData("Und Boas spr\uFFFDch zu ihr am Abend.", false)]
    [InlineData("Und Boas sprÃ¤ch zu ihr wÃ¤hrend der Ernte.", false)]
    [InlineData("Und Boas H1162 sprach H559 zu ihr.", false)]
    [InlineData("Und Boas <i>sprach</i> zu ihr.", false)]
    [InlineData("Und B\u043Eas sprach zu ihr.", false)]
    [InlineData("12 34", false)]
    [InlineData("Und Boas spr\u00EF\u00BF\u00BDch zu ihr w\u00EF\u00BF\u00BDhrend der Ernte.", false)]
    public void The_check_finds_a_damaged_verse(string text, bool swallowsNext)
    {
        var r = ImportReview.Of(Ruth((c, v) => (c, v) == (2, 5) ? text : swallowsNext && (c, v) == (2, 6) ? null : ""));
        Assert.Contains(r.Points, p => p.Places.Any(x => x.Chapter == 2 && x.Verse is 5 or 6));
    }

    [Fact]
    public void Text_full_of_unreadable_letters_is_not_recommended() =>
        Assert.Equal(ImportReview.Verdict.Bad, ImportReview.Of(Ruth((_, v) => v % 3 == 0 ? "Und Boas spr\uFFFDch zu ihr." : "")).Result);

    // ---- in the reader --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Direction_combined_verses_late_books_and_lines_of_poetry_reach_the_reader()
    {
        var store = new LocalBibleStore(Path.Combine(_dir, "local.db"));
        var id = store.Save(new ParsedBible("عربي", "AR", "ar", [new ParsedVerse("MAT", 1, 1, [new Segment("كتاب ميلاد يسوع", Line: 1), new Segment(" المسيح", Line: 2)], 3), .. Bible("ar"), new ParsedVerse("TOB", 1, 1, [new Segment("سفر اخبار طوبيت")])], []));
        Assert.Equal("rtl", (await store.GetTranslationsAsync()).Single().TextDirection);
        Assert.Equal(["GEN", "TOB", "MAT"], (await store.GetBooksAsync(id)).Select(b => b.Id).OrderBy(BookData.Position));
        var verse = (await store.GetChapterAsync(id, "MAT", 1)).Verses.Single();
        Assert.Equal("1–3", verse.Label);
        Assert.Equal([1, 2], verse.Segments.Select(s => s.Line));
    }

    [Fact]
    public void The_own_text_file_keeps_combined_verses_and_lines_of_poetry()
    {
        var bible = new ParsedBible("T", "T", "de", [new ParsedVerse("PSA", 1, 1, [new Segment("Wohl dem,", Line: 1), new Segment(" der nicht wandelt", Line: 2)], 2), new ParsedVerse("TOB", 1, 1, [new Segment("Tobit war aus dem Stamm Naphthali.")])], []);
        var again = BibleTextFile.Read(BibleTextFile.Write(bible).Split('\n').Select(l => l.TrimEnd('\r')), "x", "de");
        Assert.Equal((2, "TOB"), (again.Verses[0].EndVerse, again.Verses[1].Book));
        Assert.Equal(["Wohl dem,|1", " der nicht wandelt|2"], again.Verses[0].Segments.Select(s => s.Text + "|" + s.Line));
    }
}
