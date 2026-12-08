// Read-only, conservative prerequisite audit. It does not open a restricted database for access.
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

try
{
    if (args.Length != 1 || !Regex.IsMatch(args[0], @"^Planner_Rehearsal_20[0-9]{6}_[0-9]{6}_AppTest$", RegexOptions.CultureInvariant))
        throw new SafeError("Supply the name of a separate application rehearsal copy.");
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION")
        ?? throw new SafeError("The private SQL administrator connection is not configured.");
    var settings = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (OperatingSystem.IsWindows())
    {
        if (!settings.IntegratedSecurity || !string.Equals(settings.DataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase))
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
    using var audit = connection.CreateCommand();
    audit.CommandText = """
        SELECT
          (SELECT COUNT(*) FROM sys.database_principals
             WHERE principal_id>4 AND type IN ('S','U','G','E','X','A','C')
               AND name NOT IN (N'PlannerWeb',N'PlannerApi')),
          (SELECT COUNT(*) FROM sys.database_permissions d
             JOIN sys.database_principals p ON p.principal_id=d.grantee_principal_id
             WHERE p.name IN (N'guest',N'public') AND d.class=0 AND d.permission_name=N'CONNECT'
               AND d.state IN ('G','W')),
          (SELECT COUNT(*) FROM sys.database_principals d JOIN sys.server_principals s ON s.sid=d.sid AND s.name=d.name
             WHERE d.name IN (N'PlannerWeb',N'PlannerApi') AND d.type='S' AND s.type='S' AND s.is_disabled=0),
          (SELECT COUNT(*) FROM sys.database_role_members m
             JOIN sys.database_principals u ON u.principal_id=m.member_principal_id
             JOIN sys.database_principals r ON r.principal_id=m.role_principal_id
             WHERE u.name IN (N'PlannerWeb',N'PlannerApi')
               AND NOT (u.name=N'PlannerApi' AND r.name=N'PlannerApplication')),
          COALESCE(IS_ROLEMEMBER(N'PlannerApplication',N'PlannerApi'),0),
          (SELECT COUNT(*) FROM sys.database_permissions d
             JOIN sys.database_principals p ON p.principal_id=d.grantee_principal_id
             WHERE p.name IN (N'PlannerWeb',N'PlannerApi',N'PlannerApplication',N'public')
               AND d.state IN ('G','W')
               AND ((d.class=0 AND d.permission_name IN (N'CONTROL',N'ALTER ANY USER',N'ALTER ANY ROLE',N'IMPERSONATE ANY USER',N'TAKE OWNERSHIP'))
                    OR d.permission_name IN (N'IMPERSONATE',N'CONTROL'))),
          (SELECT COUNT(*) FROM sys.server_role_members m
             JOIN sys.server_principals p ON p.principal_id=m.member_principal_id
             WHERE p.name IN (N'PlannerWeb',N'PlannerApi',N'PlannerDemoWeb',N'PlannerDemoApi')),
          (SELECT COUNT(*) FROM sys.server_permissions d
             JOIN sys.server_principals p ON p.principal_id=d.grantee_principal_id
             WHERE p.name IN (N'PlannerWeb',N'PlannerApi',N'PlannerDemoWeb',N'PlannerDemoApi',N'public')
               AND d.permission_name IN (N'CONTROL SERVER',N'CONNECT ANY DATABASE',N'IMPERSONATE ANY LOGIN',N'ALTER ANY LOGIN',N'ALTER ANY SERVER ROLE',N'IMPERSONATE',N'CONTROL',N'ALTER')
               AND d.state IN ('G','W')),
          (SELECT COUNT(*) FROM sys.server_permissions d
             JOIN sys.server_principals p ON p.principal_id=d.grantee_principal_id
             WHERE d.permission_name=N'CONNECT ANY DATABASE' AND d.state IN ('G','W')
               AND ((p.type='R' AND p.name<>N'sysadmin' AND (p.name=N'public' OR EXISTS
                    (SELECT 1 FROM sys.server_role_members m WHERE m.role_principal_id=p.principal_id)))
                 OR (p.type IN ('S','U','G','E','X') AND p.is_disabled=0
                    AND COALESCE(IS_SRVROLEMEMBER(N'sysadmin',p.name),0)<>1))),
          (SELECT COUNT(*) FROM sys.database_role_members m
             JOIN sys.database_principals u ON u.principal_id=m.member_principal_id
             JOIN sys.database_principals r ON r.principal_id=m.role_principal_id
             WHERE r.name=N'db_owner' AND u.name<>N'dbo'),
          (SELECT COALESCE(IS_SRVROLEMEMBER(N'sysadmin',SUSER_SNAME(owner_sid)),0)
             FROM sys.databases WHERE database_id=DB_ID()),
          (SELECT COUNT(*) FROM sys.server_permissions d
             JOIN sys.server_principals g ON g.principal_id=d.grantee_principal_id
             JOIN sys.server_principals t ON t.principal_id=d.major_id
             WHERE d.class=101 AND d.permission_name IN (N'IMPERSONATE',N'CONTROL',N'ALTER') AND d.state IN ('G','W')
               AND (t.name IN (N'PlannerWeb',N'PlannerApi') OR COALESCE(IS_SRVROLEMEMBER(N'sysadmin',t.name),0)=1
                    OR COALESCE(IS_SRVROLEMEMBER(N'dbcreator',t.name),0)=1)
               AND ((g.type='R' AND g.name<>N'sysadmin' AND (g.name=N'public' OR EXISTS
                    (SELECT 1 FROM sys.server_role_members m WHERE m.role_principal_id=g.principal_id)))
                 OR (g.type IN ('S','U','G','E','X') AND g.is_disabled=0
                    AND COALESCE(IS_SRVROLEMEMBER(N'sysadmin',g.name),0)<>1)));
        """;
    await using var reader = await audit.ExecuteReaderAsync();
    await reader.ReadAsync();
    var counts = Enumerable.Range(0, 12).Select(reader.GetInt32).ToArray();
    if (counts[0] != 0 || counts[1] != 0 || counts[2] != 2 || counts[3] != 0 || counts[4] != 1 ||
        counts[5] != 0 || counts[6] != 0 || counts[7] != 0 || counts[8] != 0 || counts[9] != 0 || counts[10] != 1 || counts[11] != 0)
        throw new SafeError("The application-copy access prerequisites need review. The copy remains restricted.");
    Console.WriteLine("Application-copy access prerequisites passed the read-only metadata audit.");
    Console.WriteLine("The copy remains restricted; no access, account or data was changed.");
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        SafeError safe => safe.Message,
        SqlException sql => $"App-copy access audit failed (SQL {sql.Number}). The copy remains restricted.",
        _ => "App-copy access audit failed. The copy remains restricted."
    });
    Environment.ExitCode = 1;
}
sealed class SafeError(string message) : Exception(message);
