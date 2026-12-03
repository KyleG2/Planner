// Planner.DataAccess/Repositories/GymRoutineItemRepository.cs
// SQL persistence boundary for gym routine item operations. Called by business services; public
// Planning procedures own transactions, ownership checks and database invariants.

using System.Data;
using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Infrastructure.Sql;

namespace Planner.DataAccess.Repositories;

/// <summary>
/// Provides SQL Server persistence for specialised gym routine items.
/// </summary>
public sealed class GymRoutineItemRepository : IGymRoutineItemRepository
{
    private readonly IPlannerConnectionFactory _connectionFactory;
    private readonly int _commandTimeoutSeconds;

    /// <summary>
    /// Creates a gym-item repository with connection creation and command-timeout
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
    public GymRoutineItemRepository(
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
    public async Task<int> CreateAsync(
        int routineId,
        string exercise,
        decimal weight,
        int sets,
        int restAfterSets,
        int position,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.CreateGymRoutineItem",
                _commandTimeoutSeconds);

            command.Parameters.Add("@RoutineId", SqlDbType.Int).Value = routineId;
            command.AddNVarChar("@Exercise", 150, exercise);
            command.AddDecimal("@Weight", precision: 8, scale: 2, weight);
            command.Parameters.Add("@Sets", SqlDbType.Int).Value = sets;
            command.Parameters.Add("@RestAfterSets", SqlDbType.Int).Value =
                restAfterSets;
            command.Parameters.Add("@Position", SqlDbType.Int).Value = position;

            var idParameter = command.Parameters.Add("@Id", SqlDbType.Int);
            idParameter.Direction = ParameterDirection.Output;

            await command.ExecuteNonQueryAsync(cancellationToken);

            return (int)idParameter.Value;
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }

    /// <inheritdoc/>
    public async Task UpdateAsync(
        int gymRoutineItemId,
        string exercise,
        decimal weight,
        int sets,
        int restAfterSets,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.UpdateGymRoutineItem",
                _commandTimeoutSeconds);

            command.Parameters.Add("@Id", SqlDbType.Int).Value = gymRoutineItemId;
            command.AddNVarChar("@Exercise", 150, exercise);
            command.AddDecimal("@Weight", precision: 8, scale: 2, weight);
            command.Parameters.Add("@Sets", SqlDbType.Int).Value = sets;
            command.Parameters.Add("@RestAfterSets", SqlDbType.Int).Value =
                restAfterSets;

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }

    /// <inheritdoc/>
    public async Task DeleteAsync(
        int gymRoutineItemId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.DeleteGymRoutineItem",
                _commandTimeoutSeconds);

            command.Parameters.Add("@Id", SqlDbType.Int).Value = gymRoutineItemId;

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }
}
