using Avalonia.Input.Platform;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Sync;

namespace BibleStudy.App;

/// <summary>
/// The recovery code of the sync over the internet: when all devices are lost, it brings the pairing code (and with it the sealed copies on the
/// relay) back to a new device. A new recovery code makes the old one invalid. "Device lost" makes a new pairing code: the old box on the relay is
/// deleted at once, so a lost device reaches nothing any more. Everything on the relay goes by itself 90 days after the last sync.
/// </summary>
public partial class MainWindow
{
    bool _recoveryAsked;

    void InitRecovery()
    {
        RecoveryNewBtn.Click += async (_, _) => await NewRecoveryAsync();
        RekeyBtn.Click += async (_, _) => await RekeyAsync();
        DropServerBtn.Click += async (_, _) => await DropServerAsync();
    }

    /// <summary>
    /// Deletes everything of this sync group on the relay (the box with its recovery code) and stops syncing this device over the internet.
    /// The data on the devices stays, and they still sync in the same network.
    /// </summary>
    async Task DropServerAsync()
    {
        if (RecoveryFolder() is not { } folder) return;
        if (await AskAsync(L("Daten vom Server löschen?"),
                L("BibleStudy löscht sofort alles, was deine Geräte auf dem Server abgelegt haben, auch den Wiederherstellungscode, und synchronisiert dieses Gerät nicht mehr über das Internet. Deine Daten auf deinen Geräten bleiben, und im selben WLAN synchronisiert ihr euch weiter.\n\nSchalte das Internet auch auf deinen anderen Geräten aus, sonst legen sie ihre Kopie wieder ab."),
                L("Löschen"), L("Abbrechen")) != 0)
            return;
        DropServerBtn.IsEnabled = false;
        try
        {
            SyncNetCheck.IsChecked = false;   // first stop putting copies there
            await folder.DeleteAllAsync();
            SyncStatus.Text = L("Vom Server gelöscht.");
        }
        catch (IOException ex) { SyncStatus.Text = NetError.Describe(ex); }
        finally { DropServerBtn.IsEnabled = true; }
    }

    RelayCloudFolder? RecoveryFolder() => _syncCfg.KeyBytes is { } key ? new RelayCloudFolder(CollabServer, key) : null;

    /// <summary>Shows whether the group has a recovery code (one look at the relay per start of the program).</summary>
    async void ShowRecoveryState(bool fresh = false)
    {
        var on = _syncCfg.Key is not null && _syncCfg.Net;
        RecoveryPanel.IsVisible = on;
        if (!on || (_recoveryAsked && !fresh)) return;
        _recoveryAsked = true;
        try
        {
            var note = await RecoveryFolder()!.RecoveryNoteAsync();
            RecoveryText.Text = note is null
                ? L("Noch kein Wiederherstellungscode.")
                : L("Wiederherstellungscode erstellt am {0} auf „{1}“.", note.Made.ToLocalTime().ToString("d"), note.Device);
            RecoveryNewBtn.Content = note is null ? L("Wiederherstellungscode erzeugen") : L("Neuen Wiederherstellungscode erzeugen");
        }
        catch (Exception ex)
        {
            _recoveryAsked = false;   // tried again the next time
            RecoveryText.Text = NetError.Describe(ex);
        }
    }

    async Task NewRecoveryAsync()
    {
        if (RecoveryFolder() is not { } folder) return;
        RecoveryNewBtn.IsEnabled = false;
        try
        {
            if (await folder.RecoveryNoteAsync() is not null
                && await AskAsync(L("Neuen Wiederherstellungscode erzeugen?"), L("Der bisherige Wiederherstellungscode gilt danach nicht mehr. Schreib dir den neuen auf."), L("Neuen Code erzeugen"), L("Abbrechen")) != 0)
                return;
            var code = await folder.MakeRecoveryAsync(_syncCfg.DeviceName);
            await ShowRecoveryCodeAsync(code, false);
            ShowRecoveryState(true);
        }
        catch (IOException ex) { RecoveryText.Text = NetError.Describe(ex); }
        finally { RecoveryNewBtn.IsEnabled = true; }
    }

