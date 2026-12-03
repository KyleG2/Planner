// Planner.DataAccess/Repositories/PlannerEntryRepository.cs
// SQL persistence boundary for planner entry operations. Called by business services; public Planning
// procedures own transactions, ownership checks and database invariants.

using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Entries;
using Planner.DataAccess.Infrastructure.Sql;

namespace Planner.DataAccess.Repositories;

/// <summary>
/// Reads entry snapshots and persists definitions or dated actions through the public planning
/// procedures.
/// </summary>
public sealed class PlannerEntryRepository(IPlannerConnectionFactory connections) : IPlannerEntryRepository
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    /// <summary>
    /// Opens an owner-scoped connection, configures a public procedure and translates SQL failures at
    /// the DAL boundary.
    /// </summary>
    private async Task<T> Execute<T>(string name, Action<SqlCommand> configure, Func<SqlCommand, Task<T>> run, CancellationToken token)
    {
        try
        {
            await using var connection = await connections.OpenConnectionAsync(token);
            using var command = SqlCommandFactory.CreateStoredProcedure(connection, name, 30);
            configure(command);
            return await run(command);
        }
        catch (SqlException ex) { throw SqlExceptionTranslator.Translate(ex); }
    }
    /// <summary>
    /// Reads the procedure's JSON entry/calendar snapshot; the procedure also prunes obsolete
    /// occurrence progress.
    /// </summary>
    public Task<PlannerEntrySnapshot> GetAsync(int? id, CancellationToken token = default) => Execute("Planning.GetPlannerData",
        command => command.Parameters.Add("@Id", SqlDbType.Int).Value = (object?)id ?? DBNull.Value,
        async command =>
        {
            var json = (string)(await command.ExecuteScalarAsync(token) ?? throw new InvalidDataException("No planner data returned."));
            var data = JsonSerializer.Deserialize<PlannerEntrySnapshot>(json, Json) ?? throw new InvalidDataException("Invalid planner data.");
            // SQL JSON date strings do not carry a CLR DateTime kind. Restore UTC before serializing
            // or comparing these server timestamps.
            foreach (var entry in data.Entries)
            {
                entry.CreatedOnUtc = DateTime.SpecifyKind(entry.CreatedOnUtc, DateTimeKind.Utc);
                entry.ModifiedOnUtc = DateTime.SpecifyKind(entry.ModifiedOnUtc, DateTimeKind.Utc);
                if (entry.CompletedAtUtc is DateTime completed) entry.CompletedAtUtc = DateTime.SpecifyKind(completed, DateTimeKind.Utc);
            }
            return data;
        }, token);
    /// <summary>
    /// Serializes a definition and submits creation and concurrency tokens, returning the created or
    /// updated entry ID.
    /// </summary>
    public Task<int> SaveAsync(int? id, Guid creationToken, byte[]? version, byte[] calendarVersion, EntryDefinition definition, CancellationToken token = default)
        => Execute("Planning.SavePlannerEntry", command =>
        {
            command.Parameters.Add("@Id", SqlDbType.Int).Value = (object?)id ?? DBNull.Value;
            command.Parameters["@Id"].Direction = ParameterDirection.InputOutput;
            command.Parameters.Add("@CreationToken", SqlDbType.UniqueIdentifier).Value = creationToken;
            command.Parameters.Add("@ExpectedVersion", SqlDbType.Binary, 8).Value = (object?)version ?? DBNull.Value;
            command.Parameters.Add("@CalendarVersion", SqlDbType.Binary, 8).Value = calendarVersion;
            command.Parameters.Add("@Definition", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(definition, Json);
        }, async command => { await command.ExecuteNonQueryAsync(token); return (int)command.Parameters["@Id"].Value; }, token);
    /// <summary>
    /// Calls the entry-action procedure with entry/calendar versions and any selected occurrence or
    /// checklist item.
    /// </summary>
    public async Task ActionAsync(int id, EntryActionData action, CancellationToken token = default)
        => await Execute("Planning.ApplyPlannerEntryAction", command =>
        {
            command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
            command.Parameters.Add("@ExpectedVersion", SqlDbType.Binary, 8).Value = action.ExpectedVersion;
            command.Parameters.Add("@CalendarVersion", SqlDbType.Binary, 8).Value = action.CalendarVersion;
            command.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = action.Action;
            command.Parameters.Add("@Date", SqlDbType.Date).Value = action.Date is DateOnly date ? date.ToDateTime(TimeOnly.MinValue) : DBNull.Value;
            command.Parameters.Add("@ItemId", SqlDbType.UniqueIdentifier).Value = (object?)action.ItemId ?? DBNull.Value;
            command.Parameters.Add("@Selected", SqlDbType.Bit).Value = (object?)action.Selected ?? DBNull.Value;
        }, command => command.ExecuteNonQueryAsync(token), token);
}
