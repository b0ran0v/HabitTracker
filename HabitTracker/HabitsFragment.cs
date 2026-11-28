using _Microsoft.Android.Resource.Designer;
using Android.Views;
using HabitTracker.Data;
using AndroidX.RecyclerView.Widget;
using Android.Content;
using Android.Util;
using Google.Android.Material.TextField;
using AlertDialog = Android.App.AlertDialog;
using Android.Graphics.Drawables;
using System.Globalization;
using HabitTracker.Core;

namespace HabitTracker
{
    public class HabitsFragment(Database database) : AndroidX.Fragment.App.Fragment
    {
        // Required by the FragmentManager when restoring state (e.g. after Activity.Recreate)
        public HabitsFragment() : this(Database.Shared) { }

        private RecyclerView? _recyclerView;
        private View? _emptyState;
        private Button? _addButton;
        private Button? _manageCategoriesButton;
        private Button? _viewArchivedButton;
        private List<Habit> _habits = [];
        private HabitAdapter? _adapter;
        private ItemTouchHelper? _itemTouchHelper;
        private readonly Database _database = database;

        public override View? OnCreateView(LayoutInflater inflater, ViewGroup? container, Bundle? savedInstanceState)
        {
            return inflater.Inflate(ResourceConstant.Layout.fragment_habits, container, false);
        }

        public override void OnViewCreated(View view, Bundle? savedInstanceState)
        {
            base.OnViewCreated(view, savedInstanceState);

            _recyclerView = view.FindViewById<RecyclerView>(ResourceConstant.Id.habits_list);
            _emptyState = view.FindViewById<View>(ResourceConstant.Id.empty_state_habits);
            _addButton = view.FindViewById<Button>(ResourceConstant.Id.add_habit_button);
            _manageCategoriesButton = view.FindViewById<Button>(ResourceConstant.Id.manage_categories_button);
            _viewArchivedButton = view.FindViewById<Button>(ResourceConstant.Id.view_archived_button);

            if (_recyclerView != null)
            {
                _recyclerView.SetLayoutManager(new LinearLayoutManager(Activity));
                _adapter = new HabitAdapter(
                    onStartDrag: holder => _itemTouchHelper?.StartDrag(holder),
                    describe: DescribeHabit,
                    onEdit: EditAt,
                    onArchive: ArchiveAt,
                    onMoveBy: (position, delta) =>
                    {
                        if (_adapter?.MoveItem(position, position + delta) != true) return false;
                        PersistOrder();
                        return true;
                    });
                _recyclerView.SetAdapter(_adapter);

                if (_recyclerView.GetItemAnimator() is SimpleItemAnimator animator)
                    animator.SupportsChangeAnimations = false;

                var callback = new HabitSwipeCallback(
                    onArchive: ArchiveAt,
                    onEdit: EditAt,
                    onMove: (fromPos, toPos) => _adapter?.MoveItem(fromPos, toPos) ?? false,
                    onDragEnd: PersistOrder,
                    context: Context,
                    resetSwipe: ResetSwipeState);

                _itemTouchHelper = new ItemTouchHelper(callback);
                _itemTouchHelper.AttachToRecyclerView(_recyclerView);
            }

            if (_addButton != null)
                _addButton.Click += (_, _) => ShowHabitDialog(null);

            if (_manageCategoriesButton != null)
                _manageCategoriesButton.Click += (_, _) => ShowCategoriesDialog();

            if (_viewArchivedButton != null)
                _viewArchivedButton.Click += (_, _) => ShowArchivedHabitsDialog();

            LoadHabits();
        }

        // Tabs are hidden/shown rather than recreated, so refresh whenever this tab is
        // revealed — e.g. a data import on the Settings tab replaces every habit
        public override void OnHiddenChanged(bool hidden)
        {
            base.OnHiddenChanged(hidden);
            if (!hidden) LoadHabits();
        }

        private void ResetSwipeState()
        {
            if (_recyclerView == null || _itemTouchHelper == null) return;
            _itemTouchHelper.AttachToRecyclerView(null);
            _itemTouchHelper.AttachToRecyclerView(_recyclerView);
            for (var i = 0; i < _recyclerView.ChildCount; i++)
            {
                var child = _recyclerView.GetChildAt(i);
                if (child == null) continue;
                child.TranslationX = 0f; child.TranslationY = 0f;
            }
        }

        private CultureInfo GetCurrentCulture()
        {
            var lang = Activity?.GetSharedPreferences("HabitTrackerPrefs", FileCreationMode.Private)
                ?.GetString("app_language", null);
            try { return lang != null ? new CultureInfo(lang) : CultureInfo.CurrentCulture; }
            catch { return CultureInfo.CurrentCulture; }
        }

        private string DescribeSchedule(int mask) => HabitSchedule.Describe(mask, GetCurrentCulture(),
            GetString(ResourceConstant.String.schedule_every_day),
            GetString(ResourceConstant.String.schedule_weekdays),
            GetString(ResourceConstant.String.schedule_none));

        // Subtitle for a habit row: "Weekdays · 07:30", or null when neither is set
        private string? DescribeHabit(Habit habit)
        {
            if (!IsAdded) return null;
            var parts = new List<string>();
            if (habit.ScheduleDays != HabitSchedule.None) parts.Add(DescribeSchedule(habit.ScheduleDays));
            if (habit.ReminderMinutes is { } minutes) parts.Add("⏰ " + DateMath.FormatMinutes(minutes));
            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }

