// Narrow shared SQL gateway for session validation. It never obtains administrator permissions,
// accepts SQL fragments or provisions a caller-chosen owner. SQL owns expiry and atomic seeding.
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Planner.Identity.Demos;

/// <summary>Persistent lifecycle used by API endpoints and both hosts' cookie validators.</summary>
public interface IDemoSessionStore
{
    Task<DemoSession> StartAsync(Guid creationToken, CancellationToken token);
    Task<DemoSession> RestartAsync(Guid creationToken, Guid previousSession, Guid previousOwner, CancellationToken token);
    Task<DemoSession?> ReadAsync(Guid session, Guid owner, bool activity, CancellationToken token);
    Task EndAsync(Guid session, Guid owner, CancellationToken token);
    Task<bool> CleanupOneAsync(CancellationToken token);
}

/// <summary>Calls only the reviewed, bounded demo procedures under the runtime SQL identity.</summary>
public sealed class DemoSessionStore(IConfiguration configuration, DemoOptions options, TimeProvider clock) : IDemoSessionStore
{
    private async Task<SqlConnection> OpenAsync(CancellationToken token)
    {
        if (!options.Enabled) throw new InvalidOperationException("Demo access is disabled.");
        var connection = new SqlConnection(configuration.GetConnectionString("PlannerDb"));
        try { await connection.OpenAsync(token); return connection; }
        catch { await connection.DisposeAsync(); throw; }
    }

    /// <summary>Retries one form intent against the same atomic seed transaction.</summary>
    public Task<DemoSession> StartAsync(Guid creationToken, CancellationToken token) => ProvisionAsync(creationToken, null, null, token);

    /// <summary>Replaces one visitor planner atomically; a failure leaves the previous one active.</summary>
    public Task<DemoSession> RestartAsync(Guid creationToken, Guid previousSession, Guid previousOwner, CancellationToken token) =>
        ProvisionAsync(creationToken, previousSession, previousOwner, token);

    private async Task<DemoSession> ProvisionAsync(Guid creationToken, Guid? previousSession, Guid? previousOwner, CancellationToken token)
    {
        if (creationToken == Guid.Empty) throw new ArgumentException("A demo start token is required.");
        await using var connection = await OpenAsync(token);
        await using var command = new SqlCommand("Planning.StartDemo", connection) { CommandType = CommandType.StoredProcedure };
        var sample = DemoSamplePlanner.Create(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(options.TimeZoneId));
        command.Parameters.Add("@CreationToken", SqlDbType.UniqueIdentifier).Value = creationToken;
        command.Parameters.Add("@Today", SqlDbType.Date).Value = sample.Today.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@TimeZoneId", SqlDbType.NVarChar, 100).Value = sample.TimeZoneId;
        command.Parameters.Add("@SampleJson", SqlDbType.NVarChar, -1).Value = sample.ToJson();
        command.Parameters.Add("@PreviousId", SqlDbType.UniqueIdentifier).Value = (object?)previousSession ?? DBNull.Value;
        command.Parameters.Add("@PreviousOwnerId", SqlDbType.UniqueIdentifier).Value = (object?)previousOwner ?? DBNull.Value;
        command.Parameters.Add("@IdleMinutes", SqlDbType.Int).Value = options.IdleMinutes;
        command.Parameters.Add("@LifetimeMinutes", SqlDbType.Int).Value = options.LifetimeMinutes;
        command.Parameters.Add("@MaximumSessions", SqlDbType.Int).Value = options.MaximumSessions;
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? Read(reader) : throw new InvalidOperationException("Demo provisioning returned no session.");
    }

    /// <summary>Reads or records real visitor activity without reviving an expired session.</summary>
    public Task<DemoSession?> ReadAsync(Guid session, Guid owner, bool activity, CancellationToken token) =>
        SessionAsync(session, owner, activity ? "Touch" : "Read", token);

    /// <summary>Revokes access immediately; the cleanup worker removes owned content afterwards.</summary>
    public async Task EndAsync(Guid session, Guid owner, CancellationToken token) =>
        _ = await SessionAsync(session, owner, "End", token);

    private async Task<DemoSession?> SessionAsync(Guid session, Guid owner, string action, CancellationToken token)
    {
        await using var connection = await OpenAsync(token);
        await using var command = new SqlCommand("PlanningInternal.DemoSession", connection) { CommandType = CommandType.StoredProcedure };
        command.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = session;
        command.Parameters.Add("@OwnerId", SqlDbType.UniqueIdentifier).Value = owner;
        command.Parameters.Add("@Action", SqlDbType.VarChar, 10).Value = action;
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? Read(reader) : null;
    }

    /// <summary>Deletes one expired/ended planner atomically, retaining its revocation tombstone.</summary>
    public async Task<bool> CleanupOneAsync(CancellationToken token)
    {
        await using var connection = await OpenAsync(token);
        await using var command = new SqlCommand("Planning.CleanupDemo", connection) { CommandType = CommandType.StoredProcedure };
        return Convert.ToInt32(await command.ExecuteScalarAsync(token)) == 1;
    }

    private static DemoSession Read(SqlDataReader reader) => new(reader.GetGuid(0), reader.GetGuid(1),
        Utc(reader.GetDateTime(2)), Utc(reader.GetDateTime(3)), Utc(reader.GetDateTime(4)), reader.GetInt32(5), reader.GetString(6));
    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
