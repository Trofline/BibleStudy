using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>Import of Bible files the user owns (private use, stored only locally).</summary>
public partial class MainWindow
{
    /// <summary>Set by automated tests of the window: nothing is opened on the screen of the person who runs them.</summary>
    public static bool NoShell;
    bool _importing;
    string? _lastImportReport, _lastImportReportName, _lastImportId;
    /// <summary>The id of the translation the last import saved (null when it saved nothing).</summary>
    string? _lastSavedImportId;
    ParsedBible? _lastImportBible;

    void InitImport()
    {
        ImportBibleBtn.Click += async (_, _) => await ImportBibleAsync();
        RemoveBibleBtn.Click += async (_, _) => await RemoveImportedAsync();
        ExportBibleTxtBtn.Click += async (_, _) => await ExportTranslationTxtAsync();
        ReimportBtn.Click += async (_, _) => await ReimportAsync(_local.GetOutdated());
        ImportAiBtn.Click += async (_, _) => await CorrectWithAiAsync();
        ImportCheckBtn.Click += (_, _) =>
        {
            if (_lastImportReport is null) return;
            var path = Path.Combine(ExportFolder, _lastImportReportName ?? "import-check.md");
            try { Directory.CreateDirectory(ExportFolder); File.WriteAllText(path, _lastImportReport, new System.Text.UTF8Encoding(false)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ImportBibleInfo.Text = L("Fehler: ") + NetError.Describe(ex); return; }
            ImportBibleInfo.Text = L("Prüfbericht gespeichert: {0}. Gib ihn zusammen mit der Quelldatei an eine KI und lade die korrigierte USFM-Datei wieder hier hinein.", path);
            if (!NoShell) try { Shell.Open(ExportFolder); } catch { }
        };
        _ = RefreshLocalBibleBoxAsync();
    }

    async Task RefreshLocalBibleBoxAsync()
    {
        var mine = await _local.GetTranslationsAsync();
        LocalBibleBox.ItemsSource = mine.ToList();
        if (mine.Count > 0 && LocalBibleBox.SelectedIndex < 0) LocalBibleBox.SelectedIndex = 0;
        ReimportBtn.IsVisible = _local.GetOutdated().Count > 0;
    }

    async Task ImportBibleAsync()
    {
        if (_importing) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = L("Bibeldatei wählen"), AllowMultiple = true,   // a Bible may come as one file for each book
            FileTypeFilter = [new FilePickerFileType(L("Bibeldateien")) { Patterns = ["*.bblx", "*.bbli", "*.mybible", "*.sqlite3", "*.sqlite", "*.db", "*.ont", "*.ot", "*.nt", "*.ini", "*.usfx", "*.jsonl", "*.gz", "*.xml", "*.osis", "*.usx", "*.usfm", "*.sfm", "*.zip", "*.conf", "*.md", "*.markdown", "*.txt", "*.csv", "*.tsv", "*.json", "*.html", "*.htm", "*.xhtml", "*.epub", "*.docx", "*.odt", "*.rtf", "*.fb2", "*.pdf"] }, new FilePickerFileType(L("Alle Dateien")) { Patterns = ["*"] }],
        });
        var paths = new List<string>();
        foreach (var f in files) if (await f.LocalPathAsync() is { } path) paths.Add(path);
        if (paths.Count > 0) await ImportBibleCoreAsync(paths, ImportLangBox.Text?.Trim() ?? "", ConfirmReplaceAsync);
    }

    /// <summary>Imports a Bible file without asking (another program asked for it, see MainWindow.Control).</summary>
    internal Task<string> ImportBibleFromAsync(string path, string language) => ImportBibleCoreAsync([path], language, null);

    /// <summary>Before a Bible that is already here is replaced: what would change. Gives the Bible to save (verses that were unticked keep their old text), null = keep the old one.</summary>
    internal async Task<ParsedBible?> ConfirmReplaceAsync(string id, ParsedBible bible)
    {
        var old = await _local.GetAllVersesAsync(id);
        var diff = await Task.Run(() => ImportDiff.Compare(old, bible));
        if (diff.None) return bible;
        ParsedBible? chosen = null;
        var ticks = new List<(CheckBox Box, ImportDiff.Change Change)>();
        var win = new Window { Title = L("Bibel ersetzen?"), Width = 720, Height = 620, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var list = new StackPanel { Spacing = 10 };
        foreach (var c in diff.Samples)
        {
            var (was, now) = ImportDiff.Focus(c.Old, c.New);
            var tick = new CheckBox { IsChecked = true, Content = new TextBlock { Text = $"{BookName(c.Book)} {Loc.Place(c.Chapter, c.Verse)}", FontWeight = FontWeight.SemiBold } };
            ticks.Add((tick, c));
            var row = new StackPanel { Spacing = 2, Children = { tick } };
            if (c.Old.Length > 0) row.Children.Add(new TextBlock { Text = "− " + was, TextWrapping = TextWrapping.Wrap, Foreground = Res("BsMuted") });
            if (c.New.Length > 0) row.Children.Add(new TextBlock { Text = "+ " + now, TextWrapping = TextWrapping.Wrap });
            list.Children.Add(row);
        }
        var ok = new Button { Content = L("Ersetzen"), Margin = new(8, 0, 0, 0) }; ok.Classes.Add("primary");
        var cancel = new Button { Content = L("Abbrechen"), Margin = new(8, 0, 0, 0) };
        ok.Click += (_, _) => { chosen = ImportDiff.Without(bible, ticks.Where(t => t.Box.IsChecked != true).Select(t => t.Change).ToList()); win.Close(); };
        cancel.Click += (_, _) => win.Close();
        var head = new StackPanel
        {
            Spacing = 6, Margin = new(0, 0, 0, 12),
            Children =
            {
                new TextBlock { Text = L("„{0}“ ersetzen?", bible.Name), FontSize = 18, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = L("{0} Verse geändert, {1} neu, {2} fallen weg.", diff.Changed, diff.Added, diff.Removed) + (diff.Changed + diff.Added + diff.Removed > diff.Samples.Count ? " " + L("Unten stehen die ersten {0}.", diff.Samples.Count) : ""), TextWrapping = TextWrapping.Wrap },
            },
        };
        var buttons = new ButtonRow { HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 12, 0, 0), Children = { ok, cancel } };
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(buttons, Dock.Bottom);
        win.Content = new DockPanel { Margin = new(22), Children = { head, buttons, new ScrollViewer { Content = list } } };
        await ShowModalAsync(win);
        return chosen;
    }

    /// <summary>Imports a Bible file; an already imported translation with the same id is replaced and its search index rebuilt on demand.</summary>
    /// <param name="language">The language the person named; empty = told from the text.</param>
    /// <param name="confirm">Asks before a Bible of this name is replaced; null = no one is there to ask, then the check decides alone.</param>
    async Task<string> ImportBibleCoreAsync(IReadOnlyList<string> paths, string language, Func<string, ParsedBible, Task<ParsedBible?>>? confirm)
    {
        if (_importing) return L("Ein Import läuft bereits.");
        _importing = true; ImportBibleBtn.IsEnabled = false;
        var progress = new Progress<string>(m => ImportBibleInfo.Text = m);
        try
        {
            ImportBibleInfo.Text = L("Datei wird gelesen …");
            string? charset = null; ParsedBible bible; ImportReview review;
            while (true)
            {
                var set = charset;
                bible = await Task.Run(() => BibleImporters.Read(paths, language.Length > 0 ? language : BibleStudy.Core.Loc.Code, progress, set));
                if (bible.Verses.Count == 0) throw new InvalidDataException(L("Keine Verse gefunden."));
                if (language.Length == 0 && bible.DetectedLanguage is { } spoken) bible = bible with { LanguageCode = spoken };
                ImportBibleInfo.Text = L("{0} Verse gelesen, werden geprüft …", bible.Verses.Count);
                var read = bible;
                review = await Task.Run(() => ImportReview.Of(read));
                // the program's own files hold a Bible that was looked at before; everything else is shown first
                if (confirm is null || IsOwnFile(paths[0])) break;
                var answer = await ReviewImportAsync(bible, review, charset);
                if (answer.Bible is { } wished) { bible = wished; break; }
                if (answer.Charset is null && !answer.Again) return ImportBibleInfo.Text = L("Nicht übernommen. Es wurde nichts gespeichert.");
                charset = answer.Charset;
                ImportBibleInfo.Text = L("Datei wird gelesen …");
            }
            var earlier = (await _local.GetTranslationsAsync()).FirstOrDefault(t => t.Name == bible.Name);
            var existed = earlier is not null;
            // no one looks at it now: a text that is worse than the one that is there does not take its place
            if (confirm is null && earlier is not null && review.Result == ImportReview.Verdict.Bad)
                return ImportBibleInfo.Text = L("Nicht ersetzt: „{0}“ bleibt, wie sie war.", bible.Name) + " " + L("Beim neuen Einlesen fiel auf: {0}.", string.Join(", ", review.Points.Where(p => p.Weight == ImportReview.Verdict.Bad).Select(p => p.Title)));
            ImportBibleInfo.Text = L("{0} Verse gelesen, werden gespeichert …", bible.Verses.Count);
            var asRead = bible;
            if (earlier is not null && confirm is not null)
            {
                if (await confirm(earlier.Id, bible) is not { } wanted) return ImportBibleInfo.Text = L("Nicht ersetzt: „{0}“ bleibt, wie sie war.", bible.Name);
                bible = wanted;
            }
            var id = await Task.Run(() => _local.Save(bible, paths[0], new ImportOptions(paths, charset), Reimport.Choices(asRead, bible)));   // a later import reads it the same way
            _lastSavedImportId = id;
            _lan?.NetSoon();   // to the other devices, without waiting for the next start
            if (existed) await RealignMarksAsync(id);   // the text may have moved by a letter: marks keep their words
            _store.ForgetTranslation(id); ForgetTexts(id);   // text changed: rebuild search index and concordance on demand
            await RefreshLocalBibleBoxAsync();
            if (bible.Changes is { Count: > 0 }) await TakeChangesAsync(id, bible, ask: confirm is not null);
            await ReloadTranslationsAsync(id);
            ImportBibleInfo.Text = L("„{0}“ importiert: {1} Verse, {2} Fußnoten. Sie steht jetzt in der Übersetzungsliste ({3}).", bible.Name, bible.Verses.Count, bible.Footnotes.Count, bible.ShortName);
            try
            {
                var check = ImportCheck.Analyze(bible);
                _lastImportReport = ImportCheck.BuildReport(bible, check);
                _lastImportReportName = SafeName(bible.ShortName, "import") + "-import-check.md";
                ImportCheckBtn.IsVisible = true;
                _lastImportBible = bible; _lastImportId = id;
                ImportAiBtn.IsVisible = !AppPlatform.IsMobile && ImportCheck.CorrectionPrompt(bible).Length > 0;
                ImportBibleInfo.Text += " " + (review.Result == ImportReview.Verdict.Good ? L("Die Prüfung fand nichts Auffälliges.") : L("Die Prüfung fand: {0}. Der Bericht für eine KI lässt sich speichern.", string.Join(", ", review.Points.Select(p => p.Title))));
            }
            catch { ImportCheckBtn.IsVisible = false; ImportAiBtn.IsVisible = false; /* the check is a help, never a reason to fail an import */ }
            return ImportBibleInfo.Text;
        }
        catch (Exception ex) { ImportBibleInfo.Text = L("Import fehlgeschlagen: ") + NetError.Describe(ex); return ImportBibleInfo.Text; }
        finally { _importing = false; ImportBibleBtn.IsEnabled = true; }
    }

    static bool IsOwnFile(string path)
    {
        try { return BibleTextFile.IsOwnFormat(File.ReadLines(path).Take(5)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Hands the verses with reading errors to Claude; the answer goes through the same window as any other replacement.</summary>
    async Task CorrectWithAiAsync()
    {
        if (_lastImportBible is not { } bible) return;
        if (_settings.AiEngine == "ollama") { ImportBibleInfo.Text = L("Die Korrektur geht bisher nur mit Claude Code, nicht mit Ollama. Der Prüfbericht lässt sich aber speichern."); return; }
        var exe = ClaudeCli.FindExecutable();
        if (exe is null) { ImportBibleInfo.Text = L("Claude Code wurde nicht gefunden (siehe Einstellungen)."); return; }
        ImportAiBtn.IsEnabled = false;
        try
        {
            ImportBibleInfo.Text = L("Claude korrigiert die auffälligen Verse …");
            var answer = new System.Text.StringBuilder(); string? final = null; string? error = null;
            var workDir = Path.Combine(_root, "ai", "import-check");
            Directory.CreateDirectory(workDir);
            await ClaudeCli.RunAsync(exe, workDir, ImportCheck.CorrectionPrompt(bible), null, "You correct reading errors in Bible texts and answer only in the requested form.", ClaudeCli.WriteMcpConfig(workDir, McpExe),
                string.IsNullOrWhiteSpace(_settings.AiModel) ? null : _settings.AiModel,
                ev => { if (ev is ClaudeTextDelta d) lock (answer) answer.Append(d.Text); else if (ev is ClaudeResult r) { if (r.IsError) error = r.Text; else final = r.Text; } }, CancellationToken.None);
            if (error is not null) { ImportBibleInfo.Text = L("Fehler: ") + error; return; }
            await ApplyAiAnswerAsync(final is { Length: > 0 } ? final : answer.ToString());
        }
        catch (Exception ex) { ImportBibleInfo.Text = L("Fehler: ") + NetError.Describe(ex); }
        finally { ImportAiBtn.IsEnabled = true; }
    }

    /// <summary>Applies an answer of the AI: shown first, saved only when it is accepted; marks keep their words.</summary>
    internal async Task ApplyAiAnswerAsync(string answer)
    {
        if (_lastImportBible is not { } bible || _lastImportId is not { } id) return;
        var (corrected, applied, refused) = ImportCheck.ApplyCorrections(bible, answer);
        if (applied == 0) { ImportBibleInfo.Text = L("Die Antwort enthielt keine brauchbare Korrektur ({0} abgelehnt).", refused); return; }
        if (await ConfirmReplaceAsync(id, corrected) is not { } wanted) { ImportBibleInfo.Text = L("Nicht ersetzt: „{0}“ bleibt, wie sie war.", bible.Name); return; }
        await Task.Run(() =>
        {
            // what was corrected stays corrected when the Bible is read again some day
            var choices = _local.ChoicesOf(id).ToDictionary(c => (c.Book, c.Chapter, c.Verse));
            foreach (var c in Reimport.Choices(bible, wanted)) choices[(c.Book, c.Chapter, c.Verse)] = choices.TryGetValue((c.Book, c.Chapter, c.Verse), out var had) ? c with { Read = had.Read } : c;
            _local.Save(wanted, choices: choices.Values);
        });
        await RealignMarksAsync(id);
        _store.ForgetTranslation(id); ForgetTexts(id);
        _lastImportBible = wanted;
        ImportAiBtn.IsVisible = !AppPlatform.IsMobile && ImportCheck.CorrectionPrompt(wanted).Length > 0;
        await ReloadTranslationsAsync(id);
        ImportBibleInfo.Text = L("{0} Verse korrigiert, {1} Vorschläge abgelehnt, weil sie zu viel geändert hätten.", applied, refused);
    }

    async Task RemoveImportedAsync()
    {
        if (LocalBibleBox.SelectedItem is not TranslationInfo t) return;
        _local.Remove(t.Id);
        _store.ForgetTranslation(t.Id); ForgetTexts(t.Id);   // its search index goes with it
        await RefreshLocalBibleBoxAsync();
        ImportBibleInfo.Text = L("„{0}“ wurde aus der Anwendung entfernt (deine Originaldatei bleibt unberührt).", t.Name);
        await ReloadTranslationsAsync(null);
    }

    /// <summary>Reloads the translation list and optionally switches to one of them.</summary>
    async Task ReloadTranslationsAsync(string? select)
    {
        _all = Named(await _provider.GetTranslationsAsync());
        _langs = _all.Select(x => x.LanguageName).Where(l => l != "").Distinct().Order().ToList();
        var target = _all.FirstOrDefault(x => x.Id == (select ?? (TranslationBox.SelectedItem as TranslationInfo)?.Id)) ?? _all.FirstOrDefault(x => x.Id == "eng_kjv");
        if (target is null) return;
        // the lists are rebuilt without the boxes reacting at every step (each step started a load of its own, and a slow one could finish last
        // and leave the book list of a half-built state: after renaming or importing only a few books were there until one switched away and back)
        _quietPickers = true;
        try
        {
            LanguageBox.ItemsSource = _langs;
            LanguageBox.SelectedItem = target.LanguageName;
            _pendingTranslation = target.Id;
            FillTranslations();
        }
        finally { _quietPickers = false; }
        UpdatePickerLabels();
        await LoadBooksAsync();
    }
}
