using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;

namespace BibleStudy.App;

/// <summary>
/// Finding the commentaries. They sat only behind "Books" → "Commentaries" and came after a restart, so someone who had turned them
/// on could look for them in vain. Now they come at once, the verse overview shows the note on the clicked verse, a right click on a
/// verse offers "Commentary on this verse", and Ctrl+K knows "Commentaries".
/// </summary>
public partial class MainWindow
{
    /// <summary>The setting in "Appearance": the commentaries come and go at once (the "Books" tab is built anew with or without them).</summary>
    void ApplyCommentariesSetting(bool on)
    {
        CommentariesOn = on;
        NavGroups = MakeNavGroups();
        if (_windows.TryGetValue("group:Bücher", out var books)) { if (books.Win is not null) books.Win.Close(); else Restore(books); }
        _shownCommentary = null;
        if (_settings.CommentaryInText != "") _ = RedrawChapterAsync();
        if (on) ShowUndoToast(L("Kommentare sind an. Du findest sie in der Leiste unter „Bücher“, in der Vers-Übersicht und mit Rechtsklick auf einen Vers."), () => { OpenCommentary(null); return Task.CompletedTask; }, L("Kommentare öffnen"));
        else StatusText.Text = L("Kommentare sind aus.");
    }

    /// <summary>Opens the commentaries at the current chapter; with a verse that verse is chosen first, so its note is marked.</summary>
    void OpenCommentary(VerseRef? r)
    {
        if (!CommentariesOn) return;
        if (r is { } v && v.Book == _curBook && v.Chapter == _curChapter) SelectVerse(v.Verse);
        if (NavGroups.FirstOrDefault(g => g.Name == "Bücher") is { } books) OpenWork(books, CommentaryTab);
    }

    /// <summary>A note of a commentary on a chapter: its verses (0–0 the introduction), the end cut at the last verse of the chapter.</summary>
    sealed record ChapterComment(CommentaryInfo C, int From, int To, string Text);

    /// <summary>
    /// The notes of ALL commentaries read in on a chapter, the chosen one first. (Only the chosen one was asked: someone who read in five volumes
    /// saw only the notes of the last one.)
    /// </summary>
    async Task<List<ChapterComment>> ChapterCommentsAsync(string book, int chapter, int lastVerse)
    {
        if (_commentaries.Count == 0) _commentaries = await Task.Run(() => _ownCommentaries.List());
        var all = _commentaries; var chosen = _settings.Commentary;
        return await Task.Run(() =>
        {
            var list = new List<ChapterComment>();
            foreach (var c in all.OrderBy(c => c.Id == chosen ? 0 : 1))
            {
                if (!_ownCommentaries.Books(c.Id).Contains(book) || _ownCommentaries.GetChapter(c.Id, book, chapter) is not { } ch) continue;
                if (ch.Introduction.Length > 0) list.Add(new(c, 0, 0, ch.Introduction));
                for (var i = 0; i < ch.Notes.Count; i++)
                {
                    var (from, to) = ch.Ranges is { } rs && i < rs.Count ? rs[i] : (ch.Notes[i].Verse, ch.Notes[i].Verse);
                    if (lastVerse > 0) to = Math.Min(to, Math.Max(from, lastVerse));
                    list.Add(new(c, from, to, ch.Notes[i].Text));
                }
            }
            return list;
        });
    }

    /// <summary>Opens the commentaries tab with this commentary chosen, at the verse.</summary>
    void OpenCommentaryOf(CommentaryInfo c, VerseRef r)
    {
        _settings.Commentary = c.Id; SaveSettings();
        LoadCommentaryList(c.Id);
        _shownCommentary = null;
        OpenCommentary(r);
        if (TabActive(CommentaryTab)) _ = ShowCommentaryAsync();
    }

