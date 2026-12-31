using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Verse context menu (right click) and the verse overview ("Passage Guide"): everything about one verse in one place –
/// your notes, marks and documents, other translations, cross references, original text.
/// </summary>
public partial class MainWindow
{
    const int GuideTab = 15;
    int _guideVersion;

    // ---- right-click menu on a verse ----------------------------------------------------------------------------------

    /// <summary>
    /// The menu of a verse, in groups as in iOS: what is done most (the overview, marking) at the top, then one entry each for copying,
    /// for notes (with remembering the verse) and for the reading path, then "more" and studying. It used to be fifteen entries in a row.
    /// The menu unfolds from the top with its entries sliding in one after the other (MainWindow.PanelKit).
    /// </summary>
    /// <summary>The verse menu shown last (the UI tests look whether it is open).</summary>
    MenuFlyout? _verseMenu;

    void ShowVerseMenu(int verse, Control anchor, WordSpan? word = null)
    {
        var r = new VerseRef(_curBook, _curChapter, verse);
        // a right click on one of several chosen verses works on all of them (copying, documents, lists, reading aloud …);
        // what is about one verse only (its overview, its note, its heading, a cross reference, the original text) stays with the clicked verse
        var verses = MenuVerses(verse);
        var several = verses.Count > 1;
        var place = several ? PlaceOf(verses) : Label(r);
        var menu = _verseMenu = new MenuFlyout();
        static Icon? Sym(string? icon) => icon is null ? null : new Icon { Data = Avalonia.Media.Geometry.Parse(icon), IconSize = 16 };
        MenuItem Make(string text, Action act, bool enabled = true) { var i = new MenuItem { Header = text, IsEnabled = enabled }; i.Click += (_, _) => act(); return i; }
        MenuItem MakeI(string text, string icon, Action act, bool enabled = true) { var i = Make(text, act, enabled); i.Icon = Sym(icon); return i; }
        MenuItem Group(string title, params Control[] children) { var g = new MenuItem { Header = SubHeader(title) }; foreach (var c in children) g.Items.Add(c); return g; }
        MenuItem GroupI(string title, string icon, params Control[] children) { var g = Group(title, children); g.Icon = Sym(icon); return g; }
        void Open(int tab) { SetPanelOpen(true); SideTabs.SelectedIndex = tab; }

        // the word under the pointer comes first: pin it, or look it up
        if (word is { Strongs.Length: > 0 } && !Easy)
        {
            AddWordMenuItems(menu, word);
            menu.Items.Add(new Separator());
        }

        // several verses: the menu says so at the top, so it is clear what the entries below work on
        if (several)
        {
            menu.Items.Add(new MenuItem { Header = L("{0} Verse gewählt: {1}", verses.Count, place), IsEnabled = false });
            menu.Items.Add(new Separator());
        }

        // what is done with a verse most often stays at the top
        var overview = MakeI(L("{0} – Vers-Übersicht", Label(r)), IcoBook, () => { Open(GuideTab); _ = ShowGuideAsync(r); });
        overview.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        menu.Items.Add(overview);
        menu.Items.Add(MakeI(L("Markieren (Farbe wählen) …"), IcoMark, ShowColorFlyout));
        if (!Easy)
        {
            var keyWord = KeywordFromSelection() ?? (word is not null ? NewKeyword(word.Word, word.Strongs) : null);
            menu.Items.Add(MakeI(keyWord is null ? L("Schlüsselwörter …") : L("„{0}“ als Schlüsselwort …", keyWord.Word), IcoKeyword, () => { if (keyWord is null) ShowKeywordList(); else ShowKeywordEditor(keyWord); }));
        }
        foreach (var edit in VerseEditItems(verse)) menu.Items.Add(edit);

        // copying: everything that puts the verse on the clipboard
        var picked = SelectedText().Length > 0 ? SelectedText() : PickedText(anchor);
        var copy = new List<Control>();
        if (picked.Length > 0) copy.Add(MakeI(L("Markierten Text kopieren"), IcoCopy, async () => { if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb) await cb.SetTextAsync(picked); }));
        copy.Add(MakeI(several ? L("Verse mit Stelle kopieren (Strg+Umschalt+C)") : L("Vers mit Stelle kopieren (Strg+Umschalt+C)"), IcoCopy, () => _ = CopyVerseAsync()));
        copy.Add(MakeI(L("Nur die Stelle kopieren (Strg+C)"), IcoHash, () => _ = CopyPlaceAsync()));
        copy.Add(MakeI(L("Link zur Stelle kopieren (öffnet BibleStudy)"), IcoLink, () => _ = CopyLinkAsync()));
        menu.Items.Add(GroupI(L("Kopieren"), IcoCopy, [.. copy]));

