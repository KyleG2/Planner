// Planner.DataAccess/Abstractions/Repositories/IContainerRepository.cs
// Business-to-persistence contract for container operations. SQL implementations live in
// Repositories and call public Planning procedures using owner-scoped connections.

using Planner.DataAccess.Contracts.Common;
using Planner.DataAccess.Exceptions;

namespace Planner.DataAccess.Abstractions.Repositories;

/// <summary>
/// Defines persistence operations for container content and its placement within
/// a regular routine's mixed item hierarchy.
/// </summary>
public interface IContainerRepository
{
    /// <summary>
    /// Creates a new container and places it beneath the supplied routine or
    /// container parent.
    /// </summary>
    /// <param name="name">The display name of the new container.</param>
    /// <param name="position">The vacant positive position at which to place it.</param>
    /// <param name="parent">The routine or container that will own the new container.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>The new container content ID and its new placement ID.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task<CreatedPlacementData> CreateAsync(
        string name,
        int position,
        GeneralItemParent parent,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deep-copies a container, its descendant containers, and its steps, then
    /// places the copied root beneath the supplied parent. Routine references
    /// remain links to their existing routines.
    /// </summary>
    /// <param name="sourceContainerId">The content ID of the container to copy.</param>
    /// <param name="position">The vacant positive position at which to place the copy.</param>
    /// <param name="parent">The routine or container that will own the copied root.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>The copied root container ID and its new placement ID.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task<CreatedPlacementData> CopyAsync(
        int sourceContainerId,
        int position,
        GeneralItemParent parent,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a container and all container and step content owned beneath it.
    /// Referenced routines themselves are not deleted.
    /// </summary>
    /// <param name="containerId">The content ID of the container to delete.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task DeleteAsync(
        int containerId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves an existing container beneath a new routine or container parent.
    /// The container content ID remains unchanged, while its placement ID changes.
    /// </summary>
    /// <param name="containerId">The content ID of the container to move.</param>
    /// <param name="position">The vacant positive position at the destination.</param>
    /// <param name="parent">The new routine or container parent.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>The ID of the newly created placement row.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task<int> MoveAsync(
        int containerId,
        int position,
        GeneralItemParent parent,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes a container's name without changing its parent or position.
    /// </summary>
    /// <param name="containerId">The content ID of the container to update.</param>
    /// <param name="name">The new display name.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task UpdateAsync(
        int containerId,
        string name,
        CancellationToken cancellationToken = default);
}
