using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// Status bar (version number, state of the updates), the GitHub button and the patch notes: the notes of the releases are read from
/// GitHub (kept in the data folder for offline reading) and shown once after an update; afterwards they can be opened any time.
/// </summary>
public partial class MainWindow
{
    const string ProjectUrl = "https://github.com/Trofline/BibleStudy";

    Window? _patchNotes;

    void InitPatchNotes()
    {
        VersionChipText.Text = "v" + AppPaths.Version;
        VersionChip.Click += async (_, _) => await CheckForUpdateAsync(manual: true);
        PatchNotesBtn.Click += async (_, _) => await ShowPatchNotesAsync();
        GitHubBtn.Click += (_, _) => OpenUrl(ProjectUrl);
        UpdateChip.Click += async (_, _) => await CheckForUpdateAsync(manual: true);
        // the state of the updates also in the status bar: the same text as on the settings page, short when everything is fine
        UpdateStatus.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBlock.TextProperty) return;
            var text = UpdateStatus.Text ?? "";
            // everything fine: the version number carries it ("v1.0.20 · ✓ Aktuell"); anything else (new version, progress, error) gets its own field
            var upToDate = text == L("Du hast die neueste Version ({0}).", AppPaths.Version);
            VersionChipText.Text = "v" + AppPaths.Version + (upToDate ? "  ·  ✓ " + L("Aktuell") : "");
            UpdateChip.IsVisible = text.Length > 0 && !upToDate;
            UpdateChipText.Text = text;
            ToolTip.SetTip(UpdateChip, text.Length > 0 ? text : L("Stand der Updates. Klicken: jetzt nach Updates suchen."));
        };
    }

    bool _patchNotesWaiting;    // the notes of a new version wait until another window is closed
    bool _patchNotesChecking;   // the check after an update runs once at a time (after a quick update and from the start offers)

    /// <summary>After an update (or the first start with this feature) the notes of the running version appear once, unless switched off in the settings.</summary>
    async Task ShowPatchNotesIfNewAsync(int attempt = 0)
    {
        _patchNotesWaiting = false;
        // only a version newer than the last one seen counts: two copies of the program (installed and portable, or a test build) sharing the
        // data used to overwrite each other's "last seen" and showed the notes again at every change between them
        var current = Updater.Parse(AppPaths.Version);
        var seen = Updater.Parse(_settings.LastSeenVersion ?? "");
        if (current is not null && seen is not null && current <= seen) return;
        if (current is null && _settings.LastSeenVersion == AppPaths.Version) return;
        if (!_settings.ShowPatchNotesAfterUpdate)
        {
            // switched off: no window, only a short note with a button; the version counts as seen
            var updated = _settings.LastSeenVersion is not null;
            _settings.LastSeenVersion = AppPaths.Version; SaveSettings();
            if (updated) ShowUndoToast(L("Aktualisiert auf Version {0}.", AppPaths.Version), () => { _ = ShowPatchNotesAsync(); return Task.CompletedTask; }, L("Was ist neu?"));
            return;
        }
        if (_patchNotesChecking) return;
        _patchNotesChecking = true;
        try
        {
            _updater ??= new Updater(_http);
            var list = await _updater.ListAsync(AppPaths.Version);
            if (!list.Any(r => r.Version == AppPaths.Version)) return;   // a test build of a version that is not published: nothing to show, nothing to remember
            if (!IsVisible || OwnedWindows.Count > 0 || SplashWindow.IsShowing || _touring || _introLayer is not null)
            {
                // another window (a question, the tour) is open: try again a little later, the version is only remembered once its notes were on screen
                _patchNotesWaiting = attempt < 24;
                if (_patchNotesWaiting) DispatcherTimer.RunOnce(() => _ = ShowPatchNotesIfNewAsync(attempt + 1), TimeSpan.FromSeconds(5));
                return;
            }
            _settings.LastSeenVersion = AppPaths.Version; SaveSettings();
            // the changes with small pictures (all since the version seen last); notes without single changes open as they are
            if (!ShowWhatsNew(list, list.First(r => r.Version == AppPaths.Version), seen)) ShowPatchNotes(list, seen);
        }
        catch { /* offline: next start */ }
        finally { _patchNotesChecking = false; }
    }

    async Task ShowPatchNotesAsync()
    {
        if (_patchNotes is not null) { _patchNotes.Activate(); return; }
        _updater ??= new Updater(_http);
        try { ShowPatchNotes(await _updater.ListAsync(AppPaths.Version)); }
        catch (Exception ex) { StatusText.Text = L("Die Patch Notes konnten nicht geladen werden: {0}", NetError.Describe(ex)); }
    }

    void ShowPatchNotes(List<ReleaseNote> list, Version? since = null)
    {
        if (_patchNotes is not null) { _patchNotes.Activate(); return; }
        var current = Updater.Parse(AppPaths.Version);
        var stack = new StackPanel { Spacing = 8, Margin = new(0, 0, 8, 0) };
        var first = true;
        foreach (var r in list)
        {
            var v = Updater.Parse(r.Version);
            var tag = v is null || current is null ? "" : v == current ? "  ·  " + L("installiert") : v > current ? "  ·  " + L("neu") : "";
            var head = L("Version {0}", r.Version) + (r.Date is { } d ? "  ·  " + d.ToString("d", Loc.Culture) : "") + tag;
            var body = new StackPanel { Spacing = 4, Margin = new(4, 6, 4, 8) };
            AddMarkdown(body, Updater.NotesFor(r.Notes, Loc.Code));
            var link = new Button { Content = L("Auf GitHub ansehen"), Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Left };
            var url = r.PageUrl; link.Click += (_, _) => OpenUrl(url);
            var row = new WrapPanel { Children = { link } };
            // back to an older version: only after a question, with a backup of the data first (same way as an update)
            if (v is not null && current is not null && v < current && OperatingSystem.IsWindows() && (AppPaths.IsInstalled || AppPaths.IsPortable) && (AppPaths.IsPortable ? r.Portable : r.Setup) is { } package)
            {
                var back = new Button { Content = L("Auf diese Version zurück"), Classes = { "ghost" }, Margin = new(8, 0, 0, 0) };
                back.Click += async (_, _) =>
                {
                    var answer = await AskAsync(L("Zurück auf Version {0}", package.Version),
                        L("Möchtest du auf Version {0} zurückgehen (du hast {1})?\n\nVorher wird eine Sicherung deiner Daten angelegt, danach startet das Programm neu. Ältere Versionen kennen neuere Funktionen und Daten eventuell nicht. Ohne deine Zustimmung geschieht nichts.", package.Version, AppPaths.Version),
                        L("Zurückgehen"), L("Abbrechen"));
                    if (answer != 0) return;
                    _patchNotes?.Close();
                    await InstallUpdateAsync(package);
                };
                row.Children.Add(back);
            }
            body.Children.Add(row);
            stack.Children.Add(new Expander { Header = head, Content = body, IsExpanded = first || (v is not null && v == current) || (v is not null && since is not null && current is not null && v > since && v <= current), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch });
            first = false;
        }
        if (list.Count == 0) stack.Children.Add(new TextBlock { Text = L("Es gibt noch keine veröffentlichten Versionen."), TextWrapping = TextWrapping.Wrap });

        // the close button sits at the top, next to the title: it is always one click away, however long the notes are
        var close = new Button { Content = L("Schließen"), Classes = { "primary" }, VerticalAlignment = VerticalAlignment.Center };
        var win = new Window { Title = L("Patch Notes"), Width = 640, Height = 560, MinWidth = 380, MinHeight = 300, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var dock = new DockPanel { Margin = new(20) };
        var title = new TextBlock { Text = L("Patch Notes"), FontSize = 20, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(close, Dock.Right);
        var top = new DockPanel { Margin = new(0, 0, 0, 10), Children = { close, title } };
        DockPanel.SetDock(top, Dock.Top);
        dock.Children.Add(top);
        dock.Children.Add(new ScrollViewer { Content = stack });
        win.Content = dock;
        close.Click += (_, _) => win.Close();
        win.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) win.Close(); };
        win.Closed += (_, _) => _patchNotes = null;
        _patchNotes = win;
        win.Show(this);
    }

    /// <summary>The color of a kind label in the patch notes (German or English words).</summary>
    static Color TagColor(string tag)
    {
        var t = tag.ToLowerInvariant();
        if (t.Contains("hotfix")) return Color.Parse("#C0392B");
        if (t.Contains("fehler") || t.Contains("bug") || t.Contains("fix")) return Color.Parse("#C26A12");
        if (t.Contains("mini")) return Color.Parse("#2F7FC1");
        if (t.Contains("verbesser") || t.Contains("improve")) return Color.Parse("#7D5BBE");
        if (t.Contains("sicher") || t.Contains("security")) return Color.Parse("#B03060");
        return Color.Parse("#2E8B57");   // new feature
    }

    /// <summary>Headings, "- " lists and **bold** / `code` of a release text, as plain controls.</summary>
    static void AddMarkdown(Panel panel, string text)
    {
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0) continue;
            var bullet = line.StartsWith("- ") || line.StartsWith("* ");
            var heading = line.StartsWith('#');
            var content = bullet ? line[2..] : heading ? line.TrimStart('#').Trim() : line;
            var block = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(bullet ? 12 : 0, heading ? 6 : 0, 0, 0), FontWeight = heading ? FontWeight.SemiBold : FontWeight.Normal };
            if (bullet) block.Inlines!.Add(new Run("•  "));
            // a kind label at the start ("**[Neues Feature]**", "**[Fehler behoben]**", "**[Hotfix]**" …) shows as a colored tag, so the kind of change is clear at a glance
            if (content.StartsWith("**[") && content.IndexOf("]**", StringComparison.Ordinal) is var tagEnd and > 3)
            {
                var tag = content[3..tagEnd];
                block.Inlines!.Add(new Run(" " + tag.ToUpperInvariant() + " ") { FontWeight = FontWeight.Bold, FontSize = 11, Foreground = Brushes.White, Background = new SolidColorBrush(TagColor(tag)) });
                block.Inlines.Add(new Run("  "));
                content = content[(tagEnd + 3)..].TrimStart();
            }
            var bold = false;
            foreach (var part in content.Split("**"))
            {
                foreach (var (piece, i) in part.Split('`').Select((p, i) => (p, i)))
                {
                    if (piece.Length == 0) continue;
                    var run = new Run(piece);
                    if (bold) run.FontWeight = FontWeight.SemiBold;
                    if (i % 2 == 1) run.FontFamily = new FontFamily("Consolas, Menlo, monospace");
                    block.Inlines!.Add(run);
                }
                bold = !bold;
            }
            panel.Children.Add(block);
        }
    }
}
