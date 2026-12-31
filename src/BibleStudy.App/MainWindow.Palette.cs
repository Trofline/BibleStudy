using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// The command palette (Ctrl+K, or a click into "Gehe zu …"): passages, books, commands, documents, notes, prayers, Strong's numbers, and
/// "search the text". Results appear as you type; arrow keys and Enter pick one. Empty, it shows what was used last and all commands.
/// How it looks and moves: <see cref="CommandPalette"/>.
/// </summary>
public partial class MainWindow
{
    CommandPalette _palette = null!;
    int _paletteVersion;

    void InitPalette()
    {
        _palette = new CommandPalette(this);
        _palette.Box.PlaceholderText = L("Stelle, Befehl, Notiz oder Wort …");
        _palette.Asked += () => _ = RefreshPaletteAsync();
        _palette.Chosen += async (item, text) =>
        {
            if (item is null) { await QuickJumpAsync(text); return; }
            RememberPalette(item);
            await item.Run();
        };
        Deactivated += (_, _) => { if (!AppPlatform.IsMobile) _palette.IsOpen = false; };   // switching to another program closes it
        // the field in the top bar is only the way in: the typing happens in the palette
        QuickJumpBox.IsReadOnly = true; QuickJumpBox.Focusable = false; QuickJumpBox.Cursor = new Cursor(StandardCursorType.Hand);
        QuickJumpPill.Cursor = new Cursor(StandardCursorType.Hand);
        QuickJumpPill.Act = () => OpenPalette();
        QuickJumpPill.AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs e) => { e.Handled = true; OpenPalette(); }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    void OpenPalette()
    {
        if (IsPhone) _palette.SetHints(); else _palette.SetHints(("↑ ↓", L("wählen")), ("Enter", L("öffnen")), ("Esc", L("schließen")));
        _palette.IsOpen = true;
    }

    /// <summary>The commands used last stand first the next time (at most six, the newest at the top).</summary>
    void RememberPalette(PaletteItem item)
    {
        if (item.Id is not { } id) return;
        _settings.PaletteRecent.Remove(id);
        _settings.PaletteRecent.Insert(0, id);
        if (_settings.PaletteRecent.Count > 6) _settings.PaletteRecent.RemoveRange(6, _settings.PaletteRecent.Count - 6);
        SaveSettings();
    }

    const string IcoScreen = "M3 4h18v12H3z M8 21l4-5 4 5";
    const string IcoCommand = "M13 2L3 14h9l-1 8 10-12h-9z", IcoPassage = "M2 3h6a4 4 0 0 1 4 4v14a3 3 0 0 0-3-3H2z M22 3h-6a4 4 0 0 0-4 4v14a3 3 0 0 1 3-3h7z",
        IcoFind = "M11 4a7 7 0 1 0 0 14a7 7 0 1 0 0-14z M20.5 20.5l-4.6-4.6", IcoPerson = "M12 4a4 4 0 1 0 0 8a4 4 0 1 0 0-8z M4 21a8 8 0 0 1 16 0",
        IcoPlace = "M20 10c0 6-8 12-8 12s-8-6-8-12a8 8 0 0 1 16 0z M9 10a3 3 0 1 0 6 0a3 3 0 1 0-6 0z", IcoPlug = "M9 2v6 M15 2v6 M6 8h12v4a6 6 0 0 1-12 0z M12 18v4";

    /// <summary>All commands: those made for the palette, and every action of the shortcut table that is not among them (each with its shortcut).</summary>
    List<PaletteItem> AllCommands()
    {
        var keys = _keyActions.GroupBy(a => a.Label).ToDictionary(g => g.Key, g => g.First());
        string? Keys(string title) => !IsPhone && keys.TryGetValue(title, out var a) && GestureOf(a) is { Length: > 0 } g ? Pretty(g) : null;
        var list = Commands().Select(c => c with { Keys = Keys(c.Title), Id = c.Id ?? c.Title }).ToList();
        if (!IsPhone)
        {
            var there = list.Select(c => c.Title).ToHashSet();
            var kind = L("Befehl");
            // (the plugins stay at the end)
            var at = list.FindIndex(c => c.Kind != kind); if (at < 0) at = list.Count;
            list.InsertRange(at, _keyActions.Where(a => a.Id is not ("quickjump" or "tabnext" or "tabprev" or "bringforward") && !there.Contains(a.Label))
                .Select(a => new PaletteItem(kind, a.Label, "", a.Run, IcoCommand, Keys(a.Label), a.Label)));
        }
        return list;
    }

