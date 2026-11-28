using _Microsoft.Android.Resource.Designer;
using Android.Content;
using Android.OS;
using Android.Views;
using AndroidX.AppCompat.App;
using Toolbar = AndroidX.AppCompat.Widget.Toolbar;
using Google.Android.Material.Button;
using AlertDialog = Android.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;
using HabitTracker.Data;

namespace HabitTracker
{
    public class SettingsFragment : Fragment
    {
        private const string PrefsName = "HabitTrackerPrefs";
        private const string ThemeKey = "app_theme";
        private const string ThemeDark = "dark";
        private const string ThemeLight = "light";
        private const int ImportRequestCode = 1001;
        private const int ExportRequestCode = 1003;
        private const string ReminderEnabledKey = "reminder_enabled";
        private const string ReminderHourKey = "reminder_hour";
        private const string ReminderMinuteKey = "reminder_minute";
        private const int NotificationPermissionRequestCode = 1002;

        private MaterialButton? _toggleThemeButton;
        private MaterialButton? _reminderButton;
        private TextView? _notificationWarning;
        private Database? _database;
        private string? _pendingExportJson;

        public override View? OnCreateView(LayoutInflater inflater, ViewGroup? container, Bundle? savedInstanceState)
        {
            var view = inflater.Inflate(ResourceConstant.Layout.fragment_settings, container, false);

            _database = Database.Shared;

            var toolbar = view?.FindViewById<Toolbar>(ResourceConstant.Id.settings_toolbar);
            if (toolbar != null)
            {
                toolbar.InflateMenu(ResourceConstant.Menu.settings_toolbar_menu);
                UpdateThemeIcon(toolbar);
                toolbar.MenuItemClick += (_, e) =>
                {
                    if (e.Item?.ItemId == ResourceConstant.Id.action_toggle_theme)
                        ToggleTheme(toolbar);
                };
            }

            _toggleThemeButton = view?.FindViewById<MaterialButton>(ResourceConstant.Id.toggle_theme_button);
            if (_toggleThemeButton != null)
            {
                UpdateThemeButtonText();
                _toggleThemeButton.Click += (_, _) => ToggleTheme(toolbar);
            }

            var changeLanguageButton = view?.FindViewById<MaterialButton>(ResourceConstant.Id.change_language_button);
            if (changeLanguageButton != null)
                changeLanguageButton.Click += (_, _) => ShowLanguageDialog();

            _reminderButton = view?.FindViewById<MaterialButton>(ResourceConstant.Id.daily_reminder_button);
            if (_reminderButton != null)
            {
                UpdateReminderButtonText();
                _reminderButton.Click += (_, _) => OnReminderButtonClick();
            }

            // Reminders are useless while notifications are blocked; say so and link to the fix
            _notificationWarning = view?.FindViewById<TextView>(ResourceConstant.Id.notification_warning);
            if (_notificationWarning != null)
                _notificationWarning.Click += (_, _) => OpenNotificationSettings();

            var exportButton = view?.FindViewById<MaterialButton>(ResourceConstant.Id.export_data_button);
            if (exportButton != null)
                exportButton.Click += (_, _) => UiSafe.Run(Context, ExportDataAsync);

            var importButton = view?.FindViewById<MaterialButton>(ResourceConstant.Id.import_data_button);
            if (importButton != null)
                importButton.Click += (_, _) => LaunchImportPicker();

            return view;
        }

        public override void OnResume()
        {
            base.OnResume();
            UpdateNotificationWarning();
        }

        public override void OnHiddenChanged(bool hidden)
        {
            base.OnHiddenChanged(hidden);
            if (!hidden) UpdateNotificationWarning();
        }

#pragma warning disable CS0618, CS0672
        public override void OnRequestPermissionsResult(int requestCode, string[] permissions,
            Android.Content.PM.Permission[] grantResults)
        {
            base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
            UpdateNotificationWarning();
        }
#pragma warning restore CS0618, CS0672

        private void UpdateNotificationWarning() => UiSafe.Run(Context, async () =>
        {
            if (Activity == null || _notificationWarning == null) return;
            var anyReminder = ReminderScheduler.IsDailyEnabled(Activity) ||
                              (await Database.Shared.GetHabitsAsync()).Any(h => h.ReminderMinutes.HasValue);
            var blocked = anyReminder && !ReminderScheduler.NotificationsAllowed(Activity);
            Activity?.RunOnUiThread(() =>
                _notificationWarning?.Visibility = blocked ? ViewStates.Visible : ViewStates.Gone);
        });

