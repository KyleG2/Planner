// Planner.Business/Models/Plans/PlanModels.cs
// Business-layer shapes for plans. These projections carry display/request state across their layer
// boundary rather than representing database tables.

namespace Planner.Business.Models.Plans;

/// <summary>
/// Expanded timing-tree node with a stable placement key, minute offset and children; referenced
/// descendants are read-only.
/// </summary>
public sealed class PlanNode
{
    /// <summary>Owned placement key: root, r plus routine-item ID, c plus container-item ID, or i plus checklist GUID.</summary>
    public string Key { get; set; } = "root";
    public string Title { get; set; } = "";
    public string Type { get; set; } = "Routine";
    /// <summary>Minutes from midnight on the origin date; 1440 is Day 2 midnight and null is untimed.</summary>
    public int? Start { get; set; }
    /// <summary>True for expanded referenced descendants whose timing/order belongs to another routine.</summary>
    public bool ReadOnly { get; set; }
    public int? RoutineId { get; set; }
    /// <summary>Exact source versions used while expanding this routine, including nested links.</summary>
    public string? SourceVersion { get; set; }
    public string? TimingVersion { get; set; }
    public List<PlanNode> Children { get; set; } = [];
}
/// <summary>
/// Expanded timing tree with both source-definition and timing versions needed to detect stale edits.
/// </summary>
public sealed record TimingView(string Kind, int Id, string SourceVersion, string? Version, PlanNode Root);
/// <summary>
/// Timing or sibling-move command, including the client versions and consent to shift conflicting
/// times.
/// </summary>
public sealed class TimingEdit
{
    public string SourceVersion { get; set; } = "";
    public string? Version { get; set; }
    public string Action { get; set; } = "SetTime";
    public string Key { get; set; } = "root";
    public int? Minutes { get; set; }
    public string? Parent { get; set; }
    /// <summary>Zero-based target index among siblings; SQL placement positions are separately stored as one-based values.</summary>
    public int? Index { get; set; }
    public bool ConfirmShifts { get; set; }
}
/// <summary>
/// Saved timing tree or a preview requesting a new time or confirmation of proposed conflict shifts.
/// </summary>
public sealed record TimingResult(bool Saved, bool RequiresTime, bool RequiresShifts, string? Message, TimingView View);
/// <summary>
/// Actionable leaf with its placement path, optional minute offset, grouping and immediate-follow
/// hint, plus the owning routine and local placement key used to open the source item.
/// </summary>
public sealed record PlanLeaf(string Path, string Title, string Type, int? Minutes, bool ImmediatelyAfter, string Group, int? RoutineId,
    int? SourceRoutineId = null, string? SourceKey = null);
/// <summary>
/// Daily action card linking a leaf and origin date to completion state, lock rules and any required
/// entry versions.
/// </summary>
public sealed record DayPlanItem(string Key, string Kind, int Id, DateOnly Origin, string Path, string Title, string Type,
    string Group, string? Time, bool ImmediatelyAfter, string Url, bool IsCompleted, DateTime? CompletedAtUtc, long Sequence,
    bool CanCheck, bool IsLocked, string? Version, string? CalendarVersion, string? ItemId, bool ConfirmCompletion = false, int? SourceRoutineId = null);
/// <summary>
/// One day's combined action cards together with today's date and the allowed planning horizon.
/// </summary>
public sealed record DayPlanView(DateOnly Date, DateOnly Today, DateOnly MaxDate, IReadOnlyList<DayPlanItem> Items, string HistoryStatus = "Live", DateTime? CapturedAtUtc = null, IReadOnlyList<OverduePlanItem>? Overdue = null, PlanCalendarContext? Calendar = null);
/// <summary>
/// Daily-plan selection carrying the displayed item key, selected date and optional whole-list
/// completion confirmation.
/// </summary>
public sealed record DayPlanCheck(DateOnly Date, string Key, bool Selected = true, bool Confirm = false);

/// <summary>Unfinished one-off work retains its original due date rather than silently carrying forward.</summary>
public sealed record OverduePlanItem(int Id,string Title,string Type,DateOnly Date,string Url);
/// <summary>Explicit scoped retirement, preserving logs independently of source removal.</summary>
public sealed record RetirePlan(string Kind,int Id,string Version,bool RemoveHistory=false,string? CalendarVersion=null,
    Guid? DraftId=null,string? DraftVersion=null);
/// <summary>Per-date scheduling of an ongoing permanent list.</summary>
public sealed record SchedulePermanentList(int Id,DateOnly Date,string Version,string? Time=null,bool Remove=false);
/// <summary>Move or copy one appointment occurrence, with a stable retry token and editable times.</summary>
public sealed record TransferAppointment(int Id,DateOnly SourceDate,DateOnly Date,string Mode,string Version,string CalendarVersion,Guid Token,string? Time,string? EndTime);

/// <summary>Captured month-calendar assignments and classification, retained alongside leaf actions.</summary>
public sealed record PlanCalendarContext(bool IsHoliday,bool IsWorkday,string? BankHolidayName,
    IReadOnlyList<Planner.DataAccess.Contracts.Schedule.ScheduledRoutineData> Routines,
    IReadOnlyList<Planner.Business.Models.Entries.CalendarEntry> Entries,
    Planner.DataAccess.Contracts.Schedule.CalendarDayData? DayOverride=null,
    IReadOnlyList<Planner.DataAccess.Contracts.Schedule.RoutineDateData>? RoutineDates=null);
