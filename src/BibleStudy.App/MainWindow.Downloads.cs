using BibleStudy.Core.Collab.Media;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;
using BibleStudy.Core.Search.Meaning;

namespace BibleStudy.App;

/// <summary>
/// The download manager (in the settings): everything that is otherwise loaded the first time it is needed – texts, dictionaries, grammar data,
/// cross references, voices. A tick means "is on this computer": ticking loads it, unticking removes it again. Whoever does it once at the start
/// does not wait while working later.
/// </summary>
public partial class MainWindow
{
    /// <summary>One part of the manager. <paramref name="Installed"/> says whether it is on the computer, <paramref name="Remove"/> takes it away again (null: not possible from here).</summary>
    /// <paramref name="SizeMb"/> is about what it takes on the device (measured); <paramref name="OnlyOnRequest"/>: "Select all" leaves it out on a phone (big, for few).
    /// <paramref name="Basic"/>: part of the basic equipment the program loads by itself in the background (cross references, dictionaries, original
    /// text, FFmpeg on Windows), see MainWindow.AutoResources.cs; on a phone what is <paramref name="OnlyOnRequest"/> stays out of it.
    /// <paramref name="First"/>: loaded before everything else (what one reads and searches in from the first minute).
    sealed record DownloadItem(string Label, string Note, Func<IProgress<string>, CancellationToken, Task> Run, string Group, Func<bool> Installed, Action? Remove, int SizeMb = 0, bool OnlyOnRequest = false, bool Basic = false, bool First = false);

    /// <summary>"12 MB" or "1.3 GB".</summary>
    static string MbText(double mb) => SizeText((long)(mb * 1048576));

