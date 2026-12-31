using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using BibleStudy.Core;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>List entry: first line of Display is the title, the rest (if any) the body.</summary>
/// <param name="Head">A heading above this entry: here another kind of entries begins.</param>
public sealed record Entry(VerseRef Ref, string Display, long? Id = null, string? Color = null, string? Head = null)
{
    public bool HasHead => Head is not null;
    public bool HasColor => Color is not null;
    public IBrush? ColorBrush => Color is not null && Avalonia.Media.Color.TryParse(Color, out var c) ? new SolidColorBrush(c) : null;
    public string Title => Display.Split('\n', 2)[0];
    public string Body => Display.Contains('\n') ? Display[(Display.IndexOf('\n') + 1)..] : "";
    public bool HasBody => Body.Length > 0;
}

/// <summary>An additional translation shown next to the main one.</summary>
public sealed class ExtraColumn
{
    public TranslationInfo? Translation { get; set; }

    /// <summary>A passage of its own (for example Genesis next to Daniel); null = the column shows the same passage as the main text.</summary>
    public (string Book, int Chapter)? Own { get; set; }
}

public partial class MainWindow : AppWindow
{
    const int MaxExtras = 3;
    const int ConcordanceLimit = 3000;
    readonly HelloAoProvider _hello;
    readonly LocalBibleStore _local;
    readonly HttpClient _http;
    bool _building;
    readonly StrongsDictionary _strongs;
    readonly StepLexicon _step;
    readonly SyntaxProvider _syntax;
    readonly MeaningTranslator _meanings;
    int _fontSize = 22;
    bool _singleColumn = true;
    readonly string _root;
    readonly string _settingsPath;
    readonly AppSettings _settings;
    HashSet<(string Book, int Chapter)> _read = [];
    readonly List<Place> _history = [];
    string? _pendingTranslation;
    bool _firstBooks = true;
    bool _startupHome;
    readonly List<ExtraColumn> _extras = [];
    IReadOnlyList<string> _langs = [];

    IBrush? Res(string key) => this.TryFindResource(key, ActualThemeVariant, out var v) ? v as IBrush : null;

    readonly IBibleProvider _provider;
    readonly UserStore _store;
    IReadOnlyList<TranslationInfo> _all = [];
    IReadOnlyList<BookInfo> _books = [];
    readonly Dictionary<int, Border> _verseBoxes = [];
    Chapter? _curChapterData;
    List<CrossRef> _xrefs = [];
    string _curBook = "";
    int _curChapter;
    int? _selected;
    bool _loading;

