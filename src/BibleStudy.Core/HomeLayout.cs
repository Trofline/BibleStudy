namespace BibleStudy.Core;

/// <summary>
/// What the start page shows above the books, and in which order. The books of the Old and the New Testament are not in here: they are how a book
/// is opened and always stay, below everything else.
/// </summary>
public static class HomeLayout
{
    public const string Hero = "hero", Greeting = "hero.greeting", Continue = "hero.continue", Progress = "hero.progress";
    public const string Daily = "daily", Journey = "journey";
    public const string Discover = "discover", Globe = "discover.globe", Lineage = "discover.lineage", Art = "discover.art", Rooms = "discover.rooms";
    public const string Recent = "recent", Due = "recent.due", Documents = "recent.documents", Marks = "recent.marks";

    /// <summary>The blocks in their usual order, each with the parts that can be left out of it.</summary>
    public static readonly IReadOnlyList<(string Id, string[] Parts)> Blocks =
    [
        (Hero, [Greeting, Continue, Progress]),
        (Daily, []),
        (Journey, []),
        (Discover, [Globe, Lineage, Art, Rooms]),
        (Recent, [Due, Documents, Marks]),
    ];

    /// <summary>
    /// All blocks in the saved order. Names this version does not know are left out; a block the saved order does not know yet (it came with an
    /// update, or from a device with an older version) follows the block it usually follows.
    /// </summary>
    public static List<string> Order(IEnumerable<string>? saved)
    {
        var usual = Blocks.Select(b => b.Id).ToList();
        var order = (saved ?? []).Where(usual.Contains).Distinct().ToList();
        if (order.Count == 0) return usual;
        for (var i = 0; i < usual.Count; i++)
            if (!order.Contains(usual[i])) order.Insert(i == 0 ? 0 : order.IndexOf(usual[i - 1]) + 1, usual[i]);
        return order;
    }

    /// <summary>The order with a block one place up (-1) or down (+1); unchanged at the ends.</summary>
    public static List<string> Move(IEnumerable<string>? saved, string id, int by)
    {
        var order = Order(saved);
        var at = order.IndexOf(id); var to = at + by;
        if (at < 0 || to < 0 || to >= order.Count) return order;
        order.RemoveAt(at); order.Insert(to, id);
        return order;
    }

    /// <summary>A block or part is shown: not hidden itself, its block not hidden, and a block with parts has at least one left.</summary>
    public static bool Shows(IReadOnlyCollection<string> hidden, string id)
    {
        if (hidden.Contains(id)) return false;
        var dot = id.IndexOf('.');
        if (dot > 0) return !hidden.Contains(id[..dot]);
        var parts = Blocks.FirstOrDefault(b => b.Id == id).Parts;
        return parts is not { Length: > 0 } || parts.Any(p => !hidden.Contains(p));
    }
}
