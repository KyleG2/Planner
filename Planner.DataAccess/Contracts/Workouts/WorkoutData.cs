// Planner.DataAccess/Contracts/Workouts/WorkoutData.cs
// Data-access contracts for workouts. Public Planning procedures and repositories exchange these
// shapes; they are snapshots/commands, not EF Core entities.

namespace Planner.DataAccess.Contracts.Workouts;

/// <summary>
/// Account-owned exercise catalogue identity and display name shared by gym routines and strength
/// logs.
/// </summary>
public sealed record ExerciseOptionData(int Id, string Name);
/// <summary>
/// Gym routine choice and whether it remains available as a workout source or association.
/// </summary>
public sealed record WorkoutRoutineOptionData(int Id, string Name, bool IsAvailable);
/// <summary>
/// Exercise catalogue and gym-routine choices required by the workout editor.
/// </summary>
public sealed record WorkoutOptionsData(IReadOnlyList<ExerciseOptionData> Exercises, IReadOnlyList<WorkoutRoutineOptionData> Routines);
/// <summary>
/// Workout identity, local date/time zone, UTC times, routine association, draft/lock state and
/// concurrency version.
/// </summary>
public sealed record WorkoutHeaderData(int Id, string Title, DateTime CreatedOnUtc, string TimeZoneId, DateOnly LocalDate,
    DateTime StartedAtUtc, DateTime? FinishedAtUtc, int? LinkedRoutineId, string? LinkedRoutineName, bool IsFinalized,
    string Version, DateTime LocksAtUtc, bool IsLocked, DateTime ServerNowUtc, bool LinkedRoutineExists);
/// <summary>
/// Numbered strength set with integer repetitions and weight in kilograms.
/// </summary>
public sealed record WorkoutSetData(int SetNumber, int Reps, decimal Weight);
/// <summary>
/// Ordered exercise entry with stable client ID, rest seconds and its shared or per-set weights.
/// </summary>
public sealed record WorkoutItemData(Guid Id, int ExerciseId, string ExerciseName, int Position, int SetCount,
    bool AllowDropsets, IReadOnlyList<WorkoutSetData> Sets, int RestSeconds = 0);
/// <summary>
/// Persisted workout header with its ordered exercise entries and completed or draft set values.
/// </summary>
public sealed record WorkoutData(WorkoutHeaderData Header, IReadOnlyList<WorkoutItemData> Items);
/// <summary>
/// Created or recovered workout ID and a notice that a source prescription exceeded the five-set
/// limit.
/// </summary>
public sealed record CreatedWorkoutData(int Id, bool TemplateCapped);
/// <summary>
/// Workout card metadata used in recent sessions and history, including finalized and read-only
/// state.
/// </summary>
public sealed record WorkoutSummaryData(int Id, string Title, DateOnly LocalDate, DateTime CreatedOnUtc,
    DateTime StartedAtUtc, DateTime? FinishedAtUtc, string? LinkedRoutineName, bool IsLocked, bool IsFinalized);
/// <summary>
/// Page of workout summaries with counts used to navigate previous logs.
/// </summary>
public sealed record WorkoutSearchData(IReadOnlyList<WorkoutSummaryData> Items, int TotalCount, int PageNumber, int PageSize)
{
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
}
/// <summary>
/// One historical workout with its matching exercise entries, retaining repeated entries separately.
/// </summary>
public sealed record WorkoutHistoryRowData(WorkoutSummaryData Workout, IReadOnlyList<WorkoutItemData> Items);
/// <summary>
/// Exercise comparison columns and paginated workout rows with the server-selected current page.
/// </summary>
public sealed record WorkoutHistoryData(IReadOnlyList<ExerciseOptionData> Exercises, IReadOnlyList<WorkoutHistoryRowData> Workouts,
    int TotalCount, int PageNumber, int PageSize, int TotalPages);
/// <summary>
/// Validated atomic strength-log snapshot with binary expected version, UTC times and finalization
/// choice.
/// </summary>
public sealed record WorkoutSaveData(byte[] ExpectedVersion, string Title, int? LinkedRoutineId, DateTime StartedAtUtc,
    DateTime? FinishedAtUtc, bool Finalize, IReadOnlyList<WorkoutItemData> Items);
