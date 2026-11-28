using HabitTracker.Data;

namespace HabitTracker.Tests;

public class BackupSerializerTests
{
    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"Habits\": null}")]
    [InlineData("{\"Habits\": [{\"Id\": 1, \"Name\": \"  \"}]}")]
    [InlineData("{\"Habits\": [{\"Id\": 1, \"Name\": \"A\"}, {\"Id\": 1, \"Name\": \"B\"}]}")]
    public void Parse_RejectsInvalidFiles(string json)
    {
        var ex = Assert.Throws<BackupFormatException>(() => BackupSerializer.Parse(json));
        Assert.Equal(BackupError.Invalid, ex.Error);
    }

    [Fact]
    public void Parse_RejectsNewerVersion()
    {
        var json = $"{{\"Version\": {BackupSerializer.CurrentVersion + 1}, \"Habits\": []}}";
        var ex = Assert.Throws<BackupFormatException>(() => BackupSerializer.Parse(json));
        Assert.Equal(BackupError.NewerVersion, ex.Error);
    }

    [Fact]
    public void Parse_AcceptsUnversionedLegacyFile()
    {
        var data = BackupSerializer.Parse("{\"Habits\": [{\"Id\": 3, \"Name\": \"Run\", \"Category\": \"Health\"}]}");
        Assert.Equal(0, data.Version);
        Assert.Empty(data.Completions);
        Assert.Equal("Health", data.Habits.Single().Category);
    }

    [Fact]
    public void Serialize_StampsCurrentVersion_AndRoundTrips()
    {
        var json = BackupSerializer.Serialize(new ExportData
        {
            Habits = [new Habit { Id = 1, Name = "Run", ScheduleDays = 5, ReminderMinutes = 420 }]
        });
        var data = BackupSerializer.Parse(json);
        Assert.Equal(BackupSerializer.CurrentVersion, data.Version);
        Assert.Equal(5, data.Habits[0].ScheduleDays);
        Assert.Equal(420, data.Habits[0].ReminderMinutes);
    }

    [Fact]
    public void SuggestedFileName_IsDated() =>
        Assert.Equal("HabitTracker-2026-06-13.json", BackupSerializer.SuggestedFileName(new DateTime(2026, 6, 13, 9, 0, 0)));
}

public class ImportTests
{
    [Fact]
    public async Task Import_RemapsIds_AndKeepsReferences()
    {
        await using var t = new TestDatabase();
        await t.AddHabitAsync("Existing habit that will be replaced");

        var day = new DateTime(2026, 6, 1);
        await t.Db.ImportAsync(new ExportData
        {
            Categories = [new Category { Id = 50, Name = "Health" }],
            Habits =
            [
                new Habit { Id = 10, Name = "Run", CategoryId = 50, ScheduleDays = 3 },
                new Habit { Id = 11, Name = "Read", IsArchived = true }
            ],
            Completions =
            [
                new HabitCompletion { Id = 100, HabitId = 10, DueDate = day, CompletedDate = day, Notes = "5 km" },
                new HabitCompletion { Id = 101, HabitId = 11, DueDate = day },
                new HabitCompletion { Id = 102, HabitId = 999, DueDate = day } // orphan: skipped
            ]
        });

        var habits = await t.Db.GetAllHabitsAsync();
        Assert.Equal(["Run", "Read"], habits.Select(h => h.Name));
        var run = habits[0];
        Assert.Equal("Health", run.Category);
        Assert.Equal(3, run.ScheduleDays);
        Assert.True(habits[1].IsArchived);

        var completions = await t.Db.GetHabitCompletionsAsync();
        Assert.Equal(2, completions.Count);
        Assert.Equal("5 km", completions.Single(c => c.HabitId == run.Id).Notes);
        Assert.All(completions, c => Assert.Contains(habits, h => h.Id == c.HabitId));
    }

    [Fact]
    public async Task Import_LegacyCategoryNames_AreMergedCaseInsensitively()
    {
        await using var t = new TestDatabase();
        await t.Db.ImportAsync(new ExportData
        {
            Habits =
            [
                new Habit { Id = 1, Name = "Run", Category = "Health" },
                new Habit { Id = 2, Name = "Swim", Category = "health " }
            ]
        });

        Assert.Single(await t.Db.GetCategoriesAsync());
        var habits = await t.Db.GetHabitsAsync();
        Assert.Equal(habits[0].CategoryId, habits[1].CategoryId);
    }

    [Fact]
    public async Task Import_FailureMidway_RollsBackAndKeepsExistingData()
    {
        await using var t = new TestDatabase();
        var existing = await t.AddHabitAsync("Keep me");
        await t.Db.SaveHabitCompletionAsync(new HabitCompletion { HabitId = existing.Id, DueDate = DateTime.Today });

        // A null category name throws inside the transaction, after the tables were cleared
        var broken = new ExportData
        {
            Categories = [new Category { Id = 1, Name = null! }],
            Habits = [new Habit { Id = 1, Name = "New" }]
        };
        await Assert.ThrowsAnyAsync<Exception>(() => t.Db.ImportAsync(broken));

        Assert.Equal("Keep me", (await t.Db.GetHabitsAsync()).Single().Name);
        Assert.Single(await t.Db.GetHabitCompletionsAsync());
    }

    [Fact]
    public async Task ExportThenImport_RoundTrips()
    {
        await using var source = new TestDatabase();
        var category = await source.Db.GetOrCreateCategoryAsync("Work");
        var habit = await source.AddHabitAsync("Plan day", scheduleDays: 62, categoryId: category.Id);
        await source.Db.SaveHabitCompletionAsync(new HabitCompletion { HabitId = habit.Id, DueDate = new DateTime(2026, 1, 5) });

        var json = BackupSerializer.Serialize(await source.Db.ExportAsync(new AppSettings { Language = "kk" }));

        await using var target = new TestDatabase();
        var parsed = BackupSerializer.Parse(json);
        await target.Db.ImportAsync(parsed);

        var imported = (await target.Db.GetHabitsAsync()).Single();
        Assert.Equal("Plan day", imported.Name);
        Assert.Equal("Work", imported.Category);
        Assert.Equal(62, imported.ScheduleDays);
        Assert.Equal(new DateTime(2026, 1, 5), (await target.Db.GetHabitCompletionsAsync()).Single().DueDate);
        Assert.Equal("kk", parsed.Settings?.Language);
    }
}
