using System.Text.RegularExpressions;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Storage;

public enum SavedKind { Bookmark, Note, Mark, Document }

/// <summary>
/// One thing of the user's own in the overview, whatever it is: a remembered verse, a note, a mark or a document. <paramref name="Verse"/> is
/// the text of the Bible, <paramref name="Words"/> what the user wrote. <paramref name="When"/> is local time (MinValue: unknown).
/// </summary>
public sealed record OwnEntry(SavedKind Kind, long Id, VerseRef? Ref, int Last, string Title, string Verse, string Words, string? Color,
    long? FolderId, IReadOnlyList<string> Tags, DateTime When);

/// <summary>The stretch of time an entry falls into, seen from today ("Heute", "Gestern" …); older ones go by month.</summary>
public enum OwnAge { Today, Yesterday, Week, Month, Older }

/// <summary>What the overview does with its entries, apart from the window: finding and grouping.</summary>
public static partial class OwnList
{
    /// <summary>"Joh 1,4" and "John 1:4" are the same place: between two digits the comma counts as a colon.</summary>
    static string Plain(string s) => ChapterComma().Replace(s, ":");

    [GeneratedRegex(@"(?<=\d),\s?(?=\d)")]
    private static partial Regex ChapterComma();

    /// <summary>Every word of the query occurs somewhere in the entry: its place, the verse, the user's own words, a tag or the folder.</summary>
    public static bool Matches(OwnEntry e, string place, string folder, string query)
    {
        var words = Plain(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return true;
        var all = string.Join('\n', [Plain(place), e.Title, Plain(e.Verse), Plain(e.Words), folder, .. e.Tags]);
        return words.All(w => all.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }

    public static OwnAge Age(DateTime when, DateTime now)
    {
        var days = (now.Date - when.Date).TotalDays;
        return days < 1 ? OwnAge.Today : days < 2 ? OwnAge.Yesterday : days < 7 ? OwnAge.Week : when.Year == now.Year && when.Month == now.Month ? OwnAge.Month : OwnAge.Older;
    }
}

public sealed partial class VaultStore
{
    static DateTime LocalTime(string? s) =>
        DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var t) ? t.ToLocalTime() : DateTime.MinValue;

    /// <summary>
    /// Everything of the user's own in this vault, newest first: remembered verses and chapters, notes, marks and documents (no templates).
    /// A mark inside a marked verse is the most important part of that verse and no entry of its own, as in the explorer.
    /// </summary>
    public List<OwnEntry> GetOwnEntries()
    {
        var list = new List<OwnEntry>();
        foreach (var b in GetBookmarks())
            list.Add(new(SavedKind.Bookmark, b.Id, b.Ref, b.Last, "", b.Text, "", null, null, [], LocalTime(b.Created)));

        var written = Query("SELECT book,chapter,verse,updated FROM notes", _ => { }, r => (Ref: new VerseRef(r.GetString(0), r.GetInt32(1), r.GetInt32(2)), At: r.IsDBNull(3) ? null : r.GetString(3)))
            .ToDictionary(x => x.Ref, x => LocalTime(x.At));
        foreach (var n in GetNotes())
            list.Add(new(SavedKind.Note, 0, n.Ref, n.Ref.Verse, "", "", n.Text, null, n.FolderId, [], written.GetValueOrDefault(n.Ref)));

        var made = Query("SELECT id,created FROM marks", _ => { }, r => (Id: r.GetInt64(0), At: r.IsDBNull(1) ? null : r.GetString(1))).ToDictionary(x => x.Id, x => LocalTime(x.At));
        var marks = GetMarks();
        var whole = new HashSet<(string, int, int)>();
        foreach (var m in marks.Where(m => m.WholeVerse)) for (var v = m.Ref.Verse; v <= m.LastVerse; v++) whole.Add((m.Ref.Book, m.Ref.Chapter, v));
        foreach (var m in marks)
        {
            if (!m.WholeVerse && Enumerable.Range(m.Ref.Verse, m.LastVerse - m.Ref.Verse + 1).All(v => whole.Contains((m.Ref.Book, m.Ref.Chapter, v)))) continue;
            list.Add(new(SavedKind.Mark, m.Id, m.Ref, m.LastVerse, "", m.Text, m.Note, m.Color, m.FolderId, m.Tags, made.GetValueOrDefault(m.Id)));
        }

        foreach (var d in GetDocuments(templates: false))
            list.Add(new(SavedKind.Document, d.Id, null, 0, d.Title.Trim(), "", d.Body, null, d.FolderId, d.Tags, d.Updated == DateTime.MinValue ? d.Updated : d.Updated.ToLocalTime()));
        return [.. list.OrderByDescending(e => e.When)];
    }

    /// <summary>Puts a removed entry of the Merkliste back as it was (its place in the list too). Nothing happens if the place is remembered again already.</summary>
    public void RestoreBookmark(Bookmark b) =>
        Exec("INSERT OR IGNORE INTO bookmarks(id,book,chapter,verse,text,created,end_verse) VALUES($i,$b,$c,$v,$t,$d,$e)", c =>
        {
            Bind(c, b.Ref); c.Parameters.AddWithValue("$i", b.Id); c.Parameters.AddWithValue("$t", b.Text); c.Parameters.AddWithValue("$d", b.Created);
            c.Parameters.AddWithValue("$e", b.End > b.Ref.Verse ? b.End : DBNull.Value);
        });
}
