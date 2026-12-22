namespace BibleStudy.App;

/// <summary>
/// The short tap that is felt on a phone when something was marked, remembered or ticked off. The phone's own feedback is used, so it feels like the
/// rest of the system and stays silent where the person switched it off there. A computer has none: nothing happens.
/// </summary>
static class Haptics
{
#if ANDROID || IOS
    public static bool Supported => true;
#else
    public static bool Supported => false;
#endif

    /// <summary>Set from the settings; off = no tap at all.</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>One light tap: a verse marked or remembered, a chapter ticked off.</summary>
    public static void Tap() => Play(false);

    /// <summary>A small success: the last chapter of a book.</summary>
    public static void Success() => Play(true);

    static void Play(bool success)
    {
        if (!Enabled) return;
        try
        {
#if IOS
            if (success)
            {
                _success ??= new UIKit.UINotificationFeedbackGenerator();
                _success.NotificationOccurred(UIKit.UINotificationFeedbackType.Success);
            }
            else
            {
                _light ??= new UIKit.UIImpactFeedbackGenerator(UIKit.UIImpactFeedbackStyle.Light);
                _light.ImpactOccurred();
            }
#elif ANDROID
            // through a view: needs no permission and follows the "touch feedback" setting of the phone
            var kind = success && OperatingSystem.IsAndroidVersionAtLeast(30) ? Android.Views.FeedbackConstants.Confirm : Android.Views.FeedbackConstants.ContextClick;
            BibleStudy.Droid.MainActivity.Current?.Window?.DecorView?.PerformHapticFeedback(kind);
#endif
        }
        catch (Exception ex) { ErrorLog.Write(ex); }
    }

#if IOS
    static UIKit.UIImpactFeedbackGenerator? _light;
    static UIKit.UINotificationFeedbackGenerator? _success;
#endif
}
