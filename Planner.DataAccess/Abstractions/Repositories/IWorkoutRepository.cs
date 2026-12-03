// Planner.DataAccess/Abstractions/Repositories/IWorkoutRepository.cs
// Business-to-persistence contract for workout operations. SQL implementations live in Repositories
// and call public Planning procedures using owner-scoped connections.

using Planner.DataAccess.Contracts.Workouts;

namespace Planner.DataAccess.Abstractions.Repositories;

/// <summary>
/// Persists strength-log snapshots and reconstructs workout and comparison results from the public
/// SQL procedures.
/// </summary>
public interface IWorkoutRepository
{
    /// <summary>
    /// Deletes a workout and its owned sets only when the expected rowversion still matches.
    /// </summary>
    Task DeleteAsync(int id, byte[] expectedVersion, CancellationToken cancellationToken = default);
    /// <summary>
    /// Reads catalogue exercises and gym-routine choices from the options procedure's two result
    /// sets.
    /// </summary>
    Task<WorkoutOptionsData> GetOptionsAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Calls the catalogue procedure and returns the created or case-insensitively resolved exercise
    /// identity.
    /// </summary>
    Task<int> CreateExerciseAsync(string name, CancellationToken cancellationToken = default);
    /// <summary>
    /// Submits an idempotent creation token and optional template, returning the ID and five-set-cap
    /// notice.
    /// </summary>
    Task<CreatedWorkoutData> CreateAsync(Guid token, string timeZoneId, DateOnly localDate, int? routineId, int? workoutId, CancellationToken cancellationToken = default);
    /// <summary>
    /// Reconstructs a workout from header, exercise and set result sets; the procedure can clean up
    /// an expired draft.
    /// </summary>
    Task<WorkoutData> GetAsync(int id, CancellationToken cancellationToken = default);
    /// <summary>
    /// Sends the full workout as typed item/set tables and returns the acknowledged Base64
    /// rowversion.
    /// </summary>
    Task<string> SaveAsync(int id, WorkoutSaveData workout, CancellationToken cancellationToken = default);
    /// <summary>
    /// Reads total count and one ten-workout page from the search procedure.
    /// </summary>
    Task<WorkoutSearchData> SearchAsync(string? name, int page, CancellationToken cancellationToken = default);
    /// <summary>
    /// Reconstructs comparison rows from exercise, workout, item and set results, keeping repeated
    /// exercise entries separate.
    /// </summary>
    Task<WorkoutHistoryData> HistoryAsync(IReadOnlyList<int> exercises, int? routineId, int? page, CancellationToken cancellationToken = default);
}
