using _Microsoft.Android.Resource.Designer;
using Android.Content;
using AndroidX.Core.App;
using HabitTracker.Core;
using HabitTracker.Data;

namespace HabitTracker;

// Fires both the global daily reminder and per-habit reminders. Alarms are one-shot
// (repeating alarms get an 18h delivery window on modern Android), so each firing
// arms the next day's alarm before doing anything else.
[BroadcastReceiver(Exported = false)]
public class ReminderReceiver : BroadcastReceiver
{
    private const string ExtraHabitMinutes = "habit_reminder_minutes";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null) return;
        var habitMinutes = intent?.GetIntExtra(ExtraHabitMinutes, -1) ?? -1;
        var pendingResult = GoAsync();
        if (habitMinutes >= 0)
        {
            ReminderScheduler.ScheduleHabitAlarm(context, habitMinutes);
            _ = RunAsync(pendingResult, () => ShowHabitReminderAsync(context, habitMinutes));
        }
        else
        {
            ReminderScheduler.ScheduleDailyFromPrefs(context);
            _ = RunAsync(pendingResult, () => ShowDailyReminderAsync(context));
        }
    }

    private static async Task RunAsync(PendingResult? pendingResult, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            // A denied POST_NOTIFICATIONS permission or DB error must not crash the receiver
            Android.Util.Log.Warn("HabitTracker", ex.ToString());
        }
        finally
        {
            pendingResult?.Finish();
        }
    }

    private static async Task ShowDailyReminderAsync(Context context)
    {
        var database = Database.Shared;
        // Scheduled habits count as "left to do" even if the app wasn't opened today
        await database.EnsureScheduledCompletionsAsync(DateTime.Today);
        var completions = await database.GetHabitCompletionsForDateAsync(DateTime.Today);
        var pending = completions.Count(c => !c.CompletedDate.HasValue);
        // No nagging when everything tracked today is already done
        if (completions.Count > 0 && pending == 0) return;

        var localized = HabitWidgetProvider.GetLocalizedContext(context);
        var text = pending > 0
            ? string.Format(localized.GetString(ResourceConstant.String.reminder_text_pending), pending)
            : localized.GetString(ResourceConstant.String.reminder_text_generic);
        ReminderScheduler.Notify(context, localized, ReminderScheduler.DailyChannelId,
            ResourceConstant.String.reminder_channel_name, ReminderScheduler.DailyNotificationId,
            localized.GetString(ResourceConstant.String.app_name), text);
    }

    private static async Task ShowHabitReminderAsync(Context context, int minutes)
    {
        var database = Database.Shared;
        await database.EnsureScheduledCompletionsAsync(DateTime.Today);
        var habits = (await database.GetHabitsAsync()).Where(h => h.ReminderMinutes == minutes).ToList();
        if (habits.Count == 0) return;

        var completedToday = (await database.GetHabitCompletionsForDateAsync(DateTime.Today))
            .Where(c => c.CompletedDate.HasValue)
            .Select(c => c.HabitId)
            .ToHashSet();
        var pending = habits.Where(h => !completedToday.Contains(h.Id)).ToList();
        if (pending.Count == 0) return;

        var localized = HabitWidgetProvider.GetLocalizedContext(context);
        string title, text;
        if (pending.Count == 1)
        {
            title = pending[0].Name;
            text = localized.GetString(ResourceConstant.String.habit_reminder_single);
        }
        else
        {
            title = localized.GetString(ResourceConstant.String.app_name);
            text = string.Format(localized.GetString(ResourceConstant.String.habit_reminder_multiple),
                string.Join(", ", pending.Select(h => h.Name)));
        }
        ReminderScheduler.Notify(context, localized, ReminderScheduler.HabitChannelId,
            ResourceConstant.String.habit_reminder_channel_name, ReminderScheduler.HabitNotificationIdBase + minutes,
            title, text);
    }

    internal static Intent CreateHabitIntent(Context context, int minutes)
    {
        var intent = new Intent(context, typeof(ReminderReceiver));
        intent.PutExtra(ExtraHabitMinutes, minutes);
        return intent;
    }
}