        // Anything that changes habits may change which reminder times are needed
        private void AfterHabitsChanged()
        {
            ReminderScheduler.SyncHabitReminders(Context);
            if (Context != null) HabitWidgetProvider.RequestUpdate(Context);
            LoadHabits();
        }

        private void EditAt(int position)
        {
            var habit = _adapter?.GetHabitAt(position);
            if (habit != null) ShowHabitDialog(habit);
        }

        private void ArchiveAt(int position) => UiSafe.Run(Context, async () =>
        {
            var habit = _adapter?.GetHabitAt(position);
            if (habit == null) return;
            await _database.ArchiveHabitAsync(habit);
            AfterHabitsChanged();
            UiSafe.ShowUndo(this, string.Format(GetString(ResourceConstant.String.habit_archived), habit.Name),
                async () =>
                {
                    await _database.UnarchiveHabitAsync(habit);
                    AfterHabitsChanged();
                });
        });

        private void PersistOrder() => UiSafe.Run(Context, async () =>
        {
            if (_adapter == null) return;
            await _database.UpdateHabitSortOrdersAsync(_adapter.GetHabitsInDisplayOrder());
        });

        private void LoadHabits() => UiSafe.Run(Context, LoadHabitsAsync);

        private async Task LoadHabitsAsync()
        {
            if (Activity == null || _adapter == null) return;
            var habits = await _database.GetHabitsAsync();
            Activity?.RunOnUiThread(() =>
            {
                _habits = habits;
                _adapter?.UpdateHabits(_habits);
                _emptyState?.Visibility = _habits.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
            });
        }

        private void ShowArchivedHabitsDialog() => UiSafe.Run(Context, ShowArchivedHabitsDialogAsync);

        private async Task ShowArchivedHabitsDialogAsync()
        {
            if (Activity == null) return;
            var archived = await _database.GetArchivedHabitsAsync();
            if (archived.Count == 0)
            {
                Toast.MakeText(Activity, GetString(ResourceConstant.String.no_archived_habits), ToastLength.Short)?.Show();
                return;
            }

            var names = archived.Select(h => h.Name).ToArray();
            var builder = new AlertDialog.Builder(Activity);
            builder.SetTitle(GetString(ResourceConstant.String.archived_habits));
            builder.SetItems(names, (_, e) =>
            {
                var selected = archived[e.Which];
                var actionBuilder = new AlertDialog.Builder(Activity);
                actionBuilder.SetTitle(selected.Name);
                actionBuilder.SetPositiveButton(GetString(ResourceConstant.String.restore), (_, _) => UiSafe.Run(Context, async () =>
                {
                    await _database.UnarchiveHabitAsync(selected);
                    AfterHabitsChanged();
                }));
                actionBuilder.SetNegativeButton(GetString(ResourceConstant.String.delete_permanently), (_, _) =>
                    ConfirmDeleteHabitPermanently(selected));
                actionBuilder.SetNeutralButton(GetString(ResourceConstant.String.cancel), (_, _) => { });
                actionBuilder.Show();
            });
            builder.SetNeutralButton(GetString(ResourceConstant.String.cancel), (_, _) => { });
            builder.Show();
        }

        // Permanent deletion cannot be undone, so it always asks first
        private void ConfirmDeleteHabitPermanently(Habit habit)
        {
            if (Activity == null) return;
            new AlertDialog.Builder(Activity)
                .SetTitle(GetString(ResourceConstant.String.delete_habit_title))
                ?.SetMessage(string.Format(GetString(ResourceConstant.String.delete_habit_message), habit.Name))
                ?.SetPositiveButton(GetString(ResourceConstant.String.delete), (_, _) => UiSafe.Run(Context, async () =>
                {
                    await _database.DeleteHabitPermanentlyAsync(habit);
                    AfterHabitsChanged();
                }))
                ?.SetNegativeButton(GetString(ResourceConstant.String.cancel), (_, _) => { })
                ?.Show();
        }

        private void ShowHabitDialog(Habit? existing) =>
            UiSafe.Run(Context, () => ShowHabitDialogAsync(existing));

