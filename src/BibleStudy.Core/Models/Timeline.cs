using System.Globalization;

namespace BibleStudy.Core.Models;

/// <summary>What an entry of the timeline is: something that happened, or a stretch of years (a life, a judge, a king, a prophet, a period).</summary>
public enum TimelineKind { Event, Period, Life, Judge, United, Judah, Israel, Prophet }

public sealed record TimelinePerson(string Id, string Name);

/// <summary>A place of the timeline; without coordinates where nobody knows where it lay (Eden, Nod).</summary>
public sealed record TimelinePlace(string Id, string Name, double? Latitude, double? Longitude, string Kind);

/// <summary>Verses told in one go; <paramref name="End"/> is the last verse.</summary>
public sealed record TimelinePassage(VerseRef Ref, int End);

/// <summary>
/// An entry of the timeline. <paramref name="Year"/> counts as in astronomy (0 = 1 BC). <paramref name="At"/> is where it stands on the axis: events of
/// one year follow each other in their order, evenly spread over the year. <paramref name="Weight"/>: 1 is seen from afar, 4 only from close by.
/// </summary>
public sealed record TimelineItem(string Id, TimelineKind Kind, int Weight, int Year, int Years, double At, string Name, IReadOnlyList<TimelinePassage> Passages,
    IReadOnlyList<TimelinePerson> People, IReadOnlyList<TimelinePlace> Places, IReadOnlyList<string> AllNames)
{
    public bool IsEvent => Kind == TimelineKind.Event;
    /// <summary>Where a stretch of years ends (an event: where it stands).</summary>
    public double Until => IsEvent ? At : Year + Years;
}

/// <summary>An age of the Bible on the axis; <paramref name="Width"/>: how much room it gets, whatever its number of years.</summary>
public sealed record TimelineEpoch(string Id, string Name, string Short, double From, double To, double Width);

/// <summary>The timeline of the Bible (Data/timeline.txt, after Theographic, CC BY-SA 4.0). Part of the program: nothing is loaded.</summary>
public sealed class Timeline
{
    public IReadOnlyList<TimelineItem> Items { get; }
    public IReadOnlyList<TimelineEpoch> Epochs { get; }
    public TimelineAxis Axis { get; }

    public static string Attribution => L("Zeitleiste: nach Theographic Bible Metadata (CC BY-SA 4.0), Datierungen sind Näherungswerte, im Alten Testament meist nach James Ussher");

    Timeline(IReadOnlyList<TimelineItem> items)
    {
        Items = items;
        // the ascension closes the time of Jesus and opens the time of the church, in the middle of a year
        var ascension = items.First(i => i.Id.StartsWith("jesus-ascends-to-heaven", StringComparison.Ordinal)).At + 0.001;
        Epochs =
        [
            new("origins", L("Urgeschichte"), L("Urzeit"), -4005, -2000, 18),
            new("fathers", L("Erzväter"), L("Väter"), -2000, -1600, 19),
            new("moses", L("Mose und Josua"), L("Mose"), -1600, -1420, 14),
            new("judges", L("Richter"), L("Richter"), -1420, -1094, 14),
            new("kingdom", L("Vereintes Königreich"), L("Königreich"), -1094, -974, 11),
            new("divided", L("Geteiltes Reich"), L("Zwei Reiche"), -974, -586, 25),
            new("exile", L("Exil und Rückkehr"), L("Exil"), -586, -400, 11),
            new("between", L("Zwischen den Testamenten"), "", -400, -6, 3),
            new("birth", L("Geburt und Kindheit Jesu"), L("Geburt Jesu"), -6, 26, 11),
            new("jesus", L("Wirken Jesu"), "Jesus", 26, ascension, 28),
            new("church", L("Urgemeinde"), L("Gemeinde"), ascension, 97, 26),
        ];
        Axis = new TimelineAxis(Epochs, items.Where(i => i.IsEvent).Select(i => i.At));
    }

    public TimelineEpoch EpochAt(double t) => Epochs.LastOrDefault(e => t >= e.From) ?? Epochs[0];

