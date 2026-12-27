using Microsoft.Data.Sqlite;

namespace BibleStudy.App;

/// <summary>Deleting a vault: the whole folder of the vault, after a backup and an explicit confirmation.</summary>
public partial class MainWindow
{
    async Task DeleteVaultAsync(string name)
    {
        var names = VaultNames();
        var only = names.Count <= 1;
        var text = L("Der Vault „{0}“ wird endgültig gelöscht, mit allem, was darin ist: Markierungen, Notizen, Dokumente, Lesezeichen, Leseliste, To-dos, Gebete und dein Lesefortschritt.\n\nVorher legt das Programm eine Sicherung an. Danach lässt sich der Vault nur noch aus dieser Sicherung zurückholen.", name)
            + (only ? "\n\n" + L("Es ist dein einziger Vault: Er wird geleert und bleibt als leerer Vault bestehen.") : "");
        if (await AskAsync(L("Vault löschen?"), text, L("Sicherung anlegen und löschen"), L("Abbrechen")) != 0) return;

        // an open document, an unsaved note or sermon belongs to the vault that is deleted: saved there first, so it is in the backup and cannot reappear in another vault
        var active = name == _vault.Name;
        if (active) { CloseEditor(); CloseDocument(); SaveNoteDraft(); SaveSermonBeforeVaultChange(); }
        string backup;
        VaultInfo.Text = L("Sichere deine Daten …");
        try { backup = await Task.Run(() => BackupData("vor-dem-Loeschen")); }   // in the background: the window must not freeze
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            VaultInfo.Text = L("Die Sicherung ließ sich nicht anlegen, deshalb wurde nichts gelöscht: {0}", NetError.Describe(ex));
            return;
        }

        try
        {
            if (only)
            {
                _vault.Wipe();
                await SwitchVaultAsync(_vault.Name, alreadySaved: true);
            }
            else
            {
                var other = names.First(n => n != name);
                if (active) await SwitchVaultAsync(other, alreadySaved: true);
                _otherVaults.Remove(name);
                SqliteConnection.ClearAllPools();   // the file may still be held by the connection pool
                Directory.Delete(Path.Combine(_root, "vaults", name), true);
                RefreshVaultUi();
            }
            VaultInfo.Text = L("Vault „{0}“ gelöscht. Eine Sicherung davon liegt bei deinen Sicherungen: {1}", name, Path.GetFileName(backup));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
        {
            VaultInfo.Text = L("Der Vault ließ sich nicht löschen: {0}", NetError.Describe(ex));
        }
    }
}
