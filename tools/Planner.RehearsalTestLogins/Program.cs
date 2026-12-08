// Creates two disabled SQL logins for a restricted AppTest copy. Never enables or deletes them.
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Planner.Deployment;
using Planner.Rehearsal;

try
{
    if (args.Length != 1) throw new SafeError("Supply a separate application rehearsal copy.");
    var match = Regex.Match(args[0], @"^Planner_Rehearsal_(20[0-9]{6}_[0-9]{6})_AppTest$", RegexOptions.CultureInvariant);
    if (!match.Success) throw new SafeError("The application rehearsal database name is invalid.");
    var target = args[0];
    var web = "PlannerRehearsalWeb_" + match.Groups[1].Value;
    var api = "PlannerRehearsalApi_" + match.Groups[1].Value;
    var webPassword = Password("PLANNER_REHEARSAL_WEB_PASSWORD");
    var apiPassword = Password("PLANNER_REHEARSAL_API_PASSWORD");
    if (webPassword == apiPassword) throw new SafeError("Use separate protected rehearsal credentials.");
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION")
        ?? throw new SafeError("The private SQL administrator connection is not configured.");
    var settings = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (OperatingSystem.IsWindows())
    {
        if (!settings.IntegratedSecurity || !Regex.IsMatch(settings.DataSource,
                @"^\(localdb\)\\PlannerRehearsalFixture_20[0-9]{6}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new SafeError("Windows rehearsals require a dedicated synthetic LocalDB instance.");
    }
    else if (settings.IntegratedSecurity || !string.Equals(settings.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase)
        || settings.TrustServerCertificate || settings.Encrypt == SqlConnectionEncryptOption.Optional)
        throw new SafeError("The rehearsal requires the reviewed encrypted local SQL connection.");

    await using var connection = new SqlConnection(settings.ConnectionString);
    await connection.OpenAsync();
    using (var check = connection.CreateCommand())
    {
        check.CommandText = """
            SELECT user_access_desc,
              (SELECT COUNT(*) FROM sys.server_principals WHERE name IN (@web,@api)),
              is_trustworthy_on,is_db_chaining_on,CONVERT(INT,containment),
              (SELECT COUNT(*) FROM sys.configurations WHERE name IN (N'cross db ownership chaining',N'clr enabled')
                 AND CONVERT(INT,value_in_use)=0),
              (SELECT COUNT(*) FROM sys.configurations WHERE name IN (N'external scripts enabled',N'xp_cmdshell',
                 N'Ole Automation Procedures',N'Ad Hoc Distributed Queries') AND CONVERT(INT,value_in_use)<>0)
            FROM sys.databases WHERE name=@target;
            """;
        check.Parameters.AddWithValue("@target", target);
        check.Parameters.AddWithValue("@web", web);
        check.Parameters.AddWithValue("@api", api);
        await using var reader = await check.ExecuteReaderAsync();
        if (!await reader.ReadAsync() || reader.GetString(0) != "RESTRICTED_USER" || reader.GetInt32(1) != 0 ||
            reader.GetBoolean(2) || reader.GetBoolean(3) || reader.GetInt32(4) != 0 || reader.GetInt32(5) != 2 || reader.GetInt32(6) != 0)
            throw new SafeError("The app copy or SQL server prerequisites need review; no rehearsal logins were created.");
    }
    await connection.ChangeDatabaseAsync(target);
    await SchemaSecurity.CheckAsync(connection);
    await AppAccessAudit.CheckAsync(connection);
    using (var check = connection.CreateCommand())
    {
        check.CommandText = """
            SELECT (SELECT COUNT(*) FROM sys.database_principals WHERE name IN (@web,@api)),
              (SELECT COUNT(*) FROM sys.database_role_members m
                 JOIN sys.database_principals u ON u.principal_id=m.member_principal_id
                 JOIN sys.database_principals r ON r.principal_id=m.role_principal_id
                 WHERE r.name=N'db_owner' AND u.name<>N'dbo'),
              (SELECT COUNT(*) FROM sys.certificates),
              (SELECT COUNT(*) FROM sys.asymmetric_keys),
              (SELECT COUNT(*) FROM sys.assemblies WHERE is_user_defined=1);
            """;
        check.Parameters.AddWithValue("@web", web);
        check.Parameters.AddWithValue("@api", api);
        await using var reader = await check.ExecuteReaderAsync();
        await reader.ReadAsync();
        if (Enumerable.Range(0, 5).Any(index => reader.GetInt32(index) != 0))
            throw new SafeError("Unexpected rehearsal users, owners or security objects prevent setup.");
    }
    await connection.ChangeDatabaseAsync("master");
    await using (var transaction = (SqlTransaction)await connection.BeginTransactionAsync())
    {
        try
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandTimeout = 120;
            // CREATE LOGIN cannot parameterize a password. Inputs are strictly validated and also
            // SQL-escaped; neither this statement nor its exception text is printed.
            command.CommandText = $"""
                CREATE LOGIN {Id(web)} WITH PASSWORD=N'{Literal(webPassword)}', CHECK_POLICY=ON;
                ALTER LOGIN {Id(web)} DISABLE;
                CREATE LOGIN {Id(api)} WITH PASSWORD=N'{Literal(apiPassword)}', CHECK_POLICY=ON;
                ALTER LOGIN {Id(api)} DISABLE;
                USE {Id(target)};
                CREATE USER {Id(web)} FOR LOGIN {Id(web)};
                CREATE USER {Id(api)} FOR LOGIN {Id(api)};
                ALTER ROLE [db_owner] ADD MEMBER {Id(web)};
                ALTER ROLE [db_owner] ADD MEMBER {Id(api)};
                USE [master];
                """;
            await command.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            try { await transaction.RollbackAsync(); } catch { }
            throw;
        }
    }
    using (var check = connection.CreateCommand())
    {
        check.CommandText = """
            SELECT COUNT(*) FROM sys.server_principals p
            WHERE p.name IN (@web,@api) AND p.type='S' AND p.is_disabled=1
              AND NOT EXISTS(SELECT 1 FROM sys.server_role_members m WHERE m.member_principal_id=p.principal_id)
              AND NOT EXISTS(SELECT 1 FROM sys.server_permissions d WHERE d.grantee_principal_id=p.principal_id
                  AND d.state IN ('G','W') AND d.permission_name IN
                  (N'CONTROL SERVER',N'CONNECT ANY DATABASE',N'IMPERSONATE ANY LOGIN',N'ALTER ANY LOGIN',N'ALTER ANY SERVER ROLE'));
            """;
        check.Parameters.AddWithValue("@web", web);
        check.Parameters.AddWithValue("@api", api);
        if (Convert.ToInt32(await check.ExecuteScalarAsync()) != 2)
            throw new SafeError("Rehearsal logins need review; retain them disabled.");
    }
    var databases = new List<string>();
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "SELECT name,state_desc FROM sys.databases WHERE database_id>4";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            if (reader.GetString(1) != "ONLINE") throw new SafeError("A user database is not online; retain the rehearsal logins disabled.");
            databases.Add(reader.GetString(0));
        }
    }
    if (!databases.Contains(target, StringComparer.Ordinal)) throw new SafeError("The rehearsal database is missing.");
    foreach (var login in new[] { web, api })
    {
        using (var impersonate = connection.CreateCommand())
        {
            impersonate.CommandText = "EXECUTE AS LOGIN=N'" + login + "'"; // generated fixed-format name
            await impersonate.ExecuteNonQueryAsync();
        }
        try
        {
            foreach (var database in databases)
            {
                using var access = connection.CreateCommand();
                access.CommandText = "SELECT HAS_DBACCESS(@database)";
                access.Parameters.AddWithValue("@database", database);
                var value = await access.ExecuteScalarAsync();
                if (value is null or DBNull || Convert.ToInt32(value) != (database == target ? 1 : 0))
                    throw new SafeError("Rehearsal login access needs review; retain both logins disabled.");
            }
        }
        finally
        {
            using var revert = connection.CreateCommand(); revert.CommandText = "REVERT";
            await revert.ExecuteNonQueryAsync();
        }
    }
    using (var check = connection.CreateCommand())
    {
        check.CommandText = "SELECT user_access_desc FROM sys.databases WHERE name=@target";
        check.Parameters.AddWithValue("@target", target);
        if ((string?)await check.ExecuteScalarAsync() != "RESTRICTED_USER")
            throw new SafeError("The app-copy access mode changed; retain both logins disabled.");
    }
    Console.WriteLine("Two disabled rehearsal SQL logins were created and retained.");
    Console.WriteLine("They can access the restricted app copy and no other user database.");
    Console.WriteLine("The live planner was not changed; no app service was started.");
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        RehearsalAuditFailure => "The app-copy access prerequisites need review; no rehearsal logins were created.",
        SafeError safe => safe.Message,
        SqlException sql => $"Rehearsal login preparation failed (SQL {sql.Number}). Retain any created logins disabled.",
        _ => "Rehearsal login preparation failed. Retain any created logins disabled."
    });
    Environment.ExitCode = 1;
}

static string Password(string variable)
{
    var value = Environment.GetEnvironmentVariable(variable);
    if (value is null || !Regex.IsMatch(value, @"\A[A-Za-z0-9_-]{32,80}Aa1!\z", RegexOptions.CultureInvariant))
        throw new SafeError("The protected rehearsal credential is invalid.");
    return value;
}
static string Id(string value) => "[" + value.Replace("]", "]]") + "]";
static string Literal(string value) => value.Replace("'", "''");
sealed class SafeError(string message) : Exception(message);
