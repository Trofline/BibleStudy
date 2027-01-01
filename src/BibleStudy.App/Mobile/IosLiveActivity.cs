#if IOS
using System.Runtime.InteropServices;
using AVFoundation;
using Foundation;

namespace BibleStudy.App;

/// <summary>
/// The way to the Live Activity (lock screen and Dynamic Island). Apple offers it to Swift only: a small Swift library (Widget/LiveBridge.swift, built
/// by the IPA workflow into Frameworks/BibleStudyLive.framework) starts, updates and ends it, the widget extension draws it. The state goes along with
/// the call, so neither a shared folder nor an entitlement is needed. Without the library (a build without the widget) there simply is none.
/// </summary>
static class IosLiveActivity
{
    internal const string Lib = "BibleStudyLive";

    [DllImport(Lib)] static extern int bs_live_available();
    [DllImport(Lib)] static extern int bs_live_show([MarshalAs(UnmanagedType.LPUTF8Str)] string json);
    [DllImport(Lib)] static extern void bs_live_end();
    [DllImport(Lib)] static extern void bs_live_end_now();
    [DllImport(Lib)] static extern void bs_widgets_reload();

    /// <summary>iOS 17 or later, and the app carries the library and the extension that draws it (SideStore can leave the extension out).</summary>
    public static bool Supported { get; } = Look();

    static bool Look()
    {
        try
        {
            var app = NSBundle.MainBundle.BundlePath;
            if (!UIKit.UIDevice.CurrentDevice.CheckSystemVersion(17, 0) || !IosFrameworks.Has(Lib) || !Directory.Exists(Path.Combine(app, "PlugIns", "BibleStudyWidget.appex"))) return false;
            Console.WriteLine($"[live] library there, allowed: {bs_live_available()}");
            return true;
        }
        catch (Exception ex) { ErrorLog.Write(ex); return false; }
    }

    /// <summary>Starts the activity (possible only while the app is in front) or changes the one that runs. False: not allowed, or not possible now.</summary>
    public static bool Show(string json)
    {
        try
        {
            var result = bs_live_show(json);
            Console.WriteLine($"[live] show: {result}");
            return result == 0;
        }
        catch (Exception ex) { ErrorLog.Write(ex); return false; }
    }

    /// <summary>Takes the activity away. iOS does that beside this thread: the app asks for the moment it needs, for it may be silent in the background now.</summary>
    public static void End()
    {
        try
        {
            var app = UIKit.UIApplication.SharedApplication;
            nint task = 0;
            void Done() { if (task != 0) app.EndBackgroundTask(task); task = 0; }
            task = app.BeginBackgroundTask("BibleStudy live end", Done);
            bs_live_end(); Console.WriteLine("[live] end");
            Task.Delay(1500).ContinueWith(_ => app.InvokeOnMainThread(Done));
        }
        catch (Exception ex) { ErrorLog.Write(ex); }
    }

    /// <summary>The same while the app is being closed: comes back when iOS has done it (two seconds at most).</summary>
    public static void EndNow()
    {
        try { bs_live_end_now(); Console.WriteLine("[live] end, app closed"); }
        catch (Exception ex) { ErrorLog.Write(ex); }
    }

    /// <summary>Tells iOS that the widgets have something new to show; otherwise they look by themselves every half hour.</summary>
    public static void ReloadWidgets()
    {
        if (!Supported) return;
        try { bs_widgets_reload(); }
        catch (Exception ex) { ErrorLog.Write(ex); }
    }

    static Action<bool>? _interrupted;
    static NSObject? _interruptObserver;

    /// <summary>True: something else took the sound (a phone call), iOS has paused the voice. False: that is over. Told on the main thread.</summary>
    public static event Action<bool> Interrupted
    {
        add
        {
            _interrupted += value;
            _interruptObserver ??= AVAudioSession.Notifications.ObserveInterruption((_, e) =>
            {
                var began = e.InterruptionType == AVAudioSessionInterruptionType.Began;
                UIKit.UIApplication.SharedApplication.InvokeOnMainThread(() => _interrupted?.Invoke(began));
            });
        }
        remove => _interrupted -= value;
    }
}
#endif
