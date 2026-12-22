namespace BibleStudy.Core;

/// <summary>The kind of a change, from its label in the release notes (release-notes/README.md), the most interesting first.</summary>
public enum ChangeKind { Feature, MiniFeature, Improvement, Security, Fix }

/// <summary>One change of a version: a short title (empty when the notes give only a sentence) and what it brings.</summary>
public sealed record ReleaseHighlight(ChangeKind Kind, string Title, string Text);

/// <summary>Reads the single changes out of the release notes, for the page "New in this version".</summary>
public static class ReleaseHighlights
{
    /// <param name="notes">The section of one language (<see cref="Updater.NotesFor"/>).</param>
    public static List<ReleaseHighlight> Parse(string notes)
    {
        var list = new List<ReleaseHighlight>();
        foreach (var raw in notes.Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("- **[", StringComparison.Ordinal) && !line.StartsWith("* **[", StringComparison.Ordinal)) continue;
            var end = line.IndexOf("]**", StringComparison.Ordinal);
            if (end < 0) continue;
            var kind = KindOf(line[5..end]);
            var rest = line[(end + 3)..].Trim();
            var title = "";
            if (rest.StartsWith("**", StringComparison.Ordinal) && rest.IndexOf("**", 2, StringComparison.Ordinal) is var close and > 2)
            {
                title = Plain(rest[2..close]).TrimEnd(':', ' ', '.');
                rest = rest[(close + 2)..].TrimStart(':', ' ');
            }
            rest = Plain(rest);
            if (rest.Length > 0 && char.IsLower(rest[0]) && title.Length > 0) rest = char.ToUpperInvariant(rest[0]) + rest[1..];
            if (title.Length > 0 || rest.Length > 0) list.Add(new(kind, title, rest));
        }
        return list;
    }

    static string Plain(string s) => s.Replace("**", "").Replace("`", "").Trim();

    static ChangeKind KindOf(string label)
    {
        var l = label.ToLowerInvariant();
        if (l.Contains("hotfix") || l.Contains("fehler") || l.Contains("bug") || l.Contains("fix")) return ChangeKind.Fix;
        if (l.Contains("sicher") || l.Contains("security")) return ChangeKind.Security;
        if (l.Contains("mini")) return ChangeKind.MiniFeature;
        return l.Contains("verbesser") || l.Contains("improve") ? ChangeKind.Improvement : ChangeKind.Feature;
    }

    /// <summary>The first sentences up to a length, never cut inside a word (the whole text stands in the patch notes).</summary>
    public static string Short(string text, int max)
    {
        if (text.Length <= max) return text;
        var cut = -1;
        for (var i = 0; i < max; i++) if (text[i] is '.' or '!' or '?' && i + 1 < text.Length && text[i + 1] == ' ') cut = i + 1;
        if (cut > max / 3) return text[..cut];
        cut = text.LastIndexOf(' ', max - 1);
        return text[..(cut > 0 ? cut : max)].TrimEnd(',', ';', ':', ' ') + " …";
    }
}
