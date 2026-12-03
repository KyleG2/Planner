// Planner.DataAccess/Contracts/Common/GeneralItemParent.cs
// Data-access contracts for common. Public Planning procedures and repositories exchange these
// shapes; they are snapshots/commands, not EF Core entities.

namespace Planner.DataAccess.Contracts.Common;

/// <summary>
/// Represents the exactly-one-parent rule used by step, container, and routine
/// reference procedures.
/// </summary>
public abstract record GeneralItemParent
{
    /// <summary>
    /// Prevents callers from introducing parent variants outside this contract.
    /// </summary>
    private GeneralItemParent()
    {
    }

    /// <summary>
    /// Identifies a routine as the direct parent of a general item.
    /// </summary>
    /// <param name="RoutineId">The content ID of the parent routine.</param>
    public sealed record Routine(int RoutineId) : GeneralItemParent;

    /// <summary>
    /// Identifies a container as the direct parent of a general item.
    /// </summary>
    /// <param name="ContainerId">The content ID of the parent container.</param>
    public sealed record Container(int ContainerId) : GeneralItemParent;
}
