using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// "Alles": everything of the user's own in one list, newest first – remembered verses, notes, marks and documents. Four tiles on top say
/// how many there are of each and show only these; the search looks through all of them. Folders and moving stay with the explorer.
/// </summary>
public partial class MainWindow
{
    enum OwnOrder { Newest, Bible, Folder }

    /// <summary>What the list shows; null = everything.</summary>
    SavedKind? _ownKind;
    OwnOrder _ownOrder = OwnOrder.Newest;
    const int OwnPage = 60;
    int _savedShown = OwnPage;
    bool _ownQueued;
    TextBox? _ownSearch;
    StackPanel _ownList = null!;
    UniformGrid _ownTiles = null!;
    ScrollViewer _ownScroll = null!;

    static readonly (SavedKind Kind, string Icon, string Color)[] OwnKinds =
    [
        (SavedKind.Bookmark, IcoBookmark, "#D9962B"), (SavedKind.Note, IcoNote, "#4C86E0"), (SavedKind.Mark, IcoMark, "#D65C86"), (SavedKind.Document, IcoDoc, "#3A9E8A"),
    ];

    static Color OwnColor(SavedKind kind) => Color.Parse(OwnKinds.First(k => k.Kind == kind).Color);

    static string OwnName(SavedKind kind) => kind switch { SavedKind.Bookmark => L("Gemerkt"), SavedKind.Note => L("Notizen"), SavedKind.Mark => L("Markierungen"), _ => L("Dokumente") };

