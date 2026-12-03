using System.Globalization;
using System.Text.Json;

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

    static Dictionary<string, string> _map = [];

    public static string Code { get; private set; } = "de";

    /// <summary>Puts a quotation in the quote marks of the UI language (German „…“, otherwise “…”).</summary>
    public static string Quote(string s) => Code == "de" ? $"„{s}“" : $"“{s}”";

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

    static Dictionary<string, Dictionary<string, string>> LoadAll()
    {
        var all = new Dictionary<string, Dictionary<string, string>>();
        void Read(string code, string json)
        {
            var d = JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
            if (!all.TryGetValue(code, out var existing)) all[code] = existing = [];
            foreach (var (k, v) in d) existing[k] = v;
        }
        var asm = typeof(Loc).Assembly;
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("lang/") && n.EndsWith(".json")))
        {
            using var s = asm.GetManifestResourceStream(name)!;
            using var r = new StreamReader(s);
            Read(Path.GetFileNameWithoutExtension(name), r.ReadToEnd());
        }
        try
        {
            var dir = Path.Combine(AppPaths.Root, "lang");
            if (Directory.Exists(dir))
                foreach (var f in Directory.EnumerateFiles(dir, "*.json")) Read(Path.GetFileNameWithoutExtension(f), File.ReadAllText(f));
        }
        catch { /* a broken user file must never stop the program */ }
        return all;
    }

    /// <summary>The own languages in the "lang" folder changed (one came from another device): the list of languages is read again when next asked for.</summary>
    public static void Rediscover() => _languages = null;

    static List<Language> Discover() =>
        LoadAll().Select(p => new Language(p.Key, p.Value.GetValueOrDefault("@name", p.Key))).OrderBy(l => l.Code == DefaultCode ? 0 : l.Code == "de" ? 1 : 2).ThenBy(l => l.Name).ToList();

    /// <summary>All translations of one language (without the "@" entries); used by tests and the settings.</summary>
    public static IReadOnlyDictionary<string, string> Texts(string code) =>
        LoadAll().TryGetValue(code, out var d) ? d.Where(p => !p.Key.StartsWith('@')).ToDictionary(p => p.Key, p => p.Value) : new Dictionary<string, string>();

    public static void Use(string? code)
    {
        code = string.IsNullOrWhiteSpace(code) ? DefaultCode : code;
        var all = LoadAll();
        if (!all.ContainsKey(code)) code = DefaultCode;
        Code = code;
        _map = code == "de" ? [] : all.TryGetValue(code, out var d) ? d.Where(p => !p.Key.StartsWith('@')).ToDictionary(p => p.Key, p => p.Value) : [];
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
    static readonly System.Text.RegularExpressions.Regex KeyHint = new(@"\s*\([^()]*\b(?:Strg|Ctrl|Cmd)\+[^()]*\)", System.Text.RegularExpressions.RegexOptions.Compiled);
    static readonly System.Text.RegularExpressions.Regex KeyTail = new(@"\s·\s(?:Strg|Ctrl|Cmd)\+.*$", System.Text.RegularExpressions.RegexOptions.Compiled);
    static readonly System.Text.RegularExpressions.Regex WheelHint = new(@"(?:Strg|Ctrl|Cmd)\s*\+\s*(?:Mausrad|mouse wheel|scroll)[^.]*\.\s*", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    static readonly System.Text.RegularExpressions.Regex OrKey = new(@"\s(?:oder|or)\s(?:Strg|Ctrl|Cmd)\+\S+?(?=[;,.)]|\s|$)", System.Text.RegularExpressions.RegexOptions.Compiled);
    static readonly Dictionary<string, string> Adapted = [];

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
            if (Mobile)
            {
                r = KeyHint.Replace(r, "");
                r = KeyTail.Replace(r, "");
                r = WheelHint.Replace(r, "");   // "Strg + Mausrad: zoomen." (a phone zooms with two fingers)
                r = OrKey.Replace(r, "");       // "… oben oder Strg+D; …"
                // a phone is tapped, not clicked
                r = r.Replace("Doppelklick", "Doppeltippen").Replace("Klicken zum", "Tippen zum").Replace("Klicke ", "Tippe ").Replace("klicke ", "tippe ")
                     .Replace("Ein Klick", "Ein Tippen").Replace("ein Klick", "ein Tippen").Replace("Klick springt", "Tippen springt").Replace("Klick öffnet", "Tippen öffnet")
                     .Replace("Double-click", "Double-tap").Replace("double-click", "double-tap").Replace("Click ", "Tap ").Replace("click ", "tap ");
                r = r.Replace("Rechtsklick", "langes Drücken").Replace("Rechtsklick", "langes Drücken").Replace("right-click", "long press").Replace("Right-click", "Long press").Replace("right click", "long press").Replace("Right click", "Long press");
            }
            else
            {
                r = r.Replace("Strg+Umschalt+", "⌘⇧").Replace("Ctrl+Shift+", "⌘⇧").Replace("Strg+Alt+", "⌘⌥").Replace("Ctrl+Alt+", "⌘⌥")
                     .Replace("Strg+", "⌘").Replace("Ctrl+", "⌘").Replace("Strg-", "⌘-").Replace("Alt+", "⌥").Replace("Umschalt+", "⇧").Replace("Shift+", "⇧");
            }
            return Adapted[s] = r;
        }
    }

    /// <summary>Marks a text that is translated later (at the place where it is shown): returns it unchanged, but the text is registered as a translation key.</summary>
    public static string K(string de) => de;

    /// <summary>Translated text with {0}, {1} … filled in (numbers and dates follow the language).</summary>
    public static string L(string de, params object?[] args) => string.Format(Culture, L(de), args);
}