        // notes: writing, speaking, remembering the verse, a heading of one's own, joining marks
        var marked = MarkedTextOf(anchor);
        // the note of this verse, never the chapter note the editor may be showing
        var notes = new List<Control> { MakeI(L("Notiz schreiben"), IcoNote, () => { if (_noteRef != r) SelectVerse(verse); Open(2); NoteEditor.Focus(); }) };
        foreach (var v in VoiceMenuItems(r, anchor, Make, Group)) { if (v is MenuItem { Icon: null } vi) vi.Icon = Sym(IcoMic); notes.Add(v); }
        notes.Add(MakeI(L("Merken / nicht mehr merken"), IcoBookmark, ToggleBookmark));
        notes.Add(MakeI(_vault.IsChapterBookmarked(_curBook, _curChapter) ? L("Kapitel nicht mehr merken") : L("Ganzes Kapitel merken"), IcoBookmark, ToggleChapterBookmark));
        if (!Easy) notes.Add(MakeI(HeadingBefore(verse) is null ? L("Überschrift davor einfügen …") : L("Überschrift davor bearbeiten …"), IcoHeading, () => ShowHeadingEditor(r, HeadingBefore(verse), anchor)));
        if (!Easy) foreach (var mergeItem in MarkMergeMenuItems(verse)) { mergeItem.Icon ??= Sym(IcoMerge); notes.Add(mergeItem); }
        if (CommentariesOn) notes.Add(MakeI(L("Kommentar zu diesem Vers"), IcoComment, () => OpenCommentary(r)));
        menu.Items.Add(GroupI(L("Notizen"), IcoNote, [.. notes]));

