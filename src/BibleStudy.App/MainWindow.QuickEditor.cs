using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// The Quick Editor: a tab of its own next to the explorer (on a phone under "Notizen") that shows the vaults the user chose side by side
/// (on a phone one below the other), each with its folder tree and what lies in it. Folders, marks, notes and documents are dragged onto a
/// folder or a vault (on a phone: tick them, then "Verschieben"), also into another vault, a whole folder with everything in it. New folders,
/// renaming and deleting a folder (its content stays) are here as well, and every step can be undone. Which vaults show is asked first and can
/// be changed at any time ("Vaults …"); with more of them than fit, the columns scroll sideways. The moving itself lies in the core
/// (VaultStore.MoveInside / MoveToVault), so nothing is lost and a synchronised device does the same.
/// </summary>
public partial class MainWindow
{
    const int QuickTab = 35;
    const double QuickColumn = 300;   // the narrowest a vault column gets; with more vaults than fit, the columns scroll sideways

    enum SeKind { Folder, Mark, Note, Doc }

    /// <summary>One row: what it is, in which vault, and the folder it lies in (null = at the top of the vault).</summary>
    sealed record SeItem(string Vault, SeKind Kind, long Id, VerseRef? Ref, string Title, string Place, string? Color, long? Folder);

    /// <summary>A place to drop onto: a folder of a vault, or the vault itself (Folder = null).</summary>
    sealed record SeTarget(Control Control, string Vault, long? Folder, Action<bool> Highlight);

    sealed class QuickEditor
    {
        public Grid Root = null!;
        public Panel Columns = null!;
        public ScrollViewer Across = null!;
        public Control Body = null!;
        public StackPanel Chooser = null!;
        public Canvas Layer = null!;
        public Border Ghost = null!;
        public TextBlock GhostText = null!, Info = null!;
        public TextBox Search = null!;
        public Button NewFolder = null!, Rename = null!, Move = null!, Delete = null!, Undo = null!, Vaults = null!;
        public readonly List<SeItem> Sel = [];
        public readonly List<SeTarget> Targets = [];
        public readonly HashSet<(string, long)> Open = [];
        public readonly HashSet<string> Loose = [];   // vaults whose entries without a folder are opened
        public readonly List<(string Text, Action Undo)> Steps = [];
        public readonly Dictionary<string, ScrollViewer> Scrolls = [];
        public List<SeItem>? Drag;
        public SeItem? Press;
        public Point From;
        public bool Dragging;
        public SeTarget? Over;
        public DispatcherTimer? Hover;
        public DispatcherTimer? Toast;
    }

    QuickEditor? _se;

    /// <summary>The vaults that can be sorted here: every one of the user's own (a guest vault of "Zusammen studieren" is only lent), the open one first.</summary>
    List<string> SeAllVaults()
    {
        var names = VaultNames().Where(n => !IsGuestVault(n)).ToList();
        names.Remove(_vault.Name);
        names.Insert(0, _vault.Name);
        return names;
    }

