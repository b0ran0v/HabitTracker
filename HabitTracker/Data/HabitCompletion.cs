using SQLite;

namespace HabitTracker.Data;

[Table("HabitCompletions")]
public class HabitCompletion
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    [Indexed]
    public int HabitId { get; set; }
    public DateTime CreatedDate { get; set; }

    // Every tracker, widget, and reminder load is a DueDate range query
    [Indexed]
    public DateTime DueDate { get; set; }
    public DateTime? CompletedDate { get; set; }
    public string Notes { get; set; } = string.Empty;
}
