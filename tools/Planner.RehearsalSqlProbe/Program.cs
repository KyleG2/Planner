// Briefly tests dedicated SQL credentials, then disables them. Linux requires a preinstalled
// reboot guard and active expiry timer; a root wrapper must verify both units before invoking it.
using System.Data;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Planner.Deployment;
using Planner.Rehearsal;

try
{
    if (args.Length != 1) throw new SafeError("Supply a separate application rehearsal copy.");
    var match = Regex.Match(args[0], @"^Planner_Rehearsal_(20[0-9]{6}_[0-9]{6})_AppTest$", RegexOptions.CultureInvariant);
    if (!match.Success) throw new SafeError("The application rehearsal database name is invalid.");
    var target = args[0]; var stamp = match.Groups[1].Value;
    var web = "PlannerRehearsalWeb_" + stamp; var api = "PlannerRehearsalApi_" + stamp;
    var webPassword = Password("PLANNER_REHEARSAL_WEB_PASSWORD"); var apiPassword = Password("PLANNER_REHEARSAL_API_PASSWORD");
    var webHash = ExpectedHash("PLANNER_REHEARSAL_WEB_SID_SHA256"); var apiHash = ExpectedHash("PLANNER_REHEARSAL_API_SID_SHA256");
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION") ?? throw new SafeError("The private SQL administrator connection is not configured.");
    var settings = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (OperatingSystem.IsWindows())
    {
        if (!settings.IntegratedSecurity || !Regex.IsMatch(settings.DataSource,
                @"^\(localdb\)\\PlannerRehearsalFixture_20[0-9]{6}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new SafeError("Windows checks require a dedicated synthetic LocalDB instance.");
    }
    else
    {
        if (settings.IntegratedSecurity || !string.Equals(settings.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase)
            || settings.TrustServerCertificate || settings.Encrypt == SqlConnectionEncryptOption.Optional)
            throw new SafeError("The probe requires the reviewed encrypted local SQL connection.");
        if (!await Systemd("is-enabled", "planner-rehearsal-guard-" + stamp + ".service") ||
            !await Systemd("is-active", "planner-rehearsal-probe-expire-" + stamp + ".timer"))
            throw new SafeError("The rehearsal reboot guard or expiry timer is not ready.");
    }
    await using var admin = new SqlConnection(settings.ConnectionString);
    await admin.OpenAsync();
    await TestLoginScope.CheckAsync(admin, target, web, api);
    await admin.ChangeDatabaseAsync(target);
    await SchemaSecurity.CheckAsync(admin);
    await AppAccessAudit.CheckAsync(admin, (web, api));
    await admin.ChangeDatabaseAsync("master");
    await VerifySid(admin, web, webHash); await VerifySid(admin, api, apiHash);
    if (!OperatingSystem.IsWindows())
    {
        using var databases = admin.CreateCommand();
        databases.CommandText = "SELECT COUNT(*) FROM sys.databases WHERE name IN (N'PlannerDb',N'Planner_Demo') AND state_desc=N'ONLINE'";
        if (Convert.ToInt32(await databases.ExecuteScalarAsync()) != 2)
            throw new SafeError("The personal or demo database is unavailable for the denial check.");
    }
    var attempted = false;
    try
    {
        attempted = true;
        await using (var transaction = (SqlTransaction)await admin.BeginTransactionAsync())
        {
            try
            {
                using var enable = admin.CreateCommand(); enable.Transaction = transaction;
                enable.CommandText = "ALTER LOGIN [" + web + "] ENABLE; ALTER LOGIN [" + api + "] ENABLE;";
                await enable.ExecuteNonQueryAsync();
                await transaction.CommitAsync();
            }
            catch { try { await transaction.RollbackAsync(); } catch { } throw; }
        }
        if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("PLANNER_SYNTHETIC_FAIL_AFTER_ENABLE") == "1")
            throw new SafeError("Synthetic failure injected after enabling.");
        foreach (var (login, password) in new[] { (web, webPassword), (api, apiPassword) })
        {
            if (OperatingSystem.IsWindows())
            {
                using (var impersonate = admin.CreateCommand())
                { impersonate.CommandText = "EXECUTE AS LOGIN=N'" + login + "'"; await impersonate.ExecuteNonQueryAsync(); }
                try
                {
                    using var probe = admin.CreateCommand();
                    probe.CommandText = "SELECT HAS_DBACCESS(@database)";
                    probe.Parameters.AddWithValue("@database", target);
                    if (Convert.ToInt32(await probe.ExecuteScalarAsync()) != 1) throw new SafeError("The synthetic rehearsal access check failed.");
                }
                finally { using var revert = admin.CreateCommand(); revert.CommandText = "REVERT"; await revert.ExecuteNonQueryAsync(); }
            }
            else
            {
                var test = new SqlConnectionStringBuilder(settings.ConnectionString) { InitialCatalog = target, UserID = login, Password = password, Pooling = false };
                await using (var connection = new SqlConnection(test.ConnectionString))
                {
                    await connection.OpenAsync();
                    using var command = connection.CreateCommand();
                    command.CommandText = "EXEC sys.sp_set_session_context @key=N'PlannerOwnerId',@value=NULL; SELECT DB_NAME(),ORIGINAL_LOGIN(),(SELECT COUNT_BIG(*) FROM [Planning].[Routines]);";
                    await using var reader = await command.ExecuteReaderAsync();
                    if (!await reader.ReadAsync() || reader.GetString(0) != target || reader.GetString(1) != login || reader.GetInt64(2) != 0)
                        throw new SafeError("The rehearsal SQL authentication or owner isolation check failed.");
                }
                foreach (var other in new[] { "PlannerDb", "Planner_Demo" })
                {
                    test.InitialCatalog = other;
                    await using var denied = new SqlConnection(test.ConnectionString);
                    try { await denied.OpenAsync(); throw new SafeError("A rehearsal SQL login reached another database."); }
                    catch (SqlException error) when (error.Number is 4060 or 916) { }
                }
            }
        }
        if (!OperatingSystem.IsWindows() && !await Systemd("is-active", "planner-rehearsal-probe-expire-" + stamp + ".timer"))
            throw new SafeError("The rehearsal expiry timer ended during the probe.");
    }
    finally
    {
        if (attempted)
        {
            // Recheck pinned identities before changing either login. Attempt both even if one fails.
            var failed = false;
            foreach (var (login, expected) in new[] { (web, webHash), (api, apiHash) })
            {
                try
                {
                    await VerifySid(admin, login, expected);
                    using var disable = admin.CreateCommand(); disable.CommandText = "ALTER LOGIN [" + login + "] DISABLE"; await disable.ExecuteNonQueryAsync();
                    using var check = admin.CreateCommand();
                    check.CommandText = "SELECT COUNT(*) FROM sys.server_principals WHERE name=@name AND type='S' AND is_disabled=1";
                    check.Parameters.AddWithValue("@name", login);
                    if (Convert.ToInt32(await check.ExecuteScalarAsync()) != 1) failed = true;
                }
                catch { failed = true; }
            }
            if (failed) throw new SafeError("Rehearsal login shutdown needs attention; the guard will retry.");
        }
    }
    await TestLoginScope.CheckAsync(admin, target, web, api);
    await admin.ChangeDatabaseAsync(target);
    await SchemaSecurity.CheckAsync(admin);
    await AppAccessAudit.CheckAsync(admin, (web, api));
    Console.WriteLine(OperatingSystem.IsWindows()
        ? "Synthetic rehearsal login access passed; both logins are disabled again."
        : "Rehearsal SQL authentication and isolation passed; both logins are disabled again.");
    Console.WriteLine("The app copy remains restricted; no app service was started.");
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        SafeError safe => safe.Message,
        RehearsalAuditFailure or RehearsalScopeFailure => "Rehearsal login or copy isolation needs review; the guard will retry if needed.",
        SqlException sql => $"Rehearsal SQL probe failed (SQL {sql.Number}); the guard will retry if needed.",
        _ => "Rehearsal SQL probe failed; the guard will retry if needed."
    });
    Environment.ExitCode = 1;
}

