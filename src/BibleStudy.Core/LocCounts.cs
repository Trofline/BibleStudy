using System.Globalization;
using Rx = System.Text.RegularExpressions.Regex;
using RxO = System.Text.RegularExpressions.RegexOptions;

namespace BibleStudy.Core;

/// <summary>
/// Counts in Spanish, French and Russian ("1 versets", "1 capítulos", "3 стихов"): the texts are written for many, so a number needs the noun put
/// into the right form. (English and German have their own rules in <see cref="Loc"/>.)
/// </summary>
static class LocCounts
{
    // not part of 2.1, 1.5, 3:16, 3,16 or a range
    const string Before = @"(?<![\d.,:/\-–])";

    static readonly Dictionary<string, string> Spanish = Plain("versículos notas días palabras capítulos resaltados subrayados documentos entradas archivos resultados elementos pasos marcas "
        + "rutas pasajes carpetas personas libros años minutos horas semanas referencias preguntas respuestas tarjetas dispositivos verbos textos niveles:nivel lugares:lugar "
        + "apariciones:aparición veces:vez meses:mes traducciones:traducción marcadores:marcador oraciones:oración conexiones:conexión caracteres:carácter segundos vaults copias");

    static readonly Dictionary<string, string> French = Plain("versets notes dossiers jours signets surlignages documents éléments résultats mots prières passages occurrences chapitres livres entrées "
        + "fichiers minutes heures semaines années ans traductions appareils cartes questions réponses personnes étapes références renvois:renvoi verbes textes niveaux:niveau "
        + "lieux:lieu caractères secondes vaults sauvegardes lignes téléphones");

    static Dictionary<string, string> Plain(string words) =>
        words.Split(' ').Select(w => w.Split(':')).ToDictionary(p => p[0], p => p.Length > 1 ? p[1] : p[0][..^1]);

    static Rx One(Dictionary<string, string> nouns, string adjective) =>
        new(Before + "1 (" + string.Join("|", nouns.Keys.OrderByDescending(k => k.Length)) + @")\b(?: (\p{L}+(?:" + adjective + @"))\b)?(?![.,]\d)", RxO.Compiled);

    // the participle that follows goes along: "1 chapitres lus" → "1 chapitre lu", "1 notas guardadas" → "1 nota guardada"
    static readonly Rx SpanishOne = One(Spanish, "ados|adas|idos|idas|ídos|ídas"), FrenchOne = One(French, "és|ées|lus|lues");

    /// <summary>Genitive plural (as the texts have it) → with 1, with 2 to 4.</summary>
    static readonly Dictionary<string, (string One, string Few)> Russian = new()
    {
        ["стихов"] = ("стих", "стиха"), ["глав"] = ("глава", "главы"), ["заметок"] = ("заметка", "заметки"), ["дней"] = ("день", "дня"), ["слов"] = ("слово", "слова"),
        ["пометок"] = ("пометка", "пометки"), ["выделений"] = ("выделение", "выделения"), ["документов"] = ("документ", "документа"), ["файлов"] = ("файл", "файла"),
        ["закладок"] = ("закладка", "закладки"), ["мест"] = ("место", "места"), ["совпадений"] = ("совпадение", "совпадения"), ["книг"] = ("книга", "книги"), ["раз"] = ("раз", "раза"),
        ["минут"] = ("минута", "минуты"), ["лет"] = ("год", "года"), ["сносок"] = ("сноска", "сноски"), ["молитв"] = ("молитва", "молитвы"), ["ответов"] = ("ответ", "ответа"),
        ["шагов"] = ("шаг", "шага"), ["записей"] = ("запись", "записи"), ["вхождений"] = ("вхождение", "вхождения"), ["глаголов"] = ("глагол", "глагола"),
        ["хранилищ"] = ("хранилище", "хранилища"), ["текстов"] = ("текст", "текста"), ["строк"] = ("строка", "строки"), ["случаев"] = ("случай", "случая"),
        ["столбцов"] = ("столбец", "столбца"), ["знаков"] = ("знак", "знака"), ["вопросов"] = ("вопрос", "вопроса"), ["переводов"] = ("перевод", "перевода"),
        ["папок"] = ("папка", "папки"), ["ссылок"] = ("ссылка", "ссылки"), ["устройств"] = ("устройство", "устройства"),
    };

    static readonly Rx RussianCount = new(@"(?<case>\b(?:из|у|до|для|от|около|более|больше|менее|меньше|течение|дальше)\s)?" + Before + @"(?<n>\d{1,3}(?:[\s\u00a0\u202f]\d{3})+|\d+) (?<w>"
        + string.Join("|", Russian.Keys.OrderByDescending(k => k.Length)) + @")\b(?![.,]\d)", RxO.Compiled | RxO.IgnoreCase);
    static readonly Rx RussianSends = new(@"\bотправ\p{L}+\s$", RxO.Compiled);

    public static string Adjust(string code, string text) => code switch
    {
        "es" => SpanishOne.Replace(text, m => Single(m, Spanish)),
        "fr" => FrenchOne.Replace(text, m => Single(m, French)),
        "ru" => RussianCount.Replace(text, m => m.Groups["case"].Value + m.Groups["n"].Value + " " + RussianForm(text, m)),
        _ => text,
    };

    static string Single(System.Text.RegularExpressions.Match m, Dictionary<string, string> nouns) =>
        "1 " + nouns[m.Groups[1].Value] + (m.Groups[2].Success ? " " + m.Groups[2].Value[..^1] : "");

    static string RussianForm(string text, System.Text.RegularExpressions.Match m)
    {
        var many = m.Groups["w"].Value;
        if (!Russian.TryGetValue(many, out var form)) return many;
        var n = int.Parse(m.Groups["n"].Value[^Math.Min(2, m.Groups["n"].Length)..].Trim(), CultureInfo.InvariantCulture);
        if (n is >= 11 and <= 14) return many;
        var genitive = m.Groups["case"].Success;   // "из 3 глав", "из 1 главы"
        return (n % 10) switch
        {
            1 when genitive => form.Few,
            // "отправляет 1 заметку": the accusative of the feminine nouns
            1 when form.One.EndsWith('а') && RussianSends.IsMatch(text[..m.Index]) => form.One[..^1] + "у",
            1 => form.One,
            2 or 3 or 4 when !genitive => form.Few,
            _ => many,
        };
    }
}
