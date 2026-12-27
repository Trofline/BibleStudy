using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Reading with assigned roles: a chapter as a script for a group. The narrator, Jesus, Peter, the crowd … are handed out to the people who are
/// there, so that everybody reads about the same amount; the script can be printed, kept as a document (and so sent to the phones) or copied.
/// </summary>
public partial class MainWindow
{
    const int RolesTab = 36;
    (string Book, int Chapter) _rolesPlace;
    int _rolesFrom, _rolesTo;                 // 0 = from the first / to the last verse
    int _rolesTurn;                           // "hand out anew" passes the roles on by one person
    string? _rolesOnly;                       // the person whose lines stand out; null = all alike
    readonly Dictionary<(int, int), string> _rolesChosen = [];   // roles given to someone by hand ("" = everyone together)
    int _rolesGeneration;                     // the last call wins, an older one that finishes later shows nothing

    static readonly (string Dark, string Light)[] RoleColors =
    [
        ("#8AB4F8", "#1F5FBF"), ("#F6A56B", "#B4530A"), ("#81C995", "#1E7B3C"), ("#F28B9B", "#B3264A"), ("#C9A2F2", "#7439B8"), ("#E6C65C", "#806000"),
        ("#6FD0CE", "#0B7373"), ("#F09AD0", "#A82C82"), ("#B9C27A", "#5E6B12"), ("#B7B0F5", "#4B41B3"), ("#D9A98C", "#8A4B2A"), ("#9FC2D1", "#33657A"),
    ];

    IBrush RoleBrush(int n) => new SolidColorBrush(Color.Parse(ActualThemeVariant == ThemeVariant.Dark ? RoleColors[n % RoleColors.Length].Dark : RoleColors[n % RoleColors.Length].Light));

    /// <summary>A role as it is called on the page: "Erzähler", "Erzähler 2", "Petrus".</summary>
    static string RoleName(RoleTask t) => t.Role == RoleReading.Narrator ? t.Share == 0 ? L("Erzähler") : L("Erzähler {0}", t.Share) : RoleReading.Roles[t.Role].Name(Loc.Code);

    void OpenRolesHere()
    {
        SetRolesPlace(_curBook, _curChapter);
        if (_selVerses.Count > 1) { _rolesFrom = _selVerses.Min(); _rolesTo = _selVerses.Max(); }
        RevealSideTab(RolesTab);
    }

    void SetRolesPlace(string book, int chapter)
    {
        _rolesPlace = (book, chapter);
        _rolesFrom = _rolesTo = 0; _rolesTurn = 0; _rolesChosen.Clear();
    }

