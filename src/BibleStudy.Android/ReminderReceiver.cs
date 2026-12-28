using System.Globalization;
using System.Text.Json;
using Android.App;
using Android.Content;
using BibleStudy.Core;

// the Android project builds into the namespace BibleStudy.App, so its generated Resource class lives there
using Resource = BibleStudy.App.Resource;

namespace BibleStudy.Droid;

/// <summary>
/// The reminder to read while the app is closed. The app writes down when to remind and on which day something was read last (a small file) and sets
/// an alarm; Android wakes this receiver at that time, it shows the notification unless a chapter was read that day, and sets the alarm of the next
/// day. Android forgets alarms when the phone restarts: after that, after an update of the app and when the clock is changed, it is set again.
/// </summary>
[BroadcastReceiver(Name = "de.trofline.biblestudy.ReminderReceiver", Exported = false)]
[IntentFilter(new[] { Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced, Intent.ActionTimeChanged, Intent.ActionTimezoneChanged })]
public class ReminderReceiver : BroadcastReceiver
{
    /// <param name="Time">"19:30".</param>
    /// <param name="ReadOn">The day a chapter was read last, or null.</param>
    public sealed record Plan(string Time, DateOnly? ReadOn, string Text, string Channel);

    const string Fire = "de.trofline.biblestudy.REMIND", ChannelId = "reading", FileName = "reminder.json";
    const int Id = 1;

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || Read(context) is not { } plan || ReadingReminder.ParseTime(plan.Time) is not { } time) return;
        // in front the app reminds by itself, with its own bar
        if (intent?.Action == Fire && !BibleStudy.App.App.InFront && ReadingReminder.Due(DateTime.Now, plan.Time, plan.ReadOn)) Show(context, plan);
        SetAlarm(context, plan, time);
    }

    /// <summary>The app tells when to remind; null: not at all.</summary>
    public static void Set(Context context, Plan? plan)
    {
        var path = PathOf(context);
        if (plan is null || ReadingReminder.ParseTime(plan.Time) is not { } time)
        {
            File.Delete(path);
            Alarms(context)?.Cancel(FireIntent(context)!);
            return;
        }
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(plan));
        File.Move(path + ".tmp", path, true);
        SetAlarm(context, plan, time);
    }

    public static bool Allowed(Context context) => Notifications(context) is { } n && n.AreNotificationsEnabled()
        && n.GetNotificationChannel(ChannelId)?.Importance != NotificationImportance.None;

    public static void Clear(Context context) => Notifications(context)?.Cancel(Id);

    static void SetAlarm(Context context, Plan plan, TimeSpan time)
    {
        if (Alarms(context) is not { } alarms || FireIntent(context) is not { } fire) return;
        var at = ReadingReminder.Next(DateTime.Now, time, plan.ReadOn, 1)[0];
        var ms = new DateTimeOffset(at).ToUnixTimeMilliseconds();
        // to the minute and also while the phone sleeps; without the permission for that Android may take some minutes longer
        if (!OperatingSystem.IsAndroidVersionAtLeast(31) || alarms.CanScheduleExactAlarms()) alarms.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, ms, fire);
        else alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, ms, fire);
        Console.WriteLine($"[remind] planned: {at:yyyy-MM-dd HH:mm}");
    }

    static void Show(Context context, Plan plan)
    {
        if (Notifications(context) is not { } notifications) return;
        notifications.CreateNotificationChannel(new NotificationChannel(ChannelId, plan.Channel, NotificationImportance.High));   // (does nothing when it is there)
        var open = new Intent(context, typeof(MainActivity));
        open.SetAction(TodayWidget.Extra + ".read");
        open.PutExtra(TodayWidget.Extra, "read");
        open.AddFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop);
        var note = new Notification.Builder(context, ChannelId)
            .SetSmallIcon(Resource.Drawable.ic_reminder)!
            .SetContentTitle("BibleStudy")!
            .SetContentText(plan.Text)!
            .SetCategory(Notification.CategoryReminder)!
            .SetAutoCancel(true)!
            .SetContentIntent(PendingIntent.GetActivity(context, 3, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable))!
            .Build();
        notifications.Notify(Id, note);
        Console.WriteLine("[remind] shown");
    }

    static Plan? Read(Context context)
    {
        try { return File.Exists(PathOf(context)) ? JsonSerializer.Deserialize<Plan>(File.ReadAllText(PathOf(context))) : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    static string PathOf(Context context) => Path.Combine(context.FilesDir!.AbsolutePath, FileName);
    static AlarmManager? Alarms(Context context) => (AlarmManager?)context.GetSystemService(Context.AlarmService);
    static NotificationManager? Notifications(Context context) => (NotificationManager?)context.GetSystemService(Context.NotificationService);

    static PendingIntent? FireIntent(Context context) =>
        PendingIntent.GetBroadcast(context, 0, new Intent(context, typeof(ReminderReceiver)).SetAction(Fire), PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
}
