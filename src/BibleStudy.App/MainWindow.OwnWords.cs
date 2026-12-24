using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;
using BibleStudy.Core.Search;
using BibleStudy.Core.Search.Meaning;

namespace BibleStudy.App;

/// <summary>
/// The search in one's own words: "God comforts me in the night" finds the verses that say it, also in quite other words. A switch under the
/// search box chooses between it and the search for words. The language model behind it comes once with the basic equipment (MainWindow.AutoResources.cs), or after a click
/// when it is not there yet; the question never leaves the device. In the history and in saved searches such a search begins with ≈.
/// </summary>
public partial class MainWindow
{
    const string OwnWordsMark = "≈";
    const int OwnWordsHits = 100;

    bool _ownWords;
    string? _wordsHint;
    readonly Button _wordsModeBtn = new() { Classes = { "seg" } }, _ownWordsModeBtn = new() { Classes = { "seg" } };
    readonly StackPanel _ownWordsCard = new() { Spacing = 8 };
    readonly List<Control> _wordsOnly = [];
    Border? _ownWordsFrame;
    MeaningSearch? _meaning;
    /// <summary>Which verse of the Bible searched last is which row; made for this very list of verses, so it is made anew when the Bible changed (own translation, new import).</summary>
    (List<CorpusVerse> Corpus, Dictionary<VerseRef, int> Rows)? _meaningRows;
    CancellationTokenSource? _meaningLoad;

