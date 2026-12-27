using System.Globalization;
using System.Text.Json;
using Rx = System.Text.RegularExpressions.Regex;
using RxO = System.Text.RegularExpressions.RegexOptions;

namespace BibleStudy.Core;

/// <summary>
/// UI language. The German source text is the key: <c>L("Suchen")</c> returns the text in the chosen language, or the German original
/// when there is no translation (a test makes sure that never happens for the shipped languages). Languages are flat JSON files
/// (Lang\*.json, embedded; the same files in the data folder's "lang" folder add or override languages). The language is chosen at
/// start, so strings can be looked up whenever they are needed.
/// </summary>
public static class Loc
{
    public sealed record Language(string Code, string Name);

    static IReadOnlyDictionary<string, string> _map = new Dictionary<string, string>();

    public static string Code { get; private set; } = "de";

    /// <summary>Puts a quotation in the quote marks of the UI language (German „…“, otherwise “…”).</summary>
    public static string Quote(string s) => Code == "de" ? $"„{s}“" : $"“{s}”";

    /// <summary>Chapter and verse the way the UI language writes them: "3,16" in German and French, "3:16" otherwise.</summary>
    public static string Place(int chapter, int verse) => chapter + (Code is "de" or "fr" ? "," : ":") + verse;

    /// <summary>The default for new installations; the source text itself is German.</summary>
    public const string DefaultCode = "en";

    /// <summary>
    /// The language for a new installation: the system's UI language when BibleStudy ships it (so nobody has to look for theirs),
    /// otherwise English. Chosen once at the very first start and saved; the setup assistant shows it preselected.
    /// </summary>
    public static string FromSystem(CultureInfo? culture = null)
    {
        try
        {
            var code = (culture ?? CultureInfo.CurrentUICulture).TwoLetterISOLanguageName.ToLowerInvariant();
            return Languages.Any(l => l.Code == code) ? code : DefaultCode;
        }
        catch { return DefaultCode; }
    }

    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Texts asked for that had no translation (for tests and the leak scanner).</summary>
    public static HashSet<string> Missing { get; } = [];

    static IReadOnlyList<Language>? _languages;
    public static IReadOnlyList<Language> Languages => _languages ??= Discover();

    // Each language file is read once, and only when its texts are needed: a start needs the chosen language, not all of them (every file has
    // thousands of texts; reading them all took a good part of the start on a phone, and all of them then stayed in memory).
    static readonly Dictionary<string, IReadOnlyDictionary<string, string>> _texts = [];
    static readonly object _lock = new();

