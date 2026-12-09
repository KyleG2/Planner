// Pins or disables exactly two copy-only rehearsal logins. It can never enable a login.
using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Planner.Deployment;
using Planner.Rehearsal;

try
{
    if (args.Length != 2 || args[0] is not ("pin" or "disable")) throw new SafeError("Supply a guard action and app copy.");
    var match = Regex.Match(args[1], @"^Planner_Rehearsal_(20[0-9]{6}_[0-9]{6})_AppTest$", RegexOptions.CultureInvariant);
    if (!match.Success) throw new SafeError("The application rehearsal database name is invalid.");
    var target = args[1];
    var web = "PlannerRehearsalWeb_" + match.Groups[1].Value;
    var api = "PlannerRehearsalApi_" + match.Groups[1].Value;
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION")
        ?? throw new SafeError("The private SQL administrator connection is not configured.");
    var settings = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (OperatingSystem.IsWindows())
    {
        if (!settings.IntegratedSecurity || !Regex.IsMatch(settings.DataSource,
                @"^\(localdb\)\\PlannerRehearsalFixture_20[0-9]{6}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new SafeError("Windows checks require a dedicated synthetic LocalDB instance.");
    }
    else if (settings.IntegratedSecurity || !string.Equals(settings.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase)
        || settings.TrustServerCertificate || settings.Encrypt == SqlConnectionEncryptOption.Optional)
        throw new SafeError("The guard requires the reviewed encrypted local SQL connection.");
    await using var connection = new SqlConnection(settings.ConnectionString);
    await connection.OpenAsync();
    if (args[0] == "pin")
    {
        await TestLoginScope.CheckAsync(connection, target, web, api);
        await connection.ChangeDatabaseAsync(target);
        await SchemaSecurity.CheckAsync(connection);
        await AppAccessAudit.CheckAsync(connection, (web, api));
        await connection.ChangeDatabaseAsync("master");
        var webSid = await LoginSid(connection, web);
        var apiSid = await LoginSid(connection, api);
        Console.WriteLine(JsonSerializer.Serialize(new {
            webSidSha256 = Convert.ToHexString(SHA256.HashData(webSid)).ToLowerInvariant(),
            apiSidSha256 = Convert.ToHexString(SHA256.HashData(apiSid)).ToLowerInvariant()
        }));
    }
    else
    {
        var webHash = ExpectedHash("PLANNER_REHEARSAL_WEB_SID_SHA256");
        var apiHash = ExpectedHash("PLANNER_REHEARSAL_API_SID_SHA256");
        var incomplete = false;
        var pinned = new List<byte[]>();
        foreach (var (name, expected) in new[] { (web, webHash), (api, apiHash) })
        {
            try
            {
                var sid = await LoginSid(connection, name);
                if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(sid), expected))
                { incomplete = true; continue; }
                using var disable = connection.CreateCommand();
                disable.CommandText = "ALTER LOGIN [" + name + "] DISABLE"; // fixed-format generated name
                await disable.ExecuteNonQueryAsync();
                using var check = connection.CreateCommand();
                check.CommandText = "SELECT COUNT(*) FROM sys.server_principals WHERE name=@name AND sid=@sid AND type='S' AND is_disabled=1";
                check.Parameters.AddWithValue("@name", name);
                check.Parameters.Add("@sid", SqlDbType.VarBinary, 85).Value = sid;
                if (Convert.ToInt32(await check.ExecuteScalarAsync()) != 1) { incomplete = true; continue; }
                pinned.Add(sid);
            }
            catch (SqlException) { incomplete = true; }
            catch (SafeError) { incomplete = true; }
        }
        foreach (var sid in pinned)
        {
            using var sessions = connection.CreateCommand();
            sessions.CommandText = "SELECT COUNT(*) FROM sys.dm_exec_sessions WHERE is_user_process=1 AND original_security_id=@sid";
            sessions.Parameters.Add("@sid", SqlDbType.VarBinary, 85).Value = sid;
            if (Convert.ToInt32(await sessions.ExecuteScalarAsync()) != 0) incomplete = true;
        }
        if (incomplete || pinned.Count != 2)
            throw new SafeError("Rehearsal login shutdown needs attention; no other login was changed.");
        Console.WriteLine("Both pinned rehearsal SQL logins are disabled and have no active sessions.");
    }
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        SafeError safe => safe.Message,
        RehearsalAuditFailure or RehearsalScopeFailure => "Rehearsal login or copy isolation needs review; nothing was changed.",
        SqlException sql => $"Rehearsal login guard failed (SQL {sql.Number}); retain all files and investigate.",
        _ => "Rehearsal login guard failed; retain all files and investigate."
    });
    Environment.ExitCode = 1;
}

static async Task<byte[]> LoginSid(SqlConnection connection, string name)
{
    using var command = connection.CreateCommand();
    command.CommandText = "SELECT sid FROM sys.server_principals WHERE name=@name AND type='S'";
    command.Parameters.AddWithValue("@name", name);
    var value = await command.ExecuteScalarAsync();
    return value is byte[] sid && sid.Length is > 0 and <= 85 ? sid : throw new SafeError("A rehearsal SQL login is missing or changed.");
}
static byte[] ExpectedHash(string variable)
{
    var value = Environment.GetEnvironmentVariable(variable);
    if (value is null || !Regex.IsMatch(value, @"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant))
        throw new SafeError("A pinned rehearsal login identity is unavailable.");
    return Convert.FromHexString(value);
}
sealed class SafeError(string message) : Exception(message);
