namespace BibleStudy.Core.Models;

/// <summary>Whose list a person of the line stands in: both gospels, only Matthew 1, only Luke 3, or only the books of Kings (left out by Matthew).</summary>
public enum LineageLane { Both, Matthew, Luke, Kings }

public enum KinKind { Wife, Mother, Child }

/// <summary>Someone beside the line: a wife or another child of a person in it, or the mother of the next one (Tamar was not Judah's wife).</summary>
public sealed record LineageKin(string Id, KinKind Kind, VerseRef Verse, string Name, string Text);

/// <summary>A person of the line from Adam to Jesus. <paramref name="Age"/>: the heading of the age that begins with this person, else empty.</summary>
public sealed record LineagePerson(string Id, LineageLane Lane, IReadOnlyList<string> Fathers, VerseRef Verse, int? Years, string Name, string Text, string Age, IReadOnlyList<LineageKin> Kin);

/// <summary>
/// The line from Adam to Jesus as the Bible gives it (Data/lineage.txt, compiled for this program from Genesis 5 and 11, Ruth 4, Matthew 1 and
/// Luke 3). After David the two gospels go separate ways, meet at Shealtiel and Zerubbabel and again at Joseph.
/// </summary>
public static class Lineage
{
    public static IReadOnlyList<LineagePerson> Load()
    {
        var rows = NamedLists.Rows("data/lineage.txt").ToList();
        var texts = rows.Where(r => r[0] == "D").ToDictionary(r => r[1], r => NamedLists.Text(r, 2));
        var kin = rows.Where(r => r[0] == "S").ToLookup(r => r[2],
            r => new LineageKin(r[1], r[3] switch { "w" => KinKind.Wife, "m" => KinKind.Mother, _ => KinKind.Child }, NamedLists.Verse(r[4]), NamedLists.Text(r, 5), texts.GetValueOrDefault(r[1], "")));
        var people = new List<LineagePerson>();
        var age = "";
        foreach (var r in rows)
        {
            if (r[0] == "E") age = NamedLists.Text(r, 1);
            if (r[0] != "N") continue;
            people.Add(new LineagePerson(r[1], r[2] switch { "m" => LineageLane.Matthew, "l" => LineageLane.Luke, "k" => LineageLane.Kings, _ => LineageLane.Both },
                r[3].Split(',', StringSplitOptions.RemoveEmptyEntries), NamedLists.Verse(r[4]), int.TryParse(r[5], out var y) ? y : null,
                NamedLists.Text(r, 6), texts.GetValueOrDefault(r[1], ""), age, [.. kin[r[1]]]));
            age = "";
        }
        return people;
    }

    /// <summary>The persons on the way from Adam over <paramref name="id"/> down to Jesus (after a fork both ways, unless the person stands on one of them).</summary>
    public static HashSet<string> Through(IReadOnlyList<LineagePerson> people, string id)
    {
        var byId = people.ToDictionary(p => p.Id);
        var on = new HashSet<string>();
        void Up(string x) { if (on.Add(x)) foreach (var f in byId[x].Fathers) Up(f); }
        Up(id);
        var down = new HashSet<string> { id };
        foreach (var p in people) if (p.Fathers.Any(down.Contains)) down.Add(p.Id);
        on.UnionWith(down);
        return on;
    }
}
