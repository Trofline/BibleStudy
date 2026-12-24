using System.Collections.Immutable;

namespace BibleStudy.Core.Canvas;

/// <summary>What a card of a canvas shows. The names are kept in the vault as they are.</summary>
public static class CanvasKind
{
    /// <summary>Own words, written on the card.</summary>
    public const string Text = "text";
    /// <summary>Verses of the Bible; the card keeps their words, so it reads the same without the translation.</summary>
    public const string Verse = "verse";
    /// <summary>The note on a verse or chapter: the card shows it as it is now.</summary>
    public const string Note = "note";
    /// <summary>A document, by its title (as documents are matched between devices).</summary>
    public const string Document = "doc";
    /// <summary>A picture or a handwritten page of the vault.</summary>
    public const string Picture = "image";
    /// <summary>An area with a name; what lies on it moves with it.</summary>
    public const string Area = "area";
}

/// <summary>
/// A card on a canvas. <paramref name="Uid"/> is the same on every device. Places are whole units of the endless surface (one unit is one pixel at 100 %).
/// <paramref name="Ref"/> is what the card points to, by its kind: "JHN 3:16-18" (<see cref="Storage.StudyPassage"/>), a document title or a picture id.
/// </summary>
public sealed record CanvasCard(string Uid, string Kind, int X, int Y, int W, int H, string Text = "", string Ref = "", string Color = "", int Z = 0)
{
    public int Right => X + W;
    public int Bottom => Y + H;
    public bool IsArea => Kind == CanvasKind.Area;
}

/// <summary>A line between two cards; <paramref name="Ends"/>: 0 = no head, 1 = a head at the end, 2 = heads on both sides.</summary>
public sealed record CanvasArrow(string Uid, string From, string To, string Text = "", string Color = "", int Ends = 1);

/// <summary>A canvas in the list. <paramref name="Gone"/> is when it was deleted; it can be brought back for a while.</summary>
public sealed record CanvasInfo(string Uid, string Title, DateTime Changed, DateTime? Gone);

/// <summary>
/// Everything on one canvas. It never changes: every step of the user makes a new one, so undo is going back to the one before, and saving writes
/// only the difference between two of them.
/// </summary>
public sealed record CanvasBoard(ImmutableDictionary<string, CanvasCard> Cards, ImmutableDictionary<string, CanvasArrow> Arrows)
{
    public static readonly CanvasBoard Empty = new(ImmutableDictionary<string, CanvasCard>.Empty, ImmutableDictionary<string, CanvasArrow>.Empty);

    public static CanvasBoard Of(IEnumerable<CanvasCard> cards, IEnumerable<CanvasArrow> arrows)
    {
        var all = cards.ToImmutableDictionary(c => c.Uid);
        // an arrow to a card that was deleted on another device leads nowhere
        return new(all, arrows.Where(a => all.ContainsKey(a.From) && all.ContainsKey(a.To)).ToImmutableDictionary(a => a.Uid));
    }

    public static string NewUid() => Guid.NewGuid().ToString("N")[..16];

    /// <summary>From the bottom to the top: the areas lie under everything else.</summary>
    public IEnumerable<CanvasCard> InOrder => Cards.Values.OrderBy(c => !c.IsArea).ThenBy(c => c.Z).ThenBy(c => c.Uid, StringComparer.Ordinal);

    public int TopZ => Cards.IsEmpty ? 0 : Cards.Values.Max(c => c.Z);

    public CanvasBoard With(CanvasCard card) => this with { Cards = Cards.SetItem(card.Uid, card) };
    public CanvasBoard With(IEnumerable<CanvasCard> cards) => this with { Cards = Cards.SetItems(cards.Select(c => KeyValuePair.Create(c.Uid, c))) };
    public CanvasBoard With(CanvasArrow arrow) => this with { Arrows = Arrows.SetItem(arrow.Uid, arrow) };

    /// <summary>Joins two cards. The same line again changes nothing, and a card is not joined to itself.</summary>
    public CanvasBoard Join(string from, string to, string? uid = null) =>
        from == to || !Cards.ContainsKey(from) || !Cards.ContainsKey(to) || Arrows.Values.Any(a => (a.From == from && a.To == to) || (a.From == to && a.To == from))
            ? this : With(new CanvasArrow(uid ?? NewUid(), from, to));

    /// <summary>Takes cards and arrows away, with the arrows that hang on the cards.</summary>
    public CanvasBoard Without(IReadOnlySet<string> uids) => new(Cards.RemoveRange(uids),
        Arrows.RemoveRange(Arrows.Values.Where(a => uids.Contains(a.Uid) || uids.Contains(a.From) || uids.Contains(a.To)).Select(a => a.Uid)));