    IEnumerable<PaletteItem> Commands()
    {
        PaletteItem C(string title, Func<Task> run, string? icon = null) => new(L("Befehl"), title, "", run, icon ?? IcoCommand);
        Task Work(string group, int? tab = null) { OpenWork(NavGroups.First(g => g.Name == group), tab); return Task.CompletedTask; }
        Task Side(int tab) { SetPanelOpen(true); SideTabs.SelectedIndex = tab; return Task.CompletedTask; }
        yield return C(L("Startseite"), () => { ShowHome(); return Task.CompletedTask; }, "M3 11l9-8 9 8 M5 9.5V20h14V9.5");
        yield return C(L("Alle Funktionen"), () => { ShowFeatures(); return Task.CompletedTask; }, IcoGrid) with { Sub = L("Jede Funktion erklärt: wie du sie benutzt und wo du sie findest") };
        yield return C(L("Rundgang starten"), () => { DispatcherTimer.RunOnce(StartTour, TimeSpan.FromMilliseconds(350)); return Task.CompletedTask; });
        yield return C(L("Quiz"), () => { ShowQuiz(); return Task.CompletedTask; }, IcoStar);
        yield return C(L("Rundgang für diesen Reiter"), () => { DispatcherTimer.RunOnce(ShowFrontTabTour, TimeSpan.FromMilliseconds(350)); return Task.CompletedTask; });
        yield return C(L("Reiter-Rundgänge wieder zeigen"), () => { ResetTabTours(); return Task.CompletedTask; });
        yield return C(L("Tiefen-Rundgang"), () => { DispatcherTimer.RunOnce(() => StartDeepTour(), TimeSpan.FromMilliseconds(350)); return Task.CompletedTask; });   // after the command list has closed: two popups at once confuse the renderer
        yield return C(L("Kapitel-Bericht"), ShowChapterReportAsync, IcoDoc);
        if (!IsPhone) yield return C(L("Graph oder Ansicht als Bild in eigenem Fenster"), () => { PopOutCurrentView(); return Task.CompletedTask; });
        yield return C(L("Neu in dieser Version"), ShowWhatsNewAsync, IcoStar);
        yield return C(L("Einführung ansehen"), ShowIntroAsync);
        yield return C(L("Patch Notes"), ShowPatchNotesAsync, IcoDoc);
        yield return C(L("Mitteilungen und Vorschläge"), () => { ShowMessageCenter(); return Task.CompletedTask; }, IcoChat);
        yield return C(L("Projekt auf GitHub öffnen"), () => { OpenUrl(ProjectUrl); return Task.CompletedTask; }, IcoLink);
        yield return C(L("Einstellungen"), () => Work("Mehr", SettingsTab), IcoSliders);
        yield return C(L("Audio"), async () => { await Work("Mehr", SettingsTab); RevealSetting(AudioHeading); }, "M11 5L6 9H2v6h4l5 4z M15.5 8.5a5 5 0 0 1 0 7 M19 5a10 10 0 0 1 0 14") with { Sub = L("Einstellungen"), Words = AudioSearchWords };
        yield return C(L("Neue Notiz"), () => { OpenWork(NavGroups.First(g => g.Name == "Dokumente"), KnowledgeTab); OpenDocument(new Document(0, "", "", null, false, DateTime.Now, [])); return Task.CompletedTask; }, IcoNote);
        yield return C(L("Lesepläne"), () => Work("Planen", PlanTab), IcoList);
        yield return C(L("Gebete"), () => Work("Planen", PrayerTab), IcoKey);
        yield return C(L("Leseliste"), () => Work("Planen", 6), IcoList);
        yield return C(L("Sprachen"), () => { OpenWork(GroupOf(LearnTab)!, LearnTab); return Task.CompletedTask; }, IcoLanguages);   // its group differs between the normal and the compact look
        // the trash holds documents as well, but lives in the explorer of the marks: from here it is found without knowing that
        yield return C(L("Papierkorb"), () => { OpenTrash(); return Task.CompletedTask; }, "M3 6h18 M8 6V4h8v2 M6 6l1 15h10l1-15");
        yield return C(L("Quick Editor: Ordner und Markierungen ordnen"), () => { OpenQuickEditor(); return Task.CompletedTask; }, IcoFolder);
        yield return C(L("Statistik"), () => Work("Planen", StatsTab), "M4 20V10 M10 20V4 M16 20v-7 M22 20H2");
        yield return C(L("Materialien"), () => Work("Material", MaterialsTab), IcoFolder);
        if (CommentariesOn) yield return C(L("Kommentare"), () => { OpenCommentary(_selected is int v ? new VerseRef(_curBook, _curChapter, v) : null); return Task.CompletedTask; }, IcoChat);
        if (!IsPhone) yield return C(L("Geteilte Ansicht an/aus"), () => { SplitTopBtn.IsChecked = SplitTopBtn.IsChecked != true; return Task.CompletedTask; });
        if (!IsPhone) yield return C(L("Timer stellen"), () => { ShowTimerFlyout(ClockChip.IsVisible ? ClockChip : StatusBar); return Task.CompletedTask; }, "M12 5a8 8 0 1 0 0 16a8 8 0 1 0 0-16z M12 9v4l3 2 M9 2h6");
        yield return _projector is null
            ? C(L("Präsentation starten (Beamer, Fernseher)"), ProjectChosenVersesAsync, IcoScreen)
            : C(L("Beamer-Ansicht schließen"), () => { CloseProjector(); return Task.CompletedTask; }, IcoScreen);
        if (_settings.ShowSlides.Count > 0) yield return C(L("Meine Folien zeigen, von vorn"), () => ShowOwnSlideAsync(0), IcoScreen);
        yield return C(L("Mit verteilten Rollen lesen"), () => { OpenRolesHere(); return Task.CompletedTask; }, IcoChat);
        yield return C(L("In allen Materialien suchen"), () => { Work("Material", MaterialsTab); Dispatcher.UIThread.Post(() => _matSearchBox?.Focus(), DispatcherPriority.Background); return Task.CompletedTask; }, IcoFind);
        yield return C(L("Schlüsselwörter …"), () => { ShowKeywordList(); return Task.CompletedTask; }, IcoKeyword) with { Sub = L("Ein Wort bekommt überall im Buch dein Zeichen und deine Farbe") };
        yield return C(L("Geänderte Verse"), () => ShowVerseEditsAsync(), IcoEditVerse) with { Sub = L("Verse dieser Bibel, die du anders formuliert hast") };
        yield return C(L("Meine Übersetzung"), () => ShowTranslateAsync(), IcoTranslate) with { Sub = L("Die Bibel selbst aus dem Grundtext übersetzen") };
        yield return C(L("Satzdiagramm"), () => Side(SentenceTab), IcoHash);
        yield return C(L("Perikopen-Analyse"), () => Side(PericopeTab));
        yield return C(L("Echos im Grundtext"), () => Side(EchoTab), IcoLink) with { Sub = L("Verse mit denselben seltenen Wörtern") };
        yield return C(L("Chiasmus-Finder"), ShowChiasmFinderAsync);
        yield return C(L("Auswendig lernen"), () => Work("Planen", MemoryTab), IcoStar);
        yield return C(L("Gemeinsam studieren"), () => Side(CollabTab), IcoUsers);
        yield return C(L("Verweis-Netz AT ↔ NT"), async () => { await ShowGraphAsync(); GraphPane.ShowOtNt(); }, IcoLink);
        yield return C(L("Predigt-Editor"), () => Work("Planen", SermonTab), IcoDoc);
        yield return C(L("Analyse"), () => Side(AnalysisTab), IcoFind);
        yield return C(L("Vers-Übersicht öffnen"), () => Side(GuideTab), IcoPassage);
        yield return C(L("Wissensgraph"), () => { ShowKnowledgeGraph(); return Task.CompletedTask; }, IcoLink);
        yield return C(L("Canvas"), () => ShowWonderAsync(Wonder.Canvas), CanvasView.IcoCanvas);
        yield return C(L("Gedankengang"), () => ShowWonderAsync(Wonder.Thoughts), ThoughtView.IcoThought) with { Sub = L("Einen Abschnitt in Zeilen zerlegen und die Argumentation sehen") };
        yield return C(L("Design wechseln (hell/dunkel)"), () => { ThemeBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); return Task.CompletedTask; }, "M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9z");
        if (!IsPhone) yield return C(L("Fokus-Modus (nur Text)"), () => { ToggleFocusMode(); return Task.CompletedTask; });
        yield return C(L("Vers mit Stelle kopieren"), CopyVerseAsync, IcoCopy);
        foreach (var name in IsPhone ? [] : BuiltInLayouts)
        {
            var n = name;
            yield return C(L("Layout laden: {0}", LayoutLabel(n)), () => { ApplyLayout(FindLayout(n)!, n); return Task.CompletedTask; });
        }
        // commands of allowed plugins
        foreach (var (plugin, command) in _plugins.Commands())
        {
            var p = plugin; var c = command;
            yield return new PaletteItem(L("Plugin"), c.Title, p.Manifest.Name, () => RunPluginCommandAsync(p, c), IcoPlug, Id: "plugin:" + p.Manifest.Name + ":" + c.Title);
        }
    }

    async Task RefreshPaletteAsync()
    {
        var version = ++_paletteVersion;
        var text = _palette.Box.Text?.Trim() ?? "";
        // while typing fast only the last letter starts the search through documents, notes and marks (each key used to start one)
        if (text.Length > 0) { await Task.Delay(140); if (version != _paletteVersion) return; }
        var items = new List<PaletteItem>();

        if (text.Length == 0)
        {
            var all = AllCommands();
            var last = _settings.PaletteRecent.Select(id => all.FirstOrDefault(c => c.Id == id)).OfType<PaletteItem>().ToList();
            items.AddRange(last.Select(c => c with { Kind = L("Zuletzt benutzt") }));
            items.AddRange(all.Except(last));   // all of them: the list scrolls
        }
        else
        {
            if (PassageParser.Parse(text, out _) is { Count: > 0 } p)
                // several passages open as a list of their verses, like in the search
                items.Add(new(L("Stelle"), string.Join("; ", p.Select(PassageName)), L("Gehe zu"), () => QuickJumpAsync(text), IcoPassage));
            else if (DocumentLinks.BookId(text) is { } book && _books.FirstOrDefault(b => b.Id == book) is { } bk)
                items.Add(new(L("Stelle"), bk.CommonName, L("Gehe zu"), () => GoToAsync(book, 1), IcoPassage));

            // a command is found by its title, by the plugin it belongs to, by other words for it, and by its category: "plugin" lists all plugin commands, "befehl" all commands
            bool ByKind(PaletteItem c) => text.Length >= 3 && (c.Kind.StartsWith(text, StringComparison.CurrentCultureIgnoreCase) || text.StartsWith(c.Kind, StringComparison.CurrentCultureIgnoreCase) && text.Length <= c.Kind.Length + 2);
            items.AddRange(AllCommands().Select(c => (Item: c, Score: Math.Max(PaletteRank.Score(c.Title, text), Math.Max(Math.Max(PaletteRank.Score(c.Sub, text), PaletteRank.Score(c.Words, text)) / 2, ByKind(c) ? 100 : 0))))
                .Where(c => c.Score > 0).OrderByDescending(c => c.Score).Take(25).Select(c => c.Item).GroupBy(c => c.Kind).SelectMany(g => g));

            // everything of your own: documents, notes, highlights (with their notes and tags), prayers, to-dos, own cross references
            var vault = _vault;
            var own = await Task.Run(() => OwnSearch.Search(vault, text, 8));   // off the window: a big vault must not make the typing stutter
            if (version != _paletteVersion) return;
            foreach (var h in own)
            {
                var hit = h;
                items.Add(new(OwnKindLabel(hit.Kind), OwnTitle(hit), Shorten(hit.Snippet, 80), () => OpenOwn(hit), hit.Kind switch { OwnKind.Document => IcoDoc, OwnKind.Todo => IcoList, OwnKind.MyXref => IcoPassage, _ => IcoNote }));
            }

            items.Add(new(L("Suche"), L("Im Bibeltext suchen: {0}", text), "", () => QuickJumpAsync(text), IcoFind));
            if (text.Contains(' ')) items.Add(new(L("Suche"), L("In eigenen Worten suchen: {0}", text), "", () => QuickJumpAsync(OwnWordsMark + " " + text), IcoFind));
        }
        _palette.Show(items, text);

        // Strong's entries come from a dictionary that may need a moment: add them when they arrive
        if (text.Length >= 2 && (System.Text.RegularExpressions.Regex.IsMatch(text, @"^[GgHh]\d{1,4}$") || text.Any(c => c > 0x370)))
        {
            try
            {
                var found = await _strongs.SearchAsync(text, 4);
                if (version != _paletteVersion) return;
                foreach (var e in found.Reverse())
                {
                    var entry = e;
                    items.Insert(Math.Min(1, items.Count), new(L("Wort"), $"{entry.Id}  {entry.Lemma}", Shorten(Mean(entry.Definition), 70), () => { SetPanelOpen(true); SideTabs.SelectedIndex = StrongTab; return ShowStrongDetailAsync(entry); }, IcoHash));
                }
                _palette.Show(items, text);
            }
            catch { /* offline: the other results stay */ }
        }

        // people and places of the Bible dictionary (like a fact book): a click opens the entry
        if (text.Length >= 3)
        {
            try
            {
                var index = _lexIndex ??= await _hello.GetLexiconIndexAsync();
                if (version != _paletteVersion) return;
                var english = EntityNames.DataName(text);   // the dictionary has English names: Petrus is Peter there
                var found = index.Where(i => i.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || i.Name.Contains(english, StringComparison.CurrentCultureIgnoreCase)).OrderByDescending(i => i.References).Take(3).Reverse().ToList();
                foreach (var it in found)
                {
                    var item = it;
                    items.Insert(Math.Min(1, items.Count), new(item.Kind == "places" ? L("Ort") : L("Person"), item.Name, L("{0} Erwähnungen · öffnet das Lexikon", item.References),
                        () => { OpenWork(NavGroups.First(g => g.Name == "Bücher"), LexiconTab); return ShowLexEntryAsync(item); }, item.Kind == "places" ? IcoPlace : IcoPerson));
                }
                if (found.Count > 0) _palette.Show(items, text);
            }
            catch { /* offline: the other results stay */ }
        }
    }
}