        // the reading path stays as it was: the quick way onto the path used last, and the menu of all paths
        // (simple mode: no reading paths, no documents, no studying; sharing as an image and reading aloud stay)
        if (Easy)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(MakeI(AppPlatform.IsMobile ? L("Als Bild teilen") : L("Als Bild exportieren"), IcoSend, ExportVerseImage));
            menu.Items.Add(MakeI(several ? L("Diese Verse vorlesen") : L("Vorlesen"), IcoMic, async () => await ToggleSpeakAsync(several ? verses : null)));
            menu.ShowAt(anchor, showAtPointer: true);
            return;
        }
        if (QuickPathItem(verse) is { } quickPath) { quickPath.Icon ??= Sym(IcoPath); menu.Items.Add(quickPath); }
        var paths = PathMenu(verse, anchor);
        paths.Icon ??= Sym(IcoPath);
        menu.Items.Add(paths);
        menu.Items.Add(new Separator());

        // the rest in two groups
        menu.Items.Add(GroupI(several ? L("Mehr mit diesen Versen") : L("Mehr mit diesem Vers"), IcoGrid,
            MakeI(L("Auf dem Beamer zeigen"), IcoEye, () => _ = ProjectAsync(new(_curBook, _curChapter, [.. verses.Order()], CurrentTranslationId))),
            MakeI(L("Zu meinen Folien"), IcoPlus, () => AddVersesToOwnSlides(verses)),
            MakeI(AppPlatform.IsMobile ? L("Als Bild teilen") : L("Als Bild exportieren"), IcoSend, ExportVerseImage),
            MakeI(L("Zum Auswendiglernen"), IcoSchool, () => AddVersesToMemory(verses)),
            MakeI(L("Zur Leseliste"), IcoList, () => AddVersesToQueue(verses)),
            MakeI(L("In neuem Lese-Reiter öffnen"), IcoBook, () => _ = NewReadTabAsync(new VerseRef(_curBook, _curChapter, verses[0])), !AppPlatform.IsMobile),
            MakeI(L("Auf eine Canvas legen …"), CanvasView.IcoCanvas, () => ShowCanvasChoice(verses)),
            MakeI(L("Zum To-do hinzufügen"), IcoPlus, () => AddVersesTodo(verses)),
            new Separator(),
            MakeI(several ? L("Neues Dokument aus den gewählten Versen") : L("Neues Dokument aus diesem Vers"), IcoDoc, () => { Open(KnowledgeTab); NewDocumentFromVerse(); }),
            MakeI(_doc is null ? L("In offenes Dokument einfügen (kein Dokument offen)") : L("In „{0}“ einfügen", Shorten(_doc.Title, 30)), IcoFile,
                () => { Open(KnowledgeTab); InsertIntoDoc(PassageQuoteBlock(verses), null); }, _doc is not null),
            new Separator(),
            MakeI(several ? L("Diese Verse vorlesen") : L("Vorlesen"), IcoMic, async () => await ToggleSpeakAsync(several ? verses : null))));
        var study = new List<Control>
        {
            MakeI(L("Gedankengang zeigen …"), ThoughtView.IcoThought, () => _ = ShowThoughtOfAsync(verses)),
            MakeI(L("Kapitel-Bericht"), IcoDoc, () => _ = ShowChapterReportAsync()),
            MakeI(L("Querverweise"), IcoLink, () => Open(4)),
            MakeI(L("Echos im Grundtext"), IcoSchool, OpenEchoes, SyntaxProvider.IsAvailable(r.Book)),
            MakeI(L("Eigenen Querverweis setzen …"), IcoPlus, () => ShowMyXrefEditor(r, anchor)),
            MakeI(L("Grundtext Wort für Wort"), IcoLanguages, () => { Open(GrundtextTab); _ = ShowGrundtextAsync(r); }),
            MakeI(marked.Length > 0 ? L("Wort erklären: {0}", marked) : L("Wort erklären (erst ein Wort im Text markieren)"), IcoInfo, () => _ = ExplainWordAsync(marked), marked.Length > 0),
        };
        if (TextVariants.IsNewTestament(r.Book)) study.Add(MakeI(L("Lesarten der griechischen Ausgaben"), IcoSchool, () => _ = ShowVariantsAsync(r)));
        menu.Items.Add(GroupI(L("Studium"), IcoSchool, [.. study]));
        menu.ShowAt(anchor, showAtPointer: true);
    }

    // ---- verse overview -----------------------------------------------------------------------------------------------

    TextBlock Eyebrow(string text) => new() { Text = text.ToUpperInvariant(), Classes = { "eyebrow" }, Margin = new(0, 6, 0, 0) };

    TextBlock Muted(string text) => new() { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };

    async Task FillGuideEntitiesAsync(VerseRef r, int version, WrapPanel people, WrapPanel places, WrapPanel keywords)
    {
        void Empty(WrapPanel p, string text) => p.Children.Add(new TextBlock { Text = text, Classes = { "caption" } });
        try
        {
            var all = await _hello.GetChapterLexiconAsync(r.Book, r.Chapter);
            if (version != _guideVersion) return;
            foreach (var (item, verses) in all.Where(x => x.Verses.Contains(r.Verse)).OrderByDescending(x => x.Item.References))
            {
                var it = item;
                var chip = new Button { Content = it.Name, Classes = { "tool" }, Width = double.NaN, Padding = new(10, 0), Margin = new(0, 0, 6, 6) };
                ToolTip.SetTip(chip, L("{0} Erwähnungen · öffnet das Lexikon", it.References));
                chip.Click += (_, _) => { OpenWork(NavGroups.First(g => g.Name == "Bücher"), LexiconTab); _ = ShowLexEntryAsync(it); };
                (it.Kind == "places" ? places : people).Children.Add(chip);
            }
        }
        catch { /* offline: the rest of the page stays */ }
        if (version != _guideVersion) return;
        if (people.Children.Count == 0) Empty(people, L("Keine Personen in diesem Vers."));
        if (places.Children.Count == 0) Empty(places, L("Keine Orte in diesem Vers."));

        // key words: the words of the verse that are marked as key words of the chapter (needs the Strong index of the analysis)
        try
        {
            if (_analyzer is null) { Empty(keywords, L("Für diesen Vers gibt es keine Strong-Daten.")); return; }
            var inVerse = _analyzer.WordsOf(r).Select(w => w.Id).ToHashSet();
            var keys = _analyzer.Keywords(r.Book, r.Chapter).Where(k => inVerse.Contains(k.Id)).Select(k => (k.Id, (string?)$"{k.InChapter}×")).ToList();
            await FillChipsAsync(keywords, keys, L("Keine auffälligen Wörter."));
        }
        catch { /* no key words */ }
    }

    /// <summary>
    /// The verse overview. Everything it showed is still there, but sorted for the eye: the verse itself on top, the five things done most as
    /// round buttons, then one folding card per topic with its count in the header. Cards with nothing in them stay closed and quiet, long
    /// lists show their first entries and "Alle … zeigen".
    /// </summary>
    async Task ShowGuideAsync(VerseRef r)
    {
        var version = ++_guideVersion;
        GuidePanel.Children.Clear();
        if (r.Book == "" || r.Chapter <= 0 || r.Verse <= 0)   // no verse chosen yet (it showed "0:0")
        {
            GuidePanel.Children.Add(PanelHero(L("Vers-Übersicht"), AppPlatform.IsMobile ? L("Tippe im Bibeltext auf einen Vers. Hier erscheint dann alles, was du und die Werkzeuge zu diesem Vers haben.") : L("Klicke im Bibeltext einen Vers an. Hier erscheint dann alles, was du und die Werkzeuge zu diesem Vers haben."), IcoBook));
            return;
        }
        var current = TranslationBox.SelectedItem as TranslationInfo;

        // the verse: its place as a large title, the text as a quotation with a line in the accent color
        var title = new DockPanel { Margin = new(0, 2, 0, 0) };
        if (current is not null)
        {
            var tr = new TextBlock { Text = current.ShortName, Classes = { "caption" }, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var trPill = new Border { Padding = new(8, 2), CornerRadius = new(9), Child = tr, VerticalAlignment = VerticalAlignment.Center };
            trPill.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface2"));
            DockPanel.SetDock(trPill, Dock.Right);
            title.Children.Add(trPill);
        }
        title.Children.Add(new TextBlock { Text = Label(r), Classes = { "h2" }, TextWrapping = TextWrapping.Wrap });
        GuidePanel.Children.Add(title);
        var text = r.Book == _curBook && r.Chapter == _curChapter ? VerseTextOf(r.Verse) : "";
        if (text.Length > 0)
        {
            var bar = new Border { Width = 3, CornerRadius = new(2), Margin = new(0, 2, 12, 2) };
            bar.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccent"));
            var quote = new DockPanel { Children = { bar, new TextBlock { Text = text.Trim(), TextWrapping = TextWrapping.Wrap, FontFamily = ScriptureFont, FontSize = 18, LineHeight = 28 } } };
            DockPanel.SetDock(bar, Dock.Left);
            GuidePanel.Children.Add(quote);
        }

        // the five things done most with a verse
        GuidePanel.Children.Add(new Border
        {
            Margin = new(0, 6, -6, 0),
            Child = ActionRow(
            [
                ActionTile(L("Notiz"), IcoNote, () => { RevealSideTab(2); NoteEditor.Focus(); }, primary: true, tip: L("Notiz schreiben")),
                ActionTile(L("Dokument"), IcoDoc, () => { SideTabs.SelectedIndex = KnowledgeTab; NewDocumentFromVerse(); }, tip: L("Neues Dokument aus diesem Vers")),
                ActionTile(L("Kopieren"), IcoCopy, () => _ = CopyVerseAsync(), tip: L("Vers kopieren")),
                ActionTile(L("Stelle"), IcoHash, () => _ = CopyPlaceAsync(), tip: L("Stelle kopieren")),
                ActionTile(L("Leseliste"), IcoList, () => AddToQueue([r]), tip: L("Zur Leseliste")),
            ]),
        });

        // what you already have
        var mine = new StackPanel { Spacing = 8 };
        if (_vault.GetNotes().FirstOrDefault(n => n.Ref == r) is { } note)
            mine.Children.Add(new DockPanel { Children = { Docked(new Icon { Data = Geo(IcoNote), IconSize = 14, Margin = new(0, 2, 8, 0), VerticalAlignment = VerticalAlignment.Top }, Dock.Left), NoteBody(note.Text) } });
        foreach (var m in _vault.GetMarks(r.Book, r.Chapter).Where(m => m.Covers(r.Verse)))
        {
            var dot = new Border { Width = 10, Height = 10, CornerRadius = new(5), Background = new SolidColorBrush(MarkColor(m.Color)), VerticalAlignment = VerticalAlignment.Top, Margin = new(2, 5, 10, 0) };
            if (ColorName(m.Color) is { Length: > 0 } meaning) ToolTip.SetTip(dot, meaning);
            var body = new TextBlock { TextWrapping = TextWrapping.Wrap };
            body.Inlines!.Add(new Avalonia.Controls.Documents.Run((ColorName(m.Color) is { Length: > 0 } nm ? nm + ": " : "") + (m.WholeVerse ? L("Ganzer Vers") : $"„{Shorten(m.Text, 60)}“")) { FontWeight = FontWeight.Medium });
            if (m.Note.Length > 0) body.Inlines.Add(new Avalonia.Controls.Documents.Run(" – " + Shorten(m.Note.ReplaceLineEndings(" "), 160)));
            if (m.Tags.Count > 0) body.Inlines.Add(new Avalonia.Controls.Documents.Run("  " + string.Join(" ", m.Tags.Select(t => "#" + t))) { Foreground = Res("BsAccent") });
            var row = new DockPanel { Children = { dot, body } };
            DockPanel.SetDock(dot, Dock.Left);
            mine.Children.Add(row);
        }
        foreach (var n in VoiceNotesOf(r)) mine.Children.Add(VoiceRow(n));
        var mineCount = mine.Children.Count;
        if (mineCount == 0) mine.Children.Add(Muted(L("Noch nichts. Rechtsklick auf einen Vers bietet Markieren, Notiz und Dokument an.")));
        var mineSec = Section(L("Deine Notizen und Markierungen"), IcoNote, mine, open: mineCount > 0, key: mineCount > 0 ? "guide-mine" : "guide-mine-empty");
        mineSec.SetCount(mineCount);

        // everything else you wrote that is about this verse (documents, notes on other verses, prayers, own cross references; ranges count)
        var about = OwnSearch.About(_vault, r).Where(h => !(h.Kind == OwnKind.Note && h.Ref == r) && !(h.Kind == OwnKind.Mark && h.Ref == r)).ToList();
        var aboutList = new StackPanel { Spacing = 4 };
        if (about.Count == 0) aboutList.Children.Add(Muted(L("Nichts anderes von dir erwähnt diesen Vers.")));
        else
        {
            ShowFirst(aboutList, about.Take(25).Select(OwnRow).ToList(), 4);
            if (about.Count > 25) aboutList.Children.Add(Muted(L("… und {0} weitere. Das Suchfeld oben (Strg+K) findet alles Eigene.", about.Count - 25)));
        }
        var aboutSec = Section(L("Wo du darüber geschrieben hast"), IcoDoc, aboutList, open: about.Count > 0, key: about.Count > 0 ? "guide-about" : "guide-about-empty");
        aboutSec.SetCount(about.Count);

        var sections = new List<KitSection> { mineSec, aboutSec };
        // the note of the chosen commentary on this verse (only with the commentaries turned on)
        if (CommentariesOn)
        {
            var comment = new StackPanel { Spacing = 6 };
            comment.Children.Add(Muted(L("Lade …")));
            sections.Add(Section(L("Kommentar"), IcoComment, comment, key: "guide-comment"));
            _ = FillGuideCommentaryAsync(r, version, comment);
        }
        // where the verse stands in the papers of the Bible study (the materials folder)
        if (_settings.MaterialsFolder.Length > 0 && Directory.Exists(_settings.MaterialsFolder))
        {
            var found = new StackPanel { Spacing = 2 };
            found.Children.Add(Muted(L("Wird gesucht …")));
            sections.Add(Section(L("In deinen Materialien"), IcoFolder, found, key: "guide-materials"));
            _ = FillGuideMaterialsAsync(r, version, found);
        }
        // other translations
        var compare = new StackPanel { Spacing = 10 };
        compare.Children.Add(Muted(L("Lade …")));
        var compareSec = Section(L("Übersetzungen im Vergleich"), IcoLanguages, compare, key: "guide-compare");
        sections.Add(compareSec);
        // cross references (the star at the right of the header draws them as a star)
        var starBtn = new Button { Classes = { "mini" }, Content = new Icon { Data = Geo(IcoStar), IconSize = 15 } };
        ToolTip.SetTip(starBtn, L("Als Stern zeigen"));
        starBtn.Click += async (_, _) => await ShowXrefStarAsync(r);
        var xrefs = new StackPanel { Spacing = 10 };
        xrefs.Children.Add(Muted(L("Lade …")));
        var xrefSec = Section(L("Querverweise"), IcoLink, xrefs, accessory: starBtn, key: "guide-xrefs");
        sections.Add(xrefSec);

        // people, places and key words of exactly this verse (they fill in when the data is there; what stays empty is left out)
        var people = new WrapPanel(); var places = new WrapPanel(); var keywords = new WrapPanel();
        var inVerse = new StackPanel { Spacing = 4 };
        var blocks = new (string Title, WrapPanel Panel)[] { (L("Personen"), people), (L("Orte"), places), (L("Schlüsselwörter dieses Verses"), keywords) };
        foreach (var (t, p) in blocks) { inVerse.Children.Add(new TextBlock { Text = t, Classes = { "caption" }, FontWeight = FontWeight.SemiBold, Margin = new(0, 4, 0, 2) }); inVerse.Children.Add(p); }
        var entitySec = Section(L("Personen, Orte, Schlüsselwörter"), IcoUsers, inVerse, key: "guide-entities");
        sections.Add(entitySec);

        foreach (var sec in sections) GuidePanel.Children.Add(sec.Root);
        // the original text: a row that leads there
        GuidePanel.Children.Add(Grouped(DisclosureRow(L("Wort für Wort im Grundtext öffnen"), L("Der angeklickte Vers im Original, Wort für Wort mit Bedeutung."), IcoLanguages,
            () => { SideTabs.SelectedIndex = GrundtextTab; _ = ShowGrundtextAsync(r); })));
        Stagger(GuidePanel.Children.Skip(2).OfType<Control>(), 30);

        _ = FillEntitiesAsync();
        async Task FillEntitiesAsync()
        {
            await FillGuideEntitiesAsync(r, version, people, places, keywords);
            if (version != _guideVersion) return;
            // a block with only its "none" line goes; with all empty one quiet line stays
            static bool Empty(WrapPanel p) => p.Children.All(c => c is TextBlock);
            var chips = 0;
            for (var k = 0; k < blocks.Length; k++)
            {
                var empty = Empty(blocks[k].Panel);
                inVerse.Children[k * 2].IsVisible = inVerse.Children[k * 2 + 1].IsVisible = !empty;
                if (!empty) chips += blocks[k].Panel.Children.Count;
            }
            if (chips == 0) inVerse.Children.Add(Muted(L("Keine Personen, Orte oder auffälligen Wörter in diesem Vers.")));
            entitySec.SetCount(chips);
        }

        var compareTask = CompareTranslationsAsync(r, current);
        var xrefTask = GuideXrefsAsync(r, current?.Id ?? "");
        var rows = await compareTask;
        if (version != _guideVersion) return;
        compare.Children.Clear();
        // words that differ from the open translation are colored (only where the texts are alike enough to compare)
        var baseText = "";
        try { if (current is not null) baseText = (await _provider.GetChapterAsync(current.Id, r.Book, r.Chapter)).Verses.FirstOrDefault(x => x.Number == r.Verse)?.Text ?? ""; } catch { /* no highlight */ }
        static string Norm(string w) => new string(w.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        var baseWords = baseText.Split([' ', ' '], StringSplitOptions.RemoveEmptyEntries).Select(Norm).Where(w => w.Length > 0).ToHashSet();
        var marked = false;
        var compareRows = new List<Control>();
        foreach (var (name, verseText) in rows)
        {
            var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
            var tokens = verseText.Split(' ');
            var same = tokens.Count(t => baseWords.Contains(Norm(t)));
            var comparable = baseWords.Count > 0 && same >= Math.Max(2, tokens.Length / 4);
            for (var i = 0; i < tokens.Length; i++)
            {
                var differs = comparable && Norm(tokens[i]).Length > 0 && !baseWords.Contains(Norm(tokens[i]));
                var run = new Avalonia.Controls.Documents.Run(tokens[i] + (i < tokens.Length - 1 ? " " : ""));
                if (differs) { run.Foreground = Res("BsAccent"); run.TextDecorations = TextDecorations.Underline; marked = true; }
                tb.Inlines!.Add(run);
            }
            var label = new TextBlock { Text = name, FontSize = 11, FontWeight = FontWeight.Bold, LetterSpacing = 0.6, Foreground = Res("BsAccent") };
            compareRows.Add(new StackPanel { Spacing = 2, Children = { label, tb } });
        }
        ShowFirst(compare, compareRows, 3);
        compareSec.SetCount(rows.Count);
        if (marked && current is not null) compare.Children.Add(Muted(L("Farbig und unterstrichen: Wörter, die in {0} anders lauten.", current.ShortName)));
        if (rows.Count == 0) compare.Children.Add(Muted(L("Keine weitere Übersetzung erreichbar (offline?).")));
        var xr = await xrefTask;
        if (version != _guideVersion) return;
        xrefs.Children.Clear();
        var xrefRows = new List<Control>();
        foreach (var (x, t) in xr)
        {
            var target = x;
            var head = new Button { Classes = { "ghost" }, Padding = new(0), Content = $"{Label(x.Target)}{(x.EndVerse > x.Target.Verse ? "–" + x.EndVerse : "")}", FontWeight = FontWeight.SemiBold, Foreground = Res("BsAccent") };
            head.Click += (_, _) => FollowXref(target.Target, target.EndVerse);
            AttachHideXrefMenu(head, r, target.Target, target.EndVerse);
            xrefRows.Add(new StackPanel { Spacing = 1, Children = { head, new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Opacity = 0.85, MaxLines = 3, TextTrimming = TextTrimming.WordEllipsis } } });
        }
        ShowFirst(xrefs, xrefRows, 4);
        xrefSec.SetCount(xr.Count);
        if (xr.Count == 0) xrefs.Children.Add(Muted(L("Keine Querverweise gefunden.")));
    }

    /// <summary>Puts the first rows into the panel and a quiet "Alle … zeigen" under them, which brings the rest in (sliding, one after the other).</summary>
    void ShowFirst(Panel into, List<Control> rows, int first)
    {
        foreach (var c in rows.Take(first)) into.Children.Add(c);
        if (rows.Count <= first) return;
        var more = new Button { Classes = { "link" }, Content = L("Alle {0} zeigen", rows.Count), HorizontalAlignment = HorizontalAlignment.Left };
        more.Click += (_, _) =>
        {
            var at = into.Children.IndexOf(more);
            into.Children.Remove(more);
            var rest = rows.Skip(first).ToList();
            for (var k = 0; k < rest.Count; k++) into.Children.Insert(at + k, rest[k]);
            Stagger(rest, 25);
        };
        into.Children.Add(more);
    }

    /// <summary>Same verse in other translations of the same language (local ones first) plus the KJV.</summary>
    async Task<List<(string Name, string Text)>> CompareTranslationsAsync(VerseRef r, TranslationInfo? current)
    {
        var picks = _all.Where(t => t.Id != current?.Id && (t.LanguageName == current?.LanguageName || t.Id == "eng_kjv"))
            .OrderBy(t => (t.Id.StartsWith("local:") || BibleStudy.Core.Storage.OwnTranslationStore.Owns(t.Id) || t.Id.StartsWith("plugin:")) ? 0 : t.Id == "eng_kjv" ? 2 : 1).Take(6).ToList();
        var tasks = picks.Select(async t =>
        {
            try
            {
                var ch = await _provider.GetChapterAsync(t.Id, r.Book, r.Chapter).WaitAsync(TimeSpan.FromSeconds(12));
                var v = ch.Verses.FirstOrDefault(x => x.Number == r.Verse);
                return v is null ? null : ((string Name, string Text)?)(t.ShortName, v.Text.Trim());
            }
            catch { return null; }
        }).ToList();
        return (await Task.WhenAll(tasks)).OfType<(string, string)>().ToList();
    }

    async Task<List<(CrossRef X, string Text)>> GuideXrefsAsync(VerseRef r, string translationId)
    {
        try
        {
            var refs = VisibleXrefs(r, await XrefsOfAsync(r)).Take(8).ToList();
            var texts = await Task.WhenAll(refs.Select(x => VerseTextAsync(translationId, x)));
            return refs.Zip(texts).ToList();
        }
        catch { return []; }
    }
}