    public MainWindow()
    {
        SplashWindow.Report(0.2, L("Baue die Oberfläche …"));
        InitializeComponent();
        LocXaml.Apply(this);
        _root = BibleStudy.Core.AppPaths.Root;
        var http = _http = PatientHttp.Create();
        _hello = new HelloAoProvider(http, Path.Combine(_root, "cache"));
        _local = new LocalBibleStore(Path.Combine(_root, "local.db"));
        _ownCommentaries = new LocalCommentaryStore(Path.Combine(_root, "commentaries.db"));
        CreatePlugins();
        _overlay = new StrongsOverlay(Path.Combine(_root, "strongs-overlay"));
        _own = new OwnTranslationStore(Path.Combine(_root, "own-translation.db"));
        _edits = new VerseEditStore(Path.Combine(_root, "verse-edits.db"));
        _provider = new CompositeProvider(_hello, _local, _pluginProvider) { Own = _own, Edits = _edits, Overlay = _overlay, JesusFromReference = () => _settings is { JesusRed: true, JesusFromKjv: true } };
        Closed += (_, _) => { try { EndQueueRun(); DeleteGuestVaults(_root); RemoveGuestBibles(); } catch (Exception ex) { ErrorLog.Write(ex); } };
        Closed += (_, _) => { try { _overlay.CommitAll(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ErrorLog.Write(ex); } };
        Closed += (_, _) => { _live?.Dispose(); _live = null; };
        _strongs = new StrongsDictionary(http, Path.Combine(_root, "cache"));
        _step = new StepLexicon(http, Path.Combine(_root, "cache"));
        _syntax = new SyntaxProvider(http, Path.Combine(_root, "cache"));
        _meanings = new MeaningTranslator(Path.Combine(_root, "cache"));
        _store = new UserStore(Path.Combine(_root, "user.db"));
        _settingsPath = Path.Combine(_root, "settings.json");
        _settings = AppSettings.Load(_settingsPath);
        TakeResume();
        CommentariesOn = _settings.ShowCommentaries; CompactLook = false; _settings.CompactLook = false;   // the old look is gone: everyone gets the new one
        NavGroups = MakeNavGroups();   // again, now with the commentaries if they are on (the field was made before the settings were read)
        DeleteGuestVaults(_root);   // a guest import left over from a crash
        RemoveGuestBibles();
        _readStore = new ReadStore(Path.Combine(_root, "read.db"));
        if (_readStore.IsNew)   // first start with the shared list: what was read in any vault so far counts for all of them
        {
            var vaultsDir = Path.Combine(_root, "vaults");
            if (Directory.Exists(vaultsDir))
                foreach (var dir in Directory.GetDirectories(vaultsDir).Where(d => !IsGuestDir(d)))
                    try { _readStore.MergeFrom(Path.Combine(dir, "vault.db")); } catch (Exception ex) { ErrorLog.Write(ex); }
        }
        _vault = OpenVault(_settings.Vault);
        _read = _vault.GetReadChapters();
        _fontSize = _settings.FontSize;
        _startupHome = _resume is { } resume ? resume.Home : _settings.StartOnHome;
        FontSlider.Value = _fontSize;
        FontLabel.Text = L("Schriftgröße: {0}", _fontSize);
        StartHomeCheck.IsChecked = _settings.StartOnHome;
        AutoReadCheck.IsChecked = _settings.AutoMarkRead;
        ThemeBox.SelectedIndex = _settings.Theme switch { "Light" => 1, "Dark" => 2, _ => 0 };
        ApplyTheme(ThemeBox.SelectedIndex);

        ThemeBox.SelectionChanged += (_, _) => { ApplyTheme(ThemeBox.SelectedIndex); _settings.Theme = new[] { "Default", "Light", "Dark" }[Math.Max(0, ThemeBox.SelectedIndex)]; SaveSettings(); };
        ThemeBtn.Click += (_, _) => ThemeBox.SelectedIndex = (ThemeBox.SelectedIndex + 1) % 3;
        FontSlider.ValueChanged += async (_, e) =>
        {
            _fontSize = (int)e.NewValue; _settings.FontSize = _fontSize; FontLabel.Text = L("Schriftgröße: {0}", _fontSize);
            await RedrawChapterAsync();
        };
        FontMinusBtn.Click += (_, _) => FontSlider.Value = Math.Max(FontSlider.Minimum, FontSlider.Value - 1);
        FontPlusBtn.Click += (_, _) => FontSlider.Value = Math.Min(FontSlider.Maximum, FontSlider.Value + 1);
        StartHomeCheck.IsCheckedChanged += (_, _) => { _settings.StartOnHome = StartHomeCheck.IsChecked == true; SaveSettings(); };
        AutoReadCheck.IsCheckedChanged += (_, _) => { _settings.AutoMarkRead = AutoReadCheck.IsChecked == true; SaveSettings(); };
        OfflineBtn.Click += async (_, _) => await OfflineAsync();
        DownloadAllBtn.Click += (_, _) => ShowDownloadAll();
        QuickReportBtn.Click += async (_, _) => await ShowChapterReportAsync();
        QuickPericopeBtn.Click += (_, _) => RevealSideTab(PericopeTab);
        QuickSentenceBtn.Click += (_, _) => RevealSideTab(SentenceTab);
        QuickStatsBtn.Click += (_, _) => OpenWork(NavGroups.First(g => g.Name == "Planen"), StatsTab);
        QuickMemoryBtn.Click += (_, _) => OpenWork(NavGroups.First(g => g.Name == "Planen"), MemoryTab);
        // the extra shortcuts only where there is room (the buttons on the right keep their place)
        SizeChanged += (_, _) => UpdateReadQuick();
        SideTabs.SelectionChanged += (_, _) => { if (SideTabs.SelectedIndex == SettingsTab) UpdateOfflineInfo(); };

        HomeBtn.Click += (_, _) => ShowHome();
        BackBtn.Click += async (_, _) => await GoBackAsync();
        ForwardBtn.Click += async (_, _) => await GoForwardAsync();
        InitHistoryMenu();
        AddHandler(PointerPressedEvent, OnMouseSideButtons, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ReadBtn.Click += (_, _) => { var on = ReadBtn.IsChecked == true; SetRead(_curBook, [_curChapter], on); if (on) TickSound(); };
        Home.ChapterChosen += async (book, chapter) => { _openedFrom = Home.HeadCardIn(this); await GoToAsync(book, chapter); };
        Home.ReadChanged += (book, chapters, read) => { SetRead(book, chapters, read, celebrate: chapters.Count == 1 && Home.OpenBook == book); if (read) TickSound(); };   // a tick in the grid of a book, not a whole section at once

        ActualThemeVariantChanged += async (_, _) => await RedrawChapterAsync(); // highlight opacity depends on the theme
        ReaderScroll.AddHandler(PointerPressedEvent, OnReaderBackgroundPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ReaderScroll.SizeChanged += (_, _) => { FitReader(); QueueParallelFit(); };
        InitKeepPlace();
        StudyBtn.IsCheckedChanged += async (_, _) => await OnStudyToggledAsync();

        LanguageBox.SelectionChanged += (_, _) => { if (!_quietPickers) FillTranslations(); };
        TranslationBox.SelectionChanged += async (_, _) => { if (!_quietPickers) await LoadBooksAsync(); };
        BookBox.SelectionChanged += async (_, _) =>
        {
            if (BookBox.SelectedItem is not BookInfo b) return;
            ChapterBox.Maximum = b.NumberOfChapters;
            if (_loading) return;
            _loading = true; ChapterBox.Value = 1; _loading = false;
            ShowReader();
            await ShowChapterAsync();
        };
        ChapterBox.ValueChanged += async (_, _) => { if (!_loading) ShowReader(); await ShowChapterAsync(); };
        PrevBtn.Click += async (_, _) => await StepChapterAsync(-1);
        NextBtn.Click += async (_, _) =>
        {
            if (_settings.AutoMarkRead && _curBook != "") SetRead(_curBook, [_curChapter], true);
            await StepChapterAsync(1);
        };
        BookmarkBtn.Click += (_, _) => ToggleBookmark();
        ParallelBtn.Click += (_, _) => ShowColumnChoice(ParallelBtn);
        NoteSaveBtn.Click += async (_, _) => await SaveNoteAsync(NoteText);
        InitSearch();
        InitKeyboards();
        InitSavedSearches();
        foreach (var list in new[] { SearchList, XrefList, ConcList }) list.SelectionChanged += OnEntryPicked;
        InitVault();
        InitSelection();
        InitBookNames();
        InitAi();
        InitGraph();
        InitPanel();
        InitStudy();
        InitAudio();
        InitSpeak();
        InitPhoneFeel();
        InitStrongSearch();
        InitImport();
        InitKnowledge();
        InitVersions();
        InitQol();
        InitNav();
        InitPickers();
        InitKeys();
        InitHoverLoupe();
        InitWindows();
        InitShell();
        ShowWordStart();
        InitClock();
        InitProjector();
        InitTaskbar();
        InitSplit();
        InitMaterials();
        InitXrefDirection();
        InitLicenses();
        InitTimeline();
        InitFamily();
        InitWonders();
        InitTranslate();
        InitThoughtKeys();
        InitCanvasKeys();   // the tunnel handler added last is asked first: Ctrl+Z on a canvas must not take back a mark in the text
        InitUpdate();
        InitAutoResources();
        InitLogo();
        InitLanguage();
        InitLibrary();
        InitOwnCommentaries();
        InitSounds();
        InitQuietMode();
        ObsidianBtn.Click += async (_, _) => await ExportObsidianAsync();
        MarkdownImportBtn.Click += async (_, _) => await ImportMarkdownFolderAsync();
        EswordImportBtn.Click += async (_, _) => await ImportEswordNotesAsync();
        SideTabs.SelectionChanged += (_, e) =>
        {
            if (e.Source == SideTabs && SideTabs.SelectedIndex == GuideTab) _ = ShowGuideAsync(_selected is int v ? new VerseRef(_curBook, _curChapter, v) : default);
        };
        StartControl();
        var initialised = false;
        SplashWindow.Report(0.5, L("Bereite Werkzeuge vor …"));
        Opened += async (_, _) => { if (initialised) return; initialised = true; await InitAsync(); };
    }

    /// <summary>The name of a book as the open Bible has it; a book it does not contain (a New Testament only) is named all the same, not "COL".</summary>
    string BookName(string id) => _books.FirstOrDefault(b => b.Id == id)?.CommonName ?? BookData.NameOf(id, BookNameLanguage);
    /// <summary>"Johannes 3:16"; a note on the whole chapter (verse 0) is just "Johannes 3".</summary>
    string Label(VerseRef r) => r.IsChapter ? $"{BookName(r.Book)} {r.Chapter}" : $"{BookName(r.Book)} {r.Chapter}:{r.Verse}";

    /// <summary>The Bible the very first start opens: one in the language the program speaks (a public-domain classic of it).</summary>
    static string FirstBible(string? code = null) => (code ?? Loc.Code) switch { "en" => "eng_kjv", "es" => "spa_r09", "fr" => "fra_lsg", "ru" => "rus_syn", _ => "deu_elbbk" };

    async Task InitAsync()
    {
        try
        {
            SplashWindow.Report(0.6, L("Lade Übersetzungen …"));
            StatusText.Text = L("Lade Übersetzungen …");
            _all = Named(await _provider.GetTranslationsAsync());
            _langs = _all.Select(t => t.LanguageName).Where(l => l != "").Distinct().Order().ToList();
            LanguageBox.ItemsSource = _langs;
            var wanted = _all.FirstOrDefault(t => t.Id == (_settings.TranslationId ?? FirstBible())) ?? _all.FirstOrDefault(t => t.Id == FirstBible()) ?? _all.FirstOrDefault(t => t.Id == "eng_kjv");   // the last one can be gone: then one in the language of the program
            _pendingTranslation = wanted?.Id;
            SplashWindow.Report(0.75, L("Lade Bücher …"));
            LanguageBox.SelectedItem = wanted?.LanguageName ?? _langs.FirstOrDefault();
        }
        catch (Exception ex)
        {
            StatusText.Text = L("Fehler: ") + NetError.Describe(ex);
            // the very first start without a connection: nothing to read yet, so say so where it is seen and offer to try again
            if (_all.Count == 0) ShowUndoToast(L("Die Bibelübersetzungen konnten nicht geladen werden (keine Verbindung?)."), InitAsync, L("Erneut versuchen"));
        }
        // after "Restart program" the user is taken back to the settings page
        if (Environment.GetCommandLineArgs().Contains("--open-settings")) OpenWork(NavGroups.First(g => g.Name == "Mehr"), SettingsTab);
        StartLinks();   // a passage that a link (biblestudy://Joh3,16) asked for
    }

    void FillTranslations()
    {
        var list = _all.Where(t => t.LanguageName == (string?)LanguageBox.SelectedItem).OrderBy(t => t.Name).ToList();
        TranslationBox.ItemsSource = list;
        TranslationBox.SelectedItem = list.FirstOrDefault(t => t.Id == _pendingTranslation) ?? list.FirstOrDefault(t => t.Id == "eng_kjv") ?? list.FirstOrDefault();
        _pendingTranslation = null;
    }

    void ApplyTheme(int index)
    {
        var wanted = index switch { 1 => Avalonia.Styling.ThemeVariant.Light, 2 => Avalonia.Styling.ThemeVariant.Dark, _ => Avalonia.Styling.ThemeVariant.Default };
        if (wanted == ActualThemeVariant) Avalonia.Application.Current!.RequestedThemeVariant = wanted;   // nothing to see: no fade
        else FadeLook(() => Avalonia.Application.Current!.RequestedThemeVariant = wanted);
    }

    void SaveSettings()
    {
        KeepAliasesOfOtherInstances();
        StoreReadTabs();
        try { _settings.Save(_settingsPath); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* settings are a convenience; never crash on save */ }
    }

    void ShowHome() => ShowHome(true);

    void ShowHome(bool leaveWork)
    {
        if (leaveWork && _activeWork is not null) ShowWork(null);   // a tab such as the settings is left first, else the start page stays hidden behind it
        // each vault remembers its own place; a new or empty vault has none
        Home.Resume = _vault.GetLastPosition() is { } last && _books.Any(b => b.Id == last.Book) ? (last.Book, last.Chapter, $"{BookName(last.Book)} {last.Chapter}") : null;
        Home.ReadingLine = ReadingLine();
        var recent = new List<(string, string, string, Action)>();
        var leftOut = HomeLeftOut;
        bool Shows(string part) => HomeLayout.Shows(leftOut, part);
        if (Shows(HomeLayout.Due) && PlanTodayCard() is { } planCard) recent.Add((L("Heute dran"), planCard.Label, planCard.Hint, planCard.Go));   // the running reading plan comes first
        PrepareDaily();
        var dueCards = !Shows(HomeLayout.Due) ? 0 : Memory.Ids.Count(i => Memory.IsDue(i, DateTime.Now));
        if (dueCards > 0) recent.Add((L("Auswendig lernen"), L("{0} Verse fällig", dueCards), L("Klicken zum Üben"), () => OpenWork(NavGroups.First(g => g.Name == "Planen"), MemoryTab)));
        foreach (var d in Shows(HomeLayout.Documents) ? _vault.GetDocuments().OrderByDescending(d => d.Updated).Take(4) : [])
        {
            var doc = d;
            recent.Add((L("Dokument"), d.Title, Shorten(string.Join(" ", DocumentLinks.WithLinkTexts(d.Body).Split((char)10).Where(l => !l.TrimStart().StartsWith("#") && !l.StartsWith("**Quelle")).Take(6)).Trim(), 80), () => { SetPanelOpen(true); SideTabs.SelectedIndex = KnowledgeTab; OpenDocument(doc); }));
        }
        foreach (var m in Shows(HomeLayout.Marks) ? _vault.GetMarks().OrderByDescending(m => m.Id).Take(4) : [])
        {
            var mark = m;
            recent.Add((L("Markierung"), Label(m.Ref), m.Note.Length > 0 ? Shorten(m.Note.ReplaceLineEndings(" "), 80) : Shorten(m.Text, 80), () => _ = GoToAsync(mark.Ref.Book, mark.Ref.Chapter, mark.Ref.Verse)));
        }
        Home.Recent = recent;
        Home.Scenes = _settings.BookScenes;
        (Home.Order, Home.Hidden) = (HomeLayout.Order(_settings.HomeOrder), leftOut);
        PrepareHomeHint();
        PrepareWebNote();
        Home.Show(_books, _read, Home.OpenBook);
        Home.IsVisible = true; ReaderHost.IsVisible = false; GraphPane.IsVisible = false; MapPane.IsVisible = false; TimelinePane.IsVisible = false; FamilyPane.IsVisible = false; KnowledgePane.IsVisible = false;
        _ = RefreshWidgetsAsync();   // the widgets on the phone show what this page shows
    }

    void ShowReader() { ClosePanelOnPhone(); if (_activeWork is not null) ShowWork(null); EnsureReaderPane(); UpdateReadBar(); Home.IsVisible = false; GraphPane.IsVisible = false; MapPane.IsVisible = false; TimelinePane.IsVisible = false; FamilyPane.IsVisible = false; KnowledgePane.IsVisible = false; WonderPane.IsVisible = false; ReaderHost.IsVisible = true; OnReaderShown(); }

    async Task GoToAsync(string bookId, int chapter, int? verse = null)
    {
        var book = _books.FirstOrDefault(b => b.Id == bookId);
        if (book is null) { StatusText.Text = L("Buch in dieser Übersetzung nicht vorhanden."); return; }
        _loading = true;
        BookBox.SelectedItem = book;
        ChapterBox.Value = chapter;
        _loading = false;
        ShowReader();
        if (verse == 0)   // verse 0 is the note on the whole chapter
        {
            await ShowChapterAsync();
            if (_curBook == bookId && _curChapter == chapter) EditChapterNote();   // (not when the chapter could not be loaded: it would be the note of another one)
            return;
        }
        await ShowChapterAsync(verse);
    }

    /// <summary>One chapter forward or back; at the end of a book it goes on to the next (or the last chapter of the previous) book and stops at the first and last book.</summary>
    async Task StepChapterAsync(int delta)
    {
        if (BookBox.SelectedItem is not BookInfo book) return;
        var chapter = (int)(ChapterBox.Value ?? 1) + delta;
        var i = _books.ToList().IndexOf(book);
        if (chapter < 1)
        {
            if (i <= 0) return;
            var prev = _books[i - 1];
            _chapterStep = -1;
            await GoToAsync(prev.Id, prev.NumberOfChapters);
        }
        else if (chapter > book.NumberOfChapters)
        {
            if (i < 0 || i >= _books.Count - 1) return;
            _chapterStep = 1;
            await GoToAsync(_books[i + 1].Id, 1);
        }
        else { _chapterStep = Math.Sign(delta); ChapterBox.Value = chapter; }
    }

    async Task GoBackAsync()
    {
        if (WonderPane.IsVisible || Home.IsVisible || GraphPane.IsVisible || FamilyPane.IsVisible || TimelinePane.IsVisible || MapPane.IsVisible || KnowledgePane.IsVisible) { ShowReader(); return; }
        RememberPlace();
        // a place in a book that this translation does not have (a New Testament alone) is passed over
        if (_history.FindLastIndex(Math.Max(0, _history.Count - 2), p => _books.Any(b => b.Id == p.Book)) is not (>= 0 and var at) || _history.Count < 2) return;
        while (_history.Count > at + 1) { _forward.Add(_history[^1]); _history.RemoveAt(_history.Count - 1); }
        var target = _history[^1];
        _history.RemoveAt(_history.Count - 1); // GoToAsync records it again
        await ShowPlaceAsync(target);
    }

    /// <summary>The way back again, after <see cref="GoBackAsync"/>; a new jump somewhere else forgets it (as in a browser).</summary>
    async Task GoForwardAsync()
    {
        if (WonderPane.IsVisible || Home.IsVisible || GraphPane.IsVisible || FamilyPane.IsVisible || TimelinePane.IsVisible || MapPane.IsVisible || KnowledgePane.IsVisible) { ShowReader(); return; }
        if (_forward.FindLastIndex(p => _books.Any(b => b.Id == p.Book)) is not (>= 0 and var at)) return;
        _forward.RemoveRange(at + 1, _forward.Count - at - 1);
        RememberPlace();
        var target = _forward[^1];
        _forward.RemoveAt(_forward.Count - 1);
        await ShowPlaceAsync(target);
    }

    /// <summary>A place in the history: the chapter, and the verse and the scroll position it was left at.</summary>
    sealed class Place(string book, int chapter, int? verse)
    {
        public string Book { get; } = book;
        public int Chapter { get; } = chapter;
        public int? Verse { get; set; } = verse;
        public Avalonia.Vector? Offset { get; set; }
        public Place Copy() => new(Book, Chapter, Verse) { Offset = Offset };
    }

    readonly List<Place> _forward = [];
    bool _byHistory;

    /// <summary>Notes where the reader is right now in the current place of the history: going back returns to that very verse, not just to the chapter.</summary>
    void RememberPlace()
    {
        if (_byHistory || _history.Count == 0 || _history[^1] is not { } p || p.Book != _curBook || p.Chapter != _curChapter) return;
        p.Verse = _selected; p.Offset = ReaderScroll.Offset;
    }

    async Task ShowPlaceAsync(Place target)
    {
        _byHistory = true;
        try { await GoToAsync(target.Book, target.Chapter, target.Verse); } finally { _byHistory = false; }
        if (target.Offset is { } offset) Avalonia.Threading.Dispatcher.UIThread.Post(() => ReaderScroll.Offset = offset, Avalonia.Threading.DispatcherPriority.Background);
        UpdateHistoryButtons();
    }

    void UpdateHistoryButtons()
    {
        ForwardBtn.IsEnabled = _forward.Count > 0;
    }

    /// <summary>The side buttons of the mouse (back / forward), anywhere in the window.</summary>
    void OnMouseSideButtons(object? sender, PointerPressedEventArgs e)
    {
        var p = e.GetCurrentPoint(this).Properties;
        if (p.IsXButton1Pressed) { e.Handled = true; _ = GoBackAsync(); }
        else if (p.IsXButton2Pressed) { e.Handled = true; _ = GoForwardAsync(); }
    }

    void SetRead(string book, IReadOnlyList<int> chapters, bool read, bool celebrate = true, bool byHand = true)
    {
        if (book == "") return;
        var done = IsBookRead(book);
        var changed = byHand && chapters.Any(c => _read.Contains((book, c)) != read);
        _vault.SetRead(book, chapters, read);
        _read = _vault.GetReadChapters();
        if (Home.IsVisible) Home.Show(_books, _read, Home.OpenBook);
        _ = RefreshWidgetsAsync();
        _ = PlanReminderAsync();
        ReadBtn.IsChecked = _read.Contains((_curBook, _curChapter));
        if (changed) { if (read && !done && IsBookRead(book)) Haptics.Success(); else Haptics.Tap(); }
        if (celebrate && read && !done && IsBookRead(book)) ShowBookDone(book);
    }

    void UpdateOfflineInfo()
    {
        if (TranslationBox.SelectedItem is not TranslationInfo t) return;
        var dir = Path.Combine(_root, "cache", "api", t.Id);
        var count = Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories).Count(f => !f.EndsWith(".words.json") && Path.GetFileName(f) != "books.json") : 0;
        var total = _books.Sum(b => b.NumberOfChapters);
        OfflineInfo.Text = L("{0}: {1} von {2} Kapiteln offline verfügbar. Lizenz: {3}.", t.Name, count, total, (t.License.PublicDomain ? L("gemeinfrei") : t.LicenseUrl));
    }

    async Task OfflineAsync()
    {
        if (TranslationBox.SelectedItem is not TranslationInfo t || _building) return;
        _building = true; OfflineBtn.IsEnabled = false;
        try
        {
            var progress = new Progress<(int Done, int Total)>(p => OfflineInfo.Text = L("{0}: {1}/{2} Kapitel geladen …", t.ShortName, p.Done, p.Total));
            await OfflineDownloader.DownloadAsync(_provider, t.Id, progress);
            UpdateOfflineInfo();
        }
        catch (Exception ex) { OfflineInfo.Text = L("Fehler: ") + NetError.Describe(ex); }
        finally { _building = false; OfflineBtn.IsEnabled = true; }
    }

    int _booksGeneration;

    async Task LoadBooksAsync(bool redraw = true)
    {
        if (TranslationBox.SelectedItem is not TranslationInfo t) return;
        var keepVerse = _selected;   // switching the translation must not throw you out of the verse you were reading
        var generation = ++_booksGeneration;   // only the newest load may fill the lists
        try
        {
            _loading = true;
            var prev = (BookBox.SelectedItem as BookInfo)?.Id ?? _settings.BookId;
            var loaded = ApplyBookNames(await _provider.GetBooksAsync(t.Id));
            if (generation != _booksGeneration) return;
            _books = loaded;
            DocumentLinks.UseBookNames(_books.Select(b => (b.Id, b.CommonName)));   // places are written with these names, so they are read with them as well
            GraphPane.NamesChanged();
            BookBox.ItemsSource = _books;
            BookBox.SelectedItem = _books.FirstOrDefault(b => b.Id == prev) ?? _books.FirstOrDefault(b => b.Id == "JHN") ?? _books.FirstOrDefault();
            if (_firstBooks) { ChapterBox.Value = Math.Max(1, _settings.Chapter); _firstBooks = false; }
        }
        catch (Exception ex) { if (generation != _booksGeneration) return; StatusText.Text = L("Fehler: ") + NetError.Describe(ex); }
        finally { if (generation == _booksGeneration) _loading = false; }   // a newer load is still filling the lists
        if (Home.IsVisible) { PrepareDaily(); Home.Show(_books, _read, Home.OpenBook); }
        if (SideTabs.SelectedIndex == SettingsTab) UpdateOfflineInfo();
        RefreshLists();
        foreach (var tab in _contextTabs.Values.ToList()) _ = DrawContextTabAsync(tab);   // they read in this translation and name its books
        if (redraw) await RedrawChapterAsync(keepVerse);
    }

    /// <summary>Draws the chapter on the screen again as it is (the verse chosen stays, the page stays where it is).</summary>
    Task RedrawChapterAsync() => ShowChapterAsync(_selected, true);
    Task RedrawChapterAsync(int? verse) => ShowChapterAsync(verse, true);

    async Task ShowChapterAsync(int? focusVerse = null, bool keepScroll = false)
    {
        if (_loading || TranslationBox.SelectedItem is not TranslationInfo t || BookBox.SelectedItem is not BookInfo b) return;
        // drawn again (a synchronisation, a setting) while a jump to another place is still loading: it stays that jump, with its verse
        if (keepScroll && _jump is { } jump) (focusVerse, keepScroll) = (jump.Verse, false);
        else if (!keepScroll) _jump = (focusVerse, true);
        SplashWindow.Report(0.88, L("Öffne Kapitel …"));
        // fast paging starts several loads; only the newest may draw (a slow older answer must not replace the chapter shown)
        var generation = ++_showGeneration;
        try
        {
            var number = (int)(ChapterBox.Value ?? 1);
            // (a renamed or newly read-in translation: the list holds a new entry for it)
            foreach (var e in _extras) if (e.Translation is { } old && _all.FirstOrDefault(x => x.Id == old.Id) is { } now) e.Translation = now;
            var extraCols = _extras.Where(e => e.Translation is not null).ToList();
            var extraTs = extraCols.Select(e => e.Translation!).ToList();
            var primaryTask = _provider.GetChapterAsync(t.Id, b.Id, number);
            var extraTasks = extraCols.Select(e => TryAsync(() => _provider.GetChapterAsync(e.Translation!.Id, e.Own?.Book ?? b.Id, e.Own?.Chapter ?? number))).ToList();
            var ch = await primaryTask;
            var cols = new List<(TranslationInfo T, Chapter? C)> { (t, ch) };
            cols.AddRange(extraTs.Zip(await Task.WhenAll(extraTasks), (c, x) => (c, x)));
            if (generation != _showGeneration) return;
            await SlideChapterOutAsync();   // (only now: a chapter that loads slowly, or not at all, leaves the old page where it is)
            if (generation != _showGeneration) return;
            _diffCols = cols;

            var sameChapter = keepScroll && _curBook == b.Id && _curChapter == ch.Number;
            var keepPlace = sameChapter ? NotePlaces() : null;
            // a text selection belongs to the chapter it was made in (kept, its offsets would mark the same verse number of the next chapter)
            if (!sameChapter) { RememberPlace(); _chapterShows++; }
            if (_curBook != b.Id || _curChapter != ch.Number) ClearTextSelection(false);
            var keepVerses = sameChapter && focusVerse == _selected && _selVerses.Count > 1 ? (_selVerses.ToList(), _anchorVerse) : default;   // several verses chosen stay chosen
            _curBook = b.Id; _curChapter = ch.Number; _selected = null; _selVerses.Clear(); _anchorVerse = null;
            if (!sameChapter) ReadTabPassageChanged();
            if (ReaderHost.IsVisible && !_switchingVault) { try { _vault.SetLastPosition(_curBook, _curChapter); } catch (Exception) { /* a convenience; never block reading */ } }
            ThreadPane.SelectedVerse = null;
            FollowSentence(true);
            FollowPericope(true);
            FollowEchoes();
            CollabNavigatedByMe();
            CollabSendLocation(focusVerse);
            _curChapterData = ch;
            LoadChapterMarks();
            await LoadMarkSourcesAsync(cols.Select(c => (c.T.Id, c.C)));
            if (generation != _showGeneration) return;
            var noted = _vault.GetNotes().Where(n => n.Ref.Book == _curBook && n.Ref.Chapter == _curChapter).Select(n => n.Ref.Verse).ToHashSet();

            ReaderPanel.Children.Clear(); _verseBoxes.Clear(); _wordCells.Clear(); _cells.Clear(); _headingControls.Clear(); _hoverSpan = null; _mainPlace = null; _pendingPlaces = null;
            if (_animKey != $"{_curBook}{_curChapter}" || _pageAway) { _animKey = $"{_curBook}{_curChapter}"; if (_resume is null || _pageAway) PlaceChapterAside(); else _chapterStep = 0; }
            _singleColumn = cols.Count == 1;
            // a column with a passage of its own cannot run verse by verse next to the others: it gets its own scroller
            _colPassage = [null, .. extraCols.Select(e => e.Own is { } o ? $"{BookName(o.Book)} {o.Chapter}" : null)];
            _colOwn = [null, .. extraCols.Select(e => e.Own)];
            _independent = cols.Count > 1 && (!_settings.ParallelSync || extraCols.Any(e => e.Own is not null));
            (_stacked, var size) = _parallelFit = ParallelFit(cols.Count);
            _colBoxes.Clear(); _colScrolls.Clear(); _jumpCol = 0; _colIds.Clear(); Avalonia.Threading.Dispatcher.UIThread.Post(UpdateOrientationLock, Avalonia.Threading.DispatcherPriority.Background); _colForeign.Clear(); _colData.Clear(); _colMarkCache.Clear(); _mirrorExpect.Clear(); _indepGrid = null;
            ShowParallelHeader(cols);
            FitReader();
            var bigHead = _settings.ChapterHeading && _singleColumn;   // side by side the text comes first: a small head, no landscape
            var kicker = new TextBlock { Text = b.CommonName.ToUpperInvariant(), FontSize = 13, FontWeight = FontWeight.SemiBold, LetterSpacing = MayBeSpaced(b.CommonName) ? 3 : 0, Margin = new(8, 0, 0, 0) };
            kicker.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
            var numeral = new TextBlock { Text = bigHead ? ch.Number.ToString() : $"{b.CommonName} {ch.Number}", FontSize = bigHead ? 84 : 26, FontFamily = UiSerif, FontWeight = FontWeight.SemiBold, Margin = new(8, 0, 0, 14) };
            if (bigHead) { numeral.LineHeight = 84; numeral.Margin = new(6, 0, 0, 12); }   // (the font leaves much air under its figures)
            numeral.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
            if (bigHead) ReaderPanel.Children.Add(kicker);
            if (!_independent) ReaderPanel.Children.Add(numeral);   // columns that scroll on their own have their passage in their heads
            if (!_independent)
            {
                var meta = ChapterMeta(ch);
                if (!_singleColumn) numeral.Margin = meta.Margin = new(13, 0, 0, 10);   // in line with the text of the first column
                ReaderPanel.Children.Add(meta);
            }
            if (OwnTranslationCard(t, ch) is { } ownCard) ReaderPanel.Children.Add(ownCard);
            ShowReaderScene(b, ch.Number);
            if (StudiedHint(_curBook, _curChapter) is { } studied) ReaderPanel.Children.Add(studied);
            var notes = cols.Select(c => c.C?.Footnotes?.OrderBy(f => f.NoteId).DistinctBy(f => f.NoteId).Select((f, i) => (f.NoteId, Letter: NoteLetter(i), f.Text))   // an imported file can use a number twice
                .ToDictionary(x => x.NoteId, x => (x.Letter, x.Text))).ToList();
            await LoadChapterRefsAsync(b.Id, number);
            if (generation != _showGeneration) return;
            LoadChapterPaths();
            _chapterLastVerse = cols[0].C?.Verses.Select(v => v.Number).DefaultIfEmpty(int.MaxValue).Max() ?? int.MaxValue;
            // the notes of the commentaries in the text itself, when that is chosen in the settings (not beside a passage of its own)
            await LoadInlineCommentsAsync(b.Id, number, _chapterLastVerse == int.MaxValue ? 0 : _chapterLastVerse);
            if (generation != _showGeneration) return;
            var verseNumbers = cols.SelectMany(c => c.C?.Verses.Select(v => v.Number) ?? []).Distinct().Order().ToList();
            if (!_independent) foreach (var intro in InlineCommentIntros()) ReaderPanel.Children.Add(intro);
            if (_independent) BuildIndependent(cols, size, noted, notes!, t);
            else foreach (var num in verseNumbers)
            {
                if (OnePane) AddTranslationHeadings(ReaderPanel, cols[0].C, num); else AddColumnHeadings(cols, num);
                AddHeadings(ReaderPanel, num);
                Panel row = _stacked ? new StackPanel { Spacing = 6 } : NewRow(cols.Count);
                for (var i = 0; i < cols.Count; i++)
                {
                    var verse = cols[i].C?.Verses.FirstOrDefault(v => v.Number == num);
                    if (verse is null && _stacked) continue;   // nothing to compare: no empty line
                    var cell = VerseCell(verse, num, cols[i].T, size, i == 0 && noted.Contains(num), notes[i], i);
                    AddCell(row, i, _singleColumn ? cell : _stacked ? StackedCell(cell, cols[i].T, i) : ColumnCell(cell, i));
                }
                var box = MakeVerseBox(XrefChips(num, t.Id) is { } chips ? new StackPanel { Children = { row, chips } } : row, num);
                _verseBoxes[num] = box;
                CacheVerse(box.Child!);   // the text only: the fill and bar of the box (hover, selection, marks) stay outside the picture
                ReaderPanel.Children.Add(box);
                // outside the box: the card is not part of the cached picture of the verse, and its text can be selected and its buttons pressed
                foreach (var comment in InlineCommentsUnder(num, num == verseNumbers[^1])) ReaderPanel.Children.Add(comment);
            }
            if (!_independent && InlineCommentsAtEnd() is { } commentsAtEnd) ReaderPanel.Children.Add(commentsAtEnd);
            Paint();
            ApplyWordMarks();
            UpdatePathMargin();
            ShowThread(_threadOn && cols.Count == 1);
            SlideChapterIn();
            if (focusVerse is int fv && _verseBoxes.ContainsKey(fv)) { SelectVerse(fv, again: sameChapter); if (keepVerses.Item1 is { } chosen) KeepVersesChosen(chosen, keepVerses._anchorVerse); if (keepPlace is not null) keepPlace(); else ScrollToVerse(fv); }
            else if (keepPlace is not null) keepPlace();
            else ReaderScroll.Offset = default;

            _jump = null;
            KeepTextSelected();
            ApplyResume();
            MaybeShowReadGestures();
            ReadBtn.IsChecked = _read.Contains((b.Id, number));
            // a jump inside the chapter to another verse is a step too (a cross reference a few verses on); clicking a verse is not
            var last = _history.Count > 0 ? _history[^1] : null;
            if (_byHistory || last is null || last.Book != b.Id || last.Chapter != number || (!keepScroll && focusVerse is int && last.Verse != focusVerse)) { _history.Add(new Place(b.Id, number, focusVerse)); if (_history.Count > 100) _history.RemoveAt(0); if (!_byHistory) _forward.Clear(); }
            UpdateHistoryButtons();
            _settings.TranslationId = t.Id; _settings.BookId = b.Id; _settings.Chapter = number;
            UpdateTitle(b.CommonName, number, t.ShortName);
            LibraryFollowReader();
            if (_startupHome) { _startupHome = false; ShowHome(); }

            StatusText.Text = string.Join("  |  ", cols.Select(c => OwnTranslationStore.Owns(c.T.Id) || LocalBibleStore.Owns(c.T.Id) ? $"{c.T.Name}: {c.T.LicenseUrl}" :
                L("{0}: {1}, Namensnennung: {2}", c.T.Name, (c.T.License.PublicDomain ? L("gemeinfrei") : L("Lizenz ") + c.T.LicenseUrl), AttributionText(c.T.License.Attribution)))) + (cols.All(c => OwnTranslationStore.Owns(c.T.Id) || LocalBibleStore.Owns(c.T.Id)) ? "" : L(" · Quelle: {0}", _provider.Name));
        }
        catch (Exception ex) when (generation == _showGeneration) { _jump = null; _chapterStep = 0; SlideChapterIn(); ChapterFailed(ex, focusVerse); }
        catch (Exception) { }
        finally { SplashWindow.Done(); }
    }

    int _showGeneration;
    (int? Verse, bool On)? _jump;   // a jump to another place that is still loading, and the verse it goes to

    /// <summary>The page was drawn again: several chosen verses are chosen as before.</summary>
    void KeepVersesChosen(List<int> verses, int? anchor)
    {
        _selVerses.Clear();
        foreach (var n in verses.Where(_verseBoxes.ContainsKey)) _selVerses.Add(n);
        _anchorVerse = anchor;
        Paint();
    }

    /// <summary>
    /// The page was drawn again with new cells: words that were selected are selected there too. In another translation (its words are others) the
    /// selection goes; before, it was no longer seen but still there, and Ctrl+C or a color took it.
    /// </summary>
    void KeepTextSelected()
    {
        if (_sel is not { } sel) return;
        var fits = sel.Parts.All(p => _cells.Any(c => !c.Data.Foreign && c.Data.Number == p.Verse && c.Data.T.Id == sel.TranslationId && c.Data.Col == sel.Col && c.Tb.Tag is CellInfo info && p.End <= info.RawText.Length));
        _sel = null;
        if (fits) PaintSelection(sel); else ClearTextSelection(false);
    }

    /// <summary>The server says "required" or "not-required"; the status line says it in the language of the program.</summary>
    static string AttributionText(string a) => a switch { "required" => L("erforderlich"), "not-required" => L("nicht nötig"), "-" or "" => "–", _ => a };

    /// <summary>
    /// The chapter of a parallel column; a failed first try is tried once more. The very first time a column's translation was fetched it
    /// came back empty, and the column was left out without a word until the chapter was drawn again.
    /// </summary>
    static async Task<Chapter?> TryAsync(Func<Task<Chapter>> load)
    {
        try { return await load(); }
        catch (Exception)
        {
            try { await Task.Delay(1200); return await load(); }
            catch (Exception ex) { ErrorLog.Write(ex); return null; }
        }
    }

    static Grid NewRow(int columns)
    {
        var g = new Grid();
        // one column needs no definition (the same full width), and a star column measures its cell a fraction of a pixel narrower than
        // it arranges it at a scaling such as 2.625 (rounding), which made the text of every verse break into lines twice (ReaderTextBlock)
        if (columns > 1) for (var i = 0; i < columns; i++) g.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        return g;
    }

    static void AddCell(Panel row, int column, Control cell)
    {
        Grid.SetColumn(cell, column);
        row.Children.Add(cell);
    }

    // Crimson Text (SIL OFL) is bundled; system serif fonts cover Greek/Hebrew glyphs it lacks.
    static readonly FontFamily UiSerif = new("avares://BibleStudy.App/Assets/Fonts#Crimson Text, Cambria, Georgia, serif");
    FontFamily ScriptureFont => _settings.ReadableText ? new FontFamily("Verdana, Tahoma, Segoe UI, sans-serif") : FontOf(_settings.ReaderFont);

    /// <summary>Clickable word range inside a verse cell (for the word study).</summary>
    sealed record WordSpan(int Start, int End, string[] Strongs, string Word, string? Note = null, Run? Run = null, IBrush? Base = null, Keyword? Key = null);

    static string NoteLetter(int i) => i < 26 ? ((char)('a' + i)).ToString() : NoteLetter(i / 26 - 1) + NoteLetter(i % 26);

    /// <summary>Maps a stretch of the cell's text (Tb) to its offset in the plain verse text (Raw).</summary>
    sealed record RunMap(int Tb, int Raw, int Len);

    /// <summary>Everything the pointer handlers need to know about one verse cell.</summary>
    sealed record CellInfo(List<WordSpan> Spans, List<RunMap> Runs, int Verse, string TranslationId, string RawText)
    {
        /// <summary>The old words of the KJV in the verse, by their place in the plain text (see MainWindow.OldWords.cs).</summary>
        public IReadOnlyList<OldWordPlace> Old { get; init; } = [];
    }

    /// <summary>What a verse cell is made of, kept so it can be drawn again on its own (new marks, a selection, a note) without building the chapter anew.</summary>
    sealed record CellData(Verse V, int Number, TranslationInfo T, int Size, bool HasNote, IReadOnlyDictionary<int, (string Letter, string Text)>? Notes, int Col, bool Foreign);

    /// <summary>A cell on the page: the text block and what it shows.</summary>
    sealed class CellRef(SelectableTextBlock tb, CellData data) { public SelectableTextBlock Tb { get; } = tb; public CellData Data { get; set; } = data; }

    /// <summary>The part of a verse that a mark covers in a cell; Core = a mark inside a verse that is marked as a whole (the most important part of it); Shared = made in another translation.</summary>
    sealed record CellMark(Mark Mark, int Start, int End, bool Core, bool Shared, bool Estimated = false);

    readonly List<CellRef> _cells = [];

    /// <summary>False for scripts whose letters hang together (Arabic, Syriac, those of India, Tibetan, Mongolian): space between them would tear the words apart.</summary>
    static bool MayBeSpaced(string text) => !text.Any(c => c is >= '\u0600' and <= '\u0DFF' or >= '\u0F00' and <= '\u109F' or >= '\u1780' and <= '\u18AF' or >= '\uFB50' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFC');

    SelectableTextBlock VerseCell(Verse? v, int number, TranslationInfo t, int size, bool hasNote, IReadOnlyDictionary<int, (string Letter, string Text)>? notes, int col = 0, bool foreign = false)
    {
        var tb = new ReaderTextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontSize = size, LineHeight = size * _settings.LineSpacing, Margin = new(0, 0, 12, 0), LetterSpacing = _settings.ReadableText && (v is null || MayBeSpaced(v.Text)) ? size * 0.05 : 0,
            TextAlignment = _settings.Justify ? TextAlignment.Justify : TextAlignment.Start,   // (Start: at the right for Arabic and Hebrew)
            FontFamily = ScriptureFont,
            FlowDirection = t.TextDirection == "rtl" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
        };
        RenderOptions.SetEdgeMode(tb, EdgeMode.Aliased);   // the backgrounds of neighbouring words meet without an anti-aliased seam (a dark line in a mark)
        TextOptions.SetTextRenderingMode(tb, TextRenderingMode.SubpixelAntialias);   // ... but the letters stay smooth (without this, "aliased" makes them pixelated too)
        if (!foreign)
        {
            tb.Cursor = new Cursor(StandardCursorType.Ibeam);
            tb.SelectionBrush = Brushes.Transparent;   // what is selected is shown by our own selection (words only, never the verse number)
        }
        // the verse menu is ours; the built-in one (a lone "Copy Ctrl+C") would sit on top of it
        tb.AddHandler(ContextRequestedEvent, (_, e) => e.Handled = true, RoutingStrategies.Tunnel);
        if (v is null) return tb;
        var data = new CellData(v, number, t, size, hasNote, notes, col, foreign);
        FillCell(tb, data, null);
        _cells.Add(new CellRef(tb, data));
        if (StudyBtn.IsChecked == true && ((CellInfo)tb.Tag!).Spans.Any(x => x.Run is not null))
        {
            _wordCells.Add(tb);
            tb.PointerMoved += (_, e) => OnWordHover(tb, e);
            tb.PointerExited += (_, _) => OnWordHover(tb, null);
        }
        return tb;
    }

    /// <summary>The marks that show in a cell, as the part of the verse each covers (and from other translations, when that is switched on).</summary>
    List<CellMark> CellMarks(CellData d, string rawText)
    {
        var list = new List<CellMark>();
        if (d.Foreign) return ForeignCellMarks(d, rawText);   // a column with a passage of its own: the marks of that passage
        var core = _wholeMarks.ContainsKey(d.Number) || _otherWhole.ContainsKey(d.Number);
        foreach (var m in _chapterMarks.Concat(_otherChapterMarks))
        {
            if (m.WholeVerse || !m.Covers(d.Number)) continue;
            if (m.TranslationId == d.T.Id)
            {
                if (MarkLogic.PartIn(m, d.Number, rawText.Length) is { } p) list.Add(new CellMark(m, p.Start, p.End, core, false));
            }
            else if (_settings.ShareMarksAcrossTranslations && m.TranslationId != Mark.AnyTranslation && SharedPart(m, d, rawText) is { } q)
                list.Add(new CellMark(m, q.Start, q.End, core, true, q.Estimated));
        }
        return [.. list.OrderBy(x => x.Shared ? 0 : 1)];   // the marks made in this very translation lie on top
    }

    /// <summary>The marks of other translations on this verse that cannot be placed in this one: they are not lost, a small sign says so.</summary>
    List<Mark> UnplacedMarks(CellData d, string rawText)
    {
        if (d.Foreign || !_settings.ShareMarksAcrossTranslations) return [];
        return _chapterMarks.Where(m => !m.WholeVerse && m.Covers(d.Number) && m.TranslationId != d.T.Id && m.TranslationId != Mark.AnyTranslation && SharedPart(m, d, rawText) is null).ToList();
    }

    /// <summary>Where a mark made in another translation lies in this verse (null if it cannot be told for sure).</summary>
    (int Start, int End, bool Estimated)? SharedPart(Mark m, CellData d, string rawText)
    {
        if (_chapterMarks.Contains(m) && _markPlaces.TryGetValue((m.Id, d.T.Id, d.Number), out var byHand) && byHand.End <= rawText.Length) return (byHand.Start, byHand.End, false);   // set by hand
        if (!_markSources.TryGetValue(m.TranslationId, out var ch) || ch.Verses.FirstOrDefault(x => x.Number == d.Number) is not { } sourceVerse)
            return MarkLogic.ProjectByStoredText(m, rawText, d.Number) is { } stored ? (stored.Start, stored.End, false) : null;   // its translation is not here: the words the mark stored
        var sourceLen = MarkLogic.RawText(sourceVerse.Segments).Length;
        if (MarkLogic.PartIn(m, d.Number, sourceLen) is not { } part) return null;
        if (part.Start <= 0 && part.End >= sourceLen) return (0, rawText.Length, false);   // the whole verse lies inside the mark
        return MarkLogic.ProjectChecked(sourceVerse.Segments, part.Start, part.End, d.V.Segments);
    }

    /// <summary>Draws the text of a verse cell (number, words, footnote markers, marks and the selection).</summary>
    void FillCell(SelectableTextBlock tb, CellData d, (int Start, int End)? sel)
    {
        tb.Inlines!.Clear();
        var v = d.V; var number = d.Number; var t = d.T; var size = d.Size;
        var rawText = MarkLogic.RawText(v.Segments);
        var marks = CellMarks(d, rawText);
        var diffs = DifferingRanges(d, rawText);
        var olds = OldWordsOf(d, rawText);
        var study = StudyBtn.IsChecked == true;
        var keywords = KeywordsIn(d, rawText);
        var signs = keywords.Where(k => KeywordSign.Shape(k.Word.Symbol) is not null).ToDictionary(k => k.Start);
        var signAt = new Dictionary<int, int>();   // where in the block the sign of a key word stands, by the start of its word
        var spans = new List<WordSpan>();
        var runs = new List<RunMap>();
        var pos = 0;
        var raw = 0; // offset in the plain verse text (without number and footnote markers)
        void Add(Run run)
        {
            tb.Inlines!.Add(run);
            pos += run.Text!.Length;
        }
        var numSize = _settings.VerseNumbers == "Normal" ? size * 0.8 : 14;
        var star = (d.Foreign ? ColState(d.Col)?.Bookmarks.Contains(number) == true : _chapterBookmarks.Contains(number)) ? "★" : "";   // on the Lesezeichen
        var voice = (d.Foreign ? ColState(d.Col)?.Voice.Contains(number) == true : d.Col == 0 && _chapterVoice.Contains(number)) ? "♪" : "";   // a spoken note
        var hasNote = d.HasNote || (d.Foreign && ColState(d.Col)?.Notes.Contains(number) == true);
        var num = new Run(_settings.VerseNumbers == "Hidden" ? (hasNote ? "✎ " : "") + (voice.Length > 0 ? voice + " " : "") + (star.Length > 0 ? star + " " : "") : v.Label + (hasNote ? "✎" : "") + voice + star + " ") { FontSize = numSize, FontWeight = FontWeight.Bold, BaselineAlignment = _settings.VerseNumbers == "Normal" ? BaselineAlignment.Baseline : BaselineAlignment.Top };
        if (d.Col > 0) num.Foreground = new SolidColorBrush(ColumnInk(d.Col));   // each column has the numbers in its color
        else num.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsVerseNumber"));
        Add(num);
        if (v.Change is { } change)
        {
            var sign = new Run(ChangedSign + " ") { FontSize = Math.Max(13, size * 0.85), FontWeight = FontWeight.Bold, FontFamily = FontFamily.Default };
            sign.Bind(TextElement.ForegroundProperty, this.GetResourceObservable(change.Shown ? "BsAccent" : "BsMuted"));
            spans.Add(new WordSpan(pos, pos + sign.Text!.Length, [], ChangedSign, ChangedTip(change)));
            Add(sign);
        }
        if (UnplacedMarks(d, rawText) is { Count: > 0 } unplaced)
        {
            var sign = new Run("° ") { FontSize = size * 0.62, FontWeight = FontWeight.Bold, BaselineAlignment = BaselineAlignment.Superscript };
            sign.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
            spans.Add(new WordSpan(pos, pos + sign.Text!.Length, [], "°", L("Hier nicht darstellbar: {0}", string.Join("; ", unplaced.Select(m => "„" + Shorten(m.Text, 60) + "“")))));
            Add(sign);
        }
        (Run Run, object? Mark, bool Selected, bool Jesus, OldWordPlace? Old)? mergeable = null;
        var lines = PoetryOf(d, rawText);
        if (_settings.Justify) tb.TextAlignment = lines.Count > 0 ? TextAlignment.Start : TextAlignment.Justify;
        var initial = InitialOf(d, rawText);   // the large first letter of the chapter: where it stands in the text, -1 = none
        if (initial >= 0)
        {
            // lines of one fixed height would push the high letter out of the block: here each line is as high as its letters, with the same air between them
            var air = Math.Max(0, size * _settings.LineSpacing - NaturalLine(tb.FontFamily, size));
            tb.LineHeight = double.NaN; tb.LineSpacing = air; tb.Margin = new(0, 0, 12, Math.Round(air / 2 - size * 0.35));   // (less what the high letter reaches below the line)
        }
        foreach (var s in v.Segments)
        {
            if (s.NoteId is int nid)
            {
                mergeable = null;
                if (d.Notes is null || !d.Notes.TryGetValue(nid, out var note)) { Add(new Run(" ")); continue; }
                var marker = new Run(note.Letter + " ") { FontSize = size * 0.62, FontWeight = FontWeight.Bold, BaselineAlignment = BaselineAlignment.Superscript };
                marker.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
                spans.Add(new WordSpan(pos, pos + marker.Text!.Length, [], note.Letter, note.Text));
                Add(marker);
                continue;
            }
            // Cut the segment where highlights or the selection start or end, so each piece has one background color.
            var cuts = new SortedSet<int> { 0, s.Text.Length };
            foreach (var m in marks) { cuts.Add(Math.Clamp(m.Start - raw, 0, s.Text.Length)); cuts.Add(Math.Clamp(m.End - raw, 0, s.Text.Length)); }
            if (sel is { } sl) { cuts.Add(Math.Clamp(sl.Start - raw, 0, s.Text.Length)); cuts.Add(Math.Clamp(sl.End - raw, 0, s.Text.Length)); }
            foreach (var df in diffs) { cuts.Add(Math.Clamp(df.Start - raw, 0, s.Text.Length)); cuts.Add(Math.Clamp(df.End - raw, 0, s.Text.Length)); }
            foreach (var o in olds) { cuts.Add(Math.Clamp(o.Start - raw, 0, s.Text.Length)); cuts.Add(Math.Clamp(o.End - raw, 0, s.Text.Length)); }
            foreach (var line in lines) cuts.Add(Math.Clamp(line.Offset - raw, 0, s.Text.Length));
            foreach (var start in signs.Keys) cuts.Add(Math.Clamp(start - raw, 0, s.Text.Length));
            if (initial >= 0) { cuts.Add(Math.Clamp(initial - raw, 0, s.Text.Length)); cuts.Add(Math.Clamp(initial + 1 - raw, 0, s.Text.Length)); }
            var points = cuts.ToList();
            for (var i = 0; i + 1 < points.Count; i++)
            {
                var piece = s.Text[points[i]..points[i + 1]];
                var from = raw + points[i];
                if (lines.Count > 0 && lines[0].Offset <= from)
                {
                    // a new line of the poem (no text of the verse: RunMap leaves it out)
                    Add(new Run(lines[0].Level > 1 ? IsPhone ? "\n\u00A0\u00A0\u00A0\u00A0" : "\n\u00A0\u00A0\u00A0\u00A0\u00A0\u00A0\u00A0\u00A0" : "\n"));
                    lines.RemoveAt(0); mergeable = null;
                }
                if (piece.Length > 0 && signs.TryGetValue(from, out var key))
                {
                    // room for the sign of a key word (no text of the verse: RunMap leaves it out); a space at which no line breaks, so the sign stays with its word
                    signAt[from] = pos;
                    var (blanks, blankSize) = SignRoom(tb.FontFamily, size);
                    spans.Add(new WordSpan(pos, pos + blanks.Length, [], key.Word.Word, Key: key.Word));
                    Add(new Run(blanks) { FontSize = blankSize });
                    mergeable = null;
                }
                var isInitial = from == initial && piece.Length == 1;
                // Neighbouring pieces with the same background are drawn as one run: two backgrounds that touch leave a thin dark seam
                // between them (their edges are anti-aliased). Not while the word study is on: there every word is painted on its own.
                var selected = sel is { } sq && piece.Length > 0 && sq.Start <= from && sq.End >= from + piece.Length;
                var markHere = selected ? null : marks.LastOrDefault(m => m.Start <= from && m.End >= from + piece.Length);
                var old = olds.Count == 0 ? null : olds.FirstOrDefault(o => o.Start <= from && o.End >= from + piece.Length);
                // plain words (no mark, no selection, no difference) join too: a Bible with Strong's numbers has one piece per word, and each
                // run is an element of its own that is styled and attached (Psalm 119 took 117 ms to build on a fast computer, several times
                // that on a phone). Avalonia shapes neighbouring runs of the same font together anyway, so the letters are the same.
                var plain = !selected && markHere is null && !(piece.Length > 0 && diffs.Any(x => x.Start <= from && x.End >= from + piece.Length));
                if (!study && !isInitial && (selected || markHere is not null || plain) && mergeable is { } mg && mg.Selected == selected && ReferenceEquals(mg.Mark, markHere) && ReferenceEquals(mg.Old, old) && mg.Jesus == s.WordsOfJesus && piece.Length > 0)
                {
                    mg.Run.Text += piece;
                    pos += piece.Length;
                    if (s.Strongs is { Count: > 0 }) spans.Add(new WordSpan(pos - piece.Length, pos, [.. s.Strongs], s.Text, null, mg.Run, mg.Run.Background));
                    runs[^1] = runs[^1] with { Len = runs[^1].Len + piece.Length };
                    continue;
                }
                var inked = !study && !selected && markHere is not null ? new InkRun(piece) { Ink = HighlightBrush(markHere.Mark.Color, markHere.Core), Core = markHere.Core, MarkId = markHere.Mark.Id } : null;   // a stroke of the marker
                var run = inked ?? new Run(piece);
                mergeable = isInitial ? null : (selected || markHere is not null || plain && !study) ? (run, markHere, selected, s.WordsOfJesus, old) : null;
                if (s.WordsOfJesus && _settings.JesusRed && Color.TryParse(_settings.JesusColor, out var jesusColor)) run.Foreground = new SolidColorBrush(jesusColor);
                else if (s.WordsOfJesus && _settings.JesusRed) run.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsJesus"));
                if (sel is { } sp && piece.Length > 0 && sp.Start <= from && sp.End >= from + piece.Length) run.Background = SelectionBrush();
                else if (marks.LastOrDefault(m => m.Start <= from && m.End >= from + piece.Length) is { } mark)
                {
                    if (inked is null) run.Background = HighlightBrush(mark.Mark.Color, mark.Core);
                    if (mark.Core) run.FontWeight = FontWeight.SemiBold;
                    if (mark.Estimated && !study) run.TextDecorations = EstimatedUnderline;   // only a guess at the place: a click corrects it
                }
                else if (piece.Length > 0 && diffs.Any(x => x.Start <= from && x.End >= from + piece.Length)) run.Background = DifferenceBrush();
                if (s.Strongs is { Count: > 0 })
                {
                    spans.Add(new WordSpan(pos, pos + piece.Length, [.. s.Strongs], s.Text, null, run, run.Background));
                    if (study) run.TextDecorations = s.Estimated ? EstimatedUnderline : TextDecorations.Underline;
                }
                if (old is not null && !isInitial && !(run.TextDecorations == EstimatedUnderline && !study)) run.TextDecorations = OldWordLine();
                if (isInitial)
                {
                    run.FontSize = Math.Round(size * 2.15); run.FontFamily = UiSerif; run.FontWeight = FontWeight.SemiBold;
                    if (!(s.WordsOfJesus && _settings.JesusRed)) run.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
                }
                runs.Add(new RunMap(pos, from, piece.Length));
                Add(run);
            }
            raw += s.Text.Length;
        }
        Add(new Run(tb.FlowDirection == FlowDirection.RightToLeft ? "\u200F" : " "));   // (a space at the end would stand before the full stop of an Arabic verse)
        var cell = new CellInfo(spans, runs, number, t.Id, rawText) { Old = olds };
        tb.Tag = cell;
        ShowKeywords(tb, cell, keywords, signAt);
    }

    /// <summary>Translucent so the text stays readable on both themes. A mark inside a marked verse (<paramref name="core"/>) is stronger: it is the most important part.</summary>
    IBrush HighlightBrush(string hex, bool core = false)
    {
        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        var alpha = core ? (dark ? 0.8 : 0.88) : dark ? 0.45 : 0.55;
        var c = MarkColor(hex);
        // Every word is its own Run; where two see-through backgrounds touch they overlap by a sliver and drew a dark line.
        // So the colour is mixed with the page colour once and drawn solid.
        if (Res("BsBackground") is not SolidColorBrush { Color: var bg }) return new SolidColorBrush(c, alpha);
        byte Mix(byte f, byte b) => (byte)Math.Round(f * alpha + b * (1 - alpha));
        return new SolidColorBrush(Color.FromRgb(Mix(c.R, bg.R), Mix(c.G, bg.G), Mix(c.B, bg.B)));
    }

    /// <summary>The color of the text you have selected (before it is marked): the accent color, see-through.</summary>
    IBrush SelectionBrush() => new SolidColorBrush(SelectionInk(),ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? 0.5 : 0.38);

    /// <summary>The colour of a mark; a value that is no colour (an imported or hand-edited vault) must not stop the chapter from showing.</summary>
    static Color MarkColor(string hex) => Color.TryParse(hex, out var c) ? c : Color.Parse(PresetColors[0]);

    bool _verseTapReplay;

    void OnVersePressed(int verse, PointerPressedEventArgs e, bool foreign = false)
    {
        // a finger acts when it lifts, not when it lands: touching the text to scroll it must not select a verse
        if (e.Pointer.Type == PointerType.Touch && !_verseTapReplay)
        {
            if (!foreign) e.Handled = true;   // the built-in text selection of the block must not start from a finger either
            TouchTap.Defer(this, e, () => { _verseTapReplay = true; try { OnVersePressed(verse, e, foreign); } finally { _verseTapReplay = false; } });
            return;
        }
        _noteBeforePress = _noteRef;   // pressing opens the note of this verse: carried away, the verse is meant for the note before (see MainWindow.VerseCarry)
        var props = e.GetCurrentPoint(this).Properties;
        var withKeys = e.KeyModifiers.HasFlag(Mods.Ctrl) || e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var chosenBefore = !foreign && _selVerses.Count > 1 && _selVerses.Contains(verse) ? _selVerses.ToList() : null;   // several chosen verses, one of them clicked
        if (!foreign)   // a column with another passage is only for reading and word study: its verse numbers are not those of the main text
        {
            _fSelLast = false;
            // right click on text that is selected keeps the selection: the menu works on it
            if (!(props.IsRightButtonPressed && _sel is not null)) ClearTextSelection(true);
            if (props.IsLeftButtonPressed && withKeys) SelectVerseWithKeys(verse, e.KeyModifiers);
            else if (!(props.IsRightButtonPressed && _selVerses.Contains(verse) && _selVerses.Count > 1)) SelectVerse(verse);   // right click inside several chosen verses keeps them
            if (props.IsRightButtonPressed && _verseBoxes.TryGetValue(verse, out var anchor))
            {
                e.Handled = true; ShowVerseMenu(verse, anchor, SpanUnder(e)); return;
            }
        }
        // a marked verse has a colored box: a click on its edge (left of the text, where the verse number sits) lands on the box, not on the text
        var tb = e.Source as SelectableTextBlock;
        // the text block lets a press through where it draws no letter of its own line, the raised footnote letters too: it lands on the
        // verse box behind. On a phone (or with a finger) that still means the text; with a mouse only when it is a footnote.
        if (tb is null && e.Source is Visual behind && behind.GetVisualDescendants().OfType<SelectableTextBlock>()
                .FirstOrDefault(t => t.Tag is CellInfo && new Rect(t.Bounds.Size).Contains(e.GetPosition(t))) is { Tag: CellInfo under } beneath
            && (_phone || e.Pointer.Type == PointerType.Touch || NoteAt(beneath, under, e.GetPosition(beneath)) is not null))
            tb = beneath;
        if (tb is null && e.Source is Border && _cells.FirstOrDefault(c => c.Data.Number == verse && !c.Data.Foreign && c.Data.Col == 0)?.Tb is { } own && e.GetPosition(own).X < own.Bounds.Width)
            tb = own;
        if (tb?.Tag is not CellInfo cell) return;
        var hit = tb.TextLayout.HitTestPoint(e.GetPosition(tb)).TextPosition;
        // on a phone the whole strip left of the text belongs to the number, beside every line of the verse (the number alone is too small for a finger)
        var grip = _phone && cell.Runs.Count > 0 && tb.FlowDirection == FlowDirection.LeftToRight && e.GetPosition(tb).X < 0;
        var span = grip ? null : cell.Spans.FirstOrDefault(s => hit >= s.Start && hit < s.End);
        // a footnote letter is a few points wide: a finger near it means it (a box of 44 × 44 around it), the text stays as it is drawn
        if (!grip && span?.Note is null && (_phone || e.Pointer.Type == PointerType.Touch) && NoteNear(tb, cell, e.GetPosition(tb)) is { } near) span = near;
        if (span is not null)
        {
            if (span.Key is { } key && props.IsLeftButtonPressed && !withKeys) { e.Handled = true; Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowKeywordEditor(key), Avalonia.Threading.DispatcherPriority.Background); return; }   // the sign of a key word
            if (span.Note is not null) ShowFootnote(tb, span);
            else if (StudyBtn.IsChecked == true) _ = ShowStudyAsync(span);
        }
        // a click on the verse number marks the whole verse: the colors show over it (like over selected text)
        var onNumber = grip || (cell.Runs.Count > 0 && hit < cell.Runs[0].Tb && span?.Note is null);   // the small sign beside the number is not the number
        if (chosenBefore is null && onNumber && props.IsLeftButtonPressed && !withKeys && _wholeMarks.ContainsKey(verse)) _recolorGroup = true;   // a marked verse: a new color goes to the whole group of marked verses beside it
        if (chosenBefore is not null && onNumber && props.IsLeftButtonPressed && !withKeys)
        {
            // a click on the number of one of several chosen verses colors all of them, not only that one
            _selVerses.Clear(); foreach (var n in chosenBefore) _selVerses.Add(n);
            Paint();
        }
        if (!foreign && props.IsLeftButtonPressed && !withKeys && onNumber && e.Pointer.Type != PointerType.Touch && _cells.FirstOrDefault(c => ReferenceEquals(c.Tb, tb)) is { } numberCell)
        {
            // with the mouse, as with a finger: hold the button on a verse number and pull down (or up) to choose several verses;
            // letting go without pulling is the click it always was (the colors, or the quick color)
            e.Handled = true;
            _drag = new DragState { Anchor = numberCell, Start = e.GetPosition(this), Last = e.GetPosition(this), Cells = ColCells(numberCell), Scroller = ScrollerOf(numberCell), VerseRange = true, MouseNumber = true, Verse = verse };
            e.Pointer.Capture(ReaderScroll);
        }
        else if (!foreign && props.IsLeftButtonPressed && !withKeys && onNumber && _settings.SelectionPopup && !_settings.QuickMark)
        {
            e.Handled = true;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowSelectionPopup(verse), Avalonia.Threading.DispatcherPriority.Background);
        }
        else if (!foreign && props.IsLeftButtonPressed && !withKeys && onNumber && _settings.QuickMark)
        {
            // quick marking: a click on the verse number marks the whole verse in the quick color; on a verse of that color it takes the mark away again
            e.Handled = true;
            if (_wholeMarks.TryGetValue(verse, out var have) && string.Equals(have, QuickColor(), StringComparison.OrdinalIgnoreCase)) _ = RemoveMarksAsync();
            else _ = ApplyColorAsync(QuickColor());
        }
        else if (span?.Note is not null && props.IsLeftButtonPressed && !withKeys) e.Handled = true;   // its little window stays open: no selection starts here
        else if (!foreign && props.IsLeftButtonPressed && !withKeys && e.Pointer.Type != PointerType.Touch) BeginTextSelection(e, tb, cell);   // a finger selects whole verses (tap, long press); dragging over the text is scrolling
        else if (!foreign && props.IsLeftButtonPressed) e.Handled = true;   // Ctrl/Shift choose verses; the built-in selection must not start
    }

