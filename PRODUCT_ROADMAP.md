# HabitTracker — Product Roadmap

_Generated: 2026-05-04. Based on full source review of all .cs files, layout XMLs, resource files, and git history (16 commits)._

---

## What the App Currently Does

HabitTracker is an Android app (targeting API 28+, built with .NET for Android / net10.0-android) that lets users define named, color-coded habits and track daily completions. It has three screens accessible via a bottom navigation bar:

- **Habits screen** — create, edit (swipe right), and delete (swipe left) habit definitions. Each habit has a name and one of six preset colors.
- **Tracker screen** — select a date (yesterday/today/tomorrow shortcuts or a full date picker), add any defined habit to that day's list, tap or swipe right to mark as complete/undo, swipe left to remove from the day. A "Copy for this week" button copies the selected day's habit list to every other day in the same calendar week.
- **Settings screen** — change language (Kazakh, English, Russian) and toggle dark/light theme. Both preferences are persisted and applied on next launch via `Activity.Recreate()`.

Data is stored locally in a SQLite database (`habits.db`) using `sqlite-net-pcl`. There is no backend, no account system, and no notifications.

---

## Bugfixes

### ~~1. Deleting a habit does not remove its completion records~~ ✅ RESOLVED
**Description:** `Database.DeleteHabitAsync` removes the `Habits` row but never touches `HabitCompletions`. Any completion records for the deleted habit remain in the database forever, silently leaking storage. The Tracker will silently drop orphaned completions from the UI (because `FirstOrDefault` returns null and the `Where(p => p.Habit != null)` filter hides them), but the rows are never cleaned up.
**Fix:** Added `DeleteHabitCompletionsForHabitAsync(int habitId)` to `Database.cs` (deletes via `Where(c => c.HabitId == habitId).DeleteAsync()`). Called immediately after `DeleteHabitAsync` in `HabitsFragment`'s delete handler.
**Priority: High**

---

### ~~2. Race condition when deleting a habit: position can shift before async callback fires~~ ✅ RESOLVED
**Description:** The delete handler in `HabitsFragment.OnViewCreated` captures `position` in the lambda and uses it later after the `await _database.DeleteHabitAsync(habit)` call. If the user quickly deletes another item before the first async completes, the position index can shift, causing the wrong item to be removed from `_habits` and `NotifyItemRemoved` to fire with a stale index — potentially an `ArgumentOutOfRangeException` or visual corruption.
**Fix:** Capture the `habit` object before the await, then use `_habits.IndexOf(habit)` after the await to get the current index before removing. If the item is already gone (`idx < 0`), the handler is a no-op.
**Priority: High**

---

### ~~3. Same race condition in TrackerFragment swipe-delete handler~~ ✅ RESOLVED
**Description:** The same pattern exists in `TrackerFragment`: the swipe callback captures `position`, awaits a DB delete, then does `_habits.RemoveAt(position)` and `_completions.RemoveAt(position)` on the UI thread. An asynchronous reload (`LoadData`) or a second swipe before the first completes will again cause an out-of-bounds or wrong-item removal. Additionally, `_habits` and `_completions` are out of sync with each other if either removal throws.
**Fix:** Same approach as #2 — capture the `completion` object before the await, then use `_completions.IndexOf(completion)` after the await to find the current index. Both `_habits` and `_completions` are removed at the same resolved index, keeping them in sync.
**Priority: High**

---

### ~~4. `dialog_add_habit.xml` hint text "Habit Name" and label "Choose Color" are hardcoded English strings~~ ✅ RESOLVED
**Description:** The `TextInputLayout` hint (`android:hint="Habit Name"`) and the color-section label (`android:text="Choose Color"`) in `dialog_add_habit.xml` are raw English string literals, not references to `@string/` resources. These strings will never be translated regardless of the chosen locale.
**Fix:** Added `habit_name_hint` and `choose_color` to all three `strings.xml` files (EN/RU/KK) and replaced the hardcoded literals in `dialog_add_habit.xml` with `@string/habit_name_hint` and `@string/choose_color`.
**Priority: High**

---

### ~~5. `string.Format` is used with `{0}` placeholders — wrong format for .NET~~ ✅ RESOLVED
**Description:** `strings.xml` contains `<string name="add_to_tracker_for">Add to Tracker for {0}</string>` and the equivalent in `values-ru` and `values-kk`. In `TrackerFragment.UpdateDateText`, this is consumed with `string.Format(GetString(ResourceConstant.String.add_to_tracker_for), ...)`. The `{0}` placeholder is a .NET-style format token, which is fine for `string.Format`, but Android's `Resources.GetString(int, params)` overload expects `%s` / `%1$s` printf-style placeholders. If `GetString` is called with arguments directly (e.g., from a future Android context), the format will be broken. More immediately, the format string could accidentally be passed to an Android API that expects printf style, producing malformed output. Standardize to one convention.
**Resolution:** Convention is already standardized — all three locale strings use `{0}` and the only call site uses `string.Format(GetString(id), arg)`. No `GetString(id, JavaObject...)` calls exist in the codebase. No code changes required.
**Priority: Medium**

---

### ~~6. Loading screen has a hardcoded 2-second delay~~ ✅ RESOLVED
**Description:** `LoadingActivity` unconditionally waits 2000 ms before launching `MainActivity`, regardless of whether any actual initialization work is needed. On a cold start, this adds 2 seconds of wasted time every launch with no real benefit.
**Fix:** Removed the `Handler.PostDelayed` block entirely. `LoadingActivity.OnCreate` now calls `StartActivity` + `Finish` immediately. `SetContentView` and the `using Android.App` / `using Android.OS` (Handler/Looper) imports were also removed as they became unused.
**Priority: Medium**

---

### ~~7. `INTERNET` permission is declared but never used~~ ✅ RESOLVED
**Description:** `AndroidManifest.xml` declares `android.permission.INTERNET` but the app has no network calls. This permission is unnecessary and slightly misleads anyone reviewing the app's permission footprint.
**Fix:** Removed the `<uses-permission android:name="android.permission.INTERNET" />` line from `AndroidManifest.xml`.
**Priority: Low**

---

### ~~8. `dividerColor` is missing from `values-night/colors.xml`~~ ✅ RESOLVED
**Description:** `values/colors.xml` defines `<color name="dividerColor">#E0E0E0</color>`, which is used as the card stroke color in `item_tracker_habit.xml`. The `values-night/colors.xml` file does not override this color, so the light-grey divider will render on a near-black dark background — making it nearly invisible and creating very low contrast.
**Fix:** Added `<color name="dividerColor">#3A3A3A</color>` to `values-night/colors.xml`.
**Priority: Medium**

