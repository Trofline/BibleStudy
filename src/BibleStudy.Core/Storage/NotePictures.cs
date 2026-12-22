using System.Text.RegularExpressions;

namespace BibleStudy.Core.Storage;

/// <summary>
/// The pictures of a note on a verse. They stand in its text as in a document ("![name](bild:id)", the picture itself lies in the vault), so the
/// note stays one text for synchronizing, versions, trash and export. The editor shows the text and the pictures apart.
/// </summary>
public static partial class NotePictures
{
    public sealed record Picture(string Name, string Id);

    [GeneratedRegex(@"!\[(?<n>[^\]]*)\]\(bild:(?<id>[0-9a-f]{8,64})\)")]
    private static partial Regex Ref();

    [GeneratedRegex(@"\n[ \t]*(\n[ \t]*)+")]
    private static partial Regex EmptyLines();

    public static bool Any(string text) => text.Contains("](bild:", StringComparison.Ordinal) && Ref().IsMatch(text);

    /// <summary>The ids of all pictures in a text.</summary>
    public static IEnumerable<string> Ids(string text) => Ref().Matches(text).Select(m => m.Groups["id"].Value).Distinct();

    /// <summary>The words of a note and its pictures (each once). A note without pictures comes back exactly as it is.</summary>
    public static (string Text, List<Picture> Pictures) Split(string text)
    {
        if (!Any(text)) return (text, []);
        var pictures = Ref().Matches(text).Select(m => new Picture(m.Groups["n"].Value, m.Groups["id"].Value)).DistinctBy(p => p.Id).ToList();
        return (EmptyLines().Replace(Ref().Replace(text.ReplaceLineEndings("\n"), ""), "\n\n").Trim(), pictures);
    }

    /// <summary>The note as it is saved: the words, then each picture on a line of its own.</summary>
    public static string Join(string text, IReadOnlyCollection<Picture> pictures)
    {
        if (pictures.Count == 0) return text;
        var refs = string.Join("\n\n", pictures.Select(p => $"![{p.Name.Replace("[", " ").Replace("]", " ")}](bild:{p.Id})"));
        return string.IsNullOrWhiteSpace(text) ? refs : text.TrimEnd() + "\n\n" + refs;
    }

    /// <summary>For lists and searching: a picture is only its name.</summary>
    public static string Plain(string text) => Any(text) ? Ref().Replace(text, m => "▣ " + m.Groups["n"].Value).Trim() : text;
}