    /// <summary>The footnote (or the sign for marks that cannot be shown) drawn at the point; null when none.</summary>
    static WordSpan? NoteAt(SelectableTextBlock tb, CellInfo cell, Point p)
    {
        var hit = tb.TextLayout.HitTestPoint(p).TextPosition;
        return cell.Spans.FirstOrDefault(s => s.Note is not null && hit >= s.Start && hit < s.End);
    }

    /// <summary>The footnote (or the sign for marks that cannot be shown) whose tap box around its letter holds the point; null when none.</summary>
    static WordSpan? NoteNear(SelectableTextBlock tb, CellInfo cell, Point p)
    {
        var notes = cell.Spans.Where(s => s.Note is not null).ToList();
        if (notes.Count == 0) return null;
        var boxes = notes.Select(s =>
        {
            var r = tb.TextLayout.HitTestTextRange(s.Start, Math.Max(1, s.Word.Length)).Aggregate(default(Rect?), (a, b) => a is { } u ? u.Union(b) : b) ?? default;
            return (r.X, r.Y, r.Width, r.Height);
        }).ToList();
        var i = BibleStudy.Core.TapTargets.Nearest(boxes, p.X, p.Y);
        return i < 0 ? null : notes[i];
    }

    void ShowFootnote(Control anchor, WordSpan span)
    {
        var title = new TextBlock { Text = span.Word == "°" ? L("Markierung") : span.Word == ChangedSign ? L("Geänderter Vers") : L("Fußnote {0}", span.Word), FontWeight = FontWeight.SemiBold };
        title.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        var body = new TextBlock { Text = span.Note, TextWrapping = TextWrapping.Wrap, MaxWidth = 340 };
        new Flyout { Content = new StackPanel { Spacing = 4, Children = { title, body } }, Placement = PlacementMode.Pointer }.ShowAt(anchor);
    }