    /// <summary>The free space where the program keeps its data, in MB; null when the system does not say.</summary>
    double? FreeMb()
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(_root))!).AvailableFreeSpace / 1048576.0; }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    string CacheDir(params string[] parts) => Path.Combine([_root, "cache", .. parts]);

    static bool HasFiles(string dir) => Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any();

    /// <summary>Every one of these files is there: a download that broke off after the first of two, or left half a file behind, does not count as loaded.</summary>
    static bool HasAll(string dir, params string[] files) => files.All(f => File.Exists(Path.Combine(dir, f)));

    static int CountFiles(string dir, Func<string, bool> match) => Directory.Exists(dir) ? Directory.EnumerateFiles(dir).Count(f => match(Path.GetFileName(f))) : 0;

    static void DeleteDir(string dir) { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    static void DeleteFiles(string dir, Func<string, bool> match)
    {
        try { if (Directory.Exists(dir)) foreach (var f in Directory.EnumerateFiles(dir).Where(f => match(Path.GetFileName(f)))) File.Delete(f); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    const string OfflineMarker = ".offline-complete";

    List<DownloadItem> DownloadItems()
    {
        var items = new List<DownloadItem>();
        var group = L("Texte");

        // a translation counts as loaded when all its chapters were fetched (a marker file says so) or nearly all of them are in the cache
        bool Loaded(TranslationInfo t) => File.Exists(Path.Combine(CacheDir("api", t.Id), OfflineMarker)) || CachedChapters(t.Id) >= 1100;
        DownloadItem Translation(TranslationInfo t, string label, string note, bool chosen = false) => new(label, note, (p, ct) => Chapters(t, p, ct), group, () => Loaded(t), () => DeleteDir(CacheDir("api", t.Id)), 12, Basic: chosen, First: chosen);

        if (TranslationBox.SelectedItem is TranslationInfo cur && !PluginOwns(cur))
            items.Add(Translation(cur, L("Gewählte Übersetzung: {0}", cur.Name), L("Alle Kapitel, danach lesbar ohne Netz."), chosen: true));
        if (TranslationBox.SelectedItem is TranslationInfo searched && !BibleStudy.Core.Plugins.PluginBibleProvider.Owns(searched.Id))
            items.Add(new(L("Suche in: {0}", searched.Name), L("Einmal vorbereitet, dann kommt die erste Suche sofort."), (p, ct) => PrepareSearchAsync(searched, p, ct), group, () => SearchPrepared(searched), null, 6, Basic: true, First: true));
        var wanted = LanguageNames.GetValueOrDefault(Loc.Code, "English");
        foreach (var t in _all.Where(x => x.LanguageName == wanted && x.Id != (TranslationBox.SelectedItem as TranslationInfo)?.Id && !PluginOwns(x)))
            items.Add(Translation(t, t.Name, L("Dauert länger und braucht mehr Platz.")));
        var xrefDir = CacheDir("api", "d", "open-cross-ref");
        items.Add(new(L("Querverweise"), L("Für Graphen und die Vers-Übersicht."), async (p, ct) =>
        {
            p.Report(L("wird geladen …"));
            await BuildGraphAsync(p);
        }, group, CrossRefDataCached, () => DeleteDir(xrefDir), 27, Basic: true));

        // the places of every chapter, the lists of people, places and events, and the base map
        var theo = CacheDir("api", "d", "theographic"); var map = CacheDir("map");
        items.Add(new(L("Personen, Orte und Karte"), L("Für Landkarte, Lexikon und Stammbaum."), (p, ct) => Task.Run(async () =>
        {
            await _hello.DownloadDatasetAsync("theographic", Steps(p), ct);
            await _hello.GetLexiconIndexAsync(ct);
            await WorldMap.LoadAsync(_http, CacheDir(), ct);
            MarkComplete(theo);
        }, ct), group, () => File.Exists(Path.Combine(theo, OfflineMarker)) && HasFiles(map), () => { DeleteDir(theo); DeleteDir(map); }, 11, Basic: true));

        group = L("Wörterbücher und Grundtext");
        var inter = CacheDir("api", "d", "bsb-interlinear");
        items.Add(new(L("Grundtext Wort für Wort"), L("Hebräisch und Griechisch zu jedem Vers."), (p, ct) => Task.Run(async () =>
        {
            await _hello.DownloadDatasetAsync("bsb-interlinear", Steps(p), ct);
            MarkComplete(inter);
        }, ct), group, () => File.Exists(Path.Combine(inter, OfflineMarker)), () => DeleteDir(inter), 97, Basic: true));
        var strongs = CacheDir("strongs"); var step = CacheDir("step"); var bdb = CacheDir("bdb"); var lsj = CacheDir("lsj"); var tagnt = CacheDir("tagnt"); var macula = CacheDir("macula");
        items.Add(new(L("Strong-Wörterbuch"), "", async (p, ct) => { await _strongs.LookupAsync("G1", ct); await _strongs.LookupAsync("H1", ct); }, group, () => HasAll(strongs, "greek.js", "hebrew.js"), () => DeleteDir(strongs), 3, Basic: true));
        items.Add(new(L("Kurzlexikon (STEPBible)"), "", async (p, ct) => { await _step.LookupAsync("G1", ct); await _step.LookupAsync("H1", ct); }, group, () => HasAll(step, "greek.txt", "hebrew.txt"), () => DeleteDir(step), 8, Basic: true));
        items.Add(new(L("BDB-Lexikon (Hebräisch)"), "", async (p, ct) => { _bdb ??= new BdbLexicon(_http, CacheDir()); await _bdb.DownloadAsync(ct); }, group, () => HasAll(bdb, BdbLexicon.Files), () => DeleteDir(bdb), 5, Basic: true));
        items.Add(new(L("LSJ-Lexikon (Griechisch)"), "", async (p, ct) => { _lsj ??= new GreekLsj(_http, CacheDir()); await _lsj.DownloadAsync(ct); }, group, () => HasAll(lsj, "tflsj.txt"), () => DeleteDir(lsj), 24, Basic: true));
        items.Add(new(L("Textkritik (Neues Testament)"), "", async (p, ct) =>
        {
            _variants ??= new TextVariants(_http, CacheDir());
            await _variants.DownloadAsync(ct);
        }, group, () => HasAll(tagnt, "mat-jhn.txt", "act-rev.txt"), () => DeleteDir(tagnt), 29, Basic: true));
        items.Add(new(L("Syntax und Morphologie (Griechisch)"), L("Für Syntaxbaum, Satzdiagramm, Grammatiksuche."), async (p, ct) =>
        {
            await _syntax.DownloadGreekAsync(Steps(p), ct);
        }, group, () => CountFiles(macula, n => n.EndsWith(".xml") && !n.Contains("lowfat")) >= 27, () => DeleteFiles(macula, n => n.EndsWith(".xml") && !n.Contains("lowfat")), 98, Basic: true));
        items.Add(new(L("Syntax und Morphologie (Hebräisch)"), _phone ? L("Für Syntaxbaum, Satzdiagramm, Grammatiksuche im Alten Testament. Sehr groß: nur laden, wenn du es brauchst.") : L("Für Syntaxbaum, Satzdiagramm, Grammatiksuche."), async (p, ct) =>
        {
            await _syntax.DownloadHebrewAsync(Steps(p), ct);
        }, group, () => CountFiles(macula, n => n.Contains("lowfat")) >= 900, () => DeleteFiles(macula, n => n.Contains("lowfat")), 406, OnlyOnRequest: true, Basic: true));

        group = L("Suche");
        items.Add(new(L("Suche in eigenen Worten"), L("Findet Stellen dem Sinn nach, ohne Internet."), EnsureMeaningAsync, group,
            () => MeaningPack.IsReady(_root), () => { ForgetMeaning(); MeaningPack.Remove(_root); }, MeaningSource.SizeMb, Basic: true));

        group = L("Vorlesen");
        if (NaturalVoice.IsAvailable)
            foreach (var v in NaturalVoice.Voices)
            {
                var voice = v;
                items.Add(new($"{LanguageNames.GetValueOrDefault(voice.Language, voice.Language)}: {voice.Name}", voice.License,
                    (p, ct) => NaturalVoice.EnsureAsync(_http, _root, voice, p, ct), group, () => NaturalVoice.IsReady(_root, voice), () => NaturalVoice.Remove(_root, voice), voice.SizeMb));
            }

#if !MOBILE   // Ollama and FFmpeg run on a computer only
        group = L("Kamera und Ton");
        items.Add(new(L("FFmpeg (Kamera beim gemeinsamen Studium)"),
            OperatingSystem.IsWindows() ? L("Freies Programm von ffmpeg.org (Build von gyan.dev, GPL). Wird nur für die Kamera gebraucht; Sprechen geht unter Windows auch ohne.")
                : L("Unter Mac und Linux kommt FFmpeg aus der Paketverwaltung (brew install ffmpeg oder sudo apt install ffmpeg)."),
            (p, ct) => FfmpegDownload.EnsureAsync(_http, _root, p, ct), group,
            () => FfmpegDownload.IsInstalled(_root) || BibleStudy.Core.Collab.Media.Ffmpeg.Find() is not null, () => FfmpegDownload.Remove(_root), FfmpegDownload.SizeMb, OnlyOnRequest: true, Basic: OperatingSystem.IsWindows()));

        group = L("Übersetzen ohne Internet");
        foreach (var (model, note) in new[] { (OllamaClient.SmallModel, L("Schnell und klein, läuft auch auf schwächeren Rechnern, übersetzt einfacher.")), (OllamaClient.LargeModel, L("Beste Übersetzung, braucht rund 10 GB freien Arbeits- oder Grafikspeicher.")) })
        {
            var name = model;
            items.Add(new(L("Lokales KI-Modell „{0}“ (Ollama muss installiert sein)", name), note + " " + L("Entfernen geht nur in Ollama selbst."), async (p, ct) =>
            {
                _ollama ??= new OllamaClient(_http);
                try { await _ollama.PullAsync(name, p, ct); }
                catch (HttpRequestException) { throw new InvalidOperationException(L("Ollama konnte nicht gestartet werden. Ist es von ollama.com installiert?")); }
            }, group, () => false, null, name == OllamaClient.SmallModel ? 2000 : 8100));
        }
#endif
        return items;
    }

    int CachedChapters(string id)
    {
        var dir = CacheDir("api", id);
        return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories).Count(f => !f.EndsWith(".words.json") && Path.GetFileName(f) != "books.json") : 0;
    }

    /// <summary>Translations that are not downloaded: from a plugin or imported by the user (they are on this computer anyway and are not the manager's to remove).</summary>
    static bool PluginOwns(TranslationInfo t) => BibleStudy.Core.Plugins.PluginBibleProvider.Owns(t.Id) || BibleStudy.Core.Import.LocalBibleStore.Owns(t.Id) || BibleStudy.Core.Storage.OwnTranslationStore.Owns(t.Id);

    async Task Chapters(TranslationInfo t, IProgress<string> p, CancellationToken ct)
    {
        var steps = new Progress<(int Done, int Total)>(x => p.Report(L("{0}/{1} Kapitel", x.Done, x.Total)));
        var (expected, loaded) = await Task.Run(async () => ((await _provider.GetBooksAsync(t.Id, ct)).Sum(b => b.NumberOfChapters), (await OfflineDownloader.DownloadAsync(_provider, t.Id, steps, ct)).Count), ct);
        // chapters that did not come (no network) must not count as loaded; a handful may be missing in the source itself
        if (expected - loaded > Math.Max(2, expected / 100))
            throw new IOException(L("{0} von {1} Kapiteln konnten nicht geladen werden. Bitte versuche es noch einmal, wenn die Verbindung steht.", expected - loaded, expected));
        MarkComplete(CacheDir("api", t.Id));
    }

    static void MarkComplete(string dir)
    {
        try { Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, OfflineMarker), ""); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    static Progress<(int Done, int Total)> Steps(IProgress<string> p) => new(x => p.Report($"{x.Done}/{x.Total}"));

    /// <summary>The translation marks its words with Strong's numbers (the files with them lie next to its chapters).</summary>
    bool HasWordTags(TranslationInfo t) => CacheDir("api", t.Id) is var dir && Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*.words.json", SearchOption.AllDirectories).Any();

    bool SearchPrepared(TranslationInfo t) => _store.IsIndexed(t.Id) && (!HasWordTags(t) || _store.IsStrongsIndexed(t.Id));

    /// <summary>What the first search and the first concordance otherwise do while one waits: the index of all words, and of the Strong's numbers where there are any.</summary>
    async Task PrepareSearchAsync(TranslationInfo t, IProgress<string> p, CancellationToken ct)
    {
        if (!_store.IsIndexed(t.Id))
        {
            await Task.Run(async () => _store.Index(t.Id, await _provider.GetAllVersesAsync(t.Id, ct)), ct);
            ForgetTexts(t.Id, numbers: false);
        }
        if (!HasWordTags(t) || _store.IsStrongsIndexed(t.Id)) return;
        if (_building) throw new InvalidOperationException(L("Die Konkordanz wird gerade aufgebaut – bitte kurz warten."));
        _building = true;
        try { var steps = Steps(p); await Task.Run(() => ConcordanceBuilder.BuildAsync(_provider, _store, t.Id, steps, ct), ct); }
        finally { _building = false; }
    }

    void ShowDownloadAll()
    {
        var items = DownloadItems();
        var state = items.Select(i => i.Installed()).ToArray();   // what is on the computer (updated after each round)
        var boxes = new List<(DownloadItem Item, CheckBox Box, TextBlock Status)>();
        var list = new StackPanel { Spacing = 4 };
        string? lastGroup = null;
        string Note(int i)
        {
            var size = items[i].SizeMb > 0 ? L("ca. {0}", MbText(items[i].SizeMb)) : "";
            var text = state[i] ? L("Geladen ✓") : items[i].Note;
            return size.Length == 0 ? text : text.Length == 0 ? size : text + " · " + size;
        }
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Group != lastGroup) { list.Children.Add(new TextBlock { Text = item.Group.ToUpperInvariant(), Classes = { "eyebrow" }, Margin = new(0, 12, 0, 2) }); lastGroup = item.Group; }
            var box = new CheckBox { Content = item.Label, IsChecked = state[i] };
            var status = new TextBlock { Text = Note(i), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(28, 0, 0, 4) };
            list.Children.Add(box); list.Children.Add(status);
            boxes.Add((item, box, status));
        }

        var info = new TextBlock { Text = L("Ein Haken heißt: ist auf diesem Computer. Setze einen Haken und klicke auf „Anwenden“, um etwas zu laden; nimm ihn weg, um es wieder zu entfernen. Alles wird nacheinander erledigt; du kannst weiterarbeiten. Nichts davon ist im Programm eingebaut, es kommt von den Quellen unter „Quellen und Lizenzen“."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        // the basic equipment (cross references, dictionaries, original text, FFmpeg) comes by itself; whoever wants to decide alone switches it off
        var auto = new CheckBox { Content = L("Alles automatisch laden (Übersetzung, Querverweise, Wörterbücher, Grundtext, Karte{0})", OperatingSystem.IsWindows() && !_phone ? ", FFmpeg" : ""), IsChecked = _settings.AutoBasics, Margin = new(0, 0, 0, 4) };
        auto.IsCheckedChanged += (_, _) => { _settings.AutoBasics = auto.IsChecked == true; SaveSettings(); if (_settings.AutoBasics) _ = LoadBasicsAsync(); else _prepStop?.Cancel(); };
        var all = new Button { Content = L("Alles auswählen"), Margin = new(0, 0, 6, 0) };
        var none = new Button { Content = L("Nichts auswählen"), Margin = new(0, 0, 6, 0) };
        var go = new Button { Content = L("Anwenden"), Classes = { "primary" } };
        var cancel = new Button { Content = L("Abbrechen"), IsEnabled = false, Margin = new(0, 0, 6, 0) };
        var summary = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 0) };
        // what the ticks add up to and what is free: before loading everything the phone shows whether it fits
        var sizes = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 0) };
        void ShowSizes()
        {
            double ticked = 0, toLoad = 0;
            for (var i = 0; i < boxes.Count; i++)
                if (boxes[i].Box.IsChecked == true) { ticked += items[i].SizeMb; if (!state[i]) toLoad += items[i].SizeMb; }
            var text = ticked > 0 ? L("Angehakt zusammen: ca. {0}", MbText(ticked)) : L("Nichts angehakt");
            if (toLoad > 0) text += " · " + L("davon noch zu laden: {0}", MbText(toLoad));
            if (FreeMb() is { } free)
            {
                text += " · " + L("frei: {0}", MbText(free));
                if (toLoad > free - 200) text += " · " + L("Zu wenig Platz!");
            }
            sizes.Text = text;
        }
        foreach (var b in boxes) b.Box.IsCheckedChanged += (_, _) => ShowSizes();
        ShowSizes();
        // on a phone "all" leaves out what is very big and needed by few (the Hebrew syntax): it can still be ticked by hand
        all.Click += (_, _) => { foreach (var b in boxes) if (!(_phone && b.Item.OnlyOnRequest)) b.Box.IsChecked = true; };
        none.Click += (_, _) => { foreach (var b in boxes) b.Box.IsChecked = false; };

        // a narrow screen (a phone): two rows of two equal buttons in a grid (a wrap panel laid them on each other on the iPhone)
        Control buttons;
        if (_phone)
        {
            var grid = new Grid { Margin = new(0, 6, 0, 0), ColumnDefinitions = new("*,*"), RowDefinitions = new("Auto,Auto"), ColumnSpacing = 8, RowSpacing = 8 };
            var cells = new (Button B, int Row, int Col)[] { (all, 0, 0), (none, 0, 1), (cancel, 1, 0), (go, 1, 1) };
            foreach (var (b, row, col) in cells)
            {
                b.Margin = default;
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                b.HorizontalContentAlignment = HorizontalAlignment.Center;
                Grid.SetRow(b, row); Grid.SetColumn(b, col);
                grid.Children.Add(b);
            }
            buttons = grid;
        }
        else
        {
            var dock = new DockPanel { Margin = new(0, 6, 0, 0) };
            var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancel, go } };
            DockPanel.SetDock(right, Dock.Right);
            dock.Children.Add(right);
            dock.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { all, none } });
            buttons = dock;
        }

        var root = new DockPanel { Margin = new(20) };
        var head = new StackPanel { Children = { info, auto } };
        DockPanel.SetDock(head, Dock.Top); info.Margin = new(0, 0, 0, 8);
        // the progress line has a row of its own above the buttons: next to them it ran into them
        var bottom = new StackPanel { Children = { sizes, summary, buttons } };
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(head); root.Children.Add(bottom);
        root.Children.Add(new ScrollViewer { Content = list });

        var win = new Window { Title = L("Download-Manager"), Width = 600, Height = 720, MinWidth = 420, MinHeight = 400, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = root };
        CancellationTokenSource? cts = null;
        var running = false;
        cancel.Click += (_, _) => cts?.Cancel();
        win.Closing += (_, _) => cts?.Cancel();

        go.Click += async (_, _) =>
        {
            if (running) return;
            if (_basicsRunning) { summary.Text = L("Es wird gerade alles im Hintergrund geladen. Versuch es gleich noch einmal."); return; }
            var todo = new List<(int Index, bool Load)>();
            for (var i = 0; i < boxes.Count; i++)
            {
                var want = boxes[i].Box.IsChecked == true;
                if (want && !state[i]) todo.Add((i, true));
                else if (!want && state[i] && items[i].Remove is not null) todo.Add((i, false));
                else if (!want && state[i]) boxes[i].Box.IsChecked = true;   // cannot be removed from here: the tick stays
            }
            if (todo.Count == 0) { summary.Text = L("Nichts zu tun."); return; }
            running = _managerBusy = true; go.IsEnabled = all.IsEnabled = none.IsEnabled = false; cancel.IsEnabled = true;
            foreach (var b in boxes) b.Box.IsEnabled = false;
            cts = new CancellationTokenSource();
            int loaded = 0, removed = 0, failed = 0;
            foreach (var (i, load) in todo)
            {
                if (cts.IsCancellationRequested) break;
                var (item, box, status) = boxes[i];
                summary.Text = L("{0} von {1} …", loaded + removed + failed + 1, todo.Count);
                try
                {
                    if (load)
                    {
                        status.Text = L("läuft …");
                        await item.Run(new Progress<string>(m => status.Text = m), cts.Token);
                        loaded++;
                    }
                    else { await Task.Run(item.Remove!); removed++; }
                    state[i] = item.Installed();
                    status.Text = Note(i);
                    box.IsChecked = state[i];
                }
                catch (OperationCanceledException) when (cts.IsCancellationRequested) { status.Text = L("Abgebrochen."); box.IsChecked = state[i]; break; }
                catch (Exception ex) { status.Text = L("Fehler: ") + NetError.Describe(ex); box.IsChecked = state[i]; failed++; }
            }
            summary.Text = (failed == 0 ? "" : L("{0} mit Fehler. ", failed)) + L("{0} geladen, {1} entfernt.", loaded, removed);
            running = _managerBusy = false; cancel.IsEnabled = false; go.IsEnabled = all.IsEnabled = none.IsEnabled = true;
            foreach (var b in boxes) b.Box.IsEnabled = true;
            UpdateOfflineInfo();
            ShowSizes();
        };
        win.Show(this);
    }
}
