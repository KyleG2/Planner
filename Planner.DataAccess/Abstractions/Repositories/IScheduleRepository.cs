// Planner.DataAccess/Abstractions/Repositories/IScheduleRepository.cs
// Business-to-persistence contract for schedule operations. SQL implementations live in Repositories
// and call public Planning procedures using owner-scoped connections.

using Planner.DataAccess.Contracts.Schedule;

namespace Planner.DataAccess.Abstractions.Repositories;

/// <summary>
/// Reads calendar state and applies versioned edits or validated shared bank-holiday imports through
/// public SQL procedures.
/// </summary>
public interface IScheduleRepository
{
    /// <summary>
    /// Reads calendar settings, day overrides, holidays and routine rules/date overrides for the
    /// requested range.
    /// </summary>
    Task<ScheduleData> GetAsync(DateOnly start, DateOnly end, CancellationToken cancellationToken = default);
    /// <summary>
    /// Sends the versioned edit and typed nullable date selections to the atomic calendar procedure.
    /// </summary>
    Task EditAsync(ScheduleEditData edit, CancellationToken cancellationToken = default);
    /// <summary>
    /// Supplies validated regional rows as a typed table for the shared cache replacement procedure.
    /// </summary>
    Task ReplaceBankHolidaysAsync(IReadOnlyList<BankHolidayImportData> holidays, CancellationToken cancellationToken = default);
}