    public static Timeline Load()
    {
        static string[] Ids(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var people = new Dictionary<string, (TimelinePerson Person, string[] Names)>();
        var places = new Dictionary<string, TimelinePlace>();
        var read = new List<TimelineItem>();
        foreach (var r in NamedLists.Rows("data/timeline.txt"))
            switch (r[0])
            {
                case "P": people[r[1]] = (new TimelinePerson(r[1], NamedLists.Text(r, 2)), r[2..7]); break;
                case "L":
                    var at = r[2].Split(',').Select(s => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : (double?)null).ToArray();
                    places[r[1]] = new TimelinePlace(r[1], NamedLists.Text(r, 4), at[0], at.Length > 1 ? at[1] : null, r[3]);
                    break;
                case "E":
                    var who = Ids(r[7]).Select(id => people[id]).ToList();
                    var kind = Enum.Parse<TimelineKind>(r[2], true);
                    var name = NamedLists.Text(r, 9);
                    // a judge or king is called by the name of the person; Barak and Deborah judged together
                    var bearers = kind == TimelineKind.Judge && r[1].StartsWith("deliverance-by-barak", StringComparison.Ordinal) ? who.Take(2).ToList() : who.Take(1).ToList();
                    if (name.Length == 0) name = string.Join(" · ", bearers.Select(b => b.Person.Name));
                    var year = int.Parse(r[4], CultureInfo.InvariantCulture);
                    read.Add(new TimelineItem(r[1], kind, int.Parse(r[3], CultureInfo.InvariantCulture), year, int.Parse(r[5], CultureInfo.InvariantCulture), year, name,
                        [.. r[6].Split(';').Select(Passage)], [.. who.Select(w => w.Person)], [.. Ids(r[8]).Select(id => places[id])],
                        [.. r[9..14].Any(n => n.Length > 0) ? r[9..14] : bearers.SelectMany(b => b.Names)]));
                    break;
            }
        // the file is in order; the events of a year share the year evenly
        var count = read.Where(i => i.IsEvent).GroupBy(i => i.Year).ToDictionary(g => g.Key, g => g.Count());
        var nth = new Dictionary<int, int>();
        return new Timeline([.. read.Select(i =>
        {
            if (!i.IsEvent) return i;
            var k = nth[i.Year] = nth.GetValueOrDefault(i.Year) + 1;
            return i with { At = i.Year + (k - 0.5) / count[i.Year] };
        })]);
    }

    static TimelinePassage Passage(string text)
    {
        var p = text.Split('-');
        var from = NamedLists.Verse(p[0]);
        return new TimelinePassage(from, p.Length > 1 ? int.Parse(p[1], CultureInfo.InvariantCulture) : from.Verse);
    }

    /// <summary>"1491 v. Chr.", "30 n. Chr." of an astronomical year.</summary>
    public static string YearText(int year) => year <= 0 ? L("{0} v. Chr.", 1 - year) : L("{0} n. Chr.", year);

    /// <summary>The entries a typed word means: by their name in any language, a person or a place in them.</summary>
    public IEnumerable<TimelineItem> Named(string term, Func<string, string, bool> matches) => Items.Where(i => i.AllNames.Any(n => matches(n, term)));

    /// <summary>
    /// The stretches of years in rows, so that none lies on another: the kings of Judah stand in the first row, those of Israel in the second, each
    /// ending where the next begins (some ruled together for a while); everything else takes the first free row. <paramref name="room"/>: how much
    /// of the axis a short one needs at least, for its name.
    /// </summary>
    public IReadOnlyList<TimelineBar> Bars(Func<TimelineItem, bool> shown, double room = 1.5)
    {
        var bars = new List<TimelineBar>();
        void Kings(int row, Func<TimelineItem, bool> of)
        {
            var kings = Items.Where(i => of(i) && shown(i)).ToList(); var from = double.NegativeInfinity; var starts = new List<double>();
            foreach (var k in kings) starts.Add(from = Math.Max(k.Year, from + 0.5));
            for (var n = 0; n < kings.Count; n++) bars.Add(new TimelineBar(kings[n], row, starts[n], Math.Min(Math.Max(kings[n].Until, starts[n] + 0.5), n + 1 < kings.Count ? starts[n + 1] : double.MaxValue)));
        }
        static bool Rival(TimelineItem i) => i.Id.StartsWith("reign-of-tibni", StringComparison.Ordinal);   // ruled against Omri, at the same time
        Kings(0, i => i.Kind is TimelineKind.United or TimelineKind.Judah);
        Kings(1, i => i.Kind == TimelineKind.Israel && !Rival(i));
        double End(TimelineBar b) => b.Item.Kind is TimelineKind.United or TimelineKind.Judah or TimelineKind.Israel && !Rival(b.Item) ? Axis.X(b.To) : Math.Max(Axis.X(b.To), Axis.X(b.From) + room);
        foreach (var i in Items.Where(i => !i.IsEvent && shown(i) && (i.Kind is not (TimelineKind.United or TimelineKind.Judah or TimelineKind.Israel) || Rival(i))).OrderBy(i => i.Year))
        {
            var bar = new TimelineBar(i, 0, i.Year, i.Until);
            while (bars.Any(o => o.Row == bar.Row && Axis.X(o.From) < End(bar) - 1e-6 && End(o) > Axis.X(bar.From) + 1e-6)) bar = bar with { Row = bar.Row + 1 };
            bars.Add(bar);
        }
        return bars;
    }
}

/// <summary>A stretch of years as it is drawn: its row and from when to when.</summary>
public sealed record TimelineBar(TimelineItem Item, int Row, double From, double To);

/// <summary>
/// Where a year lies on the axis. Four thousand years and the few of Jesus and the apostles do not fit one scale: every epoch gets its own room, and
/// within the years after Christ a year gets as much as happens in it. The axis runs on without a jump.
/// </summary>
public sealed class TimelineAxis
{
    readonly List<(double T, double X)> _knots = [];
    public double Length => _knots[^1].X;
    public double First => _knots[0].T;
    public double Last => _knots[^1].T;

