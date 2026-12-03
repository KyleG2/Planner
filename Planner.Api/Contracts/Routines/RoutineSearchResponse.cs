// Planner.Api/Contracts/Routines/RoutineSearchResponse.cs
// API JSON contract for routines. RoutineApiClient in the separate MVC project keeps matching
// transport shapes; map changes explicitly across that HTTP boundary.

namespace Planner.Api.Contracts.Routines;

/// <summary>
/// One page of routine summaries with the counts needed to render library pagination.
/// </summary>
public sealed record RoutineSearchResponse(
    IReadOnlyList<RoutineSummaryResponse> Items,
    int PageNumber,
    int PageSize,
    int TotalCount,
    int TotalPages);