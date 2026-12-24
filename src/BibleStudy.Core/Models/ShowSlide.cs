namespace BibleStudy.Core.Models;

/// <summary>
/// A slide put aside for the presentation ("Meine Folien"): verses of a chapter (their text is read again when it is shown) or a piece of
/// text (Book is empty then), and what the speaker wants to say to it. Kept in the settings.
/// </summary>
public sealed class ShowSlide
{
    public string Book { get; set; } = "";
    public int Chapter { get; set; }
    public List<int> Verses { get; set; } = [];
    public string Translation { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>The text itself; for verses only the beginning, to recognise the slide in the list.</summary>
    public string Text { get; set; } = "";
    public string Note { get; set; } = "";
    public bool IsVerses => Book.Length > 0 && Verses.Count > 0;
}

/// <summary>Which verses come next in a presentation that goes through a chapter: as many as were chosen, one chapter after the other.</summary>
public static class ShowSteps
{
    /// <summary>The verses after (+1) or before (−1) the ones shown, <paramref name="span"/> of them; null: the chapter ends here.</summary>
    public static (int From, int To)? Next(IReadOnlyCollection<int> shown, int dir, int span, int last)
    {
        span = Math.Max(1, span);
        if (shown.Count == 0) return Enter(dir, span, last);
        if (dir > 0) { var from = shown.Max() + 1; return from > last ? null : (from, Math.Min(last, from + span - 1)); }
        var to = shown.Min() - 1;
        return to < 1 ? null : (Math.Max(1, to - span + 1), to);
    }

    /// <summary>The first verses of the next chapter, or the last ones of the chapter before.</summary>
    public static (int From, int To) Enter(int dir, int span, int last)
    {
        span = Math.Max(1, span); last = Math.Max(1, last);
        return dir > 0 ? (1, Math.Min(span, last)) : (Math.Max(1, last - span + 1), last);
    }

    /// <summary>The place in the list of slides after a step. After something shown in between (<paramref name="aside"/>), on goes to the slide after the last one of the list and back to that one itself. Null: there is no more.</summary>
    public static int? InList(int at, int count, int dir, bool aside)
    {
        var next = dir < 0 && aside ? at : at + dir;
        return next >= 0 && next < count ? next : null;
    }
}
