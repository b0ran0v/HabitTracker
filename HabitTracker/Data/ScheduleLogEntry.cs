using SQLite;

namespace HabitTracker.Data;

// Records that a scheduled habit was auto-added to a day, so a habit the user
// removes from that day is not silently added back on the next load
[Table("ScheduleLog")]
public class ScheduleLogEntry
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    [Indexed]
    public int HabitId { get; set; }

    [Indexed]
    public DateTime Date { get; set; }
}
