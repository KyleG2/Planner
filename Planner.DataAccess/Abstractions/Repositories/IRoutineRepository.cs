// Planner.DataAccess/Abstractions/Repositories/IRoutineRepository.cs
// Business-to-persistence contract for routine operations. SQL implementations live in Repositories
// and call public Planning procedures using owner-scoped connections.

using Planner.DataAccess.Contracts.Routines;
using Planner.DataAccess.Exceptions;

namespace Planner.DataAccess.Abstractions.Repositories;

/// <summary>
/// Defines persistence operations for routines and for loading the routine data
/// required by the business layer.
/// </summary>
public interface IRoutineRepository
{
    /// <summary>
    /// Returns one page of routines matching optional name and type filters.
    /// </summary>
    /// <param name="criteria">The normalized filters and paging values.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>The requested page and total number of matching routines.</returns>
    /// <exception cref="PlannerDataException">
    /// The database cannot complete the operation.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task<RoutineSearchResultData> SearchAsync(
        RoutineSearchCriteriaData criteria,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads one routine together with its top-level placements, descendant
    /// container placements, and gym items.
    /// </summary>
    /// <param name="routineId">The content ID of the routine to load.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>
    /// The flat routine aggregate when found; otherwise, <see langword="null"/>.
    /// </returns>
    /// <exception cref="PlannerDataException">
    /// The database cannot complete the operation.
    /// </exception>
    /// <exception cref="InvalidDataException">
    /// The stored procedure result sets do not match the expected DAL contract.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task<RoutineAggregateData?> GetByIdAsync(
        int routineId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an independent routine of the specified stable routine type.
    /// </summary>
    /// <param name="name">The display name of the new routine.</param>
    /// <param name="typeCode">The stable routine type code, such as Regular or Gym.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>The content ID of the newly created routine.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task<int> CreateAsync(
        string name,
        string typeCode,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes a routine's name without changing its routine type or item structure.
    /// </summary>
    /// <param name="routineId">The content ID of the routine to update.</param>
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
        int routineId,
        string name,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a routine, its owned content, and incoming references to it. Other
    /// routines referenced by the deleted routine remain independent and are kept.
    /// </summary>
    /// <param name="routineId">The content ID of the routine to delete.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="PlannerDataException">
    /// The database rejects the operation or cannot complete it.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the operation completes.
    /// </exception>
    Task DeleteAsync(
        int routineId,
        CancellationToken cancellationToken = default);
}