        // One dialog for both adding (existing == null) and editing a habit
        private async Task ShowHabitDialogAsync(Habit? existing)
        {
            if (Activity == null) return;

            var dialogView = LayoutInflater.From(Activity)?.Inflate(ResourceConstant.Layout.dialog_add_habit, null);
            if (dialogView == null) return;
            var titleView = dialogView.FindViewById<TextView>(ResourceConstant.Id.dialog_title);
            var input = dialogView.FindViewById<TextInputEditText>(ResourceConstant.Id.habit_name_input);
            var inputLayout = dialogView.FindViewById<TextInputLayout>(ResourceConstant.Id.habit_name_layout);
            var categoryInput = dialogView.FindViewById<AutoCompleteTextView>(ResourceConstant.Id.habit_category_input);
            var getSelectedCategoryId = await SetupCategoryDropdownAsync(categoryInput, existing?.CategoryId ?? 0);

            if (existing != null)
            {
                titleView?.Text = GetString(ResourceConstant.String.edit_habit);
                if (input != null)
                {
                    input.Text = existing.Name;
                    input.SetSelection(existing.Name.Length);
                }
            }

            var getColor = SetupColorPicker(dialogView, existing?.ColorHex ?? HabitPalette.Default);
            var getSchedule = SetupSchedulePicker(dialogView, existing?.ScheduleDays ?? HabitSchedule.None);
            var getReminder = SetupReminderPicker(dialogView, existing?.ReminderMinutes);

            var builder = new AlertDialog.Builder(Activity);
            builder.SetView(dialogView);
            builder.SetPositiveButton(GetString(existing == null ? ResourceConstant.String.add : ResourceConstant.String.save),
                (IDialogInterfaceOnClickListener?)null);
            builder.SetNegativeButton(GetString(ResourceConstant.String.cancel), (_, _) => { });

            var dialog = builder.Create();
            if (dialog == null) return;
            dialog.Show();

            // Positive button is wired after Show so validation can keep the dialog open
            dialog.GetButton((int)DialogButtonType.Positive)?.Click += (_, _) => UiSafe.Run(Context, async () =>
            {
                var habitName = input?.Text?.Trim();
                if (string.IsNullOrWhiteSpace(habitName))
                {
                    inputLayout?.Error = GetString(ResourceConstant.String.enter_habit_name_error);
                    return;
                }

                if (existing == null)
                {
                    await _database.SaveHabitAsync(new Habit
                    {
                        Name = habitName,
                        ColorHex = getColor(),
                        CategoryId = getSelectedCategoryId(),
                        ScheduleDays = getSchedule(),
                        ReminderMinutes = getReminder()
                    });
                }
                else
                {
                    await _database.UpdateHabitAsync(new Habit
                    {
                        Id = existing.Id,
                        Name = habitName,
                        ColorHex = getColor(),
                        SortOrder = existing.SortOrder,
                        IsArchived = existing.IsArchived,
                        CategoryId = getSelectedCategoryId(),
                        ScheduleDays = getSchedule(),
                        ReminderMinutes = getReminder()
                    });
                }
                AfterHabitsChanged();
                dialog.Dismiss();
            });
        }

        private int Dp(float value) =>
            (int)TypedValue.ApplyDimension(ComplexUnitType.Dip, value, Resources.DisplayMetrics);

        private Android.Graphics.Color ResColor(int id) =>
            new(AndroidX.Core.Content.ContextCompat.GetColor(RequireContext(), id));

        // Builds the swatch grid from HabitPalette; returns a getter for the chosen hex
        private Func<string> SetupColorPicker(View dialogView, string currentHex)
        {
            var selectedHex = currentHex;
            var grid = dialogView.FindViewById<GridLayout>(ResourceConstant.Id.color_selection_grid);
            if (grid == null) return () => selectedHex;

            var palette = HabitPalette.WithCurrent(currentHex);
            var swatches = new List<(View View, string Hex)>();
            for (var i = 0; i < palette.Count; i++)
            {
                var hex = palette[i];
                var swatch = new View(Activity)
                {
                    Clickable = true,
                    Focusable = true,
                    LayoutParameters = new GridLayout.LayoutParams
                    {
                        Width = Dp(36), Height = Dp(36),
                        LeftMargin = Dp(5), RightMargin = Dp(5), TopMargin = Dp(5), BottomMargin = Dp(5)
                    }
                };
                var circle = new GradientDrawable();
                circle.SetShape(ShapeType.Oval);
                try { circle.SetColor(Android.Graphics.Color.ParseColor(hex)); }
                catch { circle.SetColor(ResColor(ResourceConstant.Color.colorPrimary)); }
                swatch.Background = circle;
                swatch.Click += (_, _) =>
                {
                    selectedHex = hex;
                    foreach (var (view, viewHex) in swatches) Highlight(view, viewHex);
                };
                swatches.Add((swatch, hex));
                grid.AddView(swatch);
            }
            foreach (var (view, hex) in swatches) Highlight(view, hex);
            return () => selectedHex;

            void Highlight(View view, string hex)
            {
                var isSelected = string.Equals(hex, selectedHex, StringComparison.OrdinalIgnoreCase);
                view.Alpha = isSelected ? 1f : 0.55f;
                view.ScaleX = view.ScaleY = isSelected ? 1.2f : 1f;
                var position = swatches.FindIndex(s => s.View == view) + 1;
                view.ContentDescription = string.Format(GetString(ResourceConstant.String.color_option_description),
                    position, swatches.Count) + (isSelected ? ", " + GetString(ResourceConstant.String.a11y_selected) : "");
            }
        }

