// Planner.DataAccess/Repositories/WorkoutRepository.cs
// SQL persistence boundary for workout operations. Called by business services; public Planning
// procedures own transactions, ownership checks and database invariants.

using System.Data;
using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Workouts;
using Planner.DataAccess.Infrastructure.Sql;

namespace Planner.DataAccess.Repositories;

/// <summary>
/// Persists strength-log snapshots and reconstructs workout and comparison results from the public
/// SQL procedures.
/// </summary>
public sealed class WorkoutRepository(IPlannerConnectionFactory connectionFactory) : IWorkoutRepository
{
    /// <summary>
    /// Runs a configured public workout procedure on an owner-scoped connection and translates
    /// provider exceptions.
    /// </summary>
    private async Task<T> Execute<T>(string procedure, Action<SqlCommand> configure, Func<SqlCommand, Task<T>> run, CancellationToken token)
    {
        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(token);
            using var command = SqlCommandFactory.CreateStoredProcedure(connection, procedure, 30);
            configure(command);
            return await run(command);
        }
        catch (SqlException exception) { throw SqlExceptionTranslator.Translate(exception); }
    }
    /// <summary>
    /// Restores the UTC kind of a required SQL timestamp, which SQL datetime values do not carry
    /// themselves.
    /// </summary>
    private static DateTime Utc(SqlDataReader r, string name) => DateTime.SpecifyKind(r.GetDateTime(r.GetOrdinal(name)), DateTimeKind.Utc);
    /// <summary>
    /// Reads an optional UTC timestamp while preserving an absent finish as null.
    /// </summary>
    private static DateTime? NullableUtc(SqlDataReader r, string name) => r.IsDBNull(r.GetOrdinal(name)) ? null : Utc(r, name);
    /// <summary>
    /// Reads an optional textual workout column, preserving a missing routine association.
    /// </summary>
    private static string? NullableString(SqlDataReader r, string name) => r.IsDBNull(r.GetOrdinal(name)) ? null : r.GetString(r.GetOrdinal(name));
    /// <summary>
    /// Reads an optional integer workout column, preserving a missing routine identity.
    /// </summary>
    private static int? NullableInt(SqlDataReader r, string name) => r.IsDBNull(r.GetOrdinal(name)) ? null : r.GetInt32(r.GetOrdinal(name));
    /// <summary>
    /// Maps a history/search row with UTC timestamps and finalized/read-only flags.
    /// </summary>
    private static WorkoutSummaryData Summary(SqlDataReader r) => new(r.GetInt32(r.GetOrdinal("Id")), r.GetString(r.GetOrdinal("Title")),
        DateOnly.FromDateTime(r.GetDateTime(r.GetOrdinal("LocalDate"))), Utc(r, "CreatedOnUtc"), Utc(r, "StartedAtUtc"), NullableUtc(r, "FinishedAtUtc"),
        NullableString(r, "LinkedRoutineName"), r.GetBoolean(r.GetOrdinal("IsLocked")), r.GetBoolean(r.GetOrdinal("IsFinalized")));
    /// <summary>
    /// Maps an exercise-entry header; its sets are attached from a separate result set.
    /// </summary>
    private static WorkoutItemData Item(SqlDataReader r) => new(r.GetGuid(r.GetOrdinal("Id")), r.GetInt32(r.GetOrdinal("ExerciseId")),
        r.GetString(r.GetOrdinal("ExerciseName")), r.GetInt32(r.GetOrdinal("Position")), r.GetByte(r.GetOrdinal("SetCount")), r.GetBoolean(r.GetOrdinal("AllowDropsets")), [], r.GetInt32(r.GetOrdinal("RestSeconds")));
    /// <summary>
    /// Maps one numbered exercise set with repetitions and kilogram weight.
    /// </summary>
    private static WorkoutSetData Set(SqlDataReader r) => new(r.GetByte(r.GetOrdinal("SetNumber")), r.GetInt32(r.GetOrdinal("Reps")), r.GetDecimal(r.GetOrdinal("Weight")));

    /// <summary>
    /// Deletes a workout and its owned sets only when the expected rowversion still matches.
    /// </summary>
    public async Task DeleteAsync(int id, byte[] expectedVersion, CancellationToken cancellationToken = default)
        => await Execute("Planning.DeleteWorkout", command =>
        {
            command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
            command.Parameters.Add("@ExpectedVersion", SqlDbType.Binary, 8).Value = expectedVersion;
        }, command => command.ExecuteNonQueryAsync(cancellationToken), cancellationToken);

    /// <summary>
    /// Reads catalogue exercises and gym-routine choices from the options procedure's two result
    /// sets.
    /// </summary>
    public Task<WorkoutOptionsData> GetOptionsAsync(CancellationToken cancellationToken = default) => Execute("Planning.GetWorkoutOptions", _ => { }, async command =>
    {
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var exercises = await reader.ReadRowsAsync(r => new ExerciseOptionData(r.GetInt32(0), r.GetString(1)), cancellationToken);
        await reader.RequireNextResultAsync(cancellationToken);
        var routines = await reader.ReadRowsAsync(r => new WorkoutRoutineOptionData(r.GetInt32(0), r.GetString(1), r.GetBoolean(2)), cancellationToken);
        return new WorkoutOptionsData(exercises, routines);
    }, cancellationToken);

    /// <summary>
    /// Calls the catalogue procedure and returns the created or case-insensitively resolved exercise
    /// identity.
    /// </summary>
    public Task<int> CreateExerciseAsync(string name, CancellationToken cancellationToken = default) => Execute("Planning.CreateExercise", command =>
    {
        command.AddNVarChar("@Name", 150, name);
        command.Parameters.Add("@Id", SqlDbType.Int).Direction = ParameterDirection.Output;
    }, async command => { await command.ExecuteNonQueryAsync(cancellationToken); return (int)command.Parameters["@Id"].Value; }, cancellationToken);

    /// <summary>
    /// Submits an idempotent creation token and optional template, returning the ID and five-set-cap
    /// notice.
    /// </summary>
    public Task<CreatedWorkoutData> CreateAsync(Guid token, string timeZoneId, DateOnly localDate, int? routineId, int? workoutId, CancellationToken cancellationToken = default)
        => Execute("Planning.CreateWorkout", command =>
        {
            command.Parameters.Add("@CreationToken", SqlDbType.UniqueIdentifier).Value = token;
            command.AddNVarChar("@TimeZoneId", 100, timeZoneId);
            command.Parameters.Add("@LocalDate", SqlDbType.Date).Value = localDate.ToDateTime(TimeOnly.MinValue);
            command.AddNullableInt("@SourceRoutineId", routineId); command.AddNullableInt("@SourceWorkoutId", workoutId);
            command.Parameters.Add("@Id", SqlDbType.Int).Direction = ParameterDirection.Output;
            command.Parameters.Add("@TemplateCapped", SqlDbType.Bit).Direction = ParameterDirection.Output;
        }, async command => { await command.ExecuteNonQueryAsync(cancellationToken); return new CreatedWorkoutData((int)command.Parameters["@Id"].Value, (bool)command.Parameters["@TemplateCapped"].Value); }, cancellationToken);

    /// <summary>
    /// Reconstructs a workout from header, exercise and set result sets; the procedure can clean up
    /// an expired draft.
    /// </summary>
    public Task<WorkoutData> GetAsync(int id, CancellationToken cancellationToken = default) => Execute("Planning.GetWorkout", command => command.Parameters.Add("@Id", SqlDbType.Int).Value = id, async command =>
    {
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new InvalidDataException("No workout was returned.");
        var header = new WorkoutHeaderData(reader.GetInt32(0), reader.GetString(1), Utc(reader, "CreatedOnUtc"), reader.GetString(3), DateOnly.FromDateTime(reader.GetDateTime(4)),
            Utc(reader, "StartedAtUtc"), NullableUtc(reader, "FinishedAtUtc"), NullableInt(reader, "LinkedRoutineId"), NullableString(reader, "LinkedRoutineName"),
            reader.GetBoolean(9), Convert.ToBase64String((byte[])reader[10]), Utc(reader, "LocksAtUtc"), reader.GetBoolean(12), Utc(reader, "ServerNowUtc"), reader.GetBoolean(14));
        await reader.RequireNextResultAsync(cancellationToken);
        var items = await reader.ReadRowsAsync(Item, cancellationToken);
        await reader.RequireNextResultAsync(cancellationToken);
        var sets = await reader.ReadRowsAsync(r => (Id: r.GetGuid(0), Value: Set(r)), cancellationToken);
        // Join sets by stable workout-item GUID, not exercise ID: the same exercise can occur more
        // than once in a log.
        var grouped = sets.ToLookup(s => s.Id, s => s.Value);
        return new WorkoutData(header, items.Select(i => i with { Sets = grouped[i.Id].OrderBy(s => s.SetNumber).ToArray() }).ToArray());
    }, cancellationToken);

    /// <summary>
    /// Sends the full workout as typed item/set tables and returns the acknowledged Base64
    /// rowversion.
    /// </summary>
    public Task<string> SaveAsync(int id, WorkoutSaveData workout, CancellationToken cancellationToken = default) => Execute("Planning.SaveWorkout", command =>
    {
        command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
        command.Parameters.Add("@ExpectedVersion", SqlDbType.Binary, 8).Value = workout.ExpectedVersion;
        command.AddNVarChar("@Title", 150, workout.Title); command.AddNullableInt("@LinkedRoutineId", workout.LinkedRoutineId);
        command.Parameters.Add("@StartedAtUtc", SqlDbType.DateTime2).Value = workout.StartedAtUtc;
        command.Parameters.Add("@FinishedAtUtc", SqlDbType.DateTime2).Value = (object?)workout.FinishedAtUtc ?? DBNull.Value;
        command.Parameters.Add("@Finalize", SqlDbType.Bit).Value = workout.Finalize;
        // Table-valued parameter column order and CLR types must match Planning.WorkoutItemList and
        // Planning.WorkoutSetList in PlannerDb.
        var items = new DataTable(); items.Columns.Add("Id", typeof(Guid)); items.Columns.Add("ExerciseId", typeof(int)); items.Columns.Add("Position", typeof(int)); items.Columns.Add("SetCount", typeof(byte)); items.Columns.Add("AllowDropsets", typeof(bool)); items.Columns.Add("RestSeconds", typeof(int));
        var sets = new DataTable(); sets.Columns.Add("ItemId", typeof(Guid)); sets.Columns.Add("SetNumber", typeof(byte)); sets.Columns.Add("Reps", typeof(int)); sets.Columns.Add("Weight", typeof(decimal));
        foreach (var item in workout.Items)
        {
            items.Rows.Add(item.Id, item.ExerciseId, item.Position, (byte)item.SetCount, item.AllowDropsets, item.RestSeconds);
            foreach (var set in item.Sets) sets.Rows.Add(item.Id, (byte)set.SetNumber, set.Reps, set.Weight);
        }
        command.Parameters.Add(new SqlParameter("@Items", SqlDbType.Structured) { TypeName = "Planning.WorkoutItemList", Value = items });
        command.Parameters.Add(new SqlParameter("@Sets", SqlDbType.Structured) { TypeName = "Planning.WorkoutSetList", Value = sets });
    }, async command => Convert.ToBase64String((byte[])(await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidDataException("No workout version was returned."))), cancellationToken);

    /// <summary>
    /// Reads total count and one ten-workout page from the search procedure.
    /// </summary>
    public Task<WorkoutSearchData> SearchAsync(string? name, int page, CancellationToken cancellationToken = default) => Execute("Planning.SearchWorkouts", command =>
    {
        command.AddNullableNVarChar("@Name", 150, name); command.Parameters.Add("@Page", SqlDbType.Int).Value = page;
    }, async command =>
    {
        await using var reader = await command.ExecuteReaderAsync(cancellationToken); await reader.ReadAsync(cancellationToken);
        var total = reader.GetInt32(0); await reader.RequireNextResultAsync(cancellationToken);
        return new WorkoutSearchData(await reader.ReadRowsAsync(Summary, cancellationToken), total, page, 10);
    }, cancellationToken);

    /// <summary>
    /// Reconstructs comparison rows from exercise, workout, item and set results, keeping repeated
    /// exercise entries separate.
    /// </summary>
    public Task<WorkoutHistoryData> HistoryAsync(IReadOnlyList<int> exercises, int? routineId, int? page, CancellationToken cancellationToken = default) => Execute("Planning.GetWorkoutHistory", command =>
    {
        var ids = new DataTable(); ids.Columns.Add("Id", typeof(int)); foreach (var id in exercises) ids.Rows.Add(id);
        command.Parameters.Add(new SqlParameter("@ExerciseIds", SqlDbType.Structured) { TypeName = "Planning.IdList", Value = ids });
        command.AddNullableInt("@RoutineId", routineId); command.AddNullableInt("@Page", page);
    }, async command =>
    {
        await using var reader = await command.ExecuteReaderAsync(cancellationToken); await reader.ReadAsync(cancellationToken);
        var total = reader.GetInt32(0); var number = reader.GetInt32(1); var size = reader.GetInt32(2); var pages = reader.GetInt32(3);
        await reader.RequireNextResultAsync(cancellationToken);
        var columns = await reader.ReadRowsAsync(r => new ExerciseOptionData(r.GetInt32(0), r.GetString(1)), cancellationToken);
        await reader.RequireNextResultAsync(cancellationToken); var workouts = await reader.ReadRowsAsync(Summary, cancellationToken);
        await reader.RequireNextResultAsync(cancellationToken); var items = await reader.ReadRowsAsync(r => (WorkoutId: r.GetInt32(0), Value: Item(r)), cancellationToken);
        await reader.RequireNextResultAsync(cancellationToken); var sets = await reader.ReadRowsAsync(r => (WorkoutId: r.GetInt32(0), ItemId: r.GetGuid(1), Value: Set(r)), cancellationToken);
        // History joins need both workout and item identity so repeated exercise entries and
        // different sessions keep their own sets.
        var grouped = sets.ToLookup(s => (s.WorkoutId, s.ItemId), s => s.Value);
        var rows = workouts.Select(w => new WorkoutHistoryRowData(w, items.Where(i => i.WorkoutId == w.Id).Select(i => i.Value with { Sets = grouped[(w.Id, i.Value.Id)].OrderBy(s => s.SetNumber).ToArray() }).ToArray())).ToArray();
        return new WorkoutHistoryData(columns, rows, total, number, size, pages);
    }, cancellationToken);
}
