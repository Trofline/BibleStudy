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
/// The presentation: verses from the reader or pieces of the materials on a second screen (see <see cref="ProjectorWindow"/>), with the
/// speaker's view beside the text (see <see cref="PresenterView"/>). Whatever is chosen in the text while it runs, a verse, several or single
/// words, is shown at once (unless switched off), and a step on or back moves the choice in the text along. "On" goes through the chapter, or
/// through the own slides when these are shown. A chip in the status bar opens and closes the speaker's view.
/// </summary>
public partial class MainWindow
{
    /// <summary>Verses as they are shown: all of one chapter, in one translation.</summary>
    sealed record ShownVerses(string Book, int Chapter, IReadOnlyList<int> Verses, string Translation)
    {
        public bool Same(ShownVerses? o) => o is not null && o.Book == Book && o.Chapter == Chapter && o.Translation == Translation && o.Verses.SequenceEqual(Verses);
        public string Key => $"{Book} {Chapter}:{string.Join(",", Verses)}";
    }

    ProjectorWindow? _projector;
    PresenterView? _presenter;
    Border? _presenterFrame;
    ShownVerses? _shownVerses;       // null while it shows a piece of the materials or the QR code
    ShownVerses? _stripVerses;       // the chapter the overview shows (stays while a text is shown)
    int _stepSpan = 1;               // so many verses each step goes on
    int _ownAt = -1;                 // the own slide shown last
    bool _ownAside, _ownShown;       // something else is shown in between; the own slides are what "on" goes through
    int _showRun;                    // only the newest slide may appear (a slow chapter must not come after it)
    bool _readerBusy;
    string _followedKey = "";
    DispatcherTimer? _followTimer;

    ProjectorWindow Projector()
    {
        if (_projector is { } p) return p;
        p = new ProjectorWindow(ScriptureFont, new ShowBoard()) { Title = L("BibleStudy – Beamer") };
        p.Look = Enum.TryParse<SlideView.Ground>(_settings.ProjectorLook, out var look) ? look : SlideView.Ground.Scene;
        p.LetterSize = _settings.ProjectorSize;
        p.LookChanged += () =>
        {
            if (_settings.ProjectorLook != p.Look.ToString() || _settings.ProjectorSize != p.LetterSize) { _settings.ProjectorLook = p.Look.ToString(); _settings.ProjectorSize = p.LetterSize; SaveSettings(); }
            _presenter?.SetLook(p); UpdateProjectorChip();
        };
        p.Step += dir => _ = StepProjectorAsync(dir);
        p.GoVerse += n => _ = PickVerseAsync(n, false);
        p.Overview = OverviewAsync;
        p.Closed += (_, _) => ProjectorClosed();
        _projector = p;
        _followedKey = SelectionKey();
        _ownShown = false; _ownAside = false; _ownAt = -1;
#if MOBILE
        p.Show(this);
        StatusText.Text = L("Die Beamer-Ansicht füllt den Bildschirm. Mit HDMI oder Bildschirmübertragung erscheint sie auf dem Beamer. Wischen oder Pfeile: weiter und zurück.");
#else
        p.OpenBeside(this);
        StatusText.Text = Screens.All.Count > 1
            ? L("Die Präsentation ist auf dem zweiten Bildschirm. Wähle hier Verse, um sie zu zeigen. Bild auf/ab: weiter und zurück.")
            : L("Die Präsentation ist ein eigenes Fenster: zum Beamer ziehen, F11 macht es bildschirmfüllend. Wähle hier Verse, um sie zu zeigen.");
        BuildPresenter(p);
#endif
        return p;
    }

    void ProjectorClosed()
    {
        _projector = null; _shownVerses = _stripVerses = null; _showRun++;
        _followTimer?.Stop();
        TakePresenterOut();
        _presenter = null;
        UpdateProjectorChip();
        SaveSettings();   // the notes of the own slides
    }

    void CloseProjector() => _projector?.Close();

    string CurrentTranslationId => (TranslationBox.SelectedItem as TranslationInfo)?.Id ?? "";

    // ---- the speaker's view -------------------------------------------------------------------------------------------------

