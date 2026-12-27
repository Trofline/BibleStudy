using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// The quiet time: a few minutes a day in five calm steps (arrive, read, listen, answer, take along), before the landscape of the book that is read.
/// Each one becomes an entry of a journal. What it needs from the program is set by the window (<see cref="Source"/>).
/// </summary>
public sealed class DevotionView : UserControl
{
    internal const string IcoDevotion = "M12 21c-4-3-7-6-7-9a7 7 0 0 1 3-5.7 M12 21c4-3 7-6 7-9a7 7 0 0 0-3-5.7 M12 3c2 2.5 3 4.6 3 6.5a3 3 0 0 1-6 0C9 7.6 10 5.500 12 3z";

    /// <summary>What can be read: where it comes from ("Leseplan"), its name, and the verses (a whole chapter when none are given).</summary>
    public sealed record Passage(string Kind, string Label, string Book, int Chapter, int First = 0, int Last = int.MaxValue)
    {
        public bool Whole => First <= 1 && Last == int.MaxValue;
    }

    public sealed class Source
    {
        public required Func<FontFamily> Font;
        public required Func<List<Passage>> Passages;
        public required Func<Passage, Task<IReadOnlyList<(int Verse, string Text)>>> Load;
        public required Func<string, int, BookScene.Spec?> Scene;
        public required Func<VerseRef, string> Label;
        public required Func<DateTime, string> Ago;
        public required Func<List<Devotion>> Entries;
        public required Func<VerseRef, string, string, string> Save;
        public required Action<string, string> Change;
        public required Action<string, bool> Delete;
        public required Action<string, VerseRef> Pray;
        public required Func<Passage, bool> IsRead;
        public required Action<Passage> MarkRead;
    }

    public event Action? CloseRequested;
    public event Action<VerseRef>? OpenVerse;

    public Source? From { get; set; }

    enum Step { Arrive, Read, Listen, Answer, Take, Journal }

    static readonly string[] Names = [K("Ankommen"), K("Lesen"), K("Hinhören"), K("Deine Antwort"), K("Mitnehmen")];

    /// <summary>A quiet time has begun and is not finished: opening the page again leads back into it.</summary>
    public bool Running => _step is > Step.Arrive and < Step.Take;

    Step _step;
    Passage? _passage;
    DateTime _day;
    IReadOnlyList<(int Verse, string Text)> _verses = [];
    readonly List<(int Verse, Button Row, Border Bar)> _rows = [];
    int? _verse;
    string _text = "";
    bool _pray, _markRead = true;
    int _load;   // counts the loads: only the newest fills the page

    static bool Phone => AppPlatform.IsMobile;