        private void OpenNotificationSettings()
        {
            if (Activity == null) return;
            var intent = new Intent(Android.Provider.Settings.ActionAppNotificationSettings);
            intent.PutExtra(Android.Provider.Settings.ExtraAppPackage, Activity.PackageName);
            StartActivity(intent);
        }

        private bool IsDarkModeActive()
        {
            if (Activity == null) return false;
            var prefs = Activity.GetSharedPreferences(PrefsName, FileCreationMode.Private);
            var savedTheme = prefs?.GetString(ThemeKey, null);
            if (savedTheme != null) return savedTheme == ThemeDark;
            var nightModeFlags = Resources?.Configuration?.UiMode & Android.Content.Res.UiMode.NightMask;
            return nightModeFlags == Android.Content.Res.UiMode.NightYes;
        }

        private void UpdateThemeButtonText()
        {
            if (_toggleThemeButton == null) return;
            _toggleThemeButton.Text = IsDarkModeActive()
                ? GetString(ResourceConstant.String.switch_to_light_mode)
                : GetString(ResourceConstant.String.switch_to_dark_mode);
        }

        private void UpdateThemeIcon(Toolbar? toolbar)
        {
            var menuItem = toolbar?.Menu?.FindItem(ResourceConstant.Id.action_toggle_theme);
            if (menuItem == null) return;
            menuItem.SetIcon(IsDarkModeActive() ? ResourceConstant.Drawable.ic_sun : ResourceConstant.Drawable.ic_moon);
        }

        private void ToggleTheme(Toolbar? toolbar)
        {
            if (Activity == null) return;
            var isDark = IsDarkModeActive();
            var newTheme = isDark ? ThemeLight : ThemeDark;
            var prefs = Activity.GetSharedPreferences(PrefsName, FileCreationMode.Private);
            prefs?.Edit()?.PutString(ThemeKey, newTheme)?.Commit();
            AppCompatDelegate.DefaultNightMode = newTheme == ThemeDark
                ? AppCompatDelegate.ModeNightYes : AppCompatDelegate.ModeNightNo;
            Activity.Recreate();
        }

        private void ShowLanguageDialog()
        {
            if (Activity == null) return;
            var languages = new[] { "Қазақша", "English", "Русский" };
            var languageCodes = new[] { "kk", "en", "ru" };
            var builder = new AlertDialog.Builder(Activity);
            builder.SetTitle(GetString(ResourceConstant.String.change_language));
            builder.SetItems(languages, (_, e) => SetLocale(languageCodes[e.Which]));
            builder.Show();
        }

        private void SetLocale(string langCode)
        {
            if (Activity == null) return;
            var prefs = Activity.GetSharedPreferences(PrefsName, FileCreationMode.Private);
            prefs?.Edit()?.PutString("app_language", langCode)?.Commit();
            Activity.Recreate();
        }

        private void UpdateReminderButtonText()
        {
            if (_reminderButton == null || Activity == null) return;
            var prefs = Activity.GetSharedPreferences(PrefsName, FileCreationMode.Private);
            if (prefs?.GetBoolean(ReminderEnabledKey, false) == true)
            {
                var time = $"{prefs.GetInt(ReminderHourKey, 20):D2}:{prefs.GetInt(ReminderMinuteKey, 0):D2}";
                _reminderButton.Text = string.Format(GetString(ResourceConstant.String.reminder_at), time);
            }
            else
            {
                _reminderButton.Text = GetString(ResourceConstant.String.reminder_off);
            }
        }

        private void OnReminderButtonClick()
        {
            if (Activity == null) return;
            var prefs = Activity.GetSharedPreferences(PrefsName, FileCreationMode.Private);
            if (prefs?.GetBoolean(ReminderEnabledKey, false) != true)
            {
                ShowReminderTimePicker();
                return;
            }
            var options = new[]
            {
                GetString(ResourceConstant.String.reminder_change_time),
                GetString(ResourceConstant.String.reminder_disable)
            };
            var builder = new AlertDialog.Builder(Activity);
            builder.SetTitle(GetString(ResourceConstant.String.daily_reminder));
            builder.SetItems(options, (_, e) =>
            {
                if (e.Which == 0) ShowReminderTimePicker();
                else DisableReminder();
            });
            builder.Show();
        }

