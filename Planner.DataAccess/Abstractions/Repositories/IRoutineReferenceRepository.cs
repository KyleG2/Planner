// Planner.DataAccess/Abstractions/Repositories/IRoutineReferenceRepository.cs
// Business-to-persistence contract for routine reference operations. SQL implementations live in
// Repositories and call public Planning procedures using owner-scoped connections.

using Planner.DataAccess.Contracts.Common;
using Planner.DataAccess.Exceptions;

namespace Planner.DataAccess.Abstractions.Repositories;

/// <summary>
/// Defines persistence operations for reusable routine-reference placements.
/// These operations add, move, or remove links without copying or deleting the
/// referenced routine itself.
/// </summary>
public interface IRoutineReferenceRepository
{
    /// <summary>
    /// Adds a link to an existing routine beneath a routine or container parent.
    /// </summary>
    /// <param name="referencedRoutineId">The content ID of the routine being referenced.</param>
    /// <param name="position">The vacant positive position at which to place the link.</param>
    /// <param name="parent">The routine or container that will contain the link.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>The new RoutineItems or ContainerItems placement ID.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task<int> AddAsync(
        int referencedRoutineId,
        int position,
        GeneralItemParent parent,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves an existing routine-reference link beneath a new routine or container
    /// parent. The referenced routine remains unchanged and a new placement ID is
    /// created.
    /// </summary>
    /// <param name="source">The current top-level or nested placement to move.</param>
    /// <param name="position">The vacant positive position at the destination.</param>
    /// <param name="destination">The new routine or container parent.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>The ID of the newly created placement row.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task<int> MoveAsync(
        RoutineReferencePlacement source,
        int position,
        GeneralItemParent destination,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a top-level or nested routine-reference link without deleting the
    /// referenced routine.
    /// </summary>
    /// <param name="placement">The placement containing the link to remove.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task DeleteAsync(
        RoutineReferencePlacement placement,
        CancellationToken cancellationToken = default);
}
