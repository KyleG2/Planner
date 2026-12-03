// Planner.DataAccess/Repositories/ItemOrderRepository.cs
// SQL persistence boundary for item order operations. Called by business services; public Planning
// procedures own transactions, ownership checks and database invariants.

using System.Data;
using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Common;
using Planner.DataAccess.Infrastructure.Sql;

namespace Planner.DataAccess.Repositories;

/// <summary>
/// Provides SQL Server persistence for complete sibling-order replacements.
/// </summary>
public sealed class ItemOrderRepository : IItemOrderRepository
{
    private readonly IPlannerConnectionFactory _connectionFactory;
    private readonly int _commandTimeoutSeconds;

    /// <summary>
    /// Creates an item-order repository with connection creation and command-timeout
    /// configuration.
    /// </summary>
    /// <param name="connectionFactory">The factory used to open SQL connections.</param>
    /// <param name="commandTimeoutSeconds">
    /// The positive number of seconds allowed for each command.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="connectionFactory"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="commandTimeoutSeconds"/> is not positive.
    /// </exception>
    public ItemOrderRepository(
        IPlannerConnectionFactory connectionFactory,
        int commandTimeoutSeconds = 30)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);

        if (commandTimeoutSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(commandTimeoutSeconds),
                "The command timeout must be positive.");
        }

        _connectionFactory = connectionFactory;
        _commandTimeoutSeconds = commandTimeoutSeconds;
    }

    /// <inheritdoc/>
    public async Task ReorderRoutineItemsAsync(
        int parentRoutineId,
        IReadOnlyCollection<ItemPositionData> order,
        CancellationToken cancellationToken = default)
    {
        // Keep the DataTable alive until ExecuteNonQueryAsync has completed.
        using var orderTable = ItemPositionTableFactory.Create(order);

        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.ReorderRoutineItems",
                _commandTimeoutSeconds);

            command.Parameters.Add("@ParentRoutineId", SqlDbType.Int).Value =
                parentRoutineId;

            var orderParameter = command.Parameters.Add(
                "@Order",
                SqlDbType.Structured);

            orderParameter.TypeName = ItemPositionTableFactory.TypeName;
            orderParameter.Value = orderTable;

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }

    /// <inheritdoc/>
    public async Task ReorderContainerItemsAsync(
        int parentContainerId,
        IReadOnlyCollection<ItemPositionData> order,
        CancellationToken cancellationToken = default)
    {
        using var orderTable = ItemPositionTableFactory.Create(order);

        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.ReorderContainerItems",
                _commandTimeoutSeconds);

            command.Parameters.Add("@ParentContainerId", SqlDbType.Int).Value =
                parentContainerId;

            var orderParameter = command.Parameters.Add(
                "@Order",
                SqlDbType.Structured);
            orderParameter.TypeName = ItemPositionTableFactory.TypeName;
            orderParameter.Value = orderTable;

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }

    /// <inheritdoc/>
    public async Task ReorderGymRoutineItemsAsync(
        int routineId,
        IReadOnlyCollection<ItemPositionData> order,
        CancellationToken cancellationToken = default)
    {
        using var orderTable = ItemPositionTableFactory.Create(order);

        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.ReorderGymRoutineItems",
                _commandTimeoutSeconds);

            command.Parameters.Add("@RoutineId", SqlDbType.Int).Value = routineId;

            var orderParameter = command.Parameters.Add(
                "@Order",
                SqlDbType.Structured);
            orderParameter.TypeName = ItemPositionTableFactory.TypeName;
            orderParameter.Value = orderTable;

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }
}