    void BuildPresenter(ProjectorWindow p)
    {
        if (IsPhone) return;
        var view = _presenter = new PresenterView(ScriptureFont, p.Board, _settings.SpeakerNoteSize, _settings.ShowFollows);
        view.Step = p.GoOn;
        view.Hide = p.Hide;
        view.End = CloseProjector;
        view.Fold = () => ShowPresenter(false);
        view.Enlarge = () => { view.Arrange(!view.Large); PlacePresenter(); };
        view.ShowChosen = () => _ = ProjectChosenVersesAsync();
        view.AddShown = AddShownToOwnSlides;
        view.FromStart = () => _ = ShowOwnSlideAsync(0);
        view.Follow = on => { _settings.ShowFollows = on; SaveSettings(); if (on) _ = FollowSelectionAsync(true); };
        view.ShowOwn = on => { _ownShown = on; if (on && _ownAt < 0) _ownAside = true; _ = RefreshPresenterAsync(); };
        view.NoteSize = size => { _settings.SpeakerNoteSize = size; SaveSettings(); };
        view.More = ShowPresenterMore;
        view.OwnPick = i => _ = ShowOwnSlideAsync(i);
        view.OwnMove = (i, by) =>
        {
            var list = _settings.ShowSlides;
            if (i < 0 || i + by < 0 || i >= list.Count || i + by >= list.Count) return;
            (list[i], list[i + by]) = (list[i + by], list[i]);
            if (_ownAt == i) _ownAt = i + by; else if (_ownAt == i + by) _ownAt = i;
            SaveSettings(); _ = RefreshPresenterAsync();
        };
        view.OwnRemove = i =>
        {
            var list = _settings.ShowSlides;
            if (i < 0 || i >= list.Count) return;
            var gone = list[i]; var aside = _ownAside;
            list.RemoveAt(i);
            if (_ownAt == i) { _ownAt--; _ownAside = true; } else if (_ownAt > i) _ownAt--;
            SaveSettings(); _ = RefreshPresenterAsync();
            ShowUndoToast(L("Folie aus der Liste genommen."), () =>
            {
                if (_ownAt >= i) _ownAt++; else if (_ownAt == i - 1 && !aside && _ownAside) { _ownAt = i; _ownAside = false; }
                list.Insert(Math.Min(i, list.Count), gone); SaveSettings(); return RefreshPresenterAsync();
            });
        };
        view.NoteLeft = SaveSettings;
        view.TimerText = () => TimerChip.IsVisible ? TimerChipText.Text ?? "" : "";
        view.SetLook(p);
        PlacePresenter();
    }

    void ShowPresenter(bool on) { _settings.SpeakerView = on; SaveSettings(); PlacePresenter(); }

    void TakePresenterOut()
    {
        if (_presenterFrame is not { } frame) return;
        _presenterFrame = null;
        frame.Child = null;
        (frame.Parent as Panel)?.Children.Remove(frame);
        UpdateReadQuick(); QueueGlassFloat();
    }

    /// <summary>The width the speaker's view takes away from the text.</summary>
    double PresenterWidth => _presenterFrame is { } f && _presenter is { Large: false } ? f.Width : 0;

    /// <summary>As a column at the right edge of the window, or over all of it below the top bar; or nowhere when it is folded away.</summary>
    void PlacePresenter()
    {
        TakePresenterOut();
        if (_presenter is not { } view || !_settings.SpeakerView || TopBar.Parent is not DockPanel dock) return;
        var frame = new Border { Child = view };
        frame.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        if (view.Large)
        {
            if (!EnsureNoticeHost()) return;
            frame.ZIndex = 400; frame.Margin = new Thickness(0, TopBar.IsVisible ? TopBar.Bounds.Height : 0, 0, 0);
            _noticeHost!.Children.Add(frame);
            _presenterFrame = frame;
            view.Focus();
        }
        else
        {
            frame.BorderThickness = new(1, 0, 0, 0); frame.Width = PresenterView.ColumnWidth;
            DockPanel.SetDock(frame, Dock.Right);
            dock.Children.Insert(dock.Children.IndexOf(TopBar) + 1, frame);
            _presenterFrame = frame;
        }
        UpdateReadQuick(); QueueGlassFloat();
        _ = RefreshPresenterAsync();
    }

