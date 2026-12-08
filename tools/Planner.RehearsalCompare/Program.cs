// Restores a retained backup to a separate restricted baseline and compares data within SQL Server.
// No planner values are printed or transferred; no database or file is deleted or replaced.
using System.Data;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

try
{
    if (args.Length != 3) throw new SafeError("Supply the migrated copy, retained backup and private baseline data directory.");
    var copy = args[0];
    var match = Regex.Match(copy, @"^Planner_Rehearsal_(20[0-9]{6}_[0-9]{6})_CopyTest$", RegexOptions.CultureInvariant);
    if (!match.Success) throw new SafeError("The migrated rehearsal database name is invalid.");
    var stamp = match.Groups[1].Value;
    var baseline = "Planner_Rehearsal_" + stamp + "_BaselineTest";
    if (!Path.IsPathFullyQualified(args[1]) || !Path.IsPathFullyQualified(args[2]))
        throw new SafeError("Rehearsal paths must be absolute.");
    var backup = Path.GetFullPath(args[1]);
    var dataDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[2]));
    if (!File.Exists(backup) || (File.GetAttributes(backup) & FileAttributes.ReparsePoint) != 0 ||
        !Directory.Exists(dataDirectory) || (File.GetAttributes(dataDirectory) & FileAttributes.ReparsePoint) != 0)
        throw new SafeError("The retained backup or private baseline directory is missing or linked.");
    if (Directory.EnumerateFileSystemEntries(dataDirectory).Any())
        throw new SafeError("The baseline data directory must be new and empty.");
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION")
        ?? throw new SafeError("The private SQL administrator connection is not configured.");
    var settings = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (OperatingSystem.IsWindows())
    {
        if (!settings.IntegratedSecurity || !string.Equals(settings.DataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase))
            throw new SafeError("Windows comparisons require the local synthetic SQL instance.");
    }
    else
    {
        var expectedBackup = "/var/opt/mssql/backup/planner-rehearsals/" + stamp + "/rehearsal-source.bak";
        var expectedData = "/var/opt/mssql/data/planner-rehearsals/" + stamp + "-baseline";
        const UnixFileMode shared = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
                                    UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
        if (backup != expectedBackup || dataDirectory != expectedData ||
            (File.GetUnixFileMode(Path.GetDirectoryName(backup)!) & shared) != 0 ||
            (File.GetUnixFileMode(dataDirectory) & shared) != 0 || settings.IntegratedSecurity ||
            !string.Equals(settings.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase) ||
            settings.TrustServerCertificate || settings.Encrypt == SqlConnectionEncryptOption.Optional)
            throw new SafeError("The rehearsal paths or SQL connection are not the reviewed private local configuration.");
    }
    foreach (var directory in new[] { dataDirectory, Path.GetDirectoryName(backup)! })
        for (var item = new DirectoryInfo(directory); item is not null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new SafeError("A rehearsal path contains a symbolic link.");

    await using var connection = new SqlConnection(settings.ConnectionString);
    await connection.OpenAsync();
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "SELECT user_access_desc, DB_ID(@baseline) FROM sys.databases WHERE name=@copy";
        command.Parameters.AddWithValue("@copy", copy);
        command.Parameters.AddWithValue("@baseline", baseline);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync() || reader.GetString(0) != "RESTRICTED_USER" || !reader.IsDBNull(1))
            throw new SafeError("The migrated copy is not restricted or the baseline already exists.");
    }
    await Execute(connection, "RESTORE VERIFYONLY FROM DISK=@path WITH CHECKSUM", ("@path", backup));
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "RESTORE HEADERONLY FROM DISK=@path";
        command.Parameters.AddWithValue("@path", backup);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new SafeError("The backup header is unavailable.");
        var source = reader["DatabaseName"].ToString()!;
        if (OperatingSystem.IsWindows()
            ? !Regex.IsMatch(source, @"^Planner_Rehearsal_20[0-9]{6}_[0-9]{6}_CopyTest$", RegexOptions.CultureInvariant)
            : source != "PlannerDb")
            throw new SafeError("The backup does not contain the expected source database.");
    }
    var files = new List<(string Name, string Type, long Id, long Size)>();
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "RESTORE FILELISTONLY FROM DISK=@path";
        command.Parameters.AddWithValue("@path", backup);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) files.Add((reader["LogicalName"].ToString()!, reader["Type"].ToString()!,
            Convert.ToInt64(reader["FileId"]), Convert.ToInt64(reader["Size"])));
    }
    if (files.Count == 0 || files.Any(file => file.Type is not ("D" or "L")))
        throw new SafeError("The backup contains unsupported database file types.");
    var drive = DriveFor(dataDirectory);
    if (drive.AvailableFreeSpace < checked(files.Sum(file => file.Size) + 2L * 1024 * 1024 * 1024))
        throw new SafeError("There is not enough disk space for the baseline and reserve.");
    using (var command = connection.CreateCommand())
    {
        command.CommandTimeout = 600;
        command.Parameters.AddWithValue("@path", backup);
        var moves = new List<string>();
        foreach (var file in files)
        {
            var suffix = file.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var path = Path.Combine(dataDirectory, baseline + "_" + suffix + (file.Type == "L" ? ".ldf" : ".mdf"));
            if (File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null)
                throw new SafeError("A baseline database file already exists.");
            moves.Add("MOVE @logical" + suffix + " TO @physical" + suffix);
            command.Parameters.AddWithValue("@logical" + suffix, file.Name);
            command.Parameters.AddWithValue("@physical" + suffix, path);
        }
        command.CommandText = $"RESTORE DATABASE {Id(baseline)} FROM DISK=@path WITH CHECKSUM,RECOVERY,RESTRICTED_USER," + string.Join(',', moves);
        await command.ExecuteNonQueryAsync();
    }
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "SELECT user_access_desc FROM sys.databases WHERE name=@baseline";
        command.Parameters.AddWithValue("@baseline", baseline);
        if ((string?)await command.ExecuteScalarAsync() != "RESTRICTED_USER")
            throw new SafeError("The baseline database is not restricted.");
    }
    Console.WriteLine("Restricted baseline restored. Comparing existing values; this may take a few minutes.");

    var owners = new HashSet<Guid>();
    using (var command = connection.CreateCommand())
    {
        command.CommandText = $"SELECT Id FROM {Id(baseline)}.[Identity].[AspNetUsers]";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) owners.Add(reader.GetGuid(0));
    }
    owners.Add(Guid.Parse("00000000-0000-0000-0000-000000000001"));
    var tables = new List<(string Schema, string Name, bool Owned, bool HasKey, long Rows)>();
    using (var command = connection.CreateCommand())
    {
        command.CommandText = $"""
            SELECT s.name,t.name,CONVERT(BIT,CASE WHEN EXISTS(SELECT 1 FROM {Id(baseline)}.sys.columns c
                WHERE c.object_id=t.object_id AND c.name=N'OwnerId') THEN 1 ELSE 0 END),
                CONVERT(BIT,CASE WHEN EXISTS(SELECT 1 FROM {Id(baseline)}.sys.indexes i
                WHERE i.object_id=t.object_id AND i.is_primary_key=1) THEN 1 ELSE 0 END),SUM(p.rows)
            FROM {Id(baseline)}.sys.tables t JOIN {Id(baseline)}.sys.schemas s ON s.schema_id=t.schema_id
            JOIN {Id(baseline)}.sys.partitions p ON p.object_id=t.object_id AND p.index_id IN (0,1)
            WHERE s.name IN (N'Planning',N'Identity') GROUP BY s.name,t.name,t.object_id ORDER BY s.name,t.name;
            """;
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) tables.Add((reader.GetString(0), reader.GetString(1), reader.GetBoolean(2), reader.GetBoolean(3), reader.GetInt64(4)));
    }
    foreach (var table in tables)
    {
        if (!table.HasKey) throw new SafeError("A baseline table has no primary key; manual comparison is required.");
        var columns = new List<string>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"""
                SELECT c.name FROM {Id(baseline)}.sys.columns c
                JOIN {Id(baseline)}.sys.tables t ON t.object_id=c.object_id
                JOIN {Id(baseline)}.sys.schemas s ON s.schema_id=t.schema_id
                JOIN {Id(copy)}.sys.schemas ns ON ns.name=s.name
                JOIN {Id(copy)}.sys.tables nt ON nt.schema_id=ns.schema_id AND nt.name=t.name
                JOIN {Id(copy)}.sys.columns nc ON nc.object_id=nt.object_id AND nc.name=c.name
                WHERE s.name=@schema AND t.name=@table AND c.system_type_id=nc.system_type_id
                  AND c.max_length=nc.max_length AND c.precision=nc.precision AND c.scale=nc.scale
                  AND c.is_nullable=nc.is_nullable ORDER BY c.column_id;
                """;
            command.Parameters.AddWithValue("@schema", table.Schema);
            command.Parameters.AddWithValue("@table", table.Name);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) columns.Add(reader.GetString(0));
        }
        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"SELECT COUNT(*) FROM {Id(baseline)}.sys.columns WHERE object_id=OBJECT_ID(@name)";
            // OBJECT_ID resolves in the current database, so use the fully qualified table name.
            command.Parameters.AddWithValue("@name", Id(baseline) + "." + Id(table.Schema) + "." + Id(table.Name));
            if (Convert.ToInt32(await command.ExecuteScalarAsync()) != columns.Count || columns.Count == 0)
                throw new SafeError("An existing table column is missing or changed; retain the copies.");
        }
        long newTotal;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"""
                SELECT (SELECT COUNT(*) FROM {Id(copy)}.sys.indexes WHERE object_id=OBJECT_ID(@name) AND is_primary_key=1),
                    (SELECT COALESCE(SUM(rows),0) FROM {Id(copy)}.sys.partitions WHERE object_id=OBJECT_ID(@name) AND index_id IN (0,1));
                """;
            command.Parameters.AddWithValue("@name", Id(copy) + "." + Id(table.Schema) + "." + Id(table.Name));
            await using var reader = await command.ExecuteReaderAsync();
            await reader.ReadAsync();
            if (reader.GetInt32(0) != 1) throw new SafeError("A migrated table has no primary key; manual comparison is required.");
            newTotal = reader.GetInt64(1);
        }
        // SQL text collations can treat case or trailing spaces as equal. Compare the raw binary
        // representation of each identically typed column so those differences are not hidden.
        var projection = string.Join(',', columns.Select(column => "CONVERT(VARBINARY(MAX)," + Id(column) + ")"));
        var oldTable = Id(baseline) + "." + Id(table.Schema) + "." + Id(table.Name);
        var newTable = Id(copy) + "." + Id(table.Schema) + "." + Id(table.Name);
        long covered = 0, newCovered = 0;
        foreach (var owner in table.Owned ? owners.Select(value => (Guid?)value) : new Guid?[] { null })
        {
            using var context = connection.CreateCommand();
            context.CommandText = "EXEC sys.sp_set_session_context @key=N'PlannerOwnerId',@value=@owner";
            context.Parameters.Add("@owner", SqlDbType.UniqueIdentifier).Value = owner is null ? DBNull.Value : owner.Value;
            await context.ExecuteNonQueryAsync();
            using var compare = connection.CreateCommand();
            compare.CommandTimeout = 300;
            compare.CommandText = $"""
                SELECT (SELECT COUNT_BIG(*) FROM {oldTable}), (SELECT COUNT_BIG(*) FROM {newTable}),
                  CASE WHEN EXISTS(SELECT {projection} FROM {oldTable} EXCEPT SELECT {projection} FROM {newTable})
                         OR EXISTS(SELECT {projection} FROM {newTable} EXCEPT SELECT {projection} FROM {oldTable})
                       THEN 1 ELSE 0 END;
                """;
            await using var reader = await compare.ExecuteReaderAsync();
            await reader.ReadAsync();
            covered += reader.GetInt64(0);
            newCovered += reader.GetInt64(1);
            if (reader.GetInt32(2) != 0) throw new SafeError("Existing planner or account values differ; retain the copies.");
        }
        if (covered != table.Rows || newCovered != newTotal || table.Rows != newTotal)
            throw new SafeError("Some existing owner records could not be covered; retain the copies.");
    }
    Console.WriteLine("Existing planning and account values matched across all covered tables and owners.");
    Console.WriteLine("Restricted baseline retained: " + baseline);
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        SafeError safe => safe.Message,
        SqlException sql => $"Rehearsal comparison failed (SQL {sql.Number}). Retain the backup and copies.",
        _ => "Rehearsal comparison failed. Retain the backup and copies."
    });
    Environment.ExitCode = 1;
}

static async Task Execute(SqlConnection connection, string sql, params (string Name, string Value)[] parameters)
{
    using var command = connection.CreateCommand(); command.CommandTimeout = 600; command.CommandText = sql;
    foreach (var (name, value) in parameters) command.Parameters.Add(name, SqlDbType.NVarChar, -1).Value = value;
    await command.ExecuteNonQueryAsync();
}
static string Id(string value) => "[" + value.Replace("]", "]]") + "]";
static DriveInfo DriveFor(string path)
{
    var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    return DriveInfo.GetDrives().Where(d => {
        var root = d.RootDirectory.FullName;
        var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        return path.Equals(Path.TrimEndingDirectorySeparator(root), comparison) || path.StartsWith(prefix, comparison);
    }).OrderByDescending(d => d.RootDirectory.FullName.Length).FirstOrDefault()
        ?? throw new SafeError("Unable to establish baseline filesystem free space.");
}
sealed class SafeError(string message) : Exception(message);
