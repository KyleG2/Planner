// Planner.Api/Contracts/Routines/RoutineGetByIdResponse.cs
// API JSON contract for routines. RoutineApiClient in the separate MVC project keeps matching
// transport shapes; map changes explicitly across that HTTP boundary.

namespace Planner.Api.Contracts.Routines;

/// <summary>
/// Routine header, flat placement collections and concurrency version used to assemble a full details
/// view.
/// </summary>
public sealed record RoutineGetByIdResponse(
    RoutineSummaryResponse Routine,
    IReadOnlyList<RoutineItemResponse> RoutineItems,
    IReadOnlyList<ContainerItemResponse> ContainerItems,
    IReadOnlyList<GymItemResponse> GymItems,
    string Version);

/// <summary>
/// Root-level ordered placement targeting exactly one container, step or independent routine
/// reference.
/// </summary>
public sealed record RoutineItemResponse(
    int Id,
    int ParentRoutineId,
    int? ContainerId,
    string? ContainerName,
    int? ReferencedRoutineId,
    string? ReferencedRoutineName,
    string? ReferencedRoutineTypeCode,
    int? StepId,
    string? StepText,
    int Position,
    DateTime? ReferencedRoutineCreatedOnUtc,
    DateTime? ReferencedRoutineModifiedOnUtc);

/// <summary>
/// Ordered placement inside an owned container; the placement ID differs from the target content ID.
/// </summary>
public sealed record ContainerItemResponse(
    int Id,
    int ParentContainerId,
    int? ContainerId,
    string? ContainerName,
    int? ReferencedRoutineId,
    string? ReferencedRoutineName,
    string? ReferencedRoutineTypeCode,
    int? StepId,
    string? StepText,
    int Position,
    DateTime? ReferencedRoutineCreatedOnUtc,
    DateTime? ReferencedRoutineModifiedOnUtc);

/// <summary>
/// Ordered gym-routine exercise prescription with weight, set count and rest duration in seconds.
/// </summary>
public sealed record GymItemResponse(
    int Id,
    int RoutineId,
    string Exercise,
    decimal Weight,
    int Sets,
    int RestAfterSets,
    int Position);