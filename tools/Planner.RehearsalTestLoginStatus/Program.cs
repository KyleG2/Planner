// Read-only validation of disabled, copy-only SQL logins and the restricted app copy.
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Planner.Deployment;
using Planner.Rehearsal;

try
{
    if (args.Length != 1) throw new SafeError("Supply a separate application rehearsal copy.");
    var match = Regex.Match(args[0], @"^Planner_Rehearsal_(20[0-9]{6}_[0-9]{6})_AppTest$", RegexOptions.CultureInvariant);
    if (!match.Success) throw new SafeError("The application rehearsal database name is invalid.");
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
        throw new SafeError("The check requires the reviewed encrypted local SQL connection.");
    var web = "PlannerRehearsalWeb_" + match.Groups[1].Value;
    var api = "PlannerRehearsalApi_" + match.Groups[1].Value;
    await using var connection = new SqlConnection(settings.ConnectionString);
    await connection.OpenAsync();
    await TestLoginScope.CheckAsync(connection, args[0], web, api);
    await connection.ChangeDatabaseAsync(args[0]);
    await SchemaSecurity.CheckAsync(connection);
    await AppAccessAudit.CheckAsync(connection, (web, api));
    Console.WriteLine("Both rehearsal SQL logins remain disabled and scoped to the restricted app copy.");
    Console.WriteLine("The copy's owner isolation and access prerequisites passed; nothing was changed.");
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        SafeError safe => safe.Message,
        RehearsalAuditFailure or RehearsalScopeFailure => "Rehearsal login or copy isolation needs review; nothing was changed.",
        SqlException sql => $"Rehearsal login status failed (SQL {sql.Number}); nothing was changed.",
        _ => "Rehearsal login status failed; nothing was changed."
    });
    Environment.ExitCode = 1;
}
sealed class SafeError(string message) : Exception(message);
