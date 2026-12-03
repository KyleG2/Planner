// Planner.DataAccess/Contracts/Routines/RoutineSearchData.cs
// Data-access contracts for routines. Public Planning procedures and repositories exchange these
// shapes; they are snapshots/commands, not EF Core entities.

namespace Planner.DataAccess.Contracts.Routines;

/// <summary>
/// Describes a normalized, paged search of routine summaries.
/// </summary>
/// <param name="Name">An optional partial routine-name match.</param>
/// <param name="TypeCode">An optional exact stable routine-type code.</param>
/// <param name="PageNumber">The one-based page number.</param>
/// <param name="PageSize">The positive number of routines requested per page.</param>
public sealed record RoutineSearchCriteriaData(
    string? Name,
    string? TypeCode,
    int PageNumber,
    int PageSize);

/// <summary>
/// Contains one page of routine summaries and the size of the complete result set.
/// </summary>
/// <param name="Items">The routines on the requested page.</param>
/// <param name="TotalCount">The number of routines matching the filters.</param>
public sealed record RoutineSearchResultData(
    IReadOnlyList<RoutineSummaryData> Items,
    int TotalCount);
