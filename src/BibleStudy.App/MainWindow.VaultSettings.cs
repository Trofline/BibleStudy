using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// The page of the vaults: every vault as a row (a tap opens it, "⋯" holds the rest: rename, show in all vaults, export, delete), under it a new one,
/// then importing and exporting in one place.
/// </summary>
public partial class MainWindow
{
    /// <summary>How much is in each vault, as last counted (the page shows it at once and counts again in the background).</summary>
    readonly Dictionary<string, VaultCounts?> _vaultCounts = [];
    int _vaultCounting;

    SetGroup[] VaultsPage() =>
    [
        Group(L("Deine Vaults"), L("Ein Vault ist wie eine Mappe: Markierungen, Notizen, Dokumente und Listen gehören immer zu genau einem. Was du gelesen hast, gilt für alle. Tippe auf einen, um ihn zu öffnen."),
            Whole(VaultList, true, Entry(VaultList, L("Vault wechseln, umbenennen oder löschen"), null)),
            Field(NewVaultBox, L("Neuer Vault"), null, NewVaultBtn),
            Info(VaultInfo)),
        Group(L("Importieren und exportieren"), null,
            Do(ImportBtn, L("Vault importieren"), L("Aus einer ZIP-Datei: ein Export, eine Sicherung oder ein geteilter Ordner. Du siehst vorher, was darin ist, und deine Vaults bleiben erhalten."), L("Importieren …")),
            Do(ExportAllBtn, L("Vaults exportieren"), L("Eine ZIP zum Mitnehmen oder Aufheben: Du wählst, welche Vaults hinein sollen. Bibeltexte kommen nur auf Wunsch mit."), L("Exportieren …")),
            Do(GuestImportBtn, L("Als Gast öffnen"), L("Zeigt die ZIP eines anderen Computers nur für diese Sitzung. Beim Schließen ist alles wieder weg, deine eigenen Vaults bleiben unberührt."), L("Öffnen …")),
            Do(MergeUndoBtn, L("Einmischen rückgängig machen"), null, L("Rückgängig")),
            Info(BackupInfo)),
        Group(L("Andere Programme"), null,
            Do(ObsidianBtn, L("Als Obsidian-Vault exportieren"), L("Deine Ordner als Ordner, jede Notiz und jedes Dokument als Markdown-Datei, Bibelstellen als Links"), L("Exportieren …")),
            Do(MarkdownImportBtn, L("Markdown-Ordner einlesen"), L("Aus Obsidian oder einem früheren Export in den offenen Vault. Was schon da ist, wird nie ersetzt; vorher wird eine Sicherung angelegt."), L("Ordner wählen …")),
            Do(EswordImportBtn, L("Notizen aus e-Sword oder MySword"), L("Notizen zu Versen werden Notizen, Themen werden Dokumente"), L("Datei wählen …"))),
    ];

    /// <summary>The rows of the vaults as they are now, and their numbers counted anew.</summary>
    void ShowVaultRows()
    {
        BuildVaultRows();
        var turn = ++_vaultCounting;
        var names = VaultNames();
        // (read from the files without opening the vaults: a vault nobody looks at stays closed)
        _ = Task.Run(() => names.ToDictionary(n => n, n => VaultStore.Count(Path.Combine(_root, "vaults", n, "vault.db")))).ContinueWith(t => Dispatcher.UIThread.Post(() =>
        {
            if (turn != _vaultCounting || !t.IsCompletedSuccessfully) return;
            _vaultCounts.Clear();
            foreach (var (n, c) in t.Result) _vaultCounts[n] = c;
            BuildVaultRows();
        }), TaskScheduler.Default);
    }

    void BuildVaultRows()
    {
        VaultList.Children.Clear();
        foreach (var name in VaultNames().OrderBy(n => n != _vault.Name)) VaultList.Children.Add(VaultRow(name));
        MarkFirstRow(VaultList);
    }

    /// <summary>The line between rows is above each one but the first.</summary>
    static void MarkFirstRow(Panel rows)
    {
        for (var i = 0; i < rows.Children.Count; i++) rows.Children[i].Classes.Set("first", i == 0);
    }

