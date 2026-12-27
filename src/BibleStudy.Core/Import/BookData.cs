namespace BibleStudy.Core.Import;

/// <summary>The 66 books in canonical order with USFM ids and German names; used by importers.</summary>
public static class BookData
{
    public static readonly string[] UsfmIds =
        ("GEN EXO LEV NUM DEU JOS JDG RUT 1SA 2SA 1KI 2KI 1CH 2CH EZR NEH EST JOB PSA PRO ECC SNG ISA JER LAM EZK DAN HOS JOL AMO OBA JON MIC NAM HAB ZEP HAG ZEC MAL " +
         "MAT MRK LUK JHN ACT ROM 1CO 2CO GAL EPH PHP COL 1TH 2TH 1TI 2TI TIT PHM HEB JAS 1PE 2PE 1JN 2JN 3JN JUD REV").Split(' ');

    /// <summary>The late books of the Old Testament (Septuagint, Vulgate, Orthodox and many Catholic Bibles), which not every Bible has, by their USFM ids.</summary>
    public static readonly string[] ExtraIds = "TOB JDT ESG WIS SIR BAR LJE S3Y SUS BEL DAG 1MA 2MA 3MA 4MA 1ES 2ES MAN PS2 ODA PSS EZA JUB ENO LAO".Split(' ');

    static readonly string[] ExtraGerman =
        ["Tobit", "Judit", "Ester (griechisch)", "Weisheit", "Jesus Sirach", "Baruch", "Brief des Jeremia", "Gebet Asarjas und Lobgesang der drei Männer", "Susanna", "Bel und der Drache", "Daniel (griechisch)",
         "1. Makkabäer", "2. Makkabäer", "3. Makkabäer", "4. Makkabäer", "3. Esra", "4. Esra", "Gebet Manasses", "Psalm 151", "Oden", "Psalmen Salomos", "Apokalypse Esras", "Jubiläen", "Henoch", "Laodizener"];

    static readonly string[] ExtraEnglish =
        ["Tobit", "Judith", "Esther (Greek)", "Wisdom", "Sirach", "Baruch", "Letter of Jeremiah", "Prayer of Azariah and Song of the Three", "Susanna", "Bel and the Dragon", "Daniel (Greek)",
         "1 Maccabees", "2 Maccabees", "3 Maccabees", "4 Maccabees", "1 Esdras", "2 Esdras", "Prayer of Manasseh", "Psalm 151", "Odes", "Psalms of Solomon", "Apocalypse of Ezra", "Jubilees", "Enoch", "Laodiceans"];

    static readonly string[] ExtraShort =
        ["Tob", "Jdt|Judith", "ZusEst|AddEst", "Weish|Wis|Buch der Weisheit|Weisheit Salomos", "Sir|Ecclesiasticus|Sirach", "Bar", "EpJer|Brief Jeremias", "", "Sus", "Bel", "", "1Makk|1Mak|1Macc", "2Makk|2Mak|2Macc", "3Makk|3Mak|3Macc", "4Makk|4Mak|4Macc",
         "3Esr|1Esdr", "4Esr|2Esdr", "OrMan|PrMan", "", "", "PsSal", "", "Jub", "Hen", ""];

    /// <summary>The usual names and short forms of one of the late books, German and English.</summary>
    public static IEnumerable<string> ExtraNames(string id) =>
        Array.IndexOf(ExtraIds, id) is var i and >= 0 ? new[] { ExtraGerman[i], ExtraEnglish[i] }.Concat(ExtraShort[i].Split('|', StringSplitOptions.RemoveEmptyEntries)) : [];

    /// <summary>True for the 66 books and the late books: every other id is no book of a Bible.</summary>
    public static bool IsBook(string? id) => id is not null && (Array.IndexOf(UsfmIds, id) >= 0 || Array.IndexOf(ExtraIds, id) >= 0);

    /// <summary>True for a book of the Old Testament, the late ones included.</summary>
    public static bool IsOld(string id) => Array.IndexOf(UsfmIds, id) is var i && (i >= 0 ? i < 39 : id is not ("LAO"));

