using Microsoft.Data.SqlClient;
using System.Text.RegularExpressions;

namespace Planner.Rehearsal;

public static class AppAccessAudit
{
    public static async Task CheckAsync(SqlConnection connection, (string Web, string Api)? testLogins = null)
    {
    if (testLogins is { } names)
    {
        var match = Regex.Match(connection.Database, @"^Planner_Rehearsal_(20[0-9]{6}_[0-9]{6})_AppTest$", RegexOptions.CultureInvariant);
        if (!match.Success || names.Web != "PlannerRehearsalWeb_" + match.Groups[1].Value ||
            names.Api != "PlannerRehearsalApi_" + match.Groups[1].Value)
            throw new RehearsalAuditFailure();
    }
    using var audit = connection.CreateCommand();
    audit.Parameters.AddWithValue("@testWeb", testLogins?.Web ?? "");
    audit.Parameters.AddWithValue("@testApi", testLogins?.Api ?? "");
    audit.CommandText = """
        SELECT
          (SELECT COUNT(*) FROM sys.database_principals
             WHERE principal_id>4 AND type IN ('S','U','G','E','X','A','C')
               AND name NOT IN (N'PlannerWeb',N'PlannerApi',@testWeb,@testApi)),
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
             WHERE p.name IN (N'PlannerWeb',N'PlannerApi',N'PlannerApplication',N'public',@testWeb,@testApi)
               AND d.state IN ('G','W')
               AND ((d.class=0 AND d.permission_name IN (N'CONTROL',N'ALTER ANY USER',N'ALTER ANY ROLE',N'IMPERSONATE ANY USER',N'TAKE OWNERSHIP'))
                    OR d.permission_name IN (N'IMPERSONATE',N'CONTROL'))),
          (SELECT COUNT(*) FROM sys.server_role_members m
             JOIN sys.server_principals p ON p.principal_id=m.member_principal_id
             WHERE p.name IN (N'PlannerWeb',N'PlannerApi',N'PlannerDemoWeb',N'PlannerDemoApi',@testWeb,@testApi)),
          (SELECT COUNT(*) FROM sys.server_permissions d
             JOIN sys.server_principals p ON p.principal_id=d.grantee_principal_id
             WHERE p.name IN (N'PlannerWeb',N'PlannerApi',N'PlannerDemoWeb',N'PlannerDemoApi',N'public',@testWeb,@testApi)
               AND d.permission_name IN (N'CONTROL SERVER',N'CONNECT ANY DATABASE',N'IMPERSONATE ANY LOGIN',N'ALTER ANY LOGIN',N'ALTER ANY SERVER ROLE',N'ALTER ANY DATABASE',N'ALTER SETTINGS',N'UNSAFE ASSEMBLY',N'EXTERNAL ACCESS ASSEMBLY',N'IMPERSONATE',N'CONTROL',N'ALTER')
               AND d.state IN ('G','W')),
          (SELECT COUNT(*) FROM sys.server_permissions d
             JOIN sys.server_principals p ON p.principal_id=d.grantee_principal_id
             WHERE d.permission_name IN (N'CONNECT ANY DATABASE',N'CONTROL SERVER',N'IMPERSONATE ANY LOGIN',N'ALTER ANY LOGIN',N'ALTER ANY SERVER ROLE',N'ALTER ANY DATABASE',N'ALTER SETTINGS',N'UNSAFE ASSEMBLY',N'EXTERNAL ACCESS ASSEMBLY')
               AND d.state IN ('G','W')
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
               AND (t.name IN (N'PlannerWeb',N'PlannerApi',@testWeb,@testApi) OR COALESCE(IS_SRVROLEMEMBER(N'sysadmin',t.name),0)=1
                    OR COALESCE(IS_SRVROLEMEMBER(N'dbcreator',t.name),0)=1)
               AND ((g.type='R' AND g.name<>N'sysadmin' AND (g.name=N'public' OR EXISTS
                    (SELECT 1 FROM sys.server_role_members m WHERE m.role_principal_id=g.principal_id)))
                 OR (g.type IN ('S','U','G','E','X') AND g.is_disabled=0
                    AND COALESCE(IS_SRVROLEMEMBER(N'sysadmin',g.name),0)<>1))),
          (SELECT CONVERT(INT,is_trustworthy_on) FROM sys.databases WHERE database_id=DB_ID()),
          (SELECT CONVERT(INT,is_db_chaining_on) FROM sys.databases WHERE database_id=DB_ID()),
          (SELECT CONVERT(INT,containment) FROM sys.databases WHERE database_id=DB_ID()),
          (SELECT COUNT(*) FROM sys.configurations WHERE name IN (N'cross db ownership chaining',N'clr enabled')
             AND CONVERT(INT,value_in_use)=0),
          (SELECT COUNT(*) FROM sys.configurations WHERE name IN (N'external scripts enabled',N'xp_cmdshell',
             N'Ole Automation Procedures',N'Ad Hoc Distributed Queries') AND CONVERT(INT,value_in_use)<>0),
          (SELECT COUNT(*) FROM sys.certificates),
          (SELECT COUNT(*) FROM sys.asymmetric_keys),
          (SELECT COUNT(*) FROM sys.assemblies WHERE is_user_defined=1),
          (SELECT COUNT(*) FROM sys.database_principals d JOIN sys.server_principals s ON s.sid=d.sid AND s.name=d.name
             WHERE d.name IN (@testWeb,@testApi) AND d.type='S' AND s.type='S' AND s.is_disabled=1),
          (SELECT COUNT(*) FROM sys.database_role_members m
             JOIN sys.database_principals u ON u.principal_id=m.member_principal_id
             JOIN sys.database_principals r ON r.principal_id=m.role_principal_id
             WHERE u.name IN (@testWeb,@testApi) AND r.name<>N'db_owner'),
          (SELECT COUNT(*) FROM sys.database_role_members m
             JOIN sys.database_principals u ON u.principal_id=m.member_principal_id
             JOIN sys.database_principals r ON r.principal_id=m.role_principal_id
             WHERE u.name IN (@testWeb,@testApi) AND r.name=N'db_owner');
        """;
    await using var reader = await audit.ExecuteReaderAsync();
    await reader.ReadAsync();
    var counts = Enumerable.Range(0, 23).Select(reader.GetInt32).ToArray();
    var expectedTestLogins = testLogins is null ? 0 : 2;
    if (counts[0] != 0 || counts[1] != 0 || counts[2] != 2 || counts[3] != 0 || counts[4] != 1 ||
        counts[5] != 0 || counts[6] != 0 || counts[7] != 0 || counts[8] != 0 || counts[9] != expectedTestLogins || counts[10] != 1 || counts[11] != 0 ||
        counts[12] != 0 || counts[13] != 0 || counts[14] != 0 || counts[15] != 2 || counts[16] != 0 || counts[17] != 0 || counts[18] != 0 || counts[19] != 0 ||
        counts[20] != expectedTestLogins || counts[21] != 0 || counts[22] != expectedTestLogins)
        throw new RehearsalAuditFailure();
    }
}

public sealed class RehearsalAuditFailure : Exception { }