    /// <summary>What lies behind the words, how large they are, and on which screen.</summary>
    void ShowPresenterMore(Control at)
    {
        if (_projector is not { } p) return;
        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        var panel = new StackPanel { Spacing = 8, Width = 270 };
        Button B(string text, Action act)
        {
            var b = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
            b.Click += (_, _) => act();
            return b;
        }
        var grounds = new UniformGrid { Columns = 3 };
        void Ground(SlideView.Ground g, string name)
        {
            var b = B(name, () => { p.Look = g; foreach (var x in grounds.Children.OfType<Button>()) x.Classes.Set("active", x.Tag is SlideView.Ground y && y == g); });
            b.Classes.Add("seg"); b.Tag = g; b.Padding = new(4, 6); b.Classes.Set("active", p.Look == g);
            grounds.Children.Add(b);
        }
        Ground(SlideView.Ground.Scene, L("Landschaft")); Ground(SlideView.Ground.Night, L("Nacht")); Ground(SlideView.Ground.Paper, L("Papier"));
        panel.Children.Add(grounds);
        panel.Children.Add(new UniformGrid { Columns = 2, ColumnSpacing = 8, Children = { B(L("Schrift kleiner"), () => p.Resize(-1)), B(L("Schrift größer"), () => p.Resize(1)) } });
        panel.Children.Add(B(L("Vollbild an/aus"), p.ToggleFullScreen));
#if !MOBILE
        if (Screens.All.Count > 1) panel.Children.Add(B(L("Auf den anderen Bildschirm"), () => p.NextScreen()));
        else panel.Children.Add(B(L("Fenster der Präsentation nach vorn"), () => { p.Activate(); flyout.Hide(); }));
#endif
        flyout.Content = panel;
        flyout.ShowAt(at);
    }

    // ---- showing something --------------------------------------------------------------------------------------------------

    /// <summary>Verses (first to end) of the translation that is read now, large on the projector.</summary>
    Task ProjectVersesAsync(VerseRef first, int end = 0, string? translation = null, IReadOnlyList<(int From, int To)>? more = null)
    {
        var verses = Enumerable.Range(first.Verse, Math.Max(end, first.Verse) - first.Verse + 1).Concat((more ?? []).SelectMany(m => Enumerable.Range(m.From, Math.Max(1, m.To - m.From + 1)))).Distinct().Order().ToList();
        LeaveOwnSlides();
        return ProjectAsync(new(first.Book, first.Chapter, verses, translation ?? CurrentTranslationId));
    }

    /// <summary>Something that is not the own slide in turn: the list keeps its place, and "on" goes back to it.</summary>
    void LeaveOwnSlides() { if (_ownAt >= 0) _ownAside = true; }

    /// <summary>The slide with these verses as it is in the Bible now; null when the chapter has none of them.</summary>
    async Task<(Slide Slide, ShownVerses Verses)?> SlideOfAsync(ShownVerses s, IReadOnlyList<(int, int, int)>? lit = null)
    {
        if (s.Translation.Length == 0 || s.Verses.Count == 0) return null;
        var chapter = await _provider.GetChapterAsync(s.Translation, s.Book, s.Chapter);
        var wanted = s.Verses.ToHashSet();
        var verses = chapter.Verses.Where(v => wanted.Contains(v.Number)).ToList();
        if (verses.Count == 0) return null;
        s = s with { Verses = [.. verses.Select(v => v.Number)] };
        var scene = _books.FirstOrDefault(b => b.Id == s.Book) is { } book ? SceneOf(_books, book, s.Chapter, card: true) with { Low = true } : null;
        return (new Slide(s.Key, TitleOf(s), [.. verses.Select(v => (v.Number, v.Text))], true, scene) { Lit = lit ?? [] }, s);
    }

    string TitleOf(ShownVerses s)
    {
        var runs = MarkLogic.Runs(s.Verses);
        var short_ = TranslationBox.Items.OfType<TranslationInfo>().FirstOrDefault(t => t.Id == s.Translation)?.ShortName is { Length: > 0 } n ? n : s.Translation.ToUpperInvariant();
        return RangeLabel(Label, new VerseRef(s.Book, s.Chapter, runs[0].From), runs[0].To, [.. runs.Skip(1)]) + "  ·  " + short_;
    }

    /// <summary>The verses (first to end) as the phones show them: a title with reference and translation, and the text.</summary>
    async Task<(string Title, string Text)?> VersesToShowAsync(VerseRef first, int end, string translation) =>
        await SlideOfAsync(new(first.Book, first.Chapter, [.. Enumerable.Range(first.Verse, Math.Max(end, first.Verse) - first.Verse + 1)], translation)) is { } made ? (made.Slide.Title, made.Slide.Text) : null;

