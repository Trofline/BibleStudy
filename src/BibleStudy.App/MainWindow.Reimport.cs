using Avalonia.Controls;
using Avalonia.Platform.Storage;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// After an update of the import code: the Bibles the user imported earlier were read by the older code. One yes reads all of them again, from their files and with
/// everything the person had chosen then (<see cref="Reimport"/>); files that are gone are asked for first, so the rest runs by itself. Whatever could not be read again
/// is told, and the program comes back to it at the next start, so no one goes on reading an old copy without knowing.
/// </summary>
public partial class MainWindow
{
    async Task OfferReimportAsync()
    {
        if (_settings.ImportRefreshDeclined >= LocalBibleStore.CurrentImporter) return;
        var old = _local.GetOutdated().Where(o => !o.Tried).ToList();
        if (old.Count == 0) return;
        // another window (notice, update question) is open: wait for it
        for (var i = 0; i < 30 && (OwnedWindows.Count > 0 || SplashWindow.IsShowing); i++) await Task.Delay(2000);
        if (!IsVisible || OwnedWindows.Count > 0) return;   // next start
        var names = string.Join(", ", old.Select(o => "„" + o.Name + "“"));
        void Decline() { _settings.ImportRefreshDeclined = LocalBibleStore.CurrentImporter; SaveSettings(); }
        if (_settings.ImportRefreshAsked >= LocalBibleStore.CurrentImporter)
        {
            // answered before, and these are still left (a file was missing, or the program was closed meanwhile): a reminder is enough
            NotifyMessage(L("Noch nicht aktualisiert"), L("Diese Bibeln sind noch nach der alten Art eingelesen: {0}.", names), L("Aktualisieren"), () => _ = ReimportAsync(old), L("Nicht mehr erinnern"), Decline);
            return;
        }
        var gone = await Task.Run(() => old.Where(o => o.Files.Count == 0 || Locate(o) is null).ToList());
        var places = gone.Count == 0 ? L("Alle Dateien sind noch da, du musst nichts auswählen.") : L("Nicht mehr gefunden wurde die Datei von: {0}. Die wählst du gleich zu Beginn aus.", string.Join(", ", gone.Select(o => "„" + o.Name + "“")))
            + (_syncCfg.Key is null ? "" : " " + L("Ist eine davon auf einem gekoppelten Gerät schon neu eingelesen, kommt sie beim Synchronisieren von selbst; dann kannst du hier „Nein“ wählen."));
        var answer = await AskAsync(L("Importierte Bibeln aktualisieren?"),
            L("BibleStudy liest eigene Bibeldateien jetzt viel genauer ein. Diese Bibeln sind noch nach der alten Art eingelesen: {0}.", names) + "\n\n"
            + L("Mit einem Ja werden alle auf einmal neu eingelesen, so wie du sie damals importiert hast. Name, Sprache, Korrekturen, geänderte Verse, Markierungen und Notizen bleiben. Vorher wird eine Sicherung angelegt, und wäre ein neuer Text schlechter, bleibt der alte.") + "\n\n" + places,
            L("Ja, alle aktualisieren"), L("Nein"));
        if (answer != 0)
        {
            var sure = await AskAsync(L("Wirklich nicht aktualisieren?"),
                L("Dann bleiben die Fehler der alten Art in deinen importierten Bibeln (zum Beispiel fehlende erste Verse, doppelter Text oder Reste von Nummern). Diese Frage kommt nicht wieder; du kannst es jederzeit in den Einstellungen unter „Alte Importe aktualisieren“ nachholen."),
                L("Doch aktualisieren"), L("Ja, so lassen"));
            if (sure == 1) Decline();
            if (sure != 0) return;   // closed without an answer: asked again at the next start
        }
        _settings.ImportRefreshAsked = LocalBibleStore.CurrentImporter; SaveSettings();
        await ReimportAsync(old);
    }

