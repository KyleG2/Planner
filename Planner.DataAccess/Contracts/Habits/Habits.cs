// Planner.DataAccess/Contracts/Habits/Habits.cs
// Data-access contracts for habits. Public Planning procedures and repositories exchange these
// shapes; they are snapshots/commands, not EF Core entities.

using Planner.DataAccess.Contracts.Entries;
using Planner.DataAccess.Contracts.Workouts;

namespace Planner.DataAccess.Contracts.Habits;

/// <summary>
/// Monthly tracker or independent template; a null month denotes a template and definitions are
/// persisted as JSON.
/// </summary>
public sealed class HabitBook
{
    public Guid Id { get; set; }
    public DateOnly? Month { get; set; }
    public string Title { get; set; } = "";
    public string TimeZoneId { get; set; } = "Europe/London";
    public string? Version { get; set; }
    public DateTime ModifiedOnUtc { get; set; }
    public List<HabitDefinition> Definitions { get; set; } = [];
    public List<HabitRecord> Records { get; set; } = [];
}
/// <summary>
/// Stable habit identity, value kind and optional all-or-any conditions for deriving automatic
/// success.
/// </summary>
public sealed class HabitDefinition
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public string Kind { get; set; } = "success";
    public string Match { get; set; } = "all";
    public List<HabitDependency> Dependencies { get; set; } = [];
    /// <summary>Inclusive start and exclusive retirement date; null start denotes a legacy monthly baseline.</summary>
    public DateOnly? EffectiveFrom { get; set; }
    public DateOnly? RetiredFrom { get; set; }
    /// <summary>Dated meanings; the first revision preserves the legacy baseline before any later change.</summary>
    public List<HabitDefinitionVersion> Versions { get; set; } = [];
    /// <summary>Server-owned provenance for cancelling a future kind change as one operation.</summary>
    public Guid? ReplacesHabitId { get; set; }
    public DateOnly? ReplacementPreviousRetiredFrom { get; set; }
}
/// <summary>The name, kind and conditions that applied from one local planning date.</summary>
public sealed record HabitDefinitionVersion(DateOnly From, string Title, string Kind, string Match, List<HabitDependency> Dependencies);
/// <summary>
/// Condition referring to a planner entry, workout, exercise or number/time habit in the same
/// tracker.
/// </summary>
public sealed record HabitDependency(string Kind, int? EntryId = null, Guid? HabitId = null, int? ExerciseId = null,
    string? Comparison = null, string? Threshold = null, string? WorkoutKind = null);
/// <summary>
/// One habit's dated value, concurrency version and automatic-result fingerprint used to preserve
/// manual overrides.
/// </summary>
public sealed class HabitRecord
{
    public Guid HabitId { get; set; }
    public DateOnly Date { get; set; }
    public string? Value { get; set; }
    public string? AutoState { get; set; }
    public string? Version { get; set; }
}
/// <summary>
/// Workout date, strength/cardio kind and optional exercise identity used by automatic habit
/// evaluation.
/// </summary>
public sealed record HabitWorkoutSignal(DateOnly Date, string Kind, int? ExerciseId);
/// <summary>
/// Consistent snapshot of planner entries, trackers, exercise choices and workout signals used inside
/// a habit transaction.
/// </summary>
public sealed record HabitState(PlannerEntrySnapshot Planner, List<HabitBook> Books, List<ExerciseOptionData> Exercises, List<HabitWorkoutSignal> Workouts);
/// <summary>
/// Versioned tracker or template definition update, optionally importing independent definitions from
/// an earlier month or retained template. Source versions protect the selected preview.
/// </summary>
public sealed record SaveHabitBook(Guid Id, DateOnly? Month, string Title, string TimeZoneId, string? ExpectedVersion, List<HabitDefinition> Definitions, Guid? ImportTemplateId, Guid? ImportMonthId = null, string? ImportSourceVersion = null, DateOnly? EffectiveDate = null, Guid? CancelHabitId = null, DateOnly? CancelVersionFrom = null, Guid? DeleteUnusedHabitId = null, List<Guid>? ImportEarlierHabitIds = null);
/// <summary>
/// Explicit dated habit value with both record and book versions to reject stale changes.
/// </summary>
public sealed record SaveHabitRecord(Guid HabitId, DateOnly Date, string? Value, string? ExpectedVersion, string BookVersion);
/// <summary>
/// Tracker data with local today, the five-day lookback boundary and permission to edit the habit
/// layout.
/// </summary>
public sealed record HabitPage(HabitBook Book, DateOnly Today, DateOnly EditableFrom, bool CanEditLayout,
    DateOnly? FirstLoggedDate = null, IReadOnlyList<Guid>? DeletableHabitIds = null, DateOnly? NavigationFrom = null);