    /// <summary>The place of a book for sorting: the late books stand between Malachi and Matthew, an unknown one at the end.</summary>
    public static int Position(string id)
    {
        var i = Array.IndexOf(UsfmIds, id);
        if (i >= 0) return i < 39 ? i : i + ExtraIds.Length;
        i = Array.IndexOf(ExtraIds, id);
        return i >= 0 ? 39 + i : 1000;
    }

    public static readonly string[] GermanNames =
    [
        "1. Mose", "2. Mose", "3. Mose", "4. Mose", "5. Mose", "Josua", "Richter", "Rut", "1. Samuel", "2. Samuel", "1. Könige", "2. Könige", "1. Chronika", "2. Chronika",
        "Esra", "Nehemia", "Esther", "Hiob", "Psalm", "Sprüche", "Prediger", "Hoheslied", "Jesaja", "Jeremia", "Klagelieder", "Hesekiel", "Daniel", "Hosea", "Joel", "Amos",
        "Obadja", "Jona", "Micha", "Nahum", "Habakuk", "Zephanja", "Haggai", "Sacharja", "Maleachi", "Matthäus", "Markus", "Lukas", "Johannes", "Apostelgeschichte", "Römer",
        "1. Korinther", "2. Korinther", "Galater", "Epheser", "Philipper", "Kolosser", "1. Thessalonicher", "2. Thessalonicher", "1. Timotheus", "2. Timotheus", "Titus",
        "Philemon", "Hebräer", "Jakobus", "1. Petrus", "2. Petrus", "1. Johannes", "2. Johannes", "3. Johannes", "Judas", "Offenbarung",
    ];

    public static readonly string[] EnglishNames =
    [
        "Genesis", "Exodus", "Leviticus", "Numbers", "Deuteronomy", "Joshua", "Judges", "Ruth", "1 Samuel", "2 Samuel", "1 Kings", "2 Kings", "1 Chronicles", "2 Chronicles",
        "Ezra", "Nehemiah", "Esther", "Job", "Psalms", "Proverbs", "Ecclesiastes", "Song of Solomon", "Isaiah", "Jeremiah", "Lamentations", "Ezekiel", "Daniel", "Hosea", "Joel", "Amos",
        "Obadiah", "Jonah", "Micah", "Nahum", "Habakkuk", "Zephaniah", "Haggai", "Zechariah", "Malachi", "Matthew", "Mark", "Luke", "John", "Acts", "Romans",
        "1 Corinthians", "2 Corinthians", "Galatians", "Ephesians", "Philippians", "Colossians", "1 Thessalonians", "2 Thessalonians", "1 Timothy", "2 Timothy", "Titus",
        "Philemon", "Hebrews", "James", "1 Peter", "2 Peter", "1 John", "2 John", "3 John", "Jude", "Revelation",
    ];

    /// <summary>German abbreviations as used by many German Bible sites ("1. Mo", "Röm", "Off").</summary>
    public static readonly string[] GermanAbbreviations =
    [
        "1. Mo", "2. Mo", "3. Mo", "4. Mo", "5. Mo", "Jos", "Ri", "Rt", "1. Sam", "2. Sam", "1. Kön", "2. Kön", "1. Chr", "2. Chr", "Esra", "Neh", "Est", "Hiob", "Ps", "Spr", "Pred", "Hld",
        "Jes", "Jer", "Klgl", "Hes", "Dan", "Hos", "Joel", "Amos", "Obad", "Jona", "Mich", "Nah", "Hab", "Zeph", "Hag", "Sach", "Mal", "Mt", "Mk", "Lk", "Joh", "Apg", "Röm",
        "1. Kor", "2. Kor", "Gal", "Eph", "Phil", "Kol", "1. Thes", "2. Thes", "1. Tim", "2. Tim", "Tit", "Phlm", "Heb", "Jak", "1. Pet", "2. Pet", "1. Joh", "2. Joh", "3. Joh", "Jud", "Off",
    ];

