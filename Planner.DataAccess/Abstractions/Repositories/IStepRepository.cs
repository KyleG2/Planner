// Planner.DataAccess/Abstractions/Repositories/IStepRepository.cs
// Business-to-persistence contract for step operations. SQL implementations live in Repositories and
// call public Planning procedures using owner-scoped connections.

using Planner.DataAccess.Contracts.Common;
using Planner.DataAccess.Exceptions;

namespace Planner.DataAccess.Abstractions.Repositories;

/// <summary>
/// Defines persistence operations for step content and its placement within a
/// regular routine's mixed item hierarchy.
/// </summary>
public interface IStepRepository
{
    /// <summary>
    /// Creates a new step and places it beneath the supplied routine or container.
    /// </summary>
    /// <param name="text">The text of the new step.</param>
    /// <param name="position">The vacant positive position at which to place it.</param>
    /// <param name="parent">The routine or container that will own the new step.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>The new step content ID and its new placement ID.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task<CreatedPlacementData> CreateAsync(
        string text,
        int position,
        GeneralItemParent parent,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Copies a step into new independently editable content and places the copy
    /// beneath the supplied routine or container.
    /// </summary>
    /// <param name="sourceStepId">The content ID of the step to copy.</param>
    /// <param name="position">The vacant positive position at which to place the copy.</param>
    /// <param name="parent">The routine or container that will own the copied step.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>The copied step content ID and its new placement ID.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task<CreatedPlacementData> CopyAsync(
        int sourceStepId,
        int position,
        GeneralItemParent parent,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves an existing step beneath a new routine or container parent. The step
    /// content ID remains unchanged, while its placement ID changes.
    /// </summary>
    /// <param name="stepId">The content ID of the step to move.</param>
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
        int stepId,
        int position,
        GeneralItemParent parent,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes a step's text without changing its parent or position.
    /// </summary>
    /// <param name="stepId">The content ID of the step to update.</param>
    /// <param name="text">The new step text.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task UpdateAsync(
        int stepId,
        string text,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a step and removes its current placement.
    /// </summary>
    /// <param name="stepId">The content ID of the step to delete.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task DeleteAsync(
        int stepId,
        CancellationToken cancellationToken = default);
}
