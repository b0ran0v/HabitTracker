using HabitTracker.Data;

namespace HabitTracker.Core;

public static class DateMath
{
    // Weeks start on Monday throughout the app (week strip, copy-for-week, month grid)
    public static DateTime StartOfWeek(DateTime date)
    {
        var daysSinceMonday = ((int)date.DayOfWeek + 6) % 7;
        return date.Date.AddDays(-daysSinceMonday);
    }

    // First cell of a Monday-start month grid (may fall in the previous month)
    public static DateTime MonthGridStart(int year, int month) => StartOfWeek(new DateTime(year, month, 1));

    // Number of week rows needed to show every day of the month
    public static int MonthGridWeeks(int year, int month)
    {
        var start = MonthGridStart(year, month);
        var lastDay = new DateTime(year, month, DateTime.DaysInMonth(year, month));
        return (lastDay - start).Days / 7 + 1;
    }

    // The next moment strictly after `now` at the given minute of the day
    public static DateTime NextOccurrence(DateTime now, int minutesOfDay)
    {
        var next = now.Date.AddMinutes(minutesOfDay);
        return next <= now ? next.AddDays(1) : next;
    }

    public static string FormatMinutes(int minutesOfDay) => $"{minutesOfDay / 60:D2}:{minutesOfDay % 60:D2}";

    // Tracked/completed counts per day, ignoring completions whose habit no longer exists
    public static Dictionary<DateTime, (int Tracked, int Completed)> SummarizeByDay(
        IEnumerable<HabitCompletion> completions, ICollection<int> knownHabitIds)
    {
        return completions
            .Where(c => knownHabitIds.Contains(c.HabitId))
            .GroupBy(c => c.DueDate.Date)
            .ToDictionary(g => g.Key, g => (g.Count(), g.Count(c => c.CompletedDate.HasValue)));
    }
}
