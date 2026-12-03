// Planner.Api/Contracts/Routines/RoutineEditRequest.cs
// API JSON contract for routines. RoutineApiClient in the separate MVC project keeps matching
// transport shapes; map changes explicitly across that HTTP boundary.

namespace Planner.Api.Contracts.Routines;

/// <summary>
/// Name and fixed routine kind supplied when creating a regular or gym routine.
/// </summary>
public sealed record CreateRoutineRequest(string Name, string TypeCode);

/// <summary>
/// Routine editor command carrying placement identifiers, optional action values and the expected
/// Base64 rowversion.
/// </summary>
public sealed record RoutineEditRequest(
    string Action, string ExpectedVersion, int? ParentContainerId = null,
    int? ItemId = null, string? Kind = null, string? Value = null,
    int? Position = null, int? SourceId = null, int[]? Order = null,
    decimal? Weight = null, int? Sets = null, int? RestAfterSets = null);
