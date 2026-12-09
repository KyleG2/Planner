// Read-only metadata checks against a restricted migrated copy. These confirm selected explicit
// grants and denies, not effective permissions or successful authentication as those users.
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Planner.Deployment;
using Planner.Rehearsal;

try
{
    if (args.Length != 1) throw new SafeError("Supply a restricted rehearsal copy.");
    var match = Regex.Match(args[0], @"^Planner_Rehearsal_(20[0-9]{6}_[0-9]{6})_(CopyTest|AppTest)$", RegexOptions.CultureInvariant);
    if (!match.Success) throw new SafeError("The rehearsal database name is invalid.");
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION") ?? throw new SafeError("The private SQL administrator connection is not configured.");
    var settings = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (OperatingSystem.IsWindows())
    {
        if (!settings.IntegratedSecurity || !Regex.IsMatch(settings.DataSource,
            @"^\(localdb\)\\PlannerRehearsalFixture_20[0-9]{6}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new SafeError("Windows checks require the dedicated synthetic LocalDB instance.");
    }
    else if (settings.IntegratedSecurity || !string.Equals(settings.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase) ||
             settings.TrustServerCertificate || settings.Encrypt == SqlConnectionEncryptOption.Optional)
        throw new SafeError("The audit requires the reviewed encrypted local SQL connection.");
    await using var connection = new SqlConnection(settings.ConnectionString);
    await connection.OpenAsync();
    using (var restricted = connection.CreateCommand())
    {
        restricted.CommandText = "SELECT user_access_desc FROM sys.databases WHERE name=@name";
        restricted.Parameters.AddWithValue("@name", args[0]);
        if ((string?)await restricted.ExecuteScalarAsync() != "RESTRICTED_USER")
            throw new SafeError("The rehearsal copy is missing or is not restricted.");
    }
    await connection.ChangeDatabaseAsync(args[0]);
    await SchemaSecurity.CheckAsync(connection);
    var stamp = match.Groups[1].Value;
    if (match.Groups[2].Value == "AppTest")
        await AppAccessAudit.CheckAsync(connection, ("PlannerRehearsalWeb_" + stamp, "PlannerRehearsalApi_" + stamp));
    else
        await AppAccessAudit.CheckAsync(connection);

    var required = new List<(string Principal, string Kind, string Object, string Permission, string State, string? Column)>();
    void Add(string principal, string kind, string target, string permission, string state, string? column = null) =>
        required.Add((principal, kind, target, permission, state, column));
    foreach (var user in new[] { "PlannerWeb", "PlannerApi" })
    {
        Add(user, "DATABASE", "", "CONNECT", "G");
        Add(user, "SCHEMA", "Identity", "SELECT", "G");
        Add(user, "OBJECT_OR_COLUMN", "Identity.AspNetUsers", "UPDATE", "G");
    }
    foreach (var permission in new[] { "EXECUTE", "SELECT", "INSERT", "UPDATE", "DELETE" })
        Add("PlannerWeb", "SCHEMA", "Planning", permission, "D");
    Add("PlannerApplication", "SCHEMA", "Planning", "EXECUTE", "G");
    foreach (var table in new[] { "Routines", "RoutineItems", "Steps", "Exercises", "GymRoutineItems", "Containers", "ContainerItems", "RoutineTypes" })
    {
        Add("PlannerApplication", "OBJECT_OR_COLUMN", "Planning." + table, "SELECT", "G");
        foreach (var permission in new[] { "INSERT", "UPDATE", "DELETE" })
            Add("PlannerApplication", "OBJECT_OR_COLUMN", "Planning." + table, permission, "D");
    }
    foreach (var table in new[] { "PlannerEntries", "Workouts", "HabitBooks", "DailyPlanHistory", "PlanCompletions" })
        foreach (var permission in new[] { "SELECT", "INSERT", "UPDATE", "DELETE" })
            Add("PlannerApplication", "OBJECT_OR_COLUMN", "Planning." + table, permission, "D");
    Add("PlannerApplication", "OBJECT_OR_COLUMN", "Planning.EditorDrafts", "SELECT", "G");
    Add("PlannerApplication", "OBJECT_OR_COLUMN", "Planning.EditorDrafts", "INSERT", "G");
    Add("PlannerApplication", "OBJECT_OR_COLUMN", "Planning.EditorDrafts", "DELETE", "D");
    foreach (var column in new[] { "Working", "State", "UpdatedOnUtc" })
        Add("PlannerApplication", "OBJECT_OR_COLUMN", "Planning.EditorDrafts", "UPDATE", "G", column);
    foreach (var type in new[] { "ItemPositionList", "CalendarDateChanges", "BankHolidayList", "WorkoutItemList", "WorkoutSetList", "IdList" })
        Add("PlannerApplication", "TYPE", "Planning." + type, "REFERENCES", "G");

    foreach (var item in required)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*) FROM sys.database_permissions d
            JOIN sys.database_principals p ON p.principal_id=d.grantee_principal_id
            WHERE p.name=@principal AND d.class_desc=@kind AND d.permission_name=@permission AND d.state=@state
              AND d.major_id=CASE @kind WHEN N'DATABASE' THEN 0 WHEN N'SCHEMA' THEN SCHEMA_ID(@target)
                   WHEN N'OBJECT_OR_COLUMN' THEN OBJECT_ID(@target) WHEN N'TYPE' THEN TYPE_ID(@target) END
              AND d.minor_id=CASE WHEN @column IS NULL THEN 0 ELSE COLUMNPROPERTY(OBJECT_ID(@target),@column,'ColumnId') END;
            """;
        command.Parameters.AddWithValue("@principal", item.Principal);
        command.Parameters.AddWithValue("@kind", item.Kind);
        command.Parameters.AddWithValue("@target", item.Object);
        command.Parameters.AddWithValue("@permission", item.Permission);
        command.Parameters.AddWithValue("@state", item.State);
        command.Parameters.AddWithValue("@column", (object?)item.Column ?? DBNull.Value);
        if (Convert.ToInt32(await command.ExecuteScalarAsync()) != 1)
            throw new SafeError($"A required explicit permission is missing: {item.Principal} {item.Permission} on {item.Object}.");
    }
    Console.WriteLine("Selected production-user grants, denials, role memberships and owner policies match the reviewed configuration.");
    Console.WriteLine("The copy remains restricted; effective user permissions and real SQL logins were not tested.");
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        SafeError safe => safe.Message,
        RehearsalAuditFailure => "The rehearsal access prerequisites need review; no changes were made.",
        SqlException sql => $"Rehearsal grant audit failed (SQL {sql.Number}); no changes were made.",
        _ => "Rehearsal grant audit failed; no changes were made."
    });
    Environment.ExitCode = 1;
}
sealed class SafeError(string message) : Exception(message);
