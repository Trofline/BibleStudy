using Avalonia;
using Avalonia.iOS;
using CoreAnimation;
using Foundation;
using UIKit;

namespace BibleStudy.iOS;

/// <summary>
/// BibleStudy for the iPhone: the whole program, built from the same sources as the desktop and Android versions (src/BibleStudy.App).
/// The main window becomes the one view of the app (see AppWindow); what only a PC has is left out with #if MOBILE.
/// </summary>
[Register("AppDelegate")]
public class AppDelegate : AvaloniaAppDelegate<BibleStudy.App.App>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        UseFullFrameRate();   // before Avalonia sets up its platform: it takes this timer instead of making its own
        return base.CustomizeAppBuilder(builder).WithInterFont();
    }

    static CADisplayLink? _link;
    static NSObject? _linkPause, _linkResume;

    /// <summary>
    /// ProMotion: an iPhone draws an app at only 60 frames a second unless the app says it wants more (Info.plist CADisableMinimumFrameDurationOnPhone)
    /// and its display link asks for it. Avalonia's timer (Avalonia.iOS.DisplayLinkTimer) makes its display link without a frame rate and keeps it
    /// in a local variable only, so it could not be reached afterwards: the app stayed at 60 frames on a 120 Hz screen and felt slower than it is.
    /// Avalonia makes its timer only when there is none yet (Platform.Timer); so one is put there first: the same timer class, ticked by our own
    /// display link that asks for the full rate. Best effort: when Avalonia changes, nothing is set and Avalonia makes its own timer as before.
    /// </summary>
    static void UseFullFrameRate()
    {
        try
        {
            var max = (float)UIScreen.MainScreen.MaximumFramesPerSecond;
            if (max <= 60 || !UIDevice.CurrentDevice.CheckSystemVersion(15, 0)) return;
            var asm = typeof(AvaloniaView).Assembly;
            const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var platform = asm.GetType("Avalonia.iOS.Platform");
            var timerType = asm.GetType("Avalonia.iOS.DisplayLinkTimer");
            var slot = platform?.GetField("Timer", Any | System.Reflection.BindingFlags.Static);
            var onTick = timerType?.GetMethod("OnLinkTick", Any | System.Reflection.BindingFlags.Instance, Type.EmptyTypes);
            var clock = timerType?.GetField("_st", Any | System.Reflection.BindingFlags.Instance);
            var thread = timerType?.GetField("<TimerThread>k__BackingField", Any | System.Reflection.BindingFlags.Instance);
            if (timerType is null || slot is null || onTick is null || clock is null || !slot.FieldType.IsAssignableFrom(timerType) || slot.GetValue(null) is not null) return;

            // the timer without its constructor (that would make the 60 Hz link); its clock and thread are set as the constructor would
            var timer = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(timerType);
            clock.SetValue(timer, System.Diagnostics.Stopwatch.StartNew());
            var tick = (Action)Delegate.CreateDelegate(typeof(Action), timer, onTick);
            var link = _link = CADisplayLink.Create(tick);
            link.PreferredFrameRateRange = new CAFrameRateRange { Minimum = 60, Maximum = max, Preferred = max };
            var worker = new Thread(() =>
            {
                link.AddToRunLoop(NSRunLoop.Current, NSRunLoopMode.Common);
                NSRunLoop.Current.Run();
            }) { IsBackground = true, Name = "BibleStudy display link" };
            thread?.SetValue(timer, worker);
            worker.Start();
            // in the background nothing is drawn: the link rests (as Avalonia's own does)
            _linkPause = UIApplication.Notifications.ObserveDidEnterBackground((_, _) => link.Paused = true);
            _linkResume = UIApplication.Notifications.ObserveWillEnterForeground((_, _) => link.Paused = false);
            slot.SetValue(null, timer);
        }
        catch (Exception) { /* Avalonia makes its own timer: 60 frames, as before */ }
    }

    // The app runs in a scene (Avalonia 12): iOS then does not call the app delegate's own background and foreground methods.
    // The notifications of the application come in any case.
    readonly NSObject _toBackground, _toFront;

    public AppDelegate()
    {
        _toBackground = NSNotificationCenter.DefaultCenter.AddObserver(UIApplication.DidEnterBackgroundNotification, _ => WentToBackground());
        _toFront = NSNotificationCenter.DefaultCenter.AddObserver(UIApplication.DidBecomeActiveNotification, _ => BibleStudy.App.App.CameToFront());
    }

    /// <summary>
    /// The app goes to the background (iOS may end it any time after this): everything is saved as when the desktop window closes, and iOS is asked
    /// for some more seconds, so what was just marked still goes to the other device before the app is frozen.
    /// </summary>
    static void WentToBackground()
    {
        var app = UIApplication.SharedApplication;
        nint task = 0;
        task = app.BeginBackgroundTask("BibleStudy sync", () => { if (task != 0) app.EndBackgroundTask(task); task = 0; });
        BibleStudy.App.App.SaveForBackground().ContinueWith(_ => app.InvokeOnMainThread(() => { if (task != 0) app.EndBackgroundTask(task); task = 0; }));
    }

    /// <summary>The address of a pairing QR code (biblestudy-sync://pair?k=…), opened from the camera app, or a link to a Bible passage (biblestudy://Joh3,16).</summary>
    [Export("application:openURL:options:")]
    public bool OpenUrl(UIApplication app, NSUrl url, NSDictionary options)
    {
        if (url.AbsoluteString is not { } s || !s.StartsWith("biblestudy", StringComparison.OrdinalIgnoreCase)) return false;
        BibleStudy.App.App.OfferLink(s);
        return true;
    }
}
