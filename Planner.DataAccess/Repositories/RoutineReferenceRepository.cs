// Planner.DataAccess/Repositories/RoutineReferenceRepository.cs
// SQL persistence boundary for routine reference operations. Called by business services; public
// Planning procedures own transactions, ownership checks and database invariants.

using System.Data;
using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Common;
using Planner.DataAccess.Infrastructure.Sql;

namespace Planner.DataAccess.Repositories;

/// <summary>
/// Provides SQL Server persistence for links to reusable routines.
/// </summary>
public sealed class RoutineReferenceRepository : IRoutineReferenceRepository
{
    private readonly IPlannerConnectionFactory _connectionFactory;
    private readonly int _commandTimeoutSeconds;

    /// <summary>
    /// Creates a routine-reference repository with connection creation and
    /// command-timeout configuration.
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
    public RoutineReferenceRepository(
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
    public async Task<int> AddAsync(
        int referencedRoutineId,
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
                "Planning.AddRoutineReference",
                _commandTimeoutSeconds);

            command.Parameters.Add("@ReferencedRoutineId", SqlDbType.Int).Value =
                referencedRoutineId;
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
    public async Task<int> MoveAsync(
        RoutineReferencePlacement source,
        int position,
        GeneralItemParent destination,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.MoveRoutineReference",
                _commandTimeoutSeconds);

            command.Parameters.Add("@Position", SqlDbType.Int).Value = position;
            command.AddRoutineReferencePlacementParameters(source);
            command.AddParentParameters(destination);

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
    public async Task DeleteAsync(
        RoutineReferencePlacement placement,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.DeleteRoutineReference",
                _commandTimeoutSeconds);

            command.AddRoutineReferencePlacementParameters(placement);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }
}
