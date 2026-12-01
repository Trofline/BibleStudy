using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// The layout of reading (settings, "Ansicht und Bewegung"): how the page around the text is composed. All four show the same text with the
/// same tools; only the arrangement differs.
/// <list type="bullet">
/// <item>Klassisch (the default): the bars above the text, the side panel on the right, as the program always was.</item>
/// <item>Bühne: the text alone in the middle of the stage. A large chapter opening (number, title, how long it reads), the reading bar floats
/// as a dock at the bottom, and a clicked verse gets a small card beside it with the colours and the next steps.</item>
/// <item>Studio: three panes as in a workshop. On the left the book (its chapters as tiles), the sections of the chapter and the work areas;
/// in the middle the text with the verse numbers in a column of their own; on the right the side panel as the inspector.</item>
/// <item>Randspalte: like a printed study Bible. A strip of the chapters above the text, and notes, own cross references and the references of
/// the clicked verse stand in the margin beside their verse, joined to it by a dashed line.</item>
/// </list>
/// On the phone the same ideas fit the narrow screen: the opening and a card at the bottom (Bühne), a strip of chapters and sections above the
/// text (Studio), notes under their verse (Randspalte).
/// </summary>
public partial class MainWindow
{
    static readonly string[] ReadLayouts = ["Classic", "Stage", "Studio", "Margin"];

    string ReadLayout => _settings.ReadLayout is "Stage" or "Studio" or "Margin" ? _settings.ReadLayout : "Classic";
    bool IsLayout(string name) => ReadLayout == name;

    TextBlock? _chapterKicker, _chapterNumeral;
    DockPanel? _rootDock;
    int _readBarIndex = -1;
    bool _readBarFloating;
    Border? _dockCard;
    Button? _dockPrev, _dockNext;
    Border? _studioSide;
    Canvas? _marginLayer;
    Border? _verseCard;
    bool _marginQueued;

