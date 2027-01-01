using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>Learning Greek and Hebrew: alphabet, letter quiz and a vocabulary trainer with spaced repetition (words from the Strong's dictionary).</summary>
public partial class MainWindow
{
    const int LearnTab = 22;
    const int NewCardsPerSession = 10;

    LearnStore? _learnStore;
    LearnStore Learn => _learnStore ??= new LearnStore(Path.Combine(AppPaths.Root, "learn.json"));
    bool _learnGreek = true;
    readonly StackPanel _learnArea = new() { Spacing = 8 };
    readonly Random _rng = new();
    int _quizRight, _quizTotal;

    void BuildLearnUi()
    {
        LearnPanel.Children.Clear();
        LearnPanel.Children.Add(new TextBlock { Text = L("GRIECHISCH UND HEBRÄISCH LERNEN"), Classes = { "eyebrow" } });

        var now = DateTime.Now;
        var pick = new Grid { ColumnDefinitions = new("*,10,*") };
        foreach (var greek in new[] { true, false })
        {
            var card = LanguageCard(greek);
            Grid.SetColumn(card, greek ? 0 : 2);
            pick.Children.Add(card);
        }
        LearnPanel.Children.Add(PressCard.Group(pick));

        var ids = Learning.Vocabulary(_learnGreek);
        var due = ids.Count(i => Learn.IsDue(i, now));
        var vocab = new Button { Content = due > 0 ? L("Vokabeln üben ({0})", due) : L("Vokabeln üben"), Classes = { "primary" } };
        vocab.Click += (_, _) => StartVocabulary();
        var quiz = new Button { Content = L("Buchstaben-Quiz") };
        quiz.Click += (_, _) => { _quizRight = _quizTotal = 0; ShowQuizQuestion(); };
        LearnPanel.Children.Add(new ButtonRow { Margin = new(0, 4, 0, 0), Children = { vocab, quiz } });

        _learnArea.Children.Clear();
        LearnPanel.Children.Add(_learnArea);
        var heading = new TextBlock { Text = _learnGreek ? L("Das griechische Alphabet") : L("Das hebräische Alphabet"), FontSize = 20, FontWeight = FontWeight.SemiBold, FontFamily = UiSerif, TextWrapping = TextWrapping.Wrap };
        LearnPanel.Children.Add(heading);
        LearnPanel.Children.Add(new TextBlock { Text = _learnGreek ? L("Tippe auf einen Buchstaben und sieh, wie er klingt und wo er vorkommt.") : L("Gelesen wird von rechts nach links. Tippe auf einen Buchstaben und sieh, wie er klingt und wo er vorkommt."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
        LearnPanel.Children.Add(AlphabetView());
        LearnPanel.Children.Add(new TextBlock { Text = L("Die Bedeutungen sind englisch (Strong's Dictionary). Die Wörter kommen nach Häufigkeit und Wichtigkeit; richtig Gewusstes kommt später wieder, Vergessenes früher."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 0) });
    }

    /// <summary>One of the two languages to choose: its first letters large, its name and how many of its words are learned.</summary>
    PressCard LanguageCard(bool greek)
    {
        var chosen = greek == _learnGreek;
        var ids = Learning.Vocabulary(greek);
        var known = ids.Count(i => Learn.Get(i)?.Box >= 3);
        var label = greek ? L("Griechisch") : L("Hebräisch");
        var learned = L("{0} von {1} Wörtern gelernt", known, ids.Count);
        var letters = new TextBlock { Text = greek ? "Αα" : "אב", FontSize = 44, FontFamily = ScriptureFont, FlowDirection = greek ? FlowDirection.LeftToRight : FlowDirection.RightToLeft, HorizontalAlignment = HorizontalAlignment.Left };
        letters.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(chosen ? "BsAccent" : "BsMuted"));
        var card = new PressCard
        {
            Padding = new(14, 8, 14, 12), CornerRadius = new(16), BorderThickness = new(1.5), Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    letters,
                    new TextBlock { Text = label, FontSize = 15, FontWeight = FontWeight.SemiBold },
                    new ProgressBar { Minimum = 0, Maximum = Math.Max(1, ids.Count), Value = known, Height = 5, MinHeight = 5, MinWidth = 0, Margin = new(0, 2, 0, 0) },
                    new TextBlock { Text = learned, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
                },
            },
        };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable(chosen ? "BsAccentSoft" : "BsSurface2"));
        if (chosen) card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsAccent")); else card.BorderBrush = Brushes.Transparent;
        Avalonia.Automation.AutomationProperties.SetName(card, label + ", " + learned);
        void Choose() { if (_learnGreek == greek) return; _learnGreek = greek; BuildLearnUi(); }
        card.Act = Choose;
        card.OnPress((_, e) => { if (e.Pointer.Type == PointerType.Touch || e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) Choose(); });
        return card;
    }

    /// <summary>
    /// The alphabet as large tiles that fill the width, the Hebrew one from right to left as it is written. A tap opens the letter below its row:
    /// its forms, its sound and a word of the Bible that begins with it; a second tap closes it.
    /// </summary>
    Control AlphabetView()
    {
        var letters = _learnGreek ? Learning.Greek : Learning.Hebrew;
        var grid = PressCard.Group(new LetterGrid { FlowDirection = _learnGreek ? FlowDirection.LeftToRight : FlowDirection.RightToLeft, Margin = new(0, 2, 0, 0) });
        var tiles = new List<PressCard>();
        var at = -1;

        void Show(int i)
        {
            if (at >= 0) tiles[at].BorderBrush = Brushes.Transparent;
            if (at == i) { at = -1; grid.Open(null, 0); return; }
            at = i;
            tiles[i].BorderBrush = Res("BsAccent");
            var card = LetterCard(letters[i]);
            grid.Open(card, i);
            AnimateIn(card, 0, -8);
        }

        for (var n = 0; n < letters.Length; n++)
        {
            var l = letters[n];
            var i = n;
            var forms = l.Glyph.Split(' ');
            var glyph = new TextBlock { Text = _learnGreek ? forms[0] + forms[1] : forms[0], FontSize = 32, FontFamily = ScriptureFont, HorizontalAlignment = HorizontalAlignment.Center };
            glyph.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
            var tile = new PressCard
            {
                FlowDirection = FlowDirection.LeftToRight, Padding = new(2, 6, 2, 8), CornerRadius = new(14), BorderThickness = new(1.5), BorderBrush = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand),
                Child = new StackPanel { Children = { glyph, new TextBlock { Text = l.Name, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } } },
            };
            tile.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface2"));
            Avalonia.Automation.AutomationProperties.SetName(tile, l.Name);
            tile.Act = () => Show(i);
            tile.OnPress((_, e) => { if (e.Pointer.Type == PointerType.Touch || e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed) Show(i); });
            tiles.Add(tile);
            grid.Children.Add(tile);
        }

        return grid;
    }

    /// <summary>A letter opened: all its forms, name and sound, and an example word from the dictionary (left out when that is not there).</summary>
    Border LetterCard(Letter l)
    {
        var greek = _learnGreek;
        var forms = l.Glyph.Split(' ');
        var glyph = new TextBlock { Text = string.Join("  ", forms), FontSize = 54, FontFamily = ScriptureFont, FlowDirection = greek ? FlowDirection.LeftToRight : FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center };
        glyph.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        var words = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Margin = new(18, 0, 0, 0) };
        words.Children.Add(new TextBlock { Text = l.Name, FontSize = 18, FontWeight = FontWeight.SemiBold });
        words.Children.Add(new TextBlock { Text = l.Translit + "  " + l.Sound, Opacity = 0.75 });
        if (Learning.FinalForm(l) is { } final) words.Children.Add(new TextBlock { Text = L("Am Wortende: {0}", final), Classes = { "caption" } });
        var head = new DockPanel { Children = { glyph, words } };
        DockPanel.SetDock(glyph, Dock.Left);
        var body = new StackPanel { Spacing = 8, Children = { head } };
        var card = new Border { FlowDirection = FlowDirection.LeftToRight, Padding = new(16, 10, 16, 14), CornerRadius = new(16), Child = body };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccentSoft"));
        _ = Example();
        return card;

        async Task Example()
        {
            if (Learning.Example(l) is not { } id) return;
            StrongsEntry? e;
            try { e = await _strongs.LookupAsync(id); } catch { return; }   // offline and never loaded: the letter alone
            if (e is null) return;
            var word = new TextBlock { Text = e.Lemma, FontSize = 28, FontFamily = ScriptureFont, FlowDirection = greek ? FlowDirection.LeftToRight : FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center };
            var sound = new TextBlock { Text = e.Translit, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.75, Margin = new(12, 0, 0, 0) };
            var more = new Button { Content = L("Alle Vorkommen"), HorizontalAlignment = HorizontalAlignment.Left };
            more.Click += async (_, _) => await ShowConcordanceAsync(id, $"{id}  {e.Lemma}");
            body.Children.Add(new TextBlock { Text = L("Ein Wort damit"), Classes = { "caption" } });
            body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { word, sound } });
            body.Children.Add(new TextBlock { Text = e.Definition.Length > 0 ? e.Definition : e.KjvUsage, TextWrapping = TextWrapping.Wrap, FontSize = 13, MaxLines = 3, TextTrimming = TextTrimming.WordEllipsis });
            body.Children.Add(more);
            Avalonia.Threading.Dispatcher.UIThread.Post(() => card.BringIntoView(), Avalonia.Threading.DispatcherPriority.Background);   // whole, also below the last row in view
        }
    }

    // ---- letter quiz -----------------------------------------------------------------------------------------------

    void ShowQuizQuestion()
    {
        var letters = _learnGreek ? Learning.Greek : Learning.Hebrew;
        var right = letters[_rng.Next(letters.Length)];
        var options = letters.Where(l => l != right).OrderBy(_ => _rng.Next()).Take(3).Append(right).OrderBy(_ => _rng.Next()).ToList();
        _learnArea.Children.Clear();
        var glyph = new TextBlock { Text = right.Glyph.Split(' ')[0], FontSize = 76, FontFamily = ScriptureFont, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        glyph.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        var tile = new Border { Width = 132, Height = 132, CornerRadius = new(26), HorizontalAlignment = HorizontalAlignment.Center, Child = glyph };
        tile.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccentSoft"));
        var feedback = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var next = new Button { Content = L("Weiter"), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Center, IsVisible = false };
        next.Click += (_, _) => ShowQuizQuestion();
        var buttons = new List<Button>();
        var grid = new Avalonia.Controls.Primitives.UniformGrid { Columns = 2 };
        foreach (var o in options)
        {
            var b = new Button { Content = o.Name, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new(3) };
            b.Click += (_, _) =>
            {
                _quizTotal++;
                var ok = o == right;
                if (ok) _quizRight++;
                feedback.Text = ok ? L("Richtig!") : L("Falsch – das ist {0} ({1}).", right.Name, right.Translit);
                foreach (var x in buttons) x.IsEnabled = false;
                b.Classes.Set("primary", ok);
                next.IsVisible = true;
            };
            buttons.Add(b); grid.Children.Add(b);
        }
        _learnArea.Children.Add(Card(new StackPanel { Spacing = 8, Children = { new TextBlock { Text = L("Wie heißt dieser Buchstabe?"), Classes = { "caption" }, HorizontalAlignment = HorizontalAlignment.Center }, tile, grid, feedback, next, new TextBlock { Text = L("Richtig: {0} von {1}", _quizRight, _quizTotal), Classes = { "caption" }, HorizontalAlignment = HorizontalAlignment.Center } } }));
    }

    // ---- vocabulary trainer ----------------------------------------------------------------------------------------

    List<string> _queue = [];
    int _queuePos;

    void StartVocabulary()
    {
        var ids = Learning.Vocabulary(_learnGreek);
        var now = DateTime.Now;
        _queue = [.. ids.Where(i => Learn.IsDue(i, now)), .. ids.Where(i => Learn.Get(i) is null).Take(NewCardsPerSession)];
        _queuePos = 0;
        if (_queue.Count == 0)
        {
            _learnArea.Children.Clear();
            _learnArea.Children.Add(Card(new TextBlock { Text = L("Für heute ist alles gelernt. Komm morgen wieder – oder übe das Alphabet."), TextWrapping = TextWrapping.Wrap }));
            return;
        }
        _ = ShowCardAsync();
    }

    Border Card(Control content)
    {
        var b = new Border { Child = content, Padding = new(14), CornerRadius = new(12), BorderThickness = new(1) };
        b.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        return b;
    }

    async Task ShowCardAsync()
    {
        if (_queuePos >= _queue.Count)
        {
            BuildLearnUi();
            _learnArea.Children.Add(Card(new TextBlock { Text = L("Fertig für jetzt – {0} Karten geübt.", _queue.Count), TextWrapping = TextWrapping.Wrap }));
            return;
        }
        var id = _queue[_queuePos];
        _learnArea.Children.Clear();
        StrongsEntry? e;
        try { e = await _strongs.LookupAsync(id); }
        catch (Exception ex) { _learnArea.Children.Add(Card(new TextBlock { Text = L("Wörterbuch nicht verfügbar: ") + NetError.Describe(ex), TextWrapping = TextWrapping.Wrap })); return; }
        if (_learnArea.Children.Count > 0) return;   // started twice, or left meanwhile: something else is shown already
        if (e is null) { _queuePos++; await ShowCardAsync(); return; }

        var rtl = id[0] == 'H';
        var lemma = new TextBlock { Text = e.Lemma, FontSize = 46, FontFamily = ScriptureFont, HorizontalAlignment = HorizontalAlignment.Center, FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        lemma.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        var sound = new TextBlock { Text = (e.Translit + (e.Pronunciation.Length > 0 ? "  ·  " + e.Pronunciation : "")).Trim(), HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.75 };
        var answer = new StackPanel { Spacing = 3, IsVisible = false };
        var meaning = e.Definition.Length > 0 ? e.Definition : e.KjvUsage;
        answer.Children.Add(new TextBlock { Text = meaning, TextWrapping = TextWrapping.Wrap });
        if (e.KjvUsage.Length > 0 && e.Definition.Length > 0) answer.Children.Add(new TextBlock { Text = "KJV: " + e.KjvUsage, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
        if (e.Derivation.Length > 0) answer.Children.Add(new TextBlock { Text = L("Herkunft:") + " " + e.Derivation, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
        answer.Children.Add(new TextBlock { Text = id, Classes = { "caption" } });

        var reveal = new Button { Content = L("Bedeutung zeigen"), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Center };
        var rate = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, IsVisible = false };
        var knew = new Button { Content = L("Gewusst"), Classes = { "primary" } };
        var again = new Button { Content = L("Noch nicht") };
        rate.Children.Add(again); rate.Children.Add(knew);
        reveal.Click += (_, _) => { answer.IsVisible = true; rate.IsVisible = true; reveal.IsVisible = false; };
        async void Rate(bool ok)
        {
            if (!knew.IsEnabled) return;   // a quick double click answers once, not twice (which skipped the next card)
            knew.IsEnabled = again.IsEnabled = false;
            Learn.Answer(id, ok, DateTime.Now);
            if (!ok) _queue.Add(id);   // comes back at the end of this session
            _queuePos++;
            await ShowCardAsync();
        }
        knew.Click += (_, _) => Rate(true);
        again.Click += (_, _) => Rate(false);

        var cardView = Card(new StackPanel
        {
            Spacing = 8,
            Children = { new TextBlock { Text = L("Karte {0} von {1}", _queuePos + 1, _queue.Count), Classes = { "caption" }, HorizontalAlignment = HorizontalAlignment.Center }, lemma, sound, reveal, answer, rate },
        });
        _learnArea.Children.Add(cardView);
        AnimateIn(cardView, 24, 0);
    }
}

