using System.Globalization;
using HabitTracker.Core;
using HabitTracker.Data;

namespace HabitTracker.Tests;

public class HabitScheduleTests
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

    [Theory]
    [InlineData(HabitSchedule.EveryDay, "Every day")]
    [InlineData(HabitSchedule.Weekdays, "Weekdays")]
    [InlineData(HabitSchedule.None, "Off")]
    public void Describe_NamedPatterns(int mask, string expected) =>
        Assert.Equal(expected, HabitSchedule.Describe(mask, En, "Every day", "Weekdays", "Off"));

    [Fact]
    public void Describe_CustomDays_AreMondayFirst()
    {
        var mask = HabitSchedule.Bit(DayOfWeek.Sunday) | HabitSchedule.Bit(DayOfWeek.Monday);
        Assert.Equal("Mon, Sun", HabitSchedule.Describe(mask, En, "", "", ""));
    }

    [Fact]
    public void Toggle_FlipsSingleDay()
    {
        var mask = HabitSchedule.Toggle(HabitSchedule.None, DayOfWeek.Wednesday);
        Assert.True(HabitSchedule.IsScheduledOn(mask, DayOfWeek.Wednesday));
        Assert.False(HabitSchedule.IsScheduledOn(mask, DayOfWeek.Thursday));
        Assert.Equal(HabitSchedule.None, HabitSchedule.Toggle(mask, DayOfWeek.Wednesday));
    }

    [Fact]
    public void IsScheduledOn_Date() =>
        Assert.True(HabitSchedule.IsScheduledOn(HabitSchedule.Weekdays, new DateTime(2026, 11, 27))); // Friday
}

public class DateMathTests
{
    [Theory]
    [InlineData("2026-11-23", "2026-11-23")] // Monday
    [InlineData("2026-11-28", "2026-11-23")] // Saturday
    [InlineData("2026-11-29", "2026-11-23")] // Sunday belongs to the week that started Monday
    public void StartOfWeek_IsMonday(string date, string expected) =>
        Assert.Equal(DateTime.Parse(expected), DateMath.StartOfWeek(DateTime.Parse(date).AddHours(15)));

    [Fact]
    public void MonthGrid_StartsOnMondayBeforeFirst_AndCoversWholeMonth()
    {
        // November 2026 starts on a Sunday and ends on a Monday
        Assert.Equal(new DateTime(2026, 10, 26), DateMath.MonthGridStart(2026, 11));
        Assert.Equal(6, DateMath.MonthGridWeeks(2026, 11));
        // February 2027 starts on a Monday and has exactly 4 weeks
        Assert.Equal(4, DateMath.MonthGridWeeks(2027, 2));
    }

    [Theory]
    [InlineData("2026-11-28 06:00", 7 * 60, "2026-11-28 07:00")] // later today
    [InlineData("2026-11-28 07:00", 7 * 60, "2026-11-29 07:00")] // exactly now -> tomorrow
    [InlineData("2026-11-28 21:30", 20 * 60, "2026-11-29 20:00")] // already passed
    public void NextOccurrence_IsStrictlyInTheFuture(string now, int minutes, string expected) =>
        Assert.Equal(DateTime.Parse(expected), DateMath.NextOccurrence(DateTime.Parse(now), minutes));

    [Fact]
    public void FormatMinutes_PadsHoursAndMinutes() => Assert.Equal("07:05", DateMath.FormatMinutes(425));

    [Fact]
    public void SummarizeByDay_IgnoresUnknownHabits()
    {
        var day = new DateTime(2026, 11, 1);
        var completions = new List<HabitCompletion>
        {
            new() { HabitId = 1, DueDate = day, CompletedDate = day },
            new() { HabitId = 2, DueDate = day },
            new() { HabitId = 99, DueDate = day, CompletedDate = day }
        };
        var summary = DateMath.SummarizeByDay(completions, [1, 2]);
        Assert.Equal((2, 1), summary[day]);
    }
}

public class HabitPaletteTests
{
    [Fact]
    public void Colors_AreUniqueValidHex()
    {
        Assert.Equal(HabitPalette.Colors.Count, HabitPalette.Colors.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(HabitPalette.Colors, c => Assert.Matches("^#[0-9A-F]{6}$", c));
        Assert.Contains(HabitPalette.Default, HabitPalette.Colors);
    }

    [Fact]
    public void WithCurrent_KeepsCustomColorSelectable()
    {
        Assert.Same(HabitPalette.Colors, HabitPalette.WithCurrent("#5c6bc0"));
        Assert.Equal("#123456", HabitPalette.WithCurrent("#123456").Last());
    }
}
