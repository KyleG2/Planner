// Planner.DataAccess/Contracts/Common/ItemPositionData.cs
// Data-access contracts for common. Public Planning procedures and repositories exchange these
// shapes; they are snapshots/commands, not EF Core entities.

namespace Planner.DataAccess.Contracts.Common;

/// <summary>
/// One row for the Planning.ItemPositionList table-valued parameter.
/// PlacementId means the ID from the particular item table being reordered.
/// </summary>
/// <param name="PlacementId">
/// The RoutineItems, ContainerItems, or GymRoutineItems ID being repositioned.
/// </param>
/// <param name="Position">The requested positive position within the sibling set.</param>
public sealed record ItemPositionData(
    int PlacementId,
    int Position);
