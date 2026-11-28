using HabitTracker.Data;

namespace HabitTracker.Tests;

public class StatisticsCalculatorTests
{
    private static readonly DateTime Today = new(2026, 6, 10);
    private static readonly Habit Run = new() { Id = 1, Name = "Run", ColorHex = "#111111" };
    private static readonly Habit Read = new() { Id = 2, Name = "Read", ColorHex = "#222222" };

    private static HabitCompletion Done(int habitId, int daysAgo) => new()
        { HabitId = habitId, DueDate = Today.AddDays(-daysAgo), CompletedDate = Today.AddDays(-daysAgo) };

    private static HabitCompletion Open(int habitId, int daysAgo) => new()
        { HabitId = habitId, DueDate = Today.AddDays(-daysAgo) };

    [Fact]
    public void Streak_IncompleteToday_DoesNotBreakStreak()
    {
        var calc = new StatisticsCalculator([Run], [Open(1, 0), Done(1, 1), Done(1, 2), Done(1, 3)], Today);
        Assert.Equal(3, calc.HabitStreaks.Single().CurrentStreak);
    }

    [Fact]
    public void Streak_CompletedToday_ExtendsStreak()
    {
        var calc = new StatisticsCalculator([Run], [Done(1, 0), Done(1, 1)], Today);
        Assert.Equal(2, calc.HabitStreaks.Single().CurrentStreak);
    }

    [Fact]
    public void Streak_GapEndsStreak()
    {
        var calc = new StatisticsCalculator([Run], [Done(1, 1), Done(1, 3), Done(1, 4)], Today);
        Assert.Equal(1, calc.HabitStreaks.Single().CurrentStreak);
    }

    [Fact]
    public void Streaks_SortedDescending()
    {
        var calc = new StatisticsCalculator([Run, Read], [Done(1, 1), Done(2, 1), Done(2, 2)], Today);
        Assert.Equal(["Read", "Run"], calc.HabitStreaks.Select(s => s.Habit.Name));
    }

    [Fact]
    public void TodaySummary_CountsTrackedAndCompleted()
    {
        var calc = new StatisticsCalculator([Run, Read], [Done(1, 0), Open(2, 0), Done(1, 1)], Today);
        Assert.Equal(2, calc.TotalHabits);
        Assert.Equal(2, calc.TrackedToday);
        Assert.Equal(1, calc.CompletedToday);
    }

    [Fact]
    public void Rates_UseTrackedDaysAsDenominator_AndIgnoreOldData()
    {
        var completions = new List<HabitCompletion> { Done(1, 0), Open(1, 1), Done(1, 2), Open(1, 3), Done(1, 40) };
        var rate = new StatisticsCalculator([Run], completions, Today).HabitRates.Single();
        Assert.Equal(4, rate.TrackedDays);
        Assert.Equal(0.5, rate.Rate, 3);
    }

    [Fact]
    public void Rates_OmitHabitsNeverTracked()
    {
        var calc = new StatisticsCalculator([Run, Read], [Done(1, 0)], Today);
        Assert.Equal("Run", calc.HabitRates.Single().Habit.Name);
    }

    [Fact]
    public void WorstHabit_RequiresFiveTrackedDays()
    {
        // Read has a lower rate but only 2 tracked days, so it is not "needs attention"
        var completions = new List<HabitCompletion>
        {
            Done(1, 0), Done(1, 1), Done(1, 2), Done(1, 3), Open(1, 4),
            Open(2, 0), Open(2, 1)
        };
        var calc = new StatisticsCalculator([Run, Read], completions, Today);
        Assert.Equal("Run", calc.WorstHabit?.Habit.Name);
        Assert.Equal("Run", calc.BestHabit?.Habit.Name);
    }

    [Fact]
    public void DayColumns_CoverLastSevenDays_WithCompletedColors()
    {
        var calc = new StatisticsCalculator([Run, Read], [Done(1, 0), Done(2, 0), Open(1, 1), Done(2, 6)], Today);
        var columns = calc.DayColumns;
        Assert.Equal(7, columns.Count);
        Assert.Equal(Today.AddDays(-6), columns[0].Date);
        Assert.Equal(["#222222"], columns[0].CompletedColors);
        Assert.Equal(2, columns[6].CompletedColors.Count);
        Assert.Empty(columns[5].CompletedColors);
    }
}
