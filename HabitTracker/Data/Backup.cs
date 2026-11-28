using System.Text.Json;

namespace HabitTracker.Data;

public class ExportData
{
    // 0/absent = files written before versioning (v1); see BackupSerializer.CurrentVersion
    public int Version { get; set; }
    public List<Habit> Habits { get; set; } = [];
    public List<HabitCompletion> Completions { get; set; } = [];
    public List<Category> Categories { get; set; } = [];
    public AppSettings? Settings { get; set; }
}

public class AppSettings
{
    public bool ReminderEnabled { get; set; }
    public int ReminderHour { get; set; } = 20;
    public int ReminderMinute { get; set; }
    public string? Language { get; set; }
}

public enum BackupError
{
    Invalid,
    NewerVersion
}

public class BackupFormatException(BackupError error, string message) : Exception(message)
{
    public BackupError Error { get; } = error;
}

public static class BackupSerializer
{
    // v2: adds Version, Habit.ScheduleDays and Habit.ReminderMinutes
    public const int CurrentVersion = 2;

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public static string Serialize(ExportData data)
    {
        data.Version = CurrentVersion;
        return JsonSerializer.Serialize(data, WriteOptions);
    }

    // Parses and validates the whole file up front, so an invalid backup is
    // rejected before any existing data is touched
    public static ExportData Parse(string json)
    {
        ExportData? data;
        try
        {
            // A file without an explicit Habits array is not one of our backups
            using (var doc = JsonDocument.Parse(json))
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                    !doc.RootElement.TryGetProperty(nameof(ExportData.Habits), out var habits) ||
                    habits.ValueKind != JsonValueKind.Array)
                    throw new BackupFormatException(BackupError.Invalid, "The file contains no habits list.");
            }
            data = JsonSerializer.Deserialize<ExportData>(json);
        }
        catch (JsonException ex)
        {
            throw new BackupFormatException(BackupError.Invalid, ex.Message);
        }

        if (data?.Habits == null)
            throw new BackupFormatException(BackupError.Invalid, "The file contains no habits list.");
        if (data.Version > CurrentVersion)
            throw new BackupFormatException(BackupError.NewerVersion,
                $"Backup version {data.Version} is newer than supported version {CurrentVersion}.");
        if (data.Habits.Any(h => h == null || string.IsNullOrWhiteSpace(h.Name)))
            throw new BackupFormatException(BackupError.Invalid, "A habit has no name.");
        if (data.Habits.Select(h => h.Id).Distinct().Count() != data.Habits.Count)
            throw new BackupFormatException(BackupError.Invalid, "Habit ids are not unique.");

        data.Completions = data.Completions?.Where(c => c != null).ToList() ?? [];
        data.Categories = data.Categories?.Where(c => c != null && !string.IsNullOrWhiteSpace(c.Name)).ToList() ?? [];
        foreach (var completion in data.Completions)
            completion.Notes ??= string.Empty;
        return data;
    }

    public static string SuggestedFileName(DateTime now) => $"HabitTracker-{now:yyyy-MM-dd}.json";
}
