// Planner.DataAccess/Abstractions/Repositories/IPlannerEntryRepository.cs
// Business-to-persistence contract for planner entry operations. SQL implementations live in
// Repositories and call public Planning procedures using owner-scoped connections.

using Planner.DataAccess.Contracts.Entries;

namespace Planner.DataAccess.Abstractions.Repositories;

/// <summary>
/// Reads entry snapshots and persists definitions or dated actions through the public planning
/// procedures.
/// </summary>
public interface IPlannerEntryRepository
{
    /// <summary>
    /// Reads the procedure's JSON entry/calendar snapshot; the procedure also prunes obsolete
    /// occurrence progress.
    /// </summary>
    Task<PlannerEntrySnapshot> GetAsync(int? id, CancellationToken token = default);
    /// <summary>
    /// Serializes a definition and submits creation and concurrency tokens, returning the created or
    /// updated entry ID.
    /// </summary>
    Task<int> SaveAsync(int? id, Guid creationToken, byte[]? version, byte[] calendarVersion, EntryDefinition definition, CancellationToken token = default);
    /// <summary>
    /// Calls the entry-action procedure with entry/calendar versions and any selected occurrence or
    /// checklist item.
    /// </summary>
    Task ActionAsync(int id, EntryActionData action, CancellationToken token = default);
}
