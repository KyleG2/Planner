// Runs a reviewed migration only on a restricted rehearsal copy, never the live database.
using System.Data;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Planner.Deployment;

try
{
    if (args.Length != 2 || !Regex.IsMatch(args[0], @"^Planner_Rehearsal_20[0-9]{6}_[0-9]{6}_CopyTest$", RegexOptions.CultureInvariant)
        || !Path.IsPathFullyQualified(args[1]))
        throw new SafeError("Supply a restricted rehearsal database and an absolute migration path.");
    var (target, scriptPath) = (args[0], args[1]);
    const string expectedHash = "85662c45c6cb2b5698a3a089d93d69c53ce4aadd6b0d49ba669d6cb2374acf18";
    if (!File.Exists(scriptPath) || (File.GetAttributes(scriptPath) & FileAttributes.ReparsePoint) != 0)
        throw new SafeError("The rehearsal migration file is missing or linked.");
    string script;
    await using (var input = new FileStream(scriptPath, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        var actual = Convert.ToHexString(await SHA256.HashDataAsync(input)).ToLowerInvariant();
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actual), Convert.FromHexString(expectedHash)))
            throw new SafeError("The rehearsal migration checksum does not match.");
        input.Position = 0;
        using var reader = new StreamReader(input);
        script = await reader.ReadToEndAsync();
    }
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION")
        ?? throw new SafeError("The private SQL administrator connection is not configured.");
    var settings = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (OperatingSystem.IsWindows())
    {
        if (!settings.IntegratedSecurity || !string.Equals(settings.DataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase))
            throw new SafeError("Windows rehearsals require the local synthetic SQL instance.");
    }
    else if (settings.IntegratedSecurity || !string.Equals(settings.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase)
        || settings.TrustServerCertificate || settings.Encrypt == SqlConnectionEncryptOption.Optional)
        throw new SafeError("The rehearsal requires the reviewed encrypted local SQL connection.");

    await using var connection = new SqlConnection(settings.ConnectionString);
    await connection.OpenAsync();
    using (var check = connection.CreateCommand())
    {
        check.CommandText = "SELECT user_access_desc FROM sys.databases WHERE name=@name";
        check.Parameters.AddWithValue("@name", target);
        if (!string.Equals((string?)await check.ExecuteScalarAsync(), "RESTRICTED_USER", StringComparison.Ordinal))
            throw new SafeError("The rehearsal database is missing or is not restricted.");
    }
    await connection.ChangeDatabaseAsync(target);
    await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
    try
    {
        var beforeRows = await Inventory(connection, transaction);
        var beforeAccounts = await AccountDigest(connection, transaction);
        foreach (var batch in Regex.Split(script, @"^\s*GO\s*(?:--[^\r\n]*)?$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(batch)) continue;
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = batch;
            command.CommandTimeout = 300;
            await command.ExecuteNonQueryAsync();
        }
        await SchemaSecurity.CheckAsync(connection, transaction);
        var afterRows = await Inventory(connection, transaction);
        var afterAccounts = await AccountDigest(connection, transaction);
        if (beforeRows.Any(pair => !afterRows.TryGetValue(pair.Key, out var count) || count != pair.Value))
            throw new SafeError("Existing table row counts changed; the rehearsal was rolled back.");
        if (!CryptographicOperations.FixedTimeEquals(beforeAccounts, afterAccounts))
            throw new SafeError("Account identity or password information changed; the rehearsal was rolled back.");
        await transaction.CommitAsync();
    }
    catch
    {
        try { await transaction.RollbackAsync(); } catch { }
        throw;
    }
    Console.WriteLine("Restricted-copy migration passed owner isolation, existing row-count and account-preservation checks.");
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        SafeError safe => safe.Message,
        SqlException sql => $"Rehearsal migration failed (SQL {sql.Number}). The transaction was rolled back; retain the copy.",
        _ => "Rehearsal migration failed. Retain the copy and stop."
    });
    Environment.ExitCode = 1;
}

static async Task<Dictionary<string, long>> Inventory(SqlConnection connection, SqlTransaction transaction)
{
    using var command = connection.CreateCommand();
    command.Transaction = transaction;
    command.CommandText = """
        SELECT s.name+N'.'+t.name, SUM(p.rows) FROM sys.tables t
        JOIN sys.schemas s ON s.schema_id=t.schema_id
        JOIN sys.partitions p ON p.object_id=t.object_id AND p.index_id IN (0,1)
        WHERE s.name IN (N'Planning',N'Identity') GROUP BY s.name,t.name;
        """;
    var result = new Dictionary<string, long>(StringComparer.Ordinal);
    await using var reader = await command.ExecuteReaderAsync();
    while (await reader.ReadAsync()) result.Add(reader.GetString(0), reader.GetInt64(1));
    return result;
}

static async Task<byte[]> AccountDigest(SqlConnection connection, SqlTransaction transaction)
{
    using var command = connection.CreateCommand();
    command.Transaction = transaction;
    command.CommandText = """
        SELECT HASHBYTES('SHA2_256',CONVERT(VARBINARY(MAX),
          (SELECT Id,IsEnabled,UserName,NormalizedUserName,Email,NormalizedEmail,EmailConfirmed,
                  PasswordHash,SecurityStamp,ConcurrencyStamp,PhoneNumber,PhoneNumberConfirmed,
                  TwoFactorEnabled,LockoutEnd,LockoutEnabled,AccessFailedCount FROM [Identity].[AspNetUsers]
           ORDER BY Id FOR JSON PATH,INCLUDE_NULL_VALUES)));
        """;
    return (byte[])(await command.ExecuteScalarAsync() ?? throw new SafeError("Cannot verify account preservation."));
}

sealed class SafeError(string message) : Exception(message);