        // Seven Monday-first day toggles plus an "Every day" shortcut; returns the bitmask getter
        private Func<int> SetupSchedulePicker(View dialogView, int initialMask)
        {
            var mask = initialMask;
            var container = dialogView.FindViewById<LinearLayout>(ResourceConstant.Id.schedule_days_container);
            var summary = dialogView.FindViewById<TextView>(ResourceConstant.Id.schedule_summary);
            var everyDay = dialogView.FindViewById<Button>(ResourceConstant.Id.schedule_every_day_button);
            if (container == null) return () => mask;

            var culture = GetCurrentCulture();
            var toggles = new List<(TextView View, DayOfWeek Day)>();
            foreach (var day in HabitSchedule.MondayFirst)
            {
                var abbreviation = culture.DateTimeFormat.AbbreviatedDayNames[(int)day].TrimEnd('.');
                var toggle = new TextView(Activity)
                {
                    Text = abbreviation.Length > 2 ? abbreviation[..2] : abbreviation,
                    Gravity = GravityFlags.Center,
                    TextSize = 13,
                    Clickable = true,
                    Focusable = true,
                    LayoutParameters = new LinearLayout.LayoutParams(0, Dp(38), 1f) { LeftMargin = Dp(2), RightMargin = Dp(2) }
                };
                toggle.Click += (_, _) =>
                {
                    mask = HabitSchedule.Toggle(mask, day);
                    Render();
                };
                toggles.Add((toggle, day));
                container.AddView(toggle);
            }
            if (everyDay != null)
                everyDay.Click += (_, _) =>
                {
                    mask = mask == HabitSchedule.EveryDay ? HabitSchedule.None : HabitSchedule.EveryDay;
                    Render();
                };
            Render();
            return () => mask;

            void Render()
            {
                var primary = ResColor(ResourceConstant.Color.colorPrimary);
                foreach (var (view, day) in toggles)
                {
                    var on = HabitSchedule.IsScheduledOn(mask, day);
                    var shape = new GradientDrawable();
                    shape.SetShape(ShapeType.Oval);
                    if (on) shape.SetColor(primary);
                    else shape.SetStroke(Dp(1), ResColor(ResourceConstant.Color.dividerColor));
                    view.Background = shape;
                    view.SetTextColor(on ? Android.Graphics.Color.White : ResColor(ResourceConstant.Color.textColorPrimary));
                    view.ContentDescription = culture.DateTimeFormat.GetDayName(day) + ", " +
                        GetString(on ? ResourceConstant.String.a11y_selected : ResourceConstant.String.a11y_not_selected);
                }
                everyDay?.Text = GetString(mask == HabitSchedule.EveryDay
                    ? ResourceConstant.String.schedule_clear
                    : ResourceConstant.String.schedule_every_day);
                summary?.Text = mask == HabitSchedule.None
                    ? GetString(ResourceConstant.String.schedule_hint_none)
                    : string.Format(GetString(ResourceConstant.String.schedule_hint), DescribeSchedule(mask));
            }
        }

        // "Reminder: none" → time picker; "Reminder: 07:30" → change or remove
        private Func<int?> SetupReminderPicker(View dialogView, int? initialMinutes)
        {
            var minutes = initialMinutes;
            var button = dialogView.FindViewById<Button>(ResourceConstant.Id.habit_reminder_button);
            if (button == null) return () => minutes;

            Render();
            button.Click += (_, _) =>
            {
                if (minutes == null)
                {
                    PickTime();
                    return;
                }
                new AlertDialog.Builder(Activity)
                    .SetItems([GetString(ResourceConstant.String.reminder_change_time),
                        GetString(ResourceConstant.String.habit_reminder_remove)], (_, e) =>
                    {
                        if (e.Which == 0) PickTime();
                        else
                        {
                            minutes = null;
                            Render();
                        }
                    })
                    ?.Show();
            };
            return () => minutes;

            void PickTime()
            {
                var current = minutes ?? 8 * 60;
                new TimePickerDialog(RequireContext(), (_, e) =>
                {
                    minutes = e.HourOfDay * 60 + e.Minute;
                    Render();
                    WarnIfNotificationsBlocked();
                }, current / 60, current % 60, Android.Text.Format.DateFormat.Is24HourFormat(Activity)).Show();
            }

            void Render() => button.Text = minutes is { } m
                ? string.Format(GetString(ResourceConstant.String.habit_reminder_at), DateMath.FormatMinutes(m))
                : GetString(ResourceConstant.String.habit_reminder_none);
        }

        private void WarnIfNotificationsBlocked()
        {
            if (Activity == null) return;
#pragma warning disable CA1416, CS0618
            if (Android.OS.Build.VERSION.SdkInt >= Android.OS.BuildVersionCodes.Tiramisu &&
                Activity.CheckSelfPermission(Android.Manifest.Permission.PostNotifications)
                    != Android.Content.PM.Permission.Granted)
            {
                RequestPermissions([Android.Manifest.Permission.PostNotifications], 1004);
                return;
            }
#pragma warning restore CA1416, CS0618
            if (!ReminderScheduler.NotificationsAllowed(Activity))
                Toast.MakeText(Activity, GetString(ResourceConstant.String.notifications_blocked), ToastLength.Long)?.Show();
        }

        private void ShowCategoriesDialog() => UiSafe.Run(Context, ShowCategoriesDialogAsync);

        private async Task ShowCategoriesDialogAsync()
        {
            if (Activity == null) return;
            var categories = await _database.GetCategoriesAsync();
            var counts = await _database.GetCategoryHabitCountsAsync();

            var builder = new AlertDialog.Builder(Activity);
            builder.SetTitle(GetString(ResourceConstant.String.categories));
            if (categories.Count == 0)
                builder.SetMessage(GetString(ResourceConstant.String.no_categories));
            else
                builder.SetItems(categories
                        .Select(c => $"{c.Name} ({counts.GetValueOrDefault(c.Id)})")
                        .ToArray(),
                    (_, e) => ShowCategoryDetailDialog(categories[e.Which]));
            builder.SetPositiveButton(GetString(ResourceConstant.String.new_category), (_, _) =>
                ShowCategoryNameDialog(GetString(ResourceConstant.String.new_category_title), null,
                    name => UiSafe.Run(Context, async () =>
                    {
                        await _database.GetOrCreateCategoryAsync(name);
                        await ShowCategoriesDialogAsync();
                    })));
            builder.SetNegativeButton(GetString(ResourceConstant.String.cancel), (_, _) => { });
            builder.Show();
        }

        private void ShowCategoryDetailDialog(Category category) =>
            UiSafe.Run(Context, () => ShowCategoryDetailDialogAsync(category));

