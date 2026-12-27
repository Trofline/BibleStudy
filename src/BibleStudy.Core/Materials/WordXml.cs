using System.IO.Compression;
using System.Xml.Linq;

namespace BibleStudy.Core.Materials;

/// <summary>
/// The text of a Word file as one sees it in Word, for all readers of the program (materials, Bibles, commentaries): the main part wherever it lies,
/// files saved as "Strict Open XML", and without what Word keeps but does not show (moved and deleted passages, hidden text, the second copy of a text box).
/// </summary>
public static class WordXml
{
    static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    static readonly (string Strict, string Usual)[] Names =
    [
        ("http://purl.oclc.org/ooxml/wordprocessingml/main", "http://schemas.openxmlformats.org/wordprocessingml/2006/main"),
        ("http://purl.oclc.org/ooxml/officeDocument/relationships", "http://schemas.openxmlformats.org/officeDocument/2006/relationships"),
        ("http://purl.oclc.org/ooxml/drawingml/main", "http://schemas.openxmlformats.org/drawingml/2006/main"),
    ];

    /// <summary>The part with the text: "word/document.xml", in files of Word on the web also "word/document2.xml" (the package names it). Null when this is no Word file.</summary>
    public static string? MainPart(ZipArchive zip)
    {
        if (zip.GetEntry("word/document.xml") is not null) return "word/document.xml";
        if (zip.GetEntry("_rels/.rels") is not { } rels) return null;
        using var s = rels.Open();
        var target = XDocument.Load(s).Descendants().Where(e => e.Name.LocalName == "Relationship" && ((string?)e.Attribute("Type"))?.EndsWith("/officeDocument", StringComparison.Ordinal) == true)
            .Select(e => ((string?)e.Attribute("Target"))?.TrimStart('/')).FirstOrDefault();
        return target?.StartsWith("word/", StringComparison.Ordinal) == true && zip.GetEntry(target) is not null ? target : null;
    }

    public static XDocument Load(ZipArchiveEntry part)
    {
        XDocument doc;
        using (var s = part.Open()) doc = XDocument.Load(s);
        if (doc.Root?.Name.NamespaceName == Names[0].Strict)
        {
            var xml = doc.ToString(SaveOptions.DisableFormatting);
            foreach (var (strict, usual) in Names) xml = xml.Replace(strict, usual);
            doc = XDocument.Parse(xml);
        }
        MaterialReader.WithoutFallbacks(doc);
        // a moved passage stands in the file twice, at its old and its new place
        foreach (var e in doc.Descendants().Where(e => e.Name == W + "moveFrom" || e.Name == W + "del").ToList()) if (e.Parent?.Name != W + "rPr" && e.Parent?.Name != W + "trPr") e.Remove();
        foreach (var run in doc.Descendants(W + "r"))
        {
            // hidden text; the run stays, a field may begin or end in it
            if (run.Element(W + "rPr")?.Element(W + "vanish") is { } v && (string?)v.Attribute(W + "val") is not ("0" or "false" or "off")) run.Elements(W + "t").Remove();
            // a hyphen that keeps its line together is no letter but an element of its own: "Joh 3,16-18" became "Joh 3,1618"
            foreach (var h in run.Elements(W + "noBreakHyphen").ToList()) h.ReplaceWith(new XElement(W + "t", "-"));
        }
        return doc;
    }

    /// <summary>The footnotes and endnotes by "footnote" or "endnote" and their number ("footnote2").</summary>
    public static Dictionary<string, string> Notes(ZipArchive zip)
    {
        var notes = new Dictionary<string, string>();
        foreach (var kind in new[] { "footnote", "endnote" })
            if (zip.GetEntry($"word/{kind}s.xml") is { } file)
                foreach (var n in Load(file).Descendants(W + kind))
                    notes[kind + (string?)n.Attribute(W + "id")] = string.Join(" ", string.Join(" ", n.Descendants(W + "p").Select(p => string.Concat(p.Descendants().Select(t => t.Name == W + "t" ? t.Value : t.Name == W + "tab" || t.Name == W + "br" ? " " : ""))))
                        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return notes;
    }
}