    /// <summary>The vaults the user chose to see (in the order of <see cref="SeAllVaults"/>); empty = not chosen yet.</summary>
    List<string> SeVaults()
    {
        var all = SeAllVaults();
        return all.Where(n => _settings.QuickVaults.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    void OpenQuickEditor() => RevealSideTab(QuickTab);

    /// <summary>The tab became visible: built the first time, filled anew every time (the vaults may have changed meanwhile).</summary>
    void ShowQuickEditor()
    {
        if (_se is null) BuildQuickEditor();
        SeFill();
    }

    void BuildQuickEditor()
    {
        var se = _se = new QuickEditor();
        foreach (var f in _vault.GetFolders().Where(f => f.ParentId is null)) se.Open.Add((_vault.Name, f.Id));   // the top folders of the open vault are opened

        Button Tool(string text, string tip, bool primary = false)
        {
            var b = new Button { Content = text, VerticalAlignment = VerticalAlignment.Center };
            if (primary) b.Classes.Add("primary");
            ToolTip.SetTip(b, tip);
            return b;
        }
        se.NewFolder = Tool(IsPhone ? "+" : L("＋ Neuer Ordner"), L("Neuer Ordner im gewählten Ordner (sonst oben im Vault)"), true);
        se.Rename = Tool(L("Umbenennen"), L("Den gewählten Ordner umbenennen (F2)"));
        se.Move = Tool(L("Verschieben nach …"), L("Das Gewählte in einen Ordner oder einen anderen Vault verschieben"));
        se.Delete = Tool(L("Ordner löschen"), L("Den Ordner löschen; was darin liegt, rückt eine Ebene höher"));
        se.Undo = Tool(L("Rückgängig"), L("Den letzten Schritt zurücknehmen (Strg+Z)"));
        se.Vaults = Tool(L("Vaults …"), L("Wählen, welche Vaults hier nebeneinander stehen"));
        se.Search = new TextBox { PlaceholderText = L("Suchen …"), MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        se.Search.TextChanged += (_, _) => SeFill();
        se.NewFolder.Click += (_, _) => SeNewFolder(se.NewFolder);
        se.Rename.Click += (_, _) => SeRename(se.Rename);
        se.Move.Click += (_, _) => SeMoveMenu(se.Move);
        se.Delete.Click += (_, _) => SeDeleteFolders();
        se.Undo.Click += (_, _) => SeUndo();
        se.Vaults.Click += (_, _) => SeChooseVaultsFlyout(se.Vaults);

        se.Info = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = IsPhone ? new(12, 4, 12, 6) : new(16, 2, 16, 8) };
        Control bar;
        if (IsPhone)
        {
            // a phone: the search on top with the vaults and the new folder; below, at the thumb, what can be done with what is ticked
            se.NewFolder.Width = 40; se.NewFolder.Height = 34; se.NewFolder.Padding = new(0); se.NewFolder.FontSize = 20;
            se.NewFolder.HorizontalContentAlignment = HorizontalAlignment.Center; se.NewFolder.VerticalContentAlignment = VerticalAlignment.Center;
            se.Vaults.Content = L("Vaults"); se.Vaults.Height = 34; se.Vaults.Padding = new(10, 0); se.Vaults.VerticalContentAlignment = VerticalAlignment.Center;
            // short words, so the four fit one row at the thumb
            se.Move.Content = L("Verschieben"); se.Delete.Content = L("Löschen"); se.Undo.Content = new Icon { Data = Geometry.Parse("M9 14 4 9l5-5 M4 9h10.5a5.5 5.5 0 0 1 0 11H11"), IconSize = 16 }; se.Undo.MinWidth = 44;
            var top = new DockPanel { Margin = new(10, 8, 10, 4) };
            DockPanel.SetDock(se.NewFolder, Dock.Right); se.NewFolder.Margin = new(6, 0, 0, 0);
            DockPanel.SetDock(se.Vaults, Dock.Right); se.Vaults.Margin = new(6, 0, 0, 0);
            top.Children.Add(se.NewFolder); top.Children.Add(se.Vaults); top.Children.Add(se.Search);
            bar = top;
        }
        else
        {
            // a wrap panel: in a narrow work area the buttons go onto a second row instead of being cut off
            var actions = new WrapPanel { Children = { se.NewFolder, se.Rename, se.Move, se.Delete, se.Undo } };
            foreach (var b in actions.Children.OfType<Button>()) b.Margin = new(0, 0, 8, 8);
            var row = new DockPanel { Margin = new(16, 14, 16, 0) };
            // right: which vaults show, and the search
            se.Search.Width = 200; se.Search.Margin = new(8, 0, 0, 0);
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new(12, 0, 0, 8), Children = { se.Vaults, se.Search } };
            DockPanel.SetDock(right, Dock.Right);
            row.Children.Add(right); row.Children.Add(actions);
            bar = row;
        }

        // the vaults: side by side on a computer (scrolling sideways when they do not fit), one below the other on a phone
        if (IsPhone)
        {
            se.Columns = new StackPanel { Spacing = 10, Margin = new(8, 0, 8, 12) };
            se.Body = new ScrollViewer { Content = se.Columns };
        }
        else
        {
            se.Columns = new Grid { Margin = new(12, 0, 12, 12), HorizontalAlignment = HorizontalAlignment.Left };
            se.Across = new ScrollViewer { Content = se.Columns, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
            se.Across.SizeChanged += (_, _) => SeFitColumns();
            se.Body = se.Across;
        }
        // the question which vaults to show: in place of the columns, the first time and when none is chosen
        se.Chooser = new StackPanel { Spacing = 10, Margin = new(16, 8, 16, 16), MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false };

        se.GhostText = new TextBlock { FontWeight = FontWeight.SemiBold, MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis };
        se.Ghost = new Border { CornerRadius = new(8), Padding = new(10, 5), BorderThickness = new(1), Child = se.GhostText, IsVisible = false, IsHitTestVisible = false, Opacity = 0.95 };
        se.Ghost.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        se.Ghost.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsAccent"));
        se.Layer = new Canvas { IsHitTestVisible = false, Children = { se.Ghost } };

        var dock = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        dock.Children.Add(bar);
        if (IsPhone)
        {
            var bottom = new WrapPanel { Margin = new(8, 4, 8, 8), HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var b in new[] { se.Move, se.Rename, se.Delete, se.Undo }) { b.Margin = new(0, 0, 6, 6); b.Padding = new(11, 8); bottom.Children.Add(b); }
            var info = new StackPanel { Children = { se.Info, bottom } };
            DockPanel.SetDock(info, Dock.Bottom);
            dock.Children.Add(info);
        }
        else { DockPanel.SetDock(se.Info, Dock.Top); dock.Children.Add(se.Info); }
        DockPanel.SetDock(se.Chooser, Dock.Top);
        dock.Children.Add(se.Chooser);
        dock.Children.Add(se.Body);
        se.Root = new Grid { Children = { dock, se.Layer }, Background = Brushes.Transparent, Focusable = true };
        se.Root.KeyDown += (_, e) =>
        {
            if (e.Source is TextBox) return;
            if (e.Key == Key.Z && e.KeyModifiers.HasFlag(Mods.Ctrl)) { SeUndo(); e.Handled = true; }
            else if (e.Key == Key.F2) { SeRename(se.Rename); e.Handled = true; }
            else if (e.Key == Key.Escape && se.Sel.Count > 0) { se.Sel.Clear(); SeFill(); e.Handled = true; }
        };
        QuickHost.Children.Add(se.Root);
        SeDragInput();
    }

    /// <summary>
    /// The columns share the room; with more vaults than fit at <see cref="QuickColumn"/> each, they keep that width and the row scrolls sideways
    /// (before, they were cut off at the right edge).
    /// </summary>
    void SeFitColumns()
    {
        if (_se is not { Columns: Grid grid, Across: { } across }) return;
        var n = SeVaults().Count;
        if (n == 0) return;
        var room = across.Bounds.Width - grid.Margin.Left - grid.Margin.Right;
        var need = n * QuickColumn + (n - 1) * 12;
        grid.Width = Math.Max(room, need);
        grid.Height = Math.Max(0, across.Bounds.Height - grid.Margin.Top - grid.Margin.Bottom - (need > room ? 14 : 0));   // the columns scroll up and down, each by itself
    }

    /// <summary>Ticks for every vault; returns the panel and a function that gives the ticked ones.</summary>
    (Control Panel, Func<List<string>> Chosen) SeVaultTicks()
    {
        var shown = _settings.QuickVaults;
        var boxes = new List<(string Name, CheckBox Box)>();
        var panel = new WrapPanel();
        foreach (var name in SeAllVaults())
        {
            var box = new CheckBox { Content = name, IsChecked = shown.Contains(name, StringComparer.OrdinalIgnoreCase), Margin = new(0, 0, 16, 6) };
            boxes.Add((name, box));
            panel.Children.Add(box);
        }
        return (panel, () => boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Name).ToList());
    }

    void SeSetVaults(List<string> names)
    {
        _settings.QuickVaults = names;
        SaveSettings();
        _se!.Sel.Clear();
        SeFill();
    }

    /// <summary>The question in place of the columns: which vaults are to stand side by side.</summary>
    void SeFillChooser()
    {
        var se = _se!;
        se.Chooser.Children.Clear();
        var (ticks, chosen) = SeVaultTicks();
        var show = new Button { Content = L("Anzeigen"), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Left };
        show.Click += (_, _) =>
        {
            var names = chosen();
            if (names.Count == 0) { se.Info.Text = L("Wähle mindestens einen Vault."); return; }
            SeSetVaults(names);
        };
        se.Chooser.Children.Add(new TextBlock { Text = L("Welche Vaults willst du nebeneinander sehen?"), FontWeight = FontWeight.SemiBold, FontSize = 16 });
        se.Chooser.Children.Add(new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Text = L("Zwischen den gewählten Vaults kannst du Ordner und Markierungen hin und her schieben. Die Auswahl änderst du später über „Vaults …“.") });
        se.Chooser.Children.Add(ticks);
        se.Chooser.Children.Add(show);
    }

