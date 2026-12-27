using Avalonia.Controls;
using Avalonia.Layout;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;

namespace BibleStudy.App;

/// <summary>
/// Bible references in a note ("Joh 3,16", "Röm 8,28-30") become buttons under the editor that jump there; and a verse shows which
/// other notes mention it ("Erwähnt in Notizen zu …"), so a thought can be followed in both directions.
/// </summary>
public partial class MainWindow
{
    static string RangeLabel(Func<VerseRef, string> label, VerseRef r, int end, IReadOnlyList<(int From, int To)>? more = null) =>
        label(r) + (end > r.Verse ? "–" + end : "") + string.Concat((more ?? []).Select(m => "." + m.From + (m.To > m.From ? "–" + m.To : "")));

    Button LinkChip(string text, string tip, VerseRef go, int end = 0, IReadOnlyList<(int From, int To)>? more = null)
    {
        var b = new Button { Content = text, Classes = { "ghost" }, Padding = new(8, 3), Margin = new(0, 0, 6, 4), FontSize = 12.5 };
        ToolTip.SetTip(b, tip);
        b.Click += async (_, _) => await GoToRangeAsync(go, end, more);
        return b;
    }

    /// <summary>Goes to a place and chooses all its verses: "2. Mose 20,8-11" chooses 8 to 11, not only 8; "4. Mose 18,21.24" chooses 21 and 24.</summary>
    async Task GoToRangeAsync(VerseRef first, int end, IReadOnlyList<(int From, int To)>? more = null)
    {
        await GoToAsync(first.Book, first.Chapter, first.Verse);
        if (end <= first.Verse && more is not { Count: > 0 } || _curBook != first.Book || _curChapter != first.Chapter) return;
        _selVerses.Clear();
        foreach (var n in _verseBoxes.Keys.Where(n => InRanges(n, first, end, more))) _selVerses.Add(n);
        if (_selVerses.Count == 0) _selVerses.Add(first.Verse);
        if (_selVerses.Count < 2) return;
        _anchorVerse = first.Verse;
        FinishVerseChoice(first.Verse);   // the side panel shows the first verse, as before
    }

    /// <summary>Opens a typed passage with all its verses chosen ("Joh 3,16-18"), as a link to it does; a range into a later chapter up to the end of its first one.</summary>
    Task GoToPassageAsync(PassageRef p) =>
        p.FromVerse is int from ? GoToRangeAsync(new VerseRef(p.Book, p.Chapter, from), p.ToChapter is null ? p.ToVerse ?? from : 999) : GoToAsync(p.Book, p.Chapter);

    /// <summary>The passage as it is named: "Johannes 3:16–18", "Psalmen 23", "Matthäus 5–7".</summary>
    string PassageName(PassageRef p) => p.FromVerse is int from
        ? RangeLabel(Label, new VerseRef(p.Book, p.Chapter, from), p.ToChapter is null ? p.ToVerse ?? from : 0) + (p.ToChapter is int c ? $"–{c}:{p.ToVerse}" : "")
        : $"{BookName(p.Book)} {p.Chapter}" + (p.ToChapter is int last ? "–" + last : "");

    /// <summary>True for a verse from the first to the last one, or in one of the further ranges of a list.</summary>
    static bool InRanges(int verse, VerseRef first, int end, IReadOnlyList<(int From, int To)>? more) =>
        verse >= first.Verse && verse <= Math.Max(first.Verse, end) || more?.Any(m => verse >= m.From && verse <= m.To) == true;

    static TextBlock LinkCaption(string text) => new() { Text = text, Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 4) };

    void ShowNoteLinks(bool backlinks)
    {
        // what this note points to
        NoteLinksPanel.Children.Clear();
        var seen = new HashSet<string>();
        foreach (var (_, _, first, end, more) in DocumentLinks.LinkPieces(NoteEditor.Text ?? ""))
        {
            var label = RangeLabel(Label, first, end, more);
            if (first == _noteRef && more.Count == 0 || !seen.Add(label)) continue;
            if (NoteLinksPanel.Children.Count == 0) NoteLinksPanel.Children.Add(LinkCaption(L("Verweist auf:")));
            NoteLinksPanel.Children.Add(LinkChip("→ " + label, L("Zu dieser Stelle springen"), first, end, more));
            if (seen.Count >= 30) break;
        }
        NoteLinksPanel.IsVisible = NoteLinksPanel.Children.Count > 0;
        if (!backlinks) return;

        // which other notes mention this verse
        NoteBacklinksPanel.Children.Clear();
        if (_noteRef is { } me && _vault is not null)
        {
            foreach (var n in _vault.GetNotes())
            {
                if (n.Ref == me) continue;
                if (!BibleStudy.Core.Storage.OwnSearch.Mentions(n.Text, me)) continue;
                if (NoteBacklinksPanel.Children.Count == 0) NoteBacklinksPanel.Children.Add(LinkCaption(L("Erwähnt in Notizen zu:")));
                NoteBacklinksPanel.Children.Add(LinkChip("← " + Label(n.Ref), Shorten(n.Text.ReplaceLineEndings(" ").Trim(), 200), n.Ref));
            }
        }
        NoteBacklinksPanel.IsVisible = NoteBacklinksPanel.Children.Count > 0;
    }
}
