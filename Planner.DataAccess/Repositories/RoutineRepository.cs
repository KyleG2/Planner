// Planner.DataAccess/Repositories/RoutineRepository.cs
// SQL persistence boundary for routine operations. Called by business services; public Planning
// procedures own transactions, ownership checks and database invariants.

using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Routines;
using Planner.DataAccess.Infrastructure.Sql;
using Planner.DataAccess.Mappings;
using System.Data;

namespace Planner.DataAccess.Repositories;

/// <summary>
/// Provides SQL Server persistence and query access for routines.
/// </summary>
public sealed class RoutineRepository : IRoutineRepository
{
    private readonly IPlannerConnectionFactory _connectionFactory;
    private readonly int _commandTimeoutSeconds;

    /// <summary>
    /// Creates a routine repository with connection creation and command-timeout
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
    public RoutineRepository(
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
    public async Task<RoutineSearchResultData> SearchAsync(
        RoutineSearchCriteriaData criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            // Routine queries use the public SQL boundary; internal graph helpers stay behind it.
            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.SearchRoutines",
                _commandTimeoutSeconds);

            // Add search criteria parameters to the command.
            command.AddNullableNVarChar("@Name", 150, criteria.Name);
            command.AddNullableNVarChar("@TypeCode", 50, criteria.TypeCode);

            command.Parameters.Add("@PageNumber", SqlDbType.Int).Value =
                criteria.PageNumber;
            command.Parameters.Add("@PageSize", SqlDbType.Int).Value =
                criteria.PageSize;

            var totalCountParameter = command.Parameters.Add(
                "@TotalCount",
                SqlDbType.Int);
            totalCountParameter.Direction = ParameterDirection.Output;

            // Dispose the reader before reading output parameters; SQL populates them when the result stream closes.
            IReadOnlyList<RoutineSummaryData> items;

            // Read the routine summaries from the procedure's single result set.
            // (The total count is returned as an output parameter!).
            await using (var reader =
                await command.ExecuteReaderAsync(cancellationToken))
            {
                items = await reader.ReadRowsAsync(
                    RoutineDataMapper.MapSummary,
                    cancellationToken);
            }

            return new RoutineSearchResultData(
                items,
                (int)totalCountParameter.Value);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }

    /// <inheritdoc/>
    public async Task<RoutineAggregateData?> GetByIdAsync(
        int routineId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.GetRoutineById",
                _commandTimeoutSeconds);

            command.Parameters.Add("@Id", SqlDbType.Int).Value = routineId;

            // The procedure returns the routine header followed by three item sets.
            await using var reader = await command.ExecuteReaderAsync(
                CommandBehavior.SequentialAccess,
                cancellationToken);

            // Result set 1 contains zero rows when the routine was not found.
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            var routine = RoutineDataMapper.MapSummary(reader);
            var version = Convert.ToBase64String(reader.GetFieldValue<byte[]>(reader.GetOrdinal("Version")));

            // The routine ID is unique, so a second header row means the database
            // result contract has unexpectedly changed.
            if (await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidDataException(
                    "Planning.GetRoutineById returned more than one routine header.");
            }

            // Result set 2 contains the routine's top-level mixed items.
            await reader.RequireNextResultAsync(cancellationToken);
            var routineItems = await reader.ReadRowsAsync(
                RoutineDataMapper.MapRoutineItem,
                cancellationToken);

            // Result set 3 contains items beneath all owned descendant containers.
            await reader.RequireNextResultAsync(cancellationToken);
            var containerItems = await reader.ReadRowsAsync(
                RoutineDataMapper.MapContainerItem,
                cancellationToken);

            // Result set 4 contains specialised gym items and is otherwise empty.
            await reader.RequireNextResultAsync(cancellationToken);
            var gymItems = await reader.ReadRowsAsync(
                RoutineDataMapper.MapGymRoutineItem,
                cancellationToken);

            return new RoutineAggregateData(
                routine,
                routineItems,
                containerItems,
                gymItems, version);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }

    /// <inheritdoc/>
    public async Task<int> CreateAsync(
        string name,
        string typeCode,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.CreateRoutine",
                _commandTimeoutSeconds);

            command.AddNVarChar("@Name", 150, name);
            command.AddNVarChar("@TypeCode", 50, typeCode);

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
        int routineId,
        string name,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.UpdateRoutine",
                _commandTimeoutSeconds);

            command.Parameters.Add("@Id", SqlDbType.Int).Value = routineId;
            command.AddNVarChar("@Name", 150, name);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }

    /// <inheritdoc/>
    public async Task DeleteAsync(
        int routineId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection =
                await _connectionFactory.OpenConnectionAsync(cancellationToken);

            using var command = SqlCommandFactory.CreateStoredProcedure(
                connection,
                "Planning.DeleteRoutine",
                _commandTimeoutSeconds);

            command.Parameters.Add("@Id", SqlDbType.Int).Value = routineId;

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception)
        {
            throw SqlExceptionTranslator.Translate(exception);
        }
    }
}
