// Planner.DataAccess/Contracts/Common/RoutineReferencePlacement.cs
// Data-access contracts for common. Public Planning procedures and repositories exchange these
// shapes; they are snapshots/commands, not EF Core entities.

namespace Planner.DataAccess.Contracts.Common;

/// <summary>
/// Identifies which placement table currently contains a routine reference.
/// RoutineItems.Id and ContainerItems.Id are not globally unique.
/// </summary>
public abstract record RoutineReferencePlacement
{
    /// <summary>
    /// Prevents callers from introducing placement variants outside this contract.
    /// </summary>
    private RoutineReferencePlacement()
    {
    }

    /// <summary>
    /// Identifies a routine reference stored in the RoutineItems table.
    /// </summary>
    /// <param name="RoutineItemId">The ID of the top-level placement row.</param>
    public sealed record TopLevel(int RoutineItemId)
        : RoutineReferencePlacement;

    /// <summary>
    /// Identifies a routine reference stored in the ContainerItems table.
    /// </summary>
    /// <param name="ContainerItemId">The ID of the nested placement row.</param>
    public sealed record Nested(int ContainerItemId)
        : RoutineReferencePlacement;
}
