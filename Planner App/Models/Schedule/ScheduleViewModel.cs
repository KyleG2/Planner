// Planner App/Models/Schedule/ScheduleViewModel.cs
// MVC page/client shapes for schedule. These projections carry display/request state across their
// layer boundary rather than representing database tables.

namespace Planner_App.Models.Schedule;

// HTTP contracts belong to the MVC layer; it has no dependency on SQL or the API assembly.
/// <summary>
/// Account calendar settings, Monday-first working-week mask, concurrency version and shared bank-
/// holiday cache metadata.
/// </summary>
public sealed record ScheduleSettings(bool BankHolidaysAreDaysOff, string BankHolidayRegion, byte WorkWeekMask,
    string Version, DateTime? BankHolidaysLastUpdatedUtc, int? BankHolidayThroughYear);
/// <summary>
/// Routine card and recurrence rule, optionally carrying the original scheduled date of a multi-day
/// occurrence.
/// </summary>
public sealed record ScheduledRoutine(int Id, string Name, string TypeCode, DateTime CreatedOnUtc,
    DateTime? ModifiedOnUtc, string? DayKind, byte? WeekdayMask, string? WeekdayMode, int ManualDateCount, DateOnly? OriginDate = null, int? IntervalEvery = null, string? IntervalUnit = null, DateOnly? IntervalStartDate = null);
/// <summary>
/// Effective holiday/workday classification, scheduled and explicitly hidden routines and editability
/// for one displayed date.
/// </summary>
public sealed record ScheduleDay(DateOnly Date, bool IsHoliday, bool IsWorkday, bool ManualHoliday,
    bool? WorkdayOverride, string? BankHolidayName, bool CanEdit,
    IReadOnlyList<ScheduledRoutine> Routines, IReadOnlyList<ScheduledRoutine> ExcludedRoutines, string HistoryStatus = "Live");
/// <summary>
/// Six-week month projection with settings, managed routine definitions, planning boundaries and any
/// cache warning.
/// </summary>
public sealed record ScheduleViewModel(DateOnly Month, DateOnly Today, DateOnly MaxDate, ScheduleSettings Settings,
    IReadOnlyList<ScheduleDay> Days, IReadOnlyList<ScheduledRoutine> ManagedRoutines, string? BankHolidayWarning);
/// <summary>
/// Date-specific choice: true includes or selects, false excludes, and null restores the underlying
/// rule where supported.
/// </summary>
public sealed record CalendarDateChange(DateOnly Date, bool? Selected);
/// <summary>
/// Inclusive start and end dates expanded into individual holiday selections before persistence.
/// </summary>
public sealed record HolidayRange(DateOnly Start, DateOnly End);
/// <summary>
/// Versioned calendar edit for settings, day selections, recurrence rules or explicit routine dates.
/// </summary>
public sealed class ScheduleEditRequest
{
    public string Action { get; set; } = "";
    public string ExpectedVersion { get; set; } = "";
    public List<CalendarDateChange>? Dates { get; set; } = [];
    public List<HolidayRange>? Ranges { get; set; } = [];
    public string? Kind { get; set; }
    public int? RoutineId { get; set; }
    public int? IntervalEvery { get; set; }
    public string? IntervalUnit { get; set; }
    public DateOnly? IntervalStartDate { get; set; }
    public byte? WeekdayMask { get; set; }
    public string? WeekdayMode { get; set; }
    public bool? BankHolidaysAreDaysOff { get; set; }
    public string? BankHolidayRegion { get; set; }
}
