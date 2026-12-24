using BibleStudy.Core.Import;

namespace BibleStudy.Core.Models;

/// <summary>An older generation above the person: the father (or, when only she is known, the mother) and the other parent.</summary>
public sealed record FamilyAncestor(PersonNode Person, PersonNode? Partner);

/// <summary>A brother, sister or child, and the other parent when the brothers and sisters have several (Solomon: of Bathsheba).</summary>
public sealed record FamilyMember(PersonNode Person, PersonNode? OtherParent);

/// <summary>
/// One person with everyone around them, as the family tree shows it: the older generations (the oldest first), brothers and sisters, wives or
/// husbands, children. The whole view is built from this, one person at a time.
/// </summary>
public sealed record Family(PersonNode Person, IReadOnlyList<FamilyAncestor> Ancestors, bool HasOlder, IReadOnlyList<FamilyMember> Siblings, IReadOnlyList<PersonNode> Partners, IReadOnlyList<FamilyMember> Children)
{
    // the data names God as the father of Adam (Luke 3:38); the tree of the people ends with Adam
    static readonly HashSet<string> NoPeople = ["god_1324", "holy_spirit_7400"];

    /// <summary>False for God and the Holy Spirit, whom the data lists among the persons.</summary>
    public static bool IsHuman(string id) => !NoPeople.Contains(id);

    /// <summary>Builds the family of a person; <paramref name="get"/> gives a person by id (null: not available, that one is left out).</summary>
    public static async Task<Family?> LoadAsync(string id, int generations, Func<string, Task<PersonNode?>> get)
    {
        if (await get(id) is not { } person) return null;
        var partners = All(person.Partners); var children = All(person.Children);

        // upwards one after the other: who the grandfather is, only the father tells
        var ancestors = new List<FamilyAncestor>(); var seen = new HashSet<string> { id }; var at = person; var older = false;
        while (true)
        {
            var parents = (await All([.. at.Parents.Where(p => IsHuman(p.Id))])).Where(p => seen.Add(p.Id)).ToList();   // a circle in the data must not run on for ever
            if (parents.Count == 0) break;
            if (ancestors.Count == generations) { older = true; break; }
            var first = parents.FirstOrDefault(p => p.Gender != "Female") ?? parents[0];
            ancestors.Insert(0, new FamilyAncestor(first, parents.FirstOrDefault(p => p != first)));
            at = first;
        }
        var parent = ancestors.Count > 0 ? ancestors[^1].Person : null;
        var siblings = parent is null ? [] : (await All(parent.Children)).Where(c => c.Id != id && !seen.Contains(c.Id) && person.Partners.All(w => w.Id != c.Id)).ToList();
        return new Family(person, ancestors, older, await Members(siblings, parent, person), await partners, await Members(await children, person, null));

        async Task<List<PersonNode>> All(IReadOnlyList<(string Id, string Name)> of) => (await Task.WhenAll(of.Select(p => p.Id).Distinct().Select(get))).OfType<PersonNode>().ToList();

        // in the order in which the Bible first names them: for Jacob's sons and David's that is the order in which they were born
        async Task<List<FamilyMember>> Members(List<PersonNode> of, PersonNode? parentOf, PersonNode? self)
        {
            string? Other(PersonNode c) => c.Parents.Select(p => p.Id).FirstOrDefault(p => p != parentOf?.Id);
            var several = of.Append(self).OfType<PersonNode>().Select(Other).Where(o => o is not null).Distinct().Count() > 1;
            var list = new List<FamilyMember>();
            foreach (var c in of.OrderBy(c => First(c)).ThenByDescending(c => c.References.Count).ThenBy(c => c.Name, StringComparer.Ordinal))
                list.Add(new FamilyMember(c, several && Other(c) is { } o ? await get(o) : null));
            return list;
        }

        static int First(PersonNode p) => p.References.Count == 0 ? int.MaxValue : Array.IndexOf(BookData.UsfmIds, p.References[0].Book) * 1_000_000 + p.References[0].Chapter * 1000 + p.References[0].Verse;
    }
}
