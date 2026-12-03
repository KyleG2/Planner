// Planner.DataAccess/Contracts/Plans/PlanData.cs
// Data-access contracts for plans. Public Planning procedures and repositories exchange these
// shapes; they are snapshots/commands, not EF Core entities.

namespace Planner.DataAccess.Contracts.Plans;

/// <summary>
/// Persisted minute offsets keyed by owned plan-node identity, with a separate version from the
/// source definition.
/// </summary>
public sealed class PlanTimingData
{
    public string Kind { get; set; } = "R";
    public int Id { get; set; }
    public string? Version { get; set; }
    public Dictionary<string, int> Times { get; set; } = [];
}
/// <summary>
/// Completion of a leaf path for one source and origin date, with timestamp and stable completion
/// sequence.
/// </summary>
public sealed record PlanCompletionData(string Kind, int Id, DateOnly Origin, string Path, DateTime CompletedAtUtc, long Sequence);
/// <summary>
/// Workout association used to show whether a scheduled gym routine has an opened or finalized log on
/// a date.
/// </summary>
public sealed record PlanWorkoutData(int Id, int RoutineId, DateOnly Date, bool IsFinalized, DateTime? FinishedAtUtc);
/// <summary>
/// Timing definitions, dated leaf completions and linked workouts used to build daily-plan and timing
/// views.
/// </summary>
public sealed record PlanStateData(List<PlanTimingData> Timings, List<PlanCompletionData> Completions, List<PlanWorkoutData> Workouts, List<PlannedSessionData>? Sessions = null, List<PermanentListDate>? PermanentDates = null, List<HistoricalProgressData>? HistoricalProgress = null);
/// <summary>
/// Complete sibling-key order for one owned parent, saved alongside timing changes in the same
/// operation.
/// </summary>
public sealed record PlanOrderData(string Parent, string[] Keys);

/// <summary>One immutable planned placement identity and its separately retained workout log.</summary>
public sealed record PlannedSessionData(string SessionKey,DateOnly Date,int RoutineId,int WorkoutId,bool IsFinalized,DateTime? FinishedAtUtc);
/// <summary>A dated intention to work on the same ongoing list, without copying its checkmarks.</summary>
public sealed record PermanentListDate(int EntryId,DateOnly Date,string? Time);

/// <summary>Known progress survives pruning; it may correct outcomes without rewriting captured structure.</summary>
public sealed record HistoricalProgressData(string Kind,int Id,DateOnly Origin,string Path,bool IsCompleted,DateTime? CompletedAtUtc);