    /// <summary>Short English names for chart labels and tiles (same order as <see cref="UsfmIds"/>).</summary>
    public static readonly string[] EnglishAbbreviations =
    [
        "Gen", "Exod", "Lev", "Num", "Deut", "Josh", "Judg", "Ruth", "1 Sam", "2 Sam", "1 Kgs", "2 Kgs", "1 Chr", "2 Chr", "Ezra", "Neh", "Esth", "Job", "Ps", "Prov", "Eccl", "Song",
        "Isa", "Jer", "Lam", "Ezek", "Dan", "Hos", "Joel", "Amos", "Obad", "Jonah", "Mic", "Nah", "Hab", "Zeph", "Hag", "Zech", "Mal", "Matt", "Mark", "Luke", "John", "Acts", "Rom",
        "1 Cor", "2 Cor", "Gal", "Eph", "Phil", "Col", "1 Thess", "2 Thess", "1 Tim", "2 Tim", "Titus", "Phlm", "Heb", "Jas", "1 Pet", "2 Pet", "1 John", "2 John", "3 John", "Jude", "Rev",
    ];

    // The names people type in the program's other languages, for reading places only (the same order; "|" between several names of one book).
    // Short forms that mean something else in a text ("Is", "pH 7,4", "Ag") are in TypedNames: they would turn into links there.
    public const string SpanishNames =
        "Génesis|Gn,Éxodo|Éx,Levítico|Lv,Números|Núm|Nm,Deuteronomio|Dt,Josué,Jueces|Jue,Rut,1 Samuel,2 Samuel,1 Reyes|1 Re|1 Rey,2 Reyes|2 Re|2 Rey,1 Crónicas|1 Cr|1 Cró,2 Crónicas|2 Cr|2 Cró," +
        "Esdras|Esd,Nehemías,Ester,Job,Salmos|Salmo|Sal,Proverbios,Eclesiastés|Ecl,Cantares|Cantar de los Cantares|Cantar|Cnt,Isaías,Jeremías,Lamentaciones,Ezequiel,Daniel|Dn,Oseas,Joel|Jl,Amós,Abdías|Abd," +
        "Jonás,Miqueas|Miq,Nahúm,Habacuc,Sofonías|Sof,Hageo|Ageo,Zacarías|Zac,Malaquías,Mateo|San Mateo,Marcos|San Marcos|Mc,Lucas|San Lucas|Lc,Juan|San Juan,Hechos|Hch|Hech,Romanos,1 Corintios,2 Corintios," +
        "Gálatas|Gál,Efesios|Ef,Filipenses|Flp|Fil,Colosenses,1 Tesalonicenses|1 Tes|1 Ts,2 Tesalonicenses|2 Tes|2 Ts,1 Timoteo|1 Tm,2 Timoteo|2 Tm,Tito,Filemón|Flm,Hebreos,Santiago|Stg|Sant,1 Pedro|1 Pe,2 Pedro|2 Pe," +
        "1 Juan,2 Juan,3 Juan,Judas|San Judas,Apocalipsis|Apoc";

    public const string FrenchNames =
        "Genèse|Gn,Exode,Lévitique|Lv,Nombres,Deutéronome|Dt,Josué,Juges,Ruth,1 Samuel,2 Samuel,1 Rois,2 Rois,1 Chroniques,2 Chroniques,Esdras|Esd,Néhémie,Esther,Job,Psaumes|Psaume," +
        "Proverbes,Ecclésiaste|Qohélet|Ecc,Cantique|Cantique des cantiques,Ésaïe|Isaïe,Jérémie,Lamentations,Ézéchiel,Daniel,Osée,Joël,Amos,Abdias,Jonas,Michée,Nahum,Habacuc|Habaquq|Habakuk,Sophonie,Aggée," +
        "Zacharie,Malachie,Matthieu,Marc,Luc,Jean,Actes,Romains,1 Corinthiens|1 Co,2 Corinthiens|2 Co,Galates,Éphésiens,Philippiens,Colossiens,1 Thessaloniciens,2 Thessaloniciens,1 Timothée|1 Tm," +
        "2 Timothée|2 Tm,Tite,Philémon,Hébreux,Jacques,1 Pierre,2 Pierre,1 Jean,2 Jean,3 Jean,Jude,Apocalypse";

