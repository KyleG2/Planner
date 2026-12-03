// Planner.DataAccess/Infrastructure/Sql/ItemPositionTableFactory.cs
// Builds Planning.ItemPositionList table-valued parameters for sibling reorder procedures. Column
// order, IDs and one-based positions must match the SQL type in PlannerDb.

using System.Data;
using Planner.DataAccess.Contracts.Common;

namespace Planner.DataAccess.Infrastructure.Sql;

/// <summary>
/// Builds values for the Planning.ItemPositionList table-valued parameter.
/// </summary>
internal static class ItemPositionTableFactory
{
    /// <summary>
    /// The schema-qualified SQL Server table type consumed by reorder procedures.
    /// </summary>
    internal const string TypeName = "Planning.ItemPositionList";

    /// <summary>
    /// Converts a complete requested sibling order into the matching tabular shape.
    /// </summary>
    /// <param name="order">The placement IDs and requested positive positions.</param>
    /// <returns>
    /// A caller-owned table with integer <c>Id</c> and <c>Position</c> columns.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="order"/> is <see langword="null"/>.
    /// </exception>
    internal static DataTable Create(
        IReadOnlyCollection<ItemPositionData> order)
    {
        ArgumentNullException.ThrowIfNull(order);

        var table = new DataTable();
        table.Columns.Add("Id", typeof(int));
        table.Columns.Add("Position", typeof(int));

        foreach (var item in order)
        {
            table.Rows.Add(item.PlacementId, item.Position);
        }

        return table;
    }
}