    /// <summary>Everything one language has, with the "@" entries: the shipped file, and over it the one in the data folder. Null when there is neither.</summary>
    static Dictionary<string, string>? Read(string code)
    {
        Dictionary<string, string>? all = null;
        using (var s = typeof(Loc).Assembly.GetManifestResourceStream("lang/" + code + ".json"))
            if (s is not null) all = JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? [];
        try
        {
            var own = Path.Combine(AppPaths.Root, "lang", code + ".json");
            if (File.Exists(own))
            {
                var d = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(own)) ?? [];
                all ??= [];
                foreach (var (k, v) in d) all[k] = v;
            }
        }
        catch { /* a broken user file must never stop the program */ }
        return all;
    }

    /// <summary>The own languages in the "lang" folder changed (one came from another device): the list of languages is read again when next asked for.</summary>
    public static void Rediscover()
    {
        lock (_lock) _texts.Clear();
        _languages = null;
    }

    static List<Language> Discover()
    {
        var names = new Dictionary<string, string>();
        foreach (var name in typeof(Loc).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("lang/") && n.EndsWith(".json")))
        {
            var code = Path.GetFileNameWithoutExtension(name);
            names[code] = ShippedNames.TryGetValue(code, out var known) ? known : Read(code)?.GetValueOrDefault("@name") ?? code;
        }
        try
        {
            var dir = Path.Combine(AppPaths.Root, "lang");
            if (Directory.Exists(dir))
                foreach (var f in Directory.EnumerateFiles(dir, "*.json"))
                    try
                    {
                        var code = Path.GetFileNameWithoutExtension(f);
                        var d = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f)) ?? [];
                        names[code] = d.TryGetValue("@name", out var own) ? own : names.GetValueOrDefault(code, code);
                    }
                    catch { /* a broken user file must never stop the program */ }
        }
        catch { /* nor a folder that cannot be read */ }
        return names.Select(p => new Language(p.Key, p.Value)).OrderBy(l => l.Code == DefaultCode ? 0 : l.Code == "de" ? 1 : 2).ThenBy(l => l.Name).ToList();
    }

    /// <summary>The "@name" of the shipped files, so that the list of languages needs none of them (a test compares them with the files).</summary>
    static readonly IReadOnlyDictionary<string, string> ShippedNames = new Dictionary<string, string>
    {
        ["de"] = "Deutsch", ["en"] = "English", ["es"] = "Español", ["fr"] = "Français", ["ru"] = "Русский",
    };

    /// <summary>All translations of one language (without the "@" entries); used by tests and the settings.</summary>
    public static IReadOnlyDictionary<string, string> Texts(string code)
    {
        lock (_lock)
        {
            if (_texts.TryGetValue(code, out var known)) return known;
            var d = Read(code) ?? [];
            foreach (var k in d.Keys.Where(k => k.StartsWith('@')).ToList()) d.Remove(k);
            return _texts[code] = d;
        }
    }

    public static void Use(string? code)
    {
        code = string.IsNullOrWhiteSpace(code) ? DefaultCode : code;
        if (Languages.All(l => l.Code != code)) code = DefaultCode;
        Code = code;
        _map = code == "de" ? new Dictionary<string, string>() : Texts(code);
        try { Culture = CultureInfo.GetCultureInfo(code switch { "en" => "en-US", "de" => "de-DE", "es" => "es-ES", "fr" => "fr-FR", _ => code }); }
        catch (CultureNotFoundException) { Culture = CultureInfo.InvariantCulture; }
    }

    public static string L(string de)
    {
        if (Code == "de" || de.Length == 0) return Adapt(de);
        if (_map.TryGetValue(de, out var t) && t.Length > 0) return Adapt(t);
        lock (Missing) Missing.Add(de);
        return Adapt(de);
    }

    static readonly bool Mobile = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || Environment.GetEnvironmentVariable("BIBLESTUDY_PHONE") == "1";   // (the variable: the phone layout tried on a PC)
    static readonly bool Mac = OperatingSystem.IsMacOS();
    static readonly Dictionary<string, string> Adapted = [];

    /// <summary>True where the texts are adapted to the device (a phone, a Mac): then German texts go through <see cref="L(string)"/> too.</summary>
    public static bool Adapts => Mobile || Mac;

    /// <summary>
    /// The texts are written for a PC. On a Mac the keys are the ones of a Mac (⌘ instead of Ctrl, ⌥ for Alt, ⇧ for Shift); on a phone, which has no
    /// keyboard, a hint in brackets about a key is left out and "right click" becomes "long press".
    /// </summary>
    static string Adapt(string s)
    {
        if (!Mobile && !Mac) return s;
        lock (Adapted)
        {
            if (Adapted.TryGetValue(s, out var done)) return done;
            var r = s;
            if (Mobile) r = ForPhone(r);
            else
            {
                r = r.Replace("Strg+Umschalt+", "⌘⇧").Replace("Ctrl+Shift+", "⌘⇧").Replace("Strg+Alt+", "⌘⌥").Replace("Ctrl+Alt+", "⌘⌥")
                     .Replace("Strg+", "⌘").Replace("Ctrl+", "⌘").Replace("Strg-", "⌘-").Replace("Alt+", "⌥").Replace("Umschalt+", "⇧").Replace("Shift+", "⇧");
            }
            return Adapted[s] = r;
        }
    }

    // ---- a phone has no keyboard -------------------------------------------------------------------------------------------------------

    const string Mods = @"(?:Strg|Ctrl|Cmd|Alt|Umschalt|Shift|Mayús|Maj|Win)";
    const string Keys = @"(?:Enter|Intro|Entrée|Esc|Échap|Entf|Supr|Suppr|Del(?=\s(?:deletes|removes|clears))|Umschalt|Shift|Leertaste|[Ss]pace bar|[Tt]ab key|Tab-Taste|[Tt]ecla Tab|[Tt]ouche Tab|[Кк]лавиш\w* Tab|Mit Tab|Tab(?=\s(?:switches|always|cambia|passe|переключает|wechselt))|F[0-9]{1,2}|Pfeiltasten|Pfeiltaste|[Aa]rrow keys|flechas|flèches|стрелки|Стрелки)";
    // a key combination ("Strg+K", "Ctrl+Shift+F", "Umschalt+↑/↓") or a key alone ("Esc", "Enter"; the English verb "Enter a name" is no key)
    static readonly Rx Combo = new($@"(?<![\p{{L}}])(?:{Mods}\s?\+\s?)+[^\s,.;:)]+", RxO.Compiled);
    static readonly Rx KeyWord = new($@"(?<![\p{{L}}\p{{N}}+-])(?:{Keys})(?![\p{{L}}\p{{N}}])(?!\s(?:a|an|the|your|it|above|once|API|first|title|word|topic|person|number|search|the room)\b)", RxO.Compiled);
    static readonly Rx Bracket = new(@"\s*\(([^()]{1,90})\)", RxO.Compiled);
    static readonly Rx PlusEnter = new($@"(?<!{Mods})\s*\+\s*(?:Enter|Intro|Entrée)(?![\p{{L}}])", RxO.Compiled);
    static readonly Rx OrKey = new($@"\s\(?(?:oder|or|o|ou|или)\s(?:press\s|drücke\s)?(?:{Mods}\s?\+\s?)+[^\s,.;)]+\)?(?=[;,.)]|\s|$)", RxO.Compiled);
    // "… und Enter", "and press Enter", "or the arrow keys": the key goes, the rest of the sentence stays
    static readonly Rx AndKey = new($@"\s(?:and|und|y|et|и|or|oder|o|ou|или)\s(?:press\s|drücke\s|pulsa\s|appuyez sur\s|нажмите\s|the\s|die\s|las\s|les\s)?(?:{Keys})(?![\p{{L}}\p{{N}}])(?=[\s.,;:)]|$)(?!\s(?:\p{{Ll}}))", RxO.Compiled);
    static readonly Rx Conjunction = new(@"^\s*(?:and|und|y|et|и|but|aber|pero|mais|но)\s+", RxO.Compiled);
    static readonly Rx Click = new(@"(?<![\p{L}-])(?:Klick|Klicken|klicken|Click|click|Clicking|clicking)(?![\p{L}-])", RxO.Compiled);
    static readonly Rx Sentence = new(@"((?<=[.!?;])\s+|\s·\s|\n)", RxO.Compiled);

    static readonly string[] KeyPhrases = ["Mausrad", "mouse wheel", "wheel: zoom", "rueda del ratón", "molette", "колесо мыши", "колёсико", "With the keyboard", "Mit der Tastatur", "Con el teclado", "Au clavier", "С клавиатуры", "С помощью клавиатуры"];
    static bool HasKey(string s) => Combo.IsMatch(s) || KeyWord.IsMatch(s) || KeyPhrases.Any(s.Contains);

    /// <summary>
    /// A text written for a PC, as a phone shows it: a phone has no keyboard, so hints about keys go ("Gehe zu … (Strg+K)" → "Gehe zu …",
    /// "„Joh“ + Enter" → "„Joh“", a sentence or part of a sentence that is only about keys is left out), "right click" becomes "long press"
    /// and clicking becomes tapping.
    /// </summary>
    public static string ForPhone(string s)
    {
        if (s.Length == 0) return s;
        var r = Bracket.Replace(s, m => HasKey(m.Groups[1].Value) ? "" : m.Value);   // "(Strg+K)", "(Enter)", "(Esc bricht ab, Entf löscht)"
        r = PlusEnter.Replace(r, "");    // "Nummer tippen (1–{0}) + Enter"
        r = OrKey.Replace(r, "");        // "… oben oder Strg+D; …"
        r = AndKey.Replace(r, "");       // "Oder tippe „Joh“ und Enter."
        if (HasKey(r))
        {
            // what is left: whole sentences (and parts of them between commas) that speak of keys
            var parts = Sentence.Split(r);   // sentences at even places, what stood between them at odd places
            var sb = new System.Text.StringBuilder();
            var dropped = false;
            for (var i = 0; i < parts.Length; i += 2)
            {
                var sentence = parts[i];
                if (HasKey(sentence))
                {
                    var end = sentence.Length > 0 && ".!?;".Contains(sentence[^1]) ? sentence[^1].ToString() : "";
                    var clauses = sentence[..^end.Length].Split(", ");
                    var kept = clauses.Where(c => !HasKey(c)).ToList();
                    sentence = kept.Count == 0 ? "" : string.Join(", ", kept).TrimEnd() + end;
                    if (kept.Count > 0 && HasKey(clauses[0]))
                    {
                        // the start of the sentence went: "Strg+B blendet sie ein und aus, ziehe am Rand …" → "Ziehe am Rand …"
                        sentence = Capital(Conjunction.Replace(sentence, ""));
                    }
                }
                if (sentence.Trim().Length == 0)
                {
                    dropped = true;
                    if (sb.Length > 0 && sb[^1] == ';') sb[^1] = '.';   // "… erscheinen die Treffer; Pfeiltasten und Enter wählen. Alles …"
                    continue;
                }
                if (sb.Length > 0)
                {
                    sb.Append(parts[i - 1]);
                    // after a sentence that went, the next one may start with a small letter: "…; arrastra su borde" → "… Arrastra su borde"
                    if (dropped && sb.ToString().TrimEnd().EndsWith('.')) sentence = Capital(sentence);
                }
                dropped = false;
                sb.Append(sentence);
            }
            r = sb.ToString();   // nothing but keys ("Strg+Enter speichert"): nothing is left
            if (r.Length > 0 && sb[^1] == ';') r = r[..^1] + ".";
        }
        // a phone is tapped, not clicked
        r = r.Replace("Rechtsklick", "langes Drücken").Replace("rechts klicken", "lange drücken").Replace("Doppelklick", "Doppeltippen").Replace("doppelklicken", "doppeltippen")
             .Replace("Ein Klick", "Ein Tippen").Replace("ein Klick", "ein Tippen").Replace("Klicke ", "Tippe ").Replace("klicke ", "tippe ").Replace("klickst", "tippst")
             .Replace("anklickbar", "antippbar").Replace("anklicken", "antippen").Replace("angeklickt", "angetippt");
        r = r.Replace("right-click", "long press").Replace("Right-click", "Long press").Replace("right click", "long press").Replace("Right click", "Long press");
        // the same in Spanish, French and Russian: the right click is a long press
        r = r.Replace("haz clic derecho", "haz un toque largo").Replace("Haz clic derecho", "Haz un toque largo").Replace("clic derecho", "toque largo").Replace("Clic derecho", "Toque largo")
             .Replace("clic droit", "appui long").Replace("Clic droit", "Appui long")
             .Replace("Щелчок правой кнопкой", "Долгое нажатие").Replace("щелчок правой кнопкой", "долгое нажатие").Replace("щелчком правой кнопкой", "долгим нажатием")
             .Replace("Щёлкните правой кнопкой", "Сделайте долгое нажатие").Replace("щёлкните правой кнопкой", "сделайте долгое нажатие");
        r = Click.Replace(r, m => m.Value switch { "Klick" or "Klicken" => "Tippen", "klicken" => "tippen", "Click" => "Tap", "click" => "tap", "Clicking" => "Tapping", "clicking" => "tapping", _ => m.Value });
        r = r.Replace("Double-click", "Double-tap").Replace("double-click", "double-tap");
        r = SentenceStart.Replace(r, m => m.Groups[1].Value + "Langes");   // "Rechtsklick: …" at the start of a sentence
        // the spaces around the text stay: "Notiz zu " + place
        r = r.Trim();
        return r.Length == 0 ? r : s[..(s.Length - s.TrimStart().Length)] + r + s[s.TrimEnd().Length..];
    }

    static readonly Rx SentenceStart = new(@"(^|[.!?]\s+)langes(?= Drücken)", RxO.Compiled);

    static string Capital(string s) => s.Length > 0 ? char.ToUpper(s[0], Culture) + s[1..] : s;

    /// <summary>Marks a text that is translated later (at the place where it is shown): returns it unchanged, but the text is registered as a translation key.</summary>
    public static string K(string de) => de;

    /// <summary>Translated text with {0}, {1} … filled in (numbers and dates follow the language).</summary>
    public static string L(string de, params object?[] args)
    {
        var text = string.Format(Culture, L(de), args);
        if (Code is "es" or "fr" or "ru") return LocCounts.Adjust(Code, text);
        if (!text.Contains('1')) return text;
        return Code switch
        {
            "en" => EnglishOne.Replace(text, m => m.Groups[1].Value + Singular(m.Groups[2].Value)),
            "de" => GermanOne.Replace(text, m => m.Groups[1].Value + GermanSingular[m.Groups[2].Value]),
            _ => text,
        };
    }

    /// <summary>
    /// English counts with one thing: the German texts have one form for both (Ordner, Verse …) or were written for many, so English said
    /// "1 notes", "1 folders", "1 days". A 1 that stands alone (not 11, 2.1 or 1.5) before a plural takes the singular.
    /// </summary>
    static readonly Rx EnglishOne = new(@"(?<![\d.,:\-–])(1 )(verses|notes|folders|days|bookmarks|highlights|documents|items|hits|times|words|prayers|passages|occurrences|footnotes|chapters|books|entries|marks|files|minutes|hours|weeks|months|years|translations|devices|results|cards|questions|answers|people|members|places|references|steps|verbs|phones|backups|characters|vaults|seconds|votes|levels|parts|lines|reports|sentences|messages)\b(?![.,]\d)", RxO.Compiled);

    /// <summary>The same in German ("1 Verse fällig", "vor 1 Tagen"): the texts were written for many.</summary>
    static readonly Dictionary<string, string> GermanSingular = new()
    {
        ["Verse"] = "Vers", ["Versen"] = "Vers", ["Notizen"] = "Notiz", ["Tage"] = "Tag", ["Tagen"] = "Tag", ["Markierungen"] = "Markierung",
        ["Dokumente"] = "Dokument", ["Einträge"] = "Eintrag", ["Stellen"] = "Stelle", ["Fundstellen"] = "Fundstelle", ["Wörter"] = "Wort",
        ["Gebete"] = "Gebet", ["Fußnoten"] = "Fußnote", ["Lesezeichen"] = "Lesezeichen", ["Minuten"] = "Minute", ["Stunden"] = "Stunde",
        ["Wochen"] = "Woche", ["Monate"] = "Monat", ["Monaten"] = "Monat", ["Jahre"] = "Jahr", ["Jahren"] = "Jahr", ["Übersetzungen"] = "Übersetzung",
        ["Karten"] = "Karte", ["Fragen"] = "Frage", ["Dateien"] = "Datei", ["Bücher"] = "Buch", ["Geräte"] = "Gerät",
        ["Orte"] = "Ort", ["Schritte"] = "Schritt", ["Schritten"] = "Schritt", ["Personen"] = "Person", ["Antworten"] = "Antwort", ["Querverweise"] = "Querverweis",
        ["Sekunden"] = "Sekunde", ["Sicherungen"] = "Sicherung", ["Stimmen"] = "Stimme", ["Sätze"] = "Satz", ["Zeilen"] = "Zeile", ["Handys"] = "Handy",
    };

    static readonly Rx GermanOne = new(@"(?<![\d.,:\-–])(1 )(" + string.Join("|", GermanSingular.Keys.OrderByDescending(k => k.Length)) + @")\b(?![.,]\d)", RxO.Compiled);

    static string Singular(string plural) => plural switch
    {
        "entries" => "entry",
        "people" => "person",
        "verses" => "verse",
        _ => plural[..^1],
    };
}
