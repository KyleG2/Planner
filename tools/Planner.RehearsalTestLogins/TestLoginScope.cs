using Microsoft.Data.SqlClient;
using System.Text.RegularExpressions;

namespace Planner.Rehearsal;

public static class TestLoginScope
{
    public static async Task CheckAsync(SqlConnection connection, string target, string web, string api)
    {
    var match = Regex.Match(target, @"^Planner_Rehearsal_(20[0-9]{6}_[0-9]{6})_AppTest$", RegexOptions.CultureInvariant);
    if (!match.Success || !string.Equals(connection.Database, "master", StringComparison.OrdinalIgnoreCase) ||
        web != "PlannerRehearsalWeb_" + match.Groups[1].Value || api != "PlannerRehearsalApi_" + match.Groups[1].Value)
        throw new RehearsalScopeFailure();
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
            throw new RehearsalScopeFailure();
    }
    var databases = new List<string>();
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "SELECT name,state_desc FROM sys.databases WHERE database_id>4";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            if (reader.GetString(1) != "ONLINE") throw new RehearsalScopeFailure();
            databases.Add(reader.GetString(0));
        }
    }
    if (!databases.Contains(target, StringComparer.Ordinal)) throw new RehearsalScopeFailure();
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
                    throw new RehearsalScopeFailure();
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
            throw new RehearsalScopeFailure();
    }
    }
}

public sealed class RehearsalScopeFailure : Exception { }
