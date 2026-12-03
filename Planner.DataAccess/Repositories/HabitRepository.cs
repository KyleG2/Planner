// Planner.DataAccess/Repositories/HabitRepository.cs
// SQL persistence boundary for habit operations. Called by business services; public Planning
// procedures own transactions, ownership checks and database invariants.

using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Contracts.Habits;
using Planner.DataAccess.Infrastructure.Sql;

namespace Planner.DataAccess.Repositories;

/// <summary>
/// Runs habit operations on one owner-scoped SQL connection and transaction so evaluation and record
/// changes commit together.
/// </summary>
public sealed class HabitRepository(IPlannerConnectionFactory connections)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true };
    /// <summary>
    /// Executes a habit operation on one owner-scoped connection and commits only after evaluation
    /// and all writes succeed.
    /// </summary>
    public async Task<T> TransactionAsync<T>(Func<Store, Task<T>> action, CancellationToken token)
    {
        try
        {
            await using var connection = await connections.OpenConnectionAsync(token);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(token);
            // Definition reads, automatic evaluation and explicit record writes share this
            // transaction. Disposal rolls it back if any step fails.
            var result = await action(new Store(connection, transaction, token));
            await transaction.CommitAsync(token); return result;
        }
        catch (SqlException ex) { throw SqlExceptionTranslator.Translate(ex); }
    }
    /// <summary>
    /// Provides habit procedure access within the repository's current connection, transaction and
    /// cancellation scope.
    /// </summary>
    public sealed class Store(SqlConnection connection, SqlTransaction transaction, CancellationToken token)
    {
        /// <summary>
        /// Creates a public habit-procedure command enlisted in the current transaction.
        /// </summary>
        private SqlCommand Command(string name) => new(name, connection, transaction) { CommandType = CommandType.StoredProcedure };
        /// <summary>
        /// Deserializes the procedure's JSON snapshot of trackers and their planner/workout
        /// dependencies.
        /// </summary>
        public async Task<HabitState> LoadAsync()
        {
            using var command = Command("Planning.HabitState");
            return JsonSerializer.Deserialize<HabitState>((string)(await command.ExecuteScalarAsync(token))!, Json)!;
        }
        /// <summary>
        /// Persists or deletes a versioned tracker/template and serializes its definition graph as
        /// JSON.
        /// </summary>
        public async Task SaveBookAsync(SaveHabitBook input, bool delete = false)
        {
            using var command = Command("Planning.SaveHabitBook");
            command.Parameters.AddWithValue("@Id", input.Id);
            command.Parameters.Add("@Month", SqlDbType.Date).Value = (object?)input.Month?.ToDateTime(TimeOnly.MinValue) ?? DBNull.Value;
            command.Parameters.Add("@Title", SqlDbType.NVarChar, 100).Value = input.Title;
            command.Parameters.Add("@TimeZoneId", SqlDbType.NVarChar, 100).Value = input.TimeZoneId;
            // Habit definitions are a versioned JSON graph on the book, while dated records remain
            // separate rows identified by habit GUID.
            command.Parameters.Add("@Definitions", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(input.Definitions, Json);
            command.Parameters.Add("@ExpectedVersion", SqlDbType.Binary, 8).Value = input.ExpectedVersion is null ? DBNull.Value : Convert.FromBase64String(input.ExpectedVersion);
            command.Parameters.AddWithValue("@Delete", delete); await command.ExecuteNonQueryAsync(token);
        }
        /// <summary>
        /// Writes one dated habit value and its automatic fingerprint inside the surrounding habit
        /// transaction.
        /// </summary>
        public async Task SetAsync(Guid bookId, HabitRecord record)
        {
            using var command = Command("Planning.SetHabitRecord");
            command.Parameters.AddWithValue("@BookId", bookId); command.Parameters.AddWithValue("@HabitId", record.HabitId);
            command.Parameters.Add("@Date", SqlDbType.Date).Value = record.Date.ToDateTime(TimeOnly.MinValue);
            command.Parameters.Add("@Value", SqlDbType.NVarChar, 16).Value = (object?)record.Value ?? DBNull.Value;
            command.Parameters.Add("@AutoState", SqlDbType.NVarChar, 80).Value = (object?)record.AutoState ?? DBNull.Value;
            await command.ExecuteNonQueryAsync(token);
        }
    }
}