    void SeChooseVaultsFlyout(Control anchor)
    {
        var (ticks, chosen) = SeVaultTicks();
        var fly = new Flyout();
        var ok = new Button { Content = L("Anzeigen"), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Left };
        ok.Click += (_, _) => { var names = chosen(); if (names.Count == 0) return; fly.Hide(); SeSetVaults(names); };
        fly.Content = new StackPanel
        {
            Spacing = 10, MaxWidth = 420,
            Children = { new TextBlock { Text = L("Welche Vaults willst du nebeneinander sehen?"), FontWeight = FontWeight.SemiBold }, new ScrollViewer { Content = ticks, MaxHeight = 360 }, ok },
        };
        fly.ShowAt(anchor);
    }

    // ---- filling --------------------------------------------------------------------------------------------------------

    /// <summary>Everything of one vault as rows (marks, notes and documents; the folders apart).</summary>
    List<SeItem> SeItems(string vault, VaultStore store)
    {
        var items = new List<SeItem>();
        foreach (var m in store.GetMarks())
        {
            var place = Label(m.Ref) + (m.MultiVerse ? "–" + m.LastVerse : "");
            var title = (m.Note.Length > 0 ? m.Note : m.Text).ReplaceLineEndings(" ").Trim();
            items.Add(new SeItem(vault, SeKind.Mark, m.Id, m.Ref, title.Length > 0 ? title : place, place, m.Color, m.FolderId));
        }
        foreach (var n in store.GetNotes())
            items.Add(new SeItem(vault, SeKind.Note, NoteKey(n.Ref), n.Ref, NotePictures.Plain(n.Text).ReplaceLineEndings(" ").Trim(), Label(n.Ref), null, n.FolderId));
        // documents in folders (one without a folder stays in the document list: all of them here would bury the marks)
        foreach (var d in store.GetDocuments().Where(d => d.FolderId is not null && !d.IsTemplate))
            items.Add(new SeItem(vault, SeKind.Doc, d.Id, null, d.Title.Trim(), L("Dokument"), null, d.FolderId));
        return items;
    }

