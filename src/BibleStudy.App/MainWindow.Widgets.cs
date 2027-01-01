using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using BibleStudy.Core;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// The widgets on the home screen (Android) and on the home and lock screen (iPhone) show the verse of the day and what is next in the reading plan,
/// on the iPhone also where one goes on reading and how far one has come, over the landscape of the book (<see cref="WidgetScenes"/>).
/// They cannot read the vault or the Bibles themselves: the app writes what they show into a small file, for today and the next two weeks, so a
/// widget still turns to the next verse at midnight when the app has not been opened for a while. The widget only picks the entry of its day.
/// </summary>
public partial class MainWindow
{
    /// <summary>How many days ahead the file reaches (from today).</summary>
    const int WidgetDays = 14;

    string? _widgetKey;
    bool _widgetBusy;

    /// <summary>
    /// Writes the file for the widgets when something they show has changed (the day, the translation, the language, the plan or what was read).
    /// Quiet and cheap when nothing changed; never throws. Phones only: a desktop has no widgets.
    /// </summary>
    async Task RefreshWidgetsAsync()
    {
        if (!WidgetFile.Supported || _widgetBusy || _books.Count == 0 || TranslationBox.SelectedItem is not TranslationInfo t) return;
        var plan = Plans.FirstOrDefault(p => p.Id == _settings.PlanId);
        DateTime start = default;
        if (plan is not null && !DateTime.TryParse(_settings.PlanStart, CultureInfo.InvariantCulture, DateTimeStyles.None, out start)) plan = null;
        var last = _vault.GetLastPosition();
        var key = string.Join("|", DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), t.Id, _settings.Language, plan?.Id, plan?.Days, _settings.PlanStart, _read.Count, _read.GetHashCode(),
            _settings.Accent, _settings.BookScenes, last?.Book, last?.Chapter);
        if (key == _widgetKey) return;
        _widgetBusy = true;
        try
        {
            var snapshot = await BuildWidgetSnapshotAsync(t, plan, start);
            // the landscapes first: the file names them
            if (WidgetFile.SceneFolder is { } folder && snapshot.Scenes() is { Count: > 0 } kinds)
            {
                var books = _books;
                await Task.Run(() => WidgetScenes.Write(folder, books, kinds));
            }
            WidgetFile.Write(JsonSerializer.Serialize(snapshot, WidgetJson));
            _widgetKey = key;
        }
        catch (Exception ex) { ErrorLog.Write(ex); }
        finally { _widgetBusy = false; }
    }

    static readonly JsonSerializerOptions WidgetJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    async Task<WidgetSnapshot> BuildWidgetSnapshotAsync(TranslationInfo t, PlanDef? plan, DateTime start)
    {
        // the plan: all its chapters day by day, once (the days ahead are taken from it)
        List<List<(string Book, int Chapter)>>? planDays = null;
        WidgetPlan? planInfo = null;
        if (plan is not null)
        {
            planDays = Enumerable.Range(1, plan.Days).Select(d => PlanDay(plan, d)).ToList();
            var total = planDays.Sum(d => d.Count);
            planInfo = new WidgetPlan(plan.Name, planDays.Sum(d => d.Count(c => _read.Contains(c))), total);
        }

        var cache = new Dictionary<(string, int), Chapter?>();
        var days = new List<WidgetDay>();
        for (var k = 0; k < WidgetDays; k++)
        {
            var date = DateTime.Today.AddDays(k);
            var r = VerseOfTheDay(date);
            if (!cache.TryGetValue((r.Book, r.Chapter), out var ch))
            {
                try { ch = await _provider.GetChapterAsync(t.Id, r.Book, r.Chapter); } catch { ch = null; }   // not there in this translation: the reference alone
                cache[(r.Book, r.Chapter)] = ch;
            }
            var text = PlainVerse(ch, r.Verse);

            string? scene = _settings.BookScenes ? WidgetScenes.Key(BookCategories.Of(r.Book)) : null;
            string? planLabel = null, planHint = null, planBook = null; int? planChapter = null;
            if (plan is not null && planDays is not null)
            {
                // on a later day the plan has moved on; what was read stays read: the first chapter not read up to that day
                var day = ReadingPlans.DayOf(start, date, plan.Days);
                var next = planDays.Take(day).SelectMany(d => d).FirstOrDefault(c => !_read.Contains(c));
                planHint = L("{0} · Tag {1} von {2}", plan.Name, day, plan.Days);
                if (next == default) planLabel = L("Heute erledigt ✓");
                else { planLabel = L("Weiterlesen: {0} {1}", BookName(next.Book), next.Chapter); planBook = next.Book; planChapter = next.Chapter; }
            }
            days.Add(new WidgetDay(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Label(r), text, t.ShortName, r.Book, r.Chapter, r.Verse, planLabel, planHint, planBook, planChapter, scene));
        }
        return new WidgetSnapshot(1, DateTime.Now.ToString("o", CultureInfo.InvariantCulture), L("Vers des Tages"), L("Heute dran"), L("BibleStudy öffnen"), L("Kein Leseplan – tippen, um einen zu wählen"), planInfo, days)
        {
            Language = Loc.Code, Accent = [AccentOf(_settings.Accent).Light, AccentOf(_settings.Accent).Dark], Continue = WidgetContinueOf(), Progress = WidgetProgressOf(),
        };
    }

    /// <summary>Where one goes on reading: the chapter of the start page's "continue" button. Null before the first chapter was opened.</summary>
    WidgetContinue? WidgetContinueOf()
    {
        if (_vault.GetLastPosition() is not { } last || _books.FirstOrDefault(b => b.Id == last.Book) is not { } book) return null;
        var total = Math.Max(1, book.NumberOfChapters);
        var read = Enumerable.Range(1, total).Count(c => _read.Contains((book.Id, c)));
        var color = BookColorAt(_books, book.Id);
        return new WidgetContinue(L("Hier weiterlesen"), BookName(book.Id), last.Chapter, L("{0} von {1} Kapiteln gelesen", read, total), read, total, $"#{color.R:X2}{color.G:X2}{color.B:X2}",
            _settings.BookScenes ? WidgetScenes.Key(BookCategories.Of(book.Id)) : null);
    }

    /// <summary>How much of the Bible is read, and on which of the last days. The days go along with their dates: the widget counts on by itself after midnight.</summary>
    WidgetProgress WidgetProgressOf()
    {
        (int Read, int Total) Count(Func<BookCategory, bool> which)
        {
            var books = _books.Where(b => which(BookCategories.Of(b.Id))).ToList();
            return (books.Sum(b => Enumerable.Range(1, Math.Max(0, b.NumberOfChapters)).Count(c => _read.Contains((b.Id, c)))), books.Sum(b => b.NumberOfChapters));
        }
        var all = Count(_ => true); var ot = Count(BookCategories.IsOldTestament); var nt = Count(BookCategories.IsNewTestament);
        var today = DateTime.Today;
        var dates = _vault.GetReadDates().Select(x => x.At).ToList();
        var recent = dates.Where(d => d.Date > today.AddDays(-7) && d.Date <= today).GroupBy(d => d.Date)
            .ToDictionary(g => g.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), g => g.Count());
        var streak = ReadingPlans.Streak(dates, today);
        return new WidgetProgress(L("Lesefortschritt"), all.Read, all.Total, L("{0} von {1} Kapiteln gelesen", all.Read, all.Total),
            L("Altes Testament"), ot.Read, ot.Total, L("Neues Testament"), nt.Read, nt.Total, L("Letzte 7 Tage"), recent,
            streak > 1 ? L("{0} Tage in Folge", streak) : null, streak > 1 ? dates.Where(d => d.Date <= today).Max().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null);
    }

    /// <summary>A tap on a widget: "verse" opens the verse of the day, "continue" the chapter one was reading, "stats" the statistics, "plan" what is next in the reading plan (or the plans, when none runs).</summary>
    internal void OpenFromWidget(string target, int tries = 0)
    {
        // the books come a moment after the start: waited for (a few seconds at most; without them the app just stays where it opened)
        if (_books.Count == 0) { if (tries < 25) Avalonia.Threading.DispatcherTimer.RunOnce(() => OpenFromWidget(target, tries + 1), TimeSpan.FromMilliseconds(400)); return; }
        switch (target)
        {
            case "read": _ = ReadNowAsync(); break;   // the reminder to read
            case "verse": _ = GoToDailyVerseAsync(VerseOfTheDay()); break;
            case "continue":
                if (_vault.GetLastPosition() is { } last && _books.Any(b => b.Id == last.Book)) _ = GoToAsync(last.Book, last.Chapter);
                break;
            case "stats": OpenWork(NavGroups.First(g => g.Name == "Planen"), StatsTab); break;
            case "plan":
                if (PlanTodayCard() is { } plan) plan.Go();
                else OpenWork(NavGroups.First(g => g.Name == "Planen"), PlanTab);
                break;
        }
    }

    sealed record WidgetSnapshot(int Version, string Written, string VerseTitle, string PlanTitle, string OpenHint, string NoPlan, WidgetPlan? Plan, List<WidgetDay> Days)
    {
        public string? Language { get; init; }
        /// <summary>The accent color for a light and for a dark ground.</summary>
        public string[]? Accent { get; init; }
        public WidgetContinue? Continue { get; init; }
        public WidgetProgress? Progress { get; init; }

        /// <summary>The landscapes that the file names.</summary>
        public HashSet<BookCategory> Scenes() => [.. Days.Select(d => d.Scene).Append(Continue?.Scene).OfType<string>().Select(WidgetScenes.KindOf)];
    }
    sealed record WidgetContinue(string Title, string Book, int Chapter, string Line, int Read, int Total, string Color, string? Scene);
    sealed record WidgetProgress(string Title, int Read, int Total, string Line, string OtTitle, int OtRead, int OtTotal, string NtTitle, int NtRead, int NtTotal,
        string WeekTitle, Dictionary<string, int> Recent, string? Streak, string? StreakUntil);
    sealed record WidgetPlan(string Name, int Read, int Total);
    sealed record WidgetDay(string Date, string Ref, string Text, string Translation, string Book, int Chapter, int Verse, string? Plan, string? PlanHint, string? PlanBook, int? PlanChapter, string? Scene);
}

