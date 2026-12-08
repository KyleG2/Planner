// Enable only two pinned, pre-existing rehearsal logins after the launcher verifies an expiry
// guard. This tool cannot stop a killed process: the independently verified timer and reboot
// guard must be in place before it runs and must disable the logins when the rehearsal ends.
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
    var stamp = match.Groups[1].Value;
    var web = "PlannerRehearsalWeb_" + stamp;
    var api = "PlannerRehearsalApi_" + stamp;
    var webHash = ExpectedHash("PLANNER_REHEARSAL_WEB_SID_SHA256");
    var apiHash = ExpectedHash("PLANNER_REHEARSAL_API_SID_SHA256");
    var timer = Environment.GetEnvironmentVariable("PLANNER_REHEARSAL_TIMER") ?? "";
    if (!Regex.IsMatch(timer, "^planner-rehearsal-app-expire-" + stamp + @"-[0-9a-f]{12}\.timer$", RegexOptions.CultureInvariant))
        throw new SafeError("A dedicated rehearsal expiry timer is required.");
    if (!OperatingSystem.IsLinux() || !await Systemd("is-enabled", "planner-rehearsal-guard-" + stamp + ".service") ||
        !await Systemd("is-active", timer))
        throw new SafeError("The rehearsal reboot guard or expiry timer is not ready.");
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION") ?? throw new SafeError("The private SQL administrator connection is not configured.");
    var settings = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (settings.IntegratedSecurity || !string.Equals(settings.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase) ||
        settings.TrustServerCertificate || settings.Encrypt == SqlConnectionEncryptOption.Optional)
        throw new SafeError("The rehearsal requires the reviewed encrypted local SQL connection.");
    await using var admin = new SqlConnection(settings.ConnectionString);
    await admin.OpenAsync();
    await TestLoginScope.CheckAsync(admin, args[0], web, api);
    await admin.ChangeDatabaseAsync(args[0]);
    await SchemaSecurity.CheckAsync(admin);
    await AppAccessAudit.CheckAsync(admin, (web, api));
    await admin.ChangeDatabaseAsync("master");
    await VerifySid(admin, web, webHash); await VerifySid(admin, api, apiHash);
    // Recheck the watchdog just before enabling; the launcher verifies its actual unit contents.
    if (!await Systemd("is-active", timer)) throw new SafeError("The rehearsal expiry timer ended before login activation.");
    await using var transaction = (SqlTransaction)await admin.BeginTransactionAsync();
    try
    {
        using var enable = admin.CreateCommand(); enable.Transaction = transaction;
        enable.CommandText = "ALTER LOGIN [" + web + "] ENABLE; ALTER LOGIN [" + api + "] ENABLE;";
        await enable.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
    }
    catch { try { await transaction.RollbackAsync(); } catch { } throw; }
    Console.WriteLine("Pinned copy-only rehearsal logins enabled under the expiry guard.");
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        SafeError safe => safe.Message,
        RehearsalAuditFailure or RehearsalScopeFailure => "Rehearsal login or copy isolation needs review.",
        SqlException sql => $"Rehearsal login activation failed (SQL {sql.Number}).",
        _ => "Rehearsal login activation failed."
    });
    Environment.ExitCode = 1;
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
