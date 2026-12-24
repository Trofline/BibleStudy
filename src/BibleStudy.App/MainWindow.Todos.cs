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
/// The checklist: tasks with sub-tasks, an optional due date and verse, your own order, progress, and a place for what is done.
/// </summary>
public partial class MainWindow
{
    string? _todoEditing;      // the line that is being edited right now (vault and id: two vaults can have the same id)
    string? _todoAddingTo;     // the task that shows an input line for a new sub-task
    bool _todoDoneOpen;
    bool _todoAllSyncing;
    CheckBox? _todoPopupAll;

    /// <summary>The to-dos of one vault, sorted into what is open and done; with "all vaults" on there is one group per vault.</summary>
    sealed record TodoGroup(string Name, VaultStore Store, List<TodoItem> All, ILookup<long, TodoItem> Kids, List<TodoItem> Open, List<TodoItem> Finished);

    static string TodoKey(string vault, long id) => vault + "|" + id;

    StackPanel? _todoPopupList;   // the list inside the open to-do popup (null while closed)
    TextBlock? _todoPopupCount;

    void InitTodos()
    {
        TodoAddBtn.Click += (_, _) => AddTodo();
        TodoTopBtn.Click += (_, _) => ShowTodoPopup();
        TodoAllVaultsCheck.IsChecked = _settings.TodosAllVaults;
        if (!IsPhone) { TodoAllVaultsCheck.MaxWidth = 340; TodoAllVaultsCheck.HorizontalAlignment = HorizontalAlignment.Left; }   // (the switch stands beside its text, not at the far edge of a wide page)
        TodoAllVaultsCheck.IsCheckedChanged += (_, _) => SetTodosAllVaults(TodoAllVaultsCheck.IsChecked == true);
        if (AppPlatform.IsMobile)
        {
            // a phone: the verse and the date for a new to-do show up once something is typed; "all vaults" only where there are several.
            // The list began 300 px down the screen.
            var options = TodoVerseCheck.Parent as Control;
            void Fit()
            {
                if (!IsPhone) { if (options is not null) options.IsVisible = true; TodoAllVaultsCheck.IsVisible = true; return; }
                if (options is not null) options.IsVisible = !string.IsNullOrEmpty(TodoBox.Text) || TodoDue.SelectedDate is not null || TodoVerseCheck.IsChecked == true;
                TodoAllVaultsCheck.IsVisible = VaultNames().Count() > 1 || TodoAllVaultsCheck.IsChecked == true;
            }
            TodoBox.TextChanged += (_, _) => Fit();
            TodoBox.GotFocus += (_, _) => Fit();
            TodoDue.SelectedDateChanged += (_, _) => Fit();
            TodoAllVaultsCheck.AttachedToVisualTree += (_, _) => Fit();
            Fit();
        }
    }

