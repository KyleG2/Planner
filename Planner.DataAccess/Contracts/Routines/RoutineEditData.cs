// Planner.DataAccess/Contracts/Routines/RoutineEditData.cs
// Data-access contracts for routines. Public Planning procedures and repositories exchange these
// shapes; they are snapshots/commands, not EF Core entities.

namespace Planner.DataAccess.Contracts.Routines;

/// <summary>Parameters for the atomic Planning.ApplyRoutineEdit procedure.</summary>
public sealed record RoutineEditData(
    string Action, byte[] ExpectedVersion, int? ParentContainerId, int? ItemId,
    string? Kind, string? Value, int? Position, int? SourceId, int[] Order,
    decimal? Weight, int? Sets, int? RestAfterSets);