    /// <summary>The part of the verse overview with the notes of all commentaries on this verse.</summary>
    async Task FillGuideCommentaryAsync(VerseRef r, int version, StackPanel into)
    {
        try
        {
            if (_commentaries.Count == 0) _commentaries = await Task.Run(() => _ownCommentaries.List());
            if (version != _guideVersion) return;
            if (_commentaries.Count == 0)
            {
                into.Children.Clear();
                into.Children.Add(Muted(L("Noch kein Kommentar eingelesen.")));
                var import = new Button { Content = L("Eigenen Kommentar einlesen …"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 4, 0, 0) };
                import.Click += async (_, _) => await ImportCommentaryAsync();
                into.Children.Add(import);
                return;
            }
            var last = r.Book == _curBook && r.Chapter == _curChapter && _verseBoxes.Count > 0 ? _verseBoxes.Keys.Max() : 0;
            var notes = await ChapterCommentsAsync(r.Book, r.Chapter, last);
            if (version != _guideVersion) return;
            into.Children.Clear();
            Button Open(CommentaryInfo c)
            {
                var b = new Button { Content = new TextBlock { Text = _commentaries.Count > 1 ? L("In {0} weiterlesen", c.Name) : L("Ganzen Kommentar öffnen"), TextWrapping = TextWrapping.Wrap }, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 4, 0, 0) };
                b.Click += (_, _) => OpenCommentaryOf(c, r);
                return b;
            }
            var verseNotes = notes.Where(n => n.From > 0 && n.From <= r.Verse && r.Verse <= n.To).ToList();
            if (notes.Count == 0)
            {
                into.Children.Add(Muted(_commentaries.Count > 1
                    ? L("Deine Kommentare haben zu {0} {1} keine Anmerkungen.", BookName(r.Book), r.Chapter)
                    : L("{0} hat zu {1} {2} keine Anmerkungen.", _commentaries[0].Name, BookName(r.Book), r.Chapter)));
                return;
            }
            if (verseNotes.Count > 0)
            {
                foreach (var group in verseNotes.GroupBy(n => n.C.Id))
                {
                    var c = group.First().C;
                    foreach (var n in group)
                    {
                        var text = n.Text.Trim();
                        // in a long section the part about this verse comes first, when the note names it
                        var paras = text.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                        var at = n.From != n.To ? paras.FindIndex(x => CommentaryRanges.Mentions(x, r.Chapter, r.Verse, c.Id == "john-calvin")) : -1;
                        var shown = string.Join("\n\n", (at > 0 ? paras.Skip(at) : paras).Take(3));
                        if (shown.Length > 900) shown = shown[..900].TrimEnd() + " …";
                        into.Children.Add(new TextBlock { Text = c.Name + " · " + CommentaryRanges.Label(n.From, n.To), Classes = { "caption" }, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new(0, 4, 0, 0) });
                        into.Children.Add(new SelectableTextBlock { Text = shown, TextWrapping = TextWrapping.Wrap, LineHeight = 21 });
                    }
                    into.Children.Add(Open(c));
                }
                return;
            }
            // none on this verse: what the commentaries do say on this chapter, short, so that the panel does not stay empty (a commentary such as
            // the Ellen White comments speaks of a few verses of a chapter only); a tap on a verse number goes to that verse
            into.Children.Add(Muted(_commentaries.Count > 1
                ? L("Zu Vers {0} hat keiner deiner Kommentare eine eigene Anmerkung.", r.Verse)
                : L("Zu Vers {0} hat {1} keine eigene Anmerkung.", r.Verse, _commentaries[0].Name)));
            into.Children.Add(Muted(L("In Kapitel {0}:", r.Chapter)));
            var here = r.Book == _curBook && r.Chapter == _curChapter;
            foreach (var n in notes.Where(n => n.From > 0).Take(4))
            {
                var from = n.From;
                var go = new Button { Classes = { "ghost" }, Padding = new(0), Content = CommentaryRanges.Label(n.From, n.To) + (_commentaries.Count > 1 ? " · " + n.C.Name : ""), FontWeight = FontWeight.SemiBold, Foreground = Res("BsAccent"), HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = here };
                go.Click += (_, _) => SelectVerse(from);
                var gist = Gist(n.Text, 220);
                into.Children.Add(new StackPanel { Margin = new(0, 2, 0, 0), Children = { go, new SelectableTextBlock { Text = gist, TextWrapping = TextWrapping.Wrap, LineHeight = 20 } } });
            }
            var more = notes.Count(n => n.From > 0) - 4;
            if (more > 0) into.Children.Add(Muted(L("… und {0} weitere.", more)));
            into.Children.Add(Open(notes[0].C));
        }
        catch (Exception ex)
        {
            if (version != _guideVersion) return;
            into.Children.Clear();
            into.Children.Add(Muted(L("Kommentar nicht verfügbar: ") + NetError.Describe(ex)));
        }
    }

    /// <summary>A note on one line, without the verse numbers it begins with ("8. ", "1-3. "), cut after <paramref name="max"/> letters.</summary>
    static string Gist(string text, int max)
    {
        var gist = System.Text.RegularExpressions.Regex.Replace(text.Trim().Replace('\n', ' '), @"^\d{1,3}(?:\s*[-–,]\s*\d{1,3})*\.\s*", "");
        return gist.Length > max ? gist[..max].TrimEnd() + " …" : gist;
    }

    // ---- in the reading text -------------------------------------------------------------------------------------------

    bool InlineCommentsOn => CommentariesOn && _settings.CommentaryInText is "Verse" or "End";

    /// <summary>The notes of the chapter being drawn, for the reading text (empty when they are not wanted there).</summary>
    List<ChapterComment> _inlineComments = [];

    async Task LoadInlineCommentsAsync(string book, int chapter, int lastVerse)
    {
        _inlineComments = [];
        if (!InlineCommentsOn) return;
        try { _inlineComments = await ChapterCommentsAsync(book, chapter, lastVerse); }
        catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { /* no commentary in the text then; the side panel says why */ }
    }

    /// <summary>Under a verse: the notes that end at it (a note on 1–3 stands under verse 3, after what it speaks of, as the bars of the reading paths).</summary>
    IEnumerable<Control> InlineCommentsUnder(int verse, bool isLast)
    {
        if (_settings.CommentaryInText != "Verse") yield break;
        foreach (var n in _inlineComments)
            if (n.From > 0 && (n.To == verse || isLast && n.To > verse)) yield return InlineCommentCard(n, true);
    }

    /// <summary>Before the first verse: the introductions of the chapter (in both ways).</summary>
    IEnumerable<Control> InlineCommentIntros() => _inlineComments.Where(n => n.From == 0).Select(n => InlineCommentCard(n, false));

    /// <summary>After the last verse: all the notes of the chapter (the way "at the end of the chapter").</summary>
    Control? InlineCommentsAtEnd()
    {
        if (_settings.CommentaryInText != "End" || !_inlineComments.Any(n => n.From > 0)) return null;
        var block = new StackPanel { Spacing = 0, Margin = new(0, 24, 0, 0) };
        var head = new TextBlock { Text = L("Kommentare zu Kapitel {0}", _curChapter).ToUpperInvariant(), FontSize = 13, FontWeight = FontWeight.SemiBold, LetterSpacing = 2, Margin = new(_phone ? 6 : 30, 0, 0, 8) };
        head.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        block.Children.Add(head);
        foreach (var n in _inlineComments.Where(n => n.From > 0)) block.Children.Add(InlineCommentCard(n, true));
        return block;
    }

    /// <summary>
    /// One note in the reading text: a quiet card with the commentary and the verses above, the text below. A long note shows its beginning and opens with
    /// "Weiterlesen"; the verses go to the verse.
    /// </summary>
    Control InlineCommentCard(ChapterComment n, bool showVerses)
    {
        const int Short = 700;
        var full = n.Text.Trim();
        var cut = full.Length > Short + 150;
        var body = new SelectableTextBlock { Text = cut ? full[..Short].TrimEnd() + " …" : full, TextWrapping = TextWrapping.Wrap, FontSize = 15, LineHeight = 23 };
        var head = new WrapPanel();
        var name = new TextBlock { Text = n.C.Name, FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 0) };
        name.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        head.Children.Add(name);
        if (showVerses)
        {
            var from = n.From;
            var go = new Button { Classes = { "ghost" }, Padding = new(4, 0), Content = CommentaryRanges.Label(n.From, n.To), FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Res("BsAccent") };
            go.Click += (_, _) => { SelectVerse(from); ScrollToVerse(from); };
            head.Children.Add(go);
        }
        var stack = new StackPanel { Spacing = 4, Children = { head, body } };
        if (cut)
        {
            var more = new Button { Classes = { "ghost" }, Padding = new(0), Content = L("Weiterlesen"), FontSize = 13, Foreground = Res("BsAccent"), HorizontalAlignment = HorizontalAlignment.Left };
            more.Click += (_, _) =>
            {
                var open = body.Text!.EndsWith(" …", StringComparison.Ordinal);
                body.Text = open ? full : full[..Short].TrimEnd() + " …";
                more.Content = open ? L("Weniger") : L("Weiterlesen");
            };
            stack.Children.Add(more);
        }
        var card = new Border { Child = stack, Padding = new(14, 10), CornerRadius = new(10), BorderThickness = new(3, 0, 0, 0), Margin = new(_phone ? 6 : 30, 2, 8, 12) };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface2"));
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsAccent"));
        return card;
    }
}
