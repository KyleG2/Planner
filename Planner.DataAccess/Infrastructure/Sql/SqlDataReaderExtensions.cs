// Planner.DataAccess/Infrastructure/Sql/SqlDataReaderExtensions.cs
// Shared required/nullable column and result-set reading helpers. Procedure-specific field mapping
// stays in repository mappers; missing expected data fails explicitly.

using Microsoft.Data.SqlClient;

namespace Planner.DataAccess.Infrastructure.Sql;

/// <summary>
/// Provides common asynchronous result-set and nullable-value reading behaviour.
/// </summary>
internal static class SqlDataReaderExtensions
{
    /// <summary>
    /// Reads every row in the current result set and maps each row to an object.
    /// </summary>
    /// <typeparam name="T">The type produced for each row.</typeparam>
    /// <param name="reader">The active data reader positioned before a row.</param>
    /// <param name="map">A function that converts the current row to <typeparamref name="T"/>.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>A list containing the mapped rows, which may be empty.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="reader"/> or <paramref name="map"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before all rows have been read.
    /// </exception>
    internal static async Task<List<T>> ReadRowsAsync<T>(
        this SqlDataReader reader,
        Func<SqlDataReader, T> map,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(map);

        var results = new List<T>();

        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(map(reader));
        }

        return results;
    }

    /// <summary>
    /// Advances to the next stored-procedure result set and rejects a missing
    /// result set as a contract violation.
    /// </summary>
    /// <param name="reader">The active data reader.</param>
    /// <param name="cancellationToken">A token used to request cancellation.</param>
    /// <returns>A task representing the asynchronous result-set transition.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="reader"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidDataException">
    /// The stored procedure returns fewer result sets than its DAL contract requires.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation is requested before the reader advances.
    /// </exception>
    internal static async Task RequireNextResultAsync(
        this SqlDataReader reader,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);

        if (!await reader.NextResultAsync(cancellationToken))
        {
            throw new InvalidDataException(
                "The stored procedure returned fewer result sets than expected.");
        }
    }

    /// <summary>
    /// Reads a nullable SQL <c>int</c> value from the current row.
    /// </summary>
    /// <param name="reader">The active data reader positioned on a row.</param>
    /// <param name="columnName">The result-set column name.</param>
    /// <returns>The column value, or <see langword="null"/> for SQL <c>NULL</c>.</returns>
    internal static int? ReadNullableInt32(
        this SqlDataReader reader,
        string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);
    }

    /// <summary>
    /// Reads a nullable SQL character value from the current row.
    /// </summary>
    /// <param name="reader">The active data reader positioned on a row.</param>
    /// <param name="columnName">The result-set column name.</param>
    /// <returns>The column value, or <see langword="null"/> for SQL <c>NULL</c>.</returns>
    internal static string? ReadNullableString(
        this SqlDataReader reader,
        string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    /// <summary>
    /// Reads a non-null SQL date/time value and marks it as UTC.
    /// </summary>
    /// <param name="reader">The active data reader positioned on a row.</param>
    /// <param name="columnName">The result-set column name.</param>
    /// <returns>The column value with <see cref="DateTimeKind.Utc"/>.</returns>
    internal static DateTime ReadUtcDateTime(
        this SqlDataReader reader,
        string columnName)
    {
        var value = reader.GetDateTime(reader.GetOrdinal(columnName));

        // SQL datetime2 stores no time-zone marker. The database writes these
        // values with SYSUTCDATETIME, so restore the intended DateTimeKind here.
        return DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }

    /// <summary>
    /// Reads a nullable SQL date/time value and marks a non-null value as UTC.
    /// </summary>
    /// <param name="reader">The active data reader positioned on a row.</param>
    /// <param name="columnName">The result-set column name.</param>
    /// <returns>
    /// The column value with <see cref="DateTimeKind.Utc"/>, or
    /// <see langword="null"/> for SQL <c>NULL</c>.
    /// </returns>
    internal static DateTime? ReadNullableUtcDateTime(
        this SqlDataReader reader,
        string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);

        return reader.IsDBNull(ordinal)
            ? null
            : DateTime.SpecifyKind(
                reader.GetDateTime(ordinal),
                DateTimeKind.Utc);
    }
}
