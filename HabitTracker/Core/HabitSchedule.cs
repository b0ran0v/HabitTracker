using System.Globalization;

namespace HabitTracker.Core;

// Weekday bitmask helpers for Habit.ScheduleDays. Bit n corresponds to
// (DayOfWeek)n, so Sunday is bit 0 and Saturday is bit 6.
public static class HabitSchedule
{
    public const int None = 0;
    public const int EveryDay = 0b111_1111;
    public const int Weekdays = 0b011_1110; // Monday..Friday

    // Display order for pickers and descriptions (the app's weeks start on Monday)
    public static readonly IReadOnlyList<DayOfWeek> MondayFirst =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
    ];

    public static int Bit(DayOfWeek day) => 1 << (int)day;

    public static bool IsScheduledOn(int mask, DayOfWeek day) => (mask & Bit(day)) != 0;

    public static bool IsScheduledOn(int mask, DateTime date) => IsScheduledOn(mask, date.DayOfWeek);

    public static int Toggle(int mask, DayOfWeek day) => (mask ^ Bit(day)) & EveryDay;

    // "Every day", "Weekdays", "Not scheduled", or abbreviated day names in Monday-first order
    public static string Describe(int mask, CultureInfo culture, string everyDay, string weekdays, string none)
    {
        mask &= EveryDay;
        if (mask == None) return none;
        if (mask == EveryDay) return everyDay;
        if (mask == Weekdays) return weekdays;
        var names = MondayFirst
            .Where(d => IsScheduledOn(mask, d))
            .Select(d => culture.DateTimeFormat.AbbreviatedDayNames[(int)d].TrimEnd('.'));
        return string.Join(", ", names);
    }
}
