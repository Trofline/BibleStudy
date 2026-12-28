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
        BibleStudy.App.ReadingAlarm.ListenForTaps();
        UseFullFrameRate();   // before Avalonia sets up its platform: it takes this timer instead of making its own
        return base.CustomizeAppBuilder(builder).WithInterFont();
    }

    static CADisplayLink? _link;
    static NSObject? _linkPause, _linkResume;
    static double _frameAt, _frameTime;   // seconds: when the frame being made is shown, and how long one frame lasts now (written by the display link's thread)

    static DrawingThread? _drawing;

    sealed class DrawingThread(Action run) : NSThread
    {
        public override void Main() => run();
    }

    [System.Runtime.InteropServices.DllImport("/usr/lib/libSystem.dylib", EntryPoint = "qos_class_self")]
    static extern uint CurrentClass();

    /// <summary>
    /// ProMotion: an iPhone draws an app at only 60 frames a second unless the app says it wants more (Info.plist CADisableMinimumFrameDurationOnPhone)
    /// and its display link asks for it. Avalonia's timer (Avalonia.iOS.DisplayLinkTimer) makes its display link without a frame rate and keeps it
    /// in a local variable only, so it could not be reached afterwards: the app stayed at 60 frames on a 120 Hz screen and felt slower than it is.
    /// Avalonia makes its timer only when there is none yet (Platform.Timer); so one is put there first: the same timer class, ticked by our own
    /// display link that asks for the full rate. Best effort: when Avalonia changes, nothing is set and Avalonia makes its own timer as before.
    /// <para>
    /// The same link is the clock of the glides (FrameClock.PlatformVsync, as the Choreographer on Android): the time its frame reaches the
    /// screen. Without it a swipe glided by the moment the UI thread got to each frame, which wanders by a few milliseconds, and at 120 Hz
    /// (8.3 ms) the steps came out up to a third too long or too short: small stutters although no frame was lost. Phones with 60 Hz get it too.
    /// </para>
    /// </summary>
    static void UseFullFrameRate()
    {
        try
        {
            var max = (float)UIScreen.MainScreen.MaximumFramesPerSecond;
            if (!UIDevice.CurrentDevice.CheckSystemVersion(15, 0)) return;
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
            var told = false;
            var link = _link = CADisplayLink.Create(() =>
            {
                if (_link is { } l) { Volatile.Write(ref _frameAt, l.TargetTimestamp); Volatile.Write(ref _frameTime, l.TargetTimestamp - l.Timestamp); }
                if (!told) { told = true; Console.WriteLine($"[hz] display link: screen up to {max:0} Hz, now {1 / Math.Max(_frameTime, 0.001):0} Hz"); }
                tick();
            });
            // at least 80: with 60 as the lowest, iOS was free to go down to it while the page moves
            if (max > 60) link.PreferredFrameRateRange = new CAFrameRateRange { Minimum = Math.Min(80, max), Maximum = max, Preferred = max };
            // Avalonia draws on this thread. A .NET thread gets no class from iOS and refuses one later ([hz] in the simulator), so iOS could let
            // it wait or put it on a slow core while the phone is busy: the frame is late. An NSThread can be given the main thread's class
            _drawing = new DrawingThread(() =>
            {
                thread?.SetValue(timer, Thread.CurrentThread);
                Console.WriteLine($"[hz] drawing thread: class 0x{CurrentClass():x} (the main thread's is 0x21)");
                link.AddToRunLoop(NSRunLoop.Current, NSRunLoopMode.Common);
                NSRunLoop.Current.Run();
            }) { Name = "BibleStudy display link", QualityOfService = NSQualityOfService.UserInteractive };
            _drawing.Start();
            // in the background nothing is drawn: the link rests (as Avalonia's own does)
            _linkPause = UIApplication.Notifications.ObserveDidEnterBackground((_, _) => link.Paused = true);
            _linkResume = UIApplication.Notifications.ObserveWillEnterForeground((_, _) => link.Paused = false);
            slot.SetValue(null, timer);
            BibleStudy.App.FrameClock.PlatformVsync = () => Volatile.Read(ref _frameAt) is > 0 and var at ? TimeSpan.FromSeconds(at) : null;
            BibleStudy.App.FrameMeter.PlatformRefreshHz = () => Volatile.Read(ref _frameTime) is > 0.001 and var time ? 1 / time : null;
        }
        catch (Exception e) { Console.WriteLine("[hz] Avalonia's own timer (60 Hz): " + e.Message); }
    }

    // The app runs in a scene (Avalonia 12): iOS then does not call the app delegate's own background and foreground methods.
    // The notifications of the application come in any case.
    readonly NSObject _toBackground, _toFront, _quitting;

    public AppDelegate()
    {
        _toBackground = NSNotificationCenter.DefaultCenter.AddObserver(UIApplication.DidEnterBackgroundNotification, _ => WentToBackground());
        _toFront = NSNotificationCenter.DefaultCenter.AddObserver(UIApplication.DidBecomeActiveNotification, _ => BibleStudy.App.App.CameToFront());
        _quitting = NSNotificationCenter.DefaultCenter.AddObserver(UIApplication.WillTerminateNotification, _ => BibleStudy.App.App.Quitting());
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
