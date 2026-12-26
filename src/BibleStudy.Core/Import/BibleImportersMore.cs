using System.Text.RegularExpressions;

namespace BibleStudy.Core.Import;

/// <summary>
/// The names of the books as files of all kinds write them, and the marks of running text.
/// </summary>
public static partial class BibleImporters
{
    // ---- book names -------------------------------------------------------------------------------------------------------

    static readonly Dictionary<string, string> BookLookup = BuildBookLookup();

    static string Key(string s) => new string(s.Where(c => char.IsLetterOrDigit(c) || char.IsSurrogate(c)).ToArray()).ToLowerInvariant();

    static Dictionary<string, string> BuildBookLookup()
    {
        var d = new Dictionary<string, string>();
        void Put(string name, string usfm) { var k = Key(name); if (k.Length > 0) d.TryAdd(k, usfm); }
        for (var i = 0; i < 66; i++)
        {
            var id = BookData.UsfmIds[i];
            Put(id, id); Put(BookData.GermanNames[i], id); Put(BookData.EnglishNames[i], id); Put(BookData.GermanAbbreviations[i], id); Put((i + 1).ToString(), id);
        }
        // OSIS ids and common English abbreviations
        const string extra = "Gen:GEN Exod:EXO Lev:LEV Num:NUM Deut:DEU Josh:JOS Judg:JDG Ruth:RUT 1Sam:1SA 2Sam:2SA 1Kgs:1KI 2Kgs:2KI 1Chr:1CH 2Chr:2CH Ezra:EZR Neh:NEH Esth:EST Job:JOB Ps:PSA Prov:PRO Eccl:ECC Song:SNG Isa:ISA Jer:JER Lam:LAM Ezek:EZK Dan:DAN Hos:HOS Joel:JOL Amos:AMO Obad:OBA Jonah:JON Mic:MIC Nah:NAM Hab:HAB Zeph:ZEP Hag:HAG Zech:ZEC Mal:MAL " +
            "Matt:MAT Mark:MRK Luke:LUK John:JHN Acts:ACT Rom:ROM 1Cor:1CO 2Cor:2CO Gal:GAL Eph:EPH Phil:PHP Col:COL 1Thess:1TH 2Thess:2TH 1Tim:1TI 2Tim:2TI Titus:TIT Phlm:PHM Heb:HEB Jas:JAS 1Pet:1PE 2Pet:2PE 1John:1JN 2John:2JN 3John:3JN Jude:JUD Rev:REV " +
            "Ge:GEN Ex:EXO Le:LEV Nu:NUM Dt:DEU Jos:JOS Jdg:JDG 1Sa:1SA 2Sa:2SA 1Ki:1KI 2Ki:2KI 1Ch:1CH 2Ch:2CH Ne:NEH Es:EST Pr:PRO Ec:ECC So:SNG Is:ISA Eze:EZK Da:DAN Ho:HOS Jl:JOL Am:AMO Ob:OBA Jon:JON Mi:MIC Na:NAM Zep:ZEP Zec:ZEC Mt:MAT Mk:MRK Lk:LUK Jn:JHN Ro:ROM 1Co:1CO 2Co:2CO Ga:GAL Php:PHP 1Th:1TH 2Th:2TH 1Ti:1TI 2Ti:2TI Tit:TIT Phm:PHM He:HEB Jam:JAS 1Pe:1PE 2Pe:2PE 1Jn:1JN 2Jn:2JN 3Jn:3JN Re:REV Psalm:PSA Psalms:PSA " +
            // the abbreviations of Logos that are not above
            "Ru:RUT Ezr:EZR Je:JER La:LAM Joe:JOL Ac:ACT Jud:JUD Tt:TIT " +
            // the late books
            "Tob:TOB Jdt:JDT AddEsth:ESG EsthGr:ESG AddEsther:ESG Wis:WIS Sir:SIR Ecclesiasticus:SIR Bar:BAR EpJer:LJE PrAzar:S3Y Sus:SUS Bel:BEL DanGr:DAG AddDan:DAG 1Macc:1MA 2Macc:2MA 3Macc:3MA 4Macc:4MA 1Esd:1ES 2Esd:2ES PrMan:MAN AddPs:PS2 Ps151:PS2 Odes:ODA PssSol:PSS EpLao:LAO 1En:ENO Jub:JUB";
        foreach (var id in BookData.ExtraIds) { Put(id, id); Put(BookData.NameOf(id, "de"), id); Put(BookData.NameOf(id, "en"), id); }
        foreach (var pair in extra.Split(' ')) { var p = pair.Split(':'); Put(p[0], p[1]); }
        // names as printed in German Bibles (running heads, titles)
        foreach (var (alias, id) in new[] { ("Matthäusevangelium", "MAT"), ("Markusevangelium", "MRK"), ("Lukasevangelium", "LUK"), ("Johannesevangelium", "JHN"), ("1. Chronik", "1CH"), ("2. Chronik", "2CH"), ("Hohelied", "SNG"), ("Das Hohelied", "SNG"), ("Das Hohelied Salomos", "SNG"), ("Klagelieder Jeremias", "LAM"), ("Die Klagelieder Jeremias", "LAM"), ("Die Klagelieder", "LAM"), ("Psalmen", "PSA"), ("Die Psalmen", "PSA"), ("Offenbarung des Johannes", "REV") }) Put(alias, id);
        return d;
    }

    /// <summary>"Gen", "1. Mose", "Joh", "John", "1John", "PSA" … → USFM id; null when unknown.</summary>
    public static string? BookFromName(string name) => BookLookup.GetValueOrDefault(Key(name));

    // ---- marks of running text (see ReadLines) ------------------------------------------------------------------------------------

    [GeneratedRegex(@"<sup>\s*(\d+(?:\s*[-–]\s*\d+)?)\s*</sup>|\^(\d+)\^|\*\*\s*(\d+)\s*\*\*|<b>\s*(\d+)\s*</b>")] private static partial Regex MdVerseMark();
    [GeneratedRegex(@"\[\^[^\]]*\]|\[([^\]]*)\]\([^)]*\)|(?<!<)</?(?:a|b|i|u|s|em|strong|span|div|p|br|hr|sup|sub|small|big|font|center|li|ul|ol|h[1-6]|q|cite|code|pre|mark|del|ins|table|thead|tbody|tr|td|th|img|blockquote|details|summary)(?:\s[^<>=]*=[^<>]*)?\s*/?>|(?<![\w`])`([^`]+)`(?![\w`])|~~+|(?<!\w)_+|_+(?!\w)")] private static partial Regex MdInline();
    [GeneratedRegex(@"^(?<b>.+?)\s+(?<c>\d+)$")] private static partial Regex MdBookChapter();
    [GeneratedRegex(@"^(?:Kapitel|Chapter|Capítulo|Chapitre|Глава|Kap\.?|Ch\.?)?\s*(?<c>\d+)\.?$", RegexOptions.IgnoreCase)] private static partial Regex MdChapter();
    [GeneratedRegex(@"^[\W-[\p{Cs}]]*(?<v>\d{1,3})(?:\s?[-–]\s?(?<e>\d{1,3}))?(?:[.:)\]]*\s+(?:[:.]\s+|(?<d>[-–—]+\s+))?(?<t>\S.*)|[.:)\]-]+(?<t>[^\d\s].*)|(?<t>[^\d\s,%.:\-–].*))$")] private static partial Regex MdVerseLine();
    [GeneratedRegex(@"^(?<c>\d{1,3})[:,](?<v>\d{1,3})\s+(?<t>\D.*)$")] private static partial Regex MdChapterVerseLine();
}
