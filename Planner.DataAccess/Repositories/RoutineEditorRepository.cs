// Planner.DataAccess/Repositories/RoutineEditorRepository.cs
// SQL persistence boundary for routine editor operations. Called by business services; public
// Planning procedures own transactions, ownership checks and database invariants.

using System.Data;
using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Common;
using Planner.DataAccess.Contracts.Routines;
using Planner.DataAccess.Infrastructure.Sql;

namespace Planner.DataAccess.Repositories;

/// <summary>Applies one edit on one connection and in one database transaction.</summary>
public sealed class RoutineEditorRepository(IPlannerConnectionFactory connectionFactory) : IRoutineEditorRepository
{
    /// <summary>
    /// Sends one editor command and typed sibling order to the atomic routine-edit procedure with its
    /// expected rowversion.
    /// </summary>
    public async Task ApplyAsync(int routineId, RoutineEditData edit, CancellationToken cancellationToken = default)
    {
        using var order = ItemPositionTableFactory.Create(edit.Order
            .Select((id, index) => new ItemPositionData(id, index + 1)).ToArray());
        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
            using var command = SqlCommandFactory.CreateStoredProcedure(connection, "Planning.ApplyRoutineEdit", 30);
            command.Parameters.Add("@RoutineId", SqlDbType.Int).Value = routineId;
            command.AddNVarChar("@Action", 30, edit.Action);
            command.Parameters.Add("@ExpectedVersion", SqlDbType.Binary, 8).Value = edit.ExpectedVersion;
            command.Parameters.Add("@ParentContainerId", SqlDbType.Int).Value = (object?)edit.ParentContainerId ?? DBNull.Value;
            command.Parameters.Add("@ItemId", SqlDbType.Int).Value = (object?)edit.ItemId ?? DBNull.Value;
            command.AddNullableNVarChar("@Kind", 20, edit.Kind);
            command.AddNullableNVarChar("@Value", 150, edit.Value);
            command.Parameters.Add("@Position", SqlDbType.Int).Value = (object?)edit.Position ?? DBNull.Value;
            command.Parameters.Add("@SourceId", SqlDbType.Int).Value = (object?)edit.SourceId ?? DBNull.Value;
            var positions = command.Parameters.Add("@Order", SqlDbType.Structured);
            positions.TypeName = "Planning.ItemPositionList";
            positions.Value = order;
            var weight = command.Parameters.Add("@Weight", SqlDbType.Decimal);
            weight.Precision = 8;
            weight.Scale = 2;
            weight.Value = (object?)edit.Weight ?? DBNull.Value;
            command.Parameters.Add("@Sets", SqlDbType.Int).Value = (object?)edit.Sets ?? DBNull.Value;
            command.Parameters.Add("@RestAfterSets", SqlDbType.Int).Value = (object?)edit.RestAfterSets ?? DBNull.Value;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }
}