    void InitReadLayout()
    {
        // (the variable is for screenshots and tests, as BIBLESTUDY_GLASS is for the glass)
        if (Environment.GetEnvironmentVariable("BIBLESTUDY_LAYOUT") is { Length: > 0 } forced && ReadLayouts.Contains(forced)) _settings.ReadLayout = forced;
        ReadLayoutBox.SelectedIndex = Math.Max(0, Array.IndexOf(ReadLayouts, ReadLayout));
        ReadLayoutBox.SelectionChanged += async (_, _) =>
        {
            if (ReadLayoutBox.SelectedIndex < 0 || ReadLayouts[ReadLayoutBox.SelectedIndex] == ReadLayout) return;
            _settings.ReadLayout = ReadLayouts[ReadLayoutBox.SelectedIndex];
            SaveSettings();
            // the stage is the text alone (the side panel closes, it opens again with any of its tabs); the studio has it as its inspector
            if (!_phone && IsLayout("Stage")) SetPanelOpen(false);
            else if (!_phone && IsLayout("Studio")) SetPanelOpen(true);
            ApplyReadLayout();
            await RedrawChapterAsync();
        };
        ReaderHost.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) UpdateStudioSide(); };
        ReaderPanel.PropertyChanged += (_, e) => { if (e.Property == BoundsProperty) QueueMarginLayout(); };
        ApplyReadLayout();
    }

    /// <summary>Puts the bars where the layout wants them (after the setting changed, after the phone layout came or went).</summary>
    void ApplyReadLayout()
    {
        if (_rootDock is null && ReadBar.Parent is DockPanel root) _rootDock = root;
        SetReadBarFloating(IsLayout("Stage") && !_phone);
        UpdateStudioSide();
        HideVerseCard();
        if (_marginLayer is not null) _marginLayer.Children.Clear();
        FitReader();
    }

    // ---- Bühne: the reading bar as a dock at the bottom -----------------------------------------------------------------------

    IDisposable? _dockClear;

    void SetReadBarFloating(bool on)
    {
        if (on == _readBarFloating || _rootDock is null || ReadBar.Child is null) return;
        _readBarFloating = on;
        if (on)
        {
            _readBarIndex = _rootDock.Children.IndexOf(ReadBar);
            _rootDock.Children.Remove(ReadBar);
            // the bar keeps the whole width (its buttons fold into "more" by that width) but has no ground: only the dock in its middle is seen and
            // takes clicks, beside it the text can be clicked as before
            var dock = (DockPanel)ReadBar.Child;
            ReadBar.Child = null;
            dock.HorizontalAlignment = HorizontalAlignment.Center;
            EnsureDockArrows(dock);
            _dockCard = new Border { Child = dock, CornerRadius = new(26), Padding = new(8, 6), BorderThickness = new(1), BoxShadow = BoxShadows.Parse("0 12 32 0 #33000000"), HorizontalAlignment = HorizontalAlignment.Center };
            _dockCard.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
            _dockCard.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
            ReadBar.Child = _dockCard;
            _dockClear = ReadBar.SetValue(Border.BackgroundProperty, null, Avalonia.Data.BindingPriority.Animation);
            ReadBar.VerticalAlignment = VerticalAlignment.Bottom;
            ReadBar.Margin = new(16, 0, 16, 18);
            ReadBar.ZIndex = 60;
            LeftArea.Children.Add(ReadBar);
        }
        else
        {
            LeftArea.Children.Remove(ReadBar);
            if (_dockCard?.Child is DockPanel dock)
            {
                _dockCard.Child = null;
                ReadBar.Child = null;
                dock.HorizontalAlignment = HorizontalAlignment.Stretch;
                ReadBar.Child = dock;
            }
            _dockCard = null;
            _dockClear?.Dispose(); _dockClear = null;
            ReadBar.ClearValue(VerticalAlignmentProperty);
            ReadBar.Margin = default;
            ReadBar.ZIndex = 0;
            _rootDock.Children.Insert(Math.Clamp(_readBarIndex, 0, _rootDock.Children.Count), ReadBar);
        }
        StyleReadBar();
        if (_dockPrev is not null) _dockPrev.IsVisible = _dockNext!.IsVisible = on;
        QueueGlassFloat();
        Dispatcher.UIThread.Post(FitReadBar, DispatcherPriority.Background);
    }

    /// <summary>The line under the reading bar (not under glass, not as a dock); the dock card loses its ground under glass, where its pills are glass.</summary>
    void StyleReadBar()
    {
        ReadBar.BorderThickness = _glassOn || _readBarFloating ? new Thickness(0) : new Thickness(0, 0, 0, 1);
        if (_dockCard is null) return;
        if (_glassOn) { _dockCard.Background = null; _dockCard.BorderThickness = new(0); _dockCard.BoxShadow = default; }
        else
        {
            _dockCard.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
            _dockCard.BorderThickness = new(1);
            _dockCard.BoxShadow = BoxShadows.Parse("0 12 32 0 #33000000");
        }
    }

    /// <summary>The dock has the chapter arrows at its ends (the top bar keeps its own).</summary>
    void EnsureDockArrows(DockPanel dock)
    {
        if (_dockPrev is not null) return;
        Button Arrow(string data, string tip, Button target, Dock side)
        {
            var b = new Button { Classes = { "tool" }, Width = 36, Height = 36, VerticalAlignment = VerticalAlignment.Center, Content = new Icon { Data = Geo(data), IconSize = 18 } };
            ToolTip.SetTip(b, tip);
            Avalonia.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => target.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            DockPanel.SetDock(b, side);
            return b;
        }
        _dockPrev = Arrow("M15 18l-6-6 6-6", L("Voriges Kapitel"), PrevBtn, Dock.Left);
        _dockNext = Arrow("M9 18l6-6-6-6", L("Nächstes Kapitel"), NextBtn, Dock.Right);
        _dockPrev.Margin = new(0, 0, 6, 0); _dockNext.Margin = new(6, 0, 0, 0);
        dock.Children.Insert(0, _dockPrev);
        dock.Children.Insert(0, _dockNext);
    }

    // ---- the chapter: what each layout adds to the page ----------------------------------------------------------------------

    /// <summary>The sections of the chapter (headings of the translation and own ones), with the verse each one starts at.</summary>
    List<(int Verse, string Text)> ChapterSections()
    {
        var list = new List<(int Verse, string Text)>();
        if (_settings.HeadingMode is not ("Mine" or "None") && _curChapterData?.Headings is { Count: > 0 } hs) list.AddRange(hs.Select(h => (h.BeforeVerse, h.Text)));
        if (OwnHeadingsShown) list.AddRange(_headings.Where(h => h.Level < 3).Select(h => (h.Ref.Verse, h.Text)));
        return list.Where(x => x.Text.Trim().Length > 0).GroupBy(x => x.Verse).Select(g => g.First()).OrderBy(x => x.Verse).ToList();
    }

    int LastVerse => _curChapterData?.Verses.Count > 0 ? _curChapterData.Verses.Max(v => v.Number) : 0;

    /// <summary>Called when a chapter has been put on the page: the layout adds its opening, strips and margin.</summary>
    void DecorateChapter()
    {
        _verseCard = null;
        _marginLayer?.Children.Clear();
        if (_independent || IsLayout("Classic")) { UpdateStudioSide(); return; }
        if (_chapterNumeral is null || _chapterNumeral.Parent != ReaderPanel) return;
        if (_chapterKicker?.Parent == ReaderPanel) ReaderPanel.Children.Remove(_chapterKicker);
        ReaderPanel.Children.Remove(_chapterNumeral);
        const int top = 0;
        switch (ReadLayout)
        {
            case "Stage":
                ReaderPanel.Children.Insert(top, StageOpener());
                // the opening carries the first section as its title: the same heading of the translation is not repeated over the first verse
                if (ChapterSections().FirstOrDefault() is { Verse: <= 1, Text.Length: > 0 } && _verseBoxes.Count > 0)
                {
                    var end = ReaderPanel.Children.IndexOf(_verseBoxes[_verseBoxes.Keys.Min()]);
                    foreach (var c in ReaderPanel.Children.Take(Math.Max(0, end)).Skip(1).OfType<Border>().Where(b => b.Child is TextBlock { FontFamily: var f } && f == UiSerif).Take(1).ToList())
                        ReaderPanel.Children.Remove(c);
                }
                break;
            case "Studio":
                ReaderPanel.Children.Insert(top, StudioHeader());
                if (!_phone && _singleColumn) AddVerseGutter();
                break;
            case "Margin":
                ReaderPanel.Children.Insert(top, MarginHeader());
                if (_phone || !MarginColumnOn) AddInlineNotes();
                break;
        }
        UpdateStudioSide();
        QueueMarginLayout();
    }

    TextBlock Muted(string text, double size = 12.5, FontWeight? weight = null, double spacing = 0)
    {
        var t = new TextBlock { Text = text, FontSize = size, FontWeight = weight ?? FontWeight.Normal, LetterSpacing = spacing, TextWrapping = TextWrapping.Wrap };
        t.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        return t;
    }

    Border MetaChip(string text, string? icon = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (icon is not null) row.Children.Add(new Icon { Data = Geo(icon), IconSize = 13, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = text, FontSize = 12.5, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center });
        var chip = new Border { Child = row, Padding = new(11, 4), CornerRadius = new(13), Margin = new(0, 0, 8, 6), BorderThickness = new(1) };
        chip.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface2"));
        chip.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        return chip;
    }

    // ---- Bühne -----------------------------------------------------------------------------------------------------------------

    /// <summary>The opening of the chapter on the stage: the book above, a large number, the title of its first section and how long it reads.</summary>
    Control StageOpener()
    {
        var book = BookName(_curBook);
        var panel = new StackPanel { Margin = new(10, _phone ? 4 : 8, 10, _phone ? 18 : 30) };
        panel.Children.Add(Muted(L("{0} · Kapitel {1}", book, _curChapter).ToUpperInvariant(), 12.5, FontWeight.SemiBold, 3));
        var number = new TextBlock { Text = _curChapter.ToString(), FontFamily = UiSerif, FontWeight = FontWeight.SemiBold, FontSize = _phone ? 92 : 148, LineHeight = _phone ? 96 : 150, Margin = new(-4, _phone ? 2 : 0, 0, 0) };
        number.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        panel.Children.Add(number);
        if (ChapterSections().FirstOrDefault() is { Text.Length: > 0 } first)
            panel.Children.Add(new TextBlock { Text = first.Text, FontFamily = UiSerif, FontSize = _phone ? 24 : 32, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new(0, 2, 0, 12) });
        var verses = _curChapterData?.Verses ?? [];
        var words = verses.Sum(v => v.Segments.Sum(s => s.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length));
        var notes = _vault.GetNotes().Count(n => n.Ref.Book == _curBook && n.Ref.Chapter == _curChapter);
        var chips = new WrapPanel { Margin = new(0, 6, 0, 0) };
        chips.Children.Add(MetaChip(L("{0} Verse", verses.Count), IcoList));
        chips.Children.Add(MetaChip(L("{0} Min. Lesezeit", Math.Max(1, (int)Math.Round(words / 200.0))), "M12 2a10 10 0 1 0 0 20a10 10 0 0 0 0-20z M12 6v6l4 2"));
        if (notes > 0) chips.Children.Add(MetaChip(notes == 1 ? L("1 Notiz") : L("{0} Notizen", notes), IcoNote));
        if (_read.Contains((_curBook, _curChapter))) chips.Children.Add(MetaChip(L("Gelesen"), "M20 6L9 17l-5-5"));
        panel.Children.Add(chips);
        var rule = new Border { Height = 3, Width = _phone ? 120 : 180, CornerRadius = new(2), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 16, 0, 0) };
        var accent = (Res("BsAccent") as ISolidColorBrush)?.Color ?? Colors.SteelBlue;
        rule.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = { new GradientStop(accent, 0), new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1) },
        };
        panel.Children.Add(rule);
        return panel;
    }

    /// <summary>The card of a clicked verse on the stage: beside the verse when there is room, under it when not, at the bottom on a phone.</summary>
    void ShowVerseCard(int n)
    {
        HideVerseCard();
        if (!_verseBoxes.TryGetValue(n, out var box) || _independent) return;
        var card = VerseCard(n);
        _verseCard = card;
        if (_phone)
        {
            card.VerticalAlignment = VerticalAlignment.Bottom;
            card.Margin = new(10, 0, 10, 12 + _glassBottom);
            card.ZIndex = 70;
            LeftArea.Children.Add(card);
            AnimateIn(card, 0, 40);
            return;
        }
        var layer = MarginLayer();
        var right = ReaderPanel.Bounds.Right;
        if (layer.Bounds.Width - right >= 340)
        {
            card.Width = 316;
            layer.Children.Add(card);
            PlaceBeside(card, box, right + 22);
            AnimateIn(card, -12, 0);
        }
        else
        {
            // no room beside the text (the side panel is open): the card opens under the verse
            card.Margin = new(10, 4, 10, 10);
            ReaderPanel.Children.Insert(ReaderPanel.Children.IndexOf(box) + 1, card);
            AnimateIn(card, 0, -8);
        }
    }

    void PlaceBeside(Control card, Control box, double x)
    {
        if (_marginLayer is null || box.TranslatePoint(new Point(0, 0), _marginLayer) is not { } p) return;
        Canvas.SetLeft(card, x);
        Canvas.SetTop(card, Math.Max(0, p.Y - 4));
    }

    void HideVerseCard()
    {
        if (_verseCard is null) return;
        (_verseCard.Parent as Panel)?.Children.Remove(_verseCard);
        _verseCard = null;
    }

    Border VerseCard(int n)
    {
        var r = new VerseRef(_curBook, _curChapter, n);
        var stack = new StackPanel { Spacing = 10 };
        var close = new Button { Classes = { "tool" }, Width = 28, Height = 28, Content = new Icon { Data = Geo("M6 6l12 12 M18 6L6 18"), IconSize = 14 } };
        ToolTip.SetTip(close, L("Schließen"));
        close.Click += (_, _) => { HideVerseCard(); _selected = null; _selVerses.Clear(); Paint(); };
        var head = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock { Text = Label(r), FontFamily = UiSerif, FontSize = 19, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        stack.Children.Add(head);
        var swatches = new WrapPanel();
        foreach (var hex in PresetColors.Take(6)) { var s = Swatch(hex, h => _ = ApplyColorAsync(h), false, 24); s.Margin = new(0, 0, 6, 0); swatches.Children.Add(s); }
        stack.Children.Add(swatches);
        var actions = new UniformGrid { Columns = 4 };
        foreach (var (label, icon, tab) in new[] { (L("Notiz"), IcoNote, 2), (L("Verweise"), IcoLink, 4), (L("Grundtext"), IcoLanguages, GrundtextTab), (L("Fragen"), IcoChat, AiTab) })
        {
            var b = new Button { Classes = { "tool" }, HorizontalAlignment = HorizontalAlignment.Stretch, Width = double.NaN, Height = 56, Padding = new(0, 6), MinWidth = 0, Content = new StackPanel { Spacing = 4, Children = { new Icon { Data = Geo(icon), IconSize = 17, HorizontalAlignment = HorizontalAlignment.Center }, new TextBlock { Text = label, FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center } } } };
            Avalonia.Automation.AutomationProperties.SetName(b, label);
            b.Click += (_, _) => RevealSideTab(tab);
            actions.Children.Add(b);
        }
        stack.Children.Add(actions);
        var refs = GraphRefsAt(n).Take(2).ToList();
        if (refs.Count > 0 && TranslationBox.SelectedItem is TranslationInfo t)
        {
            stack.Children.Add(Muted(L("Querverweise"), 11.5, FontWeight.SemiBold, 1.5));
            foreach (var x in refs)
            {
                var text = Muted("…", 12.5);
                text.MaxLines = 2; text.TextTrimming = TextTrimming.CharacterEllipsis;
                var name = new TextBlock { Text = Label(x.Target), FontWeight = FontWeight.SemiBold, FontSize = 13 };
                name.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
                var row = new Border { Padding = new(10, 6), CornerRadius = new(10), Cursor = new Cursor(StandardCursorType.Hand), Child = new StackPanel { Spacing = 2, Children = { name, text } } };
                row.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface2"));
                var target = x;
                row.OnPress((_, e) => { if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed) FollowXref(target.Target, target.EndVerse); });
                stack.Children.Add(row);
                _ = Fill(text, t.Id, x);
            }
        }
        var card = new Border { Child = stack, Padding = new(16, 12, 12, 14), CornerRadius = new(18), BorderThickness = new(1), BoxShadow = BoxShadows.Parse("0 14 36 0 #2A000000") };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        return card;

        async Task Fill(TextBlock tb, string translationId, CrossRef x)
        {
            try { tb.Text = await VerseTextAsync(translationId, x); } catch { tb.Text = ""; }
        }
    }

    /// <summary>After a verse was clicked: the layouts that show something for it.</summary>
    void LayoutVerseSelected(int n)
    {
        if (IsLayout("Stage")) ShowVerseCard(n);
        else if (IsLayout("Margin")) QueueMarginLayout();
        else if (IsLayout("Studio")) UpdateStudioSide();
    }

    /// <summary>After the selection was taken away: the card goes with it.</summary>
    void LayoutSelectionCleared()
    {
        if (_selected is null && _selVerses.Count == 0 && _verseCard is not null) HideVerseCard();
    }

    // ---- Studio ----------------------------------------------------------------------------------------------------------------

    /// <summary>The head of the page in the studio: where you are (testament, book, chapter), the chapter as title and how to look at it.</summary>
    Control StudioHeader()
    {
        var book = BookName(_curBook);
        var nt = BookCategories.IsNewTestament(BookCategories.Of(_curBook));
        var panel = new StackPanel { Spacing = 6, Margin = new(10, 0, 10, 22) };
        panel.Children.Add(Muted($"{(nt ? L("Neues Testament") : L("Altes Testament"))}  ›  {book}  ›  {L("Kapitel {0}", _curChapter)}", 12.5));
        panel.Children.Add(new TextBlock { Text = $"{book} {_curChapter}", FontFamily = UiSerif, FontSize = _phone ? 30 : 38, FontWeight = FontWeight.SemiBold });
        var seg = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        Button Seg(string text, bool on, Action act)
        {
            var b = new Button { Classes = { "seg" }, Content = text, Padding = new(14, 5) };
            if (on) b.Classes.Add("active");
            b.Click += (_, _) => act();
            return b;
        }
        seg.Children.Add(Seg(L("Lesen"), true, () => { }));
        seg.Children.Add(Seg(L("Parallel"), false, () => ParallelBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent))));
        seg.Children.Add(Seg(L("Grundtext"), false, () => RevealSideTab(GrundtextTab)));
        seg.Children.Add(Seg(L("Anhören"), false, () => ListenBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent))));
        var track = new Border { Classes = { "segtrack" }, Child = seg, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 6, 0, 0) };
        panel.Children.Add(track);
        if (_phone)
        {
            // the left pane of the desktop does not fit: its chapters and sections are two strips here
            panel.Children.Add(ChapterStrip());
            if (SectionChips() is { } sections) panel.Children.Add(sections);
        }
        return panel;
    }

    bool StudioGutter => IsLayout("Studio") && !_phone && _singleColumn && !_independent;

    /// <summary>The verse numbers in a column of their own, left of the text (their number leaves the text: see FillCell).</summary>
    void AddVerseGutter()
    {
        foreach (var (n, box) in _verseBoxes)
        {
            if (box.Child is not Control inner) continue;
            box.Child = null;
            var num = new TextBlock { Text = n.ToString(), Width = 30, TextAlignment = TextAlignment.Right, FontSize = 13, FontWeight = FontWeight.SemiBold, Margin = new(0, Math.Max(2, _fontSize * 0.28), 14, 0) };
            num.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsVerseNumber"));
            DockPanel.SetDock(num, Dock.Left);
            box.Child = new DockPanel { Background = Brushes.Transparent, Children = { num, inner } };
        }
    }

    /// <summary>The left pane of the studio (desktop): the book with its chapters, the sections of the chapter, the work areas.</summary>
    void UpdateStudioSide()
    {
        var want = IsLayout("Studio") && !_phone && ReaderHost.IsVisible && !_settings.FocusMode && !_settings.SplitView && _rootDock is not null;
        if (!want)
        {
            if (_studioSide is not null) _studioSide.IsVisible = false;
            return;
        }
        if (_studioSide is null)
        {
            _studioSide = new Border { Width = 250, BorderThickness = new(0, 0, 1, 0) };
            _studioSide.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
            _studioSide.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
            DockPanel.SetDock(_studioSide, Dock.Left);
            _rootDock!.Children.Insert(_rootDock.Children.IndexOf(MainArea), _studioSide);
        }
        _studioSide.IsVisible = true;
        var stack = new StackPanel { Spacing = 8, Margin = new(16, 18, 14, 18) };
        stack.Children.Add(new TextBlock { Text = BookName(_curBook), FontFamily = UiSerif, FontSize = 24, FontWeight = FontWeight.SemiBold });
        var count = _books.FirstOrDefault(b => b.Id == _curBook)?.NumberOfChapters ?? 0;
        stack.Children.Add(Muted(count == 1 ? L("1 Kapitel") : L("{0} Kapitel", count), 12));
        var grid = new WrapPanel { Margin = new(0, 4, 0, 6) };
        for (var c = 1; c <= count; c++) grid.Children.Add(ChapterTile(c, 36));
        stack.Children.Add(grid);
        var sections = ChapterSections();
        stack.Children.Add(Muted(L("Abschnitte").ToUpperInvariant(), 11.5, FontWeight.SemiBold, 1.5));
        if (sections.Count == 0) stack.Children.Add(Muted(L("Diese Übersetzung hat keine Überschriften."), 12));
        for (var i = 0; i < sections.Count; i++)
        {
            var (from, text) = sections[i];
            var to = i + 1 < sections.Count ? sections[i + 1].Verse - 1 : LastVerse;
            var title = new TextBlock { Text = text, FontSize = 13.5, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap };
            var b = new Button { Classes = { "listrow" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new(8, 6),
                Content = new StackPanel { Spacing = 1, Children = { title, Muted(to > from ? L("Vers {0}–{1}", from, to) : L("Vers {0}", from), 11.5) } } };
            if (_selected is int s && s >= from && s <= to) b.Classes.Add("active");
            var v = from;
            b.Click += (_, _) => { SelectVerse(v); ScrollToVerse(v); };
            stack.Children.Add(b);
        }
        stack.Children.Add(new Border { Height = 6 });
        stack.Children.Add(Muted(L("Arbeitsbereiche").ToUpperInvariant(), 11.5, FontWeight.SemiBold, 1.5));
        foreach (var (label, icon, tab) in new[]
        {
            (L("Suche"), "M11 19a8 8 0 1 0 0-16a8 8 0 0 0 0 16z M21 21l-4.35-4.35", 0), (L("Notizen"), IcoNote, 2), (L("Querverweise"), IcoLink, 4),
            (L("Wortstudie"), IcoBook, 3), (L("Grundtext"), IcoLanguages, GrundtextTab), (L("Zusammen studieren"), IcoUsers, CollabTab), (L("KI"), IcoChat, AiTab),
        })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { new Icon { Data = Geo(icon), IconSize = 16, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, FontSize = 13.5 } } };
            var b = new Button { Classes = { "listrow" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new(8, 7), Content = row };
            if (SidePanel.IsVisible && SideTabs.SelectedIndex == tab) b.Classes.Add("active");
            b.Click += (_, _) => RevealSideTab(tab);
            stack.Children.Add(b);
        }
        _studioSide.Child = new ScrollViewer { Content = stack };
    }

    /// <summary>A chapter as a small square: the current one in the accent colour, read ones tinted.</summary>
    Border ChapterTile(int c, double size)
    {
        var current = c == _curChapter;
        var text = new TextBlock { Text = c.ToString(), FontSize = size > 32 ? 13 : 12, FontWeight = current ? FontWeight.Bold : FontWeight.Medium, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var tile = new Border { Width = size, Height = size, CornerRadius = new(size * 0.28), Margin = new(0, 0, 5, 5), Child = text, Cursor = new Cursor(StandardCursorType.Hand) };
        if (current)
        {
            tile.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccent"));
            text.Foreground = Brushes.White;
        }
        else tile.Bind(Border.BackgroundProperty, this.GetResourceObservable(_read.Contains((_curBook, c)) ? "BsAccentSoft" : "BsSurface2"));
        ToolTip.SetTip(tile, L("Kapitel {0}", c));
        var book = _curBook;
        tile.OnPress((_, e) => { if (e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed && !current) _ = GoToAsync(book, c); });
        return tile;
    }

    /// <summary>All chapters of the book in one row that scrolls sideways (phone) or wraps (desktop, Randspalte).</summary>
    Control ChapterStrip()
    {
        var count = _books.FirstOrDefault(b => b.Id == _curBook)?.NumberOfChapters ?? 0;
        if (!_phone)
        {
            var wrap = new WrapPanel { Margin = new(0, 6, 0, 0) };
            for (var c = 1; c <= count; c++) wrap.Children.Add(ChapterTile(c, 30));
            return wrap;
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (var c = 1; c <= count; c++) row.Children.Add(ChapterTile(c, 34));
        var scroll = new ScrollViewer { Content = row, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Margin = new(0, 8, 0, 0) };
        // the current chapter in view
        Dispatcher.UIThread.Post(() => scroll.Offset = new Vector(Math.Max(0, (_curChapter - 3) * 39), 0), DispatcherPriority.Background);
        return scroll;
    }

    /// <summary>The sections of the chapter as chips that lead to their first verse (phone).</summary>
    Control? SectionChips()
    {
        var sections = ChapterSections();
        if (sections.Count == 0) return null;
        var wrap = new WrapPanel { Margin = new(0, 4, 0, 0) };
        foreach (var (v, text) in sections)
        {
            var chip = MetaChip(Shorten(text, 34));
            chip.Cursor = new Cursor(StandardCursorType.Hand);
            var verse = v;
            chip.OnPress((_, e) => { if (e.GetCurrentPoint(chip).Properties.IsLeftButtonPressed) { SelectVerse(verse); ScrollToVerse(verse); } });
            wrap.Children.Add(chip);
        }
        return wrap;
    }

    // ---- Randspalte ------------------------------------------------------------------------------------------------------------

    /// <summary>Wide enough for a margin column beside the text (desktop).</summary>
    bool MarginColumnOn => IsLayout("Margin") && !_phone && _singleColumn && !_independent && ReaderScroll.Bounds.Width - 64 - _pathGutterWidth >= 560 + MarginWidth;

    const double MarginWidth = 320;

    /// <summary>The head of the page with a margin: the chapter as title, its sections in one line, the strip of all chapters.</summary>
    Control MarginHeader()
    {
        var panel = new StackPanel { Spacing = 4, Margin = new(10, 0, 10, 24) };
        panel.Children.Add(Muted(BookName(_curBook).ToUpperInvariant(), 12.5, FontWeight.SemiBold, 3));
        var title = new TextBlock { Text = $"{BookName(_curBook)} {_curChapter}", FontFamily = UiSerif, FontSize = _phone ? 36 : 52, FontWeight = FontWeight.SemiBold };
        title.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        panel.Children.Add(title);
        var sections = ChapterSections();
        if (sections.Count > 0) panel.Children.Add(new TextBlock { Text = string.Join("  ·  ", sections.Select(s => s.Text)), FontFamily = UiSerif, FontSize = 17, FontStyle = FontStyle.Italic, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 6) });
        panel.Children.Add(ChapterStrip());
        var line = new Border { Height = 1, Margin = new(0, 12, 0, 0) };
        line.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsBorder"));
        panel.Children.Add(line);
        return panel;
    }

    /// <summary>The canvas over the text in the scroller (it scrolls with it): the margin and the card beside a verse.</summary>
    Canvas MarginLayer()
    {
        if (_marginLayer is not null) return _marginLayer;
        _marginLayer = new Canvas { ClipToBounds = false, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Stretch };
        if (ReaderPanel.Parent is Panel host) host.Children.Add(_marginLayer);
        return _marginLayer;
    }

    void QueueMarginLayout()
    {
        if (_marginQueued || !IsLayout("Margin") && _verseCard?.Parent != _marginLayer) return;
        _marginQueued = true;
        Dispatcher.UIThread.Post(() => { _marginQueued = false; LayoutMargin(); }, DispatcherPriority.Background);
    }

    /// <summary>What a verse has to say in the margin: its note, your own cross references, and for the clicked verse its references.</summary>
    List<(int Verse, Control Card)> MarginCards()
    {
        var list = new List<(int, Control)>();
        var notes = _vault.GetNotes().Where(n => n.Ref.Book == _curBook && n.Ref.Chapter == _curChapter).ToDictionary(n => n.Ref.Verse, n => n.Text);
        var tid = (TranslationBox.SelectedItem as TranslationInfo)?.Id ?? "";
        foreach (var n in _verseBoxes.Keys.Order())
        {
            var parts = new List<Control>();
            if (notes.TryGetValue(n, out var text) && text.Trim().Length > 0)
            {
                var body = new TextBlock { Text = Shorten(text.Trim(), 220), FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 19 };
                parts.Add(new StackPanel { Spacing = 4, Children = { Kind(IcoNote, L("Notiz")), body } });
            }
            var mine = MyXrefsAt(n);
            var printed = n == _selected ? GraphRefsAt(n).Take(5).ToList() : [];
            if (mine.Count > 0 || printed.Count > 0)
            {
                var chips = new WrapPanel();
                foreach (var x in mine) chips.Children.Add(MyXrefChip(x, n, tid));
                foreach (var r in printed) { var t = r; chips.Children.Add(Chip(Label(r.Target) + (r.EndVerse > r.Target.Verse ? "–" + r.EndVerse : ""), () => FollowXref(t.Target, t.EndVerse), tid, r)); }
                parts.Add(new StackPanel { Spacing = 6, Children = { Kind(IcoLink, L("Querverweise")), chips } });
            }
            if (parts.Count == 0) continue;
            var card = new Border { Child = new StackPanel { Spacing = 10, Children = { new TextBlock { Text = L("Vers {0}", n), FontSize = 11, FontWeight = FontWeight.Bold, Opacity = 0.6 } } }, Padding = new(14, 10), CornerRadius = new(14), BorderThickness = new(1), Width = MarginWidth - 40 };
            foreach (var p in parts) ((StackPanel)card.Child).Children.Add(p);
            card.Bind(Border.BackgroundProperty, this.GetResourceObservable(n == _selected ? "BsAccentSoft" : "BsSurface"));
            card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
            var verse = n;
            card.OnPress((_, e) => { if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed && _selected != verse) SelectVerse(verse); });
            list.Add((n, card));
        }
        return list;

        Control Kind(string icon, string label)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new Icon { Data = Geo(icon), IconSize = 13, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = label.ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeight.Bold, LetterSpacing = 1.2, VerticalAlignment = VerticalAlignment.Center } } };
            row.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
            return row;
        }
    }

    /// <summary>Puts the margin cards beside their verse (one under the other where they would overlap), with a dashed line to the verse.</summary>
    void LayoutMargin()
    {
        if (_verseCard is not null && _verseCard.Parent == _marginLayer && _selected is int s && _verseBoxes.TryGetValue(s, out var sb)) PlaceBeside(_verseCard, sb, ReaderPanel.Bounds.Right + 22);
        if (!IsLayout("Margin")) return;
        var layer = MarginLayer();
        layer.Children.Clear();
        layer.Height = double.NaN;
        if (!MarginColumnOn) return;
        var left = ReaderPanel.Bounds.Right + 36;
        var stroke = Res("BsBorder") ?? Brushes.Gray;
        double bottom = 0;
        foreach (var (n, card) in MarginCards())
        {
            if (!_verseBoxes.TryGetValue(n, out var box) || box.TranslatePoint(new Point(0, 0), layer) is not { } p) continue;
            card.Measure(new Size(MarginWidth - 40, double.PositiveInfinity));
            var y = Math.Max(p.Y, bottom + 10);
            Canvas.SetLeft(card, left);
            Canvas.SetTop(card, y);
            var line = new Line { StartPoint = new Point(ReaderPanel.Bounds.Right + 2, p.Y + 16), EndPoint = new Point(left - 2, y + 16), Stroke = stroke, StrokeThickness = 1.2, StrokeDashArray = [3, 3], IsHitTestVisible = false };
            layer.Children.Add(line);
            layer.Children.Add(card);
            bottom = y + card.DesiredSize.Height;
        }
        // the page reaches as far down as the last card
        layer.Height = bottom + 40;
    }

    /// <summary>No room for a margin (phone, narrow window): a note stands under its verse as a small card.</summary>
    void AddInlineNotes()
    {
        var notes = _vault.GetNotes().Where(n => n.Ref.Book == _curBook && n.Ref.Chapter == _curChapter && n.Text.Trim().Length > 0).ToList();
        foreach (var note in notes)
        {
            if (!_verseBoxes.TryGetValue(note.Ref.Verse, out var box)) continue;
            var icon = new Icon { Data = Geo(IcoNote), IconSize = 13, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 2, 8, 0) };
            icon.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
            DockPanel.SetDock(icon, Dock.Left);
            var text = new TextBlock { Text = Shorten(note.Text.Trim(), 160), FontSize = 13, TextWrapping = TextWrapping.Wrap };
            var card = new Border { Child = new DockPanel { Children = { icon, text } }, Padding = new(12, 8), Margin = new(_phone ? 6 : 30, 2, 6, 10), CornerRadius = new(12), BorderThickness = new(3, 0, 0, 0), Cursor = new Cursor(StandardCursorType.Hand) };
            card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface2"));
            card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsAccent"));
            var verse = note.Ref.Verse;
            card.OnPress((_, e) => { if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) { SelectVerse(verse); RevealSideTab(2); } });
            ReaderPanel.Children.Insert(ReaderPanel.Children.IndexOf(box) + 1, card);
        }
    }
}