public static class ReminderScheduler
{
    private const string PrefsName = "HabitTrackerPrefs";
    private const string ScheduledHabitTimesKey = "scheduled_habit_reminder_times";
    private const int DailyRequestCode = 0;
    private const int HabitRequestCodeBase = 1000;

    internal const string DailyChannelId = "daily_reminder";
    internal const string HabitChannelId = "habit_reminders";
    internal const int DailyNotificationId = 1;
    internal const int HabitNotificationIdBase = 1000;

    // ---- Global daily reminder -------------------------------------------

    public static void ScheduleDaily(Context context, int hour, int minute) =>
        SetAlarm(context, DateMath.NextOccurrence(DateTime.Now, hour * 60 + minute), DailyPendingIntent(context));

    public static void CancelDaily(Context context) =>
        GetAlarmManager(context)?.Cancel(DailyPendingIntent(context));

    // Alarms do not survive reboots or reinstalls, so this re-arms from saved prefs
    public static void ScheduleDailyFromPrefs(Context context)
    {
        var prefs = context.GetSharedPreferences(PrefsName, FileCreationMode.Private);
        if (prefs?.GetBoolean("reminder_enabled", false) != true) return;
        ScheduleDaily(context, prefs.GetInt("reminder_hour", 20), prefs.GetInt("reminder_minute", 0));
    }

    public static bool IsDailyEnabled(Context context) =>
        context.GetSharedPreferences(PrefsName, FileCreationMode.Private)?.GetBoolean("reminder_enabled", false) == true;

