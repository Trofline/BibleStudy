using BibleStudy.Core.Storage;
using static BibleStudy.Core.Loc;

namespace BibleStudy.Core;

/// <summary>What the quiet time needs besides its page: the question of the day and the look back into the journal.</summary>
public static class Devotions
{
    /// <summary>One open question a day, so that writing begins easily.</summary>
    public static readonly IReadOnlyList<string> Questions =
    [
        K("Was sagt dir dieser Vers über Gott?"),
        K("Wofür kannst du heute danken?"),
        K("Was möchtest du heute anders machen?"),
        K("Wem könnte dieser Vers heute guttun?"),
        K("Welches Wort in diesem Vers lässt dich nicht los?"),
        K("Was macht dir an diesem Vers Mut?"),
        K("Was verstehst du noch nicht?"),
    ];

    public static string QuestionOf(DateTime day) => Questions[(int)(day.Date.Ticks / TimeSpan.TicksPerDay % Questions.Count)];

    /// <summary>
    /// An earlier entry worth meeting again today: from this day one or more years ago (the last one first), else from about half a year,
    /// a month or a week ago. A few days beside it count too, the longer ago the more; null when there is none.
    /// </summary>
    public static Devotion? LookBack(IReadOnlyCollection<Devotion> entries, DateTime today)
    {
        today = today.Date;
        Devotion? Near(DateTime day, int slack) =>
            entries.Where(e => Math.Abs((e.Day - day).TotalDays) <= slack).OrderBy(e => Math.Abs((e.Day - day).TotalDays)).ThenByDescending(e => e.Day).FirstOrDefault();
        if (entries.Count == 0) return null;
        for (var years = 1; years <= 30; years++)
            if (Near(today.AddYears(-years), 3) is { } old) return old;
        return Near(today.AddMonths(-6), 3) ?? Near(today.AddMonths(-1), 1) ?? Near(today.AddDays(-7), 0);
    }
}