        private void ShowReminderTimePicker()
        {
            if (Activity == null) return;
            var prefs = Activity.GetSharedPreferences(PrefsName, FileCreationMode.Private);
            var hour = prefs?.GetInt(ReminderHourKey, 20) ?? 20;
            var minute = prefs?.GetInt(ReminderMinuteKey, 0) ?? 0;
            new TimePickerDialog(Activity, (_, e) => EnableReminder(e.HourOfDay, e.Minute),
                hour, minute, Android.Text.Format.DateFormat.Is24HourFormat(Activity)).Show();
        }

        private void EnableReminder(int hour, int minute)
        {
            if (Activity == null) return;
            var prefs = Activity.GetSharedPreferences(PrefsName, FileCreationMode.Private);
            prefs?.Edit()?
                .PutBoolean(ReminderEnabledKey, true)?
                .PutInt(ReminderHourKey, hour)?
                .PutInt(ReminderMinuteKey, minute)?
                .Apply();
            ReminderScheduler.ScheduleDaily(Activity, hour, minute);
            UpdateReminderButtonText();
            UpdateNotificationWarning();

#pragma warning disable CA1416, CS0618
            if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu &&
                Activity.CheckSelfPermission(Android.Manifest.Permission.PostNotifications)
                    != Android.Content.PM.Permission.Granted)
            {
                RequestPermissions([Android.Manifest.Permission.PostNotifications], NotificationPermissionRequestCode);
            }
#pragma warning restore CA1416, CS0618
        }

        private void DisableReminder()
        {
            if (Activity == null) return;
            var prefs = Activity.GetSharedPreferences(PrefsName, FileCreationMode.Private);
            prefs?.Edit()?.PutBoolean(ReminderEnabledKey, false)?.Apply();
            ReminderScheduler.CancelDaily(Activity);
            UpdateReminderButtonText();
            UpdateNotificationWarning();
        }

        private async Task ExportDataAsync()
        {
            if (Activity == null || _database == null) return;
            try
            {
                var prefs = Activity.GetSharedPreferences(PrefsName, FileCreationMode.Private);
                var settings = new AppSettings
                {
                    ReminderEnabled = prefs?.GetBoolean(ReminderEnabledKey, false) ?? false,
                    ReminderHour = prefs?.GetInt(ReminderHourKey, 20) ?? 20,
                    ReminderMinute = prefs?.GetInt(ReminderMinuteKey, 0) ?? 0,
                    Language = prefs?.GetString("app_language", null)
                };
                _pendingExportJson = BackupSerializer.Serialize(await _database.ExportAsync(settings));

                Activity.RunOnUiThread(() =>
                {
                    // A dated default name keeps earlier backups instead of overwriting one file
                    var intent = new Intent(Intent.ActionCreateDocument);
                    intent.AddCategory(Intent.CategoryOpenable);
                    intent.SetType("application/json");
                    intent.PutExtra(Intent.ExtraTitle, BackupSerializer.SuggestedFileName(DateTime.Now));
#pragma warning disable CS0618
                    StartActivityForResult(intent, ExportRequestCode);
#pragma warning restore CS0618
                });
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error("HabitTracker", ex.ToString());
                Activity.RunOnUiThread(() =>
                    Toast.MakeText(Activity, GetString(ResourceConstant.String.export_error), ToastLength.Short)?.Show());
            }
        }

        private async Task WriteExportToUriAsync(Android.Net.Uri uri)
        {
            var json = _pendingExportJson;
            _pendingExportJson = null;
            if (Activity == null || string.IsNullOrEmpty(json)) return;
            try
            {
                var stream = Activity.ContentResolver?.OpenOutputStream(uri);
                if (stream == null) throw new InvalidOperationException("Could not open output stream.");
                await using (stream)
                await using (var writer = new StreamWriter(stream))
                    await writer.WriteAsync(json);

                Activity.RunOnUiThread(() =>
                    Toast.MakeText(Activity, GetString(ResourceConstant.String.export_success), ToastLength.Long)?.Show());
            }
            catch
            {
                Activity.RunOnUiThread(() =>
                    Toast.MakeText(Activity, GetString(ResourceConstant.String.export_error), ToastLength.Short)?.Show());
            }
        }

        private void LaunchImportPicker()
        {
            var intent = new Intent(Intent.ActionOpenDocument);
            intent.AddCategory(Intent.CategoryOpenable);
            intent.SetType("application/json");
#pragma warning disable CS0618
            StartActivityForResult(intent, ImportRequestCode);
#pragma warning restore CS0618
        }

#pragma warning disable CS0618, CS0672
        public override void OnActivityResult(int requestCode, int resultCode, Intent? data)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            if (resultCode != (int)Result.Ok || data?.Data == null) return;

