// Check only a retained, restricted pre-upgrade baseline restored to a separate database.
// The audit never prints user data, restores a database, or alters access settings.
using System.Text.RegularExpressions;
using System.Text.Json;
using Microsoft.Data.SqlClient;

try
{
    if ((args.Length != 1 && (args.Length != 2 || args[1] is not ("--inventory" or "--current-inventory"))) || !Regex.IsMatch(args[0], @"^Planner_Rehearsal_20[0-9]{6}_[0-9]{6}_(BaselineTest|CopyTest)$", RegexOptions.CultureInvariant))
        throw new SafeError("Supply a restricted rehearsal baseline or fresh copy database.");
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION") ?? throw new SafeError("The private SQL administrator connection is not configured.");
    var settings = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (OperatingSystem.IsWindows())
    {
        if (!settings.IntegratedSecurity || !string.Equals(settings.DataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase))
            throw new SafeError("Windows checks require the synthetic LocalDB instance.");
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
            throw new SafeError("The rehearsal baseline is missing or is not restricted.");
    }
    using (var check = connection.CreateCommand())
    {
        check.CommandTimeout = 600;
        // The target is a fixed-format name, not a caller-supplied SQL fragment.
        check.CommandText = "DBCC CHECKDB ([" + args[0] + "]) WITH NO_INFOMSGS, ALL_ERRORMSGS";
        await check.ExecuteNonQueryAsync();
    }
    await connection.ChangeDatabaseAsync(args[0]);
    if (args.Length == 2 && args[1] == "--current-inventory")
    {
        await Planner.Deployment.SchemaSecurity.CheckAsync(connection);
        using var metadata = connection.CreateCommand();
        metadata.CommandText = "SELECT CASE WHEN OBJECT_ID(N'Identity.AspNetUsers',N'U') IS NULL OR OBJECT_ID(N'Planning.Routines',N'U') IS NULL OR COL_LENGTH(N'Planning.Routines',N'ScheduleOptions') IS NULL THEN 0 ELSE 1 END";
        if (Convert.ToInt32(await metadata.ExecuteScalarAsync()) != 1)
            throw new SafeError("The upgraded schema needs review.");
    }
    else using (var metadata = connection.CreateCommand())
    {
        metadata.CommandText = """
            SELECT
              (SELECT COUNT(*) FROM sys.security_predicates WHERE object_id=OBJECT_ID(N'PlanningInternal.OwnerPolicy')),
              (SELECT COUNT(*) FROM sys.security_policies WHERE object_id=OBJECT_ID(N'PlanningInternal.OwnerPolicy') AND is_enabled=1),
              (SELECT COUNT(*) FROM sys.columns c JOIN sys.tables t ON c.object_id=t.object_id
               WHERE SCHEMA_NAME(t.schema_id)=N'Planning' AND c.name=N'OwnerId'),
              CASE WHEN OBJECT_ID(N'Identity.AspNetUsers',N'U') IS NULL THEN 0 ELSE 1 END,
              CASE WHEN OBJECT_ID(N'Planning.Routines',N'U') IS NULL THEN 0 ELSE 1 END,
              CASE WHEN COL_LENGTH(N'Planning.Routines',N'ScheduleOptions') IS NULL THEN 0 ELSE 1 END;
            """;
        await using var reader = await metadata.ExecuteReaderAsync();
        if (!await reader.ReadAsync() || reader.GetInt32(0) != 75 || reader.GetInt32(1) != 1 ||
            reader.GetInt32(2) != 25 || reader.GetInt32(3) != 1 || reader.GetInt32(4) != 1 || reader.GetInt32(5) != 0)
            throw new SafeError("The baseline schema or original owner policy needs review.");
    }
    if (args.Length == 2)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT s.name + '.' + t.name, SUM(p.rows) FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id JOIN sys.partitions p ON p.object_id=t.object_id AND p.index_id IN (0,1) WHERE s.name IN ('Planning','Identity') GROUP BY s.name,t.name ORDER BY s.name,t.name";
        using var reader = await command.ExecuteReaderAsync();
        var counts = new SortedDictionary<string, long>();
        while (await reader.ReadAsync()) counts[reader.GetString(0)] = reader.GetInt64(1);
        if (counts.Count == 0) throw new SafeError("The restored database inventory is empty.");
        Console.WriteLine(JsonSerializer.Serialize(counts));
    }
    else
    {
        Console.WriteLine("The restricted pre-upgrade baseline passed CHECKDB and original owner-policy metadata checks.");
        Console.WriteLine("No database, account, service or release was changed.");
    }
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        SafeError safe => safe.Message,
        SqlException sql => $"Rehearsal baseline integrity check failed (SQL {sql.Number}); no changes were made.",
        _ => "Rehearsal baseline integrity check failed; no changes were made."
    });
    Environment.ExitCode = 1;
}
sealed class SafeError(string message) : Exception(message);
