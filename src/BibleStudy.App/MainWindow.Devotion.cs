using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>The quiet time ("Stille Zeit"): which passage is up today, and what its page and its card on the start page need from the program.</summary>
public partial class MainWindow
{
    void ConnectDevotion(DevotionView view)
    {
        view.From = new DevotionView.Source
        {
            Font = () => ScriptureFont,
            Passages = DevotionPassages,
            Load = LoadPassageAsync,
            Scene = (book, chapter) => _settings.BookScenes && _books.FirstOrDefault(b => b.Id == book) is { } b ? SceneOf(_books, b, chapter, card: true) with { Low = true } : null,
            Label = r => Label(r),
            Ago = DevotionAgo,
            Entries = () => _vault.GetDevotions(),
            Save = (r, words, text) => _vault.AddDevotion(DateTime.Today, r, words, text),
            Change = (uid, text) => _vault.SetDevotionText(uid, text),
            Delete = (uid, gone) => _vault.SetDevotionGone(uid, gone),
            Pray = (text, r) => _vault.AddPrayer(text, r),
            IsRead = p => _read.Contains((p.Book, p.Chapter)),
            MarkRead = p => SetRead(p.Book, [p.Chapter], true),
        };
        view.CloseRequested += ShowHome;
        view.OpenVerse += r => OpenWonderVerse(r.Book, r.Chapter, r.Verse);
    }

    /// <summary>What can be read in the quiet time, the most fitting first: the next chapter of the reading plan, where one stopped reading, the verse of the day with what stands around it.</summary>
    List<DevotionView.Passage> DevotionPassages()
    {
        var list = new List<DevotionView.Passage>();
        if (NextOfPlan() is { } next) list.Add(new(L("Leseplan"), $"{BookName(next.Book)} {next.Chapter}", next.Book, next.Chapter));
        if (_vault.GetLastPosition() is { } last && _books.Any(b => b.Id == last.Book) && !list.Any(p => p.Book == last.Book && p.Chapter == last.Chapter))
            list.Add(new(L("Weiterlesen"), $"{BookName(last.Book)} {last.Chapter}", last.Book, last.Chapter));
        if (QuietVerse() is { } day) list.Add(new(L("Vers des Tages"), Label(day), day.Book, day.Chapter, Math.Max(1, day.Verse - 4), day.Verse + 4));
        return list;
    }

    /// <summary>How long ago an entry was; a few days more or less than a year are a year.</summary>
    static string DevotionAgo(DateTime day)
    {
        var years = (int)Math.Round((DateTime.Today - day.Date).TotalDays / 365.25);
        return years < 1 || (DateTime.Today - day.Date).TotalDays < 355 ? Ago(day) : years == 1 ? L("vor einem Jahr") : L("vor {0} Jahren", years);
    }

    /// <summary>The first chapter of the running plan up to today that is not read yet.</summary>
    (string Book, int Chapter)? NextOfPlan()
    {
        if (_books.Count == 0 || Plans.FirstOrDefault(p => p.Id == _settings.PlanId) is not { } plan
            || !DateTime.TryParse(_settings.PlanStart, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var start)) return null;
        var today = ReadingPlans.DayOf(start, DateTime.Today, plan.Days);
        var next = Enumerable.Range(1, today).SelectMany(d => PlanDay(plan, d)).FirstOrDefault(c => !_read.Contains(c));
        return next == default ? null : next;
    }

    async Task<IReadOnlyList<(int Verse, string Text)>> LoadPassageAsync(DevotionView.Passage p)
    {
        if (TranslationBox.SelectedItem is not TranslationInfo t) return [];
        var chapter = await _provider.GetChapterAsync(t.Id, p.Book, p.Chapter);
        return [.. chapter.Verses.Where(v => v.Number >= p.First && v.Number <= p.Last).Select(v => (v.Number, PlainVerse(chapter, v.Number))).Where(v => v.Item2.Length > 0)];
    }

    async Task ShowDevotionJournalAsync()
    {
        await ShowWonderAsync(Wonder.Devotion);
        WonderPane.Devotion.ShowJournal();
    }

    /// <summary>The card on the start page: the invitation, or the verse of today's quiet time, and an earlier entry worth meeting again.</summary>
    void PrepareDevotion()
    {
        Home.Devotion = null;
        if (!HomeLayout.Shows(HomeLeftOut, HomeLayout.Devotion) || DevotionPassages() is not [var passage, ..]) return;
        var all = _vault.GetDevotions();
        var today = all.FirstOrDefault(d => d.Day == DateTime.Today);
        var back = Devotions.LookBack(all, DateTime.Today) is { } old ? $"{DevotionAgo(old.Day)}: {Label(old.Ref)} · {Shorten((old.Text.Length > 0 ? old.Text : old.Words).ReplaceLineEndings(" "), 140)}" : "";
        Home.Devotion = new(passage.Label, today?.Words ?? "", today is null ? "" : Label(today.Ref), today?.Text ?? "", back,
            () => _ = ShowWonderAsync(Wonder.Devotion), all.Count > 0 ? () => _ = ShowDevotionJournalAsync() : null);
    }
}
