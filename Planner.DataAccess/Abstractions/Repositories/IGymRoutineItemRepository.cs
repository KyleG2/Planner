// Planner.DataAccess/Abstractions/Repositories/IGymRoutineItemRepository.cs
// Business-to-persistence contract for gym routine item operations. SQL implementations live in
// Repositories and call public Planning procedures using owner-scoped connections.

using Planner.DataAccess.Exceptions;

namespace Planner.DataAccess.Abstractions.Repositories;

/// <summary>
/// Defines persistence operations for the specialised exercise items owned by a
/// gym routine. Ordering is exposed separately by <see cref="IItemOrderRepository"/>.
/// </summary>
public interface IGymRoutineItemRepository
{
    /// <summary>
    /// Creates an exercise item at a vacant position in an existing gym routine.
    /// </summary>
    /// <param name="routineId">The content ID of the owning gym routine.</param>
    /// <param name="exercise">The exercise name or description.</param>
    /// <param name="weight">The non-negative exercise weight.</param>
    /// <param name="sets">The positive number of sets.</param>
    /// <param name="restAfterSets">The non-negative rest duration in seconds.</param>
    /// <param name="position">The vacant positive position for the new item.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>The ID of the newly created GymRoutineItems row.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task<int> CreateAsync(
        int routineId,
        string exercise,
        decimal weight,
        int sets,
        int restAfterSets,
        int position,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes an exercise item's details without changing its routine or position.
    /// </summary>
    /// <param name="gymRoutineItemId">The ID of the gym item to update.</param>
    /// <param name="exercise">The new exercise name or description.</param>
    /// <param name="weight">The new non-negative exercise weight.</param>
    /// <param name="sets">The new positive number of sets.</param>
    /// <param name="restAfterSets">The new non-negative rest duration in seconds.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task UpdateAsync(
        int gymRoutineItemId,
        string exercise,
        decimal weight,
        int sets,
        int restAfterSets,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes an exercise item from its owning gym routine.
    /// </summary>
    /// <param name="gymRoutineItemId">The ID of the gym item to delete.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task DeleteAsync(
        int gymRoutineItemId,
        CancellationToken cancellationToken = default);
}
