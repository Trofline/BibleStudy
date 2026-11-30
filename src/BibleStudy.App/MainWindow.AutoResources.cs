using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The basic equipment comes by itself: a while after the start the program loads in the background what is marked <c>Basic</c> in the download
/// manager and not yet on the device – cross references, the Strong dictionary, the short lexicon, the other lexicons, text criticism and the
/// syntax of the original text, and on Windows FFmpeg for the camera. One after the other, quietly, with a line in the status bar. A phone leaves
/// out what is very big (the Hebrew syntax) and waits for Wi-Fi. Whatever fails is tried again at the next start. Switched off in the download
/// manager ("Grundausstattung automatisch laden").
/// </summary>
public partial class MainWindow
{
    bool _basicsRunning, _managerBusy;

    void InitAutoResources()
    {
        // automated tests and the phone audit run without network and must not fill the cache
        if (Environment.GetEnvironmentVariable("BIBLESTUDY_NOAUTOLOAD") == "1") return;
        DispatcherTimer.RunOnce(() => _ = LoadBasicsAsync(), TimeSpan.FromSeconds(30));
    }

    async Task LoadBasicsAsync()
    {
        if (_basicsRunning || _managerBusy || !_settings.AutoBasics || _exiting) return;
        if (_phone && OnMeteredNetwork()) return;   // mobile data: next start, or by hand in the download manager
        var todo = DownloadItems().Where(i => i.Basic && !(_phone && i.OnlyOnRequest) && !i.Installed()).ToList();
        if (todo.Count == 0) return;
        _basicsRunning = true;
        var done = 0;
        try
        {
            foreach (var item in todo)
            {
                if (_exiting || !_settings.AutoBasics || _managerBusy) break;
                var label = item.Label;
                StatusText.Text = L("Grundausstattung: {0} wird geladen …", label);
                try
                {
                    await item.Run(new Progress<string>(m => { if (!_exiting) StatusText.Text = L("Grundausstattung: {0} wird geladen … {1}", label, m); }), CancellationToken.None);
                    done++;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or InvalidOperationException) { }   // no network, a source that is down, a full disk: next start
                catch (Exception ex) { ErrorLog.Write(ex); }
            }
            if (!_exiting) StatusText.Text = done == todo.Count ? L("Grundausstattung geladen: alles ist jetzt auch ohne Internet da.") : "";
            if (done > 0) UpdateOfflineInfo();
        }
        finally { _basicsRunning = false; }
    }

    /// <summary>True on mobile data (or a hotspot that says it costs): there the basic equipment waits for Wi-Fi.</summary>
    static bool OnMeteredNetwork()
    {
#if ANDROID
        try
        {
            var cm = (Android.Net.ConnectivityManager?)Android.App.Application.Context.GetSystemService(Android.Content.Context.ConnectivityService);
            return cm?.IsActiveNetworkMetered ?? false;
        }
        catch (Java.Lang.Exception) { return false; }
#else
        return false;   // iPhone: iOS itself holds big downloads back in Low Data Mode
#endif
    }
}