        private async Task ShowCategoryDetailDialogAsync(Category category)
        {
            if (Activity == null) return;
            var habitsInCategory = (await _database.GetAllHabitsAsync())
                .Where(h => h.CategoryId == category.Id)
                .OrderBy(h => h.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            var builder = new AlertDialog.Builder(Activity);
            builder.SetTitle(category.Name);
            if (habitsInCategory.Count == 0)
                builder.SetMessage(GetString(ResourceConstant.String.no_habits_in_category));
            else
                builder.SetItems(habitsInCategory.Select(h => h.Name).ToArray(), (_, _) => { });
            builder.SetPositiveButton(GetString(ResourceConstant.String.rename), (_, _) =>
                ShowCategoryNameDialog(GetString(ResourceConstant.String.rename_category_title), category.Name,
                    name => UiSafe.Run(Context, async () =>
                    {
                        await _database.RenameCategoryAsync(category, name);
                        AfterHabitsChanged();
                        await ShowCategoriesDialogAsync();
                    })));
            builder.SetNeutralButton(GetString(ResourceConstant.String.delete), (_, _) =>
                ConfirmDeleteCategory(category, habitsInCategory.Count));
            builder.SetNegativeButton(GetString(ResourceConstant.String.cancel), (_, _) => { });
            builder.Show();
        }

        // Deleting a category keeps its habits (they become uncategorized). Removing the
        // habits too is a separate, explicitly confirmed choice because it erases history.
        private void ConfirmDeleteCategory(Category category, int habitCount)
        {
            if (Activity == null) return;
            var builder = new AlertDialog.Builder(Activity);
            builder.SetTitle(GetString(ResourceConstant.String.delete_category_title));
            if (habitCount == 0)
            {
                builder.SetMessage(string.Format(GetString(ResourceConstant.String.delete_empty_category_message), category.Name));
                builder.SetPositiveButton(GetString(ResourceConstant.String.delete), (_, _) => DeleteCategory(category, false));
            }
            else
            {
                builder.SetMessage(string.Format(GetString(ResourceConstant.String.delete_category_message),
                    category.Name, habitCount));
                builder.SetPositiveButton(GetString(ResourceConstant.String.delete_category_keep_habits),
                    (_, _) => DeleteCategory(category, false));
                builder.SetNeutralButton(GetString(ResourceConstant.String.delete_category_with_habits), (_, _) =>
                    new AlertDialog.Builder(Activity)
                        .SetTitle(GetString(ResourceConstant.String.delete_category_with_habits))
                        ?.SetMessage(string.Format(GetString(ResourceConstant.String.delete_category_with_habits_message),
                            habitCount, category.Name))
                        ?.SetPositiveButton(GetString(ResourceConstant.String.delete_permanently),
                            (_, _) => DeleteCategory(category, true))
                        ?.SetNegativeButton(GetString(ResourceConstant.String.cancel), (_, _) => { })
                        ?.Show());
            }
            builder.SetNegativeButton(GetString(ResourceConstant.String.cancel), (_, _) => { });
            builder.Show();
        }

        private void DeleteCategory(Category category, bool deleteHabits) => UiSafe.Run(Context, async () =>
        {
            await _database.DeleteCategoryAsync(category, deleteHabits);
            AfterHabitsChanged();
        });

        // Binds the category dropdown: "No category", saved categories, and a final
        // "+ New category…" entry that opens a naming dialog. Returns a getter for
        // the currently selected category id (0 = none).
        private async Task<Func<int>> SetupCategoryDropdownAsync(AutoCompleteTextView? categoryInput, int currentCategoryId)
        {
            if (categoryInput == null || Activity == null) return () => currentCategoryId;

            var selectedId = currentCategoryId;
            var categories = await _database.GetCategoriesAsync();
            var noCategoryText = GetString(ResourceConstant.String.no_category);

            UpdateField();

            categoryInput.Focusable = false;
            categoryInput.FocusableInTouchMode = false;
            categoryInput.Adapter = null;

            categoryInput.Click += (_, _) => ShowPicker();

            // The dropdown end-icon (arrow) is a separate tap target, so route it to
            // the same picker rather than the now-disabled inline popup.
            var layout = categoryInput.Parent;
            while (layout != null && layout is not TextInputLayout)
                layout = (layout as View)?.Parent;
            (layout as TextInputLayout)?.SetEndIconOnClickListener(new ClickProxy(ShowPicker));

            return () => selectedId;

            void UpdateField()
            {
                var current = categories.FirstOrDefault(c => c.Id == selectedId);
                categoryInput.SetText(current?.Name ?? noCategoryText, false);
            }

            void ShowPicker()
            {
                if (Activity == null) return;
                var labels = new List<string> { noCategoryText };
                labels.AddRange(categories.Select(c => c.Name));
                labels.Add(GetString(ResourceConstant.String.new_category));

                var checkedIndex = selectedId == 0
                    ? 0
                    : categories.FindIndex(c => c.Id == selectedId) + 1;

                var builder = new AlertDialog.Builder(Activity);
                builder.SetTitle(GetString(ResourceConstant.String.category_hint));
                // Dismiss via the handler's sender (the dialog interface) rather than a
                // captured variable — the dialog isn't created until after this lambda,
                // so any captured reference would still be null when a tap fires.
                builder.SetSingleChoiceItems([.. labels], checkedIndex, (s, e) =>
                {
                    var dialog = s as IDialogInterface;
                    if (e.Which == 0)
                    {
                        selectedId = 0;
                        UpdateField();
                        dialog?.Dismiss();
                    }
                    else if (e.Which == categories.Count + 1)
                    {
                        dialog?.Dismiss();
                        ShowCategoryNameDialog(GetString(ResourceConstant.String.new_category_title), null,
                            name => UiSafe.Run(Context, async () =>
                            {
                                var category = await _database.GetOrCreateCategoryAsync(name);
                                if (categories.All(c => c.Id != category.Id))
                                {
                                    categories.Add(category);
                                    categories = categories
                                        .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                                }
                                selectedId = category.Id;
                                UpdateField();
                            }));
                    }
                    else
                    {
                        selectedId = categories[e.Which - 1].Id;
                        UpdateField();
                        dialog?.Dismiss();
                    }
                });
                builder.SetNegativeButton(GetString(ResourceConstant.String.cancel), (_, _) => { });
                builder.Create()?.Show();
            }
        }

        private class ClickProxy(Action action) : Java.Lang.Object, View.IOnClickListener
        {
            public void OnClick(View? v) => action();
        }

        private void ShowCategoryNameDialog(string title, string? initialName, Action<string> onConfirmed)
        {
            if (Activity == null) return;
            var input = new EditText(Activity)
            {
                Hint = GetString(ResourceConstant.String.category_name_hint),
                InputType = Android.Text.InputTypes.ClassText | Android.Text.InputTypes.TextFlagCapSentences
            };
            input.SetSingleLine();
            input.SetFilters([new Android.Text.InputFilterLengthFilter(30)]);
            input.SetPadding(48, 24, 48, 24);
            if (initialName != null)
            {
                input.Text = initialName;
                input.SetSelection(initialName.Length);
            }

            var builder = new AlertDialog.Builder(Activity);
            builder.SetTitle(title);
            builder.SetView(input);
            builder.SetPositiveButton(GetString(initialName == null ? ResourceConstant.String.add : ResourceConstant.String.save), (_, _) =>
            {
                var name = input.Text?.Trim();
                if (!string.IsNullOrWhiteSpace(name)) onConfirmed(name);
            });
            builder.SetNegativeButton(GetString(ResourceConstant.String.cancel), (_, _) => { });
            builder.Show();
        }
    }

