using _Microsoft.Android.Resource.Designer;
using Android.Content;
using Android.Views;
using AndroidX.AppCompat.App;
using Google.Android.Material.BottomNavigation;
using Google.Android.Material.Navigation;
using HabitTracker.Data;
using Java.Util;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace HabitTracker;

[Activity(Label = "@string/app_name", Theme = "@style/AppTheme", MainLauncher = true)]
public class MainActivity : AppCompatActivity, NavigationBarView.IOnItemSelectedListener
{
    private const string ExtraOpenTab = "open_tab";
    private const string TabTracker = "tracker";

    private BottomNavigationView? _navigation;
    private Database? _database;
    private HabitsFragment? _habitsFragment;
    private TrackerFragment? _trackerFragment;
    private StatisticsFragment? _statisticsFragment;
    private SettingsFragment? _settingsFragment;
    private Fragment? _activeFragment;

    private void ApplyPersistedNightMode()
    {
        var prefs = GetSharedPreferences("HabitTrackerPrefs", FileCreationMode.Private);
        var savedTheme = prefs?.GetString("app_theme", null);
        var nightMode = savedTheme switch
        {
            "dark" => AppCompatDelegate.ModeNightYes,
            "light" => AppCompatDelegate.ModeNightNo,
            _ => AppCompatDelegate.ModeNightFollowSystem
        };
        AppCompatDelegate.DefaultNightMode = nightMode;
    }

    protected override void AttachBaseContext(Context? @base)
    {
        if (@base == null)
        {
            base.AttachBaseContext(@base);
            return;
        }
        var prefs = @base.GetSharedPreferences("HabitTrackerPrefs", FileCreationMode.Private);
        var lang = prefs?.GetString("app_language", null);
        if (lang == null)
        {
            base.AttachBaseContext(@base);
            return;
        }
        var locale = Locale.ForLanguageTag(lang)!;
        Locale.Default = locale;
        var dotnetCulture = new System.Globalization.CultureInfo(lang);
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = dotnetCulture;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = dotnetCulture;
        var config = new Android.Content.Res.Configuration(@base.Resources!.Configuration);
        config.SetLocale(locale);
        base.AttachBaseContext(@base.CreateConfigurationContext(config));
    }

    public override void ApplyOverrideConfiguration(Android.Content.Res.Configuration? overrideConfiguration)
    {
        if (overrideConfiguration != null)
        {
            var prefs = GetSharedPreferences("HabitTrackerPrefs", FileCreationMode.Private);
            var lang = prefs?.GetString("app_language", null);
            if (lang != null)
                overrideConfiguration.SetLocale(Locale.ForLanguageTag(lang));
        }
        base.ApplyOverrideConfiguration(overrideConfiguration);
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        ApplyPersistedNightMode();

        // One process-wide connection, shared with the widget and receivers. Activity
        // recreation (theme/language change) reuses it instead of opening another.
        _database = Database.Shared;

        base.OnCreate(savedInstanceState);
        SetContentView(ResourceConstant.Layout.activity_main);

        // Alarms do not survive reboots or reinstalls; re-arm reminders and the midnight refresh
        ReminderScheduler.RescheduleAll(this);

        _navigation = FindViewById<BottomNavigationView>(ResourceConstant.Id.bottom_navigation);
        if (_navigation == null) return;
        _navigation.SetOnItemSelectedListener(this);

        if (savedInstanceState != null)
        {
            // Re-bind references to the fragments the FragmentManager restored,
            // so navigation reuses them instead of stacking new instances.
            _trackerFragment = (TrackerFragment?)SupportFragmentManager.FindFragmentByTag(nameof(TrackerFragment));
            _habitsFragment = (HabitsFragment?)SupportFragmentManager.FindFragmentByTag(nameof(HabitsFragment));
            _statisticsFragment = (StatisticsFragment?)SupportFragmentManager.FindFragmentByTag(nameof(StatisticsFragment));
            _settingsFragment = (SettingsFragment?)SupportFragmentManager.FindFragmentByTag(nameof(SettingsFragment));
            _activeFragment = new Fragment?[] { _trackerFragment, _habitsFragment, _statisticsFragment, _settingsFragment }
                .FirstOrDefault(f => f is { IsHidden: false });
            return;
        }
        _trackerFragment = new TrackerFragment(_database);
        ShowFragment(_trackerFragment);
        _navigation.SelectedItemId = ResourceConstant.Id.navigation_tracker;

        ShowOnboardingIfFirstRun();
    }

