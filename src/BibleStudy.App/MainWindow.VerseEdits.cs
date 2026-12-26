using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Single verses of a Bible in one's own words (<see cref="VerseEditStore"/>): writing them, the sign beside the verse number, changing between them and
/// the original, the list of all of them, and the question when a file brings changed verses along.
/// </summary>
public partial class MainWindow
{
    const string IcoEditVerse = "M12 20h9 M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4Z";
    const string IcoSwap = "M7 4 3 8l4 4 M3 8h14 M17 12l4 4-4 4 M21 16H7";

    /// <summary>Beside the number of a changed verse: in the accent colour while the new words are shown, pale while the original is.</summary>
    const string ChangedSign = "≠";

    readonly VerseEditStore _edits;

    static string ChangedTip(VerseChange c) => c.Shown ? L("Dieser Vers ist geändert. Original: {0}", c.Original) : L("Du siehst das Original. Geändert: {0}", c.Text);

    // ---- the menu of a verse ------------------------------------------------------------------------------------------------------

    /// <summary>For each Bible that stands side by side: change the verse, and show the other of the two versions.</summary>
    IEnumerable<MenuItem> VerseEditItems(int verse)
    {
        var columns = _diffCols.Where((c, i) => c.C is not null && !IsForeign(i)).ToList();
        return columns.SelectMany(c => VerseEditItems(new VerseRef(_curBook, _curChapter, verse), c.T, c.C, columns.Count > 1));
    }

    IEnumerable<MenuItem> VerseEditItems(VerseRef r, TranslationInfo t, Chapter? chapter, bool named)
    {
        if (chapter?.Verses.FirstOrDefault(v => v.Number == r.Verse) is not { } verse) yield break;
        MenuItem Item(string text, string icon, Action act)
        {
            var i = new MenuItem { Header = named ? $"{text} ({t.ShortName})" : text, Icon = new Icon { Data = Geometry.Parse(icon), IconSize = 16 } };
            i.Click += (_, _) => act();
            return i;
        }
        if (verse.Change is { } change)
            yield return Item(change.Shown ? L("Original anzeigen") : L("Geänderten Vers anzeigen"), IcoSwap, () => _ = SaveVerseEditAsync(t.Id, change with { Shown = !change.Shown }));
        if (Easy) yield break;
        if (OwnTranslationStore.Owns(t.Id)) yield return Item(L("Vers ändern …"), IcoEditVerse, () => _ = ShowTranslateAsync(r));
        else yield return Item(L("Vers ändern …"), IcoEditVerse, () => _ = EditVerseAsync(t, r, verse));
    }

    // ---- changing -----------------------------------------------------------------------------------------------------------------

