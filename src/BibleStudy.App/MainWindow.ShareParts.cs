using System.IO.Compression;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;
using Microsoft.Data.Sqlite;

namespace BibleStudy.App;

/// <summary>
/// Sharing a part of a vault: one folder with its sub-folders, or only some marks, notes, documents (and folders). The file is a vault export
/// like the whole-vault one (vault.db, settings.json, name.txt, info.txt) with "share.json" next to it, which says what it is. Taking such a file in,
/// the user chooses where it goes: a new folder, a sub-folder of a folder, into a folder that is there, straight into a vault, or a new vault.
/// An older version opens the same file as a vault of its own.
/// </summary>
public partial class MainWindow
{
    // ---- export -----------------------------------------------------------------------------------------------------------

    /// <summary>"Teilen …" for a folder of the explorer (null = everything in the vault, folder by folder).</summary>
    Task ShareFolderAsync(long? folder)
    {
        if (folder is long f) return ShareAsync([f], [], [], [], FolderById(f)?.Name ?? L("Ordner"));
        // the whole explorer: every folder at the top and what lies loose at the top
        var top = ChildFolders(null).Select(x => x.Id).ToList();
        var marks = _vault.GetMarks().Where(m => Known(m.FolderId) is null).Select(m => m.Id).ToList();
        var notes = _vault.GetNotes().Where(n => Known(n.FolderId) is null).Select(n => n.Ref).ToList();
        var docs = _vault.GetDocuments().Where(d => Known(d.FolderId) is null).Select(d => d.Id).ToList();
        return ShareAsync(top, marks, notes, docs, L("Meine Sammlung"));
    }

    /// <summary>"Teilen …" for the chosen rows of the explorer: folders come with everything in them, marks, notes and documents on their own.</summary>
    Task ShareItemsAsync(List<ExItem> items)
    {
        var own = items.Where(i => !Foreign(i)).ToList();
        var folders = own.Where(i => i.Kind == ExKind.Folder).Select(i => i.Id).ToList();
        var marks = own.Where(i => i.Kind == ExKind.Mark).Select(i => i.Id).ToList();
        var notes = own.Where(i => i.Kind == ExKind.Note && i.Ref is not null).Select(i => i.Ref!.Value).ToList();
        var docs = own.Where(i => i.Kind == ExKind.Doc).Select(i => i.Id).ToList();
        var name = folders.Count == 1 && own.Count == 1 ? own[0].Title
            : marks.Count == own.Count ? (marks.Count == 1 ? L("Markierung") : L("{0} Markierungen", marks.Count))
            : L("{0} Einträge", own.Count);
        return ShareAsync(folders, marks, notes, docs, name);
    }

    MenuItem ShareMenuItem(List<ExItem> items)
    {
        var own = items.Where(i => !Foreign(i)).ToList();
        return MenuAction(own.Count > 1 ? L("{0} Einträge teilen …", own.Count) : L("Teilen …"), () => _ = ShareItemsAsync(own), own.Count > 0);
    }