    // (Synodal order of the books of Kings: 1–2 Царств are Samuel)
    public const string RussianNames =
        "Бытие|Быт,Исход|Исх,Левит|Лев,Числа|Чис,Второзаконие|Втор,Иисус Навин|Навин|Нав,Судьи|Судей|Суд,Руфь|Руф,1 Царств|1 Цар|1 Самуила|1 Сам,2 Царств|2 Цар|2 Самуила|2 Сам,3 Царств|3 Цар,4 Царств|4 Цар,1 Паралипоменон|1 Пар," +
        "2 Паралипоменон|2 Пар,Ездра|Ездры|Езд|Ездр,Неемия|Неемии|Неем,Есфирь|Есф,Иов|Иова,Псалом|Псалтирь|Псалтырь|Псалмы|Пс,Притчи|Притчи Соломона|Прит|Притч,Екклесиаст|Екклесиаста|Еккл|Екк,Песня Песней|Песнь Песней|Песни Песней|Песн," +
        "Исаия|Исаии|Ис,Иеремия|Иеремии|Иер,Плач|Плач Иеремии,Иезекииль|Иезекииля|Иез,Даниил|Даниила|Дан,Осия|Осии,Иоиль|Иоиля|Иоил,Амос|Амоса,Авдий|Авдия|Авд,Иона|Ионы|Ион,Михей|Михея|Мих,Наум|Наума,Аввакум|Аввакума|Авв," +
        "Софония|Софонии|Соф,Аггей|Аггея|Агг,Захария|Захарии|Зах,Малахия|Малахии|Мал,Матфей|Матфея|Мф|Матф,Марк|Марка|Мк|Мар,Лука|Луки|Лк|Лук,Иоанн|Ин|Иоан,Деяния|Деян,Римлянам|Рим,1 Коринфянам|1 Кор,2 Коринфянам|2 Кор," +
        "Галатам|Гал,Ефесянам|Эфесянам|Еф,Филиппийцам|Флп|Фил,Колоссянам|Кол,1 Фессалоникийцам|1 Фес,2 Фессалоникийцам|2 Фес,1 Тимофею|1 Тим,2 Тимофею|2 Тим,Титу|Тит,Филимону|Флм,Евреям|Евр,Иаков|Иакова|Иак,1 Петра|1 Пет," +
        "2 Петра|2 Пет,1 Иоанна|1 Ин|1 Иоан,2 Иоанна|2 Ин|2 Иоан,3 Иоанна|3 Ин|3 Иоан,Иуда|Иуды|Иуд,Откровение|Откр";

    /// <summary>Short forms that count only where a place is typed (the search, a field for a passage), never in a running text.</summary>
    public const string TypedNames =
        "Is:ISA Es:ISA Os:HOS Ph:PHP Ag:HAG Ct:SNG Pr:PRO Ac:ACT Ne:NEH Ep:EPH He:HEB Ml:MAL Mr:MRK Rm:ROM Jr:JER Ga:GAL Za:ZEC Nb:NUM Ap:REV Jg:JDG Jb:JOB Jc:JAS " +
        "1S:1SA 2S:2SA 1R:1KI 2R:2KI 1P:1PE 2P:2PE Иоанна:JHN";

    /// <summary>The books of one chapter: "Jude 5" is its verse 5.</summary>
    public static bool HasOneChapter(string usfm) => usfm is "OBA" or "PHM" or "2JN" or "3JN" or "JUD";

    /// <summary>Short book name for the UI language: German abbreviations in German, English ones otherwise; null for an unknown id.</summary>
    public static string? ShortName(string usfm, string uiLanguageCode)
    {
        var i = Array.IndexOf(UsfmIds, usfm);
        if (i < 0) return null;
        return uiLanguageCode.StartsWith("de", StringComparison.OrdinalIgnoreCase) ? GermanAbbreviations[i] : EnglishAbbreviations[i];
    }

    public static string NameOf(string usfm, string languageCode)
    {
        var i = Array.IndexOf(UsfmIds, usfm);
        if (i < 0 && Array.IndexOf(ExtraIds, usfm) is var x and >= 0) return languageCode.StartsWith("de", StringComparison.OrdinalIgnoreCase) ? ExtraGerman[x] : ExtraEnglish[x];
        if (i < 0) return usfm;
        return languageCode.StartsWith("de", StringComparison.OrdinalIgnoreCase) ? GermanNames[i] : EnglishNames[i];
    }
}