    public class HabitAdapter : RecyclerView.Adapter
    {
        public const int ViewTypeHeader = 0;
        private const int ViewTypeHabit = 1;

        // A row is either a category header (Header != null) or a habit entry
        private class Row
        {
            public string? Header;
            public Habit? Habit;
        }

        private List<Row> _rows = [];
        private readonly Action<RecyclerView.ViewHolder> _onStartDrag;
        private readonly Func<Habit, string?> _describe;
        private readonly Action<int> _onEdit;
        private readonly Action<int> _onArchive;
        private readonly Func<int, int, bool> _onMoveBy;

        public HabitAdapter(Action<RecyclerView.ViewHolder> onStartDrag, Func<Habit, string?> describe,
            Action<int> onEdit, Action<int> onArchive, Func<int, int, bool> onMoveBy)
        {
            _onStartDrag = onStartDrag;
            _describe = describe;
            _onEdit = onEdit;
            _onArchive = onArchive;
            _onMoveBy = onMoveBy;
        }
        
        private static List<Row> BuildRows(List<Habit> habits)
        {
            var rows = new List<Row>();
            foreach (var group in habits
                         .GroupBy(h => h.Category.Trim())
                         .OrderBy(g => g.Key.Length == 0 ? 0 : 1)
                         .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                if (group.Key.Length > 0)
                    rows.Add(new Row { Header = group.Key });
                rows.AddRange(group.Select(h => new Row { Habit = h }));
            }
            return rows;
        }

        public void UpdateHabits(List<Habit> habits)
        {
            var newRows = BuildRows(habits);
            var diff = DiffUtil.CalculateDiff(new RowDiffCallback(_rows, newRows));
            _rows = newRows;
            diff.DispatchUpdatesTo(this);
        }

        public Habit? GetHabitAt(int position) =>
            position >= 0 && position < _rows.Count ? _rows[position].Habit : null;

        public List<Habit> GetHabitsInDisplayOrder() =>
            _rows.Where(r => r.Habit != null).Select(r => r.Habit!).ToList();

        // Drag is only allowed between habit rows of the same category
        public bool MoveItem(int fromPos, int toPos)
        {
            if (fromPos < 0 || toPos < 0 || fromPos >= _rows.Count || toPos >= _rows.Count) return false;
            var from = _rows[fromPos].Habit;
            var to = _rows[toPos].Habit;
            if (from == null || to == null) return false;
            if (from.Category.Trim() != to.Category.Trim()) return false;
            var row = _rows[fromPos];
            _rows.RemoveAt(fromPos);
            _rows.Insert(toPos, row);
            NotifyItemMoved(fromPos, toPos);
            return true;
        }

        private class RowDiffCallback(List<Row> oldRows, List<Row> newRows) : DiffUtil.Callback
        {
            public override int OldListSize => oldRows.Count;
            public override int NewListSize => newRows.Count;
            public override bool AreItemsTheSame(int oldPos, int newPos)
            {
                var o = oldRows[oldPos];
                var n = newRows[newPos];
                if (o.Header != null || n.Header != null) return o.Header == n.Header;
                return o.Habit!.Id == n.Habit!.Id;
            }
            public override bool AreContentsTheSame(int oldPos, int newPos)
            {
                var o = oldRows[oldPos];
                var n = newRows[newPos];
                if (o.Header != null) return true;
                return o.Habit!.Name == n.Habit!.Name &&
                       o.Habit.ColorHex == n.Habit.ColorHex &&
                       o.Habit.ScheduleDays == n.Habit.ScheduleDays &&
                       o.Habit.ReminderMinutes == n.Habit.ReminderMinutes;
            }
        }