---

### ~~9. `colorEdit` is missing from `values-night/colors.xml`~~ ✅ RESOLVED
**Description:** `values/colors.xml` defines `colorEdit` (`#FFC107`) used in `HabitSwipeCallback`. The dark theme color file does not override it, so the edit swipe action uses the same high-saturation amber on a dark background. This is visually acceptable but inconsistent with the dark-mode pattern used for `colorComplete`, `colorUndo`, and `colorDelete`.
**Fix:** Added `<color name="colorEdit">#FFD54F</color>` (lighter amber) to `values-night/colors.xml`.
**Priority: Low**

---

## Improvements

### ~~10. Each fragment creates its own `Database` instance pointing to the same file~~ ✅ RESOLVED
**Description:** `HabitsFragment` and `TrackerFragment` each construct `new Database(dbPath)` independently, creating two separate `SQLiteAsyncConnection` objects open on the same file. While SQLite tolerates multiple readers, concurrent writes from two connections can cause lock contention and subtle ordering bugs.
**Fix:** `MainActivity` now creates one `Database` instance in `OnCreate` and passes it to `HabitsFragment(Database)` and `TrackerFragment(Database)` via primary constructors. Both fragments store it as `readonly` and all `_database == null` guards were removed. Also resolves #18 as a side-effect.
**Priority: High**

---

### ~~11. `NotifyDataSetChanged()` is used everywhere instead of precise diff notifications~~ ✅ RESOLVED
**Description:** Both `HabitAdapter.UpdateHabits` and `TrackerFragment.LoadData` call `NotifyDataSetChanged()`, which causes RecyclerView to rebind every visible item with no animation. This makes toggling a habit completion feel abrupt and gives no visual feedback about what changed.
**Fix:** Added `DiffUtil.Callback` inner classes to both adapters. `HabitAdapter` uses `HabitDiffCallback` (keyed on `Id`, content on `Name`+`ColorHex`). `TrackerAdapter` exposes a new `UpdateData` method using `TrackerDiffCallback` (keyed on `HabitCompletion.Id`, content on name, color, and completion state). `LoadData` now calls `_adapter.UpdateData(...)` instead of manually mutating lists and calling `NotifyDataSetChanged`.
**Priority: Medium**

---

### ~~12. No empty-state UI on either list~~ ✅ RESOLVED
**Description:** When there are no habits defined, the Habits screen shows a blank white/black area with only the "Add Habit" button at the bottom. Similarly, when no habits are tracked for the selected day, the Tracker shows nothing. New users have no idea what the app is for or how to start.
**Fix:** Added `empty_state_habits` and `empty_state_tracker` `LinearLayout` views (with descriptive `TextView`) inside `FrameLayout` wrappers in both fragment layouts, toggled `View.Gone`/`View.Visible` in `LoadHabits`/`LoadData` based on item count.
**Priority: High**

---

### ~~13. Habit name has no maximum length validation~~ ✅ RESOLVED
**Description:** The `TextInputEditText` for habit names has no `android:maxLength` attribute and the dialog code only checks for blank input. A user could type an arbitrarily long name that overflows the list item card.
**Fix:** Added `android:maxLength="60"` to the `TextInputEditText` and `app:counterEnabled="true"` / `app:counterMaxLength="60"` to the `TextInputLayout` in `dialog_add_habit.xml`.
**Priority: Medium**

---

### ~~14. "Copy for this week" has no confirmation dialog before running and shows a vague success message~~ ✅ RESOLVED
**Description:** Tapping "Copy for this week" immediately fires off database writes with no warning that this will overwrite other days. The success dialog says "Habits are created" — grammatically awkward — and doesn't tell the user how many habits were copied or to which days.
**Fix:** Added a confirmation dialog ("This will add these habits to all other days this week.") before writing. Success message now shows "{N} habits added to {D} days this week" using `copy_week_success` string resource (all 3 locales).
**Priority: Medium**

---

### ~~15. Date display does not respect the device/app locale for month and day-of-week names~~ ✅ RESOLVED
**Description:** `UpdateDateText` uses `_selectedDate.ToString("MMMM dd, yyyy")` and `ToString("dddd")`, which resolve using `CultureInfo.CurrentCulture`. After a language change and `Activity.Recreate()`, `CultureInfo.CurrentCulture` may not reflect the newly set locale because .NET's culture and Android's locale are configured separately. Month names may continue showing in English even when Kazakh or Russian is selected.
**Fix:** Added `GetCurrentCulture()` helper in `TrackerFragment` that reads the saved `app_language` preference and returns the matching `CultureInfo`. All `ToString` format calls in `UpdateDateText` now pass this culture explicitly.
**Priority: Medium**

---

### ~~16. Theme toggle is only accessible from Settings; no indication of current state in other screens~~ ✅ RESOLVED
**Description:** The theme toggle is a toolbar icon inside the Settings fragment only. Users who rarely visit Settings cannot easily switch themes. There is also no visual label — the icon alone (sun/moon) may not be obvious to all users.
**Fix:** Added a prominent `MaterialButton` labelled "Switch to dark mode" / "Switch to light mode" (dynamically updated, all 3 locales) to `fragment_settings.xml` alongside the existing toolbar icon toggle.
**Priority: Low**

---

### ~~17. Fragment back-stack is not managed — every bottom-nav tap creates a new fragment instance~~ ✅ RESOLVED
**Description:** `MainActivity.LoadFragment` always calls `transaction.Replace(...)` without adding to the back-stack or caching fragment instances. Every time the user switches tabs, a new fragment is instantiated and `LoadData` is called again. This causes unnecessary DB reads and means any scroll position in the list is lost.
**Fix:** `MainActivity` now caches `_habitsFragment`, `_trackerFragment`, `_settingsFragment` as nullable fields. `ShowFragment` uses `tx.Add` on first visit and `tx.Show`/`tx.Hide` on subsequent visits, preserving scroll state and avoiding redundant DB reads.
**Priority: Medium**

---

