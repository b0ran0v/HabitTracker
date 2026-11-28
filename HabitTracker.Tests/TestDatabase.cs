using HabitTracker.Data;

namespace HabitTracker.Tests;

// A real SQLite database in a temp file, deleted after each test
public sealed class TestDatabase : IAsyncDisposable
{
    public string Path { get; } =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"habittracker-test-{Guid.NewGuid():N}.db");

    private Database? _db;
    public Database Db => _db ??= new Database(Path);

    public async ValueTask DisposeAsync()
    {
        if (_db != null) await _db.CloseAsync();
        try { File.Delete(Path); } catch (IOException) { }
    }

    public async Task<Habit> AddHabitAsync(string name, int scheduleDays = 0, int categoryId = 0)
    {
        var habit = new Habit { Name = name, ScheduleDays = scheduleDays, CategoryId = categoryId };
        await Db.SaveHabitAsync(habit);
        return habit;
    }
}
