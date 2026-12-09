// Inspect or bound storage settings for the dedicated disposable demo database only.
using System.Text.Json;
using Microsoft.Data.SqlClient;

try
{
    var fixture = args.Length == 2 && args[0] == "selftest" && OperatingSystem.IsWindows();
    if (!fixture && (args.Length != 1 || args[0] is not ("inspect" or "apply") || !OperatingSystem.IsLinux()))
        throw new InvalidOperationException("Use inspect or apply on the Linux demo host.");
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION") ?? throw new InvalidOperationException("The private SQL connection is missing.");
    var settings = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (fixture ? !settings.IntegratedSecurity || !string.Equals(settings.DataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase) :
        settings.IntegratedSecurity || !string.Equals(settings.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase) ||
        settings.TrustServerCertificate || settings.Encrypt == SqlConnectionEncryptOption.Optional)
        throw new InvalidOperationException("The local encrypted SQL connection is required.");
    await using var connection = new SqlConnection(settings.ConnectionString);
    await connection.OpenAsync();
    var database = fixture ? "Planner_ResourceFixture_20261208_DemoTest" : "Planner_Demo";
    string? fixtureDirectory = null;
    if (fixture)
    {
        fixtureDirectory = Path.GetFullPath(args[1]);
        var allowed = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "tmp")) + Path.DirectorySeparatorChar;
        if (!fixtureDirectory.StartsWith(allowed, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(fixtureDirectory) ||
            (File.GetAttributes(fixtureDirectory) & FileAttributes.ReparsePoint) != 0 || Directory.EnumerateFileSystemEntries(fixtureDirectory).Any())
            throw new InvalidOperationException("Use a new empty fixture directory inside the workspace tmp directory.");
        using var exists = connection.CreateCommand();
        exists.CommandText = "SELECT DB_ID(N'Planner_ResourceFixture_20261208_DemoTest')";
        if (await exists.ExecuteScalarAsync() is not DBNull) throw new InvalidOperationException("The fixture database already exists.");
        static string FixtureLiteral(string value) => "N'" + value.Replace("'", "''") + "'";
        var dataPath = FixtureLiteral(Path.Combine(fixtureDirectory, "fixture.mdf"));
        var logPath = FixtureLiteral(Path.Combine(fixtureDirectory, "fixture.ldf"));
        using var create = connection.CreateCommand(); create.CommandTimeout = 60;
        create.CommandText = $"CREATE DATABASE [Planner_ResourceFixture_20261208_DemoTest] ON (NAME=N'PlannerResourceFixture',FILENAME={dataPath},SIZE=8MB,FILEGROWTH=64MB) LOG ON (NAME=N'PlannerResourceFixture_log',FILENAME={logPath},SIZE=8MB,FILEGROWTH=64MB)";
        await create.ExecuteNonQueryAsync();
        using var recovery = connection.CreateCommand();
        recovery.CommandText = "ALTER DATABASE [Planner_ResourceFixture_20261208_DemoTest] SET RECOVERY FULL";
        await recovery.ExecuteNonQueryAsync();
    }
    async Task<List<DemoFile>> ReadFiles()
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT d.recovery_model_desc, d.state_desc, f.name, f.type_desc,
                   CONVERT(BIGINT,f.size)*8192, f.max_size, f.growth, f.is_percent_growth
            FROM sys.databases d JOIN sys.master_files f ON f.database_id=d.database_id
            WHERE d.name=@database ORDER BY f.file_id;
            """;
        command.Parameters.AddWithValue("@database", database);
        using var reader = await command.ExecuteReaderAsync();
        var files = new List<DemoFile>();
        while (await reader.ReadAsync())
            files.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetInt64(4), reader.GetInt32(5), reader.GetInt32(6), reader.GetBoolean(7)));
        return files;
    }
    var files = await ReadFiles();
    if (files.Count != 2 || files.Count(f => f.Type == "ROWS") != 1 || files.Count(f => f.Type == "LOG") != 1 ||
        files.Any(f => f.State != "ONLINE" || f.Name.Length is < 1 or > 128 || f.Name.Any(char.IsControl)))
        throw new InvalidOperationException("The demo file layout requires review.");
    if (args[0] == "inspect")
    {
        foreach (var file in files)
            Console.WriteLine($"Demo file {file.Type}: allocated {file.Bytes / 1024 / 1024} MiB; max pages {file.MaxPages}; growth {file.Growth}; percent growth {file.PercentGrowth}; recovery {file.Recovery}; state {file.State}.");
        return;
    }
    var data = files.Single(f => f.Type == "ROWS");
    var log = files.Single(f => f.Type == "LOG");
    if (files.Any(f => f.Recovery != "FULL") || data.MaxPages != -1 || log.MaxPages != 268435456 ||
        data.Bytes >= 512L * 1024 * 1024 || log.Bytes >= 256L * 1024 * 1024)
        throw new InvalidOperationException("The demo storage state changed or exceeds the proposed limits.");
    var record = fixture ? Path.Combine(fixtureDirectory!, "before.json") : "/opt/planner-demo-capacity-limit-20261208-v1/before.json";
    await using (var output = new FileStream(record, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        await JsonSerializer.SerializeAsync(output, files);
    static string Literal(string value) => "N'" + value.Replace("'", "''") + "'";
    async Task Execute(string sql)
    {
        using var command = connection.CreateCommand(); command.CommandTimeout = 30; command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
    await Execute($"ALTER DATABASE [{database}] SET RECOVERY SIMPLE");
    await Execute($"ALTER DATABASE [{database}] MODIFY FILE (NAME = {Literal(data.Name)}, MAXSIZE = 512MB)");
    await Execute($"ALTER DATABASE [{database}] MODIFY FILE (NAME = {Literal(log.Name)}, MAXSIZE = 256MB)");
    var after = await ReadFiles();
    if (after.Count != 2 || after.Any(f => f.Recovery != "SIMPLE" || f.State != "ONLINE") ||
        after.Single(f => f.Type == "ROWS").MaxPages != 65536 || after.Single(f => f.Type == "LOG").MaxPages != 32768)
        throw new InvalidOperationException("The demo storage limits did not verify.");
    Console.WriteLine(fixture ? "The new fictional fixture passed the demo storage limit checks and was retained." :
        "Demo storage is capped at 512 MiB data and 256 MiB log with SIMPLE recovery.");
    Console.WriteLine("Previous storage settings were retained; the personal database was not changed.");
}
catch (Exception error)
{
    Console.Error.WriteLine(error is SqlException sql ? $"Demo storage operation failed (SQL {sql.Number}); inspect the retained settings before retrying." : "Demo storage operation did not complete; inspect the retained settings before retrying.");
    Environment.ExitCode = 1;
}

sealed record DemoFile(string Recovery, string State, string Name, string Type, long Bytes, int MaxPages, int Growth, bool PercentGrowth);
