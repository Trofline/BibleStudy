using System.Text.RegularExpressions;

namespace BibleStudy.Core.Import;

/// <summary>Bibles of the SWORD project (Xiphos, BibleTime, AndBible) and the exports of Logos.</summary>
public static partial class BibleImporters
{
    /// <summary>Logos keeps its Bibles in protected files of its own; the text that Logos lets you export can be read in.</summary>
    public static NotSupportedException LogosProtected() =>
        new(L("Logos-Dateien sind kopiergeschützt und werden nicht gelesen. Exportiere die Übersetzung in Logos als Word-Datei (Drucken/Exportieren → Microsoft Word) oder kopiere die Verse mit Bibelstellen in eine Textdatei, und lies diese Datei ein."));

    /// <summary>A SWORD Bible (RawText or zText) from the .zip of CrossWire or the .conf of an installed module. Locked modules are refused.</summary>
    public static ParsedBible ReadSword(string path, string languageCode)
    {
        var module = SwordModule.Read(path, wantBible: true);
        var c = new Collector();
        var osis = module.SourceType.Equals("OSIS", StringComparison.OrdinalIgnoreCase);
        var head = new Header { Name = module.Description, Short = module.Name, Language = LanguageOf(module.Language) };
        var state = new OsisState(c, head);
        foreach (var e in module.Entries)
        {
            if (e.Verse < 1 || e.Chapter < 1) continue;   // introductions of books and chapters are no verses
            if (osis) { state.At(e.Book, e.Chapter, e.Verse); state.Read(e.Markup, entry: true); }
            else { c.Begin(e.Book, e.Chapter, e.Verse, row: true); Inline(c, e.Markup, e.Book, e.Chapter, e.Verse); }
            c.End();
        }
        if (module.Unknown is { Count: > 0 }) foreach (var (name, n) in module.Unknown) c.Log.Add(ImportLog.Kind.UnknownBook, name, count: n);
        return Finish(c, head, path, languageCode);
    }

    /// <summary>
    /// Bible text exported from Logos (Word, RTF): the chapter number stands big at the start of the paragraph, without a mark, and verse 1 has no number
    /// ("1 Im Anfang schuf Gott … <sup>2</sup> Und die Erde …"). Such a paragraph is given back with the chapter as a heading and verse 1 marked.
    /// </summary>
    static string? LogosChapterStart(string line, int chapter, int firstMark)
    {
        if (firstMark != 2) return null;
        var m = LeadingChapter().Match(line);
        if (!m.Success || Num(m.Groups["c"].Value) != chapter + 1) return null;
        return "<sup>1</sup>" + m.Groups["t"].Value;
    }

    [GeneratedRegex(@"^\s*(?:\*\*)?(?<c>\d{1,3})(?:\*\*)?\s+(?<t>\D.*)$", RegexOptions.Singleline)] private static partial Regex LeadingChapter();
}