static string Password(string variable)
{
    var value = Environment.GetEnvironmentVariable(variable);
    return value is not null && Regex.IsMatch(value, @"\A[A-Za-z0-9_-]{32,80}Aa1!\z", RegexOptions.CultureInvariant)
        ? value : throw new SafeError("The protected rehearsal credential is invalid.");
}
static byte[] ExpectedHash(string variable)
{
    var value = Environment.GetEnvironmentVariable(variable);
    return value is not null && Regex.IsMatch(value, @"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant)
        ? Convert.FromHexString(value) : throw new SafeError("A pinned rehearsal login identity is unavailable.");
}
static async Task VerifySid(SqlConnection connection, string name, byte[] expected)
{
    using var command = connection.CreateCommand();
    command.CommandText = "SELECT sid FROM sys.server_principals WHERE name=@name AND type='S'";
    command.Parameters.AddWithValue("@name", name);
    var value = await command.ExecuteScalarAsync();
    if (value is not byte[] sid || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(sid), expected))
        throw new SafeError("A pinned rehearsal SQL login is missing or changed.");
}
static async Task<bool> Systemd(string action, string unit)
{
    using var process = new Process();
    process.StartInfo = new ProcessStartInfo("/usr/bin/systemctl") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    process.StartInfo.ArgumentList.Add(action); process.StartInfo.ArgumentList.Add("--quiet"); process.StartInfo.ArgumentList.Add(unit);
    if (!process.Start()) return false;
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    try { await process.WaitForExitAsync(timeout.Token); return process.ExitCode == 0; }
    catch (OperationCanceledException) { try { process.Kill(); } catch { } return false; }
}
sealed class SafeError(string message) : Exception(message);
