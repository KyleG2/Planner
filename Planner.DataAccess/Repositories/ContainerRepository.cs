// Planner.DataAccess/Repositories/ContainerRepository.cs
// SQL persistence boundary for container operations. Called by business services; public Planning
// procedures own transactions, ownership checks and database invariants.

using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Common;
using Planner.DataAccess.Infrastructure.Sql;
using System.Data;

namespace Planner.DataAccess.Repositories;

/// <summary>
/// Provides SQL Server persistence for container content and placements.
/// </summary>
public sealed class ContainerRepository : IContainerRepository
{
    private readonly IPlannerConnectionFactory _connectionFactory;
    private readonly int _commandTimeoutSeconds;

    /// <summary>
    /// Creates a container repository with reusable connection creation and a
    /// configurable command timeout.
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
    public ContainerRepository(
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
    public async Task<CreatedPlacementData> CreateAsync(
        string name,
        int position,
        GeneralItemParent parent,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // The connection is disposed and returned to its pool at scope exit.
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.CreateContainer",
                _commandTimeoutSeconds);

            command.AddNVarChar("@Name", 75, name);
            command.Parameters.Add("@Position", SqlDbType.Int).Value = position;
            command.AddParentParameters(parent);

            var idParameter = command.Parameters.Add("@Id", SqlDbType.Int);
            idParameter.Direction = ParameterDirection.Output;

            var itemIdParameter =
                command.Parameters.Add("@ItemId", SqlDbType.Int);
            itemIdParameter.Direction = ParameterDirection.Output;

            await command.ExecuteNonQueryAsync(cancellationToken);

            return new CreatedPlacementData(
                ContentId: (int)idParameter.Value,
                PlacementId: (int)itemIdParameter.Value);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }

    /// <inheritdoc/>
    public async Task<CreatedPlacementData> CopyAsync(
        int sourceContainerId,
        int position,
        GeneralItemParent parent,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // The connection is disposed and returned to its pool at scope exit.
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
             connection,
             "Planning.CopyContainer",
             _commandTimeoutSeconds);

            command.Parameters.Add("@SourceId", SqlDbType.Int).Value = sourceContainerId;
            command.Parameters.Add("@Position", SqlDbType.Int).Value = position;
            command.AddParentParameters(parent);

            var idParameter = command.Parameters.Add("@Id", SqlDbType.Int);
            idParameter.Direction = ParameterDirection.Output;

            var itemIdParameter =
                command.Parameters.Add("@ItemId", SqlDbType.Int);
            itemIdParameter.Direction = ParameterDirection.Output;

            await command.ExecuteNonQueryAsync(cancellationToken);

            return new CreatedPlacementData(
                ContentId: (int)idParameter.Value,
                PlacementId: (int)itemIdParameter.Value);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }

    /// <inheritdoc/>
    public async Task DeleteAsync(
        int containerId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // The connection is disposed and returned to its pool at scope exit.
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
             connection,
             "Planning.DeleteContainer",
             _commandTimeoutSeconds);

            command.Parameters.Add("@Id", SqlDbType.Int).Value = containerId;

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }

    /// <inheritdoc/>
    public async Task<int> MoveAsync(
        int containerId,
        int position,
        GeneralItemParent parent,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.MoveContainer",
                _commandTimeoutSeconds);

            command.Parameters.Add("@Id", SqlDbType.Int).Value = containerId;
            command.Parameters.Add("@Position", SqlDbType.Int).Value = position;
            command.AddParentParameters(parent);

            var itemIdParameter =
                command.Parameters.Add("@ItemId", SqlDbType.Int);
            itemIdParameter.Direction = ParameterDirection.Output;

            await command.ExecuteNonQueryAsync(cancellationToken);

            return (int)itemIdParameter.Value;
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }

    /// <inheritdoc/>
    public async Task UpdateAsync(
        int containerId,
        string name,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.UpdateContainer",
                _commandTimeoutSeconds);

            command.Parameters.Add("@Id", SqlDbType.Int).Value = containerId;
            command.AddNVarChar("@Name", 75, name);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }
}
