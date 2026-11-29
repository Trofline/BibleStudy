#if ANDROID
using Android.App;
using Android.Content;
using Android.Content.PM;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// Updating the Android app from inside the app: the new APK is loaded (checked against its checksum) and written into an install session of
/// Android's own package installer, which replaces the app; the data stays. Every APK is signed with the same key (release.ps1), so Android takes
/// it as an update of the installed app. From Android 12 on the session asks for no confirmation once this app installed itself: the first
/// update still shows Android's question, the following ones go through quietly. Where the session fails, the installer screen opens as before.
/// </summary>
public partial class MainWindow
{
    async Task InstallApkAsync(UpdateInfo info)
    {
        _updating = true;
        try
        {
            var progress = new Progress<double>(p => UpdateStatus.Text = L("Lade Update … {0:P0}", p));
            UpdateStatus.Text = L("Lade Update … {0:P0}", 0);
            var path = await _updater!.DownloadAsync(info, progress);
            var ctx = Android.App.Application.Context;
            _ = SaveForBackground();
            ApkInstallReceiver.Report = text => Avalonia.Threading.Dispatcher.UIThread.Post(() => UpdateStatus.Text = text);
            try
            {
                UpdateStatus.Text = L("Installiere Update …");
                await Task.Run(() => CommitSession(ctx, path));
                UpdateStatus.Text = L("Installiere Update … Die App startet danach neu.");
            }
            catch (Exception ex) when (ex is Java.Lang.Exception or IOException or InvalidOperationException)
            {
                // the old way: Android's installer screen with the file
                var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(ctx, "de.trofline.biblestudy.files", new Java.IO.File(path));
                var intent = new Intent(Intent.ActionView);
                intent.SetDataAndType(uri, "application/vnd.android.package-archive");
                intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask);
                UpdateStatus.Text = L("Fertig geladen. Bestätige die Installation von Android.");
                ctx.StartActivity(intent);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException or IOException or Java.Lang.Exception)
        {
            UpdateStatus.Text = L("Update fehlgeschlagen: ") + ex.Message;
        }
        finally { _updating = false; }
    }

    /// <summary>Writes the APK into a new install session and hands it to Android; the answer comes to <see cref="ApkInstallReceiver"/>.</summary>
    static void CommitSession(Context ctx, string apk)
    {
        var installer = ctx.PackageManager?.PackageInstaller ?? throw new InvalidOperationException("no package installer");
        var p = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
        p.SetAppPackageName(ctx.PackageName);
        if (OperatingSystem.IsAndroidVersionAtLeast(31)) p.SetRequireUserAction(PackageInstaller.SessionParams.UserActionNotRequired);
        var id = installer.CreateSession(p);
        using var session = installer.OpenSession(id);
        try
        {
            var length = new FileInfo(apk).Length;
            using (var output = session.OpenWrite("base.apk", 0, length))
            using (var input = File.OpenRead(apk))
            {
                input.CopyTo(output);
                session.Fsync(output);
            }
            var intent = new Intent(ctx, typeof(ApkInstallReceiver));
            // the installer adds its answer to the intent: it must be mutable (Android 12 and later want this said)
            var flags = PendingIntentFlags.UpdateCurrent | (OperatingSystem.IsAndroidVersionAtLeast(31) ? PendingIntentFlags.Mutable : 0);
            var pending = PendingIntent.GetBroadcast(ctx, id, intent, flags) ?? throw new InvalidOperationException("no pending intent");
            session.Commit(pending.IntentSender);
        }
        catch { session.Abandon(); throw; }
    }
}

/// <summary>The answer of the package installer: asks the user when Android wants a confirmation, says when it failed.</summary>
[BroadcastReceiver(Exported = false)]
public sealed class ApkInstallReceiver : BroadcastReceiver
{
    public static Action<string>? Report;

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null) return;
        var status = intent.GetIntExtra(PackageInstaller.ExtraStatus, (int)PackageInstallStatus.Failure);
        if (status == (int)PackageInstallStatus.PendingUserAction)
        {
            // the first update (or an older Android): Android shows its own question
#pragma warning disable CA1422, CS0618   // the typed GetParcelableExtra exists only from Android 13 on
            var confirm = OperatingSystem.IsAndroidVersionAtLeast(33) ? (Intent?)intent.GetParcelableExtra(Intent.ExtraIntent, Java.Lang.Class.FromType(typeof(Intent))) : (Intent?)intent.GetParcelableExtra(Intent.ExtraIntent);
#pragma warning restore CA1422, CS0618
            if (confirm is null) return;
            confirm.AddFlags(ActivityFlags.NewTask);
            Report?.Invoke(Loc.L("Fertig geladen. Bestätige die Installation von Android."));
            context.StartActivity(confirm);
        }
        else if (status != (int)PackageInstallStatus.Success)
            Report?.Invoke(Loc.L("Update fehlgeschlagen: ") + (intent.GetStringExtra(PackageInstaller.ExtraStatusMessage) ?? status.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }
}
#endif