    /// <summary>Reads all of these Bibles again in one go. Returns how many have the better text now.</summary>
    /// <param name="ask">Gives the files of a Bible that are no longer there (null = skip it); left out = the person is asked.</param>
    internal async Task<int> ReimportAsync(List<LocalBibleStore.Outdated> list, Func<LocalBibleStore.Outdated, Task<IReadOnlyList<string>?>>? ask = null)
    {
        if (list.Count == 0) return 0;
        if (_importing) { Notify(L("Ein Import läuft bereits."), ""); return 0; }
        _importing = true; ImportBibleBtn.IsEnabled = ReimportBtn.IsEnabled = false;
        var notes = new List<string>(); var done = 0;
        try
        {
            // first everything that needs the person, then it runs by itself
            var found = new List<(LocalBibleStore.Outdated Bible, IReadOnlyList<string> Files)>();
            foreach (var o in list)
                if ((await Task.Run(() => Locate(o)) ?? await (ask ?? AskForFilesAsync)(o)) is { Count: > 0 } files) found.Add((o, files));
                else notes.Add(L("„{0}“: Die Datei fehlt.", o.Name));
            if (found.Count > 0)
            {
                var label = L("vor dem Neu-Einlesen");
                ImportBibleInfo.Text = L("Sicherung wird angelegt …");
                try { await Task.Run(() => BackupData(label)); } catch (Exception ex) { ErrorLog.Write(ex); /* a backup that fails must not stop the better import; the old text stays until the new one is saved */ }
            }
            Border? card = null;
            foreach (var (o, files) in found)
            {
                var title = L("Bibeln werden aktualisiert"); var step = L("{0} von {1}: {2}", found.FindIndex(f => f.Bible.Id == o.Id) + 1, found.Count, o.Name);
                ImportBibleInfo.Text = step;
                if (card is null || !UpdateNotice(card, title, step)) card = Notify(title, step, stay: TimeSpan.FromMinutes(10));
                if (await RenewBibleAsync(o, files) is { } why) notes.Add(o.Name + ": " + why); else done++;
            }
            if (card is not null) HideNotice(card);
            await RefreshLocalBibleBoxAsync();
            if (done > 0) _lan?.NetSoon();   // to the other devices, without waiting for the next start
            if (done > 0) await ReloadTranslationsAsync(null);   // the page being read stays where it is, with the better text
        }
        catch (Exception ex) { ErrorLog.Write(ex); notes.Add(NetError.Describe(ex)); }
        finally { _importing = false; ImportBibleBtn.IsEnabled = ReimportBtn.IsEnabled = true; }
        var told = L("{0} von {1} Bibeln neu eingelesen.", done, list.Count) + (notes.Count > 0 ? "\n" + string.Join("\n", notes) : "");
        ImportBibleInfo.Text = told;
        if (notes.Count == 0) Notify(L("Importierte Bibeln sind aktuell"), told, good: true, stay: TimeSpan.FromSeconds(12));
        else NotifyMessage(L("Nicht alle Bibeln wurden aktualisiert"), told, L("Einstellungen"), () => OpenWork(NavGroups.First(g => g.Name == "Mehr"), SettingsTab));
        return done;
    }

