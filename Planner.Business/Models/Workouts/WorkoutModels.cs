// Planner.Business/Models/Workouts/WorkoutModels.cs
// Business-layer shapes for workouts. These projections carry display/request state across their
// layer boundary rather than representing database tables.

using Planner.DataAccess.Contracts.Workouts;

namespace Planner.Business.Models.Workouts;

/// <summary>
/// Retry-safe workout creation request with browser time zone and at most one routine or previous-
/// workout source.
/// </summary>
public sealed class CreateWorkout
{
    public Guid CreationToken { get; set; }
    public string TimeZoneId { get; set; } = "Europe/London";
    public int? SourceRoutineId { get; set; }
    public int? SourceWorkoutId { get; set; }
}
/// <summary>
/// Full client workout snapshot with expected version, local clock times, exercise entries and
/// finalization intent.
/// </summary>
public sealed class SaveWorkout
{
    public string ExpectedVersion { get; set; } = "";
    public string Title { get; set; } = "";
    public int? LinkedRoutineId { get; set; }
    public string StartedTime { get; set; } = "";
    public string? FinishedTime { get; set; }
    public bool Finalize { get; set; }
    public List<WorkoutItemInput>? Items { get; set; } = [];
}
/// <summary>
/// Editable exercise entry with stable client identity, set inputs and shared/per-set weight mode.
/// </summary>
public sealed class WorkoutItemInput
{
    public Guid Id { get; set; }
    public int ExerciseId { get; set; }
    public bool AllowDropsets { get; set; }
    public int RestSeconds { get; set; }
    public List<WorkoutSetInput>? Sets { get; set; } = [];
}
/// <summary>
/// Optional repetitions and kilogram input; validation normalizes blanks to zero while keeping draft
/// sets.
/// </summary>
public sealed record WorkoutSetInput(int? Reps, decimal? Weight);
/// <summary>
/// Workout data plus local start/finish clock strings and elapsed minutes calculated from UTC
/// instants.
/// </summary>
public sealed record WorkoutView(WorkoutHeaderData Header, IReadOnlyList<WorkoutItemData> Items,
    string StartedTime, string? FinishedTime, double? DurationMinutes);
/// <summary>
/// Acknowledged workout rowversion and UTC times returned without replacing the browser's active
/// inputs.
/// </summary>
public sealed record SavedWorkout(string Version, DateTime StartedAtUtc, DateTime? FinishedAtUtc);
/// <summary>
/// Signals expiry of the server-enforced 24-hour workout correction window.
/// </summary>
public sealed class WorkoutLockedException : Exception
{
    /// <summary>
    /// Creates the exception describing the domain lock so the API can report a read-only operation.
    /// </summary>
    public WorkoutLockedException() : base("This workout is over 24 hours old and is now read-only.") { }
}
