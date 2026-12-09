// Read-only, conservative prerequisite audit. It does not open a restricted database for access.
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Planner.Rehearsal;

try
{
    if (args.Length != 1 || !Regex.IsMatch(args[0], @"^Planner_Rehearsal_20[0-9]{6}_[0-9]{6}_AppTest$", RegexOptions.CultureInvariant))
        throw new SafeError("Supply the name of a separate application rehearsal copy.");
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION")
        ?? throw new SafeError("The private SQL administrator connection is not configured.");
    var settings = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (OperatingSystem.IsWindows())
    {
        var localFixture = Regex.IsMatch(settings.DataSource, @"^\(localdb\)\\PlannerRehearsalFixture_20[0-9]{6}$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!settings.IntegratedSecurity || (!localFixture && !string.Equals(settings.DataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase)))
            throw new SafeError("Windows audits require the local synthetic SQL instance.");
    }
    else if (settings.IntegratedSecurity || !string.Equals(settings.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase)
        || settings.TrustServerCertificate || settings.Encrypt == SqlConnectionEncryptOption.Optional)
        throw new SafeError("The audit requires the reviewed encrypted local SQL connection.");

    await using var connection = new SqlConnection(settings.ConnectionString);
    await connection.OpenAsync();
    using (var check = connection.CreateCommand())
    {
        check.CommandText = "SELECT user_access_desc FROM sys.databases WHERE name=@name";
        check.Parameters.AddWithValue("@name", args[0]);
        if (!string.Equals((string?)await check.ExecuteScalarAsync(), "RESTRICTED_USER", StringComparison.Ordinal))
            throw new SafeError("The application copy is missing or is not restricted.");
    }
    await connection.ChangeDatabaseAsync(args[0]);
    await AppAccessAudit.CheckAsync(connection);
    Console.WriteLine("Application-copy access prerequisites passed the read-only metadata audit.");
    Console.WriteLine("The copy remains restricted; no access, account or data was changed.");
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        RehearsalAuditFailure => "The application-copy access prerequisites need review. The copy remains restricted.",
        SafeError safe => safe.Message,
        SqlException sql => $"App-copy access audit failed (SQL {sql.Number}). The copy remains restricted.",
        _ => "App-copy access audit failed. The copy remains restricted."
    });
    Environment.ExitCode = 1;
}
sealed class SafeError(string message) : Exception(message);