/// <summary>Where the file for the widgets goes on each phone, and how the widgets are told that it changed.</summary>
static class WidgetFile
{
    /// <summary>BIBLESTUDY_WIDGETDIR: the file and the landscapes go into this folder, also on a computer (to look at what the widgets get).</summary>
    static readonly string? TestFolder = Environment.GetEnvironmentVariable("BIBLESTUDY_WIDGETDIR") is { Length: > 0 } dir ? dir : null;

#if ANDROID || IOS
    public static bool Supported => true;
#else
    public static bool Supported => TestFolder is not null;
#endif

    /// <summary>Where the landscapes for the widgets go; null where the widgets show none (Android) or the app has no shared folder.</summary>
#if IOS
    public static string? SceneFolder => TestFolder ?? IosAppGroup.Container();
#else
    public static string? SceneFolder => TestFolder;
#endif

    public static void Write(string json)
    {
        if (TestFolder is { } test) { Directory.CreateDirectory(test); WriteAtomic(Path.Combine(test, "widget.json"), json); return; }
#if ANDROID
        var ctx = Android.App.Application.Context;
        var path = Path.Combine(ctx.FilesDir!.AbsolutePath, BibleStudy.Droid.TodayWidget.FileName);
        WriteAtomic(path, json);
        BibleStudy.Droid.TodayWidget.UpdateAll(ctx);
#elif IOS
        // the shared folder of the app group: the widget extension reads it there. SideStore renames the group when it signs the app (with the team
        // of the Apple ID), so its real name is taken from the signature of the installed app, not from here.
        if (IosAppGroup.Container() is not { } dir) return;
        WriteAtomic(Path.Combine(dir, "widget.json"), json);
        IosLiveActivity.ReloadWidgets();
#endif
    }

    static void WriteAtomic(string path, string json)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, path, true);   // a widget reading at that moment sees the old file or the new one, never half of one
    }
}