    async Task ShowStudyAsync(WordSpan span)
    {
        _studyCount++;
        RevealSideTab(3);
        StudyPanel.Children.Clear();
        var head = new TextBlock { Text = Loc.Quote(span.Word.Trim()), FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        StudyPanel.Children.Add(head);
        foreach (var id in span.Strongs)
        {
            try
            {
                StatusText.Text = L("Lade Wörterbuch …");
                var e = await _strongs.LookupAsync(id);
                if (!StillShows(StudyPanel, head)) return;   // another word was clicked meanwhile: its cards must not mix with these
                StudyPanel.Children.Add(e is null ? new TextBlock { Text = id + L(": kein Eintrag") } : StudyCard(e));
                var step = e is null ? null : await StepCardAsync(id);
                if (!StillShows(StudyPanel, head)) return;
                if (step is not null) StudyPanel.Children.Add(step);
                var all = new Button { Content = L("Alle Vorkommen") };
                var conc = $"{id}  {e?.Lemma}  „{span.Word.Trim()}“";
                all.Click += async (_, _) => await ShowConcordanceAsync(id, conc);
                var chart = new Button { Content = L("Vorkommen als Diagramm") };
                var chartWord = span.Word;
                chart.Click += async (_, _) => await ShowWordChartAsync(id, chartWord);
                StudyPanel.Children.Add(new ButtonRow { Children = { all, chart } });
            }
            catch (Exception ex) { if (!StillShows(StudyPanel, head)) return; StudyPanel.Children.Add(new TextBlock { Text = L("{0}: Wörterbuch nicht verfügbar ({1})", id, NetError.Describe(ex)), TextWrapping = TextWrapping.Wrap }); }
        }
        if (!StillShows(StudyPanel, head)) return;
        await AddWordExtrasAsync(span);
        if (!StillShows(StudyPanel, head)) return;
        var note = new TextBlock { Text = StrongsDictionary.Attribution + "  " + StepLexicon.Attribution, FontSize = 11, TextWrapping = TextWrapping.Wrap };
        note.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        StudyPanel.Children.Add(note);
        StatusText.Text = "";
    }

    Control StudyCard(StrongsEntry e)
    {
        TextBlock Line(string label, string text)
        {
            var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(0, 4, 0, 0) };
            tb.Inlines!.Add(new Run(label + " ") { FontWeight = FontWeight.SemiBold });
            tb.Inlines.Add(new Run(text));
            return tb;
        }
        var head = new TextBlock { Text = e.Lemma, FontSize = 28, FontFamily = ScriptureFont, FlowDirection = e.Id[0] == 'H' ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        head.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        var sub = new TextBlock { Text = $"{e.Id}  ·  {e.Translit}{(e.Pronunciation.Length > 0 ? "  ·  " + e.Pronunciation : "")}" };
        sub.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        var panel = new StackPanel { Spacing = 2, Children = { head, sub } };
        var lines = new List<(Run Run, string English)>();
        void Add(string label, string english)
        {
            var tb = Line(label, Mean(english));
            lines.Add(((Run)tb.Inlines![1], english));
            panel.Children.Add(tb);
        }
        if (e.Derivation.Length > 0) Add(L("Herkunft:"), e.Derivation);
        if (e.Definition.Length > 0) Add(L("Bedeutung:"), e.Definition);
        if (e.KjvUsage.Length > 0) Add("KJV:", e.KjvUsage);
        if (lines.Any(l => _meanings.IsMissing(l.English)))
            _ = WarmMeaningsAsync(lines.Select(l => l.English), () => { foreach (var (run, en) in lines) run.Text = Mean(en); });
        var card = new Border { Child = panel, Padding = new(12), CornerRadius = new(10), BorderThickness = new(1) };
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        return card;
    }

    static readonly string[] WellKnownSecond = ["ENGWEBP", "BSB", "eng_kjv", "eng_asv", "deu_elbbk", "deu_l12", "spa_r09", "fra_lsg", "rus_syn"];

    void AddColumn(TranslationInfo? preset = null)
    {
        if (NewColumn(preset)) _ = RedrawChapterAsync();
    }

    /// <summary>One more column (without drawing the chapter); false when there are as many as fit. Without a translation given: a good one to compare with.</summary>
    bool NewColumn(TranslationInfo? translation = null)
    {
        if (_extras.Count >= MaxExtras || _all.Count == 0) return false;
        translation ??= SecondTranslation(LanguageBox.SelectedItem as string);
        if (translation is null) return false;
        _extras.Add(new ExtraColumn { Translation = translation });
        return true;
    }

    /// <summary>A translation of the language that is not open yet: one the user works with (starred), one they brought in, a well-known one, else the first by name.</summary>
    TranslationInfo? SecondTranslation(string? language)
    {
        var list = _all.Where(x => x.LanguageName == language).OrderBy(x => x.Name).ToList();
        var open = _extras.Select(e => e.Translation?.Id).Append((TranslationBox.SelectedItem as TranslationInfo)?.Id).ToHashSet();
        var free = list.Where(x => !open.Contains(x.Id)).ToList();
        return free.FirstOrDefault(x => _settings.FavoriteTranslations.Contains(x.Id))
            ?? free.FirstOrDefault(x => x.Id.StartsWith("local:") || OwnTranslationStore.Owns(x.Id) || x.Id.StartsWith("plugin:"))   // (also offline)
            ?? WellKnownSecond.Select(id => free.FirstOrDefault(x => x.Id == id)).FirstOrDefault(x => x is not null)
            ?? free.FirstOrDefault() ?? list.FirstOrDefault();
    }

    /// <summary>Selected verse: soft accent fill; bookmarked verse: accent bar on the left. Otherwise the hover style applies.</summary>
    void Paint()
    {
        // The clicked verse gets a veil and bar in the accent color of the program (or gray / blue by choice), not in a mark color:
        // a mark color means "saved with this color", so a selection must never look like one.
        var ink = SelectionInk();
        var votd = VerseOfTheDay();
        var votdHere = _curBook == votd.Book && _curChapter == votd.Chapter;
        // the verse of the day: a quiet sand tone, not the accent colour, so it is not taken for a selection, a mark or "where I stopped"
        var votdTint = new SolidColorBrush(Color.Parse(ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? "#D8B25A" : "#B8892B"), ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? 0.16 : 0.17);
        foreach (var (n, box) in _verseBoxes.Concat(_colBoxes.Where((_, k) => !IsForeign(k + 1)).SelectMany(d => d)))
        {
            var whole = _wholeMarks.TryGetValue(n, out var hex) || _otherWhole.TryGetValue(n, out hex) ? MarkColor(hex) : (Color?)null;
            var selected = _selVerses.Count > 0 ? _selVerses.Contains(n) : n == _selected;
            if (whole is { } c) box.Background = new SolidColorBrush(c, 0.14);
            else if (votdHere && n == votd.Verse) { box.Background = votdTint; ToolTip.SetTip(box, L("Vers des Tages")); }
            else if (selected) box.Background = new SolidColorBrush(ink, 0.12);
            else box.ClearValue(Border.BackgroundProperty);
            box.BorderBrush = selected ? new SolidColorBrush(ink, 0.55) : whole is { } c2 ? new SolidColorBrush(c2) : Brushes.Transparent;
        }
        PaintForeign();   // the columns with a passage of their own
        SelectionMayHaveChanged();   // a presentation shows what is chosen
        if (CollabOpen) { CollabSendSelection(); CollabSendChapterMarks(); if (_peopleChapter != $"{_curBook} {_curChapter}") { _peopleChapter = $"{_curBook} {_curChapter}"; ShowPeople(); } Avalonia.Threading.Dispatcher.UIThread.Post(RenderPeerLayer, Avalonia.Threading.DispatcherPriority.Background); }
    }

    /// <summary>Scrolls so the verse sits near the top, after the new text has been laid out.</summary>
    void ScrollToVerse(int verse)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_independent)
            {
                for (var j = 0; j < _colScrolls.Count; j++)
                {
                    if (IsForeign(j)) continue;
                    var dict = j == 0 ? _verseBoxes : _colBoxes[j - 1];
                    if (dict.TryGetValue(verse, out var cb) && _colScrolls[j].Content is Control content && cb.TranslatePoint(new Point(0, 0), content) is { } q)
                        _colScrolls[j].Offset = new Vector(0, Math.Max(0, q.Y - 40));
                }
                return;
            }
            if (!_verseBoxes.TryGetValue(verse, out var box)) return;
            if (box.TranslatePoint(new Point(0, 0), ReaderPanel) is { } p) ReaderScroll.Offset = new Vector(0, Math.Max(0, p.Y + ReaderPanel.Margin.Top - 70));
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    void FitReader()
    {
        ReaderPanel.HorizontalAlignment = OnePane ? Avalonia.Layout.HorizontalAlignment.Center : Avalonia.Layout.HorizontalAlignment.Stretch;
        ReaderScroll.VerticalScrollBarVisibility = _independent ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        var reserve = _pathGutterWidth;   // the margin for the arrows of the reading paths
        ReaderPanel.Margin = OnePane && _phone ? new(reserve, 12, 0, 24) : OnePane ? new(reserve, _singleColumn ? 36 : 16, 0, 80)
            : _independent ? new(Math.Max(_stacked ? 4 : 19, reserve), 0, _stacked ? 4 : 14, 0) : new(19 + reserve, 16, 14, 80);
        ReaderPanel.Spacing = OnePane ? 2 : 0;   // side by side the line between the columns runs through
        // the Glassy Look lets the text run under the floating glass bars: the first and last lines start clear of them
        if (_glassTop > 0 || _glassBottom > 0) ReaderPanel.Margin = ReaderPanel.Margin + new Thickness(0, _glassTop, 0, _glassBottom);
        ReaderPanel.Height = _independent ? Math.Max(240, ReaderScroll.Bounds.Height - ReaderPanel.Margin.Top - ReaderPanel.Margin.Bottom) : double.NaN;
        FitIndependent();
        var width = OnePane ? (_phone ? Math.Max(200, ReaderScroll.Bounds.Width - 28 - reserve) : Math.Clamp(ReaderScroll.Bounds.Width - 64 - reserve, 320, _settings.ReaderWidth >= AppSettings.ReaderWidthFull ? double.PositiveInfinity : Math.Max(320, _settings.ReaderWidth))) : double.NaN;
        // on whole pixels of the screen, as the arrange rounds it anyway (up): a width between two pixels (a phone at a scaling of 2.625) was
        // measured a fraction narrower than it was arranged, and every verse then broke its text into lines twice (see ReaderTextBlock)
        if (double.IsFinite(width) && ReaderPanel.UseLayoutRounding) width = Avalonia.Layout.LayoutHelper.RoundLayoutSizeUp(new Size(width, 0), Avalonia.Layout.LayoutHelper.GetLayoutScale(ReaderPanel)).Width;
        ReaderPanel.Width = width;
        FitParallelHeader(width);
        FitReaderScene();
    }