    async Task ShareAsync(List<long> folders, List<long> marks, List<VerseRef> notes, List<long> docs, string name)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"bs_share_{Guid.NewGuid():N}");
        SaveOpenEdits();   // what was typed a moment ago goes along
        try
        {
            Directory.CreateDirectory(dir);
            var package = Path.Combine(dir, "pack.db");
            ShareResult made;
            {
                var pack = new VaultStore(package, name);
                made = _vault.ShareInto(pack, folders, marks, notes, docs);
            }
            if (made.Total == 0 && made.Folders == 0) { Notify(L("Nichts zu teilen"), L("In „{0}“ liegt nichts, das geteilt werden könnte.", name)); return; }
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = L("Zum Teilen speichern"), SuggestedFileName = $"BibleStudy-{SafeFileName(name.Length > 40 ? name[..40] : name)}-{DateTime.Now:yyyyMMdd}.zip",
                FileTypeChoices = [new FilePickerFileType(L("BibleStudy-Datei (ZIP)")) { Patterns = ["*.zip"] }],
            });
            await using var target = await file.SaveTargetAsync();
            if (target?.Path is not { } path) return;
            var kind = folders.Count == 1 && marks.Count + notes.Count + docs.Count == 0 ? ShareManifest.FolderKind : ShareManifest.SelectionKind;
            WriteShareZip(path, package, new ShareManifest(1, kind, name));
            Notify(L("Zum Teilen gespeichert"),
                L("„{0}“: {1} Markierungen, {2} Notizen, {3} Dokumente, {4} Ordner. Wer die Datei bekommt, liest sie in BibleStudy über „Importieren“ ein und wählt, wohin sie kommt.", name, made.Marks, made.Notes, made.Documents, made.Folders),
                good: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException or InvalidDataException) { Notify(L("Export fehlgeschlagen: ") + ex.Message, ""); }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a temporary folder */ }
        }
    }

    void WriteShareZip(string path, string packageDb, ShareManifest manifest)
    {
        if (File.Exists(path)) File.Delete(path);
        SqliteConnection.ClearAllPools();   // the package is written completely before it goes into the file
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        zip.CreateEntryFromFile(packageDb, "vault.db");
        using (var s = new StreamWriter(zip.CreateEntry("settings.json").Open())) s.Write(SharedSettingsJson());
        var utf8 = new System.Text.UTF8Encoding(false);
        using (var n = new StreamWriter(zip.CreateEntry("name.txt").Open(), utf8)) n.Write(manifest.Name);
        using (var m = new StreamWriter(zip.CreateEntry(ShareManifest.Entry).Open(), utf8)) m.Write(manifest.ToJson());
        using var info = new StreamWriter(zip.CreateEntry("info.txt").Open(), utf8);
        info.Write(L("BibleStudy: „{0}“ zum Teilen, exportiert {1:yyyy-MM-dd HH:mm}", manifest.Name, DateTime.Now));
    }

    // ---- import -----------------------------------------------------------------------------------------------------------

    /// <summary>The manifest of a share file; null for an ordinary vault export (or no ZIP at all).</summary>
    static ShareManifest? ShareManifestOf(string path)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            if (zip.GetEntry(ShareManifest.Entry) is not { } e || zip.GetEntry("vault.db") is null) return null;
            using var r = new StreamReader(e.Open());
            return ShareManifest.Parse(r.ReadToEnd());
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>"Geteilte Datei importieren …" in the explorer: the file is chosen, then where it goes (<paramref name="hint"/>: the folder that is open or was clicked).</summary>
    async Task PickShareFileAsync(long? hint)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = L("Geteilte Datei importieren"), AllowMultiple = false, FileTypeFilter = [new FilePickerFileType(L("BibleStudy-Datei (ZIP)")) { Patterns = ["*.zip"] }],
        });
        if (files.Count == 0 || await files[0].LocalPathAsync() is not { } path) return;
        if (ShareManifestOf(path) is { } manifest) { await ImportShareAsync(path, manifest, hint); return; }
        // a whole vault: the usual import of a vault
        (string Text, bool IsGuestWork, bool SameName) look;
        try { look = ImportPreview(path); }
        catch (Exception ex) { Notify(L("Import fehlgeschlagen: ") + NetError.Describe(ex), ""); return; }   // a damaged file, or no ZIP at all: without a word nothing happened
        if (await AskAsync(L("Vault importieren"), L("Diese Datei enthält einen ganzen Vault, keinen geteilten Ordner. Als eigenen Vault importieren?") + "\n\n" + look.Text, L("Importieren"), L("Abbrechen")) == 0)
        {
            await ImportFromPathAsync(path, false);
            if (_exBuilt) ExNote(BackupInfo.Text ?? "", false);   // the result stands in the settings, which are not open here
        }
    }

    enum ShareTarget { NewFolder, SubFolder, IntoFolder, VaultTop }

    /// <summary>Asks where the content of the share file goes and takes it in there.</summary>
    internal async Task ImportShareAsync(string path, ShareManifest manifest, long? hint = null)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"bs_take_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(dir);
            var db = Path.Combine(dir, "pack.db");
            string? colors = null;
            using (var zip = ZipFile.OpenRead(path))
            {
                (zip.GetEntry("vault.db") ?? throw new InvalidDataException(L("Die Datei enthält keinen Vault (vault.db)."))).ExtractToFile(db);
                if (zip.GetEntry("settings.json") is { } st) { using var sr = new StreamReader(st.Open()); colors = sr.ReadToEnd(); }
            }
            var pack = new VaultStore(db, manifest.Name);
            var sum = pack.Summary();
            var nFolders = pack.GetFolders().Count;
            var choice = await AskShareTargetAsync(manifest, sum, nFolders, hint);
            if (choice is not var (vaultName, newVault, where, folder, name)) return;

            string targetName;
            if (newVault)
            {
                targetName = FreeVaultName(MarkLogic.IsValidVaultName(name) ? name : L("Import {0:yyyy-MM-dd HH-mm}", DateTime.Now));
                var file = Path.Combine(_root, "vaults", targetName, "vault.db");
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await SwitchVaultAsync(_vault.Name);   // what is open is saved first
                var fresh = new VaultStore(file, targetName);
                fresh.TakeShare(pack, null);
                SqliteConnection.ClearAllPools();
                TakeColorNames(colors);
                await SwitchVaultAsync(targetName);
                Notify(L("Importiert"), L("„{0}“ ist jetzt der neue Vault „{1}“.", manifest.Name, targetName), good: true);
                return;
            }

            targetName = vaultName;
            if (targetName != _vault.Name) await SwitchVaultAsync(targetName);   // the import is seen where it went
            else SaveOpenEdits();   // the text being written is merged with what comes in, not written over it
            var store = _vault;
            long? into = folder;
            switch (where)
            {
                case ShareTarget.NewFolder or ShareTarget.SubFolder:
                    var parent = where == ShareTarget.SubFolder ? folder : null;
                    var taken = store.GetFolders().Where(f => f.ParentId == parent).Select(f => f.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var stem = string.IsNullOrWhiteSpace(name) ? manifest.Name : name.Trim();
                    if (stem.Length == 0) stem = L("Import {0:yyyy-MM-dd HH-mm}", DateTime.Now);
                    var free = stem;
                    for (var n = 2; taken.Contains(free); n++) free = $"{stem} ({n})";
                    into = store.AddFolder(free);
                    if (parent is long p) store.SetFolderParent(into.Value, p);
                    break;
                case ShareTarget.VaultTop: into = null; break;
            }
            var r = store.TakeShare(pack, into);
            TakeColorNames(colors);
            AfterExplorerChange();
            if (_exBuilt) ExNavigate(into);
            LoadChapterMarks(); await RedrawChapterAsync();
            RefreshCells();
            var place = into is long i && store.GetFolders().FirstOrDefault(f => f.Id == i) is { } fo ? L("in den Ordner „{0}“", fo.Name) : L("in den Vault „{0}“", targetName);
            var text = L("{0} Markierungen, {1} Notizen, {2} Dokumente {3}.", r.Marks, r.Notes, r.Documents, place);
            if (r.AlreadyThere > 0) text += " " + L("{0} Einträge waren schon da und wurden nicht doppelt angelegt.", r.AlreadyThere);
            Notify(L("Importiert"), text, good: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException or InvalidDataException) { Notify(L("Import fehlgeschlagen: ") + ex.Message, ""); }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a temporary folder */ }
        }
    }

    /// <summary>The meanings of the colors of the file, where this computer has none for that color (the colors of the marks travel with them).</summary>
    void TakeColorNames(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        try
        {
            if (JsonSerializer.Deserialize<AppSettings>(json) is not { } s) return;
            var changed = false;
            foreach (var (hex, nm) in s.ColorNames.Take(40))
                if (NormalizeHex(hex) is { } key && nm.Trim() is { Length: > 0 } t && !_settings.ColorNames.ContainsKey(key)) { _settings.ColorNames[key] = t.Length > 30 ? t[..30] : t; changed = true; }
            if (changed) SaveSettings();
        }
        catch (JsonException) { /* only the meanings: without them the import is the same */ }
    }

    /// <summary>The settings a vault export takes along (colors and their meanings, two switches); nothing private.</summary>
    string SharedSettingsJson() => JsonSerializer.Serialize(new AppSettings
    {
        CustomColors = _settings.CustomColors, ColorNames = _settings.ColorNames, DefaultColor = _settings.DefaultColor, AutoTagBook = _settings.AutoTagBook,
        AutoMarkRead = _settings.AutoMarkRead, SubMarkColor = _settings.SubMarkColor, CustomSubColors = _settings.CustomSubColors,
    });

    /// <summary>
    /// The question where the share goes: the vault (or a new one), then a new folder at the top, a sub-folder of a folder, into a folder that is
    /// there, or straight into the vault; the name of the new folder or vault. Null when cancelled.
    /// </summary>
    async Task<(string Vault, bool NewVault, ShareTarget Where, long? Folder, string Name)?> AskShareTargetAsync(ShareManifest manifest, VaultSummary sum, int nFolders, long? hint)
    {
        var title = L("„{0}“ importieren", manifest.Name);
        var what = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = (manifest.IsFolder ? L("Ein geteilter Ordner") : L("Geteilte Einträge")) + ": " +
                   L("{0} Markierungen, {1} Notizen, {2} Dokumente", sum.Marks, sum.Notes, sum.Documents) + (nFolders > 0 ? ", " + (manifest.IsFolder ? L("{0} Unterordner", nFolders) : L("{0} Ordner", nFolders)) : "") + ".",
        };
        var vaults = VaultNames().Where(n => !IsGuestVault(n)).ToList();
        var newVaultLabel = L("＋ Neuer Vault");
        var vaultBox = new ComboBox { ItemsSource = vaults.Append(newVaultLabel).ToList(), SelectedItem = _vault.Name, HorizontalAlignment = HorizontalAlignment.Stretch };
        const string group = "shareTarget";
        var rNew = new RadioButton { GroupName = group, Content = L("Als neuer Ordner (oberste Ebene)") };
        var rSub = new RadioButton { GroupName = group, Content = L("Als Unterordner von …") };
        var rInto = new RadioButton { GroupName = group, Content = L("In einen vorhandenen Ordner") };
        var rTop = new RadioButton { GroupName = group, Content = L("Direkt in den Vault, ohne eigenen Ordner") };
        var subBox = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new(28, 0, 0, 4) };
        var intoBox = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new(28, 0, 0, 4) };
        var nameLabel = new TextBlock { Classes = { "caption" } };
        var nameBox = new TextBox { Text = manifest.Name, PlaceholderText = L("Name des Ordners") };
        var hintText = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Text = L("Es wird nichts gelöscht oder überschrieben. Was schon da ist, wird nicht doppelt angelegt; eine Notiz am selben Vers bekommt den neuen Text dazu.") };
        var options = new StackPanel { Spacing = 4, Children = { rNew, rSub, subBox, rInto, intoBox, rTop } };

        List<Folder> folders = [];
        void FillFolders()
        {
            var name = vaultBox.SelectedItem as string;
            var isNew = name == newVaultLabel || name is null;
            try { folders = isNew ? [] : FolderTree(StoreOf(name!).GetFolders()); }
            catch (Exception ex) when (ex is IOException or SqliteException) { folders = []; }
            subBox.ItemsSource = folders; intoBox.ItemsSource = folders;
            var pick = folders.FirstOrDefault(f => f.Id == hint && name == _vault.Name) ?? folders.FirstOrDefault();
            subBox.SelectedItem = pick; intoBox.SelectedItem = pick;
            rSub.IsEnabled = rInto.IsEnabled = folders.Count > 0;
            if (folders.Count == 0 && (rSub.IsChecked == true || rInto.IsChecked == true)) rNew.IsChecked = true;
            options.IsVisible = !isNew;
            Changed();
        }
        void Changed()
        {
            var isNew = vaultBox.SelectedItem as string == newVaultLabel;
            subBox.IsVisible = rSub.IsChecked == true; intoBox.IsVisible = rInto.IsChecked == true;   // only the list of the way chosen
            var named = isNew || rNew.IsChecked == true || rSub.IsChecked == true;
            nameLabel.Text = isNew ? L("Name des neuen Vaults") : L("Name des neuen Ordners");
            nameLabel.IsVisible = nameBox.IsVisible = named;
        }
        // where it goes first: under the folder it was asked from; a folder as a new folder, loose marks straight into the vault
        if (hint is not null) (manifest.IsFolder ? rSub : rInto).IsChecked = true;
        else (manifest.IsFolder ? rNew : rTop).IsChecked = true;
        vaultBox.SelectionChanged += (_, _) => FillFolders();
        foreach (var r in new[] { rNew, rSub, rInto, rTop }) r.IsCheckedChanged += (_, _) => Changed();
        FillFolders();

        var ok = new Button { Content = L("Importieren"), Classes = { "primary" }, Margin = new(6, 0, 0, 0) };
        var cancel = new Button { Content = L("Abbrechen"), Margin = new(6, 0, 0, 0) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 6, 0, 0), Children = { cancel, ok } };
        var form = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                what,
                new TextBlock { Text = L("Vault"), Classes = { "caption" } }, vaultBox,
                options,
                nameLabel, nameBox,
                hintText, buttons,
            },
        };

        var done = new TaskCompletionSource<bool>();
        Window? win = null;
        void Close(bool yes) { done.TrySetResult(yes); if (win is not null) win.Close(); else ShowSheet(null); }
        ok.Click += (_, _) =>
        {
            var isNew = vaultBox.SelectedItem as string == newVaultLabel;
            if (isNew && !MarkLogic.IsValidVaultName((nameBox.Text ?? "").Trim())) { nameBox.Focus(); return; }
            Close(true);
        };
        cancel.Click += (_, _) => Close(false);

        if (IsPhone || AppPlatform.IsMobile)
        {
            ShowSheet(title, form);
            _sheetReturn = () => done.TrySetResult(false);
        }
        else
        {
            form.Margin = new(22);
            form.Children.Insert(0, new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold });
            win = new Window
            {
                Title = title, Width = 480, SizeToContent = SizeToContent.Height, CanResize = false, Background = Res("BsSurface"), Icon = Icon,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = form,
            };
            win.Closed += (_, _) => done.TrySetResult(false);
            win.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) { e.Handled = true; win.Close(); } };
            _ = ShowModalAsync(win);
        }
        if (!await done.Task) return null;

        var vault = vaultBox.SelectedItem as string ?? _vault.Name;
        var nameOut = (nameBox.Text ?? "").Trim();
        if (vault == newVaultLabel) return ("", true, ShareTarget.VaultTop, null, nameOut);
        var where = rSub.IsChecked == true ? ShareTarget.SubFolder : rInto.IsChecked == true ? ShareTarget.IntoFolder : rTop.IsChecked == true ? ShareTarget.VaultTop : ShareTarget.NewFolder;
        var folder = where switch { ShareTarget.SubFolder => (subBox.SelectedItem as Folder)?.Id, ShareTarget.IntoFolder => (intoBox.SelectedItem as Folder)?.Id, _ => null };
        if (where is ShareTarget.SubFolder or ShareTarget.IntoFolder && folder is null) where = ShareTarget.NewFolder;
        return (vault, false, where, folder, nameOut);
    }
}
