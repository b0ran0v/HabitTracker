using HabitTracker.Core;
using SQLite;

namespace HabitTracker.Data;

public class Database
{
    private static readonly object SharedGate = new();
    private static Database? _shared;

    // One connection for the whole process (activities, widget, reminder and boot
    // receivers). sqlite-net serializes work on a connection, which is what makes
    // the read-then-write transactions below safe against each other.
    public static Database Shared
    {
        get
        {
            lock (SharedGate)
                return _shared ??= new Database(DefaultPath);
        }
    }

    public static string DefaultPath
    {
        get
        {
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, "habits.db");
        }
    }

    private readonly SQLiteAsyncConnection _database;
    private readonly Task _initializationTask;

    public Database(string dbPath)
    {
        _database = new SQLiteAsyncConnection(dbPath);
        _initializationTask = InitializeDatabase();
    }

    private async Task InitializeDatabase()
    {
        await _database.CreateTableAsync<Habit>();
        await _database.CreateTableAsync<HabitCompletion>();
        await _database.CreateTableAsync<Category>();
        await _database.CreateTableAsync<ScheduleLogEntry>();
        await NormalizeMigratedNullsAsync();
        await MigrateLegacyCategoryColumnAsync();
    }

    // sqlite-net adds new columns as nullable without a default, so rows that existed
    // before a column was introduced hold NULL. NULL breaks the boolean/zero filters
    // used throughout (e.g. `!IsArchived` would hide the row), so normalize once.
    private async Task NormalizeMigratedNullsAsync()
    {
        await _database.RunInTransactionAsync(conn =>
        {
            conn.Execute("UPDATE Habits SET IsArchived = 0 WHERE IsArchived IS NULL");
            conn.Execute("UPDATE Habits SET SortOrder = 0 WHERE SortOrder IS NULL");
            conn.Execute("UPDATE Habits SET CategoryId = 0 WHERE CategoryId IS NULL");
            conn.Execute("UPDATE Habits SET ScheduleDays = 0 WHERE ScheduleDays IS NULL");
            conn.Execute("UPDATE HabitCompletions SET Notes = '' WHERE Notes IS NULL");
        });
    }

    public Task CloseAsync() => _database.CloseAsync();

    // Older versions stored the category as a free-text column on Habits;
    // convert those values into Categories rows and CategoryId references once.
    private async Task MigrateLegacyCategoryColumnAsync()
    {
        List<LegacyCategoryRow> legacy;
        try
        {
            legacy = await _database.QueryAsync<LegacyCategoryRow>(
                "SELECT Id, Category FROM Habits WHERE Category IS NOT NULL AND TRIM(Category) != '' AND CategoryId = 0");
        }
        catch (SQLiteException)
        {
            return; // Fresh installs have no legacy Category column to migrate
        }
        if (legacy.Count == 0) return;

        await _database.RunInTransactionAsync(conn =>
        {
            var byName = conn.Table<Category>().ToList()
                .GroupBy(c => c.Name.Trim(), StringComparer.CurrentCultureIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.CurrentCultureIgnoreCase);
            foreach (var row in legacy)
            {
                var category = FindOrCreateCategory(conn, byName, row.Category);
                conn.Execute("UPDATE Habits SET CategoryId = ? WHERE Id = ?", category.Id, row.Id);
            }
            conn.Execute("UPDATE Habits SET Category = ''");
        });
    }

    private class LegacyCategoryRow
    {
        public int Id { get; set; }
        public string Category { get; set; } = string.Empty;
    }

    private static Category FindOrCreateCategory(SQLiteConnection conn,
        Dictionary<string, Category> byName, string name)
    {
        var trimmed = name.Trim();
        if (byName.TryGetValue(trimmed, out var existing)) return existing;
        var category = new Category { Name = trimmed };
        conn.Insert(category);
        byName[trimmed] = category;
        return category;
    }

    private async Task<List<Habit>> PopulateCategoryNamesAsync(List<Habit> habits)
    {
        var nameById = (await _database.Table<Category>().ToListAsync())
            .ToDictionary(c => c.Id, c => c.Name);
        foreach (var habit in habits)
            habit.Category = nameById.GetValueOrDefault(habit.CategoryId, string.Empty);
        return habits;
    }

    // ---- Categories -------------------------------------------------------

    public async Task<List<Category>> GetCategoriesAsync()
    {
        await _initializationTask;
        var categories = await _database.Table<Category>().ToListAsync();
        return categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // Number of habits (active and archived) per category id
    public async Task<Dictionary<int, int>> GetCategoryHabitCountsAsync()
    {
        await _initializationTask;
        var habits = await _database.Table<Habit>().ToListAsync();
        return habits.Where(h => h.CategoryId != 0)
            .GroupBy(h => h.CategoryId)
            .ToDictionary(g => g.Key, g => g.Count());
    }

    public async Task<Category> GetOrCreateCategoryAsync(string name)
    {
        await _initializationTask;
        Category? result = null;
        await _database.RunInTransactionAsync(conn =>
        {
            var byName = conn.Table<Category>().ToList()
                .GroupBy(c => c.Name.Trim(), StringComparer.CurrentCultureIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.CurrentCultureIgnoreCase);
            result = FindOrCreateCategory(conn, byName, name);
        });
        return result!;
    }

    // Renames a category. If another category already has the new name, the two
    // are merged: this category's habits move there and this row is removed.
    // Returns the category the habits now belong to.
    public async Task<Category> RenameCategoryAsync(Category category, string newName)
    {
        await _initializationTask;
        var trimmed = newName.Trim();
        if (trimmed.Length == 0) throw new ArgumentException("Category name must not be empty.", nameof(newName));

        Category result = category;
        await _database.RunInTransactionAsync(conn =>
        {
            var duplicate = conn.Table<Category>().ToList().FirstOrDefault(c =>
                c.Id != category.Id && string.Equals(c.Name.Trim(), trimmed, StringComparison.CurrentCultureIgnoreCase));
            if (duplicate != null)
            {
                conn.Execute("UPDATE Habits SET CategoryId = ? WHERE CategoryId = ?", duplicate.Id, category.Id);
                conn.Delete<Category>(category.Id);
                result = duplicate;
            }
            else
            {
                conn.Execute("UPDATE Categories SET Name = ? WHERE Id = ?", trimmed, category.Id);
                category.Name = trimmed;
            }
        });
        return result;
    }

    // Deletes a category. By default its habits are kept and become uncategorized;
    // with deleteHabits they are removed permanently together with their history.
    public async Task DeleteCategoryAsync(Category category, bool deleteHabits = false)
    {
        await _initializationTask;
        await _database.RunInTransactionAsync(conn =>
        {
            if (deleteHabits)
            {
                var habitIds = conn.Table<Habit>().Where(h => h.CategoryId == category.Id).ToList().Select(h => h.Id);
                foreach (var habitId in habitIds)
                    DeleteHabitRows(conn, habitId);
            }
            else
            {
                conn.Execute("UPDATE Habits SET CategoryId = 0 WHERE CategoryId = ?", category.Id);
            }
            conn.Delete<Category>(category.Id);
        });
    }

    // ---- Habits -----------------------------------------------------------

    public async Task<List<Habit>> GetHabitsAsync()
    {
        await _initializationTask;
        var habits = await _database.Table<Habit>()
            .Where(h => !h.IsArchived)
            .OrderBy(h => h.SortOrder)
            .ToListAsync();
        return await PopulateCategoryNamesAsync(habits);
    }

    public async Task<List<Habit>> GetArchivedHabitsAsync()
    {
        await _initializationTask;
        var habits = await _database.Table<Habit>()
            .Where(h => h.IsArchived)
            .OrderBy(h => h.Name)
            .ToListAsync();
        return await PopulateCategoryNamesAsync(habits);
    }

    // Active habits first (in display order), then archived ones
    public async Task<List<Habit>> GetAllHabitsAsync()
    {
        await _initializationTask;
        var habits = await _database.Table<Habit>().ToListAsync();
        habits = habits.OrderBy(h => h.IsArchived).ThenBy(h => h.SortOrder).ToList();
        return await PopulateCategoryNamesAsync(habits);
    }

    public async Task UpdateHabitSortOrdersAsync(List<Habit> habits)
    {
        await _initializationTask;
        for (var i = 0; i < habits.Count; i++)
            habits[i].SortOrder = i;
        // Targeted updates so a stale in-memory habit can't overwrite newer columns
        await _database.RunInTransactionAsync(conn =>
        {
            foreach (var habit in habits)
                conn.Execute("UPDATE Habits SET SortOrder = ? WHERE Id = ?", habit.SortOrder, habit.Id);
        });
    }

    public async Task SetHabitArchivedAsync(Habit habit, bool archived)
    {
        await _initializationTask;
        habit.IsArchived = archived;
        await _database.ExecuteAsync("UPDATE Habits SET IsArchived = ? WHERE Id = ?", archived, habit.Id);
    }

    public Task ArchiveHabitAsync(Habit habit) => SetHabitArchivedAsync(habit, true);

    public Task UnarchiveHabitAsync(Habit habit) => SetHabitArchivedAsync(habit, false);

    public async Task<int> SaveHabitAsync(Habit habit)
    {
        await _initializationTask;
        if (habit.SortOrder == 0)
        {
            // New habits go to the end of the list instead of jumping to the top
            var max = await _database.ExecuteScalarAsync<int>("SELECT IFNULL(MAX(SortOrder), -1) FROM Habits");
            habit.SortOrder = max + 1;
        }
        return await _database.InsertAsync(habit);
    }

    public async Task<int> UpdateHabitAsync(Habit habit)
    {
        await _initializationTask;
        return await _database.UpdateAsync(habit);
    }

    // Removes the habit with its completion history and schedule log
    public async Task DeleteHabitPermanentlyAsync(Habit habit)
    {
        await _initializationTask;
        await _database.RunInTransactionAsync(conn => DeleteHabitRows(conn, habit.Id));
    }

    private static void DeleteHabitRows(SQLiteConnection conn, int habitId)
    {
        conn.Execute("DELETE FROM HabitCompletions WHERE HabitId = ?", habitId);
        conn.Execute("DELETE FROM ScheduleLog WHERE HabitId = ?", habitId);
        conn.Delete<Habit>(habitId);
    }

    // ---- Completions ------------------------------------------------------

    public async Task<List<HabitCompletion>> GetHabitCompletionsAsync()
    {
        await _initializationTask;
        return await _database.Table<HabitCompletion>().ToListAsync();
    }

    public async Task<List<HabitCompletion>> GetHabitCompletionsForDateAsync(DateTime date)
    {
        var day = date.Date;
        return await GetHabitCompletionsInRangeAsync(day, day.AddDays(1));
    }

    // Completions due in [from, toExclusive)
    public async Task<List<HabitCompletion>> GetHabitCompletionsInRangeAsync(DateTime from, DateTime toExclusive)
    {
        await _initializationTask;
        var start = from.Date;
        var end = toExclusive.Date;
        return await _database.Table<HabitCompletion>()
            .Where(c => c.DueDate >= start && c.DueDate < end)
            .ToListAsync();
    }

    public async Task<int> SaveHabitCompletionAsync(HabitCompletion completion)
    {
        await _initializationTask;
        return await _database.InsertAsync(completion);
    }

    public async Task<int> UpdateHabitCompletionAsync(HabitCompletion completion)
    {
        await _initializationTask;
        return await _database.UpdateAsync(completion);
    }

    public async Task<int> DeleteHabitCompletionAsync(HabitCompletion completion)
    {
        await _initializationTask;
        return await _database.DeleteAsync(completion);
    }

    // ---- Schedules --------------------------------------------------------

    // Adds a completion row for every active habit scheduled on `date` that has not
    // been auto-added to that day before. Past days are left alone so history stays
    // an honest record of what was actually tracked. Returns the number of rows added.
    public async Task<int> EnsureScheduledCompletionsAsync(DateTime date, DateTime? today = null)
    {
        await _initializationTask;
        var day = date.Date;
        if (day < (today ?? DateTime.Today).Date) return 0;

        var added = 0;
        await _database.RunInTransactionAsync(conn =>
        {
            var scheduled = conn.Table<Habit>()
                .Where(h => !h.IsArchived && h.ScheduleDays != 0)
                .ToList()
                .Where(h => HabitSchedule.IsScheduledOn(h.ScheduleDays, day))
                .ToList();
            if (scheduled.Count == 0) return;

            var next = day.AddDays(1);
            var tracked = conn.Table<HabitCompletion>()
                .Where(c => c.DueDate >= day && c.DueDate < next)
                .ToList().Select(c => c.HabitId).ToHashSet();
            var logged = conn.Table<ScheduleLogEntry>()
                .Where(e => e.Date == day)
                .ToList().Select(e => e.HabitId).ToHashSet();

            foreach (var habit in scheduled.Where(h => !logged.Contains(h.Id)))
            {
                conn.Insert(new ScheduleLogEntry { HabitId = habit.Id, Date = day });
                if (tracked.Contains(habit.Id)) continue;
                conn.Insert(new HabitCompletion
                {
                    HabitId = habit.Id,
                    CreatedDate = DateTime.Now,
                    DueDate = day
                });
                added++;
            }
        });
        return added;
    }

    // ---- Backup -----------------------------------------------------------

    public async Task<ExportData> ExportAsync(AppSettings? settings)
    {
        var habits = await GetAllHabitsAsync();
        var completions = await GetHabitCompletionsAsync();
        var categories = await GetCategoriesAsync();
        return new ExportData
        {
            Version = BackupSerializer.CurrentVersion,
            Habits = habits,
            Completions = completions,
            Categories = categories,
            Settings = settings
        };
    }

    // Replaces all data with the backup in a single transaction: if anything
    // fails midway the database rolls back and the user keeps their old data.
    public async Task ImportAsync(ExportData data)
    {
        await _initializationTask;
        await _database.RunInTransactionAsync(conn =>
        {
            conn.DeleteAll<HabitCompletion>();
            conn.DeleteAll<ScheduleLogEntry>();
            conn.DeleteAll<Habit>();
            conn.DeleteAll<Category>();

            var categoryIdMap = new Dictionary<int, int>();
            var byName = new Dictionary<string, Category>(StringComparer.CurrentCultureIgnoreCase);
            foreach (var source in data.Categories)
            {
                var category = FindOrCreateCategory(conn, byName, source.Name);
                categoryIdMap[source.Id] = category.Id;
            }

            var habitIdMap = new Dictionary<int, int>();
            foreach (var source in data.Habits)
            {
                var categoryId = 0;
                if (source.CategoryId != 0)
                    categoryId = categoryIdMap.GetValueOrDefault(source.CategoryId);
                else if (!string.IsNullOrWhiteSpace(source.Category))
                    categoryId = FindOrCreateCategory(conn, byName, source.Category).Id; // pre-CategoryId backups

                var habit = new Habit
                {
                    Name = source.Name.Trim(),
                    ColorHex = string.IsNullOrWhiteSpace(source.ColorHex) ? HabitPalette.Default : source.ColorHex,
                    SortOrder = source.SortOrder,
                    IsArchived = source.IsArchived,
                    CategoryId = categoryId,
                    ScheduleDays = source.ScheduleDays & HabitSchedule.EveryDay,
                    ReminderMinutes = source.ReminderMinutes is >= 0 and < 24 * 60 ? source.ReminderMinutes : null
                };
                conn.Insert(habit);
                habitIdMap[source.Id] = habit.Id;
            }

            foreach (var source in data.Completions)
            {
                if (!habitIdMap.TryGetValue(source.HabitId, out var habitId)) continue;
                conn.Insert(new HabitCompletion
                {
                    HabitId = habitId,
                    CreatedDate = source.CreatedDate,
                    DueDate = source.DueDate,
                    CompletedDate = source.CompletedDate,
                    Notes = source.Notes ?? string.Empty
                });
            }
        });
    }
}
