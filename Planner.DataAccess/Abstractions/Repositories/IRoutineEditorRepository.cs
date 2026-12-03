// Planner.DataAccess/Abstractions/Repositories/IRoutineEditorRepository.cs
// Business-to-persistence contract for routine editor operations. SQL implementations live in
// Repositories and call public Planning procedures using owner-scoped connections.

using Planner.DataAccess.Contracts.Routines;

namespace Planner.DataAccess.Abstractions.Repositories;

/// <summary>
/// Applies one validated editor command atomically against a routine's expected database version.
/// </summary>
public interface IRoutineEditorRepository
{
    /// <summary>
    /// Sends one editor command and typed sibling order to the atomic routine-edit procedure with its
    /// expected rowversion.
    /// </summary>
    Task ApplyAsync(int routineId, RoutineEditData edit, CancellationToken cancellationToken = default);
}