    /// <summary>The window in which a verse is worded anew; the original stands above it.</summary>
    async Task EditVerseAsync(TranslationInfo t, VerseRef r, Verse verse)
    {
        var had = verse.Change;
        var original = had?.Original ?? verse.Text;
        var win = new Window { Title = L("{0} ändern", Label(r)), Width = 560, SizeToContent = SizeToContent.Height, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var text = new TextBox { Text = had?.Text ?? original, TextWrapping = TextWrapping.Wrap, FontFamily = ScriptureFont, FontSize = 19, MinHeight = 96, Padding = new(14, 12), MaxLength = OwnTranslationStore.MaxText, VerticalContentAlignment = VerticalAlignment.Top };
        AutomationProperties.SetName(text, L("Dein Wortlaut"));
        var note = new TextBox { Text = had?.Note ?? "", PlaceholderText = L("Anmerkung, zum Beispiel warum (steht als Fußnote im Text)"), TextWrapping = TextWrapping.Wrap, MaxLength = OwnTranslationStore.MaxNote };
        AutomationProperties.SetName(note, L("Anmerkung"));
        var save = new Button { Classes = { "primary" }, Content = L("Speichern") };
        var cancel = new Button { Content = L("Abbrechen") };
        var back = new Button { Classes = { "ghost" }, Content = L("Änderung löschen"), IsVisible = had is not null };
        VerseChange? result = null;
        void Save() { result = new VerseChange(r, original, text.Text ?? "", note.Text ?? "", true); win.Close(); }
        save.Click += (_, _) => Save();
        cancel.Click += (_, _) => win.Close();
        back.Click += (_, _) => { result = new VerseChange(r, original, "", "", false); win.Close(); };
        void Fits() => save.IsEnabled = !string.IsNullOrWhiteSpace(text.Text);
        text.TextChanged += (_, _) => Fits();
        text.AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Key.Enter && save.IsEnabled) { e.Handled = true; Save(); } }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        win.Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new(22), Spacing = 14,
                Children =
                {
                    new TextBlock { Text = L("{0} ändern", Label(r)), FontSize = 18, FontWeight = FontWeight.SemiBold },
                    new StackPanel { Spacing = 4, Children = { new TextBlock { Text = L("Original ({0})", t.Name), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap }, new SelectableTextBlock { Text = original, FontFamily = ScriptureFont, FontSize = 17, LineHeight = 25, TextWrapping = TextWrapping.Wrap } } },
                    new StackPanel { Spacing = 4, Children = { new TextBlock { Text = L("Dein Wortlaut"), Classes = { "caption" } }, text } },
                    note,
                    new TextBlock { Text = L("Das Original bleibt erhalten. Im Menü des Verses wechselst du zwischen beiden."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
                    new ButtonRow { Children = { save, cancel, back } },
                },
            },
        };
        win.Opened += (_, _) => { text.Focus(); text.CaretIndex = text.Text?.Length ?? 0; };
        await ShowModalAsync(win);
        if (result is not null) await SaveVerseEditAsync(t.Id, result);
    }

    async Task SaveVerseEditAsync(string translation, VerseChange change)
    {
        try { if (_edits.Save(translation, change)) await VerseEditsChangedAsync([(translation, change.Ref)]); }
        catch (Microsoft.Data.Sqlite.SqliteException ex) { ErrorLog.Write(ex); Notify(L("Nicht gespeichert: {0}", ex.Message), ""); }
    }

    /// <summary>Verses read differently now: the search and the marks follow the words, and the page is drawn again when one of these Bibles is on it.</summary>
    async Task VerseEditsChangedAsync(IReadOnlyCollection<(string Translation, VerseRef Ref)> changed)
    {
        foreach (var group in changed.GroupBy(c => c.Translation, c => c.Ref))
        {
            var refs = group.ToHashSet();
            await Task.Run(() => { foreach (var r in refs) if (_edits.TextNow(group.Key, r) is { } now) _store.UpdateVerse(group.Key, r, now); });
            ForgetTexts(group.Key, numbers: false);
            await RealignMarksAsync(group.Key, refs);
        }
        if (_diffCols.Any(c => changed.Any(x => x.Translation == c.T.Id))) await RedrawChapterAsync();
    }

    void MergeVerseEdits(Dictionary<string, string> theirs)
    {
        if (_edits.Merge(theirs) is { Count: > 0 } taken) _ = VerseEditsChangedAsync(taken);
    }

    // ---- all of them, and those that a file brings ------------------------------------------------------------------------------------

    /// <summary>The changed verses of the Bible being read, with a tick for each: which version is shown.</summary>
    async Task ShowVerseEditsAsync()
    {
        if (TranslationBox.SelectedItem is not TranslationInfo t) return;
        var changes = _edits.Of(t.Id);
        if (changes.Count == 0) { Notify(L("Noch keine geänderten Verse"), L("Öffne das Menü eines Verses und wähle „Vers ändern …“.")); return; }
        if (await ReviewChangesAsync(L("Geänderte Verse"), L("In „{0}“ hast du Verse geändert: {1}. Mit Häkchen siehst du deinen Wortlaut, ohne das Original.", t.Name, changes.Count), changes.Select(c => (c, c.Shown, (string?)null)).ToList()) is not { } shown) return;
        var switched = changes.Where(c => c.Shown != shown.Contains(c.Ref)).ToList();
        foreach (var c in switched) _edits.Save(t.Id, c with { Shown = !c.Shown });
        if (switched.Count > 0) await VerseEditsChangedAsync([.. switched.Select(c => (t.Id, c.Ref))]);
    }

    /// <summary>
    /// A file brought changed verses along: the person sees the original and the change of each and ticks what is to be shown. The others are kept
    /// as well (the original is shown, the sign says there is a change). An own change of the same verse is replaced only when the other is ticked.
    /// </summary>
    async Task TakeChangesAsync(string id, ParsedBible bible, bool ask)
    {
        var mine = _edits.Of(id).ToDictionary(c => c.Ref);
        bool Differs(VerseChange c) => mine.TryGetValue(c.Ref, out var own) && own.Text != c.Text;
        var changes = bible.Changes!.Where(c => !mine.TryGetValue(c.Ref, out var own) || Differs(c)).ToList();
        if (changes.Count == 0) return;   // the own copy read again
        HashSet<VerseRef> shown = [];
        if (ask) shown = await ReviewChangesAsync(L("Diese Bibel enthält geänderte Verse"),
            L("In „{0}“ wurden Verse geändert: {1}. Mit Häkchen liest du die Änderung, ohne das Original. Beides bleibt erhalten, du kannst später bei jedem Vers wechseln.", bible.Name, changes.Count),
            changes.Select(c => (c, !Differs(c), Differs(c) ? mine[c.Ref].Text : null)).ToList()) ?? [];
        await Task.Run(() =>
        {
            foreach (var c in changes) if (shown.Contains(c.Ref) || !Differs(c)) _edits.Save(id, c with { Shown = shown.Contains(c.Ref) });
        });
        await RealignMarksAsync(id, changes.Select(c => c.Ref).ToHashSet());
    }

    /// <summary>Original and change of each verse one below the other; gives the ticked verses, null when the window was closed without an answer.</summary>
    async Task<HashSet<VerseRef>?> ReviewChangesAsync(string title, string text, IReadOnlyList<(VerseChange Change, bool Tick, string? Mine)> changes)
    {
        const int MaxRows = 300;
        var win = new Window { Title = title, Width = 720, Height = 640, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var ticks = new List<(CheckBox Box, VerseRef Ref)>();
        var list = new StackPanel { Spacing = 12 };
        foreach (var (c, tick, mine) in changes.Take(MaxRows))
        {
            var box = new CheckBox { IsChecked = tick, Content = new TextBlock { Text = Label(c.Ref), FontWeight = FontWeight.SemiBold } };
            ticks.Add((box, c.Ref));
            var card = new StackPanel { Spacing = 6, Children = { box, Version(L("Original"), c.Original, c.Text, true), Version(L("Geändert"), c.Text, c.Original, false) } };
            if (mine is not null) card.Children.Add(Version(L("Deine eigene Änderung (bleibt ohne Häkchen)"), mine, c.Original, false));
            if (c.Note.Length > 0) card.Children.Add(new TextBlock { Text = L("Anmerkung") + ": " + c.Note, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
            list.Children.Add(new Border { Background = Res("BsCard"), CornerRadius = new(14), Padding = new(16, 12), Child = card });
        }
        if (changes.Count > MaxRows) list.Children.Add(Muted(L("Unten stehen die ersten {0}.", MaxRows)));
        HashSet<VerseRef>? result = null;
        var ok = new Button { Classes = { "primary" }, Content = L("Übernehmen") };
        var all = new Button { Content = L("Alle Änderungen") }; var none = new Button { Content = L("Nur Originale") };
        all.Click += (_, _) => { foreach (var (box, _) in ticks) box.IsChecked = true; };
        none.Click += (_, _) => { foreach (var (box, _) in ticks) box.IsChecked = false; };
        ok.Click += (_, _) =>
        {
            // beyond the rows drawn: as they were offered
            result = [.. ticks.Where(x => x.Box.IsChecked == true).Select(x => x.Ref), .. changes.Skip(MaxRows).Where(x => x.Tick).Select(x => x.Change.Ref)];
            win.Close();
        };
        var head = new StackPanel { Spacing = 6, Margin = new(0, 0, 0, 14), Children = { new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap }, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap } } };
        var buttons = new ButtonRow { Margin = new(0, 14, 0, 0), Children = { ok, all, none } };
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(buttons, Dock.Bottom);
        win.Content = new DockPanel { Margin = new(22), Children = { head, buttons, new ScrollViewer { Content = list } } };
        await ShowModalAsync(win);
        return result;

        // one of the two versions; the words the other does not have stand out
        StackPanel Version(string name, string words, string other, bool old)
        {
            var block = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, FontFamily = ScriptureFont, FontSize = 16, LineHeight = 23 };
            var at = 0;
            void Piece(int to, bool differs)
            {
                if (to <= at) return;
                var run = new Run(words[at..to]);
                if (differs) { run.FontWeight = FontWeight.SemiBold; if (!old) run.Foreground = Res("BsAccent"); }
                block.Inlines!.Add(run); at = to;
            }
            foreach (var (start, end) in WordDiff.Differing(other, words)) { Piece(start, false); Piece(end, true); }
            Piece(words.Length, false);
            return new StackPanel { Spacing = 1, Children = { new TextBlock { Text = name, Classes = { "caption" } }, block } };
        }
    }
}
