using HabitTracker.Core;
using HabitTracker.Data;
using SQLite;

namespace HabitTracker.Tests;

public class LegacyMigrationTests
{
    [Fact]
    public async Task LegacyFreeTextCategories_BecomeCategoryRows()
    {
        await using var t = new TestDatabase();

        // Recreate the pre-Categories schema: a free-text Category column on Habits
        using (var legacy = new SQLiteConnection(t.Path))
        {
            legacy.Execute("CREATE TABLE Habits (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT, ColorHex TEXT, " +
                           "SortOrder INTEGER, IsArchived INTEGER, Category TEXT)");
            legacy.Execute("INSERT INTO Habits (Name, ColorHex, SortOrder, IsArchived, Category) VALUES ('Run', '#5C6BC0', 0, 0, 'Health')");
            legacy.Execute("INSERT INTO Habits (Name, ColorHex, SortOrder, IsArchived, Category) VALUES ('Swim', '#5C6BC0', 1, 0, ' health')");
            legacy.Execute("INSERT INTO Habits (Name, ColorHex, SortOrder, IsArchived, Category) VALUES ('Code', '#5C6BC0', 2, 0, '')");
        }

        var habits = await t.Db.GetHabitsAsync();
        var categories = await t.Db.GetCategoriesAsync();

        Assert.Equal("Health", Assert.Single(categories).Name);
        Assert.Equal("Health", habits.Single(h => h.Name == "Run").Category);
        Assert.Equal("Health", habits.Single(h => h.Name == "Swim").Category);
        Assert.Equal(0, habits.Single(h => h.Name == "Code").CategoryId);
        // New columns added by migration read as defaults on old rows
        Assert.All(habits, h => Assert.Equal(0, h.ScheduleDays));
        Assert.All(habits, h => Assert.Null(h.ReminderMinutes));
    }
}

public class CategoryTests
{
    [Fact]
    public async Task DeleteCategory_ByDefault_KeepsHabitsUncategorized()
    {
        await using var t = new TestDatabase();
        var category = await t.Db.GetOrCreateCategoryAsync("Health");
        var habit = await t.AddHabitAsync("Run", categoryId: category.Id);
        await t.Db.SaveHabitCompletionAsync(new HabitCompletion { HabitId = habit.Id, DueDate = DateTime.Today });

        await t.Db.DeleteCategoryAsync(category);

        Assert.Empty(await t.Db.GetCategoriesAsync());
        Assert.Equal(0, (await t.Db.GetHabitsAsync()).Single().CategoryId);
        Assert.Single(await t.Db.GetHabitCompletionsAsync());
    }

    [Fact]
    public async Task DeleteCategory_WithHabits_RemovesHabitsAndHistory()
    {
        await using var t = new TestDatabase();
        var category = await t.Db.GetOrCreateCategoryAsync("Health");
        var inCategory = await t.AddHabitAsync("Run", categoryId: category.Id);
        var other = await t.AddHabitAsync("Read");
        await t.Db.SaveHabitCompletionAsync(new HabitCompletion { HabitId = inCategory.Id, DueDate = DateTime.Today });
        await t.Db.SaveHabitCompletionAsync(new HabitCompletion { HabitId = other.Id, DueDate = DateTime.Today });

        await t.Db.DeleteCategoryAsync(category, deleteHabits: true);

        Assert.Equal("Read", (await t.Db.GetAllHabitsAsync()).Single().Name);
        Assert.Equal(other.Id, (await t.Db.GetHabitCompletionsAsync()).Single().HabitId);
    }

    [Fact]
    public async Task RenameCategory_ToExistingName_MergesCategories()
    {
        await using var t = new TestDatabase();
        var health = await t.Db.GetOrCreateCategoryAsync("Health");
        var fitness = await t.Db.GetOrCreateCategoryAsync("Fitness");
        await t.AddHabitAsync("Run", categoryId: fitness.Id);

        var result = await t.Db.RenameCategoryAsync(fitness, " health ");

        Assert.Equal(health.Id, result.Id);
        Assert.Single(await t.Db.GetCategoriesAsync());
        Assert.Equal("Health", (await t.Db.GetHabitsAsync()).Single().Category);
    }

    [Fact]
    public async Task RenameCategory_UpdatesName()
    {
        await using var t = new TestDatabase();
        var category = await t.Db.GetOrCreateCategoryAsync("Helth");
        await t.Db.RenameCategoryAsync(category, "Health");
        Assert.Equal("Health", (await t.Db.GetCategoriesAsync()).Single().Name);
    }

    [Fact]
    public async Task CategoryHabitCounts_CountArchivedToo()
    {
        await using var t = new TestDatabase();
        var category = await t.Db.GetOrCreateCategoryAsync("Health");
        await t.AddHabitAsync("Run", categoryId: category.Id);
        var archived = await t.AddHabitAsync("Swim", categoryId: category.Id);
        await t.Db.ArchiveHabitAsync(archived);

        Assert.Equal(2, (await t.Db.GetCategoryHabitCountsAsync())[category.Id]);
    }
}