    void InitOwnWords()
    {
        _wordsModeBtn.Content = L("Wörter"); _ownWordsModeBtn.Content = L("In eigenen Worten");
        ToolTip.SetTip(_wordsModeBtn, L("Verse finden, in denen genau diese Wörter stehen"));
        ToolTip.SetTip(_ownWordsModeBtn, L("Beschreibe, was du suchst: Gefunden werden Stellen, die es dem Sinn nach sagen, auch mit ganz anderen Wörtern"));
        _wordsModeBtn.Click += async (_, _) => await SwitchSearchModeAsync(false);
        _ownWordsModeBtn.Click += async (_, _) => await SwitchSearchModeAsync(true);
        _ownWordsFrame = new Border { Classes = { "card" }, IsVisible = false, Child = _ownWordsCard };
        if (SearchTopScroll.Content is not StackPanel head) return;
        head.Children.Insert(1, new Border
        {
            Classes = { "segtrack" }, HorizontalAlignment = HorizontalAlignment.Left,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _wordsModeBtn, _ownWordsModeBtn } },
        });
        head.Children.Insert(2, _ownWordsFrame);
        SetOwnWords(false);
    }

    async Task SwitchSearchModeAsync(bool own)
    {
        if (own == _ownWords) return;
        SetOwnWords(own);
        if (string.IsNullOrWhiteSpace(SearchBox.Text)) SearchBox.Focus();
        else await SearchTypedAsync();
    }

    /// <summary>Shows which of the two searches is on; what only concerns single words is gone meanwhile, which leaves more room for the hits.</summary>
    void SetOwnWords(bool own)
    {
        _ownWords = own;
        _wordsModeBtn.Classes.Set("active", !own); _ownWordsModeBtn.Classes.Set("active", own);
        if (own && _wordsOnly.Count == 0)
        {
            foreach (var t in new[] { SearchOptionsBtn, SearchBuilderBtn, SearchHelpBtn }) t.IsChecked = false;
            _wordsOnly.AddRange(new Control?[] { SearchMatchBox.Parent as Control, SearchOptionsBtn, SearchBuilderBtn, SearchHelpBtn, TopicBtn, _searchKeyboardBtn, _calcBtn }.OfType<Control>().Where(c => c.IsVisible));
        }
        foreach (var c in _wordsOnly) c.IsVisible = !own;
        if (!own) _wordsOnly.Clear();
        if (SearchScopeBox.Parent is Control scope) Grid.SetColumnSpan(scope, own ? 2 : 1);   // on a phone it shares its row with the choice that is gone now
        if (!own && _ownWordsFrame is not null) _ownWordsFrame.IsVisible = false;
        if (own) _wordsHint ??= FullHints.TryGetValue(SearchBox, out var full) ? full : SearchBox.PlaceholderText;
        if ((own ? L("z. B. Gott tröstet mich in der Nacht") : _wordsHint) is { } hint)
        {
            SearchBox.PlaceholderText = hint;
            FullHints.AddOrUpdate(SearchBox, hint);
            if (_phone) FitHint(SearchBox);
        }
        if (!own) _wordsHint = null;
    }

    /// <summary>What the user typed is searched the way the switch says. (Searches the program starts itself go to <see cref="SearchAsync"/>.)</summary>
    Task SearchTypedAsync() => _ownWords && SearchBox.Text?.Trim() is { Length: > 0 } text && !text.StartsWith(OwnWordsMark) ? SearchOwnWordsAsync(text) : SearchAsync();

    /// <summary>The search as it is remembered: with the mark in front when it is one in own words.</summary>
    string RememberedQuery() => (SearchBox.Text ?? "").Trim() is { Length: > 0 } q ? _ownWords && !q.StartsWith(OwnWordsMark) ? OwnWordsMark + " " + q : q : "";

    async Task SearchOwnWordsAsync(string text)
    {
        if (_searching || TranslationBox.SelectedItem is not TranslationInfo t) return;
        // a passage is a passage in this search too
        if (PassageParser.Parse(text, out _) is { Count: > 0 }) { await SearchAsync(); return; }
        if (!MeaningPack.IsReady(_root)) { OfferMeaningPack(); return; }
        _ownWordsFrame!.IsVisible = false;
        _searchCount++;
        _searching = true;
        try
        {
            ClearSearchResults();
            var question = ScopeFilter.Extract(text, out var ranges, out var scopeError);
            if (scopeError is not null || question.Trim().Length == 0) { SearchInfo.Text = scopeError ?? L("Beschreibe in ein paar Worten, was du suchst."); SearchList.ItemsSource = null; _hits = []; return; }
            ShowSearchSkeleton(true);
            var corpus = await CorpusForAsync(t);
            _meaning ??= await Task.Run(() => new MeaningSearch(MeaningPack.Load(MeaningPack.FilePath(_root))));
            var meaning = _meaning;
            if (_meaningRows is not { } known || known.Corpus != corpus) _meaningRows = known = (corpus, await Task.Run(() => meaning.Match(corpus.Select(c => c.Ref))));

            _currentBookForSearch = _curBook;
            var scope = SearchScopeBox.SelectedIndex is var si and > 0 && si < Scopes.Length ? Scopes[si].Match : null;
            var books = scope is null ? null : _books.Select(b => b.Id).Where(scope).ToHashSet();
            var searched = corpus;
            if (IsJesusScope(SearchScopeBox.SelectedIndex))
            {
                searched = await JesusCorpusAsync(t) ?? [];
                if (searched.Count == 0) { SearchInfo.Text = L("Diese Übersetzung kennzeichnet die Worte Jesu nicht (Rotdruck). Wähle eine andere, z. B. eine englische oder die Schlachter."); SearchList.ItemsSource = null; _hits = []; return; }
            }
            var found = await Task.Run(() =>
            {
                var verses = new Dictionary<VerseRef, string>();
                foreach (var c in searched) if ((books is null || books.Contains(c.Ref.Book)) && (ranges is null || ScopeFilter.Contains(ranges, c.Ref))) verses.TryAdd(c.Ref, c.Text);
                return meaning.Find(question, known.Rows.Where(r => verses.ContainsKey(r.Key)).ToDictionary(), OwnWordsHits).Select(h => new SearchResult(h.Ref, verses[h.Ref], [])).ToList();
            });
            RememberSearch(OwnWordsMark + " " + text);
            _hits = found;
            var refs = found.Select(h => h.Ref).ToHashSet();
            // the other views show these very verses in other translations; there is no word to look for in them
            NoteSearchRun(new("", new SearchOptions(Language: t.Language), null, false, refs.Contains));
            _searchExtra = L("Dem Sinn nach gesucht, die passendsten Stellen zuerst.");
            ShowHits(t);
        }
        catch (InvalidDataException ex)
        {
            // a damaged file: away with it, the next search offers it anew
            ErrorLog.Write(ex);
            ForgetMeaning(); MeaningPack.Remove(_root);
            OfferMeaningPack();
        }
        catch (Exception ex) { SearchInfo.Text = L("Fehler: ") + NetError.Describe(ex); }
        finally { _searching = false; ShowSearchSkeleton(false); }
    }

    Task? _meaningDownload;
    CancellationTokenSource? _meaningDownloadStop;
    readonly List<IProgress<string>> _meaningWaiting = [];

    /// <summary>One download for all who want the file (the basic equipment, the card, the download manager). It stops when nobody waits for it any more.</summary>
    async Task EnsureMeaningAsync(IProgress<string> progress, CancellationToken ct)
    {
        _meaningWaiting.Add(progress);
        try
        {
            if (_meaningDownload is null or { IsCompleted: true } || _meaningDownloadStop is { IsCancellationRequested: true })
            {
                if (_meaningDownload is { IsCompleted: false } stopping) await Task.WhenAny(stopping).WaitAsync(ct);   // it still holds the file
                if (_meaningDownload is null or { IsCompleted: true })
                {
                    _meaningDownloadStop = new CancellationTokenSource();
                    var (all, stop) = (new Progress<string>(m => { foreach (var p in _meaningWaiting.ToArray()) p.Report(m); }), _meaningDownloadStop.Token);
                    _meaningDownload = Task.Run(() => MeaningPack.EnsureAsync(_http, _root, all, stop));   // thousands of small pieces: not on the thread of the window
                }
            }
            await _meaningDownload.WaitAsync(ct);
        }
        finally
        {
            _meaningWaiting.Remove(progress);
            if (_meaningWaiting.Count == 0 && _meaningDownload is { IsCompleted: false }) _meaningDownloadStop?.Cancel();
        }
    }

    void ForgetMeaning() { _meaning = null; _meaningRows = null; }

    /// <summary>The card that says what is downloaded and loads it after a click, then searches at once.</summary>
    void OfferMeaningPack()
    {
        ClearSearchResults();
        SearchInfo.Text = ""; SearchList.ItemsSource = null; _hits = [];
        _ownWordsFrame!.IsVisible = true;
        if (_meaningLoad is not null) return;   // it is being loaded already: the card shows how far
        _ownWordsCard.Children.Clear();
        var info = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Text = L("Dafür wird einmalig ein kleines Sprachmodell geladen (ca. {0}). Danach geht die Suche ohne Internet, und was du eingibst, bleibt auf deinem Gerät.", MbText(MeaningSource.SizeMb)) };
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, IsVisible = false };
        var load = new Button { Content = L("Laden und suchen"), Classes = { "primary" } };
        var cancel = new Button { Content = L("Abbrechen"), IsVisible = false };
        cancel.Click += (_, _) => _meaningLoad?.Cancel();
        load.Click += async (_, _) =>
        {
            if (_meaningLoad is not null) return;
            var cts = _meaningLoad = new CancellationTokenSource();
            load.IsVisible = false; cancel.IsVisible = bar.IsVisible = true; bar.Value = 0;
            var ready = false;
            try
            {
                await EnsureMeaningAsync(new Progress<string>(m => { if (double.TryParse(m.TrimEnd('%', ' '), out var pct)) bar.Value = pct; }), cts.Token);
                ready = true;
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
            catch (Exception ex) { info.Text = L("Das Laden hat nicht geklappt: {0}", NetError.Describe(ex)); }
            finally { _meaningLoad = null; cts.Dispose(); load.IsVisible = true; cancel.IsVisible = bar.IsVisible = false; }
            if (!ready || _exiting) return;
            _ownWordsFrame.IsVisible = false;
            if (_ownWords) await SearchTypedAsync();
        };
        _ownWordsCard.Children.Add(new TextBlock { Text = L("Suchen, wie du es sagen würdest"), FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        _ownWordsCard.Children.Add(info); _ownWordsCard.Children.Add(bar);
        _ownWordsCard.Children.Add(new ButtonRow { Children = { load, cancel } });
        // it is on its way already with the basic equipment: show how far, without a click
        if (_meaningDownload is { IsCompleted: false }) load.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    /// <summary>A sentence that found nothing word by word: one click tries it by its meaning.</summary>
    void SuggestOwnWords(string text)
    {
        if (_hits.Count > 0 || text.Count(c => c == ' ') < 2 || !text.All(c => char.IsLetter(c) || c is ' ' or ',' or '.' or '?' or '!' or '\'' or '’')) return;
        var b = new Button { Content = L("In eigenen Worten suchen"), Classes = { "seg" }, Margin = new(0, 4, 0, 4) };
        ToolTip.SetTip(b, L("Beschreibe, was du suchst: Gefunden werden Stellen, die es dem Sinn nach sagen, auch mit ganz anderen Wörtern"));
        b.Click += async (_, _) => { SearchBox.Text = text; await SwitchSearchModeAsync(true); };
        SearchFormsPanel.Children.Add(b);
    }
}
