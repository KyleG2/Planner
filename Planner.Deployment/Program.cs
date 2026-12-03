// Planner.Deployment/Program.cs
// Administrator database utility used by deploy scripts for provisioning, backup/restore and
// verification. These explicit commands operate outside normal MVC/API requests.

using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

// Local administrator utility. It has no web endpoint. Credentials are read
// from a protected file by the caller and passed in the process environment.
try
{
    await Run(args);
}
catch (Exception error)
{
    // SQL errors can include statement text. Never echo a password-bearing DDL
    // statement or a connection string into a terminal or the system journal.
    Console.Error.WriteLine(error is SqlException sql
        ? $"Database operation failed (SQL {sql.Number}). Check the database service and configuration; no credentials have been printed."
        : error.Message);
    Environment.ExitCode = 1;
}

// Dispatches explicit database administration commands after loading the deployment configuration
// and checking required arguments.
static async Task Run(string[] args)
{
    if (args.Length == 0) throw new InvalidOperationException("Use check, provision, runtime-check, backup <path>, verify <path>, restore <path>, drill <path>, migrate <sql-file>, or inventory.");
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION")
        ?? throw new InvalidOperationException("Set PLANNER_ADMIN_CONNECTION using the private administrator configuration.");
    var database = Environment.GetEnvironmentVariable("PLANNER_DATABASE") ?? "PlannerDb";
    if (!Regex.IsMatch(database, "^[A-Za-z][A-Za-z0-9_]{0,63}$")) throw new InvalidOperationException("Invalid database name.");
    var builder = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    // Tests may use Integrated Security against isolated Windows LocalDB.
    if (!builder.IntegratedSecurity && (builder.TrustServerCertificate || builder.Encrypt == SqlConnectionEncryptOption.Optional))
        throw new InvalidOperationException("Administrator SQL connections must validate TLS.");
    await using var connection = new SqlConnection(builder.ConnectionString);
    await connection.OpenAsync();
    var action = args[0];
    if (action is "restore" or "drill")
    {
        var target = action == "drill" ? database + "_RestoreCheck" : database;
        await Restore(connection, target, PathArg(args));
        if (action == "drill")
        {
            // Keep the disposable restored database if a check fails, for investigation.
            await connection.ChangeDatabaseAsync(target);
            await Check(connection);
            await Execute(connection, $"DBCC CHECKDB ({Identifier(target)}) WITH NO_INFOMSGS, ALL_ERRORMSGS");
            var inventory = await Inventory(connection);
            await connection.ChangeDatabaseAsync("master");
            await Execute(connection, $"DROP DATABASE {Identifier(target)}");
            Console.WriteLine(JsonSerializer.Serialize(inventory));
            return;
        }
    }
    else if (action == "verify")
        await Execute(connection, "RESTORE VERIFYONLY FROM DISK=@path WITH CHECKSUM", ("@path", PathArg(args)));
    else
    {
        await connection.ChangeDatabaseAsync(database);
        switch (action)
        {
            case "check": await Check(connection); break;
            case "runtime-check":
                foreach (var login in new[] { "PlannerWeb", "PlannerApi" })
                {
                    var runtime = new SqlConnectionStringBuilder(raw)
                    {
                        InitialCatalog = database, IntegratedSecurity = false, UserID = login, Pooling = false,
                        Password = Environment.GetEnvironmentVariable(login == "PlannerWeb" ? "PLANNER_WEB_PASSWORD" : "PLANNER_API_PASSWORD")
                            ?? throw new InvalidOperationException("Missing runtime password.")
                    };
                    await using var runtimeConnection = new SqlConnection(runtime.ConnectionString);
                    await runtimeConnection.OpenAsync();
                    await CheckRuntimePermissions(runtimeConnection, login == "PlannerApi");
                }
                break;
            case "inventory":
                await Check(connection);
                Console.WriteLine(JsonSerializer.Serialize(await Inventory(connection)));
                return;
            case "backup":
                // COPY_ONLY does not disturb another backup strategy. No COMPRESSION:
                // Express edition support differs; keep this usable with Express.
                await Execute(connection, $"BACKUP DATABASE {Identifier(database)} TO DISK=@path WITH COPY_ONLY, CHECKSUM, INIT", ("@path", PathArg(args)));
                await Execute(connection, "RESTORE VERIFYONLY FROM DISK=@path WITH CHECKSUM", ("@path", PathArg(args)));
                break;
            case "provision": await Provision(connection); break;
            case "migrate":
                await using (var transaction = (SqlTransaction)await connection.BeginTransactionAsync())
                {
                    var text = await File.ReadAllTextAsync(PathArg(args));
                    foreach (var batch in Regex.Split(text, @"^\s*GO\s*(?:--[^\r\n]*)?$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
                    {
                        if (string.IsNullOrWhiteSpace(batch)) continue;
                        using var cmd = connection.CreateCommand(); cmd.Transaction = transaction;
                        cmd.CommandText = batch; cmd.CommandTimeout = 300; await cmd.ExecuteNonQueryAsync();
                    }
                    await Check(connection, transaction);
                    await transaction.CommitAsync();
                }
                break;
            default: throw new InvalidOperationException("Unknown deployment action.");
        }
    }
    Console.WriteLine($"{action} completed.");
}

// Checks the target database schema and security prerequisites before deployment operations
// continue.
static async Task Check(SqlConnection connection, SqlTransaction? transaction = null)
{
    using var command = connection.CreateCommand(); command.Transaction = transaction;
    command.CommandText = """
        IF NOT EXISTS(SELECT 1 FROM sys.security_policies WHERE name=N'OwnerPolicy' AND is_enabled=1)
            THROW 51000, 'Owner isolation is not enabled.', 1;
        IF (SELECT COUNT(*) FROM sys.security_predicates WHERE object_id=OBJECT_ID(N'PlanningInternal.OwnerPolicy')) <> 75
            THROW 51000, 'Owner isolation policy is incomplete.', 1;
        IF OBJECT_ID(N'Identity.AspNetUsers') IS NULL OR OBJECT_ID(N'Planning.HabitBooks') IS NULL
           OR OBJECT_ID(N'Planning.Workouts') IS NULL OR OBJECT_ID(N'Planning.CardioSessions') IS NULL
           OR OBJECT_ID(N'Planning.PlanTimings') IS NULL OR OBJECT_ID(N'Planning.PlanCompletions') IS NULL
           OR OBJECT_ID(N'Planning.SavePlanTiming') IS NULL OR COL_LENGTH(N'Planning.Workouts',N'CompletedAtUtc') IS NULL
           OR OBJECT_ID(N'PlanningInternal.ProvisionOwner') IS NULL
            THROW 51000, 'The account upgrade is incomplete.', 1;
        IF (SELECT COUNT(*) FROM sys.columns c JOIN sys.tables t ON t.object_id=c.object_id
            JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name=N'Planning' AND c.name=N'OwnerId') <> 25
            THROW 51000, 'Not all private tables have an owner.', 1;
        IF NOT EXISTS(SELECT 1 FROM [Identity].AspNetUsers WHERE IsEnabled=1)
            THROW 51000, 'No enabled account exists.', 1;
        """;
    await command.ExecuteNonQueryAsync();
}

// Provisions the configured website/API database principals and their required runtime permissions.
static async Task Provision(SqlConnection connection)
{
    await Check(connection);
    foreach (var (login, variable, api) in new[] { ("PlannerWeb", "PLANNER_WEB_PASSWORD", false), ("PlannerApi", "PLANNER_API_PASSWORD", true) })
    {
        var password = Environment.GetEnvironmentVariable(variable) ?? throw new InvalidOperationException($"Missing {variable}.");
        if (password.Length < 24 || password.Length > 128) throw new InvalidOperationException("Runtime database passwords must be 24–128 characters.");
        // SQL login DDL cannot bind PASSWORD directly. Quote the value once, and
        // never log the resulting command. Identifiers here are fixed constants.
        var id = Identifier(login); var literal = "N'" + password.Replace("'", "''") + "'";
        await Execute(connection, $"IF SUSER_ID(N'{login}') IS NULL CREATE LOGIN {id} WITH PASSWORD={literal}, CHECK_POLICY=ON;");
        await Execute(connection, $"""
            IF USER_ID(N'{login}') IS NULL CREATE USER {id} FOR LOGIN {id};
            ALTER USER {id} WITH LOGIN={id};
            IF IS_SRVROLEMEMBER('sysadmin',N'{login}')=1 OR IS_ROLEMEMBER('db_owner',N'{login}')=1
                THROW 51000, 'Runtime logins must not be administrators.', 1;
            GRANT CONNECT TO {id};
            GRANT SELECT ON SCHEMA::[Identity] TO {id};
            GRANT UPDATE ON OBJECT::[Identity].[AspNetUsers] TO {id};
            """);
        if (api) await Execute(connection, $"IF IS_ROLEMEMBER('PlannerApplication',N'{login}')<>1 ALTER ROLE [PlannerApplication] ADD MEMBER {id};");
        else
        {
            await Execute(connection, $"DENY EXECUTE ON SCHEMA::[Planning] TO {id}; DENY SELECT,INSERT,UPDATE,DELETE ON SCHEMA::[Planning] TO {id};");
            // Both hosts validate visitor cookies. This one internal procedure exposes only a
            // matching session's status, activity and revocation; planning access stays denied.
            await Execute(connection, $"IF OBJECT_ID(N'PlanningInternal.DemoSession',N'P') IS NOT NULL GRANT EXECUTE ON OBJECT::[PlanningInternal].[DemoSession] TO {id};");
        }
        await Execute(connection, $"EXECUTE AS USER=N'{login}'");
        try { await CheckRuntimePermissions(connection, api); }
        finally { await Execute(connection, "REVERT"); }
    }
}

// Verifies that the website or API database principal has only its intended account and planning
// permissions.
static async Task CheckRuntimePermissions(SqlConnection connection, bool api)
{
    await Execute(connection, """
        IF HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','CONTROL')=1
           OR HAS_PERMS_BY_NAME('Identity.AspNetUsers','OBJECT','INSERT')=1
           OR HAS_PERMS_BY_NAME('Identity.AspNetUsers','OBJECT','DELETE')=1
           OR HAS_PERMS_BY_NAME('PlanningInternal.ProvisionOwner','OBJECT','EXECUTE')=1
            THROW 51000, 'A runtime user has excessive permissions.', 1;
        SELECT TOP(0) Id FROM [Identity].AspNetUsers;
        UPDATE [Identity].AspNetUsers SET AccessFailedCount=AccessFailedCount WHERE 1=0;
        EXEC sys.sp_set_session_context @key=N'PlannerOwnerId', @value=NULL;
        """);
    var denied = false;
    try { await Execute(connection, "SELECT TOP(0) Id FROM Planning.Routines"); }
    catch (SqlException error) when (error.Number == 229) { denied = true; }
    if (!api && !denied) throw new InvalidOperationException("The website must not read planning tables directly.");
    if (api && !denied)
    {
        // The reviewed EF slice permits SELECT on a small set of RLS-protected tables. A connection
        // without an owner must still see no rows; the old blanket SELECT rejection prevented
        // deployment after that cutover even when ownership enforcement was correct.
        using var rows = connection.CreateCommand(); rows.CommandText = "SELECT COUNT(*) FROM Planning.Routines";
        if (Convert.ToInt32(await rows.ExecuteScalarAsync()) != 0)
            throw new InvalidOperationException("The API must not read private rows without an owner.");
    }
    using (var registry = connection.CreateCommand())
    {
        registry.CommandText = "SELECT COALESCE(HAS_PERMS_BY_NAME(N'PlanningInternal.DemoSessions',N'OBJECT',N'SELECT'),0)";
        if (Convert.ToInt32(await registry.ExecuteScalarAsync()) == 1)
            throw new InvalidOperationException("Runtime users must not read the private demo session registry.");
    }
    if (api)
    {
        using var command = connection.CreateCommand(); command.CommandText = "EXEC Planning.GetWorkoutOptions";
        using var reader = await command.ExecuteReaderAsync();
        do { if (reader.HasRows) throw new InvalidOperationException("Planning procedures must return no private data without an owner."); }
        while (await reader.NextResultAsync());
    }
}

// Restores a backup only to the explicitly selected target, relocating database files and then
// checking its schema.
static async Task Restore(SqlConnection connection, string target, string path)
{
    using (var exists = connection.CreateCommand())
    {
        exists.CommandText = "SELECT DB_ID(@name)"; exists.Parameters.AddWithValue("@name", target);
        if (await exists.ExecuteScalarAsync() is not DBNull) throw new InvalidOperationException($"{target} already exists. Restore never overwrites a database.");
    }
    await Execute(connection, "RESTORE VERIFYONLY FROM DISK=@path WITH CHECKSUM", ("@path", path));
    var files = new List<(string Name, string Type, long Id)>();
    using (var list = connection.CreateCommand())
    {
        list.CommandText = "RESTORE FILELISTONLY FROM DISK=@path"; list.Parameters.AddWithValue("@path", path);
        using var reader = await list.ExecuteReaderAsync();
        while (await reader.ReadAsync()) files.Add((reader["LogicalName"].ToString()!, reader["Type"].ToString()!, Convert.ToInt64(reader["FileId"])));
    }
    if (files.Count == 0 || files.Any(f => f.Type is not ("D" or "L"))) throw new InvalidOperationException("Only ordinary SQL data/log files are supported by this restore helper.");
    using var restore = connection.CreateCommand(); restore.CommandTimeout = 600;
    restore.Parameters.AddWithValue("@path", path);
    var moves = new List<string>();
    foreach (var file in files)
    {
        var suffix = file.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        moves.Add($"MOVE @logical{suffix} TO @physical{suffix}");
        restore.Parameters.AddWithValue("@logical" + suffix, file.Name);
        restore.Parameters.AddWithValue("@physical" + suffix, $"/var/opt/mssql/data/{target}_{suffix}.{(file.Type == "L" ? "ldf" : "mdf")}");
    }
    restore.CommandText = $"RESTORE DATABASE {Identifier(target)} FROM DISK=@path WITH CHECKSUM, RECOVERY, " + string.Join(", ", moves);
    await restore.ExecuteNonQueryAsync();
}

// Runs an administrator SQL command with bound string parameters, avoiding interpolation of values
// into SQL text.
static async Task Execute(SqlConnection connection, string sql, params (string Name, string Value)[] parameters)
{
    using var command = connection.CreateCommand(); command.CommandText = sql; command.CommandTimeout = 600;
    foreach (var (name, value) in parameters) command.Parameters.Add(name, SqlDbType.NVarChar, -1).Value = value;
    await command.ExecuteNonQueryAsync();
}

// Captures per-table row counts for backup/restore verification and comparison.
static async Task<SortedDictionary<string,long>> Inventory(SqlConnection connection)
{
    // Metadata counts avoid returning private content or bypassing RLS. For
    // nightly backups this runs on the restored snapshot, not the changing live DB.
    using var cmd = connection.CreateCommand();
    cmd.CommandText = "SELECT s.name + '.' + t.name, SUM(p.rows) FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id JOIN sys.partitions p ON p.object_id=t.object_id AND p.index_id IN (0,1) WHERE s.name IN ('Planning','Identity') GROUP BY s.name,t.name ORDER BY s.name,t.name";
    using var reader = await cmd.ExecuteReaderAsync();
    var counts = new SortedDictionary<string, long>();
    while (await reader.ReadAsync()) counts[reader.GetString(0)] = reader.GetInt64(1);
    return counts;
}

// Quotes a validated SQL identifier for administrator commands where identifiers cannot be passed as
// value parameters.
static string Identifier(string name) => "[" + name.Replace("]", "]]") + "]";
// Reads the required absolute backup/restore file argument for a database administration command.
static string PathArg(string[] args) => args.Length == 2 && Path.IsPathFullyQualified(args[1])
    ? args[1] : throw new InvalidOperationException("Supply exactly one absolute file path.");