            if (requestCode == ExportRequestCode)
            {
                UiSafe.Run(Context, () => WriteExportToUriAsync(data.Data));
                return;
            }
            if (requestCode != ImportRequestCode) return;
            UiSafe.Run(Context, () => ReadAndConfirmImportAsync(data.Data));
        }
#pragma warning restore CS0618, CS0672

        // The whole file is read and validated before anything is deleted; only a
        // well-formed backup reaches the confirmation, and the replace itself is one
        // database transaction, so a failure leaves the current data untouched.
        private async Task ReadAndConfirmImportAsync(Android.Net.Uri uri)
        {
            if (Activity == null || _database == null) return;
            ExportData data;
            try
            {
                var stream = Activity.ContentResolver?.OpenInputStream(uri)
                             ?? throw new InvalidOperationException("Could not open file stream.");
                string json;
                await using (stream)
                using (var reader = new StreamReader(stream))
                    json = await reader.ReadToEndAsync();
                data = BackupSerializer.Parse(json);
            }
            catch (Exception ex)
            {
                Android.Util.Log.Warn("HabitTracker", ex.ToString());
                var message = ex is BackupFormatException { Error: BackupError.NewerVersion }
                    ? ResourceConstant.String.import_newer_version
                    : ResourceConstant.String.import_error;
                Activity.RunOnUiThread(() => Toast.MakeText(Activity, GetString(message), ToastLength.Long)?.Show());
                return;
            }

            Activity.RunOnUiThread(() =>
            {
                if (Activity == null) return;
                var confirmBuilder = new AlertDialog.Builder(Activity);
                confirmBuilder.SetTitle(GetString(ResourceConstant.String.import_confirm_title));
                confirmBuilder.SetMessage(string.Format(GetString(ResourceConstant.String.import_confirm_message),
                    data.Habits.Count, data.Completions.Count));
                confirmBuilder.SetPositiveButton(GetString(ResourceConstant.String.ok),
                    (_, _) => UiSafe.Run(Context, () => ImportDataAsync(data)));
                confirmBuilder.SetNegativeButton(GetString(ResourceConstant.String.cancel), (_, _) => { });
                confirmBuilder.Show();
            });
        }

        private async Task ImportDataAsync(ExportData data)
        {
            if (Activity == null || _database == null) return;
            try
            {
                await _database.ImportAsync(data);
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error("HabitTracker", ex.ToString());
                Activity?.RunOnUiThread(() =>
                    Toast.MakeText(Activity, GetString(ResourceConstant.String.import_failed_unchanged), ToastLength.Long)?.Show());
                return;
            }

            ReminderScheduler.SyncHabitReminders(Context);
            if (Context != null) HabitWidgetProvider.RequestUpdate(Context);
            Activity?.RunOnUiThread(() =>
            {
                if (Activity == null) return;
                Toast.MakeText(Activity, GetString(ResourceConstant.String.import_success), ToastLength.Short)?.Show();
                var languageChanged = data.Settings != null && ApplyImportedSettings(data.Settings);
                UpdateReminderButtonText();
                UpdateNotificationWarning();
                // A different language only takes effect after the activity is recreated
                if (languageChanged) Activity.Recreate();
            });
        }

        // Returns true when the app language changed
        private bool ApplyImportedSettings(AppSettings settings)
        {
            if (Context == null) return false;
            var prefs = Context.GetSharedPreferences(PrefsName, FileCreationMode.Private);
            var editor = prefs?.Edit();
            if (editor == null) return false;
            var languageChanged = !string.IsNullOrEmpty(settings.Language) &&
                                  settings.Language != prefs!.GetString("app_language", null);

            editor.PutBoolean("reminder_enabled", settings.ReminderEnabled);
            editor.PutInt("reminder_hour", settings.ReminderHour);
            editor.PutInt("reminder_minute", settings.ReminderMinute);
            if (!string.IsNullOrEmpty(settings.Language))
                editor.PutString("app_language", settings.Language);
            editor.Apply();

            if (settings.ReminderEnabled)
                ReminderScheduler.ScheduleDaily(Context, settings.ReminderHour, settings.ReminderMinute);
            else
                ReminderScheduler.CancelDaily(Context);
            return languageChanged;
        }
    }
}