    void BuildOwnList()
    {
        if (_ownSearch is not null) return;
        _ownSearch = new TextBox { PlaceholderText = L("Alles Eigene durchsuchen …"), Padding = new(38, 9, 38, 9), VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(_ownSearch, L("Alles Eigene durchsuchen …"));
        var glass = new Icon { Data = Geo("M3 11a8 8 0 1 0 16 0a8 8 0 1 0-16 0z M21 21l-4.3-4.3"), IconSize = 16, Opacity = 0.55, Margin = new(13, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        var clear = new Button { Classes = { "tool" }, Width = 30, Height = 30, Margin = new(0, 0, 5, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, IsVisible = false, Content = new Icon { Data = Geo(IcoClose), IconSize = 13 } };
        ToolTip.SetTip(clear, L("Suche leeren"));
        clear.Click += (_, _) => { _ownSearch.Text = ""; _ownSearch.Focus(); };
        _ownSearch.TextChanged += (_, _) => { clear.IsVisible = !string.IsNullOrEmpty(_ownSearch.Text); _savedShown = OwnPage; RefreshOwnList(); };
        _ownTiles = new UniformGrid { Columns = OwnKinds.Length, ColumnSpacing = 8 };
        _ownList = new StackPanel { Margin = new(0, 0, 10, 16) };   // (the scroll bar has its own strip and does not lie on the cards)
        _ownScroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _ownList };
        // a long list is filled as one scrolls: a vault with thousands of marks opens at once
        _ownScroll.ScrollChanged += (_, _) =>
        {
            if (_ownScroll.Extent.Height <= _ownScroll.Viewport.Height || _ownScroll.Offset.Y < _ownScroll.Extent.Height - _ownScroll.Viewport.Height - 300 || !_ownMore) return;
            _ownMore = false; _savedShown += OwnPage;
            OwnListChanged();
        };
        var top = new StackPanel { Spacing = 10, Margin = new(0, 0, 0, 4), Children = { new Panel { Children = { _ownSearch, glass, clear } }, _ownTiles } };
        DockPanel.SetDock(top, Dock.Top);
        OwnHost.Children.Add(new DockPanel { Margin = IsPhone ? new(12, 10, 12, 0) : new(16, 12, 12, 0), Children = { top, _ownScroll } });
    }

    bool _ownMore;   // there are entries the list does not show yet

    /// <summary>Something of the user's own changed (here, in the text, in the explorer, by a sync): the list follows, once for several changes in a row.</summary>
    void OwnListChanged()
    {
        if (_ownSearch is null || _ownQueued || !TabActive(BookmarksTab)) return;   // not on screen: it is filled anew when it is shown
        _ownQueued = true;
        Dispatcher.UIThread.Post(() => { _ownQueued = false; RefreshOwnList(); }, DispatcherPriority.Background);
    }

    /// <summary>Opens the list on one kind (the bar after "Merken", the explorer, the list of functions).</summary>
    void ShowOwn(SavedKind? kind)
    {
        BuildOwnList();
        _ownKind = kind; _savedShown = OwnPage;
        _ownSearch!.Text = "";
        _ownScroll.Offset = default;
        RevealSideTab(BookmarksTab);
        RefreshOwnList();
    }

    void RefreshOwnList()
    {
        if (_vault is null || _ownSearch is null) return;
        var all = _vault.GetOwnEntries();
        var folders = _vault.GetFolders().ToDictionary(f => f.Id, f => f.Name);
        string FolderOf(OwnEntry e) => e.FolderId is long f ? folders.GetValueOrDefault(f, "") : "";
        var query = _ownSearch.Text?.Trim() ?? "";
        var found = query.Length == 0 ? all : all.Where(e => OwnList.Matches(e.Kind == SavedKind.Note ? e with { Words = NotePictures.Plain(e.Words) } : e, OwnPlace(e), FolderOf(e), query)).ToList();

        // the tiles count what the search found, so one sees at once where the hits are
        _ownTiles.Children.Clear();
        foreach (var (kind, icon, color) in OwnKinds) _ownTiles.Children.Add(OwnTile(kind, icon, color, found.Count(e => e.Kind == kind)));

        var shown = _ownKind is { } only ? found.Where(e => e.Kind == only).ToList() : found;
        _ownList.Children.Clear();
        _ownMore = false;
        if (shown.Count == 0) { _ownList.Children.Add(OwnEmpty(query, found.Count)); return; }

        var order = new Button
        {
            Classes = { "ghost" }, MinHeight = 0, Height = 30, Padding = new(10, 0), VerticalContentAlignment = VerticalAlignment.Center,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6,
                Children =
                {
                    new TextBlock { Text = OwnOrderName(_ownOrder), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center },
                    new Icon { Data = Geo("M6 9l6 6 6-6"), IconSize = 13, VerticalAlignment = VerticalAlignment.Center },
                },
            },
        };
        ToolTip.SetTip(order, L("Reihenfolge der Liste"));
        order.Click += (_, _) =>
        {
            var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
            foreach (var o in Enum.GetValues<OwnOrder>())
                menu.Items.Add(MenuAction((o == _ownOrder ? "✓  " : "") + OwnOrderName(o), () => { _ownOrder = o; _savedShown = OwnPage; _ownScroll.Offset = default; RefreshOwnList(); }));
            menu.ShowAt(order);
        };
        DockPanel.SetDock(order, Dock.Right);
        var headline = new TextBlock { Text = _ownKind is { } k ? OwnName(k) : L("Alles"), FontSize = 17, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var head = new DockPanel { Margin = new(2, 6, 0, 0), MinHeight = 34, Children = { order } };
        if (_ownKind is not null)
        {
            var back = new Button { Content = L("Alles zeigen"), Classes = { "ghost" }, MinHeight = 0, Height = 30, Padding = new(10, 0), FontSize = 12.5, VerticalContentAlignment = VerticalAlignment.Center };
            back.Click += (_, _) => SetOwnKind(null);
            DockPanel.SetDock(back, Dock.Right);
            head.Children.Add(back);
        }
        head.Children.Add(headline);
        _ownList.Children.Add(head);

        var now = DateTime.Now;
        var sorted = _ownOrder switch
        {
            OwnOrder.Bible => shown.OrderBy(e => e.Ref is { } r ? BookOrder(r.Book) : int.MaxValue).ThenBy(e => e.Ref?.Chapter).ThenBy(e => e.Ref?.Verse).ToList(),
            OwnOrder.Folder => shown.OrderBy(e => FolderOf(e).Length == 0).ThenBy(FolderOf, Comparer<string>.Create(NaturalCompare)).ToList(),
            _ => shown,
        };
        string GroupOfEntry(OwnEntry e) => _ownOrder switch
        {
            OwnOrder.Bible => e.Ref is { } r ? BookName(r.Book) : L("Dokumente"),
            OwnOrder.Folder => FolderOf(e) is { Length: > 0 } f ? f : L("Ohne Ordner"),
            _ => e.When == DateTime.MinValue ? L("Ohne Datum") : OwnList.Age(e.When, now) switch
            {
                OwnAge.Today => L("Heute"), OwnAge.Yesterday => L("Gestern"), OwnAge.Week => L("Letzte 7 Tage"), OwnAge.Month => L("Diesen Monat"),
                _ => e.When.ToString("MMMM yyyy", Loc.Culture),
            },
        };
        string? title = null; StackPanel? rows = null;
        foreach (var e in sorted.Take(_savedShown))
        {
            var t = GroupOfEntry(e);
            if (t != title)
            {
                title = t; rows = new StackPanel();
                _ownList.Children.Add(new TextBlock { Text = t, Classes = { "caption" }, FontWeight = FontWeight.SemiBold, Margin = new(4, _ownList.Children.Count == 1 ? 2 : 14, 0, 5) });
                _ownList.Children.Add(new Border { Classes = { "owncard" }, Child = rows });
            }
            else rows!.Children.Add(new Border { Classes = { "ownline" } });
            rows!.Children.Add(OwnRow(e, FolderOf(e)));
        }
        _ownMore = sorted.Count > _savedShown;
    }

    static string OwnOrderName(OwnOrder o) => o switch { OwnOrder.Bible => L("Nach Bibelbuch"), OwnOrder.Folder => L("Nach Ordner"), _ => L("Neueste zuerst") };

    string OwnPlace(OwnEntry e) => e.Ref is not { } r ? e.Title : r.IsChapter ? L("{0} · ganzes Kapitel", Label(r)) : BookmarkLabel(r, e.Last);

    void SetOwnKind(SavedKind? kind)
    {
        _ownKind = kind; _savedShown = OwnPage; _ownScroll.Offset = default;
        RefreshOwnList();
    }

    /// <summary>One kind as a tile: its symbol, how many there are, its name. A press shows only these, a second press everything again.</summary>
    Button OwnTile(SavedKind kind, string icon, string color, int count)
    {
        var on = _ownKind == kind;
        var number = new TextBlock { Text = count.ToString(), FontSize = 17, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(number, Dock.Right);
        var tile = new Button
        {
            Classes = { "owntile" },
            Content = new StackPanel
            {
                Spacing = 7,
                Children =
                {
                    new DockPanel { LastChildFill = false, Children = { number, OwnBadge(icon, Color.Parse(color), 28) } },
                    // (a longer word in another language gets smaller instead of being cut)
                    new Viewbox { Height = 16, HorizontalAlignment = HorizontalAlignment.Left, StretchDirection = StretchDirection.DownOnly, Child = new TextBlock { Text = OwnName(kind), FontSize = 12, FontWeight = FontWeight.Medium } },
                },
            },
        };
        tile.Classes.Set("active", on);
        AutomationProperties.SetName(tile, OwnName(kind) + " " + count);
        ToolTip.SetTip(tile, on ? L("Wieder alles zeigen") : L("Nur {0} zeigen", OwnName(kind)));
        tile.Click += (_, _) => { Haptics.Tap(); SetOwnKind(on ? null : kind); };
        return tile;
    }

    /// <summary>The symbol of a kind on its color.</summary>
    static Border OwnBadge(string icon, Color color, double size) => new()
    {
        Width = size, Height = size, CornerRadius = new(size * 0.32), Background = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Top,
        // white on the strong colors, dark on a light one (a yellow mark)
        [Avalonia.Controls.Documents.TextElement.ForegroundProperty] = color.R * 0.3 + color.G * 0.59 + color.B * 0.11 > 170 ? new SolidColorBrush(Color.Parse("#2A2418")) : Brushes.White,
        Child = new Icon { Data = Geo(icon), IconSize = Math.Round(size * 0.55), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
    };

    Control OwnRow(OwnEntry e, string folder)
    {
        var (_, icon, color) = OwnKinds.First(k => k.Kind == e.Kind);
        var verse = e.Verse.ReplaceLineEndings(" ").Trim();
        var words = e.Kind == SavedKind.Document ? FirstLine(e.Words) : NotePictures.Plain(e.Words).ReplaceLineEndings(" ").Trim();
        var texts = new StackPanel { Spacing = 2 };
        texts.Children.Add(new TextBlock { Text = OwnPlace(e) is { Length: > 0 } p ? p : L("(ohne Text)"), FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        void Line(string text, bool quiet, int lines)
        {
            if (text.Length == 0) return;
            var t = new TextBlock { Text = Shorten(text, 220), FontSize = 13, TextWrapping = TextWrapping.Wrap, MaxLines = lines, TextTrimming = TextTrimming.CharacterEllipsis };
            if (quiet) t.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
            texts.Children.Add(t);
        }
        Line(words, e.Kind == SavedKind.Document, 2);
        Line(verse, true, words.Length > 0 ? 1 : 2);
        var about = string.Join("   ", new[] { _ownOrder != OwnOrder.Folder ? folder : "" }.Concat(e.Tags.Select(t => "#" + t)).Where(t => t.Length > 0));
        if (about.Length > 0)
        {
            var line = new TextBlock { Text = about, FontSize = 11.5, FontWeight = FontWeight.Medium, Margin = new(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            line.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
            texts.Children.Add(line);
        }
        var badge = OwnBadge(icon, e.Kind == SavedKind.Mark ? MarkColor(e.Color ?? "") : Color.Parse(color), 30);
        Grid.SetColumn(texts, 1);
        var row = new Button
        {
            Classes = { "ownrow" }, Padding = new(12, 10, IsPhone ? 46 : 40, 10),
            Content = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 12, Children = { badge, texts } },
        };
        AutomationProperties.SetName(row, OwnName(e.Kind) + ": " + OwnPlace(e));
        row.Click += (_, _) => OpenOwn(e);
        var size = IsPhone ? 40 : 30;
        var more = new Button { Classes = { "tool" }, Width = size, Height = size, Margin = new(0, 0, 4, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Content = new Icon { Data = Geo("M5 12h.01 M12 12h.01 M19 12h.01"), IconSize = 16 } };
        ToolTip.SetTip(more, L("Mehr"));
        AutomationProperties.SetName(more, L("Mehr"));
        more.Click += (_, _) => OwnMenu(e, more).ShowAt(more);
        row.ContextRequested += (_, a) => { a.Handled = true; OwnMenu(e, more).ShowAt(more); };
        return new Panel { Children = { row, more } }.Keyed((e.Kind, e.Id, e.Ref));
    }

    /// <summary>The first line of a document with words in it, without the signs of its formatting.</summary>
    static string FirstLine(string body) =>
        body.ReplaceLineEndings("\n").Split('\n').Select(l => l.TrimStart('#', '>', '*', '-', ' ', '\t').Replace("**", "").Trim()).FirstOrDefault(l => l.Any(char.IsLetterOrDigit)) ?? "";

    /// <summary>The entry as the explorer knows it, for the menus and actions both share.</summary>
    ExItem AsExplorerItem(OwnEntry e) => e.Kind switch
    {
        SavedKind.Note => new(ExKind.Note, NoteKey(e.Ref!.Value), NotePictures.Plain(e.Words).ReplaceLineEndings(" ").Trim(), OwnPlace(e), null, e.FolderId, e.Ref),
        SavedKind.Document => new(ExKind.Doc, e.Id, e.Title, "", null, e.FolderId),
        _ => new(ExKind.Mark, e.Id, e.Words.Length > 0 ? e.Words : e.Verse, OwnPlace(e), e.Color, e.FolderId, e.Ref, null, e.Last),
    };

    void OpenOwn(OwnEntry e)
    {
        if (e.Kind == SavedKind.Document) ExOpen(AsExplorerItem(e));
        else if (e.Ref is not { } r) return;
        else if (r.IsChapter && e.Kind == SavedKind.Bookmark) _ = GoToAsync(r.Book, r.Chapter);   // the chapter from its start (verse 0 would open the chapter's note)
        else if (e.Last > r.Verse) _ = GoToRangeAsync(r, e.Last);                                // a range is chosen as a whole, so it stands out
        else _ = GoToAsync(r.Book, r.Chapter, r.Verse);
    }

    MenuFlyout OwnMenu(OwnEntry e, Control anchor)
    {
        var menu = new MenuFlyout();
        menu.Items.Add(MenuAction(e.Kind == SavedKind.Document ? L("Dokument öffnen") : L("Zur Stelle springen"), () => OpenOwn(e)));
        if (e.Kind == SavedKind.Bookmark)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuAction(L("Nicht mehr merken"), () => ForgetBookmark(e.Id)));
            return menu;
        }
        if (e.Kind == SavedKind.Note) menu.Items.Add(MenuAction(L("Notiz bearbeiten …"), async () => { var r = e.Ref!.Value; await GoToAsync(r.Book, r.Chapter, r.Verse); RevealSideTab(2); NoteEditor.Focus(); }));
        // the actions of the explorer: its folders have to be there, and nothing chosen in it may come along
        BuildExplorer();
        _exFolders = _vault.GetFolders(); _exSel.Clear();
        List<ExItem> one = [AsExplorerItem(e)];
        menu.Items.Add(new Separator());
        if (e.Kind == SavedKind.Mark) { menu.Items.Add(ColorMenu(one, anchor)); menu.Items.Add(TagMenu(one, anchor)); }
        menu.Items.Add(MoveMenu(one));
        if (e.Kind != SavedKind.Document) menu.Items.Add(OtherVaultMenu(one));
        menu.Items.Add(ShareMenuItem(one));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuAction(e.Kind switch { SavedKind.Note => L("Notiz löschen"), SavedKind.Document => L("Dokument löschen"), _ => L("Markierung löschen") }, () => ExDelete(one)));
        return menu;
    }

    void ForgetBookmark(long id)
    {
        if (_vault.GetBookmarks().FirstOrDefault(b => b.Id == id) is not { } mark) return;
        var vault = _vault;
        void Changed() { RefreshBookmarks(); if (mark.Ref.Book == _curBook && mark.Ref.Chapter == _curChapter) RefreshCells(); }
        vault.RemoveBookmark(id);
        Changed();
        ShowUndoToast(L("{0} nicht mehr gemerkt.", mark.IsChapter ? Label(mark.Ref) : BookmarkLabel(mark.Ref, mark.Last)), () => { vault.RestoreBookmark(mark); Changed(); return Task.CompletedTask; });
    }

    /// <summary>Nothing to show: what belongs here and how it gets here, or that the search found nothing.</summary>
    Control OwnEmpty(string query, int elsewhere)
    {
        Button Do(string text, Action act) { var b = new Button { Content = text, Classes = { "primary" } }; b.Click += (_, _) => act(); return b; }
        if (query.Length > 0)
            return EmptyState.Make("M3 11a8 8 0 1 0 16 0a8 8 0 1 0-16 0z M21 21l-4.3-4.3", L("Nichts gefunden"), L("Zu „{0}“ gibt es hier nichts. Such nach einem Wort, einer Stelle wie Joh 3,16, einem Ordner oder einem Tag.", Shorten(query, 40)),
                _ownKind is not null && elsewhere > 0 ? Do(L("Überall suchen"), () => SetOwnKind(null)) : null);
        var here = _selected is int v && _curBook != "" ? new VerseRef(_curBook, _curChapter, v) : (VerseRef?)null;
        return _ownKind switch
        {
            SavedKind.Note => EmptyState.Make(IcoNote, L("Noch keine Notizen"), L("Halte deine Gedanken zu einem Vers oder einem ganzen Kapitel fest."), Do(L("Notiz schreiben"), () => { SideTabs.SelectedIndex = 2; NoteEditor.Focus(); })),
            SavedKind.Mark => EmptyState.Make(IcoMark, L("Noch keine Markierungen"), L("Klicke im Text auf eine Versnummer und wähle eine Farbe.")),
            SavedKind.Document => EmptyState.Make(IcoDoc, L("Noch keine Dokumente"), L("Unter „Dokumente“ schreibst du längere Texte, zum Beispiel eine Predigt oder Andacht.")),
            SavedKind.Bookmark => EmptyState.Make(IcoBookmark, L("Noch nichts gemerkt"), L("Wähle einen Vers und dann „Merken“. Hier findest du ihn wieder."), here is { } r && !_chapterBookmarks.Contains(r.Verse) ? Do(L("{0} merken", Label(r)), ToggleBookmark) : null),
            _ => EmptyState.Make(IcoBookmark, L("Hier sammelt sich alles, was dir gehört"), L("Gemerkte Verse, Notizen, Markierungen und Dokumente stehen hier zusammen, das Neueste oben."), here is { } r ? Do(L("{0} merken", Label(r)), ToggleBookmark) : null),
        };
    }

    /// <summary>A verse or chapter was remembered: a short bar says so and leads to the list (unless the list is in view and shows it itself).</summary>
    void SayRemembered(string text)
    {
        StatusText.Text = text;
        if (SideShown && TabActive(BookmarksTab)) return;
        ShowUndoToast(text, () => { ShowOwn(SavedKind.Bookmark); return Task.CompletedTask; }, L("Anzeigen"));
    }
}