    /// <summary>A click into empty space (not on a verse, button or scroll bar) takes the selection away again.</summary>
    void OnReaderBackgroundPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Pointer.Type == PointerType.Touch && !_verseTapReplay)
        {
            TouchTap.Defer(this, e, () => { _verseTapReplay = true; try { OnReaderBackgroundPressed(sender, e); } finally { _verseTapReplay = false; } });
            return;
        }
        if (_selected is null || !e.GetCurrentPoint(ReaderScroll).Properties.IsLeftButtonPressed) return;
        var verseBoxes = _verseBoxes.Values.Concat(_colBoxes.SelectMany(d => d.Values)).ToHashSet();
        for (var v = e.Source as Avalonia.Visual; v is not null && !ReferenceEquals(v, ReaderScroll); v = v.GetVisualParent())   // Avalonia.VisualTree
            if (v is Border b && verseBoxes.Contains(b) || v is Button or Avalonia.Controls.Primitives.ScrollBar or ComboBox or TextBox or SelectableTextBlock) return;
        _selected = null; _selVerses.Clear(); _anchorVerse = null; ClearTextSelection(true); Paint();
        ThreadPane.SelectedVerse = null;
    }

    /// <summary>Numbers that were added afterwards are only an estimate: a dashed yellow line instead of a solid one.</summary>
    static readonly Avalonia.Media.TextDecorationCollection EstimatedUnderline =
    [
        new TextDecoration { Location = TextDecorationLocation.Underline, Stroke = new SolidColorBrush(Color.Parse("#E0A526")), StrokeThickness = 1.5, StrokeDashArray = [2, 2] },
    ];

    /// <param name="again">The page was drawn again and the verse was chosen before: the note that is open in the editor (also the one of the chapter) stays as it is, with its cursor.</param>
    void SelectVerse(int n, bool again = false)
    {
        _selectCount++;
        if (!again) _fSelLast = false;
        _selected = n; _selVerses.Clear(); _selVerses.Add(n); _anchorVerse = n; _recolorGroup = false; Paint();
        ThreadPane.SelectedVerse = n;
        var r = new VerseRef(_curBook, _curChapter, n);
        if (!again || _noteRef is not { } open || (open.Book, open.Chapter) != (r.Book, r.Chapter))
        {
            SaveNoteDraft();   // also of this very verse: clicked again while its note was being written, the draft was gone
            NoteTarget.Text = L("Notiz zu ") + Label(r);
            LoadNote(_vault.GetNote(r)?.Text ?? "");
            _noteRef = r;
            LoadNoteFolderBox(r);
            ShowNoteScope();
        }
        RefreshNotesTreeIfShown();   // the row of this note is shown as the current one (only when the list is seen: it was rebuilt on every click)
        _ = ShowXrefsAsync(r);
        if (TabActive(GrundtextTab)) _ = ShowGrundtextAsync(r);
        if (TabActive(GuideTab)) _ = ShowGuideAsync(r);
        FollowSentence(false);
        FollowEchoes();
        LibraryFollowReader();
    }

    /// <summary>Cross references of a verse: outgoing (it points to them), incoming (they point to it) or both.</summary>
    async Task ShowXrefsAsync(VerseRef r)
    {
        try
        {
            var dir = _settings.XrefDirection;
            XrefTitle.Text = L("Querverweise zu ") + Label(r) + " …";
            var refs = new List<CrossRef>();
            string? note = null;
            if (dir is "Out" or "Both") refs.AddRange((await XrefsOfAsync(r)).Take(dir == "Both" ? 15 : 20));
            if (dir is "In" or "Both")
            {
                var place = await InterlinearPlaceAsync(r);
                var counting = await OpenCountingAsync();
                var incoming = IncomingRefs(new VerseRef(r.Book, place.Chapter, place.Verse))?.Select(x => Here(counting, x)).ToList();
                if (incoming is null) note = L("Eingehende Verweise brauchen den Verweis-Datensatz (344 000 Verse). Er wird einmal geladen und lokal gespeichert: Knopf „Graph“ oben.");
                else refs.AddRange(incoming.Take(dir == "Both" ? 15 : 20));
            }
            refs = refs.GroupBy(x => x.Target).Select(g => g.First()).ToList();
            refs = VisibleXrefs(r, refs);   // minus what you hid for good
            if (TranslationBox.SelectedItem is not TranslationInfo t) return;
            var texts = await Task.WhenAll(refs.Select(x => VerseTextAsync(t.Id, x)));
            if (_selected != r.Verse || _curBook != r.Book || _curChapter != r.Chapter) return; // user moved on
            _xrefs = refs;
            var kind = dir switch { "In" => L("Eingehende"), "Both" => L("Ein- und ausgehende"), _ => L("Ausgehende") };
            XrefTitle.Text = refs.Count == 0 ? L("Keine Querverweise zu {0}", Label(r)) : L("{0} Querverweise zu {1}", kind, Label(r));
            if (note is not null) XrefTitle.Text += "\n" + note;
            XrefList.ItemsSource = refs.Zip(texts, (x, text) =>
                new Entry(x.Target, $"{Label(x.Target)}{(x.EndVerse > x.Target.Verse ? "–" + x.EndVerse : "")}\n{text}")).ToList();
        }
        catch (Exception ex) { if (_selected == r.Verse && _curBook == r.Book && _curChapter == r.Chapter) XrefTitle.Text = L("Querverweise nicht verfügbar: ") + NetError.Describe(ex); }
    }

    /// <summary>Verses that point to <paramref name="r"/>, best voted first; null while the link data is not loaded.</summary>
    List<CrossRef>? IncomingRefs(VerseRef r)
    {
        if (_graph?.Links is not { } links) return null;
        var node = _graph.Index(r.Book, r.Chapter);
        if (node < 0) return [];
        var v = links.IndexOf(node, r.Verse);
        var result = new List<CrossRef>();
        foreach (var i in links.ByVotes)
        {
            if (v < links.TgtStart[i] || v > links.TgtEnd[i]) continue;
            var sn = links.NodeOfVerse(links.Src[i]);
            var id = _graph.At(sn);
            result.Add(new CrossRef(new VerseRef(id.Book, id.Chapter, links.Src[i] - links.ChapterStart(sn) + 1), links.Src[i] - links.ChapterStart(sn) + 1, links.Votes[i]));
            if (result.Count >= 40) break;
        }
        return result;
    }

    void InitXrefDirection()
    {
        void Mark() { XrefOutBtn.Classes.Set("active", _settings.XrefDirection == "Out"); XrefInBtn.Classes.Set("active", _settings.XrefDirection == "In"); XrefBothBtn.Classes.Set("active", _settings.XrefDirection == "Both"); }
        void Set(string d) { _settings.XrefDirection = d; SaveSettings(); Mark(); if (_selected is int v) _ = ShowXrefsAsync(new VerseRef(_curBook, _curChapter, v)); }
        XrefOutBtn.Click += (_, _) => Set("Out"); XrefInBtn.Click += (_, _) => Set("In"); XrefBothBtn.Click += (_, _) => Set("Both");
        Mark();
    }

    async Task<string> VerseTextAsync(string translationId, CrossRef x)
    {
        try
        {
            var ch = await _provider.GetChapterAsync(translationId, x.Target.Book, x.Target.Chapter);
            var text = string.Join(" ", ch.Verses.Where(v => v.Number >= x.Target.Verse && v.Number <= x.EndVerse).Select(v => v.Text.Trim()));
            return text.Length > 160 ? text[..160] + "…" : text;
        }
        catch { return ""; }
    }

    VerseRef? _noteRef;      // the verse the note editor shows
    string _noteLoaded = ""; // its text as it was loaded or saved

    /// <summary>
    /// A note that was typed but not saved is kept when another verse is clicked, the vault changes or the program closes
    /// (it used to be replaced by the next verse's note without a word). Emptying a note still needs the delete button.
    /// </summary>
    void SaveNoteDraft()
    {
        var text = NoteText;
        if (_noteRef is not { } r || text == _noteLoaded || string.IsNullOrWhiteSpace(text)) return;
        var all = NoteToSave(r, text);
        _vault.SetNote(r, all); if (SelectedNoteFolder() is long f1) _vault.SetNoteFolder(r, f1);
        if (all != text) NoteText = all;
        _noteLoaded = NoteText; _noteStored = _vault.GetNote(r)?.Text ?? "";
        StatusText.Text = L("Notiz zu {0} gespeichert.", Label(r));
        RefreshLists();
    }

    async Task SaveNoteAsync(string text)
    {
        // the verse the editor shows (its name stands above it), even when the click went into the empty space beside the text since
        var r = _noteRef ?? (_selected is int v ? new VerseRef(_curBook, _curChapter, v) : null);
        if (r is not { } at) { StatusText.Text = L("Erst einen Vers anklicken."); return; }
        var all = NoteToSave(at, text);
        _vault.SetNote(at, all); if (!string.IsNullOrWhiteSpace(all) && SelectedNoteFolder() is long f2) _vault.SetNoteFolder(at, f2);
        if (all != text) NoteText = all;
        _noteLoaded = all == text ? text : NoteText; _noteStored = _vault.GetNote(at)?.Text ?? "";
        RefreshLists();
        RefreshCells();
        await Task.CompletedTask;
    }

    void RefreshLists()
    {
        RefreshCollection();
        RefreshNotesTree();
        _presenter?.SetNotes(NotesOfShown());   // a note written during the presentation stands there at once
    }

    async void OnEntryPicked(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ListBox { SelectedItem: Entry entry } list) return;
        list.SelectedItem = null;
        if (list == XrefList) { FollowXref(entry.Ref, _xrefs.FirstOrDefault(x => x.Target == entry.Ref)?.EndVerse ?? entry.Ref.Verse); return; }
        await GoToAsync(entry.Ref.Book, entry.Ref.Chapter, entry.Ref.Verse);
    }

    static readonly bool VerseCacheOn = Environment.GetEnvironmentVariable("BIBLESTUDY_VERSECACHE") != "0";

    /// <summary>
    /// Each verse is kept as a finished picture on the graphics card: scrolling then only moves the pictures instead of drawing every letter
    /// of the page again in every frame (measured on a 280 Hz screen: about 10 ms of drawing per frame in a long chapter, so 96 frames a second
    /// at most). A verse that changes (a mark, the hover, a selection) is drawn again, only that one. BIBLESTUDY_VERSECACHE=0 turns it off.
    /// Only the content of the verse box is cached, never the box itself: a picture is not drawn again when the cached control changes its
    /// own background or border (only when something inside it changes), so a chosen verse showed only after the mouse left it.
    /// </summary>
    static void CacheVerse(Control box)
    {
        if (!VerseCacheOn || AppPlatform.IsMobile) return;
        box.CacheMode = new BitmapCache { SnapsToDevicePixels = true };
    }
}