    static string Superscript(int n) => string.Concat(n.ToString().Select(c => "⁰¹²³⁴⁵⁶⁷⁸⁹"[c - '0']));

    /// <summary>Shows verses. <paramref name="stepped"/>: they came with a step, so as many verses follow as before; <paramref name="quiet"/>: from a choice in the text, a black screen stays black.</summary>
    async Task<bool> ProjectAsync(ShownVerses s, int dir = 0, bool stepped = false, bool quiet = false, IReadOnlyList<(int, int, int)>? lit = null)
    {
        var run = ++_showRun;
        try
        {
            if (await SlideOfAsync(s, lit) is not { } made)
            {
                if (run == _showRun && !quiet) StatusText.Text = L("Diesen Vers gibt es in der gewählten Übersetzung nicht.");
                return false;
            }
            if (run != _showRun) return false;
            var p = Projector();
            _shownVerses = _stripVerses = made.Verses;
            if (!stepped) _stepSpan = made.Verses.Verses.Count;
            p.Show(made.Slide, dir, quiet);
            _presenter?.SetNow(made.Slide, dir);
            LiveMirror(made.Slide.Title, made.Slide.Text, [.. MarkLogic.Runs(made.Verses.Verses).Select(r => new StudyPassage(s.Book, s.Chapter, r.From, r.To))]);
            UpdateProjectorChip();
            await RefreshPresenterAsync();
            return true;
        }
        catch (Exception ex) { StatusText.Text = L("Der Vers lässt sich nicht zeigen: {0}", NetError.Describe(ex)); return false; }
    }

    /// <summary>A piece of text (from the materials) on the projector.</summary>
    void ProjectText(string title, string text) { LeaveOwnSlides(); ShowTextSlide(title, text, 0); }