        public override int ItemCount => _rows.Count;

        public override int GetItemViewType(int position) =>
            _rows[position].Header != null ? ViewTypeHeader : ViewTypeHabit;

        public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
        {
            holder.ItemView.TranslationX = 0f;

            var row = _rows[position];
            if (holder is HeaderViewHolder headerHolder)
            {
                headerHolder.HeaderText.Text = row.Header;
                return;
            }

            var habitHolder = (HabitViewHolder)holder;
            var habit = row.Habit!;
            habitHolder.HabitName.Text = habit.Name;
            var subtitle = _describe(habit);
            habitHolder.Schedule.Text = subtitle;
            habitHolder.Schedule.Visibility = subtitle == null ? ViewStates.Gone : ViewStates.Visible;

            if (string.IsNullOrEmpty(habit.ColorHex)) return;
            try
            {
                var color = Android.Graphics.Color.ParseColor(habit.ColorHex);
                var background = habitHolder.ColorIndicator.Background as GradientDrawable;
                background?.SetColor(color);
            }
            catch
            {
                // ignored
            }
        }

        public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
        {
            if (viewType == ViewTypeHeader)
            {
                var headerView = LayoutInflater.From(parent.Context)
                    ?.Inflate(ResourceConstant.Layout.item_category_header, parent, false);
                return new HeaderViewHolder(headerView!);
            }

            var view = LayoutInflater.From(parent.Context)?.Inflate(ResourceConstant.Layout.item_habit, parent, false);
            var holder = new HabitViewHolder(view!);
            holder.DragHandle.SetOnTouchListener(new DragHandleTouchListener(holder, _onStartDrag));

            // TalkBack alternatives to swipe (edit/archive) and drag (reorder)
            var context = parent.Context!;
            AddAction(ResourceConstant.String.edit, p => { _onEdit(p); return true; });
            AddAction(ResourceConstant.String.archive, p => { _onArchive(p); return true; });
            AddAction(ResourceConstant.String.move_up, p => _onMoveBy(p, -1));
            AddAction(ResourceConstant.String.move_down, p => _onMoveBy(p, 1));
            return holder;

            void AddAction(int labelRes, Func<int, bool> perform) =>
                A11y.AddAction(view!, context.GetString(labelRes), () =>
                    holder.BindingAdapterPosition != RecyclerView.NoPosition && perform(holder.BindingAdapterPosition));
        }

        private class HeaderViewHolder(View itemView) : RecyclerView.ViewHolder(itemView)
        {
            public TextView HeaderText { get; } =
                itemView.FindViewById<TextView>(ResourceConstant.Id.category_header_text)!;
        }

        private class DragHandleTouchListener(RecyclerView.ViewHolder holder,
            Action<RecyclerView.ViewHolder> onStartDrag) : Java.Lang.Object, View.IOnTouchListener
        {
            public bool OnTouch(View? v, MotionEvent? e)
            {
                if (e?.Action != MotionEventActions.Down) return false;
                onStartDrag(holder);
                return true;
            }
        }

        private class HabitViewHolder(View itemView) : RecyclerView.ViewHolder(itemView)
        {
            public TextView HabitName { get; } = itemView.FindViewById<TextView>(ResourceConstant.Id.habit_name)!;
            public TextView Schedule { get; } = itemView.FindViewById<TextView>(ResourceConstant.Id.habit_schedule)!;
            public View ColorIndicator { get; } = itemView.FindViewById<View>(ResourceConstant.Id.habit_color_indicator)!;
            public View DragHandle { get; } = itemView.FindViewById<View>(ResourceConstant.Id.habit_drag_handle)!;
        }
    }

    public class HabitSwipeCallback : ItemTouchHelper.SimpleCallback
    {
        private readonly Action<int> _onArchive;
        private readonly Action<int> _onEdit;
        private readonly Func<int, int, bool> _onMove;
        private readonly Action _onDragEnd;
        private readonly Action _resetSwipe;
        private bool _isDragging;
        private readonly Android.Graphics.Paint _archivePaint;
        private readonly Android.Graphics.Paint _editPaint;
        private readonly Android.Graphics.Paint _textPaint;
        private readonly Context? _context;