    private static PendingIntent DailyPendingIntent(Context context) =>
        PendingIntent.GetBroadcast(context, DailyRequestCode, new Intent(context, typeof(ReminderReceiver)),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;

    // ---- Per-habit reminders ---------------------------------------------

    // One alarm per distinct reminder time across active habits. Times that no
    // habit uses any more are cancelled. Call after any habit change.
    public static async Task SyncHabitRemindersAsync(Context context)
    {
        var habits = await Database.Shared.GetHabitsAsync();
        var times = habits.Where(h => h.ReminderMinutes.HasValue)
            .Select(h => h.ReminderMinutes!.Value)
            .ToHashSet();

        var prefs = context.GetSharedPreferences(PrefsName, FileCreationMode.Private);
        var previous = prefs?.GetStringSet(ScheduledHabitTimesKey, null)?
            .Select(s => int.TryParse(s, out var m) ? m : -1)
            .Where(m => m >= 0) ?? [];

        foreach (var stale in previous.Where(m => !times.Contains(m)))
            GetAlarmManager(context)?.Cancel(HabitPendingIntent(context, stale));
        foreach (var minutes in times)
            ScheduleHabitAlarm(context, minutes);

        prefs?.Edit()?.PutStringSet(ScheduledHabitTimesKey, times.Select(m => m.ToString()).ToList())?.Apply();
        HasHabitReminders = times.Count > 0;
    }

    public static bool HasHabitReminders { get; private set; }

    public static void SyncHabitReminders(Context? context)
    {
        if (context == null) return;
        var appContext = context.ApplicationContext ?? context;
        _ = Task.Run(async () =>
        {
            try { await SyncHabitRemindersAsync(appContext); }
            catch (Exception ex) { Android.Util.Log.Warn("HabitTracker", ex.ToString()); }
        });
    }

    internal static void ScheduleHabitAlarm(Context context, int minutes) =>
        SetAlarm(context, DateMath.NextOccurrence(DateTime.Now, minutes), HabitPendingIntent(context, minutes));

    private static PendingIntent HabitPendingIntent(Context context, int minutes) =>
        PendingIntent.GetBroadcast(context, HabitRequestCodeBase + minutes,
            ReminderReceiver.CreateHabitIntent(context, minutes),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;

    // ---- Shared helpers ---------------------------------------------------

    public static bool NotificationsAllowed(Context context) =>
        NotificationManagerCompat.From(context).AreNotificationsEnabled();

    // Re-arms everything: daily reminder, per-habit reminders, and the midnight refresh
    public static void RescheduleAll(Context context)
    {
        ScheduleDailyFromPrefs(context);
        DayChangeReceiver.Schedule(context);
        SyncHabitReminders(context);
    }

    private static AlarmManager? GetAlarmManager(Context context) =>
        (AlarmManager?)context.GetSystemService(Context.AlarmService);

    // A 10-minute window keeps delivery near the chosen time without needing the
    // SCHEDULE_EXACT_ALARM permission (it is also the OS minimum window)
    private static void SetAlarm(Context context, DateTime at, PendingIntent pendingIntent)
    {
        var triggerAt = new DateTimeOffset(at).ToUnixTimeMilliseconds();
        GetAlarmManager(context)?.SetWindow(AlarmType.RtcWakeup, triggerAt, 10 * 60 * 1000, pendingIntent);
    }

    internal static void Notify(Context context, Context localized, string channelId, int channelNameRes,
        int notificationId, string title, string text)
    {
        var manager = (NotificationManager?)context.GetSystemService(Context.NotificationService);
        manager?.CreateNotificationChannel(new NotificationChannel(channelId,
            localized.GetString(channelNameRes), NotificationImportance.Default));

        var contentIntent = PendingIntent.GetActivity(context, notificationId,
            MainActivity.CreateOpenTrackerIntent(context),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

        var notification = new NotificationCompat.Builder(context, channelId)
            .SetSmallIcon(ResourceConstant.Drawable.ic_habit)
            .SetContentTitle(title)
            .SetContentText(text)
            .SetStyle(new NotificationCompat.BigTextStyle().BigText(text))
            .SetContentIntent(contentIntent)
            .SetAutoCancel(true)
            .Build();
        NotificationManagerCompat.From(context).Notify(notificationId, notification);
    }
}

// Runs just after midnight: adds the new day's scheduled habits and refreshes the
// widget, so the home screen never shows yesterday's list into the morning.
[BroadcastReceiver(Exported = false)]
public class DayChangeReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null) return;
        Schedule(context);
        var pendingResult = GoAsync();
        _ = RefreshAsync(context, pendingResult);
    }

    private static async Task RefreshAsync(Context context, PendingResult? pendingResult)
    {
        try
        {
            await Database.Shared.EnsureScheduledCompletionsAsync(DateTime.Today);
            HabitWidgetProvider.RequestUpdate(context);
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("HabitTracker", ex.ToString());
        }
        finally
        {
            pendingResult?.Finish();
        }
    }

    public static void Schedule(Context context)
    {
        var manager = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        var pendingIntent = PendingIntent.GetBroadcast(context, 0, new Intent(context, typeof(DayChangeReceiver)),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        if (manager == null || pendingIntent == null) return;
        // Non-wakeup: it is delivered as soon as the screen turns on, which is when the widget is seen
        var at = DateTime.Today.AddDays(1).AddMinutes(1);
        manager.Set(AlarmType.Rtc, new DateTimeOffset(at).ToUnixTimeMilliseconds(), pendingIntent);
    }
}

// Alarms are cleared on reboot and invalidated by clock/time-zone changes and app updates
[BroadcastReceiver(Exported = true)]
[IntentFilter([Intent.ActionBootCompleted, Intent.ActionTimeChanged, Intent.ActionTimezoneChanged,
    Intent.ActionMyPackageReplaced])]
public class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null) return;
        var action = intent?.Action;
        if (action != Intent.ActionBootCompleted && action != Intent.ActionTimeChanged &&
            action != Intent.ActionTimezoneChanged && action != Intent.ActionMyPackageReplaced) return;
        ReminderScheduler.RescheduleAll(context);
        HabitWidgetProvider.RequestUpdate(context);
    }
}
