using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using BibleStudy.Core.Import;
using BibleStudy.Core.Storage;
using BibleStudy.Core.Thoughts;

namespace BibleStudy.App;

/// <summary>A passage that was looked up: its key ("EPH 2:8-10"), how it is written, and its words.</summary>
public sealed record ThoughtPassage(string Ref, string Place, string Translation, string Language, ThoughtText Words, bool Shortened);

/// <summary>What the page of the structures needs from the program around it.</summary>
public sealed class ThoughtHost
{
    public required bool Phone { get; init; }
    public required Func<VaultStore> Vault { get; init; }
    public required Func<string, string> Place { get; init; }
    public required Func<string, Task<ThoughtPassage?>> Find { get; init; }
    /// <summary>What stands in the field for a new one at first: the verses chosen in the text.</summary>
    public required Func<string> Suggest { get; init; }
    public required Action<string> OpenPlace { get; init; }
    public required Action<string> Say { get; init; }
    public required Action<string, Func<Task>> SayWithUndo { get; init; }
    public required Action<RenderTargetBitmap, string> SavePicture { get; init; }
    public required Action<string, string> SaveDocument { get; init; }
    public required FontFamily Serif { get; init; }
    public required Func<bool, (FontFamily Face, double Size)> Letters { get; init; }
}

/// <summary>
/// "Gedankengang": a passage cut into lines, each set in under the line it hangs on, with its connecting words ("denn", "damit", "aber") in colour, so that the argument is seen.
/// First all of them, then the one that is open.
/// </summary>
public sealed class ThoughtView : UserControl
{
    public const string IcoThought = "M4 5h11 M8 10h12 M8 15h9 M12 20h8 M4 8v5a2 2 0 0 0 2 2";
    const string IcoCut = "M4 6h16 M4 18h9 M20 10v3a2 2 0 0 1-2 2H8 M11 12l-3 3 3 3", IcoJoinUp = "M4 6h16 M4 18h7 M18 18v-7 M15 13.5l3-3 3 3", IcoOut = "M4 5h16 M11 10h9 M11 14h9 M4 19h16 M7 9.5L4.5 12 7 14.5", IcoIn = "M4 5h16 M11 10h9 M11 14h9 M4 19h16 M4.5 9.5L7 12l-2.5 2.5",
        IcoKind = "M10 13a5 5 0 0 0 7.5.5l3-3a5 5 0 0 0-7-7L12 5 M14 11a5 5 0 0 0-7.5-.5l-3 3a5 5 0 0 0 7 7L12 19", IcoUndo = "M9 14L4 9l5-5 M4 9h10a6 6 0 0 1 0 12h-3", IcoRedo = "M15 14l5-5-5-5 M20 9H10a6 6 0 0 0 0 12h3",
        IcoMore = "M4 12a1 1 0 1 0 2 0a1 1 0 1 0-2 0z M11 12a1 1 0 1 0 2 0a1 1 0 1 0-2 0z M18 12a1 1 0 1 0 2 0a1 1 0 1 0-2 0z", IcoTrash = "M3 6h18 M8 6V4h8v2 M6 6l1 15h10l1-15", IcoCopy = "M9 9h11v11H9z M5 15H4a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1h10a1 1 0 0 1 1 1v1",
        IcoAgain = "M3 12a9 9 0 1 0 3-6.7L3 8 M3 3v5h5";

    public event Action? CloseRequested;

