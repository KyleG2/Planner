// Planner.DataAccess/Contracts/Entries/PlannerEntryData.cs
// Data-access contracts for entries. Public Planning procedures and repositories exchange these
// shapes; they are snapshots/commands, not EF Core entities.

using Planner.DataAccess.Contracts.Schedule;

namespace Planner.DataAccess.Contracts.Entries;

/// <summary>
/// Stored entry definition plus sparse occurrence progress, date exceptions and the latest completed
/// reusable-list snapshot.
/// </summary>
public sealed class PlannerEntryData
{
    public int Id { get; set; }
    public string Version { get; set; } = "";
    /// <summary>S=single task, O=one-off list, R=reusable list, P=permanent list, T=recurring task, A=appointment.</summary>
    public string Type { get; set; } = "S";
    public string Title { get; set; } = "";
    public DateOnly? RuleFrom { get; set; }
    public DateOnly CreatedDate { get; set; }
    public DateTime CreatedOnUtc { get; set; }
    public DateTime ModifiedOnUtc { get; set; }
    public DateOnly? Date { get; set; }
    public string? Time { get; set; }
    public string? EndTime { get; set; }
    public bool IsRecurring { get; set; }
    public bool IsScheduled { get; set; }
    public string? DayKind { get; set; }
    /// <summary>Monday-first weekday bits: Monday=1 through Sunday=64; null leaves matching to the day category.</summary>
    public byte? WeekdayMask { get; set; }
    /// <summary>O means category AND weekday (Only on); A means category OR weekday (In addition to).</summary>
    public string? WeekdayMode { get; set; }
    public bool SameTimeEveryDay { get; set; } = true;
    public bool IsAllDay { get; set; }
    public int? IntervalEvery { get; set; }
    public string? IntervalUnit { get; set; }
    public DateOnly? IntervalStartDate { get; set; }
    public string? Location { get; set; }
    public string? Attendees { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    /// <summary>Recurring completion cutoff; this date and preceding occurrences no longer accept progress edits.</summary>
    public DateOnly? CompletedThroughDate { get; set; }
    /// <summary>JSON copy of the latest completed reusable occurrence, preserving its content despite later template edits.</summary>
    public string? CompletedSnapshot { get; set; }
    // Present only in a completed occurrence snapshot; future template edits
    // must not change the times of the occurrence that was already finished.
    public string? ScheduleOptions { get; set; }
    public Dictionary<string, int>? PlanTimes { get; set; }
    public List<EntryItemData> Items { get; set; } = [];
    public List<EntryTimeData> Times { get; set; } = [];
    public List<EntryDateData> Dates { get; set; } = [];
    public List<EntryOutcomeData> Outcomes { get; set; } = [];
    public List<EntryProgressData> Progress { get; set; } = [];
}
/// <summary>
/// Stable checklist item identity, display position and completion state or timestamp.
/// </summary>
public sealed record EntryItemData(Guid Id, string Text, int Position, bool IsChecked, DateTime? CompletedAtUtc = null);
/// <summary>
/// Per-weekday start and optional end time; weekday zero is Monday and six is Sunday.
/// </summary>
public sealed record EntryTimeData(int Weekday, string Start, string? End);
/// <summary>
/// Explicit date inclusion or exclusion that takes precedence over the entry's repeating rule.
/// </summary>
public sealed record EntryDateData(DateOnly Date, bool IsIncluded, bool OverrideTime = false, string? Time = null, string? EndTime = null);
/// <summary>
/// Dated fulfillment signal used for attendance, completion and automatic habit conditions.
/// </summary>
public sealed record EntryOutcomeData(DateOnly Date, bool IsFulfilled);
/// <summary>
/// Checked item for one reusable-list occurrence; ordinary future occurrences do not require stored
/// rows.
/// </summary>
public sealed record EntryProgressData(DateOnly Date, Guid ItemId, DateTime? CompletedAtUtc = null);
/// <summary>
/// Entry definitions and the calendar settings, overrides and bank holidays required to evaluate
/// their occurrences.
/// </summary>
public sealed record PlannerEntrySnapshot(PlannerSettingsData Settings, IReadOnlyList<CalendarDayData> DayOverrides,
    IReadOnlyList<BankHolidayData> BankHolidays, IReadOnlyList<PlannerEntryData> Entries);

// Save only the definition. Completion always goes through a separate command.
/// <summary>
/// Editable fields shared by single tasks, lists, recurring tasks and appointments; the type
/// determines which fields are valid.
/// </summary>
public sealed class EntryDefinition
{
    public System.Text.Json.JsonElement? Assignment { get; set; }
    public DateOnly? EffectiveFrom { get; set; }
    public string Type { get; set; } = "S";
    public string Title { get; set; } = "";
    public DateOnly? Date { get; set; }
    public string? Time { get; set; }
    public string? EndTime { get; set; }
    public bool IsRecurring { get; set; }
    public bool IsScheduled { get; set; }
    public string? DayKind { get; set; }
    public byte? WeekdayMask { get; set; }
    public string? WeekdayMode { get; set; }
    public bool SameTimeEveryDay { get; set; } = true;
    public bool IsAllDay { get; set; }
    public int? IntervalEvery { get; set; }
    public string? IntervalUnit { get; set; }
    public DateOnly? IntervalStartDate { get; set; }
    public string? Location { get; set; }
    public string? Attendees { get; set; }
    public List<EntryItemInput> Items { get; set; } = [];
    public List<EntryTimeData> Times { get; set; } = [];
}
/// <summary>
/// Checklist text and stable client-generated ID retained when an entry definition is saved or
/// reordered.
/// </summary>
public sealed record EntryItemInput(Guid Id, string Text);
/// <summary>
/// SQL-ready entry action with binary entry and calendar versions and optional occurrence or
/// checklist selection.
/// </summary>
public sealed record EntryActionData(string Action, byte[] ExpectedVersion, byte[] CalendarVersion, DateOnly? Date, Guid? ItemId, bool? Selected);
