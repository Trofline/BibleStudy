using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// Updates and removal. An update never touches the user's data (it lives outside the program folder), and a backup of the data is
/// made first anyway. Removal always asks whether the work done so far should be kept.
/// </summary>
public partial class MainWindow
{
    Updater? _updater;
    bool _updating;

    static readonly string[] CacheFolders = ["cache", "arc-cache", "tools", ApiKeyStore.Folder];   // what can be loaded again (FFmpeg is in "tools") and the protected API keys do not go into a backup

    void InitUpdate()
    {
        VersionText.Text = L("Version {0} · ", AppPaths.Version) + (AppPaths.IsPortable ? L("Portable (Daten in {0})", AppPaths.Root) : AppPaths.IsStore ? L("Microsoft Store") : AppPaths.IsInstalled ? L("installiert") : L("Entwicklungsversion")) + L(" · Daten: {0}", AppPaths.Root);
        AutoUpdateCheck.IsChecked = _settings.AutoUpdate;
        AutoUpdateCheck.IsCheckedChanged += (_, _) =>
        {
            _settings.AutoUpdate = AutoUpdateCheck.IsChecked == true;
            if (!_settings.AutoUpdate) { _settings.AutoInstallUpdates = false; AutoInstallCheck.IsChecked = false; }   // installing by itself needs the search
            AutoInstallCheck.IsEnabled = _settings.AutoUpdate;
            SaveSettings();
        };
        // installing by itself: only on a computer (a phone installs through its store or SideStore), on until switched off by hand
        AutoInstallCheck.IsVisible = !AppPlatform.IsMobile && !AppPaths.IsStore;
        AutoInstallCheck.IsChecked = _settings.AutoInstallUpdates;
        AutoInstallCheck.IsEnabled = _settings.AutoUpdate;
        AutoInstallCheck.IsCheckedChanged += (_, _) => { _settings.AutoInstallUpdates = AutoInstallCheck.IsChecked == true; _settings.AutoInstallChosen = true; _settings.AutoInstallTried = null; SaveSettings(); };
        // the beta: a computer with updates of its own only (a phone gets its app through its store or SideStore, the Store version through the Store)
        BetaUpdatesCheck.IsVisible = !AppPlatform.IsMobile && !AppPaths.IsStore;
        BetaUpdatesCheck.IsChecked = _settings.BetaUpdates;
        BetaUpdatesCheck.IsCheckedChanged += async (_, _) =>
        {
            _settings.BetaUpdates = BetaUpdatesCheck.IsChecked == true; SaveSettings();
            if (_settings.BetaUpdates) await CheckForUpdateAsync(manual: true);   // the newest beta is offered at once
            else UpdateStatus.Text = L("Beta ausgeschaltet: Du bekommst wieder nur volle Versionen. Die nächste kommt als normales Update.");
        };
        PatchNotesAutoCheck.IsChecked = _settings.ShowPatchNotesAfterUpdate;
        PatchNotesAutoCheck.IsCheckedChanged += (_, _) => { _settings.ShowPatchNotesAfterUpdate = PatchNotesAutoCheck.IsChecked == true; SaveSettings(); };
        SigningWarnCheck.IsVisible = OperatingSystem.IsIOS();
        SigningWarnCheck.IsChecked = _settings.WarnSigningEnds;
        SigningWarnCheck.IsCheckedChanged += (_, _) => { _settings.WarnSigningEnds = SigningWarnCheck.IsChecked == true; SaveSettings(); };
        CheckUpdateBtn.Click += async (_, _) => await CheckForUpdateAsync(manual: true);
        InitLocalUpdate();
        InitRollback();
        RemoveAppBtn.IsVisible = OperatingSystem.IsWindows() && (AppPaths.IsPortable || AppPaths.IsInstalled);
        RemoveAppBtn.Content = AppPaths.IsPortable ? L("Portable-Version entfernen …") : L("Deinstallieren …");
        RemoveAppBtn.Click += async (_, _) => await RemoveProgramAsync();
        RestartBtn.Click += (_, _) => RestartProgram();
        if (AppPaths.IsStore)
        {
            // the Store brings the updates: no search of our own, no switch for it
            AutoUpdateCheck.IsVisible = false; CheckUpdateBtn.IsVisible = false;
            UpdateStatus.Text = L("Updates kommen über den Microsoft Store.");
        }
        // older versions downloaded updates in the background and installed them without asking: nothing waiting is installed any more
        if (_settings.PendingUpdateFile is { } waiting) { try { File.Delete(waiting); } catch (IOException) { } catch (UnauthorizedAccessException) { } _settings.PendingUpdateFile = null; _settings.PendingUpdateVersion = null; SaveSettings(); }
        if (DeltaUpdate.LastFailed(AppPaths.Root) is { } failedUpdate && failedUpdate.Version != AppPaths.Version && Updater.Parse(failedUpdate.Version) > Updater.Parse(AppPaths.Version))
            UpdateStatus.Text = L("Das Update auf {0} hat nicht geklappt, die bisherige Version läuft weiter: {1}", failedUpdate.Version, failedUpdate.Reason);
        InitBackup();
        InitSync();
        InitTour();
        InitPatchNotes();
        InitTopBar();
        InitPhone();
        InitTouchHold();
        InitReadBarFit();
        InitReadingAids();
        InitCommentarySearch();
        InitEasyMode();
        InitAutomation();
        InitOllama();
        InitLanguageImport();
        InitFeedback(); InitSettingsLayout(); InitMac();
        InitPlugins();
        InitNotes(); InitNotePictures(); InitChapterNotes(); InitChapterSwipe();
        InitSources();
        InitHiddenXrefs();
        // once per start, right after the window is up (the check itself runs in the background and never blocks the reader)
        if (_settings.AutoUpdate && !AppPaths.IsStore)
        {
            // installing by itself: before the reader can be used, so no work is begun that the restart would take away
            if (AutoInstallOn && !_settings.TourPending) { ShowUpdateBlocker(L("Suche nach Updates …")); _ = AutoInstallAtStartAsync(); }
            else DispatcherTimer.RunOnce(async () => await CheckForUpdateAsync(manual: false), TimeSpan.FromSeconds(2));
            var again = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
            again.Tick += async (_, _) => await CheckForUpdateAsync(manual: false);
            again.Start();
        }
        if (OperatingSystem.IsIOS() && _settings.WarnSigningEnds) DispatcherTimer.RunOnce(WarnIfSigningEnds, TimeSpan.FromSeconds(8));
    }

