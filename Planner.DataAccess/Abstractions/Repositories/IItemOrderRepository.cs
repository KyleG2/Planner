// Planner.DataAccess/Abstractions/Repositories/IItemOrderRepository.cs
// Business-to-persistence contract for item order operations. SQL implementations live in
// Repositories and call public Planning procedures using owner-scoped connections.

using Planner.DataAccess.Contracts.Common;
using Planner.DataAccess.Exceptions;

namespace Planner.DataAccess.Abstractions.Repositories;

/// <summary>
/// Defines persistence operations that replace the complete sibling order for
/// top-level routine items, nested container items, or gym routine items.
/// </summary>
public interface IItemOrderRepository
{
    /// <summary>
    /// Replaces the complete top-level mixed-item order for a regular routine.
    /// </summary>
    /// <param name="parentRoutineId">The content ID of the parent routine.</param>
    /// <param name="order">
    /// Every current RoutineItems placement exactly once, with its requested
    /// positive position.
    /// </param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the submitted order or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task ReorderRoutineItemsAsync(
        int parentRoutineId,
        IReadOnlyCollection<ItemPositionData> order,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the complete mixed-item order within one container.
    /// </summary>
    /// <param name="parentContainerId">The content ID of the parent container.</param>
    /// <param name="order">
    /// Every current ContainerItems placement exactly once, with its requested
    /// positive position.
    /// </param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the submitted order or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task ReorderContainerItemsAsync(
        int parentContainerId,
        IReadOnlyCollection<ItemPositionData> order,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the complete exercise-item order for one gym routine.
    /// </summary>
    /// <param name="routineId">The content ID of the parent gym routine.</param>
    /// <param name="order">
    /// Every current GymRoutineItems ID exactly once, with its requested positive
    /// position.
    /// </param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the submitted order or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task ReorderGymRoutineItemsAsync(
        int routineId,
        IReadOnlyCollection<ItemPositionData> order,
        CancellationToken cancellationToken = default);
}
