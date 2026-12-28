using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Several reading tabs (issue #158), like tabs in a browser: there is one reader, and each tab keeps how it looked when it was left
/// (passage, scroll position, translation, parallel columns, side panel, cross references). Choosing a tab puts all of that back,
/// so each tab is used exactly like the first one: the book and chapter pickers, the translation and everything else work on the open tab.
/// One tab alone is the "Lesen" tab as before.
/// </summary>
public partial class MainWindow
{
    const int MaxReadTabs = 8;
    const string ReadIcon = "M2 3h6a4 4 0 0 1 4 4v14a3 3 0 0 0-3-3H2z M22 3h-6a4 4 0 0 0-4 4v14a3 3 0 0 1 3-3h7z";

    /// <summary>The reading tabs; the entry of the open one is only brought up to date when it is left (or saved).</summary>
    List<ReadTabState> _readTabs = [];
    int _readTab;
    bool _switchingReadTab, _readTabsReady;
    int _readTabGeneration;   // only the newest switch may finish: the one before may still be loading its translation

    bool SeveralReadTabs => _readTabs.Count > 1;

    void InitReadTabs()
    {
        _readTabs = _settings.ReadTabs.Count > 1 ? _settings.ReadTabs : [];
        _readTab = _readTabs.Count == 0 ? 0 : Math.Clamp(_settings.ReadTab, 0, _readTabs.Count - 1);
        _readTabsReady = true;
    }

    /// <summary>How the reader looks now.</summary>
    ReadTabState CaptureReadTab()
    {
        RememberPlace();
        var top = PlaceNow();
        return new()
        {
            TranslationId = (TranslationBox.SelectedItem as TranslationInfo)?.Id ?? _settings.TranslationId ?? "",
            Book = _curBook, Chapter = _curChapter, Verse = _selected,
            Scroll = top?.Offset ?? 0, TopVerse = top?.Verse ?? -1, TopPixels = top?.Pixels ?? 0, TopShare = top?.Share ?? 0,
            Columns = _extras.Where(e => e.Translation is not null).Select(e => new ParallelPresetColumn { TranslationId = e.Translation!.Id, Book = e.Own?.Book, Chapter = e.Own?.Chapter ?? 0 }).ToList(),
            SideOpen = SideShown, SideTab = SideTabs.SelectedIndex, SideWidth = SidePanel.Width,
            XrefInText = _xrefInText, ThreadGraph = _threadOn,
            Trail = new ReadTrail([.. _history.Select(p => p.Copy())], [.. _forward.Select(p => p.Copy())]),
        };
    }

    /// <summary>The way back and forward of a reading tab, as in a browser: each tab has its own. Not kept over a restart.</summary>
    sealed record ReadTrail(List<Place> Back, List<Place> Forward);

    /// <summary>The places of the tab that is opened; its current one is taken off, drawing the chapter adds it again.</summary>
    void TakeTrail(ReadTabState s)
    {
        var trail = s.Trail as ReadTrail;
        _history.Clear(); _forward.Clear();
        if (trail is null) return;
        _history.AddRange(trail.Back.Select(p => p.Copy())); _forward.AddRange(trail.Forward.Select(p => p.Copy()));
        if (_history.Count > 0 && _history[^1] is { } last && last.Book == s.Book && last.Chapter == s.Chapter && last.Verse == s.Verse) _history.RemoveAt(_history.Count - 1);
        else _forward.Clear();   // the tab goes to a new place (a verse opened in a new tab)
    }

    /// <summary>How the open tab looks. While it is still loading, the reader shows the tab before: then its kept look counts.</summary>
    ReadTabState OpenReadTab() => _switchingReadTab && _readTab < _readTabs.Count ? _readTabs[_readTab].Copy() : CaptureReadTab();

    /// <summary>Keeps the open tab's look in the settings (also called when the settings are saved, so a restart finds the tabs as they were).</summary>
    void StoreReadTabs()
    {
        if (_switchingReadTab || !_readTabsReady) return;
        if (!SeveralReadTabs) { _settings.ReadTabs = []; _settings.ReadTab = 0; return; }
        if (_curBook != "") _readTabs[_readTab] = CaptureReadTab();
        _settings.ReadTabs = _readTabs; _settings.ReadTab = _readTab;
    }

    string ReadTabLabel(int i)
    {
        var s = i == _readTab ? null : _readTabs[i];
        var book = s?.Book ?? _curBook; var chapter = s?.Chapter ?? _curChapter;
        return book == "" ? L("Lesen") : $"{BookName(book)} {chapter}";
    }

    /// <summary>
    /// A new reading tab: it starts as a copy of the open one (same look), at <paramref name="at"/> when given, and is opened at once.
    /// From then on it goes its own way.
    /// </summary>
    async Task NewReadTabAsync(VerseRef? at = null)
    {
        if (_curBook == "") { StatusText.Text = L("Erst eine Übersetzung wählen, dann lässt sich ein Kapitel in einem neuen Reiter öffnen."); return; }
        if (_readTabs.Count >= MaxReadTabs) { StatusText.Text = L("Höchstens {0} Lese-Reiter. Schließe erst einen.", MaxReadTabs); return; }
        if (_readTabs.Count == 0) _readTabs.Add(CaptureReadTab());
        else _readTabs[_readTab] = OpenReadTab();
        var copy = _readTabs[_readTab].Copy();
        if (at is { } r) { copy.Book = r.Book; copy.Chapter = r.Chapter; copy.Verse = r.Verse > 0 ? r.Verse : null; copy.Scroll = -1; }
        _readTabs.Insert(_readTab + 1, copy);
        _readTab++;
        if (at is not null) await ApplyReadTabAsync(copy);
        else ShowReader();
        StoreReadTabs(); SaveSettings();
        RebuildTabStrip();
    }

    /// <summary>Goes to reading tab <paramref name="i"/>: the open one is kept as it is, the chosen one comes back as it was.</summary>
    async Task GoToReadTabAsync(int i)
    {
        if (i < 0 || i >= _readTabs.Count) return;
        if (i == _readTab) { ShowReader(); RebuildTabStrip(); return; }
        _readTabs[_readTab] = OpenReadTab();
        _readTab = i;
        RebuildTabStrip();
        await ApplyReadTabAsync(_readTabs[i]);
        StoreReadTabs(); SaveSettings();
        RebuildTabStrip();
    }

    /// <summary>Closes reading tab <paramref name="i"/> (the last one stays: it is the reader).</summary>
    async Task CloseReadTabAsync(int i)
    {
        if (!SeveralReadTabs || i < 0 || i >= _readTabs.Count) return;
        if (i != _readTab)
        {
            _readTabs.RemoveAt(i);
            if (i < _readTab) _readTab--;
        }
        else
        {
            _readTabs.RemoveAt(i);
            _readTab = Math.Min(i, _readTabs.Count - 1);
            RebuildTabStrip();   // at once: the next one takes its place, and a double click on the x would close that one too
            await ApplyReadTabAsync(_readTabs[_readTab]);
        }
        if (_readTabs.Count == 1) { _readTabs.Clear(); _readTab = 0; }
        StoreReadTabs(); SaveSettings();
        RebuildTabStrip();
    }

    /// <summary>Puts a tab's look into the reader: translation, side panel, cross references, parallel columns, passage, then the scroll position.</summary>
    async Task ApplyReadTabAsync(ReadTabState s)
    {
        var generation = ++_readTabGeneration;
        _switchingReadTab = true;
        try
        {
            ShowReader();
            // the side panel and the cross references first: the chapter is drawn once, with all of it
            SidePanel.Width = Math.Clamp(s.SideWidth, 300, 760);
            if (s.SideTab >= 0 && s.SideTab < SideTabs.ItemCount && SideTabs.SelectedIndex != s.SideTab) SideTabs.SelectedIndex = s.SideTab;
            if (SideShown != s.SideOpen) SetPanelOpen(s.SideOpen);
            _xrefInText = _settings.XrefInText = s.XrefInText;
            _threadOn = _settings.ThreadGraph = s.ThreadGraph;

            // the translation (its language list too), with the book names of that translation
            if (s.TranslationId != "" && (TranslationBox.SelectedItem as TranslationInfo)?.Id != s.TranslationId && _all.FirstOrDefault(t => t.Id == s.TranslationId) is { } t)
            {
                _quietPickers = true;
                try
                {
                    _pendingTranslation = t.Id;
                    if ((string?)LanguageBox.SelectedItem != t.LanguageName) LanguageBox.SelectedItem = t.LanguageName;
                    FillTranslations();
                }
                finally { _quietPickers = false; }
                await LoadBooksAsync(redraw: false);
                if (generation != _readTabGeneration) return;
            }

            _loading = true;
            try
            {
                _extras.Clear();
                foreach (var column in s.Columns.Take(MaxExtras))
                {
                    if (_all.FirstOrDefault(x => x.Id == column.TranslationId) is not { } ct) continue;
                    if (NewColumn(ct) && column.Book is not null) _extras[^1].Own = (column.Book, Math.Max(1, column.Chapter));
                }
                if (_books.FirstOrDefault(b => b.Id == s.Book) is { } book) { BookBox.SelectedItem = book; ChapterBox.Value = Math.Clamp(s.Chapter, 1, book.NumberOfChapters); }
            }
            finally { _loading = false; }
            TakeTrail(s);
            _byHistory = true;
            try { await ShowChapterAsync(s.Verse, keepScroll: false); }
            finally { if (generation == _readTabGeneration) _byHistory = false; }
            if (generation != _readTabGeneration) return;
            if (s.Scroll >= 0)
            {
                // after the layout: the verses need their height before the offset means the same place again
                PutBack(new(new(s.TopVerse, s.TopPixels, s.TopShare, s.Scroll), []));
            }
        }
        finally { if (generation == _readTabGeneration) _switchingReadTab = false; }
        UpdatePickerLabels();
    }

    /// <summary>The tab of reading tab <paramref name="i"/> in the tab strip (with several of them).</summary>
    Button MakeReadTab(int i)
    {
        var active = i == _readTab && (_settings.SplitView ? Panes.Contains(ReaderPane) : _activeWork is null);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        row.Children.Add(new Icon { Data = Geometry.Parse(ReadIcon), IconSize = 16, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = ReadTabLabel(i), VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Classes = { "wtab" }, Content = row };
        b.Classes.Set("active", active);
        ToolTip.SetTip(b, L("Lese-Reiter: jeder merkt sich Stelle, Übersetzung, Spalten, Seitenleiste und Querverweise."));
        var x = new Button { Classes = { "tool" }, Width = 22, Height = 22, Padding = new(0), Opacity = active ? 1 : 0, IsVisible = active || !AppPlatform.IsMobile, Content = new Icon { Data = Geometry.Parse("M18 6L6 18 M6 6l12 12"), IconSize = 12 } };
        ToolTip.SetTip(x, L("Schließen"));
        if (!active) { b.PointerEntered += (_, _) => x.Opacity = 1; b.PointerExited += (_, _) => x.Opacity = 0; }
        x.Click += (_, e) => { e.Handled = true; _ = CloseReadTabAsync(i); };
        row.Children.Add(x);
        b.ContextRequested += (_, e) =>
        {
            e.Handled = true;
            var menu = new MenuFlyout();
            menu.Items.Add(MenuAction(L("Lese-Reiter verdoppeln"), async () => { await GoToReadTabAsync(i); await NewReadTabAsync(); }));
            menu.Items.Add(MenuAction(L("Schließen"), () => _ = CloseReadTabAsync(i)));
            menu.ShowAt(b);
        };
        // the middle button closes, as in a browser
        b.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Middle) { e.Handled = true; _ = CloseReadTabAsync(i); } };
        b.Click += (_, _) => _ = GoToReadTabAsync(i);
        return b;
    }

    /// <summary>The open reading tab shows its new chapter in the tab strip.</summary>
    void ReadTabPassageChanged()
    {
        if (!SeveralReadTabs || _switchingReadTab) return;
        Dispatcher.UIThread.Post(RebuildTabStrip, DispatcherPriority.Background);
    }
}
