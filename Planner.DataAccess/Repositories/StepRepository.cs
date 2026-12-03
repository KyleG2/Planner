// Planner.DataAccess/Repositories/StepRepository.cs
// SQL persistence boundary for step operations. Called by business services; public Planning
// procedures own transactions, ownership checks and database invariants.

using System.Data;
using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Common;
using Planner.DataAccess.Infrastructure.Sql;

namespace Planner.DataAccess.Repositories;

/// <summary>
/// Provides SQL Server persistence for step content and placements.
/// </summary>
public sealed class StepRepository : IStepRepository
{
    private readonly IPlannerConnectionFactory _connectionFactory;
    private readonly int _commandTimeoutSeconds;

    /// <summary>
    /// Creates a step repository with connection creation and command-timeout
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
    public StepRepository(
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
        string text,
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
                "Planning.CreateStep",
                _commandTimeoutSeconds);

            command.AddNVarChar("@Text", 75, text);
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
        int sourceStepId,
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
                "Planning.CopyStep",
                _commandTimeoutSeconds);

            command.Parameters.Add("@SourceId", SqlDbType.Int).Value = sourceStepId;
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
    public async Task<int> MoveAsync(
        int stepId,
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
                "Planning.MoveStep",
                _commandTimeoutSeconds);

            command.Parameters.Add("@Id", SqlDbType.Int).Value = stepId;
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
        int stepId,
        string text,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.UpdateStep",
                _commandTimeoutSeconds);

            command.Parameters.Add("@Id", SqlDbType.Int).Value = stepId;
            command.AddNVarChar("@Text", 75, text);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }

    /// <inheritdoc/>
    public async Task DeleteAsync(
        int stepId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.DeleteStep",
                _commandTimeoutSeconds);

            command.Parameters.Add("@Id", SqlDbType.Int).Value = stepId;

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }
}
