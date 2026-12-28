#if ANDROID || IOS
using System.Globalization;
#if IOS
using Foundation;
using UserNotifications;
#endif
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// The reminder to read as a notification of the phone. An app that is closed runs nothing, so the phone itself is told ahead when to show it:
/// Android wakes a small receiver at the time (Android project, ReminderReceiver.cs), an iPhone gets one notification for each of the next days
/// and that of today is taken back once a chapter was read.
/// </summary>
static class ReadingAlarm
{
#if ANDROID
    static Android.Content.Context Context => Android.App.Application.Context;

    public static Task<bool> AllowedAsync() => Task.FromResult(BibleStudy.Droid.ReminderReceiver.Allowed(Context));

    /// <summary>Asks for the permission where Android has one for notifications (13 and later); true when they may be shown.</summary>
    public static async Task<bool> AskAsync()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33)) await BibleStudy.Droid.MainActivity.AskPermissionAsync(Android.Manifest.Permission.PostNotifications);
        return await AllowedAsync();
    }

    public static void OpenSettings()
    {
        var intent = new Android.Content.Intent(Android.Provider.Settings.ActionAppNotificationSettings);
        intent.PutExtra(Android.Provider.Settings.ExtraAppPackage, Context.PackageName);
        intent.AddFlags(Android.Content.ActivityFlags.NewTask);
        Context.StartActivity(intent);
    }

    /// <summary>Tells the phone when to remind (null: not at all) and on which day a chapter was read last.</summary>
    public static void Set(TimeSpan? time, DateOnly? readOn, string text) =>
        BibleStudy.Droid.ReminderReceiver.Set(Context, time is { } t ? new(t.ToString(@"hh\:mm", CultureInfo.InvariantCulture), readOn, text, L("Erinnerung zum Lesen")) : null);

    /// <summary>Takes a reminder that is still shown away.</summary>
    public static void Clear() => BibleStudy.Droid.ReminderReceiver.Clear(Context);
#else
    /// <summary>An iPhone keeps at most 64 notifications that are still to come. Every time the app is used they are planned anew.</summary>
    const int Days = 60;

    /// <summary>For the simulator run, where nobody can tap "Allow": notifications that need no permission (they only go to the notification centre).</summary>
    static readonly bool Test = Environment.GetEnvironmentVariable("BIBLESTUDY_REMINDTEST") == "1";

    static UNUserNotificationCenter Center => UNUserNotificationCenter.Current;

    public static async Task<bool> AllowedAsync() =>
        (await Center.GetNotificationSettingsAsync()).AuthorizationStatus is UNAuthorizationStatus.Authorized or UNAuthorizationStatus.Provisional;

    /// <summary>iOS asks the person once; after that it only gives the answer of then.</summary>
    public static async Task<bool> AskAsync()
    {
        var want = UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound;
        if (Test) want |= UNAuthorizationOptions.Provisional;
        return (await Center.RequestAuthorizationAsync(want)).Item1;
    }

    public static void OpenSettings()
    {
        if (NSUrl.FromString(UIKit.UIApplication.OpenSettingsUrlString) is { } url)
            UIKit.UIApplication.SharedApplication.OpenUrl(url, new UIKit.UIApplicationOpenUrlOptions(), null);
    }

    /// <summary>Tells the phone when to remind (null: not at all) and on which day a chapter was read last.</summary>
    public static void Set(TimeSpan? time, DateOnly? readOn, string text)
    {
        Center.RemoveAllPendingNotificationRequests();   // the app plans no others
        if (time is not { } t) return;
        var plan = ReadingReminder.Next(DateTime.Now, t, readOn, Days);
        foreach (var at in plan)
        {
            var content = new UNMutableNotificationContent { Title = "BibleStudy", Body = text, Sound = UNNotificationSound.Default };
            // the time on the clock, not a moment: it stays right after a journey or the change to summer time
            var when = new NSDateComponents { Year = at.Year, Month = at.Month, Day = at.Day, Hour = at.Hour, Minute = at.Minute };
            var request = UNNotificationRequest.FromIdentifier("read-" + at.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), content, UNCalendarNotificationTrigger.CreateTrigger(when, false));
            Center.AddNotificationRequest(request, error => { if (error is not null) Console.WriteLine("[remind] " + error.LocalizedDescription); });
        }
        Console.WriteLine($"[remind] planned: {plan.Count}, first {plan[0]:yyyy-MM-dd HH:mm}");
    }

    /// <summary>Takes a reminder that is still shown away.</summary>
    public static void Clear() => Center.GetDeliveredNotifications(shown =>
    {
        if (shown.Length == 0) return;
        Console.WriteLine($"[remind] shown while the app was closed: {shown.Length}");
        Center.RemoveAllDeliveredNotifications();
    });

    /// <summary>A tap on the reminder opens the reading. Set before the app has finished starting, or iOS does not hand over the tap that started it.</summary>
    public static void ListenForTaps() => Center.Delegate = _taps;

    static readonly Taps _taps = new();   // (iOS itself does not hold on to it)

    sealed class Taps : UNUserNotificationCenterDelegate
    {
        public override void DidReceiveNotificationResponse(UNUserNotificationCenter center, UNNotificationResponse response, Action completionHandler)
        {
            if (response.IsDefaultAction) App.OfferWidgetTap("read");
            completionHandler();
        }

        /// <summary>The app is in front: it reminds by itself, with its own bar.</summary>
        public override void WillPresentNotification(UNUserNotificationCenter center, UNNotification notification, Action<UNNotificationPresentationOptions> completionHandler) =>
            completionHandler(UNNotificationPresentationOptions.None);
    }
#endif
}
#endif