    public TimelineAxis(IReadOnlyList<TimelineEpoch> epochs, IEnumerable<double> events)
    {
        var at = events.ToList();
        double x = 0;
        _knots.Add((epochs[0].From, 0));
        foreach (var e in epochs)
        {
            if (e.To <= 0 || e.From < -100) { x += e.Width; _knots.Add((e.To, x)); continue; }
            var cuts = Enumerable.Range((int)Math.Floor(e.From) + 1, Math.Max(0, (int)Math.Ceiling(e.To) - (int)Math.Floor(e.From) - 1)).Select(y => (double)y).Where(y => y > e.From && y < e.To).Append(e.To).ToList();
            var from = e.From; var share = new List<double>();
            foreach (var c in cuts) { share.Add(0.12 + at.Count(t => t >= from && t < c)); from = c; }
            for (var i = 0; i < cuts.Count; i++) { x += e.Width * share[i] / share.Sum(); _knots.Add((cuts[i], x)); }
        }
    }

    public double X(double t)
    {
        if (t <= First) return 0;
        if (t >= Last) return Length;
        var i = Find(k => k.T, t); var (a, b) = (_knots[i], _knots[i + 1]);
        return a.X + (t - a.T) / (b.T - a.T) * (b.X - a.X);
    }

    public double T(double x)
    {
        if (x <= 0) return First;
        if (x >= Length) return Last;
        var i = Find(k => k.X, x); var (a, b) = (_knots[i], _knots[i + 1]);
        return a.T + (x - a.X) / (b.X - a.X) * (b.T - a.T);
    }

    int Find(Func<(double T, double X), double> of, double value)
    {
        int lo = 0, hi = _knots.Count - 1;
        while (hi - lo > 1) { var m = (lo + hi) / 2; if (of(_knots[m]) <= value) lo = m; else hi = m; }
        return lo;
    }

    /// <summary>The years to write on a piece of the axis, at least <paramref name="gap"/> (of the axis) apart: round ones as people count them (100 BC, not -99).</summary>
    public IEnumerable<int> Ticks(double fromX, double toX, double gap)
    {
        var last = double.NegativeInfinity;
        // the scale changes from place to place: from each point the next round year that is far enough away
        for (var x = Math.Max(0, fromX); x < Math.Min(Length, toX);)
        {
            var t = T(x); var span = Math.Max(0.4, T(Math.Min(Length, x + gap)) - t);
            var step = new[] { 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000 }.FirstOrDefault(s => s >= span * 0.7, 1000);
            var year = Next(t, step);
            if (year > Last) yield break;
            var at = X(year);
            if (at - last >= gap * 0.98) { yield return year; last = at; x = at + gap * 0.98; }
            else x += gap * 0.25;
        }
    }

    /// <summary>The first year from <paramref name="t"/> on that is a multiple of the step, counted BC and AD.</summary>
    static int Next(double t, int step)
    {
        var y = (int)Math.Ceiling(t);
        for (; ; y++)
            if ((y <= 0 ? 1 - y : y) % step == 0) return y;
    }
}