    void ShowTextSlide(string title, string text, int dir)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        ShowOther(new Slide("text " + title + "\n" + text, title, [(0, text)], false), dir);
        LiveMirror(title, text, []);
    }

    void ProjectQr(string url, string caption) => ShowOther(new Slide("qr", "", [], false) { Qr = (url, caption) }, 0);

    void ShowOther(Slide slide, int dir)
    {
        _showRun++;
        _shownVerses = null;
        Projector().Show(slide, dir);
        _presenter?.SetNow(slide, dir);
        UpdateProjectorChip();
        _ = RefreshPresenterAsync();
    }

    /// <summary>The chosen verses (or the verse clicked last) on the projector.</summary>
    async Task ProjectChosenVersesAsync()
    {
        if (_curBook.Length == 0) return;
        var chosen = Chosen() ?? (new ShownVerses(_curBook, _curChapter, [1], CurrentTranslationId), []);
        LeaveOwnSlides();
        await ProjectAsync(chosen.Verses, lit: chosen.Lit);
        _followedKey = SelectionKey();
    }

    // ---- the choice in the text -----------------------------------------------------------------------------------------------

    /// <summary>What is chosen in the text: single words (then their verses, and the words shine), several verses or one.</summary>
    (ShownVerses Verses, IReadOnlyList<(int, int, int)> Lit)? Chosen()
    {
        if (_curBook.Length == 0) return null;
        if (_sel is { Parts.Count: > 0 } sel) return (new(_curBook, _curChapter, [.. sel.Parts.Select(p => p.Verse).Distinct().Order()], sel.TranslationId), [.. sel.Parts.Select(p => (p.Verse, p.Start, p.End))]);
        return ChosenVerses() is { Count: > 0 } verses ? (new(_curBook, _curChapter, verses, CurrentTranslationId), []) : null;
    }

    /// <summary>The state of the choice; a verse that is clicked once more counts as chosen anew.</summary>
    string SelectionKey() => Chosen() is { } c ? $"{c.Verses.Key} {c.Verses.Translation} {_selectCount} {string.Join(" ", c.Lit)}" : $"- {_curBook} {_curChapter} {CurrentTranslationId}";

    /// <summary>Called whenever the choice in the text may have changed; while the mouse is still pulling, a moment is waited for.</summary>
    void SelectionMayHaveChanged()
    {
        if (_projector is null) return;
        if (_followTimer is null) { _followTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) }; _followTimer.Tick += (_, _) => { _followTimer.Stop(); _ = FollowSelectionAsync(false); }; }
        _followTimer.Stop(); _followTimer.Start();
    }

    async Task FollowSelectionAsync(bool force)
    {
        if (_projector is null || _readerBusy) return;
        var key = SelectionKey();
        if (key == _followedKey && !force) return;
        _followedKey = key;
        if (!_settings.ShowFollows) return;
        if (Chosen() is { } chosen)
        {
            var words = chosen.Lit.Count > 0 || _projector.Shown?.Lit.Count > 0;
            if (!words && chosen.Verses.Same(_shownVerses)) return;
            LeaveOwnSlides();
            await ProjectAsync(chosen.Verses, quiet: true, lit: chosen.Lit);
        }
        // the same passage was opened in another translation: the listeners get that one too
        else if (_shownVerses is { } s && s.Book == _curBook && s.Chapter == _curChapter && s.Translation != CurrentTranslationId && !_loading)
            await ProjectAsync(s with { Translation = CurrentTranslationId }, stepped: true, quiet: true);
    }

    /// <summary>After a step the text of the program goes along: the verses shown are the chosen ones there. The note being written stays open.</summary>
    async Task BringReaderAlongAsync(ShownVerses? before)
    {
        if (!_settings.ShowFollows || _shownVerses is not { } now) return;
        _readerBusy = true;
        try
        {
            if (_curBook != now.Book || _curChapter != now.Chapter)
            {
                // only when the reader showed what the listeners saw; whoever looks something up elsewhere stays there
                if (before is null || before.Book != _curBook || before.Chapter != _curChapter || !ReaderHost.IsVisible || Home.IsVisible || _activeWork is not null) return;
                await GoToAsync(now.Book, now.Chapter, now.Verses[0]);
                if (_curBook != now.Book || _curChapter != now.Chapter || _shownVerses != now) return;
            }
            ClearTextSelection(true);
            _selVerses.Clear(); foreach (var n in now.Verses) _selVerses.Add(n);
            _selected = _anchorVerse = now.Verses[0];
            Paint();
            KeepVerseVisible(now.Verses[^1]); KeepVerseVisible(now.Verses[0]);
        }
        finally { _readerBusy = false; _followedKey = SelectionKey(); }
    }

    // ---- on and back ----------------------------------------------------------------------------------------------------------

    /// <summary>What a step leads to: an own slide, or as many verses as are shown now (Joh 3,16 → 3,17; 16–18 → 19–21), at the end of a chapter the next one of the book.</summary>
    async Task<(int Own, ShownVerses? Verses)?> NeighbourAsync(int dir)
    {
        if (_ownShown) return ShowSteps.InList(_ownAt, _settings.ShowSlides.Count, dir, _ownAside) is int i ? (i, null) : null;
        if ((_shownVerses ?? _stripVerses) is not { } s) return null;
        async Task<int> LastVerse(int chapter) => (await _provider.GetChapterAsync(s.Translation, s.Book, chapter)).Verses.Max(v => v.Number);
        // (after a text in between "on" goes back to the verses that were shown before it)
        if (_shownVerses is null) return (-1, s);
        var at = s.Chapter;
        var next = ShowSteps.Next(s.Verses, dir, _stepSpan, await LastVerse(at));
        if (next is null)
        {
            if (_books.FirstOrDefault(b => b.Id == s.Book) is not { } book || at + dir < 1 || at + dir > book.NumberOfChapters) return null;
            at += dir;
            next = ShowSteps.Enter(dir, _stepSpan, await LastVerse(at));
        }
        return (-1, s with { Chapter = at, Verses = [.. Enumerable.Range(next.Value.From, next.Value.To - next.Value.From + 1)] });
    }

    async Task StepProjectorAsync(int dir)
    {
        var before = _shownVerses; var run = _showRun;
        try
        {
            if (await NeighbourAsync(dir) is not { } next || run != _showRun) return;   // (another step was faster)
            if (next.Own >= 0) { await ShowOwnSlideAsync(next.Own, dir); return; }
            if (await ProjectAsync(next.Verses!, dir, stepped: true)) await BringReaderAlongAsync(before);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or TaskCanceledException) { StatusText.Text = L("Der Vers lässt sich nicht zeigen: {0}", NetError.Describe(ex)); }
    }

    /// <summary>A verse of the chapter that is shown; <paramref name="add"/>: together with the ones shown, or away from them.</summary>
    async Task PickVerseAsync(int verse, bool add, int chapter = 0)
    {
        if (_stripVerses is not { } s) return;
        if (chapter > 0 && chapter != s.Chapter) { s = s with { Chapter = chapter }; add = false; }
        var before = _shownVerses;
        List<int> verses = add && _shownVerses is not null ? [.. s.Verses] : [];
        if (!verses.Remove(verse)) verses.Add(verse);
        if (verses.Count == 0) return;
        verses.Sort();
        LeaveOwnSlides();
        if (await ProjectAsync(s with { Verses = verses })) await BringReaderAlongAsync(before);
    }

    async Task<(string Title, IReadOnlyList<ShowCard> Cards)> OverviewAsync(int away)
    {
        if (_stripVerses is not { } s) return ("", []);
        var chapter = Math.Clamp(s.Chapter + away, 1, _books.FirstOrDefault(b => b.Id == s.Book)?.NumberOfChapters ?? s.Chapter);
        try
        {
            var text = await _provider.GetChapterAsync(s.Translation, s.Book, chapter);
            var on = _shownVerses is not null && chapter == s.Chapter ? s.Verses.ToHashSet() : [];
            return ($"{BookName(s.Book)} {chapter}", [.. text.Verses.Select(v => new ShowCard(v.Number.ToString(), v.Text, on.Contains(v.Number), add => _ = PickVerseAsync(v.Number, add, chapter)))]);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or TaskCanceledException) { StatusText.Text = NetError.Describe(ex); return ("", []); }
    }

    // ---- the own slides ---------------------------------------------------------------------------------------------------------

    async Task ShowOwnSlideAsync(int i, int dir = 0)
    {
        if (i < 0 || i >= _settings.ShowSlides.Count) return;
        var slide = _settings.ShowSlides[i]; var before = _shownVerses;
        Projector();
        _ownShown = true; _ownAt = i; _ownAside = false;
        if (!slide.IsVerses) { ShowTextSlide(slide.Title, slide.Text, dir); return; }
        if (await ProjectAsync(VersesOf(slide), dir)) await BringReaderAlongAsync(before);
    }

    /// <summary>The verses of an own slide; a translation that is not there any more gives way to the one being read.</summary>
    ShownVerses VersesOf(ShowSlide s) =>
        new(s.Book, s.Chapter, [.. s.Verses], TranslationBox.Items.OfType<TranslationInfo>().Any(t => t.Id == s.Translation) ? s.Translation : CurrentTranslationId);

    void AddOwnSlide(ShowSlide slide)
    {
        // behind the one shown last, so that something put in while speaking comes next; without a running list at its end
        var at = _projector is not null && _ownShown && _ownAt >= 0 ? _ownAt + 1 : _settings.ShowSlides.Count;
        _settings.ShowSlides.Insert(at, slide); SaveSettings();
        if (_projector is not null) _ = RefreshPresenterAsync();
        ShowUndoToast(L("{0} liegt jetzt bei deinen Folien ({1}).", slide.Title.Length > 0 ? slide.Title.Split("  ·  ")[0] : L("Text"), _settings.ShowSlides.Count),
            () => { if (_settings.ShowSlides.IndexOf(slide) is >= 0 and var i) { _settings.ShowSlides.RemoveAt(i); if (_ownAt >= i) _ownAt--; SaveSettings(); } return RefreshPresenterAsync(); });
    }

    void AddShownToOwnSlides()
    {
        if (_projector?.Shown is not { Qr: null } slide) return;
        AddOwnSlide(_shownVerses is { } s
            ? new ShowSlide { Book = s.Book, Chapter = s.Chapter, Verses = [.. s.Verses], Translation = s.Translation, Title = slide.Title, Text = Shorten(slide.Text, 160) }
            : new ShowSlide { Title = slide.Title, Text = slide.Text });
    }

    void AddVersesToOwnSlides(IReadOnlyList<int> verses)
    {
        var s = new ShownVerses(_curBook, _curChapter, [.. verses.Order()], CurrentTranslationId);
        AddOwnSlide(new ShowSlide { Book = s.Book, Chapter = s.Chapter, Verses = [.. s.Verses], Translation = s.Translation, Title = TitleOf(s), Text = Shorten(PassageQuote(verses), 160) });
    }

    // ---- keeping the speaker's view up to date --------------------------------------------------------------------------------------

    int _presenterRun;

    async Task RefreshPresenterAsync()
    {
        if (_presenter is not { } view || _presenterFrame is null) return;
        var run = ++_presenterRun;
        var own = _ownShown && !_ownAside && _ownAt >= 0 && _ownAt < _settings.ShowSlides.Count ? _settings.ShowSlides[_ownAt] : null;
        view.SetNotes(NotesOfShown(), own);
        var (title, cards) = await OverviewAsync(0);
        if (run != _presenterRun) return;
        view.SetCards(title, cards, _settings.ShowSlides, _ownAside ? -1 : _ownAt, _ownShown);
        Slide? next = null;
        try
        {
            if (await NeighbourAsync(1) is { } n)
            {
                if (n.Own >= 0 && _settings.ShowSlides[n.Own] is { IsVerses: false } text) next = new Slide("", text.Title, [(0, text.Text)], false);
                else if (n.Own >= 0 && _settings.ShowSlides[n.Own] is var o) next = (await SlideOfAsync(VersesOf(o)))?.Slide;
                else next = (await SlideOfAsync(n.Verses!))?.Slide;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or TaskCanceledException) { /* only the preview: the step itself says what is wrong */ }
        if (run == _presenterRun) view.SetNext(next, _ownShown);
    }

    /// <summary>The notes on the verses that are shown, and the one on their chapter.</summary>
    string NotesOfShown()
    {
        if (_shownVerses is not { } s) return "";
        var lines = new List<string>();
        foreach (var n in s.Verses.Append(0))
            if (_vault.GetNote(new VerseRef(s.Book, s.Chapter, n)) is { Text: { Length: > 0 } text } && NotePictures.Split(text).Text.Trim() is { Length: > 0 } words) lines.Add((n == 0 ? L("Zum Kapitel") + ": " : s.Verses.Count > 1 ? L("Vers {0}", n) + ": " : "") + words);
        return string.Join("\n\n", lines);
    }

    void UpdateProjectorChip()
    {
        ProjectorChip.IsVisible = _projector is not null;
        if (_projector is not { } p) return;
        var what = p.ShownTitle.Split("  ·  ")[0];
        ProjectorChipText.Text = (p.Covered != ProjectorWindow.Cover.None ? "■ " : "▣ ") + L("Präsentation") + (what.Length > 0 ? ": " + (what.Length > 40 ? what[..40] + "…" : what) : "");
    }

    void InitProjector()
    {
        ProjectorChip.Click += (_, _) => { if (_presenter is not null) ShowPresenter(_presenterFrame is null); };
        Closed += (_, _) => CloseProjector();
    }

    /// <summary>
    /// The keys while a presentation runs and one works in the program: Page up/down (what a presenter in the hand sends), "." and B for black,
    /// W for white. In the speaker's view all keys of the presentation work. A text field keeps its keys.
    /// </summary>
    bool HandlePresentKeys(KeyEventArgs e)
    {
        if (_projector is not { } p || e.Handled || _capturing is not null) return false;
        var focused = FocusedControl();
        if (focused is TextBox) return false;
        var inView = _presenter is { } view && focused is Visual v && (v == view || view.IsVisualAncestorOf(v));
        if (e.Key == Key.Escape && inView)
        {
            if (p.Board.Mode != ShowBoard.Tool.Arrow) p.Board.Mode = ShowBoard.Tool.Arrow;
            else if (_presenter!.Large) { _presenter.Arrange(false); PlacePresenter(); }
            else return false;
            e.Handled = true;
            return true;
        }
        if (inView && e.Key is not (Key.F11 or Key.F or Key.G) && p.HandleKey(e)) { e.Handled = true; return true; }
        if (e.KeyModifiers != KeyModifiers.None) return false;
        switch (e.Key)
        {
            case Key.PageDown: p.GoOn(1); break;
            case Key.PageUp: p.GoOn(-1); break;
            case Key.B or Key.OemPeriod: p.Hide(ProjectorWindow.Cover.Black); break;
            case Key.W: p.Hide(ProjectorWindow.Cover.White); break;
            default: return false;
        }
        e.Handled = true;
        return true;
    }
}