    async Task ShowRolesAsync()
    {
        var generation = ++_rolesGeneration;
        if (_rolesPlace.Book is null or "") SetRolesPlace(_curBook, _curChapter);
        var (book, chapter) = _rolesPlace;
        var translation = CurrentTranslationId;
        if (translation.Length == 0 || string.IsNullOrEmpty(book))
        {
            RolesPanel.Children.Clear();
            RolesPanel.Children.Add(new TextBlock { Text = L("Wähle zuerst eine Übersetzung."), Classes = { "caption" } });
            return;
        }
        Chapter? data = null; string? error = null;
        try { data = await _provider.GetChapterAsync(translation, book, chapter); }
        catch (Exception ex) { error = L("Nicht geladen: {0}", NetError.Describe(ex)); }
        if (generation != _rolesGeneration) return;
        RolesPanel.Children.Clear();

        RolesPanel.Children.Add(new TextBlock { Text = L("MIT VERTEILTEN ROLLEN LESEN"), Classes = { "eyebrow" } });
        var numbers = data?.Verses.Select(v => v.Number).ToList() ?? [];

        // ---- which passage
        var chapters = _books.FirstOrDefault(b => b.Id == book)?.NumberOfChapters ?? chapter;
        Button Step(string sign, int to, string tip)
        {
            var b = new Button { Content = sign, IsEnabled = to >= 1 && to <= chapters };
            ToolTip.SetTip(b, tip);
            b.Click += (_, _) => { SetRolesPlace(book, to); _ = ShowRolesAsync(); };
            return b;
        }
        var row = new ButtonRow { Children = { Step("‹", chapter - 1, L("Voriges Kapitel")), new TextBlock { Text = $"{BookName(book)} {chapter}", FontSize = 18, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }, Step("›", chapter + 1, L("Nächstes Kapitel")) } };
        if (numbers.Count > 1)
        {
            ComboBox Pick(int chosen, string name, Action<int> set)
            {
                var box = new ComboBox { ItemsSource = numbers, SelectedItem = chosen, MinWidth = 76, MaxDropDownHeight = 360 };
                Avalonia.Automation.AutomationProperties.SetName(box, name);
                box.SelectionChanged += (_, _) => { if (box.SelectedItem is int v && v != chosen) { set(v); _rolesChosen.Clear(); _ = ShowRolesAsync(); } };
                return box;
            }
            var from = numbers.Contains(_rolesFrom) ? _rolesFrom : numbers[0]; var to = numbers.Contains(_rolesTo) ? _rolesTo : numbers[^1];
            row.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6,
                Children =
                {
                    new TextBlock { Text = L("Vers"), VerticalAlignment = VerticalAlignment.Center }, Pick(from, L("Von Vers"), v => { _rolesFrom = v; if (_rolesTo > 0 && _rolesTo < v) _rolesTo = 0; }),
                    new TextBlock { Text = "–", VerticalAlignment = VerticalAlignment.Center }, Pick(to, L("Bis Vers"), v => { _rolesTo = v; if (_rolesFrom > v) _rolesFrom = 0; }),
                },
            });
        }
        if (_rolesPlace != (_curBook, _curChapter) && _curBook.Length > 0)
        {
            var here = new Button { Content = L("Zur Stelle im Lesefenster") };
            here.Click += (_, _) => { SetRolesPlace(_curBook, _curChapter); _ = ShowRolesAsync(); };
            row.Children.Add(here);
        }
        RolesPanel.Children.Add(row);
        if (data is null || numbers.Count == 0)
        {
            RolesPanel.Children.Add(new TextBlock { Text = error ?? L("Dieses Kapitel hat keinen Text."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
            return;
        }

        // ---- who reads along
        var names = new TextBox { Text = _settings.RolePeople, PlaceholderText = L("z. B. Anna, Ben, Clara"), TextWrapping = TextWrapping.Wrap };
        Avalonia.Automation.AutomationProperties.SetName(names, L("Wer liest mit?"));
        void TakeNames()
        {
            var typed = string.Join(", ", RoleReading.People(names.Text));
            if (typed == string.Join(", ", RoleReading.People(_settings.RolePeople))) return;
            _settings.RolePeople = typed; SaveSettings();
            _rolesChosen.Clear(); _rolesTurn = 0; _rolesOnly = null;
            _ = ShowRolesAsync();
        }
        names.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; TakeNames(); } };
        var give = new Button { Content = L("Rollen verteilen"), Classes = { "primary" }, VerticalAlignment = VerticalAlignment.Top, Margin = new(8, 0, 0, 0), [DockPanel.DockProperty] = Dock.Right };
        give.Click += (_, _) => TakeNames();
        RolesPanel.Children.Add(new TextBlock { Text = L("Wer liest mit?"), FontWeight = FontWeight.SemiBold, Margin = new(0, 6, 0, 0) });
        RolesPanel.Children.Add(new DockPanel { Children = { give, names } });
        var people = RoleReading.People(_settings.RolePeople);

        // ---- the roles of this passage, and who has which
        var first = numbers.Contains(_rolesFrom) ? _rolesFrom : numbers[0]; var last = numbers.Contains(_rolesTo) ? _rolesTo : numbers[^1];
        var lastVerse = data.Verses.Max(v => Math.Max(v.Number, v.End));
        var parts = RoleReading.Divide(book, chapter, lastVerse, data.Verses.Where(v => v.Number >= first && v.Number <= last).Select(v => (v.Number, v.End, v.Text)));
        var byAll = _settings.RoleCrowdByAll && people.Count > 1;
        var (tasks, taskOf) = RoleReading.Tasks(parts, people.Count, byAll);
        var readers = RoleReading.Distribute(tasks, taskOf, people.Count, byAll, _rolesTurn);
        // the person of a task: null = nobody is there, "" = everyone together
        string? Reader(int t) => people.Count == 0 ? null : _rolesChosen.TryGetValue(tasks[t].Key, out var p) && (p.Length == 0 || people.Contains(p)) ? p : readers[t] < 0 ? "" : people[readers[t]];
        string Shown(string? person) => person is null ? "" : person.Length == 0 ? L("Alle zusammen") : person;
        // one color per person; without people one per role
        IBrush Tint(int t) => Reader(t) is { } p ? p.Length == 0 ? Res("BsText") ?? Brushes.Gray : RoleBrush(people.IndexOf(p)) : RoleBrush(t);

        if (tasks.All(t => t.Role == RoleReading.Narrator))
            RolesPanel.Children.Add(new TextBlock { Text = L("Hier spricht nur einer. Der Text wird der Reihe nach auf alle verteilt."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });

        if (people.Count > 0)
        {
            var wrap = new WrapPanel { ItemSpacing = 14, LineSpacing = 8 };
            for (var i = 0; i < tasks.Count; i++)
            {
                var t = i; var task = tasks[t];
                var label = new StackPanel
                {
                    Width = 150, VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = RoleName(task), Foreground = Tint(t), FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = task.Words == 1 ? L("1 Wort") : L("{0} Wörter", task.Words), Classes = { "caption" } },
                    },
                };
                var choice = new ComboBox { ItemsSource = people.Append(L("Alle zusammen")).ToList(), SelectedItem = Shown(Reader(t)), Width = 150, MaxDropDownHeight = 360 };
                Avalonia.Automation.AutomationProperties.SetName(choice, RoleName(task));
                choice.SelectionChanged += (_, _) =>
                {
                    if (choice.SelectedIndex < 0 || (choice.SelectedItem as string) == Shown(Reader(t))) return;
                    _rolesChosen[task.Key] = choice.SelectedIndex == people.Count ? "" : people[choice.SelectedIndex];
                    _ = ShowRolesAsync();
                };
                wrap.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { label, choice } });
            }
            RolesPanel.Children.Add(new Border { Classes = { "card" }, Child = wrap });

            var all = new CheckBox { Content = L("Volk, Jünger und andere Gruppen lesen alle zusammen"), IsChecked = _settings.RoleCrowdByAll, IsVisible = people.Count > 1 && parts.Any(p => p.Role != RoleReading.Narrator && RoleReading.Roles[p.Role].Several) };
            all.IsCheckedChanged += (_, _) => { _settings.RoleCrowdByAll = all.IsChecked == true; SaveSettings(); _rolesChosen.Clear(); _ = ShowRolesAsync(); };
            RolesPanel.Children.Add(all);
        }

        // ---- what can be done with it
        var place = $"{BookName(book)} {chapter}" + (first == numbers[0] && last == numbers[^1] ? "" : first == last ? $",{first}" : $",{first}–{last}");
        var title = L("Rollen lesen: {0}", place);
        var short_ = (TranslationBox.SelectedItem as TranslationInfo)?.ShortName ?? "";
        var groups = new List<(int Task, List<RolePart> Parts)>();
        for (var i = 0; i < parts.Count; i++)
            if (groups.Count > 0 && groups[^1].Task == taskOf[i]) groups[^1].Parts.Add(parts[i]);
            else groups.Add((taskOf[i], [parts[i]]));
        string Head(int t) => RoleName(tasks[t]) + (Reader(t) is { } p ? $" ({Shown(p)})" : "");
        var actions = new ButtonRow();
        void Do(string text, string tip, Action act) { var b = new Button { Content = text }; ToolTip.SetTip(b, tip); b.Click += (_, _) => act(); actions.Children.Add(b); }
        if (people.Count > 1) Do(L("Neu verteilen"), L("Gibt die Rollen an die nächste Person weiter"), () => { _rolesTurn = (_rolesTurn + 1) % people.Count; _rolesChosen.Clear(); _ = ShowRolesAsync(); });
        Do(L("Drucken / PDF"), L("Der Text als Rollenheft zum Drucken"), () => ExportPrint(title, RolesHtml(title, short_, groups, Head), SafeName(title, "roles")));
        Do(L("Als Dokument"), L("Legt ein Dokument an. Unter Material › Live schickst du es allen auf die Handys."), () =>
        {
            var body = new StringBuilder($"## {title}\n\n*{short_}*\n\n");
            foreach (var (t, ps) in groups) body.Append($"**{Head(t)}:** {string.Join(" ", ps.Select(p => (p.VerseStart ? Superscript(p.Verse) + " " : "") + p.Text))}\n\n");
            OpenDocument(new Document(0, title, body.ToString(), null, false, DateTime.Now, []));
        });
        Do(L("Kopieren"), L("Kopiert den Text mit den Rollen, zum Einfügen in eine Nachricht"), async () =>
        {
            var text = title + "\n\n" + string.Join("\n\n", groups.Select(g => $"{Head(g.Task)}: {string.Join(" ", g.Parts.Select(p => (p.VerseStart ? p.Verse + " " : "") + p.Text))}"));
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } board) { await board.SetTextAsync(text); StatusText.Text = L("Kopiert."); }
        });
        RolesPanel.Children.Add(actions);

        // ---- the script; a tap on a name brings out what this person reads
        if (_rolesOnly is { } gone && !people.Contains(gone)) _rolesOnly = null;
        var blocks = new List<(Border Block, string? Person)>();
        var chips = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
        void Bring()
        {
            foreach (var (block, person) in blocks) block.Opacity = _rolesOnly is null || person == _rolesOnly || person == "" ? 1 : 0.38;
            chips.Children.Clear();
            for (var i = 0; i < people.Count; i++)
            {
                var name = people[i];
                chips.Children.Add(FilterChip(name, _rolesOnly == name, ((SolidColorBrush)RoleBrush(i)).Color, () => { _rolesOnly = _rolesOnly == name ? null : name; Bring(); }, L("Hebt hervor, was {0} liest", name)));
            }
        }
        if (people.Count > 1)
        {
            RolesPanel.Children.Add(new TextBlock { Text = L("Tippe auf einen Namen, um nur seinen Text hervorzuheben:"), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(0, 4, 0, 0) });
            RolesPanel.Children.Add(chips);
        }
        var size = Math.Max(15, _fontSize - 2);
        foreach (var (t, ps) in groups)
        {
            var who = new TextBlock { Text = RoleName(tasks[t]) + (Reader(t) is { } p ? " · " + Shown(p) : ""), Foreground = Tint(t), FontWeight = FontWeight.SemiBold, FontSize = 13, TextWrapping = TextWrapping.Wrap };
            var text = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, FontFamily = ScriptureFont, FontSize = size, LineHeight = size * 1.5 };
            foreach (var part in ps)
            {
                if (part.VerseStart) text.Inlines!.Add(new Run((text.Inlines.Count > 0 ? " " : "") + part.Verse + " ") { FontSize = 11, BaselineAlignment = BaselineAlignment.Superscript, Foreground = Res("BsMuted") });
                else if (text.Inlines!.Count > 0) text.Inlines.Add(new Run(" "));
                text.Inlines!.Add(new Run(part.Text));
            }
            var block = new Border { BorderBrush = Tint(t), BorderThickness = new(3, 0, 0, 0), Padding = new(12, 2, 0, 2), Margin = new(0, 4, 0, 4), MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left, Child = new StackPanel { Spacing = 2, Children = { who, text } } };
            blocks.Add((block, Reader(t)));
            RolesPanel.Children.Add(block);
        }
        Bring();
        RolesPanel.Children.Add(new TextBlock { Text = L("Wer wo spricht: MACULA Quotation and Speaker Data, © 2023 Clear Bible, Inc (CC BY 4.0), und Glyssen (SIL, FCBH). In der Übersetzung sind die Wechsel berechnet und können einmal um ein paar Wörter danebenliegen."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Opacity = 0.75, Margin = new(0, 8, 0, 0) });
    }

    static string RolesHtml(string title, string translation, List<(int Task, List<RolePart> Parts)> groups, Func<int, string> head)
    {
        var html = new StringBuilder($"<h1>{H(title)}</h1><p class=\"meta\">{H(translation)}</p>");
        foreach (var (t, parts) in groups)
        {
            html.Append($"<p style=\"break-inside:avoid;margin:10px 0\"><strong>{H(head(t))}</strong><br>");
            html.Append(string.Join(" ", parts.Select(p => (p.VerseStart ? $"<sup>{p.Verse}</sup> " : "") + H(p.Text))));
            html.Append("</p>");
        }
        return html.ToString();
    }
}
