// Planner.DataAccess/Infrastructure/Connections/PlannerConnectionFactory.cs
// Planning SQL connection factory. Establishes the account GUID in session context on every opened
// connection so row-level security applies before repository commands execute.

using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;

namespace Planner.DataAccess.Infrastructure.Connections;

/// <summary>
/// Stores the connection string and creates a new pooled connection for each
/// repository operation. Register this class per request with the authenticated owner.
/// </summary>
public sealed class PlannerConnectionFactory : IPlannerConnectionFactory
{
    private readonly string _connectionString;
    private readonly IPlannerOwner _owner;

    /// <summary>
    /// Creates a connection factory for the supplied SQL Server connection string.
    /// </summary>
    /// <param name="connectionString">The non-empty SQL Server connection string.</param>
    /// <param name="owner">Validated account context stamped onto each opened SQL connection.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="connectionString"/> is empty or consists only of whitespace.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="connectionString"/> is <see langword="null"/>.
    /// </exception>
    public PlannerConnectionFactory(string connectionString, IPlannerOwner owner)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        _connectionString = connectionString;
        _owner = owner;
    }

    /// <inheritdoc/>
    public async Task<SqlConnection> OpenConnectionAsync(
        CancellationToken cancellationToken = default)
    {
        var ownerId = _owner.Id; // Resolve before touching the pool; anonymous calls fail closed.
        var connection = new SqlConnection(_connectionString);

        try
        {
            await connection.OpenAsync(cancellationToken);
            using var command = connection.CreateCommand();
            command.CommandText = "EXEC sys.sp_set_session_context @key=N'PlannerOwnerId', @value=@OwnerId;";
            command.Parameters.Add("@OwnerId", System.Data.SqlDbType.UniqueIdentifier).Value = ownerId;
            await command.ExecuteNonQueryAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
