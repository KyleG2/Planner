// Planner.DataAccess/Infrastructure/Sql/SqlCommandFactory.cs
// Shared stored-procedure command construction with a validated timeout. Repositories supply the
// public Planning procedure and its operation-specific parameters.

using System.Data;
using Microsoft.Data.SqlClient;

namespace Planner.DataAccess.Infrastructure.Sql;

/// <summary>
/// Creates consistently configured stored-procedure commands for repositories.
/// </summary>
internal static class SqlCommandFactory
{
    /// <summary>
    /// Creates a command configured to execute a named stored procedure.
    /// </summary>
    /// <param name="connection">The open SQL connection on which to execute.</param>
    /// <param name="procedureName">The schema-qualified stored-procedure name.</param>
    /// <param name="commandTimeoutSeconds">
    /// The positive number of seconds allowed for command execution.
    /// </param>
    /// <param name="transaction">
    /// The optional outer transaction associated with the command.
    /// </param>
    /// <returns>A configured command that is owned by the caller.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="connection"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="procedureName"/> is empty or consists only of whitespace.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="commandTimeoutSeconds"/> is not positive.
    /// </exception>
    internal static SqlCommand CreateStoredProcedure(
        SqlConnection connection,
        string procedureName,
        int commandTimeoutSeconds,
        SqlTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(procedureName);

        if (commandTimeoutSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(commandTimeoutSeconds),
                "The command timeout must be positive.");
        }

        var command = connection.CreateCommand();
        command.CommandText = procedureName;
        command.CommandType = CommandType.StoredProcedure;
        command.CommandTimeout = commandTimeoutSeconds;
        command.Transaction = transaction;

        return command;
    }
}