    /// <summary>
    /// The same checklist as a small window from the top bar: write something, press Enter, tick it off. Reachable from everywhere.
    /// On a phone it comes up as a sheet: the window was wider than the screen, with the buttons beyond the right edge.
    /// </summary>
    void ShowTodoPopup()
    {
        var phone = IsPhone;
        var box = new TextBox { PlaceholderText = phone ? L("Neues To-do …") : L("Neues To-do… (Enter)"), Padding = new(12, 9, 46, 9) };
        var add = new Button { Classes = { "primary", "todoadd" }, Content = new Icon { Data = Geo(IcoPlus), IconSize = 16 } };
        ToolTip.SetTip(add, L("Hinzufügen"));
        Avalonia.Automation.AutomationProperties.SetName(add, L("Hinzufügen"));
        void Add()
        {
            if (string.IsNullOrWhiteSpace(box.Text)) return;
            _vault.AddTodo(box.Text, null); box.Text = ""; RefreshTodos(); box.Focus();
        }
        add.Click += (_, _) => Add();
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Add(); } };
        var list = new StackPanel();
        var count = new TextBlock { Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center };
        var allVaults = new CheckBox { Classes = { "switch" }, Content = L("Alle Vaults"), IsChecked = _settings.TodosAllVaults, IsVisible = _settings.TodosAllVaults || VaultNames().Count() > 1 };
        ToolTip.SetTip(allVaults, L("Zeigt auch die To-dos der anderen Vaults. Sie lassen sich hier genauso abhaken, ändern und löschen; neue To-dos kommen in den aktiven Vault."));
        allVaults.IsCheckedChanged += (_, _) => SetTodosAllVaults(allVaults.IsChecked == true);
        DockPanel.SetDock(allVaults, Dock.Right);
        var input = new Panel { Children = { box, add } };
        var about = new DockPanel { Margin = new(2, 6, 0, 2), MinHeight = 32, Children = { allVaults, count } };
        void Closed() { _todoPopupList = null; _todoPopupCount = null; _todoPopupAll = null; _todoEditing = null; _todoAddingTo = null; }
        _todoPopupList = list; _todoPopupCount = count; _todoPopupAll = allVaults;
        RefreshTodos();
        if (phone)
        {
            var sheet = new StackPanel { Children = { input, about, list } };
            sheet.DetachedFromVisualTree += (_, _) => { if (ReferenceEquals(_todoPopupList, list)) Closed(); };
            ShowSheet(L("Meine To-dos"), sheet);
            return;   // (without the keyboard at once: mostly one comes to look or to tick something off)
        }
        var title = new TextBlock { Text = L("Meine To-dos"), FontSize = 17, FontWeight = FontWeight.SemiBold, Margin = new(0, 0, 0, 10) };
        var body = new StackPanel { Width = 420, Children = { title, input, about, new ScrollViewer { Content = list, MaxHeight = Math.Max(200, Bounds.Height - 340), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } } };
        var flyout = Dropping(new Flyout { Content = body, Placement = PlacementMode.BottomEdgeAlignedRight });
        flyout.Closed += (_, _) => Closed();
        flyout.ShowAt(Anchor(TodoTopBtn));
        box.Focus();
    }

    void AddTodo()
    {
        var text = TodoBox.Text?.Trim();
        if (string.IsNullOrEmpty(text)) return;
        VerseRef? r = TodoVerseCheck.IsChecked == true && _selected is int v ? new VerseRef(_curBook, _curChapter, v) : null;
        _vault.AddTodo(text, r, null, TodoDue.SelectedDate is { } d ? DateOnly.FromDateTime(d.Date) : null);
        TodoBox.Text = ""; TodoDue.SelectedDate = null;
        RefreshTodos();
    }

    /// <summary>The vaults whose to-dos show: the active one, and with "all vaults" on every other vault that has any.</summary>
    List<TodoGroup> TodoGroups()
    {
        var names = _settings.TodosAllVaults ? [_vault.Name, .. VaultNames().Where(n => n != _vault.Name && !IsGuestVault(n))] : new List<string> { _vault.Name };
        var groups = new List<TodoGroup>();
        foreach (var name in names)
        {
            try
            {
                var store = StoreOf(name);
                var all = store.GetTodos();
                if (all.Count == 0 && name != _vault.Name) continue;
                var ids = all.Select(t => t.Id).ToHashSet();
                var kids = all.Where(t => t.ParentId is long p && ids.Contains(p)).ToLookup(t => t.ParentId!.Value);
                var tops = all.Where(t => t.ParentId is not long p || !ids.Contains(p)).ToList();
                groups.Add(new TodoGroup(name, store, all, kids, tops.Where(t => !t.Done).ToList(), tops.Where(t => t.Done).ToList()));
            }
            catch { /* a vault that cannot be read just does not show */ }
        }
        return groups;
    }

    /// <summary>"All vaults" for the to-dos on or off (the checkbox of the list and the one of the small window stay equal).</summary>
    void SetTodosAllVaults(bool on)
    {
        if (_todoAllSyncing) return;
        _todoAllSyncing = true;
        try { TodoAllVaultsCheck.IsChecked = on; if (_todoPopupAll is not null) _todoPopupAll.IsChecked = on; }
        finally { _todoAllSyncing = false; }
        if (_settings.TodosAllVaults == on) return;
        _settings.TodosAllVaults = on; SaveSettings();
        RefreshTodos();
    }

    void RefreshTodos()
    {
        var groups = TodoGroups();
        var total = groups.Sum(g => g.All.Count);
        var done = groups.Sum(g => g.All.Count(t => t.Done));
        TodoBar.Maximum = Math.Max(1, total); TodoBar.Value = done;
        TodoCount.Text = total == 0 ? "" : L("{0} von {1} erledigt", done, total);
        if (TodoBar.Parent is Control barRow) barRow.IsVisible = total > 0;   // an empty bar with no to-dos says nothing
        if (_todoPopupCount is not null) _todoPopupCount.Text = TodoCount.Text;
        FillTodos(TodoPanel, groups);
        if (_todoPopupList is not null) FillTodos(_todoPopupList, groups);
    }

    void FillTodos(Panel panel, List<TodoGroup> groups)
    {
        panel.Children.Clear();
        if (groups.All(g => g.All.Count == 0))
        {
            panel.Children.Add(EmptyState.Make(EmptyState.TodoIcon, L("Noch keine To-dos"), L("Noch keine To-dos. Schreibe oben eins hinein, z. B. „Römer 8 vergleichen“; auf Wunsch hängt es den angeklickten Vers an und ein Datum.")));
            return;
        }
        var named = _settings.TodosAllVaults && groups.Count > 1;   // with several vaults each one has a heading
        foreach (var g in groups.Where(g => g.All.Count > 0))
        {
            if (named) panel.Children.Add(TodoHeading(g.Name, g.Open.Count, panel.Children.Count == 0));
            if (g.Open.Count > 0)
            {
                var open = new StackPanel();
                for (var i = 0; i < g.Open.Count; i++) AddTodoWithKids(open, g, g.Open[i], i, g.Open.Count);
                panel.Children.Add(new Border { Classes = { "owncard" }, Child = open, Margin = new(0, 2, 0, 0) });
            }
            if (g.Finished.Count > 0) panel.Children.Add(FinishedTodos(g));
        }
    }

    Control TodoHeading(string text, int count, bool first)
    {
        var name = new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var number = new TextBlock { Text = count > 0 ? count.ToString() : "", Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(number, Dock.Right);
        return new DockPanel { Margin = new(4, first ? 2 : 16, 8, 4), Children = { number, name } };
    }

    /// <summary>What is done, folded away under the open ones; opened, it can be cleared.</summary>
    Control FinishedTodos(TodoGroup g)
    {
        var chevron = new Icon { Data = Geo(_todoDoneOpen ? "M6 9l6 6 6-6" : IcoChevron), IconSize = 14, VerticalAlignment = VerticalAlignment.Center };
        var fold = new Button
        {
            Classes = { "ghost" }, MinHeight = 0, Height = 34, Padding = new(6, 0), VerticalContentAlignment = VerticalAlignment.Center,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { chevron, new TextBlock { Text = L("Erledigt ({0})", g.Finished.Count), FontSize = 13, VerticalAlignment = VerticalAlignment.Center } } },
        };
        fold.Click += (_, _) => { _todoDoneOpen = !_todoDoneOpen; RefreshTodos(); };
        var head = new DockPanel { LastChildFill = false, Margin = new(0, 4, 0, 0), Children = { fold } };
        var all = new StackPanel { Children = { head } };
        if (!_todoDoneOpen) return all;
        var clear = new Button { Content = L("Erledigte entfernen"), Classes = { "ghost" }, MinHeight = 0, Height = 34, Padding = new(8, 0), FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center };
        clear.Click += (_, _) => { g.Store.ClearDoneTodos(); RefreshTodos(); };
        DockPanel.SetDock(clear, Dock.Right);
        head.Children.Add(clear);
        var list = new StackPanel();
        for (var i = 0; i < g.Finished.Count; i++) AddTodoWithKids(list, g, g.Finished[i], i, g.Finished.Count);
        all.Children.Add(new Border { Classes = { "owncard" }, Child = list });
        return all;
    }

    void AddTodoWithKids(Panel into, TodoGroup g, TodoItem t, int index, int count)
    {
        if (into.Children.Count > 0) into.Children.Add(new Border { Classes = { "ownline" }, Margin = new(42, 0, 0, 0) });
        into.Children.Add(TodoRow(g, t, false, index, count));
        var mine = g.Kids[t.Id].ToList();
        for (var i = 0; i < mine.Count; i++) into.Children.Add(TodoRow(g, mine[i], true, i, mine.Count));
        if (_todoAddingTo == TodoKey(g.Name, t.Id)) into.Children.Add(SubTaskInput(g, t.Id));
    }

    Control SubTaskInput(TodoGroup g, long parent)
    {
        var box = new TextBox { PlaceholderText = L("Teil-To-do, Enter zum Hinzufügen (Esc: abbrechen)"), Margin = new(42, 2, 10, 8) };
        box.AttachedToVisualTree += (_, _) => box.Focus();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; _todoAddingTo = null; RefreshTodos(); }
            else if (e.Key == Key.Enter) { e.Handled = true; if (!string.IsNullOrWhiteSpace(box.Text)) g.Store.AddTodo(box.Text, null, parent); RefreshTodos(); }   // stays open for the next one
        };
        return box;
    }

    Control TodoRow(TodoGroup g, TodoItem t, bool child, int index, int count)
    {
        var id = t.Id;
        var store = g.Store;   // every to-do changes in its own vault
        var key = TodoKey(g.Name, id);
        var today = DateOnly.FromDateTime(DateTime.Today);
        // the text over the whole width; the date and the verse below it, one button for everything else
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new(child ? 40 : 12, 2, 4, 2), MinHeight = IsPhone ? 44 : 36 };

        Control left;
        if (_todoEditing == key)
        {
            var edit = new TextBox { Text = t.Text, AcceptsReturn = false };
            edit.AttachedToVisualTree += (_, _) => { edit.Focus(); edit.SelectAll(); };
            void Finish(bool save)
            {
                if (_todoEditing != key) return;
                _todoEditing = null;
                if (save) store.SetTodoText(id, edit.Text ?? "");
                RefreshTodos();
            }
            edit.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; Finish(true); }
                else if (e.Key == Key.Escape) { e.Handled = true; Finish(false); }
            };
            edit.LostFocus += (_, _) =>
            {
                if (edit.IsAttachedToVisualTree()) { Finish(true); return; }
                // the list is being taken down right now (the to-do popup closes, the side bar shows another page): rebuilding it in
                // the middle of that threw "Index was out of range" and could close the app (issue #170). Save now, rebuild after.
                if (_todoEditing != key) return;
                _todoEditing = null;
                store.SetTodoText(id, edit.Text ?? "");
                Dispatcher.UIThread.Post(RefreshTodos);
            };
            left = edit;
        }
        else
        {
            var label = new TextBlock { Text = t.Text, TextWrapping = TextWrapping.Wrap, Opacity = t.Done ? 0.55 : 1, TextDecorations = t.Done ? TextDecorations.Strikethrough : null };
            var check = new CheckBox { Classes = { "todo" }, IsChecked = t.Done, Content = label, VerticalAlignment = VerticalAlignment.Center };
            check.IsCheckedChanged += (_, _) => { store.SetTodoDone(id, check.IsChecked == true); if (check.IsChecked == true) TickSound(); RefreshTodos(); };
            left = check;
        }
        row.Children.Add(left);

        var meta = new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Margin = new(28, 0, 0, 8) };
        if (g.Kids[id].ToList() is { Count: > 0 } parts)
            meta.Children.Add(new TextBlock { Text = L("{0} von {1} erledigt", parts.Count(p => p.Done), parts.Count), FontSize = 12, Foreground = Res("BsMuted"), VerticalAlignment = VerticalAlignment.Center });
        if (t.Due is { } due && !t.Done)
        {
            var late = due < today;
            var text = due == today ? L("heute") : due == today.AddDays(1) ? L("morgen") : due.ToString("d", Loc.Culture);
            var badge = new TextBlock { Text = text, FontSize = 12, FontWeight = late ? FontWeight.SemiBold : FontWeight.Normal, Foreground = late ? new SolidColorBrush(Color.Parse("#E5484D")) : Res("BsMuted"), VerticalAlignment = VerticalAlignment.Center };
            if (late) ToolTip.SetTip(badge, L("Überfällig"));
            meta.Children.Add(badge);
        }
        else if (t.Due is { } doneDue) meta.Children.Add(new TextBlock { Text = doneDue.ToString("d", Loc.Culture), FontSize = 12, Opacity = 0.5, VerticalAlignment = VerticalAlignment.Center });
        if (t.Ref is { } r)
        {
            var link = new Button
            {
                Classes = { "tinted" }, FontSize = 12, Padding = new(9, 2), MinHeight = IsPhone ? 30 : 24, CornerRadius = new(15), VerticalContentAlignment = VerticalAlignment.Center,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { new Icon { Data = Geo(IcoBook), IconSize = 12, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = Label(r), VerticalAlignment = VerticalAlignment.Center } } },
            };
            ToolTip.SetTip(link, L("Zur Stelle springen"));
            link.Click += async (_, _) => await GoToAsync(r.Book, r.Chapter, r.Verse);
            meta.Children.Add(link);
        }

        var more = new Button { Classes = { "tool" }, Width = IsPhone ? 40 : 30, Height = IsPhone ? 40 : 30, VerticalAlignment = VerticalAlignment.Center, Content = new Icon { Data = Geometry.Parse("M5 12h.01 M12 12h.01 M19 12h.01"), IconSize = 16 } };
        ToolTip.SetTip(more, L("Mehr: bearbeiten, Teil-To-do, Datum, verschieben, löschen"));
        var menu = new MenuFlyout();   // a flyout of its own: a context menu attached to the row cannot be opened on another control
        MenuItem Item(string header, Action act) { var m = new MenuItem { Header = header }; m.Click += (_, _) => act(); menu.Items.Add(m); return m; }
        Item(L("Bearbeiten"), () => { _todoEditing = key; RefreshTodos(); });
        if (!child) Item(L("Teil-To-do hinzufügen"), () => { _todoAddingTo = key; RefreshTodos(); });
        Item(L("Fälligkeitsdatum …"), () => ChooseTodoDue(more, store, t));
        if (index > 0) Item(L("Nach oben"), () => { store.MoveTodo(id, -1); RefreshTodos(); });
        if (index < count - 1) Item(L("Nach unten"), () => { store.MoveTodo(id, 1); RefreshTodos(); });
        if (t.Ref is null && _selected is int sel) Item(L("Angeklickten Vers anhängen"), () => { store.SetTodoRef(id, new VerseRef(_curBook, _curChapter, sel)); RefreshTodos(); });
        // into another vault: with its sub-tasks, its tick, verse and date
        var targets = VaultNames().Where(n => n != g.Name && !IsGuestVault(n)).ToList();
        if (targets.Count > 0)
        {
            var move = new MenuItem { Header = child ? L("Als To-do in anderen Vault verschieben") : L("In anderen Vault verschieben") };
            foreach (var name in targets)
            {
                var target = name;
                var m = new MenuItem { Header = target };
                m.Click += (_, _) =>
                {
                    try
                    {
                        if (store.MoveTodoTo(StoreOf(target), id)) StatusText.Text = L("To-do nach „{0}“ verschoben.", target);
                    }
                    catch (Exception ex) { ErrorLog.Write(ex); StatusText.Text = L("Verschieben nicht möglich: ") + NetError.Describe(ex); }
                    RefreshTodos();
                };
                move.Items.Add(m);
            }
            menu.Items.Add(move);
        }
        more.Click += (_, _) => menu.ShowAt(more);
        row.ContextFlyout = menu;
        menu.Items.Add(new Separator());
        Item(child ? L("Teil-To-do löschen") : L("To-do löschen (mit seinen Teil-To-dos)"), () => { store.DeleteTodo(id); RefreshTodos(); });

        Grid.SetColumn(more, 1);
        row.Children.Add(more);
        if (meta.Children.Count > 0)
        {
            row.RowDefinitions = new RowDefinitions("Auto,Auto");
            Grid.SetRow(meta, 1); Grid.SetRowSpan(more, 2);
            row.Children.Add(meta);
        }
        return row;
    }

    void ChooseTodoDue(Control anchor, VaultStore store, TodoItem t)
    {
        var calendar = new Calendar { SelectedDate = t.Due is { } d ? d.ToDateTime(TimeOnly.MinValue) : null };
        var none = new Button { Content = L("Kein Datum"), HorizontalAlignment = HorizontalAlignment.Left };
        var flyout = new Flyout { Content = new StackPanel { Spacing = 6, Children = { calendar, none } } };
        calendar.SelectedDatesChanged += (_, _) =>
        {
            if (calendar.SelectedDate is not { } picked) return;
            flyout.Hide(); store.SetTodoDue(t.Id, DateOnly.FromDateTime(picked.Date)); RefreshTodos();
        };
        none.Click += (_, _) => { flyout.Hide(); store.SetTodoDue(t.Id, null); RefreshTodos(); };
        flyout.ShowAt(anchor);
    }
}
