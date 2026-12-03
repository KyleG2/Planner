// Planner.DataAccess/Contracts/Routines/RoutineAggregateData.cs
// Data-access contracts for routines. Public Planning procedures and repositories exchange these
// shapes; they are snapshots/commands, not EF Core entities.

namespace Planner.DataAccess.Contracts.Routines;

/// <summary>
/// Result-set 1 from Planning.GetRoutineById, and each row from
/// Planning.SearchRoutines.
/// </summary>
/// <param name="Id">The routine content ID.</param>
/// <param name="Name">The routine display name.</param>
/// <param name="CreatedOnUtc">The UTC time at which the routine was created.</param>
/// <param name="ModifiedOnUtc">
/// The UTC time of the latest recorded change, or <see langword="null"/> when
/// the routine has not been modified since creation.
/// </param>
/// <param name="TypeId">The database identifier of the routine type.</param>
/// <param name="TypeCode">The stable application-facing routine type code.</param>
public sealed record RoutineSummaryData(
    int Id,
    string Name,
    DateTime CreatedOnUtc,
    DateTime? ModifiedOnUtc,
    int TypeId,
    string TypeCode);

/// <summary>
/// One row from result-set 2 of Planning.GetRoutineById.
/// </summary>
/// <param name="RoutineItemId">The RoutineItems placement ID.</param>
/// <param name="ParentRoutineId">The content ID of the direct parent routine.</param>
/// <param name="ContainerId">The placed container ID, when this is a container item.</param>
/// <param name="ContainerName">The placed container name, when applicable.</param>
/// <param name="ReferencedRoutineId">
/// The linked routine ID, when this is a routine-reference item.
/// </param>
/// <param name="ReferencedRoutineName">The linked routine name, when applicable.</param>
/// <param name="ReferencedRoutineTypeCode">
/// The stable type code of the linked routine, when applicable.
/// </param>
/// <param name="StepId">The placed step ID, when this is a step item.</param>
/// <param name="StepText">The placed step text, when applicable.</param>
/// <param name="Position">The item's positive position within the routine.</param>
/// <param name="ReferencedRoutineCreatedOnUtc">The linked routine's creation timestamp for its card, or null for owned content.</param>
/// <param name="ReferencedRoutineModifiedOnUtc">The linked routine's latest modification timestamp when recorded.</param>
public sealed record RoutineItemData(
    int RoutineItemId,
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
/// One row from result-set 3 of Planning.GetRoutineById.
/// </summary>
/// <param name="ContainerItemId">The ContainerItems placement ID.</param>
/// <param name="ParentContainerId">The content ID of the direct parent container.</param>
/// <param name="ContainerId">The placed child-container ID, when applicable.</param>
/// <param name="ContainerName">The placed child-container name, when applicable.</param>
/// <param name="ReferencedRoutineId">
/// The linked routine ID, when this is a routine-reference item.
/// </param>
/// <param name="ReferencedRoutineName">The linked routine name, when applicable.</param>
/// <param name="ReferencedRoutineTypeCode">
/// The stable type code of the linked routine, when applicable.
/// </param>
/// <param name="StepId">The placed step ID, when this is a step item.</param>
/// <param name="StepText">The placed step text, when applicable.</param>
/// <param name="Position">The item's positive position within the container.</param>
/// <param name="ReferencedRoutineCreatedOnUtc">The linked routine's creation timestamp for its card, or null for owned content.</param>
/// <param name="ReferencedRoutineModifiedOnUtc">The linked routine's latest modification timestamp when recorded.</param>
public sealed record ContainerItemData(
    int ContainerItemId,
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
/// One row from result-set 4 of Planning.GetRoutineById.
/// </summary>
/// <param name="Id">The GymRoutineItems row ID.</param>
/// <param name="RoutineId">The content ID of the owning gym routine.</param>
/// <param name="Exercise">The exercise name or description.</param>
/// <param name="Weight">The non-negative exercise weight.</param>
/// <param name="Sets">The positive number of sets.</param>
/// <param name="RestAfterSets">The non-negative rest duration in seconds.</param>
/// <param name="Position">The item's positive position within the gym routine.</param>
public sealed record GymRoutineItemData(
    int Id,
    int RoutineId,
    string Exercise,
    decimal Weight,
    int Sets,
    int RestAfterSets,
    int Position);

/// <summary>
/// The complete flat result returned by Planning.GetRoutineById. The business
/// layer can reconstruct the nested container tree from the placement rows.
/// </summary>
/// <param name="Routine">The routine header and stable type information.</param>
/// <param name="RoutineItems">The ordered top-level general-item placements.</param>
/// <param name="ContainerItems">
/// The flat collection of placements beneath all owned descendant containers.
/// </param>
/// <param name="GymItems">The ordered gym items; empty for non-gym routines.</param>
/// <param name="Version">Base64 SQL rowversion required by subsequent editor commands.</param>
public sealed record RoutineAggregateData(
    RoutineSummaryData Routine,
    IReadOnlyList<RoutineItemData> RoutineItems,
    IReadOnlyList<ContainerItemData> ContainerItems,
    IReadOnlyList<GymRoutineItemData> GymItems,
    string Version);
