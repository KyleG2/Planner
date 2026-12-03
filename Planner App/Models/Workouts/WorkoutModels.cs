// Planner App/Models/Workouts/WorkoutModels.cs
// MVC page/client shapes for workouts. These projections carry display/request state across their
// layer boundary rather than representing database tables.

namespace Planner_App.Models.Workouts;

/// <summary>
/// Account-owned exercise catalogue identity and display name shared by gym routines and strength
/// logs.
/// </summary>
public sealed record ExerciseOption(int Id, string Name);
/// <summary>
/// Gym routine choice and whether it remains available as a workout source or association.
/// </summary>
public sealed record WorkoutRoutineOption(int Id, string Name, bool IsAvailable);
/// <summary>
/// Exercise catalogue and gym-routine choices required by the workout editor.
/// </summary>
public sealed record WorkoutOptions(IReadOnlyList<ExerciseOption> Exercises, IReadOnlyList<WorkoutRoutineOption> Routines);
/// <summary>
/// Workout identity, local date/time zone, UTC times, routine association, draft/lock state and
/// concurrency version.
/// </summary>
public sealed record WorkoutHeader(int Id, string Title, DateTime CreatedOnUtc, string TimeZoneId, DateOnly LocalDate,
    DateTime StartedAtUtc, DateTime? FinishedAtUtc, int? LinkedRoutineId, string? LinkedRoutineName, bool IsFinalized,
    string Version, DateTime LocksAtUtc, bool IsLocked, DateTime ServerNowUtc, bool LinkedRoutineExists);
/// <summary>
/// Numbered strength set with integer repetitions and weight in kilograms.
/// </summary>
public sealed record WorkoutSet(int SetNumber, int Reps, decimal Weight);
/// <summary>
/// Ordered exercise entry with stable client ID, rest seconds and its shared or per-set weights.
/// </summary>
public sealed record WorkoutItem(Guid Id, int ExerciseId, string ExerciseName, int Position, int SetCount, bool AllowDropsets, IReadOnlyList<WorkoutSet> Sets, int RestSeconds = 0);
/// <summary>
/// Workout data plus local start/finish clock strings and elapsed minutes calculated from UTC
/// instants.
/// </summary>
public sealed record WorkoutView(WorkoutHeader Header, IReadOnlyList<WorkoutItem> Items, string StartedTime, string? FinishedTime, double? DurationMinutes);
/// <summary>
/// Initial workout page model containing selector choices and an optional existing log.
/// </summary>
public sealed record WorkoutLogPage(WorkoutOptions Options, WorkoutView? Workout);
/// <summary>
/// Workout card metadata used in recent sessions and history, including finalized and read-only
/// state.
/// </summary>
public sealed record WorkoutSummary(int Id, string Title, DateOnly LocalDate, DateTime CreatedOnUtc, DateTime StartedAtUtc,
    DateTime? FinishedAtUtc, string? LinkedRoutineName, bool IsLocked, bool IsFinalized);
/// <summary>
/// Page of workout summaries with counts used to navigate previous logs.
/// </summary>
public sealed record WorkoutSearch(IReadOnlyList<WorkoutSummary> Items, int TotalCount, int PageNumber, int PageSize, int TotalPages);
/// <summary>
/// One historical workout with its matching exercise entries, retaining repeated entries separately.
/// </summary>
public sealed record WorkoutHistoryRow(WorkoutSummary Workout, IReadOnlyList<WorkoutItem> Items);
/// <summary>
/// Exercise comparison columns and paginated workout rows with the server-selected current page.
/// </summary>
public sealed record WorkoutHistory(IReadOnlyList<ExerciseOption> Exercises, IReadOnlyList<WorkoutHistoryRow> Workouts,
    int TotalCount, int PageNumber, int PageSize, int TotalPages);
/// <summary>
/// Created or recovered workout ID and a notice that a source prescription exceeded the five-set
/// limit.
/// </summary>
public sealed record CreatedWorkout(int Id, bool TemplateCapped);
/// <summary>
/// Exercise identity acknowledged after creating or resolving a catalogue name.
/// </summary>
public sealed record CreatedExercise(int Id);
/// <summary>
/// Acknowledged workout rowversion and UTC times returned without replacing the browser's active
/// inputs.
/// </summary>
public sealed record SavedWorkout(string Version, DateTime StartedAtUtc, DateTime? FinishedAtUtc);
/// <summary>
/// Retry-safe workout creation request with browser time zone and at most one routine or previous-
/// workout source.
/// </summary>
public sealed class CreateWorkoutRequest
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
public sealed class SaveWorkoutRequest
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