    /// <summary>
    /// iPhone: an app installed with SideStore runs for 7 days and is then signed anew (the shortcut does that when SideStore opens). When that
    /// did not happen and less than a day is left, a notice says so, with the button to SideStore; once it ran out the app would not start any more.
    /// </summary>
    void WarnIfSigningEnds()
    {
#if IOS
        try
        {
            var path = Path.Combine(Foundation.NSBundle.MainBundle.BundlePath, "embedded.mobileprovision");
            if (!File.Exists(path)) return;
            // the profile is a signed plist: its text lies readable inside
            var text = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(path));
            var m = System.Text.RegularExpressions.Regex.Match(text, @"<key>ExpirationDate</key>\s*<date>([^<]+)</date>");
            if (!m.Success || !DateTime.TryParse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var ends)) return;
            var left = ends - DateTime.UtcNow;
            if (left > TimeSpan.FromHours(20)) return;
            Notify(L("BibleStudy läuft bald ab"),
                L("Öffne SideStore, damit die App neu signiert wird (oder tippe dort bei BibleStudy auf „Refresh“). Deine Daten bleiben."),
                actionLabel: L("SideStore öffnen"), action: () => _ = OpenSideStoreAsync());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ErrorLog.Write(ex); }
#endif
    }

    // ---- small dialogs -----------------------------------------------------------------------------------------------------

    /// <summary>A modal question with buttons; returns the index of the clicked button (-1 when closed).</summary>
    async Task<int> AskAsync(string title, string text, params string[] buttons)
    {
        var result = -1;
        var win = new Window { Title = title, Width = 520, SizeToContent = SizeToContent.Height, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false };
        var row = new ButtonRow { HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 14, 0, 0) };
        for (var i = 0; i < buttons.Length; i++)
        {
            var k = i;
            var b = new Button { Content = buttons[i], Margin = new(8, 0, 0, 0) };
            if (i == 0) b.Classes.Add("primary");
            // Enter answers only a window with one button: the first of several is sometimes the far-reaching one ("delete")
            if (buttons.Length == 1) b.IsDefault = true;
            b.Click += (_, _) => { result = k; win.Close(); };
            row.Children.Add(b);
        }
        win.Content = new StackPanel { Margin = new(22), Children = { new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, Margin = new(0, 0, 0, 10) }, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, row } };
        win.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) { e.Handled = true; win.Close(); } };   // Esc: no answer, as the ✕ of the window
        await ShowModalAsync(win);
        return result;
    }

    // ---- backup of the user's data -----------------------------------------------------------------------------------------

    /// <summary>Zips the user's data (vaults, settings, local translations; not the re-downloadable caches).</summary>
    static string BackupData(string label, string? folder = null)
    {
        folder ??= AppPaths.BackupDir;
        Directory.CreateDirectory(folder);
        // two backups in the same minute (e.g. one before an update and one by hand) must not collide
        var path = Path.Combine(folder, $"BibleStudy-Daten-{label}-{DateTime.Now:yyyy-MM-dd_HHmmss}.zip");
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(folder, $"BibleStudy-Daten-{label}-{DateTime.Now:yyyy-MM-dd_HHmmss}-{n}.zip");
        var root = AppPaths.Root;
        var backupDir = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        if (Directory.Exists(root))
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(root, file);
                if (CacheFolders.Contains(rel.Split(Path.DirectorySeparatorChar)[0])) continue;
                var parts = rel.Split(Path.DirectorySeparatorChar);
                if (parts.Length > 2 && parts[0] == "vaults" && IsGuestDir(Path.Combine(root, parts[0], parts[1]))) continue;   // guest imports are not backed up
                if (Path.GetFullPath(file).StartsWith(backupDir, StringComparison.OrdinalIgnoreCase)) continue;   // a backup folder inside the data: not the backups themselves
                if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    using var dst = zip.CreateEntry(rel, CompressionLevel.Optimal).Open();
                    if (Path.GetExtension(file).Equals(".db", StringComparison.OrdinalIgnoreCase) && SnapshotDb(file) is { } snapshot)
                    {
                        // a database is copied through SQLite: a plain copy taken while it is being written can be unusable
                        try { using var src = File.OpenRead(snapshot); src.CopyTo(dst); }
                        finally { try { File.Delete(snapshot); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                    }
                    else
                    {
                        // the file may be open right now: read it without asking for exclusive access
                        using var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        src.CopyTo(dst);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ErrorLog.Write(ex); }   // a temporary file that vanished meanwhile, or one that is locked: the rest is still worth a backup
            }
        return path;
    }

    /// <summary>A consistent copy of a SQLite database in a temp file; null when the file is no database (it is then copied as it is).</summary>
    static string? SnapshotDb(string file)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "bs-backup-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using (var src = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = file, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            using (var dst = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = tmp, Pooling = false }.ToString()))
            {
                src.Open(); dst.Open();
                src.BackupDatabase(dst);
            }
            return tmp;
        }
        catch (Microsoft.Data.Sqlite.SqliteException) { try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { } return null; }
    }

    // ---- updating ------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Nothing is installed without the user's say: the check runs by itself (at start and every few hours), a newer version is only offered
    /// in a question ("Install" / "Later"), and only the click on "Install" backs up the data, downloads and installs.
    /// </summary>
    string? _askedUpdate;   // the version that was offered in this run: "Later" is not asked again until the next start

    /// <summary>During the first start (setup and tour) no update is offered by itself: installing it would restart the program in the middle of the setup.</summary>
    bool UpdateMayAsk(bool manual) => manual || !_settings.TourPending;

    async Task CheckForUpdateAsync(bool manual)
    {
        if (AppPaths.IsStore || _updating || !UpdateMayAsk(manual)) return;
        _updater ??= new Updater(_http);
        Updater.ApkMode = OperatingSystem.IsAndroid();   // the phone follows its own releases
        UpdateStatus.Text = L("Suche nach Updates …");
        // on a phone the status line of the settings is out of sight: a search started by hand answers with a notice on top
        var tell = manual && AppPlatform.IsMobile;
        if (tell) Notify(L("Suche nach Updates …"), L("Einen Moment."));
        UpdateInfo? info;
        // the iPhone asks the SideStore source, not the releases: a release is out minutes before SideStore can install it
        try { info = OperatingSystem.IsIOS() ? await _updater.CheckSideStoreAsync(AppPaths.Version) : await _updater.CheckAsync(AppPaths.Version, AppPaths.IsPortable, BetaOn); }
        catch (Exception ex)
        {
            UpdateStatus.Text = manual ? L("Update-Suche nicht möglich: ") + NetError.Describe(ex) : "";
            if (tell) Notify(L("Update-Suche nicht möglich"), NetError.Describe(ex));
            return;
        }
        _settings.LastUpdateCheck = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture); SaveSettings();
        if (info is null)
        {
            UpdateStatus.Text = L("Du hast die neueste Version ({0}).", AppPaths.Version);
            if (tell) Notify(L("Du hast die neueste Version ({0}).", AppPaths.Version), L("Es gibt gerade kein Update."), good: true);
            return;
        }
        UpdateStatus.Text = L("Neue Version {0} verfügbar.", info.Version);

        // a check that runs by itself asks once per version and never while the program sits in the tray
        if (!manual && (_askedUpdate == info.Version || !IsVisible)) return;
        _askedUpdate = info.Version;

        var plan = AppPlatform.IsMobile ? null : await PlanQuickUpdateAsync(info);   // Android: the new app comes from the download page
        var canInstall = plan is not null || (OperatingSystem.IsWindows() && (AppPaths.IsInstalled || AppPaths.IsPortable)) || (OperatingSystem.IsAndroid() && info.DownloadUrl.Length > 0);   // the full package installs itself on Windows only; elsewhere the download page opens
        if (!manual && canInstall && AutoInstallOn && _settings.AutoInstallTried != info.Version)
        {
            // installing by itself, found while working: never now (the restart would take the work away). A quick update is fetched in the
            // background and swapped when the program is closed; a full package waits for the next start, where it is installed before one can work
            if (plan is not null) await InstallUpdateAsync(info, plan, onClose: true);
            else UpdateStatus.Text = L("Version {0} wird beim nächsten Start automatisch installiert.", info.Version);
            return;
        }
        if (!canInstall)
        {
            if (OperatingSystem.IsIOS())
            {
                // iOS lets no app install another by itself: SideStore is opened, the update is one tap there (My Apps → Update)
                // a notice on top with its button, not a question page: it is seen at once and does not block the reader
                UpdateStatus.Text = L("Neue Version {0} verfügbar. Auf dem iPhone kommt sie über SideStore: Öffne SideStore und aktualisiere BibleStudy dort.", info.Version);
                Notify(L("Neue Version {0}", info.Version),
                    L("BibleStudy {0} ist erschienen (du hast {1}). Der Knopf holt die neue Version in SideStore; dort musst du sie nur noch bestätigen.", info.Version, AppPaths.Version),
                    actionLabel: L("In SideStore aktualisieren"), action: () => _ = OpenSideStoreAsync(info.Version));
                return;
            }
            var open = await AskAsync(L("Neue Version {0}", info.Version), L("BibleStudy {0} ist erschienen (du hast {1}). Auf diesem System lädst du das neue Paket selbst herunter. Soll die Download-Seite geöffnet werden?", info.Version, AppPaths.Version), L("Seite öffnen"), L("Später"));
            // a quick release has no packages: the last full release has them
            var downloads = info.DownloadUrl.Length > 0 ? info.PageUrl : $"https://github.com/{Updater.Repo}/releases/latest";
            if (open == 0) { try { Shell.Open(downloads); } catch { /* no browser */ } }
            return;
        }
        var question = L("BibleStudy {0} ist erschienen (du hast {1}). Möchtest du es jetzt installieren?\n\nVorher wird eine Sicherung deiner Daten angelegt, danach startet das Programm neu. Ohne deine Zustimmung wird nichts installiert.", info.Version, AppPaths.Version);
        if (plan is null)
        {
            if (await AskAsync(L("Neue Version {0}", info.Version), question, L("Installieren"), L("Später")) == 0) await InstallUpdateAsync(info);
            return;
        }
        question += "\n\n" + L("Es werden nur die geänderten Dateien geladen ({0:0.0} MB). Du kannst gleich weiterlesen, wo du warst, oder ungestört weiterarbeiten: Dann lädt es im Hintergrund und kommt beim nächsten Schließen drauf.", plan.DownloadBytes / 1048576.0);
        var answer = await AskAsync(L("Neue Version {0}", info.Version), question, L("Jetzt installieren"), L("Beim Schließen installieren"), L("Später"));
        if (answer is 0 or 1) await InstallUpdateAsync(info, plan, onClose: answer == 1);
    }

    /// <summary>Updates also come from the beta release (a computer only, switched on by hand in the settings).</summary>
    bool BetaOn => _settings.BetaUpdates && !AppPlatform.IsMobile && !AppPaths.IsStore;

    /// <summary>Updates are installed without asking (a computer only, switched on by hand in the settings).</summary>
    bool AutoInstallOn => _settings.AutoInstallUpdates && _settings.AutoUpdate && !AppPlatform.IsMobile && !AppPaths.IsStore;

    /// <summary>How long the start waits for the answer of GitHub before the program can be used anyway (no internet, a slow line).</summary>
    static readonly TimeSpan AutoInstallWait = TimeSpan.FromSeconds(8);

    /// <summary>
    /// The automatic update at the start: the program is covered (nothing can be clicked or typed) while it looks for a new version and, when
    /// there is one, backs up the data, installs it and restarts. Without a new version (or without an answer in a few seconds) the cover goes
    /// away and one works as usual. A version whose automatic install did not take is not tried by itself again: the usual question comes.
    /// </summary>
    async Task AutoInstallAtStartAsync()
    {
        UpdateInfo? info = null;
        DeltaPlan? plan = null;
        try
        {
            _updater ??= new Updater(_http);
            Updater.ApkMode = false;
            var check = _updater.CheckAsync(AppPaths.Version, AppPaths.IsPortable, BetaOn);
            if (await Task.WhenAny(check, Task.Delay(AutoInstallWait)) == check) info = await check;
            else _ = check.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);   // answered too late: not used, its error not left unseen
            if (info is not null)
            {
                _settings.LastUpdateCheck = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture); SaveSettings();
                ShowUpdateBlocker(L("Neue Version {0} gefunden …", info.Version));
                plan = await PlanQuickUpdateAsync(info);
            }
        }
        catch (Exception ex) { ErrorLog.Write(ex); info = null; }

        var canInstall = info is not null && (plan is not null || (OperatingSystem.IsWindows() && (AppPaths.IsInstalled || AppPaths.IsPortable)));
        if (info is null || !canInstall || _settings.AutoInstallTried == info.Version)
        {
            HideUpdateBlocker();
            // the usual way: a new version that cannot be installed by itself here (or did not take before) is offered as a question
            if (info is not null) DispatcherTimer.RunOnce(async () => await CheckForUpdateAsync(manual: false), TimeSpan.FromSeconds(2));
            return;
        }

        _settings.AutoInstallTried = info.Version; SaveSettings();
        ShowUpdateBlocker(L("Update auf Version {0} wird installiert …", info.Version));
        await InstallUpdateAsync(info, plan);   // on success the program closes and starts again in the new version
        if (_updating) return;
        HideUpdateBlocker();
        Notify(L("Update nicht installiert"), UpdateStatus.Text ?? "");
    }

    Grid? _updateBlocker;
    TextBlock? _updateBlockerTitle, _updateBlockerDetail;

    /// <summary>A cover over the whole window while the update at the start runs: a card with what happens, and no click or key gets through.</summary>
    void ShowUpdateBlocker(string title)
    {
        if (_updateBlocker is not null) { _updateBlockerTitle!.Text = title; return; }
        if (!EnsureNoticeHost()) return;
        _updateBlockerTitle = new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        _updateBlockerDetail = new TextBlock { FontSize = 13, Opacity = 0.75, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        var note = new TextBlock { Text = L("Automatische Updates sind eingeschaltet. Gleich geht es weiter; deine Daten werden vorher gesichert."), FontSize = 12, Opacity = 0.6, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        var card = new Border
        {
            CornerRadius = new(18), Padding = new(28, 24), BorderThickness = new(1), MaxWidth = 440, Margin = new(24),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            BoxShadow = BoxShadows.Parse("0 10 32 0 #55000000"),
            Child = new StackPanel { Spacing = 12, Children = { _updateBlockerTitle, new ProgressBar { IsIndeterminate = true, Height = 4, MinWidth = 260 }, _updateBlockerDetail, note } },
        };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        // a solid layer: a click anywhere stays on it, and it takes the keyboard focus away from the text fields behind it
        _updateBlocker = new Grid { Background = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), ZIndex = 3000, Focusable = true, Children = { card } };
        _noticeHost!.Children.Add(_updateBlocker);
        _updateBlocker.Focus();
        UpdateStatus.PropertyChanged += MirrorUpdateStatus;
        AddHandler(KeyDownEvent, SwallowWhileUpdating, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(TextInputEvent, SwallowTextWhileUpdating, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    void HideUpdateBlocker()
    {
        if (_updateBlocker is null) return;
        _noticeHost?.Children.Remove(_updateBlocker);
        _updateBlocker = null; _updateBlockerTitle = null; _updateBlockerDetail = null;
        UpdateStatus.PropertyChanged -= MirrorUpdateStatus;
        RemoveHandler(KeyDownEvent, SwallowWhileUpdating);
        RemoveHandler(TextInputEvent, SwallowTextWhileUpdating);
    }

    /// <summary>The steps of the update (backing up, loading with its percent, installing) also show on the cover.</summary>
    void MirrorUpdateStatus(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextBlock.TextProperty && _updateBlockerDetail is not null) _updateBlockerDetail.Text = UpdateStatus.Text;
    }

    void SwallowWhileUpdating(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        // Alt+F4 still closes the program: nothing is lost, the update then simply comes on the next start
        if (e.Key == Avalonia.Input.Key.F4 && e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Alt)) return;
        e.Handled = true;
    }

    void SwallowTextWhileUpdating(object? sender, Avalonia.Input.TextInputEventArgs e) => e.Handled = true;

    /// <summary>
    /// Opens SideStore. With a version, SideStore is asked to install that release's IPA itself (sidestore://install?url=…): the same app with a higher
    /// version is an update, so it only has to be confirmed there. Without one SideStore just opens (to renew the signing).
    /// </summary>
    async Task OpenSideStoreAsync(string? version = null)
    {
        var link = version is { Length: > 0 }
            ? "sidestore://install?url=" + Uri.EscapeDataString($"https://github.com/{Updater.Repo}/releases/download/v{version}/BibleStudy-iOS-{version}.ipa")
            : "sidestore://";
        // straight through UIKit: the launcher of Avalonia asks CanOpenUrl first, which says "no" for another app's scheme, and then nothing happened
        if (OperatingSystem.IsIOS()) { Shell.Open(link); return; }
        try { if (TopLevel.GetTopLevel(this)?.Launcher is { } launcher) await launcher.LaunchUriAsync(new Uri(link)); }
        catch (Exception ex) when (ex is InvalidOperationException or UriFormatException) { ErrorLog.Write(ex); }
    }

    /// <summary>
    /// What a quick update to this version would fetch; null when it is not possible (a release without a list of files, a copy that was not made
    /// from a package, a folder it may not write to, a quick update to this version that already failed). The full package is the way then.
    /// </summary>
    async Task<DeltaPlan?> PlanQuickUpdateAsync(UpdateInfo info)
    {
        if (info.ManifestUrl is not { } url) return null;
        if (DeltaUpdate.LastFailed(AppPaths.Root) is { } failed && failed.Version == info.Version) return null;
        var root = DeltaUpdate.RootOf(AppPaths.ProgramDir);
        if (DeltaUpdate.LoadInstalled(root) is not { } installed || installed.Rid != DeltaUpdate.Rid) return null;
        try
        {
            var target = await _updater!.GetManifestAsync(url);
            if (target.Rid != installed.Rid || target.Version != info.Version) return null;
            // hashing the program files takes a moment: not on the UI thread
            return await Task.Run(() => DeltaUpdate.CanWrite(root) ? DeltaUpdate.CreatePlan(target, installed, root, trustInstalled: OperatingSystem.IsMacOS()) : null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidDataException or IOException or UnauthorizedAccessException) { ErrorLog.Write(ex); return null; }
    }

    /// <param name="localPacks">A test version from a local update file: its own files come from there (<see cref="DeltaUpdate.OpenLocal"/>), and there is no full package to fall back on.</param>
    /// <param name="chosen">A version picked by hand (also an older one): only its own files, never the newest full package instead.</param>
    async Task InstallUpdateAsync(UpdateInfo info, DeltaPlan? plan = null, bool onClose = false, IReadOnlyDictionary<string, string>? localPacks = null, bool chosen = false)
    {
#if ANDROID
        if (info.AssetName.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) { await InstallApkAsync(info); return; }
#endif
        _updating = true;
        try
        {
            UpdateStatus.Text = L("Sichere deine Daten …");
            var backup = await Task.Run(() => { var b = BackupData("vor-Update-" + info.Version); PruneUpdateBackups(AppPaths.BackupDir); return b; });
            UpdateStatus.Text = L("Daten gesichert ({0}). Lade Update …", Path.GetFileName(backup));
            var progress = new Progress<double>(p => UpdateStatus.Text = L("Lade Update … {0:P0}", p));
            if (plan is not null)
            {
                try
                {
                    await DeltaUpdate.DownloadAsync(plan, _http, progress, localPacks: localPacks);
                    if (onClose)
                    {
                        // _updating stays on: no second offer while this one waits. The files are swapped when the program ends (Program.Main)
                        UpdateStatus.Text = L("Version {0} ist bereit und kommt beim nächsten Schließen des Programms drauf.", info.Version);
                        _trayUpdateText = UpdateStatus.Text; UpdateTrayUpdateItem();
                        StatusText.Text = UpdateStatus.Text;
                        return;
                    }
                    UpdateStatus.Text = L("Installiere – das Programm startet gleich neu …");
#if !MOBILE
                    await UpdateWindow.ShowAsync(info.Version, _settings);   // stays on the screen while the program is closed
#endif
                    DeltaUpdate.RequestRestart(DeltaUpdate.RootOf(AppPaths.ProgramDir));
                    CaptureResume();
                    _closeAnimated = true;   // the blink: no goodbye
                    _exiting = true;
                    Close();   // the files are swapped when the program has ended (Program.Main)
                    return;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    ErrorLog.Write(ex);   // nothing of the program has changed yet: on to the full package
                    if (!OperatingSystem.IsWindows() || onClose || localPacks is not null || chosen) throw;   // in the background nothing big is fetched unasked
                }
            }
            if (info.DownloadUrl.Length == 0)
                info = await _updater!.FindFullAsync(AppPaths.Version, AppPaths.IsPortable) ?? throw new InvalidOperationException(L("Für diese Version gibt es kein vollständiges Paket. Lade es bitte von der Download-Seite."));
            var file = await _updater!.DownloadAsync(info, progress);
            UpdateStatus.Text = L("Installiere – das Programm startet gleich neu …");
            _settings.PendingUpdateFile = file; _settings.PendingUpdateVersion = info.Version; SaveSettings();
#if !MOBILE
            UpdateWindow.End();
#endif
            if (!UpdateApply.TryApply(_settings, launch: true)) throw new InvalidOperationException(L("Der Installer konnte nicht gestartet werden."));
#if !MOBILE
            // a small window stays on the screen while the program is closed: the installer brings its own, a portable update shows it from the
            // unpacked new version (an older version, picked by hand, may not know it yet and would open as a whole program)
            if (Updater.Parse(info.Version) > Updater.Parse(AppPaths.Version))
            {
                if (!AppPaths.IsPortable) await UpdateWindow.ShownAsync();
                else if (UpdateApply.StagedProgram is { } staged) await UpdateWindow.ShowAsync(info.Version, _settings, staged);
            }
#endif
            _exiting = true;
            Close();
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex);
            _updating = false;
#if !MOBILE
            UpdateWindow.End();
#endif
            UpdateStatus.Text = L("Update fehlgeschlagen, deine Daten sind unverändert: ") + NetError.Describe(ex);
        }
    }

    /// <summary>Ends the program and starts it again a moment later (this one must have ended first: both use the same files); it opens on the settings page.</summary>
    void RestartProgram()
    {
        if (AppPlatform.IsMobile) { Restart(); return; }   // a phone: the app is opened anew
        var exe = Environment.ProcessPath;
        if (exe is null || Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) { UpdateStatus.Text = L("Neustart nicht möglich: Das Programm wurde nicht über seine eigene Startdatei gestartet."); return; }
        try
        {
            Process.Start(OperatingSystem.IsWindows()
                ? new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 3 >nul & start \"\" \"{exe}\" --open-settings") { CreateNoWindow = true, UseShellExecute = false }
                : new ProcessStartInfo("/bin/sh", $"-c \"sleep 2; exec '{exe.Replace("'", "'\\''")}' --open-settings\"") { UseShellExecute = false });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { UpdateStatus.Text = L("Neustart nicht möglich: ") + NetError.Describe(ex); return; }
        _exiting = true; Close();
    }

    // ---- removing the program --------------------------------------------------------------------------------------------------

    async Task RemoveProgramAsync()
    {
        if (AppPaths.IsInstalled)
        {
            // the uninstaller asks about the data itself
            Process.Start(new ProcessStartInfo(Path.Combine(AppPaths.ProgramDir, "BibleStudy.App.exe"), "--uninstall") { UseShellExecute = true });
            _exiting = true; Close();
            return;
        }
        if (!AppPaths.IsPortable) return;

        var dir = AppPaths.ProgramDir;
        // safety: only ever delete a folder that really is a portable BibleStudy folder
        var looksRight = File.Exists(Path.Combine(dir, "BibleStudy.App.exe")) && File.Exists(Path.Combine(dir, "portable.flag")) && dir.Length > 12;
        if (!looksRight) { UpdateStatus.Text = L("Dieser Ordner sieht nicht wie eine Portable-Version aus – nichts wurde gelöscht."); return; }

        var keep = await AskAsync(L("Portable-Version entfernen"), L("Der Ordner „{0}“ mit dem Programm wird gelöscht.\n\nWas soll mit deiner Arbeit passieren (Vaults, Notizen, Dokumente, Markierungen, Einstellungen)?", dir), L("Daten behalten"), L("Daten löschen"), L("Abbrechen"));
        if (keep is not (0 or 1)) return;
        string? kept = null;
        if (keep == 0)
        {
            kept = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), $"BibleStudy-Daten-{DateTime.Now:yyyy-MM-dd_HHmm}");
            try { await Task.Run(() => CopyData(AppPaths.Root, kept)); }
            catch (Exception ex) { UpdateStatus.Text = L("Die Daten konnten nicht gesichert werden, es wurde nichts gelöscht: ") + NetError.Describe(ex); return; }
        }
        else if (await AskAsync(L("Wirklich alles löschen?"), L("Deine Vaults, Notizen, Dokumente und Einstellungen werden unwiderruflich gelöscht."), L("Doch behalten"), L("Alles löschen")) != 1) return;

        RemoveOwnStartMenuEntry(dir);
        var cmd = $"/c ping 127.0.0.1 -n 4 >nul & rmdir /s /q \"{dir}\"";
        Process.Start(new ProcessStartInfo("cmd.exe", cmd) { CreateNoWindow = true, UseShellExecute = false });
        if (kept is not null) { try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{kept}\"")); } catch { /* optional */ } }
        _exiting = true; Close();
    }

    static void CopyData(string from, string to)
    {
        if (!Directory.Exists(from)) { Directory.CreateDirectory(to); return; }
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(from, file);
            if (CacheFolders.Contains(rel.Split(Path.DirectorySeparatorChar)[0])) continue;
            var target = Path.Combine(to, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var dst = File.Create(target);
            src.CopyTo(dst);
        }
    }
}