    /// <summary>The chosen cards and, for each area among them, the cards that lie on it (what moves together).</summary>
    public HashSet<string> Moving(IEnumerable<string> chosen)
    {
        var all = chosen.Where(Cards.ContainsKey).ToHashSet();
        var open = new Queue<CanvasCard>(all.Select(u => Cards[u]).Where(c => c.IsArea));
        while (open.TryDequeue(out var area))
            foreach (var c in Cards.Values)
                if (c.Uid != area.Uid && c.X >= area.X && c.Y >= area.Y && c.Right <= area.Right && c.Bottom <= area.Bottom && all.Add(c.Uid) && c.IsArea) open.Enqueue(c);
        return all;
    }

    public CanvasBoard Move(IReadOnlySet<string> uids, int dx, int dy) => With(uids.Where(Cards.ContainsKey).Select(u => Cards[u]).Select(c => c with { X = c.X + dx, Y = c.Y + dy }).ToList());

    /// <summary>The smallest box around the cards; null on an empty canvas.</summary>
    public (int X, int Y, int W, int H)? Bounds(IEnumerable<string>? of = null)
    {
        var cards = of is null ? [.. Cards.Values] : of.Where(Cards.ContainsKey).Select(u => Cards[u]).ToList();
        if (cards.Count == 0) return null;
        int x = cards.Min(c => c.X), y = cards.Min(c => c.Y);
        return (x, y, cards.Max(c => c.Right) - x, cards.Max(c => c.Bottom) - y);
    }

    /// <summary>A free place for a new card near (x, y): it goes down and to the side until it covers no other card.</summary>
    public (int X, int Y) FreePlace(int x, int y, int w, int h)
    {
        const int Gap = 24;
        bool Free(int px, int py) => Cards.Values.All(c => c.IsArea || px + w + Gap <= c.X || px >= c.Right + Gap || py + h + Gap <= c.Y || py >= c.Bottom + Gap);
        for (var ring = 0; ring < 40; ring++)
            foreach (var (dx, dy) in ring == 0 ? [(0, 0)] : new[] { (0, ring), (ring, 0), (ring, ring), (-ring, 0), (-ring, ring), (0, -ring), (ring, -ring), (-ring, -ring) })
                if (Free(x + dx * (w / 2 + Gap), y + dy * (h / 2 + Gap))) return (x + dx * (w / 2 + Gap), y + dy * (h / 2 + Gap));
        return (x, y);
    }

    /// <summary>
    /// Passages that belong together, below everything that is there: the first of each pair on the left, the second on the right, an arrow
    /// between them, four below each other and then the next ones beside them. A passage that is on the canvas already (or in several pairs) keeps its one card and gets the arrows.
    /// </summary>
    public CanvasBoard WithPairs(IReadOnlyList<((string Ref, string Text) A, (string Ref, string Text)? B)> pairs)
    {
        const int W = 340, Between = 150, Gap = 28, Column = 4;
        var board = this;
        var box = Bounds();
        int left = box?.X ?? 0, top = box is { } b ? b.Y + b.H + 48 : 0, leftY = top, rightY = top, rows = 0;
        var there = Cards.Values.Where(c => c.Kind == CanvasKind.Verse && c.Ref.Length > 0).GroupBy(c => c.Ref).ToDictionary(g => g.Key, g => g.First().Uid);
        // about as high as the words need; the exact height is only known on the surface
        string Put((string Ref, string Text) passage, int x, ref int y)
        {
            var h = Math.Clamp(62 + (int)Math.Ceiling(passage.Text.Length * 7.6 / (W - 28)) * 23, 90, 560);
            var card = new CanvasCard(NewUid(), CanvasKind.Verse, x, y, W, h, passage.Text, passage.Ref, "", board.TopZ + 1);
            board = board.With(card); y += h + Gap;
            return there[passage.Ref] = card.Uid;
        }
        foreach (var (a, second) in pairs)
        {
            if (there.ContainsKey(a.Ref) && (second is null || there.ContainsKey(second.Value.Ref))) { /* only the arrow */ }
            else if (rows++ == Column) { rows = 1; left += 2 * (W + Between); leftY = rightY = top; }
            if (!there.TryGetValue(a.Ref, out var from)) { leftY = Math.Max(leftY, rightY); rightY = leftY; from = Put(a, left, ref leftY); }
            if (second is not { } to) continue;
            if (!there.TryGetValue(to.Ref, out var end)) end = Put(to, left + W + Between, ref rightY);
            board = board.Join(from, end);
        }
        return board;
    }

    /// <summary>The same cards and arrows under new names, for a copy of the canvas.</summary>
    public CanvasBoard Copy()
    {
        var names = Cards.Keys.ToDictionary(k => k, _ => NewUid());
        return Of(Cards.Values.Select(c => c with { Uid = names[c.Uid] }), Arrows.Values.Select(a => a with { Uid = NewUid(), From = names[a.From], To = names[a.To] }));
    }
}
