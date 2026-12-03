// Planner.Api/Contracts/Routines/RoutineSummaryResponse.cs
// API JSON contract for routines. RoutineApiClient in the separate MVC project keeps matching
// transport shapes; map changes explicitly across that HTTP boundary.

namespace Planner.Api.Contracts.Routines;

/// <summary>
/// Routine identity, kind and timestamps serialized for cards and library search results.
/// </summary>
public sealed record RoutineSummaryResponse(
    int Id,
    string Name,
    string TypeCode,
    DateTime CreatedOnUtc,
    DateTime? ModifiedOnUtc);
