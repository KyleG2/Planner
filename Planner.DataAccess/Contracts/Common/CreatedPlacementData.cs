// Planner.DataAccess/Contracts/Common/CreatedPlacementData.cs
// Data-access contracts for common. Public Planning procedures and repositories exchange these
// shapes; they are snapshots/commands, not EF Core entities.

namespace Planner.DataAccess.Contracts.Common;

/// <summary>
/// The two identities returned when owned content is created or copied.
/// </summary>
/// <param name="ContentId">The stable ID of the created container or step content.</param>
/// <param name="PlacementId">
/// The ID of the new RoutineItems or ContainerItems placement row.
/// </param>
public sealed record CreatedPlacementData(
    int ContentId,
    int PlacementId);