public class ScheduleTests
{
    private static readonly DateTime Today = new(2026, 11, 27); // Friday

    [Fact]
    public async Task Ensure_AddsScheduledHabitsOnly_AndIsIdempotent()
    {
        await using var t = new TestDatabase();
        var daily = await t.AddHabitAsync("Daily", HabitSchedule.EveryDay);
        await t.AddHabitAsync("Weekends", HabitSchedule.Bit(DayOfWeek.Saturday) | HabitSchedule.Bit(DayOfWeek.Sunday));
        await t.AddHabitAsync("Manual");

        Assert.Equal(1, await t.Db.EnsureScheduledCompletionsAsync(Today, Today));
        Assert.Equal(0, await t.Db.EnsureScheduledCompletionsAsync(Today, Today));
        Assert.Equal(daily.Id, (await t.Db.GetHabitCompletionsForDateAsync(Today)).Single().HabitId);
    }

    [Fact]
    public async Task Ensure_DoesNotReAddHabitRemovedFromDay()
    {
        await using var t = new TestDatabase();
        await t.AddHabitAsync("Daily", HabitSchedule.EveryDay);
        await t.Db.EnsureScheduledCompletionsAsync(Today, Today);

        var row = (await t.Db.GetHabitCompletionsForDateAsync(Today)).Single();
        await t.Db.DeleteHabitCompletionAsync(row);

        Assert.Equal(0, await t.Db.EnsureScheduledCompletionsAsync(Today, Today));
        Assert.Empty(await t.Db.GetHabitCompletionsForDateAsync(Today));
    }

    [Fact]
    public async Task Ensure_SkipsPastDays_ArchivedHabits_AndAlreadyTrackedHabits()
    {
        await using var t = new TestDatabase();
        var daily = await t.AddHabitAsync("Daily", HabitSchedule.EveryDay);
        var archived = await t.AddHabitAsync("Archived", HabitSchedule.EveryDay);
        await t.Db.ArchiveHabitAsync(archived);

        Assert.Equal(0, await t.Db.EnsureScheduledCompletionsAsync(Today.AddDays(-1), Today));

        await t.Db.SaveHabitCompletionAsync(new HabitCompletion { HabitId = daily.Id, DueDate = Today.AddDays(1) });
        Assert.Equal(0, await t.Db.EnsureScheduledCompletionsAsync(Today.AddDays(1), Today));
        Assert.Single(await t.Db.GetHabitCompletionsForDateAsync(Today.AddDays(1)));
    }

    [Fact]
    public async Task DeleteHabitPermanently_RemovesHistoryAndScheduleLog()
    {
        await using var t = new TestDatabase();
        var habit = await t.AddHabitAsync("Daily", HabitSchedule.EveryDay);
        await t.Db.EnsureScheduledCompletionsAsync(Today, Today);

        await t.Db.DeleteHabitPermanentlyAsync(habit);

        Assert.Empty(await t.Db.GetAllHabitsAsync());
        Assert.Empty(await t.Db.GetHabitCompletionsAsync());
    }
}

public class HabitOrderingTests
{
    [Fact]
    public async Task NewHabits_AreAppendedToTheEnd()
    {
        await using var t = new TestDatabase();
        await t.AddHabitAsync("First");
        await t.AddHabitAsync("Second");
        await t.AddHabitAsync("Third");
        Assert.Equal(["First", "Second", "Third"], (await t.Db.GetHabitsAsync()).Select(h => h.Name));
    }

    [Fact]
    public async Task SortOrderUpdate_DoesNotClobberOtherColumns()
    {
        await using var t = new TestDatabase();
        var a = await t.AddHabitAsync("A");
        var b = await t.AddHabitAsync("B");

        // Another screen renames A after this list was loaded
        await t.Db.UpdateHabitAsync(new Habit { Id = a.Id, Name = "A renamed", SortOrder = a.SortOrder });
        await t.Db.UpdateHabitSortOrdersAsync([b, a]);

        Assert.Equal(["B", "A renamed"], (await t.Db.GetHabitsAsync()).Select(h => h.Name));
    }

    [Fact]
    public async Task RangeQuery_IsHalfOpen()
    {
        await using var t = new TestDatabase();
        var habit = await t.AddHabitAsync("A");
        foreach (var day in new[] { 1, 2, 3 })
            await t.Db.SaveHabitCompletionAsync(new HabitCompletion { HabitId = habit.Id, DueDate = new DateTime(2026, 5, day) });

        var range = await t.Db.GetHabitCompletionsInRangeAsync(new DateTime(2026, 5, 1), new DateTime(2026, 5, 3));
        Assert.Equal(2, range.Count);
    }
}