    /// <summary>One Bible, read again and put in the place of its old copy. Null = done, else why the old text stays.</summary>
    async Task<string?> RenewBibleAsync(LocalBibleStore.Outdated o, IReadOnlyList<string> files)
    {
        try
        {
            var outcome = await Task.Run(() =>
            {
                if (_local.Load(o.Id) is not { } old) return Reimport.Outcome.Fine;   // removed meanwhile
                var fresh = BibleImporters.Read(files, o.Language.Length > 0 ? o.Language : BibleStudy.Core.Loc.Code, null, o.Charset);
                // imports before version 4 did not look at the language: an empty field became the language of the program
                var (result, bible) = Reimport.Combine(old, fresh, _local.ChoicesOf(o.Id), languageWasGuessed: o.Importer < 4 && o.Language == BibleStudy.Core.Loc.Code);
                if (result == Reimport.Outcome.Fine) _local.Renew(o.Id, bible, new ImportOptions(files, o.Charset));
                else if (result != Reimport.Outcome.Other) _local.MarkTried(o.Id);
                return result;
            });
            if (outcome != Reimport.Outcome.Fine)
                return outcome switch
                {
                    Reimport.Outcome.Other => L("In der Datei steht eine andere Bibel. Die alte Fassung bleibt."),
                    Reimport.Outcome.Lost => L("Beim neuen Einlesen würden viele Verse fehlen. Die alte Fassung bleibt."),
                    _ => L("Der neue Text wäre nicht richtig lesbar. Die alte Fassung bleibt."),
                };
            _store.ForgetTranslation(o.Id); ForgetTexts(o.Id);   // rebuilt on demand
            await RealignMarksAsync(o.Id);
            return null;
        }
        catch (Exception ex) { ErrorLog.Write(ex); return NetError.Describe(ex); }
    }

    /// <summary>All files of a Bible where they were, or moved under the same name to one of the usual places; null when one is missing.</summary>
    static IReadOnlyList<string>? Locate(LocalBibleStore.Outdated o)
    {
        var files = new List<string>();
        foreach (var f in o.Files)
            if (File.Exists(f)) files.Add(f);
            else if (ImportFileFinder.Find(f, UsualPlaces()) is { Exact: true } hit) files.Add(hit.Path);
            else return null;
        return files.Count > 0 ? files : null;
    }

    static string[] UsualPlaces()
    {
        static string Known(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        return [Known(Environment.SpecialFolder.MyDocuments), Path.Combine(Known(Environment.SpecialFolder.UserProfile), "Downloads"), Known(Environment.SpecialFolder.DesktopDirectory)];
    }

    /// <summary>Files that are no longer there: a similar name is offered (it could be another Bible), else the person chooses.</summary>
    async Task<IReadOnlyList<string>?> AskForFilesAsync(LocalBibleStore.Outdated o)
    {
        if (o.Files.Count == 1 && await Task.Run(() => ImportFileFinder.Find(o.Files[0], UsualPlaces())) is { } hit
            && await AskAsync(L("Ist das die richtige Datei?"), L("Die Datei von „{0}“ liegt nicht mehr an ihrem Platz. Gefunden wurde diese ähnliche Datei:\n{1}", o.Name, hit.Path), L("Ja, diese Datei"), L("Nein")) == 0) return [hit.Path];
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = L("Datei für „{0}“ wählen (Abbrechen: diese Bibel überspringen)", o.Name), AllowMultiple = true });
        return await picked.LocalPathsAsync();
    }

    /// <summary>After a Bible was read again: marks in it keep their words, also where the text moved (a letter more or less before them).</summary>
    async Task RealignMarksAsync(string translationId, IReadOnlyCollection<VerseRef>? only = null)
    {
        foreach (var name in VaultNames().Where(n => !IsGuestVault(n)))
        {
            VaultStore store;
            try { store = StoreOf(name); } catch { continue; }
            foreach (var m in store.GetMarks().Where(m => m.TranslationId == translationId && !m.WholeVerse && m.EndVerse <= m.Ref.Verse && m.Text.Length > 0 && (only is null || only.Contains(m.Ref))))
            {
                try
                {
                    var chapter = await _provider.GetChapterAsync(translationId, m.Ref.Book, m.Ref.Chapter);
                    if (chapter.Verses.FirstOrDefault(v => v.Number == m.Ref.Verse) is not { } verse) continue;
                    if (MarkLogic.Realign(m.Text, m.Start, MarkLogic.RawText(verse.Segments)) is { } at && (at.Start != m.Start || at.End != m.End)) store.SetMarkRange(m.Id, at.Start, at.End);
                }
                catch { /* one mark that cannot be moved stays where it is */ }
            }
        }
    }
}
