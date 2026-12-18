using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// Installing a version chosen by hand, also an older one ("rollback"): when a new version has a problem, one goes back to the one before or a
/// much older one. It goes the way of a quick update (the list of files of that version; its files lie in the packs of the releases), with the
/// backup of the data first. Afterwards the newer version is not installed again by itself: it is offered with the usual question.
/// </summary>
public partial class MainWindow
{
    void InitRollback()
    {
        // a computer with updates of its own only: a phone gets its app through its store or SideStore, the Store version through the Store
        PickVersionBtn.IsVisible = !AppPlatform.IsMobile && !AppPaths.IsStore;
        PickVersionBtn.Click += async (_, _) => await ShowVersionPickerAsync();
    }

    async Task ShowVersionPickerAsync()
    {
        if (_updating) return;
        _updater ??= new Updater(_http);
        UpdateStatus.Text = L("Lade die Liste der Versionen …");
        List<ReleaseVersion> versions;
        try { versions = await _updater.ListVersionsAsync(AppPaths.Version, DeltaUpdate.Rid); }
        catch (Exception ex) { UpdateStatus.Text = L("Die Liste der Versionen konnte nicht geladen werden: {0}", NetError.Describe(ex)); return; }
        UpdateStatus.Text = "";
        if (versions.Count == 0) { await AskAsync(L("Andere Version installieren"), L("Für dieses System wurden keine Versionen gefunden."), L("OK")); return; }

        ReleaseVersion? picked = null;
        var list = new StackPanel { Spacing = 2 };
        var install = new Button { Content = L("Diese Version installieren …"), Classes = { "primary" }, IsEnabled = false };
        var page = new Button { Content = L("Was ist neu?"), IsEnabled = false };
        var win = new Window { Title = L("Andere Version installieren"), Width = 520, Height = 560, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        foreach (var v in versions)
        {
            var running = AppPaths.Version == v.Version;
            var text = v.Version + (v.Date is { } d ? "   ·   " + d.ToString("d", Loc.Culture) : "") + (running ? "   ·   " + L("läuft gerade") : "") + (v == versions[0] ? "   ·   " + L("neueste") : "");
            var radio = new RadioButton { Content = text, GroupName = "bs-version", Margin = new(0, 2), IsEnabled = !running };
            radio.IsCheckedChanged += (_, _) => { if (radio.IsChecked == true) { picked = v; install.IsEnabled = page.IsEnabled = true; } };
            list.Children.Add(radio);
        }
        page.Click += (_, _) => { if (picked is not null) OpenUrl(picked.PageUrl); };
        var installClicked = false;
        install.Click += (_, _) => { installClicked = true; win.Close(); };
        var cancel = new Button { Content = L("Abbrechen") };
        cancel.Click += (_, _) => { picked = null; win.Close(); };
        win.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) { e.Handled = true; picked = null; win.Close(); } };

        var head = new TextBlock
        {
            Text = L("Wähle die Version, die du haben möchtest, zum Beispiel die vorige, wenn die neue ein Problem hat. Vorher wird eine Sicherung deiner Daten angelegt."),
            TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 10),
        };
        var buttons = new ButtonRow { HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 10, 0, 0), Children = { page, install, cancel } };
        var dock = new DockPanel { Margin = new(18) };
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(buttons, Dock.Bottom);
        dock.Children.Add(head); dock.Children.Add(buttons); dock.Children.Add(new ScrollViewer { Content = list });
        win.Content = dock;
        await ShowModalAsync(win);
        if (installClicked && picked is not null) await InstallChosenVersionAsync(picked, versions[0]);
    }

    async Task InstallChosenVersionAsync(ReleaseVersion v, ReleaseVersion newest)
    {
        var older = Updater.Parse(v.Version) < Updater.Parse(AppPaths.Version);
        var text = older
            ? L("BibleStudy {0} wird installiert (du hast {1}).\n\nVorher wird eine Sicherung deiner Daten angelegt. Ältere Versionen kennen Funktionen nicht, die erst später dazukamen: Was du damit angelegt hast, bleibt gespeichert, wird dort aber vielleicht nicht angezeigt.\n\nDie neueste Version wird danach nicht von selbst wieder installiert, du wirst vorher gefragt. Beta-Versionen werden ausgeschaltet.", v.Version, AppPaths.Version)
            : L("BibleStudy {0} wird installiert (du hast {1}). Vorher wird eine Sicherung deiner Daten angelegt, danach startet das Programm neu.", v.Version, AppPaths.Version);
        if (await AskAsync(L("Version {0} installieren", v.Version), text, L("Installieren"), L("Abbrechen")) != 0) return;

        UpdateStatus.Text = L("Bereite Version {0} vor …", v.Version);
        DeltaPlan? plan;
        try
        {
            var root = DeltaUpdate.RootOf(AppPaths.ProgramDir);
            var installed = DeltaUpdate.LoadInstalled(root);
            var target = await _updater!.GetManifestAsync(v.ManifestUrl);
            if (installed is null || installed.Rid != DeltaUpdate.Rid || target.Rid != DeltaUpdate.Rid || target.Version != v.Version) plan = null;
            else plan = await Task.Run(() => DeltaUpdate.CanWrite(root) ? DeltaUpdate.CreatePlan(target, installed, root, trustInstalled: OperatingSystem.IsMacOS()) : null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            UpdateStatus.Text = L("Version {0} konnte nicht vorbereitet werden: {1}", v.Version, NetError.Describe(ex));
            return;
        }
        if (plan is null)
        {
            // a copy run from a build folder, or a folder it may not write to: the package of that version has to be installed by hand
            UpdateStatus.Text = "";
            if (await AskAsync(L("Version {0} installieren", v.Version), L("Diese Kopie von BibleStudy kann sich nicht selbst auf eine andere Version umstellen. Auf der Seite der Version kannst du sie herunterladen."), L("Seite öffnen"), L("Abbrechen")) == 0) OpenUrl(v.PageUrl);
            return;
        }

        if (older)
        {
            // the older version must not go straight back up: its automatic install leaves the newest version alone (it asks instead), the beta is off
            _settings.AutoInstallTried = newest.Version;
            if (_settings.BetaUpdates) { _settings.BetaUpdates = false; BetaUpdatesCheck.IsChecked = false; }
            SaveSettings();
        }
        await InstallUpdateAsync(new UpdateInfo(v.Version, "", "", "", null, 0, v.PageUrl, v.ManifestUrl), plan, chosen: true);
    }
}