    readonly ThoughtHost _host;
    readonly Panel _root = new();
    readonly ScrollViewer _list = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    readonly DockPanel _page = new() { IsVisible = false };
    readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = true };
    readonly ThoughtBoard _board;
    readonly Border _sheet;
    readonly TextBlock _place = new() { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap }, _hint = new() { FontSize = 12.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBox _title;
    readonly Button _undo, _redo, _cut, _join, _outer, _inner, _kind, _noteBtn;
    readonly Stack<ThoughtMap> _back = new(), _forth = new();
    TextBox? _newBox;
    string? _open;
    ThoughtMap? _map;
    int? _line, _word, _noting;
    MenuFlyout? _menu;

    public string? OpenUid => _open;
    public ThoughtMap? Map => _map;
    /// <summary>The line and the word that are chosen.</summary>
    public (int? Line, int? Word) Chosen => (_line, _word);

    public ThoughtView(ThoughtHost host)
    {
        _host = host;
        _title = new TextBox { FontSize = 16, FontWeight = FontWeight.SemiBold, BorderThickness = default, Background = Brushes.Transparent, Padding = new(8, 6), VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 120, PlaceholderText = L("Name des Gedankengangs"), MinWidth = 60, MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Left };
        _title.Styles.Add(new Style(x => x.OfType<TextBox>().Template().OfType<Border>().Name("PART_BorderElement")) { Setters = { new Setter(Border.BackgroundProperty, Brushes.Transparent), new Setter(Border.BorderBrushProperty, Brushes.Transparent), new Setter(Border.BoxShadowProperty, default(BoxShadows)) } });
        AutomationProperties.SetName(_title, L("Name des Gedankengangs"));
        TreeSafe.OnLeave(_title, Rename);
        _title.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; _scroll.Focus(); } };
        _undo = Tool(IcoUndo, L("Rückgängig"), Undo); _redo = Tool(IcoRedo, L("Wiederholen"), Redo);
        var all = Tool("M15 18l-6-6 6-6", L("Alle Gedankengänge"), ShowList);
        var more = Tool(IcoMore, L("Mehr"), () => { }); more.Click += (_, _) => { if (_open is { } uid) MoreMenu(uid, more, inside: true); };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { _undo, _redo, more } };
        var bar = new DockPanel { Children = { all, right, _title } };
        DockPanel.SetDock(all, Dock.Left); DockPanel.SetDock(right, Dock.Right);
        var head = Bar(bar, new(0, 0, 0, 1)); DockPanel.SetDock(head, Dock.Top);

        // the bar below: what can be done with the chosen line
        var things = new StackPanel { Orientation = Orientation.Horizontal, Spacing = host.Phone ? 0 : 2, HorizontalAlignment = HorizontalAlignment.Center };
        Button Thing(string icon, string name, string tip, Action act)
        {
            var label = new TextBlock { Text = name, FontSize = host.Phone ? 10 : 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var sign = new Icon { Data = Geometry.Parse(icon), IconSize = host.Phone ? 20 : 17, HorizontalAlignment = HorizontalAlignment.Center };
            var b = new Button
            {
                Classes = { "ghost" }, CornerRadius = new(12), Padding = host.Phone ? new(2, 6, 2, 4) : new(11, 8), Width = host.Phone ? 58 : double.NaN, MinHeight = host.Phone ? 48 : 0, HorizontalContentAlignment = HorizontalAlignment.Center, Focusable = false,
                Content = new StackPanel { Orientation = host.Phone ? Orientation.Vertical : Orientation.Horizontal, Spacing = host.Phone ? 3 : 7, Children = { sign, host.Phone ? MainWindow.Fitted(label) : label } },
            };
            ToolTip.SetTip(b, tip); AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => act();
            things.Children.Add(b);
            return b;
        }
        _cut = Thing(IcoCut, L("Neue Zeile"), L("Am gewählten Wort eine neue Zeile beginnen (Enter)"), Cut);
        _join = Thing(IcoJoinUp, L("Anhängen"), L("An die Zeile darüber anhängen (Rücktaste)"), JoinUp);
        _outer = Thing(IcoOut, L("Ausrücken"), L("Weiter nach links, mit allem, was daran hängt (Umschalt + Tab)"), () => Shift(-1));
        _inner = Thing(IcoIn, L("Einrücken"), L("Unter die Zeile darüber, mit allem, was daran hängt (Tab)"), () => Shift(1));
        _kind = Thing(IcoKind, L("Verbindung"), L("Was die Zeile zum Gedanken beiträgt: Grund, Absicht, Gegensatz …"), () => { if (_line is { } l) KindMenu(l, _kind!); });
        _noteBtn = Thing(MainWindow.IcoNote, L("Notiz"), L("Notiz zu dieser Zeile"), () => { if (_line is { } l) EditNote(l); });
        _hint.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        var foot = Bar(new StackPanel { Spacing = 2, Children = { _hint, things } }, new(0, 1, 0, 0)); DockPanel.SetDock(foot, Dock.Bottom);

        _board = new ThoughtBoard { Phone = host.Phone };
        _board.Pressed += (line, word) => { CloseNote(); Choose(line, word == line ? null : word); _scroll.Focus(); };
        _board.Doubled += (_, word) => { if (_map?.CanSplit(word) == true) { _word = word; Cut(); } };
        _board.KindPressed += (line, at) => { CloseNote(); Choose(line, null); KindMenu(line, _board.RowOf(line) as Control ?? at); };
        _board.NotePressed += EditNote;
        var side = host.Phone ? 10 : 36;
        _sheet = new Border { Padding = new(side, host.Phone ? 12 : 22, side, 28), MaxWidth = 1100, HorizontalAlignment = HorizontalAlignment.Stretch, Child = new StackPanel { Spacing = 10, Children = { _place, _board } } };
        _sheet.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsBackground"));
        _scroll.Content = _sheet;
        _page.Children.Add(head); _page.Children.Add(foot); _page.Children.Add(_scroll);
        _root.Children.Add(_list); _root.Children.Add(_page);
        Content = _root;
    }

    Border Bar(Control child, Thickness line)
    {
        var b = new Border { BorderThickness = line, Padding = new(_host.Phone ? 4 : 10, 5), Child = child };
        b.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        b.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        return b;
    }

    Button Tool(string icon, string name, Action act)
    {
        var size = _host.Phone ? 44 : 34;
        var b = new Button { Classes = { "tool" }, Width = size, Height = size, Content = new Icon { Data = Geometry.Parse(icon), IconSize = 17 }, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(b, name); AutomationProperties.SetName(b, name);
        b.Click += (_, _) => act();
        return b;
    }

    // ---- the list of all ------------------------------------------------------------------------------------------------------

    public void Enter()
    {
        if (_open is { } uid && _host.Vault().GetThoughts().Any(t => t.Uid == uid)) Reload(); else ShowList();
    }

    public void ShowList()
    {
        Leave(); _open = null; _map = null;
        _page.IsVisible = false; _list.IsVisible = true;
        BuildList();
    }

    void BuildList()
    {
        var vault = _host.Vault(); var all = vault.GetThoughts(); var gone = vault.GetThoughts(gone: true); var typed = _newBox?.Text;
        var side = _host.Phone ? 16 : 32;
        var stack = new StackPanel { Margin = new(side, _host.Phone ? 12 : 20, side, 40), Spacing = 14, MaxWidth = 860 };
        var back = new Button { Content = L("← Zum Text"), HorizontalAlignment = HorizontalAlignment.Left }; back.Click += (_, _) => CloseRequested?.Invoke();
        stack.Children.Add(back);
        stack.Children.Add(new TextBlock { Text = L("Gedankengang"), FontFamily = _host.Serif, FontSize = _host.Phone ? 26 : 32, FontWeight = FontWeight.SemiBold });
        stack.Children.Add(new TextBlock { Text = L("Zerlege einen Abschnitt in Zeilen und sieh, wie ein Gedanke am anderen hängt: Was ist die Aussage, was der Grund, was das Ziel?"), TextWrapping = TextWrapping.Wrap });

        // a new one: the passage and off it goes
        _newBox = new TextBox { Text = typed is { Length: > 0 } ? typed : _host.Suggest(), PlaceholderText = L("Stelle, z. B. Eph 2,1-10"), FontSize = 15, MinWidth = 120 };
        AutomationProperties.SetName(_newBox, L("Bibelstelle für den neuen Gedankengang"));
        var make = new Button { Classes = { "primary" }, Content = L("In Zeilen zerlegen"), VerticalAlignment = VerticalAlignment.Center, Margin = new(8, 0, 0, 0) };
        make.Click += (_, _) => _ = MakeAsync(_newBox.Text ?? "");
        _newBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _ = MakeAsync(_newBox.Text ?? ""); } };
        var row = new DockPanel { MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Stretch, Children = { make, _newBox } }; DockPanel.SetDock(make, Dock.Right);
        stack.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Left, Width = _host.Phone ? double.NaN : 560, Child = row });
        if (_host.Phone) ((Border)stack.Children[^1]).HorizontalAlignment = HorizontalAlignment.Stretch;

        foreach (var t in all) stack.Children.Add(Card(t, vault));
        if (gone.Count > 0)
        {
            stack.Children.Add(new TextBlock { Text = L("Zuletzt gelöscht"), FontWeight = FontWeight.SemiBold, FontSize = 15, Margin = new(0, 14, 0, -6) });
            stack.Children.Add(new TextBlock { Text = L("Gelöschte Gedankengänge kannst du {0} Tage lang zurückholen.", VaultStore.CanvasKeepDays), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, -6) });
            foreach (var t in gone)
            {
                var again = new Button { Content = L("Wiederherstellen"), VerticalAlignment = VerticalAlignment.Center };
                again.Click += (_, _) => { _host.Vault().SetThoughtGone(t.Uid, false); BuildList(); };
                var line = new DockPanel { MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left, Children = { again, new TextBlock { Text = NameOf(t), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(0, 0, 16, 0), MinWidth = 160 } } };
                DockPanel.SetDock(again, Dock.Right);
                stack.Children.Add(line);
            }
        }
        _list.Content = stack;
    }

    /// <summary>The list with this passage in the field, to be made longer.</summary>
    public void Ask(string place)
    {
        ShowList();
        if (_newBox is not { } box) return;
        box.Text = place;
        Dispatcher.UIThread.Post(() => { box.Focus(); box.CaretIndex = place.Length; }, DispatcherPriority.Background);
    }

    static string NameOf(ThoughtInfo t) => t.Title.Length > 0 ? t.Title : L("Ohne Namen");

    Control Card(ThoughtInfo t, VaultStore vault)
    {
        var place = _host.Place(t.Ref); var words = vault.GetThought(t.Uid)?.Words.Text ?? "";
        var about = string.Join(" · ", new[] { place == NameOf(t) ? "" : place, t.Translation, t.Changed.ToString("d", Loc.Culture) }.Where(s => s.Length > 0));
        var more = Tool(IcoMore, L("Mehr zu „{0}“", NameOf(t)), () => { }); more.Click += (_, e) => { e.Handled = true; MoreMenu(t.Uid, more, inside: false); };
        var text = new StackPanel
        {
            Spacing = 3, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = NameOf(t), FontWeight = FontWeight.SemiBold, FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = about, Classes = { "caption" }, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = words.Length > 160 ? words[..160] : words, FontFamily = _host.Serif, FontSize = 15, MaxLines = 1, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap },
            },
        };
        var inner = new DockPanel { Margin = new(16, 11, 8, 11), Children = { more, text } }; DockPanel.SetDock(more, Dock.Right);
        var card = new Border { CornerRadius = new(15), BorderThickness = new(1), Child = inner, Cursor = new Cursor(StandardCursorType.Hand) };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface")); card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        var open = new Button { Classes = { "ghost" }, Padding = default, CornerRadius = new(15), Content = card, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(open, L("„{0}“ öffnen", NameOf(t)));
        open.Click += (_, _) => Open(t.Uid);
        return open;
    }

    /// <summary>Looks the passage up, proposes the lines and opens it; one that is there already is opened as it is.</summary>
    public async Task MakeAsync(string typed)
    {
        if (typed.Trim().Length == 0) { _newBox?.Focus(); return; }
        await MakeAsync(_host.Find(typed));
    }

    public async Task MakeAsync(Task<ThoughtPassage?> passage)
    {
        var vault = _host.Vault();
        ThoughtPassage? found;
        try { found = await passage; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _host.Say(NetError.Describe(ex)); return; }
        if (vault != _host.Vault()) return;   // another vault was opened meanwhile
        if (found is null || found.Words.Words.Count == 0) { _host.Say(L("Diese Stelle finde ich nicht. So geht es: Joh 3,16-18 oder Psalm 23.")); return; }
        if (vault.GetThoughts().FirstOrDefault(t => t.Ref == found.Ref && t.Translation == found.Translation) is { } there) { Open(there.Uid); return; }
        var made = vault.AddThought(found.Place, found.Ref, found.Translation, ThoughtMap.Propose(found.Words, found.Language));
        if (_newBox is not null) _newBox.Text = "";
        Open(made.Uid);
        if (found.Shortened) _host.Say(L("Der Abschnitt ist sehr lang: Hier stehen die ersten {0} Verse.", MainWindow.ThoughtVerses));
    }

    void MoreMenu(string uid, Control at, bool inside)
    {
        var vault = _host.Vault();
        if (vault.GetThoughts().FirstOrDefault(t => t.Uid == uid) is not { } info) return;
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        void Item(string icon, string text, Action act)
        {
            var i = new MenuItem { Header = text, Icon = new Icon { Data = Geometry.Parse(icon), IconSize = 16 } };
            i.Click += (_, _) => act(); menu.Items.Add(i);
        }
        if (inside)
        {
            Item(MainWindow.IcoPicture, _host.Phone ? L("Als Bild teilen") : L("Als Bild exportieren"), SavePicture);
            Item(IcoCopy, L("Als Text kopieren"), () => _ = CopyAsync());
            Item(MainWindow.IcoDoc, L("Als Dokument speichern"), () => { CloseNote(); if (_map is { } m) _host.SaveDocument(NameOf(info), $"*{_place.Text}*\n\n{m.ToText(ThoughtLook.Name, ThoughtLook.Number, markdown: true)}"); });
            Item(MainWindow.IcoEnter, L("Im Text öffnen"), () => _host.OpenPlace(info.Ref));
            Item(IcoAgain, L("Neu vorschlagen"), () => { CloseNote(); if (_map is { } m) { Commit(Again(m)); Choose(null, null); _host.Say(L("Neu vorgeschlagen. Deine Notizen sind geblieben, „Rückgängig“ holt den alten Stand zurück.")); } });
        }
        Item(IcoTrash, L("Löschen"), () =>
        {
            CloseNote(); vault.SetThoughtGone(uid, true); ShowList();
            _host.SayWithUndo(L("„{0}“ gelöscht.", NameOf(info)), () => { vault.SetThoughtGone(uid, false); if (_open is null) BuildList(); return Task.CompletedTask; });
        });
        _menu = menu; menu.ShowAt(at);
    }

    /// <summary>The proposal anew; every note goes to the line that now has its words.</summary>
    static ThoughtMap Again(ThoughtMap m)
    {
        var made = ThoughtMap.Propose(m.Words, m.Language);
        foreach (var l in m.Lines.Values.Where(l => l.Note.Length > 0))
        {
            var home = made.Lines.Values.Last(x => x.At <= l.At);
            made = made.Write(home.At, home.Note.Length == 0 ? l.Note : home.Note + "\n" + l.Note);
        }
        return made;
    }

    // ---- one of them ------------------------------------------------------------------------------------------------------------

    public void Open(string uid)
    {
        Leave();
        var vault = _host.Vault();
        if (vault.GetThoughts().FirstOrDefault(t => t.Uid == uid) is not { } info || vault.GetThought(uid) is not { } map) { ShowList(); return; }
        _open = uid; _map = map; _back.Clear(); _forth.Clear(); _line = _word = _noting = null;
        _title.Text = info.Title;
        var place = _host.Place(info.Ref); _place.Text = info.Translation.Length > 0 ? $"{place} · {info.Translation}" : place;
        var rtl = LanguageGuess.IsRightToLeft(map.Words.Text);
        (_board.Face, _board.TextSize) = _host.Letters(map.Language == "hbo");
        _board.FlowDirection = _place.FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        _list.IsVisible = false; _page.IsVisible = true;
        _scroll.Offset = default;
        Show();
        Dispatcher.UIThread.Post(() => _scroll.Focus());
    }

    /// <summary>Anew from the vault (synchronized meanwhile).</summary>
    public void Reload()
    {
        if (_open is not { } uid) { if (_list.IsVisible && _newBox?.IsFocused != true) BuildList(); return; }
        if (_noting is not null) return;   // saving writes only the own line; the rest is shown afterwards
        if (_host.Vault().GetThoughts().FirstOrDefault(t => t.Uid == uid) is not { } info || _host.Vault().GetThought(uid) is not { } now) { ShowList(); return; }
        if (!_title.IsFocused) _title.Text = info.Title;
        (_board.Face, _board.TextSize) = _host.Letters(now.Language == "hbo");
        if (_map is null || !now.Lines.SequenceEqual(_map.Lines)) { _map = now; _back.Clear(); _forth.Clear(); }
        Show();
    }

    /// <summary>Before the page or the vault goes: what is being written is saved.</summary>
    public void Leave() { if (_open is null) return; CloseNote(); Rename(); }

    public void VaultChanged() { _open = null; _map = null; ShowList(); }

    void Rename()
    {
        if (_open is not { } uid || _host.Vault().GetThoughts().FirstOrDefault(t => t.Uid == uid) is not { } info) return;
        var name = (_title.Text ?? "").Trim();
        if (name.Length == 0) { _title.Text = info.Title; return; }
        if (name != info.Title) _host.Vault().RenameThought(uid, name);
    }

    void Commit(ThoughtMap after)
    {
        if (_map is not { } before || ReferenceEquals(before, after)) return;
        _back.Push(before); _forth.Clear();
        Write(before, after);
    }

    void Write(ThoughtMap before, ThoughtMap after)
    {
        if (_open is not { } uid) return;
        _map = after;
        try { _host.Vault().SaveThought(uid, before, after); }
        catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { ErrorLog.Write(ex); _host.Say(L("Fehler: ") + NetError.Describe(ex)); }
        Show();
    }

    void Undo() => StepTo(_back, _forth);
    void Redo() => StepTo(_forth, _back);
    void StepTo(Stack<ThoughtMap> from, Stack<ThoughtMap> to)
    {
        CloseNote();
        if (_map is not { } now || !from.TryPop(out var map)) return;
        to.Push(now); Write(now, map);
    }

    void Show()
    {
        if (_map is not { } map) return;
        // what was chosen may be gone
        if (_line is { } l && !map.Lines.ContainsKey(l)) _line = map.Lines.Keys.Last(k => k <= l);
        if (_word is { } w && (_line is not { } at || w <= at || w >= map.EndOf(at))) _word = null;
        // a row that is drawn anew loses the focus: the page keeps it, so that the keys go on working
        var had = _noting is null && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is ThoughtRow;
        _board.Show(map, _line, _word, _noting);
        if (had) _scroll.Focus();
        _undo.IsEnabled = _back.Count > 0; _redo.IsEnabled = _forth.Count > 0;
        _cut.IsEnabled = _word is { } c && map.CanSplit(c); _join.IsEnabled = _line is { } j && map.CanJoin(j);
        _outer.IsEnabled = _line is { } o && map.CanShift(o, -1); _inner.IsEnabled = _line is { } i && map.CanShift(i, 1);
        _kind.IsEnabled = _noteBtn.IsEnabled = _line is not null;
        _hint.Text = _line is null ? (_host.Phone ? L("Tippe auf eine Zeile oder auf das Wort, mit dem eine neue beginnen soll.") : L("Klicke auf eine Zeile oder auf das Wort, mit dem eine neue beginnen soll. Ein Doppelklick trennt sofort."))
            // the typeface of the bar has no Hebrew accents: they would be boxes
            : _word is { } v ? L("Neue Zeile ab „{0}“?", string.Concat(WordText(map, v).Where(c => c is < '\u0591' or > '\u05AF'))) : L("Trennen: erst auf ein Wort in der Zeile tippen.");
    }

    static string WordText(ThoughtMap map, int at)
    {
        var w = map.Words.Words.First(x => x.Start == at);
        return map.Words.Text[w.Start..w.End].Trim(' ', ',', '.', ';', ':', '!', '?', '„', '“', '”', '"', '«', '»', '(', ')', '–', '—');
    }

    void Choose(int? line, int? word)
    {
        _line = line; _word = word; Show();
        if (line is { } l) Dispatcher.UIThread.Post(() => _board.RowOf(l)?.BringIntoView(), DispatcherPriority.Background);
    }

    void Cut()
    {
        if (_map is not { } map || _word is not { } at || !map.CanSplit(at)) return;
        CloseNote(); map = _map; _line = at; _word = null; Commit(map.Split(at)); Choose(at, null);
    }

    void JoinUp()
    {
        if (_map is null || _line is not { } at || !_map.CanJoin(at)) return;
        CloseNote();
        var above = _map.Lines.Keys.Last(k => k < at);
        Commit(_map.Join(at)); Choose(above, at);   // the word stays chosen: Enter cuts there again
    }

    void Shift(int by) { if (_map is null || _line is not { } at) return; CloseNote(); Commit(_map.Shift(at, by)); }

    void KindMenu(int line, Control at)
    {
        if (_map?.Lines.GetValueOrDefault(line) is not { } now) return;
        var menu = new MenuFlyout { Placement = PlacementMode.TopEdgeAlignedLeft };
        foreach (var kind in LinkKind.All.Append(LinkKind.None))
        {
            var words = ThoughtLook.Words(kind);
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = ThoughtLook.Name(kind), FontWeight = now.Kind == kind ? FontWeight.Bold : FontWeight.Normal } } };
            if (words.Length > 0) head.Children.Add(new TextBlock { Text = words, Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center });
            var item = new MenuItem { Header = head, Icon = new Border { Width = 11, Height = 11, CornerRadius = new(6), Background = kind.Length > 0 ? ThoughtLook.Brush(this, kind) : Brushes.Transparent, BorderThickness = new(kind.Length > 0 ? 0 : 1.5), BorderBrush = ThoughtLook.Res(this, "BsMuted") } };
            AutomationProperties.SetName(item, ThoughtLook.Name(kind));
            item.Click += (_, _) => { if (_map is { } m) Commit(m.Mark(line, kind)); };
            menu.Items.Add(item);
        }
        _menu = menu; menu.ShowAt(at);
    }

    // ---- the note of a line --------------------------------------------------------------------------------------------------------

    void EditNote(int line)
    {
        CloseNote();
        _noting = line; Choose(line, null);
        if (_board.RowOf(line) is { } row) Dispatcher.UIThread.Post(row.WriteNote, DispatcherPriority.Background);
    }

    /// <summary>Saves the note that is open and closes its field.</summary>
    void CloseNote()
    {
        if (_noting is not { } line) return;
        var text = _board.RowOf(line)?.NoteText; _noting = null;
        if (_map is { } map && text is not null && !ReferenceEquals(map.Write(line, text), map)) Commit(map.Write(line, text)); else Show();
    }

    // ---- keys -----------------------------------------------------------------------------------------------------------------------

    /// <summary>The keys of the open page; called by the window before its own shortcuts.</summary>
    public bool HandleKey(KeyEventArgs e)
    {
        if (e.Handled || _open is null || !_page.IsVisible || _map is not { } map || !IsKeyboardFocusWithin) return false;
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta); var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var focus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focus is TextBox)
        {
            if (_noting is null || !(e.Key == Key.Escape || (ctrl && e.Key == Key.Enter))) return false;
            CloseNote(); _scroll.Focus(); return true;
        }
        if (focus is Button or MenuItem) return false;
        if (ctrl && e.Key == Key.Z) { if (shift) Redo(); else Undo(); return true; }
        if (ctrl && e.Key == Key.Y) { Redo(); return true; }
        if (ctrl && e.Key == Key.C) { _ = CopyAsync(); return true; }
        if (ctrl || e.KeyModifiers.HasFlag(KeyModifiers.Alt)) return false;
        if (_menu is { IsOpen: true } menu) { if (e.Key != Key.Escape) return false; menu.Hide(); return true; }
        var lines = map.Lines.Keys.ToList();
        switch (e.Key)
        {
            case Key.Down or Key.Up:
                var i = _line is { } l ? lines.IndexOf(l) + (e.Key == Key.Down ? 1 : -1) : 0;
                if (i >= 0 && i < lines.Count) Choose(lines[i], null);
                return true;
            case Key.Left or Key.Right when _line is { } line:
                // the keys go the way they point, also in a text that runs from right to left
                var on = (e.Key == Key.Right) == (_board.FlowDirection == FlowDirection.LeftToRight);
                var words = map.Words.Words.Where(w => w.Start >= line && w.Start < map.EndOf(line)).Select(w => w.Start).ToList();
                var k = Math.Clamp(words.IndexOf(_word ?? line) + (on ? 1 : -1), 0, words.Count - 1);
                Choose(line, k == 0 ? null : words[k]);
                return true;
            case Key.Enter when _word is not null: Cut(); return true;
            case Key.Back when _line is not null: JoinUp(); return true;
            case Key.Tab when _line is not null: Shift(shift ? -1 : 1); return true;
            case Key.Escape when _line is not null: Choose(null, null); return true;
        }
        return false;
    }

    // ---- taking it along ---------------------------------------------------------------------------------------------------------------

    async Task CopyAsync()
    {
        CloseNote();
        if (_map is not { } map || TopLevel.GetTopLevel(this)?.Clipboard is not { } board) return;
        try { await board.SetTextAsync(_place.Text + Environment.NewLine + Environment.NewLine + map.ToText(ThoughtLook.Name, ThoughtLook.Number)); _host.Say(L("Kopiert.")); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _host.Say(L("Fehler: ") + NetError.Describe(ex)); }
    }

    void SavePicture()
    {
        CloseNote(); Choose(null, null);
        Dispatcher.UIThread.Post(() =>
        {
            double w = _sheet.Bounds.Width, h = _sheet.Bounds.Height;
            if (w < 1 || h < 1) return;
            var scale = Math.Min(2, 6000 / Math.Max(w, h));   // at most 6000 pixels on a side, however long the passage
            var picture = new RenderTargetBitmap(new PixelSize(Math.Max(1, (int)(w * scale)), Math.Max(1, (int)(h * scale))), new Vector(96 * scale, 96 * scale));
            picture.Render(_sheet);
            _host.SavePicture(picture, _title.Text is { Length: > 0 } t ? t : L("Gedankengang"));
        }, DispatcherPriority.Background);
    }
}
