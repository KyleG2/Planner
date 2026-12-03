// Planner.DataAccess/Abstractions/IPlannerOwner.cs
// Supplies the authenticated account GUID used to establish the SQL session's private-data ownership
// context.

namespace Planner.DataAccess.Abstractions;

/// <summary>
/// Supplies the authenticated account GUID used to establish the SQL session's private-data ownership
/// context.
/// </summary>
public interface IPlannerOwner
{
    Guid Id { get; }
}