### ~~18. `HabitsFragment` re-creates the `Database` object in `OnViewCreated` — runs every time the fragment is recreated~~ ✅ RESOLVED
**Description:** Because fragments are replaced (not cached), every navigation to the Habits tab instantiates a new `Database` object and starts a new `InitializeDatabase()` task. The `CreateTableAsync` calls are idempotent but the repeated overhead is unnecessary.
**Fix:** Resolved as a side-effect of #10 — `Database` is now constructed once in `MainActivity` and injected into both fragments via constructor. No fragment ever calls `new Database(...)` again.
**Priority: High** _(same fix as #10)_

---

### ~~19. "Copy for this week" copies habits from the selected date but silently does nothing if the current day has no habits~~ ✅ RESOLVED
**Description:** `CopyHabitsForWeek` returns early without any feedback if `currentCompletions.Count == 0`. The user has no idea whether the button worked, was a no-op, or failed.
**Fix:** Now shows a `Toast` with `no_habits_to_copy` message (all 3 locales) when the early exit fires, instead of silently returning.
**Priority: Low**

---

### ~~20. Swipe action text sizes are hardcoded in pixels (`TextSize = 32`) ignoring display density~~ ✅ RESOLVED
**Description:** Both `HabitSwipeCallback` and `TrackerSwipeCallback` set `_textPaint.TextSize = 32` — a raw pixel value. On high-density screens (xxhdpi, xxxhdpi) this text will appear tiny; on ldpi screens it may be oversized.
**Fix:** Replaced hardcoded `32` with `TypedValue.ApplyDimension(ComplexUnitType.Dip, 14, context.Resources.DisplayMetrics)` in both `HabitSwipeCallback` and `TrackerSwipeCallback` constructors.
**Priority: Medium**

---

## New Features

### ~~21. Statistics page (bottom navigation)~~ ✅ RESOLVED

**Description:** Add a dedicated Statistics fragment as the third item in the bottom navigation bar, positioned between Habits and Settings (Settings shifts to the fourth slot). The page gives users the motivational feedback loop the app currently lacks entirely — there is no history view, no streaks, and no completion context anywhere in the app today.

All data needed for every section described below is derivable purely from the existing `Habits` and `HabitCompletions` tables using in-memory LINQ on the full results of `GetHabitsAsync()` and `GetHabitCompletionsAsync()`. No schema migration is required for the initial implementation.

---

#### Recommended page content and layout

The page uses a single `ScrollView` wrapping a vertical `LinearLayout`. Each section is a card using the existing `@drawable/card_background` style and `@color/backgroundColor` as the root background. The page title follows the existing `@style/HabitTitle` style. This makes the Statistics page visually consistent with the Tracker screen with no new styles needed.

**Section 1 — Today's summary bar**
Three equally-weighted `TextView` tiles side by side in a horizontal `LinearLayout`, each inside a mini card:
- "Total habits" — `GetHabitsAsync().Count`
- "Tracked today" — count of `HabitCompletion` rows where `DueDate == DateTime.Today`
- "Completed today" — count of above where `CompletedDate != null`

This gives an instant "X of Y done today" read at a glance. Zero query complexity; useful even for new users with one day of data.

**Section 2 — Current streak per habit**
A `RecyclerView` showing one row per habit: the habit's color indicator circle (reuse `circle_shape.xml` drawable already in `Resources/drawable/`), the habit name, and a streak badge aligned to the right (e.g., "7 days"). Sorted descending by streak so the user's best habits appear first.

Streak computation: starting from yesterday and walking backwards through `GetHabitCompletionsAsync()` results, count the maximum consecutive calendar days where a completion record exists for that habit AND `CompletedDate != null`. Today is excluded from the backward walk so that an incomplete today does not break an active streak.

**Section 3 — 7-day completion grid**
A horizontal row of the last 7 days (D-6 through today), each column showing a stack of colored dot `View` elements (16dp diameter, `circle_shape` background tinted to `habit.ColorHex`) for every habit completed on that day. Days with no completions show a single faint grey dot. The day abbreviation and date number appear below each column as small `TextView`s using `@color/textColorSecondary`. This requires no third-party charting library — only the built-in `GridLayout` and `View` components already used throughout the codebase.

This covers the historical-glance use case from item #23. Item #23 on the Tracker screen is a different surface (forward/current-week planning), so these are complementary, not duplicates.

**Section 4 — Completion rate per habit (last 30 days)**
One row per habit tracked at least once in the last 30 days: habit name, a horizontal `ProgressBar` tinted to the habit's `ColorHex` using `ProgressTintList`, and a percentage label (e.g., "73%"). Rate = days completed / days tracked (not days in the 30-day window). Habits never tracked in 30 days are omitted. This surfaces which habits are consistently completed vs. which ones the user adds to the tracker but rarely finishes — information currently unavailable anywhere in the app.

**Section 5 — Best and worst habit badges**
Two compact summary rows at the bottom:
- "Most consistent" — habit with the highest 30-day completion rate
- "Needs attention" — habit with the lowest rate among habits tracked at least 5 days in 30 (the 5-day floor prevents a recently-added habit from appearing as the worst)

Computed from the same rate map as Section 4 — no extra queries.

---

#### Implementation sub-steps

1. **Add nav item.** In `Resources/menu/bottom_navigation_menu.xml`, insert a new `<item>` with `android:id="@+id/navigation_statistics"` between `navigation_habits` and `navigation_settings`. Create `Resources/drawable/ic_statistics.xml` (a vertical bar-chart vector path matching the style of `ic_habit.xml` and `ic_tracker.xml`). Add a `statistics_icon_selector.xml` selector following the filled/outline pattern of `tracker_icon_selector.xml`.

2. **Add string resources.** Add keys `statistics`, `current_streak`, `streak_days`, `last_7_days`, `last_30_days`, `completion_rate`, `most_consistent`, `needs_attention`, `no_data_yet` to all three `strings.xml` files (`values/`, `values-ru/`, `values-kk/`).

3. **Wire up `MainActivity`.** In `OnNavigationItemSelected`, add `ResourceConstant.Id.navigation_statistics => new StatisticsFragment()` to the switch expression. One-line change to an existing switch.

4. **Create `StatisticsFragment.cs`.** Follows the same `OnCreateView` pattern as `TrackerFragment`: inflate the layout, instantiate `Database` at `Path.Combine(Environment.SpecialFolder.Personal, "habits.db")`, call async `LoadData()`. Once improvement #10 (shared Database singleton) is implemented, the fragment should accept the shared instance instead of creating its own.

5. **Create `StatisticsCalculator.cs`.** A plain C# class with no Android dependencies that accepts `List<Habit> habits` and `List<HabitCompletion> completions` and exposes computed properties. Keeping all computation logic here rather than inline in the fragment makes it unit-testable without an emulator. Expose:
   - `int TotalHabits`
   - `int TrackedToday`
   - `int CompletedToday`
   - `List<HabitStreak>` — record `{ Habit Habit, int CurrentStreak }`, sorted descending by streak
   - `List<DayColumn>` — record `{ DateTime Date, List<(string ColorHex, bool Completed)> Dots }`, covering the last 7 days
   - `List<HabitRate>` — record `{ Habit Habit, double Rate }`, filtered to habits with at least 1 tracked day, sorted descending
   - `HabitRate? BestHabit`
   - `HabitRate? WorstHabit` — lowest rate among habits with at least 5 tracked days

6. **Implement `LoadData()` in `StatisticsFragment`.** Call both `GetHabitsAsync()` and `GetHabitCompletionsAsync()` in parallel via `Task.WhenAll`. Pass both results to `new StatisticsCalculator(habits, completions)`. Post all UI updates via `Activity.RunOnUiThread`. Bind today-summary `TextViews` directly. Pass `calculator.HabitStreaks` to `StreakAdapter`, `calculator.DayColumns` to the 7-day grid builder method, `calculator.HabitRates` to `RateAdapter`, and `calculator.BestHabit` / `calculator.WorstHabit` to the badge rows.

7. **Create `fragment_statistics.xml`.** Root is `ScrollView` > vertical `LinearLayout` containing:
   - Title `TextView` using `@style/HabitTitle`
   - 3-tile summary `LinearLayout` (horizontal, `android:layout_weight="1"` on each tile)
   - "Current Streaks" section header + `RecyclerView` `@+id/streak_list` with `android:nestedScrollingEnabled="false"` (required when a RecyclerView sits inside a ScrollView)
   - "Last 7 Days" section header + `GridLayout` `@+id/week_grid` with `android:columnCount="7"`
   - "30-Day Completion Rate" section header + `RecyclerView` `@+id/rate_list` with `android:nestedScrollingEnabled="false"`
   - Best/Worst card `LinearLayout` with two side-by-side rows

8. **Create item layouts.** `item_stat_streak.xml`: color circle `View` (16dp, `@drawable/circle_shape`) + `TextView` habit name (`layout_weight="1"`) + `TextView` streak badge right-aligned. `item_stat_rate.xml`: `TextView` habit name + `ProgressBar` (horizontal, `android:max="100"`, `layout_weight="1"`) + `TextView` percentage. Both follow the same dimension and padding conventions as `item_habit.xml`.

9. **Build the 7-day grid programmatically.** The `GridLayout` declares `columnCount="7"` and starts empty. In `LoadData`, for each `DayColumn`: build a vertical `LinearLayout`, add colored dot `View` children (one per completed habit), then add a day-label `TextView`. Call `weekGrid.AddView(column)`. Call `weekGrid.RemoveAllViews()` at the start of each `LoadData` to handle reloads cleanly.

10. **Create `StreakAdapter` and `RateAdapter`.** Both follow the exact pattern of `HabitAdapter` — constructors accept a typed list, `OnBindViewHolder` sets the relevant views. In `StreakAdapter.OnBindViewHolder`, apply `(holder.ColorIndicator.Background as GradientDrawable)?.SetColor(Color.ParseColor(habit.ColorHex))` — the same pattern already present in both `TrackerAdapter` and `HabitAdapter`. In `RateAdapter.OnBindViewHolder`, set `holder.ProgressBar.ProgressTintList = ColorStateList.ValueOf(Color.ParseColor(habit.ColorHex))`.

---

#### Data model notes

No schema migration is required for the initial implementation. The full `GetHabitCompletionsAsync()` pulls the entire table once and all aggregations run in C#. For 10 habits over 90 days that is at most ~900 rows — negligible.

The one future optimization worth flagging: if users accumulate months of data, the streak backward-walk is O(history_depth x num_habits). If profiling reveals a real problem, add an `int CurrentStreak` column to the `Habits` table and update it inside `TrackerFragment.OnItemClick` each time a completion is toggled. This makes streak reads O(1) at the cost of a write per toggle. Do not implement proactively — profile first.

`GetHabitCompletionsForDateAsync` is not needed on this page. The single `GetHabitCompletionsAsync()` call covers everything; all date-range slicing is done in C# within `StatisticsCalculator`.

---

**Priority: High**

---

### ~~22. Daily reminder notifications~~ ✅ RESOLVED
**Description:** Allow users to set a daily push notification time per habit or globally ("Time to log your habits!"). The app currently has no notification infrastructure at all; adding even a single configurable daily reminder would substantially improve retention.
**Fix:** Added a global daily reminder configured from Settings ("Daily reminder: off" → time picker → "Daily reminder: 20:00", with change-time/disable options). `ReminderReceiver` schedules a one-shot `AlarmManager.SetWindow` alarm (10-minute window, no exact-alarm permission needed) that re-arms itself for the next day on each firing; `BootReceiver` and `MainActivity` re-arm it after reboots/reinstalls. The notification (channel `daily_reminder`, `NotificationCompat`) shows the count of unfinished habits ("You have N habit(s) left to complete today"), is skipped entirely when everything tracked today is done, follows the in-app language preference, and opens the app on tap. `POST_NOTIFICATIONS` runtime permission is requested when the user enables the reminder (API 33+).
**Priority: High**

---

### ~~23. Weekly overview / progress calendar view~~ ✅ RESOLVED
**Description:** Add a week-strip or month-grid view on the Tracker screen showing colored dots or checkmarks for past completion on each day. Users need visual progress reinforcement; the current design only shows one day at a time with no history at a glance.
**Fix:** Added a week strip card to the Tracker screen (below the day-shortcut buttons) showing the Monday-start calendar week around the selected date. Each column shows the locale-aware day abbreviation, day number, and up to 4 dots colored per habit completed that day. The selected day is highlighted with a primary-color pill (dots/text turn white), today's number renders in the primary color, and tapping any column navigates the tracker to that date. Built programmatically in `TrackerFragment.UpdateWeekStrip`, re-rendered from `LoadData` so completions update the dots live.
**Priority: High**

---

### ~~24. Habit ordering / drag-to-reorder~~ ✅ RESOLVED
**Description:** Habits are displayed in insertion order with no way to reorder them. Add a drag handle to each item in the Habits list and use `ItemTouchHelper` drag support (it already supports drag via `onMove`) to let users set their preferred order. Store the order as an integer rank column on the `Habit` model.
**Fix:** Added `SortOrder int` to `Habit` model (auto-migrated). Added `ic_drag_handle.xml` and drag handle `ImageView` to `item_habit.xml`. `HabitAdapter` starts drag via `ItemTouchHelper.StartDrag` on touch. `HabitSwipeCallback.OnMove` swaps items; `ClearView` persists new order to DB via `UpdateHabitSortOrdersAsync`. `GetHabitsAsync` orders by `SortOrder`.
**Priority: Medium**

---

### ~~25. Habit notes / journal entry per day~~ ✅ RESOLVED
**Description:** Allow users to add a short free-text note when marking a habit complete (e.g., "Ran 5 km" or "Meditated for 15 min"). Add an optional `Notes` column to `HabitCompletion` and a small text input that appears when the user taps the completion checkbox.
**Fix:** Added `Notes string` to `HabitCompletion` (auto-migrated). `OnItemClick` now shows a notes dialog before completing a habit; notes are stored with the completion and displayed below the habit name in `item_tracker_habit.xml` (hidden when empty).
**Priority: Medium**

---

### ~~26. Habit archiving instead of hard delete~~ ✅ RESOLVED
**Description:** Currently deleting a habit is irreversible and (per bug #1) orphans all historical completion data. Add an `IsArchived` boolean to the `Habit` model so users can hide habits they no longer practice without losing their history. Show archived habits in a separate collapsed section or a dedicated "Archive" screen.
**Fix:** Added `IsArchived bool` to `Habit` (auto-migrated). Swipe-left on habits is now "Archive" (not delete). Added "Archived Habits" button to `fragment_habits.xml`; dialog shows archived habits with per-item "Restore" and "Delete permanently" options. `GetHabitsAsync` filters to active habits only.
**Priority: Medium**

---

### ~~27. Data backup and restore (export/import JSON or CSV)~~ ✅ RESOLVED
**Description:** The app stores everything in a local SQLite file with no backup path. If the user uninstalls the app or changes devices, all data is lost. Add an Export option in Settings that writes a JSON/CSV file to the user's Downloads folder, and an Import option to restore it.
**Fix:** Added "Export Data" and "Import Data" `MaterialButton`s to `fragment_settings.xml`. Export serializes all habits + completions to `Downloads/HabitTracker.json` using `System.Text.Json`. Import uses `Intent.ActionOpenDocument` file picker, shows confirmation dialog before replacing data, then deserializes and restores via `ClearTablesAsync` + batch insert.
**Priority: Medium**

---

### ~~28. Habit categories / groups~~ ✅ RESOLVED
**Description:** Let users assign habits to self-defined categories (e.g., Health, Work, Personal) and display them grouped in both the Habits and Tracker lists. This helps users with more than 5-6 habits manage their list without it becoming overwhelming.
**Fix:** Added `Category string` to `Habit` (auto-migrated). The add/edit habit dialog has a free-text "Category (optional)" `AutoCompleteTextView` suggesting existing categories. Both `HabitAdapter` and `TrackerAdapter` are now row-based (header/item view types, `item_category_header.xml`): uncategorized habits appear first with no header, then each category alphabetically under an uppercase header. Headers are not draggable/swipeable; drag-to-reorder is constrained within a category. Category is included in JSON export/import automatically.
**Priority: Low**

---

### ~~29. Home screen widget showing today's habit completion progress~~ ✅ RESOLVED
**Description:** An Android App Widget showing a compact list of today's habits with checkboxes (or a progress ring showing X of N complete) would surface the app's value without requiring the user to open it, driving daily engagement.
**Fix:** Added `HabitWidgetProvider` (`AppWidgetProvider`) with `widget_habits.xml` layout (title, progress text, progress bar, habit list via `RemoteViews`). Shows "X of Y completed" with a progress bar and up to 5 habits (✓/○ prefixed, incomplete-first), tapping the widget opens `MainActivity`. Refreshes on app launch, on every Tracker data mutation (`HabitWidgetProvider.RequestUpdate`), and after import, plus a 30-minute periodic update. Widget text follows the in-app language preference via `GetLocalizedContext`.
**Priority: Low**

---

### ~~30. Onboarding flow for first-time users~~ ✅ RESOLVED
**Description:** New users land directly in the empty Tracker with no guidance. Add a 2-3 step onboarding that walks users through creating their first habit and adding it to the tracker. This addresses discoverability and the high drop-off rate typical of empty first-launch experiences.
**Fix:** `MainActivity.ShowOnboardingIfFirstRun()` checks `onboarding_completed` in SharedPreferences. On first launch it shows a 3-step dialog (Welcome / Create Habits / Track Daily) with Next/Back navigation. After step 3 "Get Started" is tapped, the flag is set and the flow never shows again. All strings translated into KK/RU/EN.
**Priority: Medium**

---

## Summary Priority Table

| # | Area | Title | Priority |
|---|------|-------|----------|
| ~~1~~ | ~~Bug~~ | ~~Delete habit leaks completion records~~ | ~~High~~ ✅ |
| ~~2~~ | ~~Bug~~ | ~~Race condition on habit delete by position~~ | ~~High~~ ✅ |
| ~~3~~ | ~~Bug~~ | ~~Race condition on tracker swipe delete~~ | ~~High~~ ✅ |
| ~~4~~ | ~~Bug~~ | ~~Hardcoded English strings in dialog XML~~ | ~~High~~ ✅ |
| ~~5~~ | ~~Bug~~ | ~~`{0}` placeholder convention inconsistency~~ | ~~Medium~~ ✅ |
| ~~6~~ | ~~Bug~~ | ~~Hardcoded 2-second splash delay~~ | ~~Medium~~ ✅ |
| ~~7~~ | ~~Bug~~ | ~~Unnecessary INTERNET permission~~ | ~~Low~~ ✅ |
| ~~8~~ | ~~Bug~~ | ~~`dividerColor` missing from dark theme~~ | ~~Medium~~ ✅ |
| ~~9~~ | ~~Bug~~ | ~~`colorEdit` missing from dark theme~~ | ~~Low~~ ✅ |
| ~~10~~ | ~~Improvement~~ | ~~Shared Database instance across fragments~~ | ~~High~~ ✅ |
| ~~11~~ | ~~Improvement~~ | ~~Use DiffUtil instead of NotifyDataSetChanged~~ | ~~Medium~~ ✅ |
| ~~12~~ | ~~Improvement~~ | ~~Empty-state UI on both lists~~ | ~~High~~ ✅ |
| ~~13~~ | ~~Improvement~~ | ~~Max length validation on habit name~~ | ~~Medium~~ ✅ |
| ~~14~~ | ~~Improvement~~ | ~~Copy-week confirmation + better feedback~~ | ~~Medium~~ ✅ |
| ~~15~~ | ~~Improvement~~ | ~~Locale-aware date formatting~~ | ~~Medium~~ ✅ |
| ~~16~~ | ~~Improvement~~ | ~~Theme toggle discoverability~~ | ~~Low~~ ✅ |
| ~~17~~ | ~~Improvement~~ | ~~Fragment back-stack / caching~~ | ~~Medium~~ ✅ |
| ~~18~~ | ~~Improvement~~ | ~~DB object lifecycle tied to fragment lifecycle~~ | ~~High~~ ✅ |
| ~~19~~ | ~~Improvement~~ | ~~Copy-week empty feedback~~ | ~~Low~~ ✅ |
| ~~20~~ | ~~Improvement~~ | ~~Swipe label text density independence~~ | ~~Medium~~ ✅ |
| ~~21~~ | ~~Feature~~ | ~~Statistics page (bottom nav, 5 sections)~~ | ~~High~~ ✅ |
| ~~22~~ | ~~Feature~~ | ~~Daily reminder notifications~~ | ~~High~~ ✅ |
| ~~23~~ | ~~Feature~~ | ~~Weekly/monthly calendar progress view~~ | ~~High~~ ✅ |
| ~~24~~ | ~~Feature~~ | ~~Drag-to-reorder habits~~ | ~~Medium~~ ✅ |
| ~~25~~ | ~~Feature~~ | ~~Per-completion notes~~ | ~~Medium~~ ✅ |
| ~~26~~ | ~~Feature~~ | ~~Habit archiving~~ | ~~Medium~~ ✅ |
| ~~27~~ | ~~Feature~~ | ~~Data export / import~~ | ~~Medium~~ ✅ |
| ~~28~~ | ~~Feature~~ | ~~Habit categories~~ | ~~Low~~ ✅ |
| ~~29~~ | ~~Feature~~ | ~~Home screen widget~~ | ~~Low~~ ✅ |
| ~~30~~ | ~~Feature~~ | ~~Onboarding flow~~ | ~~Medium~~ ✅ |

---

# Round 2 — Suggestions

_Added 2026-06-13, based on a fresh source review after all 30 round-1 items were closed. The app now has: a daily tracker with a week strip, categorized habits (categories being moved to their own table), archiving, drag-to-reorder, per-completion notes, JSON export/import, a home screen widget, a configurable daily reminder notification, onboarding, three languages, and dark mode._

## Bugfixes

### ~~31. Statistics page (#21) is marked resolved but does not exist in the codebase~~ ✅ RESOLVED
**Description:** Item #21 is struck through as ✅ RESOLVED, but there is no `StatisticsFragment.cs`, no `StatisticsCalculator.cs`, no `fragment_statistics.xml`, and `bottom_navigation_menu.xml` contains only Tracker / Habits / Settings. Either the implementation was lost (never committed, or removed in a later change) or the roadmap entry was marked in error. The full five-section spec in #21 is still valid and unimplemented: today's summary tiles, per-habit streaks, a 7-day grid, 30-day completion rates, and best/worst badges. The app currently has no streaks or history aggregation anywhere, so this remains the highest-value missing surface.
**Fix:** Implemented the Statistics page per the #21 spec. A new `navigation_statistics` tab (bar-chart icon) sits between Habits and Settings. `StatisticsCalculator` (android-free, unit-testable) computes all sections from `GetHabitsAsync` + `GetHabitCompletionsAsync`: today's summary tiles (total / tracked / completed), per-habit current streaks (a completed today extends the streak, an incomplete today does not break it), a 7-day dot grid (habit-colored dots per completed habit, faint dot on empty days), 30-day completion rates (completed days / tracked days, habit-tinted progress bars), and Most consistent / Needs attention badges (the latter requires ≥5 tracked days). `StatisticsFragment` reloads on every `OnHiddenChanged(false)` so the numbers are fresh each time the tab is opened; an empty state shows until the first habit exists. Strings added in EN/RU/KK.
**Priority: High**

---

### ~~32. `async void` event handlers can crash the app on any database error~~ ✅ RESOLVED
**Description:** There are 15 `async void` lambdas/methods across `TrackerFragment`, `HabitsFragment`, and `SettingsFragment` (click handlers, swipe callbacks, dialog buttons). An exception thrown after the first `await` in an `async void` method — e.g. a locked SQLite file or a failed migration — propagates to the synchronization context and kills the process instead of being catchable by the caller. Introduce a small helper (e.g. `SafeFireAndForget(Task, Context)` that catches, logs, and shows a generic error toast) and route all fire-and-forget UI handlers through it.
**Fix:** Added `UiSafe.Run(Context?, Func<Task>)` — the single intentional `async void` in the app — which awaits the work inside a try/catch, logs any exception, and shows a generic error toast (`generic_error`, EN/RU/KK). All 28 fire-and-forget handlers (click/swipe/dialog-button lambdas and the `Load*`/`Show*Dialog` methods) were routed through it: named `async void` methods became thin sync wrappers delegating to an `async Task` body, and inline lambdas now wrap their body in `UiSafe.Run`. `OnActivityResult` (which can't change signature) was de-`async`'d since its body was synchronous, with its DB-touching positive-button handler routed through the helper. No bare `async void` UI handlers remain; the app can no longer be crashed by a post-await exception in a handler.
**Priority: Medium**

---

## Improvements

### ~~33. Export should use the system file picker instead of silently overwriting Downloads/HabitTracker.json~~ ✅ RESOLVED
**Description:** `ExportDataAsync` writes to a fixed path via `Environment.GetExternalStoragePublicDirectory` (deprecated since API 29) and overwrites any previous export without warning, so users cannot keep more than one backup. Switch to `Intent.ActionCreateDocument` (SAF) with a timestamped default name like `HabitTracker-2026-06-13.json`, mirroring the existing `ActionOpenDocument` import flow. This also removes the legacy `WRITE_EXTERNAL_STORAGE` permission.
**Fix:** Export uses `ActionCreateDocument` with a dated default name (`BackupSerializer.SuggestedFileName` → `HabitTracker-2026-11-28.json`), so earlier backups are kept. The legacy `WRITE_EXTERNAL_STORAGE`/`READ_EXTERNAL_STORAGE` permissions were removed from the manifest.
**Priority: Medium**

---

### ~~34. Add a schema version field to the export format~~ ✅ RESOLVED
**Description:** `ExportData` carries no version marker. The category refactor already forced the import path to sniff "old format" by checking `CategoryId == 0 && Category != \"\"`. A `"Version": 2` field would make future format changes explicit and let import fail fast with a clear message on files from a newer app version.
**Fix:** `ExportData.Version` (current = 2) is written on export. `BackupSerializer.Parse` validates the whole file before anything is touched (requires a `Habits` array, named habits, unique ids) and rejects newer versions with a dedicated "update the app first" message. Unversioned files are treated as v1 and still import (verified with a June backup).
**Priority: Low**

---

### ~~35. Tracker loses the selected date when the theme or language is changed~~ ✅ RESOLVED
**Description:** `SettingsFragment` applies theme/language via `Activity.Recreate()`. Fragments are restored, but `TrackerFragment._selectedDate` is a plain field, so it silently resets to `DateTime.Today`. A user browsing last Tuesday who flips dark mode returns to "Today". Persist the selected date in `OnSaveInstanceState` / restore it in `OnCreateView` (or a saved-state field on the fragment's arguments).
**Fix:** `TrackerFragment` saves the selected date in `OnSaveInstanceState` and restores it in `OnCreate`, so theme/language changes keep the day the user was on.
**Priority: Low**

---

### ~~36. The six-color palette is duplicated in both habit dialogs and is not extensible~~ ✅ RESOLVED
**Description:** `ShowAddHabitDialog` and `ShowEditHabitDialog` each contain an identical inline `colorOptions` array mapping six view ids to hex strings, which must be kept in sync with `dialog_add_habit.xml` and the six `color_option_N_bg` drawables. Extract a single palette constant, generate the swatch views programmatically, and consider widening the palette (or a custom color picker) since six colors limits visual distinction once users have many habits.
**Fix:** `Core/HabitPalette` is the single palette (widened to 12 colors). The add/edit dialogs were merged into one `ShowHabitDialogAsync`, which builds the swatch grid from the palette; the six `color_option_N_bg` drawables were deleted. Colors saved by older builds stay selectable via `HabitPalette.WithCurrent`.
**Priority: Low**

---

### ~~37. `HabitCompletions.DueDate` has no index~~ ✅ RESOLVED
**Description:** Every tracker load, widget refresh, and reminder check runs a `DueDate >= day && DueDate < nextDay` range query; `HabitId` is `[Indexed]` but `DueDate` is not, so these are full table scans. One `[Indexed]` attribute on `DueDate` fixes it (sqlite-net creates the index on the next `CreateTableAsync`).
**Fix:** `[Indexed]` on `HabitCompletion.DueDate`. The tracker now loads only the visible week (`GetHabitCompletionsInRangeAsync`) instead of the full history on every tap.
**Priority: Low**

---

### ~~38. No automated tests~~ ✅ RESOLVED
**Description:** The solution has zero test projects. Pure logic keeps accumulating in UI classes where it cannot be tested without an emulator: adapter row-building/grouping (`BuildRows` in both adapters), week-strip date math (Monday-start week calculation, duplicated in `CopyHabitsForWeek` and `UpdateWeekStrip`), import id-remapping, and the legacy category migration. Add a plain net10.0 xUnit project, extract those pieces into testable classes (the #21 spec already proposed `StatisticsCalculator` as android-free for exactly this reason), and cover the migration/import edge cases.
**Fix:** New `HabitTracker.Tests` (net10.0, xUnit) links the Android-free sources (`Data/`, `Core/`, `StatisticsCalculator.cs`) and runs against real SQLite temp files: statistics, schedule/date math, palette, backup parse/serialize, transactional import + rollback, legacy category migration, category delete/rename/merge, schedule auto-population, sort-order updates.
**Priority: Medium**

---

### ~~39. Accessibility pass~~ ✅ RESOLVED
**Description:** Several interactive elements are invisible or meaningless to TalkBack: the week-strip day columns and completion dots are bare `View`s with no `ContentDescription`; the drag handle consumes touches with no accessibility action; habit color is the only signal distinguishing dots in the strip and the widget. Add content descriptions ("Thursday June 11, 2 of 3 completed"), `ImportantForAccessibility` settings, and an `AccessibilityDelegate` for drag/swipe alternatives.
**Fix:** Week-strip columns and month cells have spoken descriptions ("Thursday, June 11, 2 of 3 completed, selected"); dots are hidden from TalkBack. Tracker rows describe their state and notes and offer a "Remove from day" action; habit rows offer Edit / Archive / Move up / Move down actions (swipe and drag alternatives). Color swatches and schedule day toggles announce position and selected state.
**Priority: Medium**

---

## New Features

### ~~40. Habit schedules — auto-populate the daily tracker~~ ✅ RESOLVED
**Description:** Today every habit must be added to every day manually (or via "Copy for this week"), which is the single largest source of daily friction and the most likely reason a user's tracker is empty when the reminder fires. Add a per-habit schedule (daily, or specific weekdays) stored on `Habit` (e.g. a bitmask column). On tracker load for a date, auto-create missing `HabitCompletion` rows for habits scheduled that day. "Copy for this week" becomes unnecessary for scheduled habits, the reminder's pending count becomes accurate by construction, and the widget always has content.
**Fix:** `Habit.ScheduleDays` weekday bitmask, set via day toggles + "Every day" in the habit dialog. `Database.EnsureScheduledCompletionsAsync` adds rows for today/future days when the tracker, widget, reminder, or midnight refresh runs; past days are never back-filled. A `ScheduleLog` table records auto-added (habit, day) pairs so a habit removed from a day is not re-added.
**Priority: High**

---

### ~~41. Category management screen~~ ✅ RESOLVED
**Description:** With categories now first-class rows in a `Categories` table, they can be created from the habit dialog but never renamed or deleted — empty or misspelled categories accumulate forever and still appear in the dropdown. Add a management surface (e.g. a dialog from the Habits screen, like "Archived Habits"): rename a category (updates every grouped header at once — a key benefit of the refactor), delete one (habits fall back to "No category"), and show a habit count per category.
**Fix:** Added a "Categories" button to the Habits screen (under Add Habit). It opens a dialog listing existing categories with a "+ New category…" action; tapping a category opens a detail dialog showing only that category's habits and a Delete action. Per the requested behavior, deletion is destructive: a confirmation modal warns it will permanently remove the category and all N habits in it (with their tracking history), backed by `Database.DeleteCategoryAsync`, which cascades to each habit's `HabitCompletion` rows. Tracker, Statistics, and Habits tabs now reload via `OnHiddenChanged` so the cascade is reflected everywhere; the widget is refreshed too. Strings added in EN/RU/KK. (Note: the original spec proposed soft-fallback-to-"No category" and rename; the implemented behavior follows the explicit later request to hard-delete the contained habits. Rename remains a possible follow-up.)
**Priority: Medium**

---

### ~~42. Monthly calendar view~~ ✅ RESOLVED
**Description:** The week strip (#23) covers the current week; a month grid (e.g. opened by tapping the date card header) would show completion density per day — a colored intensity square or dot per day, GitHub-contribution style — and let users jump to any date faster than the MaterialDatePicker. Reuses the same completions-by-date aggregation as the week strip.
**Fix:** Tapping the date card opens `MonthCalendarDialog`: a Monday-start month grid shaded by completed/tracked share (5 levels + legend), month navigation, and tap-to-jump. "Change Date" still opens the standard picker (whose UTC/local off-by-one-day conversion was also fixed).
**Priority: Low**

---

### ~~43. Widget polish: deep link, midnight refresh, theming~~ ✅ RESOLVED
**Description:** Three small gaps in the #29 widget: (a) tapping opens `MainActivity` on whatever tab was last active — it should deep-link to the Tracker tab via an intent extra; (b) just after midnight the widget still shows yesterday's list until the next 30-minute update — schedule an exact-enough midnight `AlarmManager` refresh or use `android:updatePeriodMillis` plus a date-change check in `OnUpdate`; (c) the background uses the app's `surfaceColor` rather than Material You dynamic theming (`@android:color/system_*` on API 31+).
**Fix:** (a) widget and notification taps use `MainActivity.CreateOpenTrackerIntent` (`open_tab=tracker`, handled in `OnNewIntent`) and land on today's Tracker; (b) `DayChangeReceiver` runs just after midnight to add the new day's scheduled habits and refresh the widget; (c) widget colors come from `widget*` tokens that map to Material You `system_*` colors on API 31+ (`values-v31`, `values-night-v31`, `drawable-v31` with the system widget corner radius).
**Priority: Low**

---

### ~~44. Reminder UX: surface permission state and per-habit times~~ ✅ RESOLVED
**Description:** If the user denies `POST_NOTIFICATIONS`, the reminder stays "enabled" in Settings but never fires — nothing in the UI reveals why. Show a warning row in Settings when the reminder is enabled but the permission is denied, with a tap-through to the system settings page. Separately, the original #22 vision included per-habit reminder times ("Meditate at 07:00, Journal at 22:00"); the `ReminderReceiver`/scheduling infrastructure now exists to extend with a per-habit `ReminderTime` column and one alarm per distinct time.
**Fix:** Settings shows a warning row whenever a reminder is configured but notifications are blocked; tapping it opens the app's notification settings. Habits have an optional `ReminderMinutes`; `ReminderScheduler.SyncHabitRemindersAsync` keeps one alarm per distinct time (stale times cancelled) and the receiver notifies with the pending habits for that time. All alarms are re-armed on boot, time/time-zone change, and app update.
**Priority: Medium**

---

## Round 2 Summary Table

| # | Area | Title | Priority |
|---|------|-------|----------|
| ~~31~~ | ~~Bug~~ | ~~Statistics page marked resolved but missing~~ | ~~High~~ ✅ |
| ~~32~~ | ~~Bug~~ | ~~`async void` handlers crash on DB errors~~ | ~~Medium~~ ✅ |
| ~~33~~ | ~~Improvement~~ | ~~Export via SAF picker, no silent overwrite~~ | ~~Medium~~ ✅ |
| ~~34~~ | ~~Improvement~~ | ~~Schema version field in export JSON~~ | ~~Low~~ ✅ |
| ~~35~~ | ~~Improvement~~ | ~~Tracker date lost on theme/language change~~ | ~~Low~~ ✅ |
| ~~36~~ | ~~Improvement~~ | ~~Deduplicate and extend color palette~~ | ~~Low~~ ✅ |
| ~~37~~ | ~~Improvement~~ | ~~Index `HabitCompletions.DueDate`~~ | ~~Low~~ ✅ |
| ~~38~~ | ~~Improvement~~ | ~~Add unit test project for pure logic~~ | ~~Medium~~ ✅ |
| ~~39~~ | ~~Improvement~~ | ~~Accessibility (TalkBack) pass~~ | ~~Medium~~ ✅ |
| ~~40~~ | ~~Feature~~ | ~~Habit schedules / auto-populate tracker~~ | ~~High~~ ✅ |
| ~~41~~ | ~~Feature~~ | ~~Category management screen~~ | ~~Medium~~ ✅ |
| ~~42~~ | ~~Feature~~ | ~~Monthly calendar view~~ | ~~Low~~ ✅ |
| ~~43~~ | ~~Feature~~ | ~~Widget deep link, midnight refresh, theming~~ | ~~Low~~ ✅ |
| ~~44~~ | ~~Feature~~ | ~~Reminder permission state + per-habit times~~ | ~~Medium~~ ✅ |
---

# Round 2 Review — Fixes

_Added 2026-11-28 from a code review of the round-2 codebase. All items below are resolved._

| Issue | Fix |
|-------|-----|
| Import could wipe all data: tables were cleared, then rows inserted one by one with no transaction | The file is parsed and validated first; the confirmation shows habit/record counts; `Database.ImportAsync` replaces everything inside one `RunInTransactionAsync`, so a failure rolls back and existing data is kept (unit-tested) |
| `ApplicationId` was `HabitTracker` (not a valid Play Store package name) | Now `com.b0ran0v.habittracker`; versionCode/versionName are driven from the csproj (`ApplicationVersion` 2 / `1.1`). **Changing the ID installs as a new app: export a backup from the old install and import it into the new one.** |
| Deleting a category permanently deleted all of its habits and history | Default is now "Keep habits" (they become uncategorized); deleting the habits too is a separate, second-confirmed choice. Categories can also be renamed (renaming to an existing name merges them) and the list shows habit counts |
| Tracker reloaded every completion ever recorded on each load/tap | Loads only the visible week via an indexed range query |
| A new `Database` connection was opened on every activity recreation, plus one for the widget | `Database.Shared` is a single process-wide instance used by activities, fragments, widget, and receivers |
| `alreadyTrackedIds` read UI-owned lists that only worked because the adapter mutated them | The add-to-day dialog queries the DB; the adapter owns its rows |
| No undo for swipe actions | Swipe-to-archive and remove-from-day show an Undo snackbar |
| Migrated columns held `NULL` for pre-existing rows (sqlite-net adds nullable columns without defaults), so `CategoryId = 0` never matched and `!IsArchived` could hide habits | One-time NULL normalization on startup; covered by the legacy-migration test |
| Permanently deleting an archived habit had no confirmation | Confirmation dialog added; deletion is a single transaction (habit, history, schedule log) |
| `SQLitePCLRaw` native library flagged by GHSA-2m69-gcr7-jv3q | `bundle_green` 2.1.11 plus a pinned patched `lib.e_sqlite3(.android)` 2.1.14 |