    /// <summary>
    /// A device was lost: a new pairing code for this device. The old box (with the old recovery code) is deleted on the relay at once, this device
    /// puts its vaults into the new one, and a new recovery code is made. The other devices of the group need the new pairing code.
    /// </summary>
    async Task RekeyAsync()
    {
        if (RecoveryFolder() is not { } old) return;
        if (await AskAsync(L("Gerät verloren?"),
                L("BibleStudy erzeugt einen neuen Kopplungscode und löscht sofort alles, was mit dem alten auf dem Server liegt. Das verlorene Gerät kommt dann nicht mehr an deine Daten im Internet.\n\nDeine Daten auf diesem Gerät bleiben, und dieses Gerät legt sie gleich wieder auf den Server. Auf deinen anderen Geräten musst du danach den neuen Code eingeben. Du bekommst auch einen neuen Wiederherstellungscode."),
                L("Neuen Kopplungscode erzeugen"), L("Abbrechen")) != 0)
            return;
        RekeyBtn.IsEnabled = false;
        try
        {
            await old.DeleteAllAsync();
            _lan?.Stop(); _lan = null;
            _syncCfg.Key = SyncCode.NewKey();
            lock (_syncCfg.Done) _syncCfg.Done.Clear();
            _syncCfg.Hosts.Clear();
            _syncCfg.Save(SyncPath);
            StartSync();   // puts this device's vaults into the new box
            ShowSyncState();
            var code = await RecoveryFolder()!.MakeRecoveryAsync(_syncCfg.DeviceName);
            await ShowRecoveryCodeAsync(code, true);
            ShowRecoveryState(true);
        }
        catch (IOException ex) { RecoveryText.Text = NetError.Describe(ex); }
        finally { RekeyBtn.IsEnabled = true; }
    }

    /// <summary>A recovery code typed into the field of the pairing code: the pairing code comes back from the relay.</summary>
    async Task RecoverAsync(byte[] code)
    {
        SyncStatus.Text = L("Frage den Server nach deinen Daten …");
        SyncJoinBtn.IsEnabled = false;
        try
        {
            var key = await RelayCloudFolder.RecoverAsync(CollabServer, code);
            if (key is null)
            {
                SyncStatus.Text = L("Zu diesem Wiederherstellungscode gibt es nichts auf dem Server. Vielleicht wurde inzwischen ein neuer erzeugt.");
                return;
            }
            if (!_syncCfg.Net) { _syncCfg.Net = true; SyncNetCheck.IsChecked = true; }
            JoinWithCode(SyncCode.Encode(key));
            _recoveryAsked = false;
            ShowRecoveryState();
            StatusText.Text = L("Wiederhergestellt. Deine Daten kommen jetzt vom Server.");
            Notify(L("Wiederhergestellt"), L("Deine Daten kommen jetzt vom Server. Das dauert je nach Größe einen Moment."), true);
        }
        catch (IOException ex) { SyncStatus.Text = NetError.Describe(ex); }
        finally { SyncJoinBtn.IsEnabled = true; }
    }

    async Task ShowRecoveryCodeAsync(byte[] code, bool rekeyed)
    {
        var pretty = RecoveryCode.Pretty(code);
        var win = new Window { Title = L("Wiederherstellungscode"), Width = 580, SizeToContent = SizeToContent.Height, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false };
        // covered at first, so nobody can photograph it in passing; the button to close waits until the code was shown or copied
        var shown = false;
        var codeText = new SelectableTextBlock { FontSize = 20, FontWeight = FontWeight.SemiBold, FontFamily = new FontFamily("Consolas, Menlo, monospace"), TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 12) };
        var info = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var show = new Button();
        var copy = new Button { Content = L("Kopieren") };
        var done = new Button { Content = L("Ich habe ihn aufgeschrieben"), IsEnabled = false };
        copy.Click += async (_, _) => { if (TopLevel.GetTopLevel(win)?.Clipboard is { } c) { await c.SetTextAsync(pretty); copy.Content = L("Kopiert"); done.IsEnabled = true; } };
        done.Classes.Add("primary");
        done.Click += (_, _) => win.Close();
        var text = L("Schreib dir diesen Code auf und bewahre ihn sicher auf, zum Beispiel auf Papier. Sind alle deine Geräte weg, gibst du ihn auf einem neuen Gerät bei „Code von einem anderen Gerät“ ein, und deine Daten kommen vom Server zurück.\n\nZeig ihn niemandem: Wer den Code hat, kann deine Daten lesen und ändern. Du bekommst ihn nur jetzt. Ein neuer Code macht diesen ungültig.");
        void Fill()
        {
            codeText.Text = shown ? pretty : Covered(pretty);
            info.Text = (rekeyed ? L("Neuer Kopplungscode: {0}. Gib ihn auf deinen anderen Geräten bei „Code von einem anderen Gerät“ ein.", shown ? SyncCode.Pretty(_syncCfg.Key!) : Covered(SyncCode.Pretty(_syncCfg.Key!))) + "\n\n" : "") + text;
            show.Content = shown ? L("Code ausblenden") : L("Code zeigen");
        }
        show.Click += (_, _) => { shown = !shown; done.IsEnabled = true; Fill(); };
        Fill();
        win.Content = new StackPanel
        {
            Margin = new(22),
            Children =
            {
                new TextBlock { Text = L("Dein Wiederherstellungscode"), FontSize = 18, FontWeight = FontWeight.SemiBold, Margin = new(0, 0, 0, 10) },
                codeText,
                info,
                new ButtonRow { HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 14, 0, 0), Children = { show, copy, done } },
            },
        };
        await ShowModalAsync(win);
    }

    /// <summary>A code with a dot for every letter and digit.</summary>
    static string Covered(string code) => string.Concat(code.Select(c => char.IsLetterOrDigit(c) ? '•' : c));
}