    Border VaultRow(string name)
    {
        var active = name == _vault.Name;
        var guest = IsGuestVault(name);
        var shared = !guest && _settings.SharedVaults.Contains(name);

        var title = new TextBlock { Text = name, Classes = { "setname" }, TextWrapping = TextWrapping.Wrap };
        if (active) title.FontWeight = FontWeight.SemiBold;
        var about = new List<string>();
        if (guest) about.Add(L("Gast, verschwindet beim Schließen"));
        if (_vaultCounts.GetValueOrDefault(name) is { } c) about.Add(CountText(c));
        if (shared) about.Add(L("in allen Vaults sichtbar"));
        var words = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { title } };
        if (about.Count > 0) words.Children.Add(new TextBlock { Text = string.Join(" · ", about), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });

        var face = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 12, Children = { active ? IconBadge(IcoVault, 34, "BsAccent", "BsAccentFg") : IconBadge(IcoVault, 34) } };
        Grid.SetColumn(words, 1);
        face.Children.Add(words);
        if (active)
        {
            var text = new TextBlock { Text = L("Geöffnet"), Classes = { "settagtext" } };
            var tag = new Border { Classes = { "settag" }, Child = text, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(tag, 2);
            face.Children.Add(tag);
        }
        var open = new Button { Classes = { "setvault" }, Content = face };
        AutomationProperties.SetName(open, active ? L("Vault „{0}“, geöffnet", name) : L("Vault „{0}“ öffnen", name));
        open.Click += async (_, _) => { if (name != _vault.Name) { VaultInfo.Text = ""; await SwitchVaultAsync(name); } };

        var more = new Button { Classes = { "tool" }, Content = "⋯", FontSize = 18, Width = 40, Height = 40, Padding = new(0), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(more, L("Mehr zu „{0}“", name));
        AutomationProperties.SetName(more, L("Mehr zu „{0}“", name));
        var menu = new MenuFlyout();
        void Fill()
        {
            menu.Items.Clear();
            menu.Items.Add(MenuAction(L("Öffnen"), () => _ = SwitchVaultAsync(name), !active));
            if (!guest)
            {
                menu.Items.Add(MenuAction(L("Umbenennen …"), () => ShowRenameVault(name, more)));
                menu.Items.Add(MenuAction(shared ? L("Nur noch hier zeigen") : L("In allen Vaults mitzeigen"), () => ShareVault(name, !shared)));
            }
            menu.Items.Add(MenuAction(L("Exportieren …"), () => _ = ExportAsync(name)));
            if (Shell.CanOpenFolders) menu.Items.Add(MenuAction(L("Im Ordner zeigen"), () => OpenExternally(Path.Combine(_root, "vaults", name))));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuAction(L("Löschen …"), () => _ = DeleteVaultAsync(name)));
        }
        Fill();
        more.Flyout = menu;
        open.ContextFlyout = menu;

        Grid.SetColumn(more, 1);
        return new Border { Classes = { "setrow", "vault" }, Child = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 4, Children = { open, more } } };
    }

    static string CountText(VaultCounts c)
    {
        var parts = new List<string>();
        if (c.Marks > 0) parts.Add(c.Marks == 1 ? L("1 Markierung") : L("{0} Markierungen", c.Marks));
        if (c.Notes > 0) parts.Add(c.Notes == 1 ? L("1 Notiz") : L("{0} Notizen", c.Notes));
        if (c.Documents > 0) parts.Add(c.Documents == 1 ? L("1 Dokument") : L("{0} Dokumente", c.Documents));
        return parts.Count == 0 ? L("Noch leer") : string.Join(" · ", parts);
    }

    /// <summary>A shared vault: its marks, documents and folders show in every other vault as well.</summary>
    void ShareVault(string name, bool on)
    {
        _settings.SharedVaults.Remove(name);
        if (on) _settings.SharedVaults.Add(name);
        SaveSettings();
        BuildVaultRows();
        AfterShownVaultsChanged();
    }
}