    void SeFill()
    {
        if (_se is not { } se) return;
        se.Targets.Clear();
        se.Scrolls.Clear();
        se.Columns.Children.Clear();
        var vaults = SeVaults();
        // nothing chosen yet (or the chosen vaults are gone): first the question which vaults to show
        var asking = vaults.Count == 0;
        if (!IsPhone) se.Vaults.Content = asking ? L("Vaults …") : L("Vaults ({0} von {1}) …", vaults.Count, SeAllVaults().Count);
        se.Chooser.IsVisible = asking;
        se.Body.IsVisible = !asking;
        if (asking) { SeFillChooser(); SeShowSelection(); return; }
        if (se.Columns is Grid grid)
        {
            grid.ColumnDefinitions.Clear();
            for (var i = 0; i < vaults.Count; i++)
            {
                if (i > 0) grid.ColumnDefinitions.Add(new ColumnDefinition(12, GridUnitType.Pixel));
                grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star) { MinWidth = QuickColumn });
            }
            SeFitColumns();
        }
        var words = (se.Search.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < vaults.Count; i++)
        {
            VaultStore store;
            try { store = StoreOf(vaults[i]); }
            catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { continue; }
            var col = SeColumn(vaults[i], store, words);
            if (se.Columns is Grid) Grid.SetColumn(col, i * 2);
            se.Columns.Children.Add(col);
        }
        SeShowSelection();
    }

    Control SeColumn(string vault, VaultStore store, string[] words)
    {
        var se = _se!;
        var folders = store.GetFolders();
        var byId = folders.ToDictionary(f => f.Id);
        var items = SeItems(vault, store);
        bool Hit(string text) => words.All(w => text.Contains(w, StringComparison.CurrentCultureIgnoreCase));
        var searching = words.Length > 0;
        // while searching: only the hits, with the folders that lead to them (opened)
        var shownItems = searching ? items.Where(i => Hit(i.Title + " " + i.Place)).ToList() : items;
        var keep = new HashSet<long>();
        if (searching)
        {
            void Up(long? f) { for (var at = f; at is long x && byId.TryGetValue(x, out var folder) && keep.Add(x); at = folder.ParentId) { } }
            foreach (var i in shownItems) Up(i.Folder);
            foreach (var f in folders.Where(f => Hit(f.Name))) Up(f.Id);
        }
        var kids = folders.ToLookup(f => f.ParentId);
        var count = new Dictionary<long, int>();
        int Count(long id)
        {
            if (count.TryGetValue(id, out var n)) return n;
            n = items.Count(i => i.Folder == id) + kids[id].Sum(k => Count(k.Id));
            return count[id] = n;
        }

        var list = new StackPanel { Margin = new(6, 2, 6, 10) };
        list.Bind(Avalonia.Controls.Documents.TextElement.ForegroundProperty, this.GetResourceObservable("BsText"));   // a phone's page gave the rows no color of their own in the dark
        void Add(long? parent, int depth)
        {
            foreach (var f in kids[parent].OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                if (searching && !keep.Contains(f.Id)) continue;
                var hasKids = kids[f.Id].Any() || items.Any(i => i.Folder == f.Id);
                var open = searching || se.Open.Contains((vault, f.Id));
                list.Children.Add(SeFolderRow(vault, f, depth, Count(f.Id), hasKids, open));
                if (!open) continue;
                Add(f.Id, depth + 1);
                foreach (var i in SeOrder(shownItems.Where(i => i.Folder == f.Id))) list.Children.Add(SeItemRow(i, depth + 1));
            }
        }
        Add(null, 0);
        // what lies in no folder: one row that opens (there may be hundreds), and a place to drop onto ("out of every folder")
        var loose = SeOrder(shownItems.Where(i => i.Folder is null || !byId.ContainsKey(i.Folder.Value))).ToList();
        if (loose.Count > 0 || !searching)
        {
            var open = searching || se.Loose.Contains(vault);
            list.Children.Add(SeLooseRow(vault, loose.Count, open));
            if (open) foreach (var i in loose) list.Children.Add(SeItemRow(i with { Folder = null }, 1));
        }

        // the head: the vault's name; a drop onto it puts things at its top
        var name = new TextBlock { Text = vault, FontWeight = FontWeight.SemiBold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var info = new TextBlock { Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center, Margin = new(8, 0, 0, 0),
            Text = L("{0} Ordner · {1} Einträge", folders.Count, items.Count) };
        var line = new DockPanel();
        DockPanel.SetDock(info, Dock.Right);
        line.Children.Add(info); line.Children.Add(name);
        if (vault == _vault.Name) ToolTip.SetTip(line, L("Der geöffnete Vault"));
        var head = new Border { Padding = new(12, 10), CornerRadius = new(10, 10, 0, 0), Child = line, Background = Brushes.Transparent };
        void PaintHead(bool on) => head.Background = on ? Res("BsAccentSoft") ?? Brushes.Transparent : Brushes.Transparent;
        se.Targets.Add(new SeTarget(head, vault, null, PaintHead));
        head.ContextMenu = new ContextMenu { Items = { MenuAction(L("Neuer Ordner …"), () => SeAskNewFolder(head, vault, null)) } };

        var scroll = new ScrollViewer { Content = list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        se.Scrolls[vault] = scroll;
        var sep = new Border { Height = 1 };
        sep.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsBorder"));
        var card = new DockPanel();
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(sep, Dock.Top);
        card.Children.Add(head); card.Children.Add(sep); card.Children.Add(IsPhone ? list : scroll);
        var box = new Border { CornerRadius = new(12), BorderThickness = new(1), Child = card };
        box.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        box.Bind(Border.BorderBrushProperty, this.GetResourceObservable(vault == _vault.Name ? "BsAccent" : "BsBorder"));
        return box;
    }

    /// <summary>In Bible order; documents after the verses.</summary>
    IEnumerable<SeItem> SeOrder(IEnumerable<SeItem> items)
    {
        var books = _books.Select((b, i) => (b.Id, i)).ToDictionary(x => x.Id, x => x.i);
        return items.OrderBy(i => i.Kind == SeKind.Doc ? 1 : 0)
             .ThenBy(i => i.Ref is { } r ? books.GetValueOrDefault(r.Book, 999) : 0)
             .ThenBy(i => i.Ref?.Chapter ?? 0).ThenBy(i => i.Ref?.Verse ?? 0).ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase);
    }

    bool SeChosen(SeItem item) => _se!.Sel.Any(s => SeSame(s, item));
    static bool SeSame(SeItem a, SeItem b) => a.Vault == b.Vault && a.Kind == b.Kind && a.Id == b.Id;

    /// <summary>The round box to tick at the start of a row.</summary>
    Border SeTick(SeItem item)
    {
        var tick = new TextBlock { Text = "✓", FontSize = 11, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White };
        var size = IsPhone ? 22 : 16;
        var box = new Border { Width = size, Height = size, CornerRadius = new(size / 2.0), BorderThickness = new(1.5), Child = tick, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 0) };
        var on = SeChosen(item);
        tick.IsVisible = on;
        if (on) { box.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccent")); box.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsAccent")); }
        else { box.Background = Brushes.Transparent; box.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsMuted")); }
        // a finger needs more room than the box: the whole start of the row ticks (see SeRowInput)
        return box;
    }

    Control SeFolderRow(string vault, Folder f, int depth, int count, bool hasKids, bool open)
    {
        var se = _se!;
        var item = new SeItem(vault, SeKind.Folder, f.Id, null, f.Name, "", null, f.ParentId);
        var chevron = new TextBlock { Text = hasKids ? (open ? "▾" : "▸") : "", Width = IsPhone ? 22 : 14, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7, FontSize = IsPhone ? 16 : 13 };
        var icon = new Icon { Data = Geometry.Parse(FolderIcon), IconSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 6, 0) };
        var label = new TextBlock { Text = f.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeight.SemiBold };
        var num = new TextBlock { Text = count > 0 ? count.ToString() : "", Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center, Margin = new(6, 0, 0, 0) };
        var tick = SeTick(item);
        var line = new DockPanel();
        DockPanel.SetDock(num, Dock.Right); DockPanel.SetDock(chevron, Dock.Left); DockPanel.SetDock(tick, Dock.Left); DockPanel.SetDock(icon, Dock.Left);
        line.Children.Add(num); line.Children.Add(chevron); line.Children.Add(tick); line.Children.Add(icon); line.Children.Add(label);
        var row = SeRowBox(line, depth, item);
        void Toggle() { if (!se.Open.Add((vault, f.Id))) se.Open.Remove((vault, f.Id)); SeFill(); }
        SeRowInput(row, item, chevronEnd: 8 + depth * 16 + (IsPhone ? 22 : 14), toggle: hasKids ? Toggle : null);
        se.Targets.Add(new SeTarget(row, vault, f.Id, on => SePaint(row, item, on)));
        row.ContextMenu = SeRowMenu(row, item);
        return row;
    }

    Control SeLooseRow(string vault, int count, bool open)
    {
        var se = _se!;
        var chevron = new TextBlock { Text = count > 0 ? (open ? "▾" : "▸") : "", Width = IsPhone ? 22 : 14, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7, FontSize = IsPhone ? 16 : 13 };
        var label = new TextBlock { Text = L("Ohne Ordner"), VerticalAlignment = VerticalAlignment.Center, FontStyle = FontStyle.Italic, Opacity = 0.85 };
        var num = new TextBlock { Text = count > 0 ? count.ToString() : "", Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center };
        var line = new DockPanel();
        DockPanel.SetDock(num, Dock.Right); DockPanel.SetDock(chevron, Dock.Left);
        line.Children.Add(num); line.Children.Add(chevron); line.Children.Add(label);
        ToolTip.SetTip(line, L("Was in keinem Ordner liegt. Hierher ziehen nimmt es aus seinem Ordner."));
        var row = new Border { Padding = new(8, IsPhone ? 10 : 6, 8, IsPhone ? 10 : 6), CornerRadius = new(8), Child = line, Margin = new(0, 4, 0, 1), Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand) };
        row.OnPress((_, e) =>
        {
            if (e.Pointer.Type != PointerType.Touch && !e.GetCurrentPoint(row).Properties.IsLeftButtonPressed) return;
            if (!se.Loose.Add(vault)) se.Loose.Remove(vault);
            SeFill();
        });
        se.Targets.Add(new SeTarget(row, vault, null, on => row.Background = on ? Res("BsAccentSoft") ?? Brushes.Transparent : Brushes.Transparent));
        return row;
    }

    Control SeItemRow(SeItem item, int depth)
    {
        Control mark;
        if (item.Kind == SeKind.Mark)
        {
            var dot = new Border { Width = 10, Height = 10, CornerRadius = new(5), VerticalAlignment = VerticalAlignment.Center, Margin = new(2, 0, 8, 0) };
            dot.Background = Color.TryParse(item.Color ?? "", out var c) ? new SolidColorBrush(c) : Res("BsAccent");
            mark = dot;
        }
        else mark = new Icon { Data = Geometry.Parse(item.Kind == SeKind.Note ? NoteIcon : DocIcon), IconSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 6, 0) };
        var title = new TextBlock { Text = Shorten(item.Title, 160), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var place = new TextBlock { Text = item.Place, Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center, Margin = new(8, 0, 0, 0) };
        var tick = SeTick(item);
        var line = new DockPanel();
        DockPanel.SetDock(place, Dock.Right); DockPanel.SetDock(tick, Dock.Left); DockPanel.SetDock(mark, Dock.Left);
        line.Children.Add(place); line.Children.Add(tick); line.Children.Add(mark); line.Children.Add(title);
        ToolTip.SetTip(line, item.Place + " · " + Shorten(item.Title, 300));
        var row = SeRowBox(line, depth, item);
        row.Padding = new(row.Padding.Left + (IsPhone ? 22 : 14), row.Padding.Top, row.Padding.Right, row.Padding.Bottom);   // under the folder's name, past its arrow
        SeRowInput(row, item, chevronEnd: 0, toggle: null);
        row.ContextMenu = SeRowMenu(row, item);
        return row;
    }

    Border SeRowBox(Control line, int depth, SeItem item)
    {
        var row = new Border { Padding = new(8 + depth * 16, IsPhone ? 9 : 5, 8, IsPhone ? 9 : 5), CornerRadius = new(8), Child = line, Margin = new(0, 1), Cursor = new Cursor(StandardCursorType.Hand) };
        SePaint(row, item, false);
        row.PointerEntered += (_, _) => { if (_se is { Dragging: false }) SePaint(row, item, false, hover: true); };
        row.PointerExited += (_, _) => { if (_se is { Dragging: false }) SePaint(row, item, false); };
        return row;
    }

    void SePaint(Border row, SeItem item, bool target, bool hover = false) =>
        row.Background = target || SeChosen(item) ? Res("BsAccentSoft") ?? Brushes.Transparent : hover ? Res("BsHover") ?? Brushes.Transparent : Brushes.Transparent;

    /// <summary>
    /// A row and the pointer. A mouse: a click chooses the row (Ctrl or Shift: adds it), the arrow of a folder opens it, a double click too,
    /// and pressing and moving drags what is chosen. A finger never drags (it scrolls): a tap on the arrow, or on a folder, opens it, a tap on the
    /// round box or on a mark ticks it.
    /// </summary>
    void SeRowInput(Border row, SeItem item, double chevronEnd, Action? toggle)
    {
        var se = _se!;
        row.PointerPressed += (_, e) =>
        {
            var point = e.GetCurrentPoint(row);
            var x = e.GetPosition(row).X;
            var onTick = x >= chevronEnd - 4 && x < chevronEnd + (IsPhone ? 40 : 26) && item.Kind == SeKind.Folder
                         || item.Kind != SeKind.Folder && x < row.Padding.Left + (IsPhone ? 34 : 24);
            if (e.Pointer.Type == PointerType.Touch)
            {
                TouchTap.Defer(row, e, () =>
                {
                    if (item.Kind != SeKind.Folder || onTick) SeToggle(item);
                    else if (toggle is not null) toggle();
                    else SeToggle(item);
                }, maxMs: 4000);
                return;
            }
            if (point.Properties.IsRightButtonPressed) { if (!SeChosen(item)) { se.Sel.Clear(); se.Sel.Add(item); SeRepaint(); } return; }
            if (!point.Properties.IsLeftButtonPressed) return;
            if (toggle is not null && (x < chevronEnd || e.ClickCount == 2)) { toggle(); e.Handled = true; return; }
            if (onTick || e.KeyModifiers.HasFlag(Mods.Ctrl) || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) { SeToggle(item); e.Handled = true; return; }
            if (!SeChosen(item)) { se.Sel.Clear(); se.Sel.Add(item); SeRepaint(); }
            se.Drag = [.. se.Sel];
            se.Press = item;
            se.From = e.GetPosition(se.Root);
            se.Dragging = false;
            e.Handled = true;
        };
    }

    /// <summary>Moving and letting go are heard at the window: a folder that opens while dragging fills the columns anew, and the row that was pressed is gone.</summary>
    void SeDragInput()
    {
        var se = _se!;
        se.Root.AddHandler(InputElement.PointerMovedEvent, (object? _, PointerEventArgs e) =>
        {
            if (se.Drag is null || e.Pointer.Type == PointerType.Touch) return;
            var p = e.GetPosition(se.Root);
            if (!se.Dragging)
            {
                if (Math.Abs(p.X - se.From.X) < 6 && Math.Abs(p.Y - se.From.Y) < 6) return;
                se.Dragging = true;
                se.GhostText.Text = se.Drag.Count == 1 ? Shorten(se.Drag[0].Title, 40) : L("{0} Einträge", se.Drag.Count);
                se.Ghost.IsVisible = true;
            }
            Canvas.SetLeft(se.Ghost, p.X + 14); Canvas.SetTop(se.Ghost, p.Y + 10);
            var over = SeTargetAt(p);
            if (over != se.Over)
            {
                se.Over?.Highlight(false);
                se.Over = over;
                over?.Highlight(true);
                SeHoverOpen(over);
            }
            SeEdgeScroll(p);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        se.Root.AddHandler(InputElement.PointerReleasedEvent, (object? _, PointerReleasedEventArgs e) =>
        {
            if (se.Drag is null) return;
            var drag = se.Drag; var dragging = se.Dragging; var over = se.Over; var pressed = se.Press;
            se.Drag = null; se.Dragging = false; se.Ghost.IsVisible = false; se.Press = null;
            se.Over?.Highlight(false); se.Over = null; se.Hover?.Stop();
            if (!dragging)
            {
                // a plain click: this row alone
                if (pressed is not null && (se.Sel.Count != 1 || !SeSame(se.Sel[0], pressed))) { se.Sel.Clear(); se.Sel.Add(pressed); SeRepaint(); }
                return;
            }
            if (over is not null) SeMoveTo(drag, over.Vault, over.Folder);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    SeTarget? SeTargetAt(Point p)
    {
        var se = _se!;
        foreach (var t in se.Targets)
        {
            if (!t.Control.IsEffectivelyVisible || t.Control.TranslatePoint(default, se.Root) is not { } tl) continue;
            if (!new Rect(tl, t.Control.Bounds.Size).Contains(p)) continue;
            // a row scrolled out of its column is not there
            if (t.Control.FindAncestorOfType<ScrollViewer>() is { } sv && sv.TranslatePoint(default, se.Root) is { } st && !new Rect(st, sv.Bounds.Size).Contains(p)) continue;
            return t;
        }
        return null;
    }

    /// <summary>A closed folder that the dragged rows rest on for a moment opens.</summary>
    void SeHoverOpen(SeTarget? over)
    {
        var se = _se!;
        se.Hover?.Stop();
        if (over?.Folder is not long f || se.Open.Contains((over.Vault, f))) return;
        se.Hover = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        se.Hover.Tick += (_, _) =>
        {
            se.Hover?.Stop();
            if (!se.Dragging || se.Over != over) return;
            se.Open.Add((over.Vault, f));
            var keep = se.Over;
            SeFill();
            se.Over = SeFindTarget(keep.Vault, keep.Folder);
            se.Over?.Highlight(true);
        };
        se.Hover.Start();
    }

    SeTarget? SeFindTarget(string vault, long? folder) => _se!.Targets.FirstOrDefault(t => t.Vault == vault && t.Folder == folder);

    /// <summary>Near the top or bottom of a column the column scrolls while dragging.</summary>
    void SeEdgeScroll(Point p)
    {
        foreach (var sv in _se!.Scrolls.Values)
        {
            if (sv.TranslatePoint(default, _se.Root) is not { } tl) continue;
            var r = new Rect(tl, sv.Bounds.Size);
            if (p.X < r.Left || p.X > r.Right) continue;
            if (p.Y > r.Top && p.Y < r.Top + 30) sv.Offset = sv.Offset.WithY(Math.Max(0, sv.Offset.Y - 14));
            else if (p.Y < r.Bottom && p.Y > r.Bottom - 30) sv.Offset = sv.Offset.WithY(sv.Offset.Y + 14);
        }
    }

    void SeToggle(SeItem item)
    {
        var se = _se!;
        if (se.Sel.RemoveAll(s => SeSame(s, item)) == 0) se.Sel.Add(item);
        SeRepaint();
    }

    /// <summary>The rows keep their place; only the ticks and the colors of the chosen ones change (filling anew would jump the scroll).</summary>
    void SeRepaint()
    {
        var keep = _se!.Scrolls.ToDictionary(s => s.Key, s => s.Value.Offset);
        SeFill();
        foreach (var (v, o) in keep) if (_se.Scrolls.TryGetValue(v, out var sv)) Dispatcher.UIThread.Post(() => sv.Offset = o, DispatcherPriority.Loaded);
    }

    void SeShowSelection()
    {
        var se = _se!;
        var n = se.Sel.Count;
        var folders = se.Sel.Where(s => s.Kind == SeKind.Folder).ToList();
        se.Rename.IsEnabled = folders.Count == 1 && n == 1;
        se.Delete.IsEnabled = folders.Count > 0 && folders.Count == n;
        se.Move.IsEnabled = n > 0;
        se.Undo.IsEnabled = se.Steps.Count > 0;
        if (se.Steps.Count > 0) ToolTip.SetTip(se.Undo, L("Rückgängig: {0} (Strg+Z)", se.Steps[^1].Text));
        if (se.Toast?.IsEnabled == true) return;   // the note about the last step stays a moment
        se.Info.Text = n == 0
            ? IsPhone ? L("Tippe Einträge an, um sie zu wählen, und verschiebe sie dann. Ein Ordner öffnet sich mit dem Pfeil.")
                      : L("Ziehe Ordner, Markierungen und Notizen auf einen Ordner oder einen Vault. Strg+Klick wählt mehrere. Ganze Ordner wandern mit allem, was darin liegt.")
            : n == 1 ? L("1 gewählt") : L("{0} gewählt", n);
    }

    void SeSay(string text)
    {
        var se = _se!;
        se.Info.Text = text;
        se.Toast?.Stop();
        se.Toast = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        se.Toast.Tick += (_, _) => { se.Toast?.Stop(); SeShowSelection(); };
        se.Toast.Start();
    }

    // ---- moving ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Moves the rows into the folder <paramref name="folder"/> of the vault <paramref name="vault"/> (null = its top). Rows of the same vault are
    /// moved there, rows of another vault are copied over and taken out of theirs (into its trash). Every vault involved is one step of "Rückgängig".
    /// </summary>
    void SeMoveTo(List<SeItem> items, string vault, long? folder)
    {
        var se = _se!;
        VaultStore target;
        try { target = StoreOf(vault); }
        catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { SeSay(L("Der Vault „{0}“ ließ sich nicht öffnen: {1}", vault, NetError.Describe(ex))); return; }
        var undo = new List<Action>();
        int moved = 0, refused = 0;
        var touchesOpen = false;
        foreach (var group in items.GroupBy(i => i.Vault))
        {
            VaultStore from;
            try { from = StoreOf(group.Key); } catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { continue; }
            var folders = group.Where(i => i.Kind == SeKind.Folder).Select(i => i.Id).ToList();
            var marks = group.Where(i => i.Kind == SeKind.Mark).Select(i => i.Id).ToList();
            var notes = group.Where(i => i.Kind == SeKind.Note && i.Ref is not null).Select(i => i.Ref!.Value).ToList();
            var docs = group.Where(i => i.Kind == SeKind.Doc).Select(i => i.Id).ToList();
            MoveReceipt r;
            try
            {
                r = group.Key == vault ? from.MoveInside(folder, folders, marks, notes, docs) : from.MoveToVault(target, folder, folders, marks, notes, docs);
            }
            catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { SeSay(L("Das Verschieben ging nicht: {0}", NetError.Describe(ex))); continue; }
            moved += r.Count; refused += r.Refused;
            if (r.Count == 0) continue;
            touchesOpen |= group.Key == _vault.Name || vault == _vault.Name;
            var t = target;
            undo.Add(() => from.UndoMove(r, r.OtherVault ? t : null));
            // a folder moved into another vault opens there, so the user sees where it went
            if (group.Key != vault) foreach (var f in folders) se.Open.Remove((group.Key, f));
        }
        if (folder is long open) se.Open.Add((vault, open));
        else se.Loose.Add(vault);
        se.Sel.Clear();
        if (moved == 0)
        {
            SeFill();
            SeSay(refused > 0 ? L("Ein Ordner kann nicht in sich selbst oder einen seiner Unterordner.") : L("Liegt schon dort."));
            return;
        }
        var where = folder is long fid && target.GetFolders().FirstOrDefault(f => f.Id == fid) is { } ff ? "„" + ff.Name + "“" : "„" + vault + "“";
        var what = moved == 1 && items.Count == 1 ? "„" + Shorten(items[0].Title, 40) + "“" : L("{0} Einträge", moved);
        undo.Reverse();
        se.Steps.Add((L("{0} nach {1}", what, where), () => { foreach (var u in undo) u(); }));
        SeAfterChange(touchesOpen);
        SeSay(L("{0} nach {1} verschoben.", what, where) + (refused > 0 ? " " + L("Ein Ordner kann nicht in sich selbst oder einen seiner Unterordner.") : ""));
    }

    /// <summary>A menu of every place to move to: each vault with its folders as a tree.</summary>
    void SeMoveMenu(Control anchor)
    {
        var se = _se!;
        var items = se.Sel.ToList();
        if (items.Count == 0) return;
        var list = new StackPanel { Spacing = 1 };
        var fly = new Flyout { Placement = IsPhone ? PlacementMode.Top : PlacementMode.BottomEdgeAlignedLeft };
        Button Place(string text, int depth, bool bold, string vault, long? folder)
        {
            var icon = new Icon { Data = Geometry.Parse(folder is null ? "M3 12l9-8 9 8 M5 10v10h14V10" : FolderIcon), IconSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 0) };
            var label = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal };
            label.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsText"));
            var b = new Button
            {
                Content = new DockPanel { Children = { icon, label } },
                Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new(10 + depth * 16, IsPhone ? 10 : 6, 10, IsPhone ? 10 : 6),
            };
            DockPanel.SetDock(icon, Dock.Left);
            b.Click += (_, _) => { fly.Hide(); SeMoveTo(items, vault, folder); };
            return b;
        }
        foreach (var vault in SeAllVaults())
        {
            List<Folder> folders;
            try { folders = StoreOf(vault).GetFolders(); } catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { continue; }
            list.Children.Add(Place(vault, 0, true, vault, null));
            var kids = folders.ToLookup(f => f.ParentId);
            // a folder can not go into itself or its own sub-folders: those are not offered
            var chosen = items.Where(i => i.Vault == vault && i.Kind == SeKind.Folder).Select(i => i.Id).ToHashSet();
            void Add(long? parent, int depth)
            {
                foreach (var f in kids[parent].OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
                {
                    if (chosen.Contains(f.Id)) continue;
                    list.Children.Add(Place(f.Name, depth, false, vault, f.Id));
                    Add(f.Id, depth + 1);
                }
            }
            Add(null, 1);
        }
        fly.Content = new DockPanel
        {
            Children =
            {
                new TextBlock { Text = items.Count == 1 ? L("„{0}“ verschieben nach …", Shorten(items[0].Title, 40)) : L("{0} Einträge verschieben nach …", items.Count), FontWeight = FontWeight.SemiBold, Margin = new(4, 0, 4, 8), [DockPanel.DockProperty] = Dock.Top },
                new ScrollViewer { Content = list, MaxHeight = IsPhone ? 460 : 520, Width = IsPhone ? 320 : 360 },
            },
        };
        fly.ShowAt(anchor);
    }

    // ---- folders --------------------------------------------------------------------------------------------------------

    /// <summary>Where a new folder goes: into the folder chosen (or the folder of the entry chosen), else at the top of the open vault.</summary>
    void SeNewFolder(Control anchor)
    {
        var se = _se!;
        var first = se.Sel.FirstOrDefault();
        var vault = first?.Vault ?? SeVaults().FirstOrDefault() ?? _vault.Name;
        long? parent = first is null ? null : first.Kind == SeKind.Folder ? first.Id : first.Folder;
        SeAskNewFolder(anchor, vault, parent);
    }

    void SeAskNewFolder(Control anchor, string vault, long? parent)
    {
        var store = StoreOf(vault);
        var where = parent is long p && store.GetFolders().FirstOrDefault(f => f.Id == p) is { } pf ? pf.Name : vault;
        AskFolderName(anchor, L("Neuer Ordner in „{0}“", where), "", name =>
        {
            var made = store.AddFolder(name);
            if (parent is long pp) store.SetFolderParent(made, pp);
            _se!.Steps.Add((L("Neuer Ordner „{0}“", name), () => { if (store.FolderIsEmpty(made)) store.DeleteFolder(made); }));
            if (parent is long op) _se.Open.Add((vault, op));
            _se.Sel.Clear();
            _se.Sel.Add(new SeItem(vault, SeKind.Folder, made, null, name, "", null, parent));
            SeAfterChange(vault == _vault.Name);
            SeSay(L("Ordner „{0}“ angelegt. Zieh jetzt etwas hinein.", name));
        });
    }

    void SeRename(Control anchor)
    {
        var se = _se!;
        if (se.Sel.Count != 1 || se.Sel[0] is not { Kind: SeKind.Folder } f) return;
        var store = StoreOf(f.Vault);
        var old = store.GetFolders().FirstOrDefault(x => x.Id == f.Id)?.Name ?? f.Title;
        AskFolderName(anchor, L("Umbenennen"), old, name =>
        {
            if (name == old) return;
            store.RenameFolder(f.Id, name);
            se.Steps.Add((L("„{0}“ umbenannt", old), () => store.RenameFolder(f.Id, old)));
            se.Sel.Clear();
            SeAfterChange(f.Vault == _vault.Name);
            SeSay(L("„{0}“ heißt jetzt „{1}“.", old, name));
        });
    }

    /// <summary>Deletes the chosen folders; what lies in them moves up one level (nothing is lost), and the folder lies in the trash.</summary>
    void SeDeleteFolders()
    {
        var se = _se!;
        var folders = se.Sel.Where(s => s.Kind == SeKind.Folder).ToList();
        if (folders.Count == 0) return;
        var undo = new List<Action>();
        foreach (var g in folders.GroupBy(f => f.Vault))
        {
            var store = StoreOf(g.Key);
            var trash = g.Select(f => store.TrashFolder(f.Id)).Where(t => t > 0).ToList();
            trash.Reverse();
            undo.Add(() => { foreach (var t in trash) store.RestoreFromTrash(t); });
        }
        var what = folders.Count == 1 ? "„" + Shorten(folders[0].Title, 40) + "“" : L("{0} Ordner", folders.Count);
        se.Steps.Add((L("{0} gelöscht", what), () => { foreach (var u in undo) u(); }));
        se.Sel.Clear();
        SeAfterChange(folders.Any(f => f.Vault == _vault.Name));
        SeSay(L("{0} gelöscht; der Inhalt liegt jetzt eine Ebene höher.", what));
    }

    ContextMenu SeRowMenu(Control row, SeItem item)
    {
        var menu = new ContextMenu();
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            var se = _se!;
            if (!SeChosen(item)) { se.Sel.Clear(); se.Sel.Add(item); SeShowSelection(); }
            if (item.Kind == SeKind.Folder)
            {
                menu.Items.Add(MenuAction(L("Neuer Unterordner …"), () => SeAskNewFolder(row, item.Vault, item.Id)));
                menu.Items.Add(MenuAction(L("Umbenennen (F2)"), () => SeRename(row), se.Sel.Count == 1));
            }
            menu.Items.Add(MenuAction(L("Verschieben nach …"), () => SeMoveMenu(row)));
            if (item.Kind == SeKind.Folder) menu.Items.Add(MenuAction(L("Ordner löschen (Inhalt bleibt)"), SeDeleteFolders, se.Sel.All(s => s.Kind == SeKind.Folder)));
            if (se.Steps.Count > 0) { menu.Items.Add(new Separator()); menu.Items.Add(MenuAction(L("Rückgängig: {0} (Strg+Z)", se.Steps[^1].Text), SeUndo)); }
        };
        menu.Items.Add(new MenuItem());   // a menu without items does not open
        return menu;
    }

    void SeUndo()
    {
        var se = _se!;
        if (se.Steps.Count == 0) return;
        var step = se.Steps[^1];
        se.Steps.RemoveAt(se.Steps.Count - 1);
        try { step.Undo(); }
        catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { SeSay(L("Das ließ sich nicht zurücknehmen: {0}", NetError.Describe(ex))); return; }
        se.Sel.Clear();
        SeAfterChange(true);
        SeSay(L("Zurückgenommen: {0}", step.Text));
    }

    /// <summary>The editor and the rest of the app show the new order (the explorer, the lists of marks, the marks in the text).</summary>
    async void SeAfterChange(bool openVault)
    {
        SeRepaint();
        if (!openVault) return;
        if (_exBuilt) AfterExplorerChange();
        else { UpdateVaultTopText(); RefreshCollection(); RefreshNotesTree(); }
        LoadChapterMarks();
        await RedrawChapterAsync();
        RefreshCells();
    }
}