    // Widget and notification taps open the Tracker on today's date
    public static Intent CreateOpenTrackerIntent(Context context)
    {
        var intent = new Intent(context, typeof(MainActivity));
        intent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        intent.PutExtra(ExtraOpenTab, TabTracker);
        return intent;
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        if (intent?.GetStringExtra(ExtraOpenTab) != TabTracker || _navigation == null) return;
        _navigation.SelectedItemId = ResourceConstant.Id.navigation_tracker;
        _trackerFragment?.ShowDate(DateTime.Today);
    }

    private void ShowOnboardingIfFirstRun()
    {
        var prefs = GetSharedPreferences("HabitTrackerPrefs", FileCreationMode.Private);
        if (prefs?.GetBoolean("onboarding_completed", false) == true) return;

        var steps = new[]
        {
            (GetString(ResourceConstant.String.onboarding_title_1), GetString(ResourceConstant.String.onboarding_desc_1)),
            (GetString(ResourceConstant.String.onboarding_title_2), GetString(ResourceConstant.String.onboarding_desc_2)),
            (GetString(ResourceConstant.String.onboarding_title_3), GetString(ResourceConstant.String.onboarding_desc_3))
        };
        ShowOnboardingStep(steps, 0);
    }

    private AndroidX.AppCompat.App.AlertDialog? _onboardingDialog;

    private void ShowOnboardingStep((string title, string desc)[] steps, int index)
    {
        _onboardingDialog?.Dismiss();

        var isLast = index == steps.Length - 1;
        var builder = new AndroidX.AppCompat.App.AlertDialog.Builder(this);
        builder.SetTitle(steps[index].title);
        builder.SetMessage(steps[index].desc);
        builder.SetCancelable(false);

        if (isLast)
        {
            builder.SetPositiveButton(GetString(ResourceConstant.String.get_started), (_, _) =>
            {
                var prefs = GetSharedPreferences("HabitTrackerPrefs", FileCreationMode.Private);
                prefs?.Edit()?.PutBoolean("onboarding_completed", true)?.Apply();
                _onboardingDialog = null;
            });
        }
        else
        {
            builder.SetPositiveButton(GetString(ResourceConstant.String.next), (_, _) =>
                ShowOnboardingStep(steps, index + 1));
        }

        if (index > 0)
        {
            builder.SetNegativeButton(GetString(ResourceConstant.String.back), (_, _) =>
                ShowOnboardingStep(steps, index - 1));
        }

        _onboardingDialog = builder.Show();
    }

    public bool OnNavigationItemSelected(IMenuItem item)
    {
        Fragment? fragment = item.ItemId switch
        {
            ResourceConstant.Id.navigation_habits => _habitsFragment ??= new HabitsFragment(_database!),
            ResourceConstant.Id.navigation_tracker => _trackerFragment ??= new TrackerFragment(_database!),
            ResourceConstant.Id.navigation_statistics => _statisticsFragment ??= new StatisticsFragment(_database!),
            ResourceConstant.Id.navigation_settings => _settingsFragment ??= new SettingsFragment(),
            _ => null
        };

        return ShowFragment(fragment);
    }

    private bool ShowFragment(Fragment? fragment)
    {
        if (fragment == null) return false;
        if (ReferenceEquals(fragment, _activeFragment)) return true;

        var tx = SupportFragmentManager.BeginTransaction();
        if (_activeFragment != null) tx.Hide(_activeFragment);

        if (!fragment.IsAdded)
            tx.Add(ResourceConstant.Id.fragment_container, fragment, fragment.GetType().Name);
        else
            tx.Show(fragment);

        _activeFragment = fragment;
        tx.CommitNow();
        return true;
    }
}