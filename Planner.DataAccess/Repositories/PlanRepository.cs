// Planner.DataAccess/Repositories/PlanRepository.cs
// SQL persistence boundary for plan operations. Called by business services; public Planning
// procedures own transactions, ownership checks and database invariants.

using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Contracts.Plans;
using Planner.DataAccess.Infrastructure.Sql;

namespace Planner.DataAccess.Repositories;

/// <summary>
/// Persists timing maps, sibling orders and dated completion paths and opens workouts from daily-plan
/// items.
/// </summary>
public sealed class PlanRepository(IPlannerConnectionFactory connections) : Planner.DataAccess.Abstractions.Repositories.IPlanRepository
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    /// <summary>
    /// Executes a public plan procedure on an owner-scoped connection with consistent timeout and
    /// translated SQL failures.
    /// </summary>
    private async Task<T> Run<T>(string name, Action<SqlCommand> configure, Func<SqlCommand, Task<T>> run, CancellationToken token)
    {
        try
        {
            await using var connection = await connections.OpenConnectionAsync(token);
            using var command = SqlCommandFactory.CreateStoredProcedure(connection, name, 30);
            configure(command); return await run(command);
        }
        catch (SqlException ex) { throw SqlExceptionTranslator.Translate(ex); }
    }
    /// <summary>
    /// Reads timing maps, completion paths and workout links from the plan-state JSON snapshot.
    /// </summary>
    public Task<PlanStateData> GetAsync(CancellationToken token = default) => Run("Planning.GetPlanState", _ => { }, async c =>
    {
        var state=JsonSerializer.Deserialize<PlanStateData>((string)(await c.ExecuteScalarAsync(token))!,Json)!;
        static DateTime? Utc(DateTime? value)=>value is DateTime time?DateTime.SpecifyKind(time,DateTimeKind.Utc):null;
        return state with {
            Completions=state.Completions.Select(x=>x with {CompletedAtUtc=Utc(x.CompletedAtUtc)!.Value}).ToList(),
            Workouts=state.Workouts.Select(x=>x with {FinishedAtUtc=Utc(x.FinishedAtUtc)}).ToList(),
            Sessions=state.Sessions?.Select(x=>x with {FinishedAtUtc=Utc(x.FinishedAtUtc)}).ToList(),
            HistoricalProgress=state.HistoricalProgress?.Select(x=>x with {CompletedAtUtc=Utc(x.CompletedAtUtc)}).ToList()
        };
    },token);
    /// <summary>
    /// Saves minute offsets and sibling orders with both the timing version and source-definition
    /// version.
    /// </summary>
    public Task<int> SaveAsync(PlanTimingData data, string sourceVersion, IReadOnlyList<PlanOrderData> orders, CancellationToken token)
        => Run("Planning.SavePlanTiming", c =>
        {
            c.Parameters.Add("@Kind", SqlDbType.Char, 1).Value = data.Kind;
            c.Parameters.Add("@Id", SqlDbType.Int).Value = data.Id;
            c.Parameters.Add("@ExpectedVersion", SqlDbType.Binary, 8).Value = data.Version is null ? DBNull.Value : Convert.FromBase64String(data.Version);
            c.Parameters.Add("@SourceVersion", SqlDbType.Binary, 8).Value = Convert.FromBase64String(sourceVersion);
            c.Parameters.Add("@Times", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(data.Times, Json);
            c.Parameters.Add("@Orders", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(orders, Json);
        }, c => c.ExecuteNonQueryAsync(token), token);
    /// <summary>
    /// Records or removes completion for the leaf path belonging to one origin date.
    /// </summary>
    public Task<int> CheckAsync(string kind, int id, DateOnly origin, string path, bool selected, CancellationToken token)
        => Run("Planning.CheckPlanItem", c =>
        {
            c.Parameters.Add("@Kind", SqlDbType.Char, 1).Value = kind;
            c.Parameters.Add("@Id", SqlDbType.Int).Value = id;
            c.Parameters.Add("@Origin", SqlDbType.Date).Value = origin.ToDateTime(TimeOnly.MinValue);
            c.Parameters.Add("@Path", SqlDbType.NVarChar, 800).Value = path;
            c.Parameters.Add("@Selected", SqlDbType.Bit).Value = selected;
        }, c => c.ExecuteNonQueryAsync(token), token);
    /// <summary>
    /// Opens or creates the day's gym-routine log through the atomic plan-workout procedure.
    /// </summary>
    public Task<int> OpenWorkoutAsync(int routineId, DateOnly date, string sessionKey, CancellationToken token) => Run("Planning.OpenPlanWorkout", c =>
    {
        c.Parameters.Add("@SessionKey", SqlDbType.NVarChar, 1000).Value = sessionKey;
        c.Parameters.Add("@RoutineId", SqlDbType.Int).Value = routineId;
        c.Parameters.Add("@Date", SqlDbType.Date).Value = date.ToDateTime(TimeOnly.MinValue);
    }, async c => (int)(await c.ExecuteScalarAsync(token))!, token);
    /// <summary>Executes a validated feature command through one owner-scoped SQL transaction.</summary>
    public Task<JsonElement> FeatureAsync(string action,object payload,CancellationToken token) =>
        Run("Planning.PlanFeatures",c=>{
            c.Parameters.Add("@Action",SqlDbType.NVarChar,30).Value=action;
            c.Parameters.Add("@Payload",SqlDbType.NVarChar,-1).Value=JsonSerializer.Serialize(payload,Json);
        },async c=>JsonSerializer.Deserialize<JsonElement>((string)(await c.ExecuteScalarAsync(token))!),token);
}
