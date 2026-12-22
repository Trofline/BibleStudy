#if IOS
using System.Runtime.InteropServices;
using Foundation;

namespace BibleStudy.App;

/// <summary>
/// The way to the Live Activity (lock screen and Dynamic Island). Apple offers it to Swift only: a small Swift library (Widget/LiveBridge.swift, built
/// by the IPA workflow into Frameworks/BibleStudyLive.framework) starts, updates and ends it, the widget extension draws it. The state goes along with
/// the call, so neither a shared folder nor an entitlement is needed. Without the library (a build without the widget) there simply is none.
/// </summary>
static class IosLiveActivity
{
    const string Lib = "BibleStudyLive";

    [DllImport(Lib)] static extern int bs_live_available();
    [DllImport(Lib)] static extern int bs_live_show([MarshalAs(UnmanagedType.LPUTF8Str)] string json);
    [DllImport(Lib)] static extern void bs_live_end();

    /// <summary>iOS 17 or later, and the app carries the library and the extension that draws it (SideStore can leave the extension out).</summary>
    public static bool Supported { get; } = Look();

    static bool Look()
    {
        try
        {
            var app = NSBundle.MainBundle.BundlePath;
            var lib = Path.Combine(app, "Frameworks", Lib + ".framework", Lib);
            if (!UIKit.UIDevice.CurrentDevice.CheckSystemVersion(17, 0) || !File.Exists(lib) || !Directory.Exists(Path.Combine(app, "PlugIns", "BibleStudyWidget.appex"))) return false;
            NativeLibrary.SetDllImportResolver(typeof(IosLiveActivity).Assembly, (name, _, _) => name == Lib ? NativeLibrary.Load(lib) : IntPtr.Zero);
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

    public static void End()
    {
        try { bs_live_end(); Console.WriteLine("[live] end"); }
        catch (Exception ex) { ErrorLog.Write(ex); }
    }
}
#endif
