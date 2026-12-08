// Read-only role membership inspection on a restricted rehearsal copy. It cannot infer all
// effective permissions and it never prints accounts or planner contents.
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

try
{
    if (args.Length != 1 || !Regex.IsMatch(args[0], @"^Planner_Rehearsal_20[0-9]{6}_[0-9]{6}_CopyTest$", RegexOptions.CultureInvariant))
        throw new SafeError("Supply the name of a restricted rehearsal copy.");
    var target = args[0];
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION")
        ?? throw new SafeError("The private SQL administrator connection is not configured.");
    var settings = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (OperatingSystem.IsWindows())
    {
        if (!settings.IntegratedSecurity || !string.Equals(settings.DataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase))
            throw new SafeError("Windows checks require the local synthetic SQL instance.");
    }
    else if (settings.IntegratedSecurity || !string.Equals(settings.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase)
        || settings.TrustServerCertificate || settings.Encrypt == SqlConnectionEncryptOption.Optional)
        throw new SafeError("The check requires the reviewed encrypted local SQL connection.");

    await using var connection = new SqlConnection(settings.ConnectionString);
    await connection.OpenAsync();
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "SELECT user_access_desc FROM sys.databases WHERE name=@name";
        command.Parameters.AddWithValue("@name", target);
        if (!string.Equals((string?)await command.ExecuteScalarAsync(), "RESTRICTED_USER", StringComparison.Ordinal))
            throw new SafeError("The rehearsal copy is missing or is not restricted.");
    }
    await connection.ChangeDatabaseAsync(target);
    foreach (var (user, api) in new[] { ("PlannerWeb", false), ("PlannerApi", true) })
    {
        using var command = connection.CreateCommand();
        command.Parameters.AddWithValue("@name", user);
        command.CommandText = """
            SELECT
              (SELECT COUNT(*) FROM sys.database_principals WHERE name=@name AND type IN ('S','U')),
              COALESCE(IS_ROLEMEMBER(N'db_owner',@name),0),
              COALESCE(IS_ROLEMEMBER(N'PlannerApplication',@name),0),
              (SELECT COUNT(*) FROM sys.database_role_members m
                JOIN sys.database_principals u ON m.member_principal_id=u.principal_id
                JOIN sys.database_principals r ON m.role_principal_id=r.principal_id
                WHERE u.name=@name AND r.name<>N'PlannerApplication');
            """;
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        if (reader.GetInt32(0) != 1 || reader.GetInt32(1) != 0 || reader.GetInt32(3) != 0 ||
            reader.GetInt32(2) != (api ? 1 : 0))
            throw new SafeError("A runtime user's database role membership needs review; no changes were made.");
    }
    Console.WriteLine("Rehearsal website and API database role memberships passed the checks.");
    Console.WriteLine("No live database, account, login or permission was changed.");
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        SafeError safe => safe.Message,
        SqlException sql => $"Rehearsal role inspection failed (SQL {sql.Number}). No changes were made.",
        _ => "Rehearsal role inspection failed. No changes were made."
    });
    Environment.ExitCode = 1;
}
sealed class SafeError(string message) : Exception(message);
