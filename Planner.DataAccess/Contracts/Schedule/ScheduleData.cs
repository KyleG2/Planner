// Planner.DataAccess/Contracts/Schedule/ScheduleData.cs
// Data-access contracts for schedule. Public Planning procedures and repositories exchange these
// shapes; they are snapshots/commands, not EF Core entities.

namespace Planner.DataAccess.Contracts.Schedule;

/// <summary>
/// Account calendar settings, Monday-first working-week mask, concurrency version and shared bank-
/// holiday cache metadata.
/// </summary>
public sealed record PlannerSettingsData(bool BankHolidaysAreDaysOff, string BankHolidayRegion,
    byte WorkWeekMask, byte[] Version, DateTime? BankHolidaysLastUpdatedUtc, int? BankHolidayThroughYear);
/// <summary>
/// Sparse manual holiday or nullable workday override for one date; null work status falls back to
/// the weekly pattern.
/// </summary>
public sealed record CalendarDayData(DateOnly Date, bool ManualHoliday, bool? WorkdayOverride);
/// <summary>
/// Published bank-holiday date and display name for the selected regional calendar.
/// </summary>
public sealed record BankHolidayData(DateOnly Date, string Name);
/// <summary>
/// Validated regional bank-holiday feed row used to replace the shared cache.
/// </summary>
public sealed record BankHolidayImportData(string Region, DateOnly Date, string Name);
/// <summary>
/// Routine card and recurrence rule, optionally carrying the original scheduled date of a multi-day
/// occurrence.
/// </summary>
public sealed record ScheduledRoutineData(int Id, string Name, string TypeCode, DateTime CreatedOnUtc,
    DateTime? ModifiedOnUtc, string? DayKind, byte? WeekdayMask, string? WeekdayMode, int ManualDateCount, DateOnly? OriginDate = null, int? IntervalEvery = null, string? IntervalUnit = null, DateOnly? IntervalStartDate = null, string? ScheduleOptions = null, DateOnly? RuleFrom = null, string? OccurrenceTime = null);
/// <summary>
/// Explicit routine inclusion or exclusion for one date, overriding the recurring rule.
/// </summary>
public sealed record RoutineDateData(int RoutineId, DateOnly Date, bool IsIncluded, bool OverrideTime = false,string? Time = null);
/// <summary>
/// Raw calendar settings, day overrides, bank holidays, routine rules and explicit routine dates
/// returned by SQL.
/// </summary>
public sealed record ScheduleData(PlannerSettingsData Settings, IReadOnlyList<CalendarDayData> DayOverrides,
    IReadOnlyList<BankHolidayData> BankHolidays, IReadOnlyList<ScheduledRoutineData> Routines,
    IReadOnlyList<RoutineDateData> RoutineDates);
/// <summary>
/// Date-specific choice: true includes or selects, false excludes, and null restores the underlying
/// rule where supported.
/// </summary>
public sealed record CalendarDateChange(DateOnly Date, bool? Selected);
/// <summary>
/// SQL-ready calendar command with binary settings version and already-expanded date selections.
/// </summary>
public sealed record ScheduleEditData(string Action, byte[] ExpectedVersion, IReadOnlyList<CalendarDateChange> Dates,
    string? Kind, int? RoutineId, byte? WeekdayMask, string? WeekdayMode,
    bool? BankHolidaysAreDaysOff, string? BankHolidayRegion, int? IntervalEvery = null, string? IntervalUnit = null, DateOnly? IntervalStartDate = null);
