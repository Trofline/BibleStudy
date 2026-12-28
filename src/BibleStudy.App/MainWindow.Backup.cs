using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>Scheduled backups: while the program runs it checks hourly whether a backup is due and writes a ZIP of all data into the chosen folder.</summary>
public partial class MainWindow
{
    const int AutoBackupsKept = 10;
    /// <summary>The backups made before an update: each is a full copy (60 MB and more), one per update, so only the newest few stay.</summary>
    const int UpdateBackupsKept = 3;
    bool _backingUp;

    string BackupFolder => Environment.GetEnvironmentVariable("BIBLESTUDY_BACKUPDIR") is { Length: > 0 } t ? t   // automated tests: never the real folder
        : _settings.BackupFolder is { Length: > 0 } f ? f : AppPaths.BackupDir;

    static TimeSpan Interval(string schedule) => schedule switch { "daily" => TimeSpan.FromDays(1), "weekly" => TimeSpan.FromDays(7), "monthly" => TimeSpan.FromDays(30), _ => TimeSpan.Zero };

    void InitBackup()
    {
        foreach (var item in BackupScheduleBox.Items.OfType<ComboBoxItem>())
            if ((string?)item.Tag == _settings.BackupSchedule) BackupScheduleBox.SelectedItem = item;
        if (BackupScheduleBox.SelectedItem is null) BackupScheduleBox.SelectedIndex = 0;
        BackupScheduleBox.SelectionChanged += (_, _) =>
        {
            if ((BackupScheduleBox.SelectedItem as ComboBoxItem)?.Tag is not string code) return;
            _settings.BackupSchedule = code; SaveSettings();
            ShowBackupState();
            if (code != "off") _ = AutoBackupIfDueAsync();
        };
        BackupFolderBtn.Click += async (_, _) =>
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = L("Sicherungsordner wählen …") });
            if (folders.Count == 0) return;
        if (folders[0].LocalPath() is not { } p) { StatusText.Text = StorageFiles.NoFolderHere; return; }
            _settings.BackupFolder = p; SaveSettings(); ShowBackupState();
        };
        BackupSyncBtn.Click += (_, _) => ShowSyncthingMenu();
        BackupNowBtn.Click += async (_, _) => await RunBackupAsync(manual: true);
        BackupCleanupBtn.Click += async (_, _) => await ShowBackupCleanupAsync();
        // in the browser there is neither a folder nor a backup by itself: only the one that is downloaded
        if (OperatingSystem.IsBrowser()) BackupScheduleBox.IsVisible = BackupFolderText.IsVisible = BackupFolderBtn.IsVisible = BackupSyncBtn.IsVisible = BackupCleanupBtn.IsVisible = false;
        ShowBackupState();
        // a while after the start (the reader comes first), then every hour
        DispatcherTimer.RunOnce(async () => await AutoBackupIfDueAsync(), TimeSpan.FromSeconds(25));
        // the backups before updates piled up in the documents folder (one per update, never removed): the old ones go
        _ = Task.Run(() => { PruneUpdateBackups(AppPaths.BackupDir); if (BackupFolder != AppPaths.BackupDir) PruneUpdateBackups(BackupFolder); });
        var timer = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        timer.Tick += async (_, _) => await AutoBackupIfDueAsync();
        timer.Start();
    }

    /// <summary>The folders of a Syncthing on this computer: a click puts the backups in a sub-folder there, Syncthing then carries them to the other devices.</summary>
    void ShowSyncthingMenu()
    {
        var folders = SyncFolders.Find();
        var menu = new MenuFlyout();
        if (folders.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = L("Kein Syncthing gefunden. Installiere es von syncthing.net, lege einen Ordner an und wähle ihn dann hier."), IsEnabled = false });
            var open = new MenuItem { Header = L("syncthing.net öffnen") };
            open.Click += (_, _) => OpenUrl("https://syncthing.net");
            menu.Items.Add(open);
        }
        foreach (var f in folders)
        {
            var folder = f;
            var item = new MenuItem { Header = $"{folder.Label}  ({folder.Path})" };
            item.Click += (_, _) =>
            {
                try
                {
                    var target = Path.Combine(folder.Path, "BibleStudy-Sicherungen");
                    Directory.CreateDirectory(target);
                    _settings.BackupFolder = target; SaveSettings(); ShowBackupState();
                    StatusText.Text = L("Sicherungen gehen jetzt nach: {0}", target);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { StatusText.Text = L("Der Ordner ist nicht beschreibbar: {0}", NetError.Describe(ex)); }
            };
            menu.Items.Add(item);
        }
        menu.ShowAt(BackupSyncBtn);
    }

    void ShowBackupState()
    {
        BackupFolderText.Text = L("Sicherungsordner: {0}", BackupFolder);
        AutoBackupInfo.Text = DateTime.TryParse(_settings.LastAutoBackup, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var last) ? L("Letzte Sicherung: {0:g}", last) : L("Noch keine Sicherung gemacht.");
    }

    async Task AutoBackupIfDueAsync()
    {
        var every = Interval(_settings.BackupSchedule);
        if (every == TimeSpan.Zero || OperatingSystem.IsBrowser()) return;   // (a page has no folder a copy would be safe in: there a backup is a download)
        if (DateTime.TryParse(_settings.LastAutoBackup, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var last) && DateTime.Now - last < every) return;
        await RunBackupAsync(manual: false);
    }

    async Task RunBackupAsync(bool manual)
    {
        if (_backingUp) return;
        _backingUp = true;
        BackupNowBtn.IsEnabled = false;
        AutoBackupInfo.Text = L("Sichere deine Daten …");
        if (manual) SaveOpenEdits();   // what was typed a moment ago belongs into the backup too
        try
        {
            var folder = BackupFolder;
            // only automatic backups are thinned out later; one made by hand is kept
            var path = await Task.Run(() => BackupData(manual ? "Manuell" : "Auto", folder));
            _settings.LastAutoBackup = DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture); SaveSettings();
            await Task.Run(() => PruneAutoBackups(folder));
            ShowBackupState();
            if (manual && OperatingSystem.IsBrowser()) Shell.Open(path);
            else if (manual) AutoBackupInfo.Text += "  " + path;
            else StatusText.Text = L("Automatische Sicherung gespeichert: {0}", path);
        }
        catch (Exception ex)
        {
            AutoBackupInfo.Text = L("Sicherung fehlgeschlagen") + ": " + NetError.Describe(ex);
            // an automatic backup that fails (the folder on a stick that is not there) must not fail unseen for months
            if (!manual) ShowUndoToast(L("Automatische Sicherung fehlgeschlagen: {0}", NetError.Describe(ex)), () => { OpenWork(NavGroups.First(g => g.Name == "Mehr"), SettingsTab); return Task.CompletedTask; }, L("Einstellungen"));
        }
        finally { _backingUp = false; BackupNowBtn.IsEnabled = true; }
    }

    /// <summary>Only the newest automatic backups stay; manual ones and the ones made before updates are never touched.</summary>
    static void PruneAutoBackups(string folder)
    {
        var old = new DirectoryInfo(folder).EnumerateFiles("BibleStudy-Daten-Auto-*.zip").OrderByDescending(f => f.LastWriteTimeUtc).Skip(AutoBackupsKept);
        foreach (var f in old) { try { f.Delete(); } catch { /* in use: next time */ } }
    }

    /// <summary>Of the backups made before updates only the newest <see cref="UpdateBackupsKept"/> stay (manual ones and those before deleting a vault are never touched).</summary>
    static void PruneUpdateBackups(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            var old = new DirectoryInfo(folder).EnumerateFiles("BibleStudy-Daten-vor-Update-*.zip").OrderByDescending(f => f.LastWriteTimeUtc).Skip(UpdateBackupsKept).ToList();
            foreach (var f in old) { try { f.Delete(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* in use: next time */ } }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
