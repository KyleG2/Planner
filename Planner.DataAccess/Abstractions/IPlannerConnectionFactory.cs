// Planner.DataAccess/Abstractions/IPlannerConnectionFactory.cs
// Connection boundary used by every planning repository. The SQL implementation opens a pooled
// connection and sets the validated account owner context before returning it.

using Microsoft.Data.SqlClient;

namespace Planner.DataAccess.Abstractions;

/// <summary>
/// Opens database connections for repositories. Each caller owns and disposes
/// the connection it receives.
/// </summary>
public interface IPlannerConnectionFactory
{
    /// <summary>
    /// Opens a SQL Server connection for a repository operation.
    /// </summary>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>
    /// An open connection whose ownership is transferred to the caller.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the connection is opened.
    /// </exception>
    /// <exception cref="SqlException">SQL Server cannot open the connection.</exception>
    Task<SqlConnection> OpenConnectionAsync(
        CancellationToken cancellationToken = default);
}
