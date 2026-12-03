// Planner.DataAccess/Repositories/CardioRepository.cs
// SQL persistence boundary for cardio operations. Called by business services; public Planning
// procedures own transactions, ownership checks and database invariants.

using System.Data;
using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Contracts.Workouts;
using Planner.DataAccess.Infrastructure.Sql;

namespace Planner.DataAccess.Repositories;

/// <summary>
/// Calls public cardio procedures and maps sessions, search results and concurrency versions.
/// </summary>
public sealed class CardioRepository(IPlannerConnectionFactory factory)
{
    /// <summary>
    /// Sends a get/create/save/delete command with typed optional parameters and maps the resulting
    /// session when present.
    /// </summary>
    public async Task<CardioSession?> ActionAsync(string action, int? id, Guid? creationToken, string? activity, string? zone,
        DateOnly? date, SaveCardio? input, DateTime? started, byte[]? version, CancellationToken token)
    {
        try
        {
        await using var connection = await factory.OpenConnectionAsync(token);
        using var command = new SqlCommand("Planning.CardioSession", connection) { CommandType = CommandType.StoredProcedure };
        // Adds a typed optional cardio parameter, converting absent values to database null.
        void Add(string name, SqlDbType type, object? value, int size = 0) { var p = command.Parameters.Add(name, type, size); p.Value = value ?? DBNull.Value; }
        Add("@Action", SqlDbType.NVarChar, action, 10); Add("@Id", SqlDbType.Int, id); Add("@CreationToken", SqlDbType.UniqueIdentifier, creationToken);
        Add("@Activity", SqlDbType.NVarChar, input?.Activity ?? activity, 75); Add("@Title", SqlDbType.NVarChar, input?.Title, 150);
        Add("@TimeZoneId", SqlDbType.NVarChar, zone, 100); Add("@LocalDate", SqlDbType.Date, date?.ToDateTime(TimeOnly.MinValue));
        Add("@StartedAtUtc", SqlDbType.DateTime2, started); Add("@DurationSeconds", SqlDbType.Int, input?.DurationSeconds);
        var distance = command.Parameters.Add("@DistanceKm", SqlDbType.Decimal); distance.Precision = 9; distance.Scale = 3; distance.Value = (object?)input?.DistanceKm ?? DBNull.Value;
        Add("@Notes", SqlDbType.NVarChar, input?.Notes, 500); Add("@ExpectedVersion", SqlDbType.Binary, version, 8);
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? Read(reader) : null;
    
        }
        catch (SqlException exception) { throw SqlExceptionTranslator.Translate(exception); }
    }
    /// <summary>
    /// Reads paging metadata, matching cardio sessions and the activity filter choices from
    /// successive result sets.
    /// </summary>
    public async Task<CardioSearch> SearchAsync(string? activity, int? page, CancellationToken token)
    {
        try
        {
        await using var connection = await factory.OpenConnectionAsync(token);
        using var command = new SqlCommand("Planning.SearchCardio", connection) { CommandType = CommandType.StoredProcedure };
        command.Parameters.Add("@Activity", SqlDbType.NVarChar, 75).Value = (object?)activity ?? DBNull.Value;
        command.Parameters.Add("@Page", SqlDbType.Int).Value = (object?)page ?? DBNull.Value;
        await using var reader = await command.ExecuteReaderAsync(token); await reader.ReadAsync(token);
        var total = reader.GetInt32(0); var number = reader.GetInt32(1); var pages = reader.GetInt32(2);
        await reader.NextResultAsync(token); var activities = new List<string>(); while (await reader.ReadAsync(token)) activities.Add(reader.GetString(0));
        await reader.NextResultAsync(token); var items = new List<CardioSession>(); while (await reader.ReadAsync(token)) items.Add(Read(reader));
        return new(items, activities, total, number, pages);
    
        }
        catch (SqlException exception) { throw SqlExceptionTranslator.Translate(exception); }
    }
    /// <summary>
    /// Maps a session row and restores UTC timestamp kinds and Base64 version representation.
    /// </summary>
    private static CardioSession Read(SqlDataReader r)
    {
        // Reads a required named session column using its declared CLR type.
        T Get<T>(string name) => r.GetFieldValue<T>(r.GetOrdinal(name));
        // Reads an optional value-type session column without confusing database null with its
        // default value.
        T? Nullable<T>(string name) where T : struct => r.IsDBNull(r.GetOrdinal(name)) ? null : Get<T>(name);
        // Marks a SQL timestamp as UTC before it is serialized or converted to a local clock.
        DateTime Utc(string name) => DateTime.SpecifyKind(Get<DateTime>(name), DateTimeKind.Utc);
        return new(Get<int>("Id"), Get<string>("Activity"), Get<string>("Title"), Utc("CreatedOnUtc"), Get<string>("TimeZoneId"),
            DateOnly.FromDateTime(Get<DateTime>("LocalDate")), Utc("StartedAtUtc"), Nullable<int>("DurationSeconds"), Nullable<decimal>("DistanceKm"),
            r.IsDBNull(r.GetOrdinal("Notes")) ? null : Get<string>("Notes"), Convert.ToBase64String(Get<byte[]>("Version")), Utc("LocksAtUtc"), Utc("ServerNowUtc"));
    }
}
