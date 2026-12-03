// Planner.Business/Services/ScheduleRules.cs
// Evaluates Monday-first weekday masks and day categories with holidays taking precedence over
// workdays. Called by the API and backed by Planner.DataAccess contracts and repositories.

using Planner.DataAccess.Contracts.Schedule;

namespace Planner.Business.Services;

/// <summary>
/// Evaluates Monday-first weekday masks and day categories with holidays taking precedence over
/// workdays.
/// </summary>
public static class ScheduleRules
{
    // SQL masks, API masks and the Monday-first calendar use the same bit order.
    /// <summary>
    /// Maps a date to the Monday-first bit convention shared by SQL masks, API payloads and calendar
    /// controls.
    /// </summary>
    public static byte DayBit(DateOnly date) => (byte)(1 << (((int)date.DayOfWeek + 6) % 7));
    /// <summary>
    /// Returns the final date of the month twenty-four months after the current planning month.
    /// </summary>
    public static DateOnly MaxDate(DateOnly today)
    {
        var month = new DateOnly(today.Year, today.Month, 1).AddMonths(24);
        return month.AddMonths(1).AddDays(-1);
    }
    /// <summary>
    /// Combines manual/bank holidays and work overrides, with every effective holiday suppressing
    /// workday status.
    /// </summary>
    public static (bool Holiday, bool Workday) Classify(DateOnly date, PlannerSettingsData settings,
        CalendarDayData? day, bool bankHoliday)
    {
        // Holidays always win: even a true explicit workday override cannot make an effective
        // holiday a workday.
        var holiday = day?.ManualHoliday == true || (settings.BankHolidaysAreDaysOff && bankHoliday);
        var workday = !holiday && (day?.WorkdayOverride ?? ((settings.WorkWeekMask & DayBit(date)) != 0));
        return (holiday, workday);
    }
    /// <summary>
    /// Tests a routine's category and weekday mask using Only on (intersection) or In addition to
    /// (union) semantics.
    /// </summary>
    public static bool Matches(ScheduledRoutineData routine, DateOnly date, bool holiday, bool workday)
    {
        if (date < routine.RuleFrom) return false;
        if (routine.IntervalEvery is int every && routine.IntervalStartDate is DateOnly start)
            return IntervalMatches(date, start, every, routine.IntervalUnit);
        var category = routine.DayKind == "H" ? holiday : routine.DayKind == "W" && workday;
        if (routine.WeekdayMask is null) return category;
        var weekday = (routine.WeekdayMask.Value & DayBit(date)) != 0;
        if (routine.DayKind is null) return weekday;
        // O means Only on (both category and weekday); A means In addition to (either condition).
        return routine.WeekdayMode == "O" ? category && weekday : category || weekday;
    }
    /// <summary>
    /// Matches from the original interval anchor, clamping month ends and leap days without drift.
    /// Shared by routines, reusable lists, recurring tasks and repeating appointments.
    /// </summary>
    public static bool IntervalMatches(DateOnly date, DateOnly start, int every, string? unit)
    {
        if (date < start || every is < 1 or > 999) return false;
        var days = date.DayNumber - start.DayNumber;
        var months = (date.Year - start.Year) * 12 + date.Month - start.Month;
        var years = date.Year - start.Year;
        return unit switch
        {
            "D" => days % every == 0,
            "W" => days % (every * 7) == 0,
            "M" => months % every == 0 && date == start.AddMonths(months),
            "Y" => years % every == 0 && date == start.AddYears(years),
            _ => false
        };
    }

}