    readonly BookScene _scene = new();
    readonly Border _veil = new() { IsHitTestVisible = false };
    readonly ContentControl _page = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBlock _name = new() { FontSize = 12.5, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
    readonly StackPanel _where;
    readonly Button _back = new() { Classes = { "ghost" }, VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center }, _next = new() { Classes = { "primary" }, MinWidth = 120, HorizontalContentAlignment = HorizontalAlignment.Center };
    readonly Button _journal = new() { Content = L("Tagebuch") };
    readonly DispatcherTimer _breath = new() { Interval = TimeSpan.FromSeconds(5) };
    Border? _circle;
    TextBlock? _breathWord;
    bool _in;

    public DevotionView()
    {
        var leave = new Button { Content = L("← Startseite"), VerticalAlignment = VerticalAlignment.Center };
        leave.Click += (_, _) => CloseRequested?.Invoke();
        _journal.Click += (_, _) => ShowJournal();
        _where = new StackPanel { Spacing = 5, VerticalAlignment = VerticalAlignment.Center, Children = { _name, _dots } };
        Tint(_name, "BsText");
        for (var i = 0; i < Names.Length; i++) _dots.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new(4) });
        var bar = new Grid { ColumnDefinitions = new("*,Auto,*"), Margin = new(16, 10), MinHeight = 40, Children = { leave, _where, _journal } };
        leave.HorizontalAlignment = HorizontalAlignment.Left; _journal.HorizontalAlignment = HorizontalAlignment.Right; _journal.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_where, 1); Grid.SetColumn(_journal, 2);

        _back.Click += (_, _) => { if (_step > Step.Arrive) Go(_step == Step.Journal ? Step.Arrive : _step - 1); };
        _next.Click += (_, _) => Next();
        var foot = new Grid { ColumnDefinitions = new("Auto,*,Auto"), MaxWidth = 680, Margin = new(20, 10, 20, 18), Children = { _back, _next } };
        Grid.SetColumn(_next, 2);

        var page = new Grid { RowDefinitions = new("Auto,*,Auto"), Children = { bar, _page, foot } };
        Grid.SetRow(_page, 1); Grid.SetRow(foot, 2);
        _veil.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsBackground"));
        Content = new Panel { ClipToBounds = true, Children = { _scene, _veil, page } };
        _breath.Tick += (_, _) => Breathe();
    }

    // ---- small helpers ------------------------------------------------------------------------------------------------

    T Tint<T>(T c, string key) where T : TextBlock { c.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(key)); return c; }
    TextBlock Words(string text, double size, string color = "BsText") => Tint(new TextBlock { Text = text, FontSize = size, LineHeight = size * 1.45, TextWrapping = TextWrapping.Wrap }, color);
    TextBlock Title(string text) { var t = Words(text, Phone ? 24 : 30); t.FontFamily = (FontFamily)Application.Current!.FindResource("UiSerif")!; t.FontWeight = FontWeight.SemiBold; return t; }
    TextBlock Verse(string text, double size) { var t = Words(Loc.Quote(text), size); t.FontFamily = From!.Font(); return t; }

    /// <summary>A page in the middle that scrolls when it does not fit.</summary>
    static ScrollViewer Scroll(Control inside, bool middle)
    {
        inside.MaxWidth = 640; inside.Margin = new(24, 8, 24, 16);
        inside.VerticalAlignment = middle ? VerticalAlignment.Center : VerticalAlignment.Top;
        return new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = inside };
    }

    /// <summary>A panel for text on the landscape.</summary>
    Border Card(Control child)
    {
        var card = new Border { CornerRadius = new(18), BorderThickness = new(1), Padding = new(18, 14), Child = child };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface")); card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsSeparator"));
        return card;
    }

    VerseRef? Chosen => _passage is { } p && _verse is int v ? new VerseRef(p.Book, p.Chapter, v) : null;
    string ChosenWords => _verses.FirstOrDefault(v => v.Verse == _verse).Text ?? "";

    // ---- the way through ----------------------------------------------------------------------------------------------

    /// <summary>The page is opened: back into what was begun today, to today's verse, or to the beginning.</summary>
    public void Open()
    {
        if (From is null) return;
        if (_step == Step.Journal && _day == DateTime.Today && _before is > Step.Arrive and < Step.Take) _step = _before;   // left from the journal in the middle of it
        if (Running && _day == DateTime.Today) { _rows.Clear(); Go(_step); return; }
        if (From.Entries().FirstOrDefault(e => e.Day == DateTime.Today) is { } today) { ShowTaken(today); return; }
        Begin();
    }

    void Begin()
    {
        _day = DateTime.Today; _passage = From!.Passages().FirstOrDefault(); _verse = null; _verses = []; _text = ""; _pray = false; _markRead = true;
        Go(Step.Arrive);
    }

    /// <summary>Nobody sees the page: nothing moves.</summary>
    public void Rest() => _breath.Stop();

    void Next()
    {
        switch (_step)
        {
            case Step.Arrive: Go(Step.Read); break;
            case Step.Read: Go(Step.Listen); break;
            case Step.Listen when _verse is not null: Go(Step.Answer); break;
            case Step.Answer: Keep(); break;
            case Step.Take: CloseRequested?.Invoke(); break;
        }
    }

    /// <summary>The quiet time becomes an entry of the journal.</summary>
    void Keep()
    {
        if (Chosen is not { } r || _passage is not { } p) return;
        var uid = From!.Save(r, ChosenWords, _text);
        if (_pray && _text.Trim().Length > 0) From.Pray(_text.Trim(), r);
        if (_markRead && p.Whole && !From.IsRead(p)) From.MarkRead(p);
        Haptics.Success();
        if (From.Entries().FirstOrDefault(e => e.Uid == uid) is { } entry) ShowTaken(entry);
    }

    void Go(Step step)
    {
        var turned = step != _step;
        var keepText = turned && _step is Step.Read or Step.Listen && step is Step.Read or Step.Listen && _rows.Count > 0;   // the same text: it stays where it was scrolled to
        _step = step;
        Rest();
        ShowFrame();
        if (keepText) { MarkRows(); return; }
        _page.Content = step switch { Step.Arrive => ArrivePage(), Step.Read or Step.Listen => ReadPage(), Step.Answer => AnswerPage(), _ => _page.Content };
        if (turned) ComeIn();
        if (step == Step.Arrive) StartBreath();
    }

    void ComeIn() { if (_page.Content is ScrollViewer { Content: Control inside }) Motion.Enter(inside, 0, 14, 0, 1); }

    /// <summary>The bar, the foot and the landscape for the step.</summary>
    void ShowFrame()
    {
        var inWay = _step != Step.Journal;
        _name.Text = inWay ? L(Names[(int)_step]) : L("Tagebuch");
        _dots.IsVisible = inWay;
        for (var i = 0; i < _dots.Children.Count; i++)
        {
            var dot = (Border)_dots.Children[i]; var on = i <= (int)_step;
            dot.Bind(Border.BackgroundProperty, this.GetResourceObservable(on ? "BsAccent" : "BsMuted")); dot.Opacity = on ? 1 : 0.35;
        }
        _journal.IsVisible = inWay && From!.Entries().Count > 0;
        _back.IsVisible = _step is not Step.Arrive and not Step.Take;
        _back.Content = L("Zurück");
        _next.IsVisible = inWay && _passage is not null;
        _next.Content = _step switch { Step.Arrive => L("Beginnen"), Step.Take => L("Fertig"), Step.Answer => L("Mitnehmen"), _ => L("Weiter") };
        _next.IsEnabled = _step switch { Step.Read => _verses.Count > 0, Step.Listen => _verse is not null, _ => true };
        // the landscape is plain to see where little is read, and gone behind the text (nothing moves there while one reads)
        var spec = _passage is { } p ? From!.Scene(p.Book, p.Chapter) : null;
        var open = _step is Step.Arrive or Step.Take;
        _scene.IsVisible = open && spec is not null;
        _scene.Show(open ? spec : null);
        _veil.Opacity = open ? 0.25 : 1;
    }

    // ---- 1. arrive ----------------------------------------------------------------------------------------------------

    Control ArrivePage()
    {
        _breathWord = Words(L("Komm zur Ruhe"), 16); _breathWord.HorizontalAlignment = HorizontalAlignment.Center; _breathWord.VerticalAlignment = VerticalAlignment.Center;
        _circle = new Border { Width = 150, Height = 150, CornerRadius = new(75), Opacity = 0.28, RenderTransform = TransformOperations.Parse("scale(0.72)") };
        _circle.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccent"));
        var breath = new Panel { Height = 170, IsHitTestVisible = false, Children = { _circle, _breathWord } };
        var title = Title(L("Nimm dir ein paar ruhige Minuten")); title.TextAlignment = TextAlignment.Center;
        var stack = new StackPanel { Spacing = 16, Children = { breath, title } };
        var all = From!.Passages();
        if (_passage is null) { stack.Children.Add(Words(L("Sobald eine Bibel geladen ist, kannst du beginnen."), 15)); return Scroll(stack, true); }
        var choices = new StackPanel { Spacing = 8, Children = { Words(L("Was möchtest du heute lesen?"), 14, "BsMuted") } };
        var buttons = new List<(RadioButton Button, Passage Passage)>();
        foreach (var p in all)
        {
            var kind = Words(p.Kind, 12.5, "BsMuted"); var name = Words(p.Label, 16); name.FontWeight = FontWeight.SemiBold;
            var pick = new RadioButton { GroupName = "devotion", IsChecked = p == _passage, HorizontalAlignment = HorizontalAlignment.Stretch, Content = new StackPanel { Children = { name, kind } } };
            AutomationProperties.SetName(pick, $"{p.Label}, {p.Kind}");
            pick.IsCheckedChanged += (_, _) => { if (pick.IsChecked != true || _passage == p) return; _passage = p; _verses = []; _verse = null; _rows.Clear(); ShowFrame(); };
            choices.Children.Add(pick);
        }
        stack.Children.Add(Card(choices));
        return Scroll(stack, true);
    }

    void StartBreath()
    {
        if (_circle is null || !Motion.Enabled()) return;   // without movement the circle just lies there
        _in = false;
        _circle.Transitions = [new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromSeconds(4.6), Easing = new SineEaseInOut() }];
        _breath.Start();
        Dispatcher.UIThread.Post(Breathe, DispatcherPriority.Background);
    }

    void Breathe()
    {
        if (_step != Step.Arrive || _circle is null || _breathWord is null) { _breath.Stop(); return; }
        _in = !_in;
        _breathWord.Text = _in ? L("Einatmen") : L("Ausatmen");
        _circle.RenderTransform = TransformOperations.Parse(_in ? "scale(1.1)" : "scale(0.72)");
    }

    // ---- 2. read, 3. listen -------------------------------------------------------------------------------------------

    TextBlock? _readHint;

    Control ReadPage()
    {
        var p = _passage!;
        _rows.Clear();
        _readHint = Words("", 14, "BsMuted");
        var list = new StackPanel { Spacing = 2 };
        var stack = new StackPanel { Spacing = 10, Children = { Title(p.Label), _readHint, list } };
        if (_verses.Count > 0) Fill(list); else _ = LoadAsync(p, list);
        MarkRows();
        return Scroll(stack, false);
    }

    async Task LoadAsync(Passage p, StackPanel list)
    {
        var turn = ++_load;
        list.Children.Add(Words(L("Lädt …"), 14, "BsMuted"));
        string? problem = null;
        IReadOnlyList<(int, string)> verses = [];
        try { verses = await From!.Load(p); if (verses.Count == 0) problem = L("Dieses Kapitel gibt es in der gewählten Bibel nicht. Geh zurück und wähle etwas anderes."); }
        catch (Exception ex) { problem = NetError.Describe(ex); }
        if (turn != _load || _passage != p) return;
        list.Children.Clear();
        if (problem is not null)
        {
            var again = new Button { Content = L("Erneut versuchen"), HorizontalAlignment = HorizontalAlignment.Left };
            again.Click += (_, _) => { list.Children.Clear(); _ = LoadAsync(p, list); };
            list.Children.Add(Words(problem, 14)); list.Children.Add(again);
            return;
        }
        _verses = verses;
        Fill(list); MarkRows();
        if (_step is Step.Read or Step.Listen) ShowFrame();
    }

    void Fill(StackPanel list)
    {
        var size = Phone ? 18.0 : 20.0;
        foreach (var (number, text) in _verses)
        {
            var bar = new Border { Width = 3, CornerRadius = new(1.5), Margin = new(0, 2, 10, 2) };
            bar.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccent"));
            var num = Words(number.ToString(Loc.Culture), 12, "BsMuted"); num.MinWidth = 26; num.Margin = new(0, 5, 0, 0);
            var words = Words(text, size); words.FontFamily = From!.Font(); words.LineHeight = size * 1.6;
            Grid.SetColumn(num, 1); Grid.SetColumn(words, 2);
            var row = new Button { Classes = { "ghost" }, Padding = new(4, 3), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = new Grid { ColumnDefinitions = new("Auto,Auto,*"), Children = { bar, num, words } } };
            AutomationProperties.SetName(row, $"{number} {text}");
            var n = number;
            row.Click += (_, _) => { _verse = _verse == n ? null : n; Haptics.Tap(); MarkRows(); ShowFrame(); };
            _rows.Add((number, row, bar));
            list.Children.Add(row);
        }
    }

    void MarkRows()
    {
        if (_readHint is { } hint) hint.Text = _step == Step.Listen ? L("Welcher Vers spricht dich an? Tippe ihn an.") : L("Lies den Abschnitt langsam. Du hast Zeit.");
        foreach (var (verse, row, bar) in _rows)
        {
            var on = verse == _verse;
            bar.Opacity = on ? 1 : 0;
            if (on) row.Bind(BackgroundProperty, this.GetResourceObservable("BsAccentSoft")); else row.Background = Brushes.Transparent;
        }
    }

    // ---- 4. answer ----------------------------------------------------------------------------------------------------

    Control AnswerPage()
    {
        var p = _passage!;
        var verse = Verse(ChosenWords, Phone ? 18 : 21);
        var where = Words(From!.Label(Chosen!.Value), 13, "BsMuted");
        var box = new TextBox { Text = _text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 120, FontSize = 16, PlaceholderText = L("Ein Satz genügt. Du kannst das Feld auch leer lassen.") };
        box.TextChanged += (_, _) => _text = box.Text ?? "";
        var pray = new CheckBox { Content = new TextBlock { Text = L("Auch in meine Gebetsliste aufnehmen"), TextWrapping = TextWrapping.Wrap }, IsChecked = _pray };
        pray.IsCheckedChanged += (_, _) => _pray = pray.IsChecked == true;
        var question = Title(L(Devotions.QuestionOf(_day))); question.FontSize = Phone ? 20 : 24; question.LineHeight = question.FontSize * 1.35;
        var stack = new StackPanel { Spacing = 12, Children = { Card(new StackPanel { Spacing = 6, Children = { verse, where } }), question, box, pray } };
        if (p.Whole && !From.IsRead(p))
        {
            var read = new CheckBox { Content = new TextBlock { Text = L("{0} als gelesen markieren", p.Label), TextWrapping = TextWrapping.Wrap }, IsChecked = _markRead };
            read.IsCheckedChanged += (_, _) => _markRead = read.IsChecked == true;
            stack.Children.Add(read);
        }
        return Scroll(stack, false);
    }

    // ---- 5. take along ------------------------------------------------------------------------------------------------

    void ShowTaken(Devotion entry)
    {
        _step = Step.Take; _passage = new("", "", entry.Ref.Book, entry.Ref.Chapter);
        Rest(); ShowFrame();
        var all = From!.Entries();
        var verse = Verse(entry.Words, entry.Words.Length switch { < 110 => 30, < 220 => 25, _ => 20 } - (Phone ? 5 : 0)); verse.TextAlignment = TextAlignment.Center;
        var where = Words(From.Label(entry.Ref), 15); where.FontWeight = FontWeight.SemiBold; where.TextAlignment = TextAlignment.Center;
        var streak = ReadingPlans.Streak(all.Select(e => e.Day), DateTime.Today);
        var count = Words(streak > 1 ? L("{0} Tage in Folge", streak) : L("Dieser Vers begleitet dich durch den Tag."), 14); count.TextAlignment = TextAlignment.Center;
        var stack = new StackPanel { Spacing = 14, Children = { verse, where, count } };
        if (entry.Text.Length > 0) stack.Children.Add(Card(Words(entry.Text, 15)));
        if (Devotions.LookBack(all, DateTime.Today) is { } old) stack.Children.Add(BackCard(old));
        var again = new Button { Content = L("Noch eine Stille Zeit"), HorizontalAlignment = HorizontalAlignment.Center };
        again.Click += (_, _) => Begin();
        stack.Children.Add(again);
        _page.Content = Scroll(stack, true);
        ComeIn();
    }

    Border BackCard(Devotion old)
    {
        var stack = new StackPanel { Spacing = 5, Children = { Words(L("Rückblick: {0}", From!.Ago(old.Day)), 12.5, "BsAccent"), Verse(old.Words, 16), Words(From.Label(old.Ref), 12.5, "BsMuted") } };
        if (old.Text.Length > 0) stack.Children.Add(Words(old.Text, 14.5));
        return Card(stack);
    }

    // ---- the journal --------------------------------------------------------------------------------------------------

    const int PerPage = 40;

    public void ShowJournal()
    {
        if (From is null) return;
        if (_step != Step.Journal) _before = _step;
        _step = Step.Journal;
        Rest(); ShowFrame(); _back.IsVisible = false;
        FillJournal(PerPage);
        ComeIn();
    }

    Step _before;

    void FillJournal(int shown, double at = 0)
    {
        var all = From!.Entries();
        var stack = new StackPanel { Spacing = 12, Children = { Title(L("Dein Tagebuch")) } };
        var today = all.Any(e => e.Day == DateTime.Today);
        var running = _before is > Step.Arrive and < Step.Take && _day == DateTime.Today && _verses.Count > 0;
        if (running || !today)
        {
            var go = new Button { Classes = { "primary" }, Content = running ? L("Stille Zeit fortsetzen") : L("Stille Zeit beginnen"), HorizontalAlignment = HorizontalAlignment.Left };
            go.Click += (_, _) => { if (running) Go(_before); else Begin(); };
            stack.Children.Add(go);
        }
        if (all.Count == 0) stack.Children.Add(Words(L("Noch ist es leer. Nach deiner ersten Stillen Zeit steht hier der Vers, der dich begleitet, und was du dazu geschrieben hast."), 15, "BsMuted"));
        else if (Devotions.LookBack(all, DateTime.Today) is { } old) stack.Children.Add(BackCard(old));
        var month = "";
        foreach (var e in all.Take(shown))
        {
            if (e.Day.ToString("Y", Loc.Culture) is var m && m != month) { month = m; var head = Words(m, 13, "BsMuted"); head.FontWeight = FontWeight.SemiBold; head.Margin = new(0, 8, 0, 0); stack.Children.Add(head); }
            stack.Children.Add(Entry(e, shown));
        }
        if (all.Count > shown)
        {
            var more = new Button { Content = L("Ältere zeigen"), HorizontalAlignment = HorizontalAlignment.Left };
            more.Click += (_, _) => FillJournal(shown + PerPage, (_page.Content as ScrollViewer)?.Offset.Y ?? 0);
            stack.Children.Add(more);
        }
        var scroll = Scroll(stack, false);
        _page.Content = scroll;
        if (at > 0) Dispatcher.UIThread.Post(() => scroll.Offset = new Vector(0, at), DispatcherPriority.Loaded);
    }

    Border Entry(Devotion e, int shown)
    {
        double Here() => (_page.Content as ScrollViewer)?.Offset.Y ?? 0;
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(Words(e.Day.ToString("D", Loc.Culture), 12.5, "BsAccent"));
        if (e.Words.Length > 0) stack.Children.Add(Verse(e.Words, 17));
        stack.Children.Add(Words(From!.Label(e.Ref), 12.5, "BsMuted"));
        var thought = Words(e.Text, 15); thought.IsVisible = e.Text.Length > 0;
        stack.Children.Add(thought);
        var open = new Button { Content = L("Zum Text") };
        open.Click += (_, _) => OpenVerse?.Invoke(e.Ref);
        var edit = new Button { Content = L("Bearbeiten") };
        var delete = new Button { Classes = { "ghost" }, Content = L("Löschen"), VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
        var row = new ButtonRow { Margin = new(0, 4, 0, 0), Children = { open, edit, delete } };
        edit.Click += (_, _) =>
        {
            var box = new TextBox { Text = e.Text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 90, FontSize = 15 };
            var save = new Button { Classes = { "primary" }, Content = L("Speichern") };
            var cancel = new Button { Content = L("Abbrechen") };
            save.Click += (_, _) => { From.Change(e.Uid, box.Text ?? ""); FillJournal(shown, Here()); };
            var edits = new ButtonRow { Margin = new(0, 4, 0, 0), Children = { save, cancel } };
            cancel.Click += (_, _) => { stack.Children.Remove(box); stack.Children.Remove(edits); thought.IsVisible = e.Text.Length > 0; row.IsVisible = true; };
            thought.IsVisible = row.IsVisible = false;
            stack.Children.Add(box); stack.Children.Add(edits);
            box.Focus();
        };
        delete.Click += (_, _) =>
        {
            From.Delete(e.Uid, true);
            var undo = new Button { Content = L("Rückgängig") };
            undo.Click += (_, _) => { From.Delete(e.Uid, false); FillJournal(shown, Here()); };
            stack.Children.Clear();
            stack.Children.Add(Words(L("Eintrag gelöscht."), 14, "BsMuted")); stack.Children.Add(new ButtonRow { Children = { undo } });
        };
        stack.Children.Add(row);
        return Card(stack);
    }
}