        public HabitSwipeCallback(Action<int> onArchive, Action<int> onEdit, Func<int, int, bool> onMove,
            Action onDragEnd, Context? context, Action resetSwipe)
            : base(ItemTouchHelper.Up | ItemTouchHelper.Down, ItemTouchHelper.Left | ItemTouchHelper.Right)
        {
            _onArchive = onArchive;
            _onEdit = onEdit;
            _onMove = onMove;
            _onDragEnd = onDragEnd;
            _resetSwipe = resetSwipe;
            _context = context;

            _archivePaint = new Android.Graphics.Paint
            {
                Color = new Android.Graphics.Color(
                    AndroidX.Core.Content.ContextCompat.GetColor(Application.Context, ResourceConstant.Color.colorDelete)),
                AntiAlias = true
            };
            _editPaint = new Android.Graphics.Paint
            {
                Color = new Android.Graphics.Color(
                    AndroidX.Core.Content.ContextCompat.GetColor(Application.Context, ResourceConstant.Color.colorEdit)),
                AntiAlias = true
            };
            var textSizePx = TypedValue.ApplyDimension(ComplexUnitType.Dip, 14,
                context?.Resources?.DisplayMetrics ?? Application.Context.Resources!.DisplayMetrics);
            _textPaint = new Android.Graphics.Paint
            {
                Color = Android.Graphics.Color.White,
                TextSize = textSizePx,
                TextAlign = Android.Graphics.Paint.Align.Center,
                AntiAlias = true
            };
            _textPaint.SetTypeface(Android.Graphics.Typeface.Create("sans-serif-medium", Android.Graphics.TypefaceStyle.Normal));
        }

        public override bool OnMove(RecyclerView recyclerView, RecyclerView.ViewHolder viewHolder,
            RecyclerView.ViewHolder target)
        {
            var moved = _onMove(viewHolder.BindingAdapterPosition, target.BindingAdapterPosition);
            if (moved) _isDragging = true;
            return moved;
        }
        
        public override int GetDragDirs(RecyclerView recyclerView, RecyclerView.ViewHolder viewHolder) =>
            viewHolder.ItemViewType == HabitAdapter.ViewTypeHeader ? 0 : base.GetDragDirs(recyclerView, viewHolder);

        public override int GetSwipeDirs(RecyclerView recyclerView, RecyclerView.ViewHolder viewHolder) =>
            viewHolder.ItemViewType == HabitAdapter.ViewTypeHeader ? 0 : base.GetSwipeDirs(recyclerView, viewHolder);

        public override void ClearView(RecyclerView recyclerView, RecyclerView.ViewHolder viewHolder)
        {
            base.ClearView(recyclerView, viewHolder);
            if (!_isDragging) return;
            _isDragging = false;
            _onDragEnd();
        }

        public override float GetSwipeThreshold(RecyclerView.ViewHolder viewHolder) => 0.2f;

        public override void OnSwiped(RecyclerView.ViewHolder viewHolder, int direction)
        {
            var position = viewHolder.BindingAdapterPosition;
            switch (direction)
            {
                case ItemTouchHelper.Left:
                    _onArchive(position);
                    break;
                case ItemTouchHelper.Right:
                    _onEdit(position);
                    viewHolder.ItemView.Post(_resetSwipe);
                    break;
            }
        }

        public override void OnChildDraw(Android.Graphics.Canvas c, RecyclerView recyclerView,
            RecyclerView.ViewHolder viewHolder, float dX, float dY, int actionState, bool isCurrentlyActive)
        {
            if (actionState != ItemTouchHelper.ActionStateSwipe)
            {
                base.OnChildDraw(c, recyclerView, viewHolder, dX, dY, actionState, isCurrentlyActive);
                return;
            }

            var itemView = viewHolder.ItemView;
            const float cornerRadius = 24f;
            const float verticalMargin = 12f;
            const float horizontalMargin = 24f;

            switch (dX)
            {
                case < 0:
                {
                    var maxDisplacement = -itemView.Width * 0.2f;
                    var currentDx = Math.Max(dX, maxDisplacement);
                    if (isCurrentlyActive)
                    {
                        var backgroundWidth = Math.Abs(currentDx);
                        var left = itemView.Right + currentDx;
                        var bg = new Android.Graphics.RectF(left - cornerRadius, itemView.Top + verticalMargin,
                            itemView.Right - horizontalMargin, itemView.Bottom - verticalMargin);
                        c.DrawRoundRect(bg, cornerRadius, cornerRadius, _archivePaint);
                        DrawLabel(c, _context?.GetString(ResourceConstant.String.archive) ?? "Archive",
                            left + backgroundWidth / 2f - horizontalMargin / 2f, itemView, bg);
                    }
                    base.OnChildDraw(c, recyclerView, viewHolder, currentDx, dY, actionState, isCurrentlyActive);
                    break;
                }
                case > 0:
                {
                    var maxDisplacement = itemView.Width * 0.2f;
                    var currentDx = Math.Min(dX, maxDisplacement);
                    if (isCurrentlyActive)
                    {
                        var right = itemView.Left + currentDx;
                        var bg = new Android.Graphics.RectF(itemView.Left + horizontalMargin, itemView.Top + verticalMargin,
                            right + cornerRadius, itemView.Bottom - verticalMargin);
                        c.DrawRoundRect(bg, cornerRadius, cornerRadius, _editPaint);
                        DrawLabel(c, _context?.GetString(ResourceConstant.String.edit) ?? "Edit",
                            itemView.Left + horizontalMargin + currentDx / 2f, itemView, bg);
                    }
                    base.OnChildDraw(c, recyclerView, viewHolder, currentDx, dY, actionState, isCurrentlyActive);
                    break;
                }
            }
        }

        private void DrawLabel(Android.Graphics.Canvas c, string text, float centerX,
            View itemView, Android.Graphics.RectF clipRect)
        {
            var textBounds = new Android.Graphics.Rect();
            _textPaint.GetTextBounds(text, 0, text.Length, textBounds);
            var textY = itemView.Top + (itemView.Height + textBounds.Height()) / 2f;
            c.Save();
            c.ClipRect(clipRect);
            c.DrawText(text, centerX, textY, _textPaint);
            c.Restore();
        }
    }
}
