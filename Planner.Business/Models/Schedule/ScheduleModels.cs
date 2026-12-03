// Planner.Business/Models/Schedule/ScheduleModels.cs
// Business-layer shapes for schedule. These projections carry display/request state across their
// layer boundary rather than representing database tables.

using Planner.DataAccess.Contracts.Schedule;

namespace Planner.Business.Models.Schedule;

/// <summary>
/// Effective holiday/workday classification, scheduled and explicitly hidden routines and editability
/// for one displayed date.
/// </summary>
public sealed record ScheduleDay(DateOnly Date, bool IsHoliday, bool IsWorkday, bool ManualHoliday,
    bool? WorkdayOverride, string? BankHolidayName, bool CanEdit,
    IReadOnlyList<ScheduledRoutineData> Routines, IReadOnlyList<ScheduledRoutineData> ExcludedRoutines, string HistoryStatus = "Live");
/// <summary>
/// Six-week month projection with settings, managed routine definitions, planning boundaries and any
/// cache warning.
/// </summary>
public sealed record ScheduleView(DateOnly Month, DateOnly Today, DateOnly MaxDate, PlannerSettingsData Settings,
    IReadOnlyList<ScheduleDay> Days, IReadOnlyList<ScheduledRoutineData> ManagedRoutines, string? BankHolidayWarning);

/// <summary>
/// Versioned calendar edit for settings, day selections, recurrence rules or explicit routine dates.
/// </summary>
public sealed class ScheduleEdit
{
    public string Action { get; set; } = "";
    public byte[] ExpectedVersion { get; set; } = [];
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
/// <summary>
/// Inclusive start and end dates expanded into individual holiday selections before persistence.
/// </summary>
public sealed record HolidayRange(DateOnly Start, DateOnly End);
